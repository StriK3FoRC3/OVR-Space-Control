#include <windows.h>
#include <intrin.h>
#include <openvr_driver.h>
#include <MinHook.h>
#include <cmath>
#include <cstring>
#include <cstddef>
#include <mutex>
#include <cstdio>
#include <filesystem>
#include <array>
#include <atomic>
#include <thread>
#include <vector>

namespace {
using Q = vr::HmdQuaternion_t;
struct V { double x{}, y{}, z{}; };
V operator+(V a,V b){return {a.x+b.x,a.y+b.y,a.z+b.z};}
V operator-(V a,V b){return {a.x-b.x,a.y-b.y,a.z-b.z};}
Q mul(Q a,Q b){return {a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z,
 a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y,a.w*b.y-a.x*b.z+a.y*b.w+a.z*b.x,
 a.w*b.z+a.x*b.y-a.y*b.x+a.z*b.w};}
Q inverse(Q a){return {a.w,-a.x,-a.y,-a.z};}
Q unit(Q a){double n=std::sqrt(a.w*a.w+a.x*a.x+a.y*a.y+a.z*a.z);
 return n>0.000001 ? Q{a.w/n,a.x/n,a.y/n,a.z/n} : Q{1,0,0,0};}
V rotate(Q q,V v){Q p=mul(mul(q,{0,v.x,v.y,v.z}),inverse(q));return {p.x,p.y,p.z};}
V readVec(const double* v){return {v[0],v[1],v[2]};}
struct Transform {Q rotation{1,0,0,0}; V translation{};};
struct StickRaw {LONG device; float x,y;};
struct Channel {volatile LONG server, command, heartbeat, active, displayFrame, accelerationSteps, spinResistance, bounce; float floorX,floorY,floorZ,floorOffset; LONG gravity; float bounceOffset,ceiling; volatile LONG poseSequence; float poseOffset[7]; LONG wallCount; float walls[4][4]; volatile LONG requiresDisplayCorrection; volatile LONG pivotDevice, brake; volatile LONG replaySequence; float replayRotation[4]; volatile LONG smoothing;
 // Diagnostics block (offset 196). Written by the driver only, read by the app's debug log; older drivers map less than this.
 volatile LONG diagVersion, poseHookMask, addHookMask, displayHookInstalled;
 volatile LONG hmdPoseUpdates, otherPoseUpdates, displaySubmits, displayCorrected, displayMatched;
 char hmdDriverModule[64]; char displayModule[64]; char hmdSerialPrefix[16];
 // Flip block (offset 376). flipVersion is set by the driver (0 in older drivers). The app turns the whole tracked space with it (Australian mode):
 // flip is the translation xyz then the rotation xyzw, written between an odd and the next even flipSequence; it only counts while the app's heartbeat is alive.
 volatile LONG flipVersion, flipSequence; float flip[7];
 // Stick block (offset 412, flipVersion 2 and up). stickInvert is set by the app: negate the left/right axis of every thumbstick (Australian mode's "Invert left/right"),
 // only while the app's heartbeat is alive. stickHandleCount is set by the driver: how many such axes it has seen being created.
 volatile LONG stickInvert, stickHandleCount;
 // Flight block (offset 420). flightVersion is set by the driver (0 in older drivers, 1 = the driver integrates Flight Mode's motion). While the app's heartbeat is alive and flightStamp
 // (the app's GetTickCount when it wrote) is under 250 ms old, every pose moves the whole space by flight[0..2] (m/s, in the frame the apps see) and turns it by flight[6] (rad/s) about the
 // axis flight[3..5] (that frame again) through the device flightPivot-1 (0 = the headset). The app writes flightStamp, flightPivot and flight between an odd and the next even flightSequence.
 // flightOffset is the translation flight has added so far (the apps' frame), written by the driver between an odd and the next even flightOffsetSequence; it is cleared with `applied`.
 volatile LONG flightVersion, flightSequence, flightStamp, flightPivot; float flight[7]; volatile LONG flightOffsetSequence; float flightOffset[3];
 // Flight floor (offset 480, flightVersion 2 and up), written by the app inside the same flightSequence pair: with flightFloorOn the driver never lets the translation flight has added
 // (flightOffset) go below flightFloorLimit along flightFloorAxis, which is how a gliding Flight Mode lands under gravity while the driver does the moving.
 float flightFloorAxis[3], flightFloorLimit; volatile LONG flightFloorOn;
 // Flight motion parameters (offset 500, flightVersion 2 and up), in the same flightSequence pair. The app does not step the decay itself: flight[0..2] is its velocity now, and between
 // updates the driver keeps the speed it owns: while flightDecay > 0 and the speed is above flightTargetSpeed it decays exponentially toward it (closed form, per pose); flightTurnDecay
 // does the same to the turn rate; flightGravity (m/s^2 along flightFloorAxis, needs flightFloorOn) speeds the fall flightFall (m/s along that axis). The app's numbers only load the
 // driver's own speed, turn rate and fall when flightEpoch changes (or the matching decay is 0), so a late update neither restarts nor jumps the motion.
 volatile LONG flightEpoch; float flightTargetSpeed, flightDecay, flightTurnDecay, flightFall, flightGravity;
 // Liveness stamp (offset 524). The driver writes GetTickCount here on every server frame (RunFrame), so the app can tell the driver is running without a tracked headset; `active` (offset 12)
 // only moves with a valid HMD pose. An older driver never writes it (it stays 0) and the app then falls back to `active`.
 volatile LONG alive;
 // Stick lock (offset 528). stickLockVersion is set by the driver to 1 once its stick hooks (create and update) work (0 = an older driver). stickBlock is set by the app: while it is 1 and the app's
 // heartbeat is alive, every thumbstick axis (both axes of every device) is forwarded as 0, so the game and all other apps see centered sticks. stickRaw holds, for up to 8 devices, the value the apps would
 // get without the block (stickInvert's negation of x already applied); the app reads its own sticks from there while it holds the lock. device is the tracked device index + 1 (0 = entry unused),
 // x is left/right and y is up/down (-1..1). The driver writes stickRaw between an odd and the next even stickRawSequence.
 volatile LONG stickLockVersion, stickBlock, stickRawSequence; StickRaw stickRaw[8];};
static_assert(offsetof(Channel,smoothing)==192 && offsetof(Channel,diagVersion)==196 && offsetof(Channel,flipVersion)==376 && offsetof(Channel,stickInvert)==412 && offsetof(Channel,flightVersion)==420 && offsetof(Channel,flightOffsetSequence)==464 && offsetof(Channel,flightFloorAxis)==480 && offsetof(Channel,flightEpoch)==500 && offsetof(Channel,alive)==524 && offsetof(Channel,stickLockVersion)==528 && offsetof(Channel,stickBlock)==532 && offsetof(Channel,stickRawSequence)==536 && offsetof(Channel,stickRaw)==540 && sizeof(Channel)==636,"Channel layout is shared with RotationDriver.cs");
HANDLE mapping{};
Channel* channel{};
std::mutex poseLock;
Transform applied, beforeHold;
Transform flipFrame, flipRead; // flipFrame: the app's whole-space flip as used now (identity without a live app), applied on top of `applied`
Transform compose(Transform outer,Transform inner){return {unit(mul(outer.rotation,inner.rotation)),outer.translation+rotate(outer.rotation,inner.translation)};}
void readFlip(DWORD now){
 if(now-static_cast<DWORD>(channel->heartbeat)>2000){flipFrame={};return;}
 LONG seq=channel->flipSequence;
 if(seq!=0 && !(seq&1)){
   MemoryBarrier();
   float f[7];for(int i=0;i<7;++i)f[i]=channel->flip[i];
   MemoryBarrier();
   bool valid=true;for(float x:f)valid=valid && std::isfinite(x); // an Inf would make the rotation NaN, which flight would then bake into `applied`
   if(valid && seq==channel->flipSequence)flipRead={unit({f[6],f[3],f[4],f[5]}),{f[0],f[1],f[2]}};
 }
 flipFrame=seq==0 ? Transform{} : flipRead;
}
Q initial{};
V headset{};
Q headOrientation{1,0,0,0};
DWORD headTime{};
int heldDevice=-1;
bool suppress=false;
V previousHand{}, rotationPivot{}, glideVelocity{}, angularVelocity{};
V previousGlide{}, previousSpin{}, previousPivot{};
V rawPositions[64]{};
DWORD rawPositionTimes[64]{};
Q sampledHandRotation{};
V planeRate{};
Q rotationDebt{1,0,0,0};
V scaled(V v,double factor){return {v.x*factor,v.y*factor,v.z*factor};}
V angularStep(Q delta){
 if(delta.w<0)delta={-delta.w,-delta.x,-delta.y,-delta.z};
 double length=std::hypot(std::hypot(delta.x,delta.y),delta.z);
 return length>1e-12 ? scaled({delta.x,delta.y,delta.z},2*std::atan2(length,delta.w)/length) : V{};
}
Q fromVector(V v){
 double angle=std::hypot(std::hypot(v.x,v.y),v.z);
 if(angle<=1e-12 || !std::isfinite(angle))return {1,0,0,0};
 V axis=scaled(v,std::sin(angle*.5)/angle);
 return {std::cos(angle*.5),axis.x,axis.y,axis.z};
}
double handSample{}, glideTime{}; // seconds on flightClock() (QueryPerformanceCounter): GetTickCount only moves every ~15.6 ms, which made glide and turning judder at 90/120 Hz
double gravitySpeed{};
double dot(V a,V b){return a.x*b.x+a.y*b.y+a.z*b.z;}
void coast(Transform& transform,V& velocity,int resistance,double seconds,double brake=0){
 if(resistance>=100 || !std::isfinite(velocity.x) || !std::isfinite(velocity.y) || !std::isfinite(velocity.z)){velocity={};return;}
 double damping=-std::log1p(-resistance/100.0)+brake;
 double remaining=std::exp(-damping*seconds);
 double distance=damping>0 ? -std::expm1(-damping*seconds)/damping : seconds;
 transform.translation=transform.translation+V{velocity.x*distance,velocity.y*distance,velocity.z*distance};
 velocity={velocity.x*remaining,velocity.y*remaining,velocity.z*remaining};
}
void coastRotation(Transform& transform,V pivot,V& spin,int resistance,double seconds,double brake=0){
 Transform integrated{};
 coast(integrated,spin,resistance,seconds,brake);
 V step=integrated.translation;
 double angle=std::hypot(std::hypot(step.x,step.y),step.z);
 if(angle<=1e-12 || !std::isfinite(angle))return;
 V axis=scaled(step,std::sin(angle*.5)/angle);
 Q turn{std::cos(angle*.5),axis.x,axis.y,axis.z};
 V offset=rotate(transform.rotation,pivot);
 transform.rotation=unit(mul(turn,transform.rotation));
 transform.translation=transform.translation+(offset-rotate(transform.rotation,pivot));
}
// Flight Mode's motion (see Channel.flight). The app only says how fast to move and turn; it is integrated here on every pose with the high-resolution clock,
// so it stays smooth whatever the app's own (coarse, jittery) tick does and whatever the headset's frame rate is.
double realFlightClock(){
 static const double frequency=[]{LARGE_INTEGER f{};QueryPerformanceFrequency(&f);return static_cast<double>(f.QuadPart);}();
 LARGE_INTEGER t{};QueryPerformanceCounter(&t);
 return static_cast<double>(t.QuadPart)/frequency;
}
double(*flightClock)()=realFlightClock; // tests replace it
constexpr double maxFlightSpeed=1000, maxFlightTurn=50, maxFlightStep=.1;
V flightVelocity{}, flightAxis{}, flightPivot{}, flightTotal{}, flightDirection{};
double flightRate{}, flightLast=-1;
LONG flightPivotDevice{}, flightStamp{}, flightEpoch{}, flightSeqSeen{};
bool flightMoving{}, flightHasPivot{}, flightFloorOn{}, flightLoaded{};
V flightFloorAxis{};
double flightFloorLimit{};
// The driver's own motion state, advanced on every pose (see Channel.flightEpoch) and the parameters of the app's latest update.
double flightSpeed{}, flightSpin{}, flightFall{}, flightTargetSpeed{}, flightDecay{}, flightTurnDecay{}, flightGravity{};
constexpr double staleFlightMs=250, deadFlightMs=1500, staleFade=8;
V cross(V a,V b){return {a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x};}
double clampTo(double v,double low,double high){return (std::min)((std::max)(v,low),high);}
// Reads what the app asked for (every float is checked and clamped) and whether it counts now: only with a live app and a command that keeps the offset. An app that
// stops updating does not stop the motion at once: it goes on with the last parameters (its decay included) and fades out when the update is older than 250 ms.
void readFlight(DWORD now,int cmd){
 flightMoving=false;
 if(cmd==0 || now-static_cast<DWORD>(channel->heartbeat)>2000){
   flightLast=-1;flightSpeed=flightSpin=flightFall=flightRate=0;flightVelocity={};flightSeqSeen=0;flightLoaded=false;return;
 }
 LONG seq=channel->flightSequence;
 if(seq!=0 && !(seq&1) && seq!=flightSeqSeen){
   MemoryBarrier();
   float f[7];for(int i=0;i<7;++i)f[i]=channel->flight[i];
   LONG stamp=channel->flightStamp,pivot=channel->flightPivot,floorOn=channel->flightFloorOn,epoch=channel->flightEpoch;
   float g[4];for(int i=0;i<3;++i)g[i]=channel->flightFloorAxis[i];g[3]=channel->flightFloorLimit;
   float q[5]={channel->flightTargetSpeed,channel->flightDecay,channel->flightTurnDecay,channel->flightFall,channel->flightGravity};
   MemoryBarrier();
   if(seq==channel->flightSequence){
     flightSeqSeen=seq;
     bool valid=true;for(float x:f)valid=valid && std::isfinite(x);
     for(float x:q)valid=valid && std::isfinite(x);
     V velocity=valid ? V{f[0],f[1],f[2]} : V{},axis=valid ? V{f[3],f[4],f[5]} : V{};
     const double fullSpeed=std::sqrt(dot(velocity,velocity)),speed=(std::min)(fullSpeed,maxFlightSpeed),length=std::sqrt(dot(axis,axis));
     const double spin=length>.5 ? clampTo(f[6],-maxFlightTurn,maxFlightTurn) : 0;
     flightStamp=stamp;flightPivotDevice=pivot;
     flightAxis=length>.5 ? scaled(axis,1/length) : V{};
     bool floorValid=floorOn!=0;for(float x:g)floorValid=floorValid && std::isfinite(x);
     V floorAxis=floorValid ? V{g[0],g[1],g[2]} : V{};
     double floorLength=std::sqrt(dot(floorAxis,floorAxis));
     flightFloorOn=floorValid && floorLength>.5 && std::abs(g[3])<1e6f;
     flightFloorAxis=flightFloorOn ? scaled(floorAxis,1/floorLength) : V{};
     flightFloorLimit=flightFloorOn ? g[3] : 0;
     if(fullSpeed>1e-9)flightDirection=scaled(velocity,1/fullSpeed);
     flightTargetSpeed=valid ? clampTo(q[0],0,maxFlightSpeed) : 0;
     flightDecay=valid ? clampTo(q[1],0,50) : 0;
     flightTurnDecay=valid ? clampTo(q[2],0,50) : 0;
     flightGravity=valid && flightFloorOn ? clampTo(q[4],-200,200) : 0;
     const bool reload=epoch!=flightEpoch || !flightLoaded;
     flightEpoch=epoch;flightLoaded=true;
     if(reload || flightDecay<=0)flightSpeed=speed;
     if(reload || flightTurnDecay<=0)flightSpin=spin;
     if(reload || flightGravity==0)flightFall=valid && flightFloorOn ? clampTo(q[3],-1000,1000) : 0;
   }
 }
 flightMoving=now-static_cast<DWORD>(flightStamp)<=deadFlightMs &&
   (flightSpeed>1e-6 || std::abs(flightFall)>1e-6 || flightGravity!=0 || std::abs(flightSpin)>1e-9);
}
// Moves and turns `applied` by the time since the last pose of any device (at most 100 ms, so a stalled driver never lurches). The frames the apps see are
// the flip's of `applied`, so the movement is taken back through the flip; the turn is about the pivot device's own (unmodified) position, which moves along.
void stepFlight(DWORD now){
 const double t=flightClock();
 if(!flightMoving){flightLast=-1;flightHasPivot=false;flightVelocity={};flightRate=0;return;}
 const double last=flightLast;
 flightLast=t;
 flightHasPivot=false;
 const int device=flightPivotDevice>=1 && flightPivotDevice<=64 ? static_cast<int>(flightPivotDevice)-1 : -1; // no signed overflow for LONG_MIN
 if(device>=0 && device<64 && rawPositionTimes[device] && now-rawPositionTimes[device]<=300){flightPivot=rawPositions[device];flightHasPivot=true;}
 else if(headTime && now-headTime<=300){flightPivot=headset;flightHasPivot=true;}
 const double seconds=(std::min)(t-last,maxFlightStep);
 if(last>=0 && seconds>0){
   const Q undo=inverse(flipFrame.rotation);
   // An update older than 250 ms fades the speed and the turn out (e^-8t) instead of cutting them: a stalled app slows the user down smoothly, whatever the decay says.
   const bool stale=now-static_cast<DWORD>(flightStamp)>staleFlightMs;
   const double fade=stale ? std::exp(-staleFade*seconds) : 1,fadeMean=stale ? (1-fade)/(staleFade*seconds) : 1;
   double distance=flightSpeed*seconds;
   if(flightDecay>0 && flightSpeed>flightTargetSpeed){
     const double remaining=std::exp(-flightDecay*seconds);
     distance=flightTargetSpeed*seconds+(flightSpeed-flightTargetSpeed)*-std::expm1(-flightDecay*seconds)/flightDecay; // expm1: a tiny decay still gives the coast distance, like coast()
     flightSpeed=flightTargetSpeed+(flightSpeed-flightTargetSpeed)*remaining;
   }
   distance*=fadeMean;flightSpeed*=fade;
   V step=scaled(flightDirection,distance);
   if(flightFloorOn){
     // A stale update fades the fall out like the speed, without more gravity (else the fall speeds up for 1.5 s, then stops dead).
     if(stale){
       step=step+scaled(flightFloorAxis,flightFall*seconds*fadeMean);
       flightFall*=fade;
     }else{
       step=step+scaled(flightFloorAxis,flightFall*seconds+.5*flightGravity*seconds*seconds);
       flightFall=clampTo(flightFall+flightGravity*seconds,-maxFlightSpeed,maxFlightSpeed); // the app's gravity under one epoch must not grow the fall without bound
     }
   }
   applied.translation=applied.translation+rotate(undo,step);
   flightTotal=flightTotal+step;
   double angle=flightSpin*seconds;
   if(flightTurnDecay>0){
     const double remaining=std::exp(-flightTurnDecay*seconds);
     angle=flightSpin*-std::expm1(-flightTurnDecay*seconds)/flightTurnDecay;
     flightSpin*=remaining;
   }
   angle*=fadeMean;flightSpin*=fade;
   if(flightHasPivot && angle!=0){
     const Q turn=fromVector(scaled(rotate(undo,flightAxis),angle));
     const Transform previous=applied;
     applied.rotation=unit(mul(turn,previous.rotation));
     applied.translation=previous.translation+rotate(previous.rotation,flightPivot)-rotate(applied.rotation,flightPivot);
   }
   if(flightFloorOn){
     // Landing: the movement flight has added stops at the floor the app gave (the app keeps asking for the velocity, the driver keeps the user from sinking below).
     const double height=dot(flightTotal,flightFloorAxis);
     if(height<flightFloorLimit){
       const V lift=scaled(flightFloorAxis,flightFloorLimit-height);
       applied.translation=applied.translation+rotate(undo,lift);
       flightTotal=flightTotal+lift;
       if(flightFall<0)flightFall=0;
     }
   }
   if(flightSpeed<1e-5)flightSpeed=0;
   if(std::abs(flightSpin)<1e-7)flightSpin=0;
 }
 flightVelocity=scaled(flightDirection,flightSpeed);
 if(flightFloorOn)flightVelocity=flightVelocity+scaled(flightFloorAxis,flightFall);
 flightRate=flightSpin;
}

// The headset poses of the last moments with the offset in force then. A streamed frame was drawn for an older pose than the newest one, and with Flight Mode
// moving at tens of metres per second the two differ by far more than a head movement, so the display correction matches a frame against them.
// Only against the last headWindow seconds: a frame is drawn for a pose a few frames old, and looking left and right brings the head back to where it was
// seconds ago. While the space still turns (a tilt let go with spin resistance 0) such an old match carried that old offset and the view jumped by degrees.
// Within it an older pose must also fit clearly better than a newer one: the head coming back a tenth of a second later fits a frame drawn ahead of the
// newest pose about as well, and took that older offset (a half-degree jump at 3 deg/s of spin). Flight's older pose still wins by its position (metres off).
struct HeadSample {Transform scene; Q orientation; V headset; double time;};
constexpr unsigned headHistory=256;
constexpr double headWindow=.2;
double agePenalty(double seconds){const double steps=seconds/.05;return .004*steps*steps;}
HeadSample headSamples[headHistory];
unsigned headWritten{};

using PoseFn=void(*)(void*,uint32_t,const vr::DriverPose_t&,uint32_t);
PoseFn original[2]{};
void* targets[2]{};

struct PoseSample {
 double arrival, poseOffset;
 uint32_t device;
 V incoming, outgoing, sceneOffset;
 Q sceneRotation;
};
constexpr unsigned sampleLimit=4096;
PoseSample samples[sampleLimit];
unsigned sampleCount{};
bool captureFinished{};

// Pose sync (streamed headsets only). SteamVR keeps a device's pose until its next update, and the offset (`scene`) changes between updates, so in one rendered frame the headset and a
// tracker could carry offsets from different moments and the tracker looks doubled in a fast drag. While the headset pose is fresh, every other device is therefore rewritten with
// the offset of the last headset update (`latched`). A device that updated before that headset update still holds the old offset inside SteamVR until its next update, so its last
// pose is sent again with the new one (a ResendBatch, filled under the lock and sent by submit() after the headset's own pose, with no lock held).
struct PoseSource {void* host; int slot;}; // which host object and hook slot a pose came through
struct Remembered {vr::DriverPose_t pose; void* host; int slot; double time; uint32_t sequence; Transform applied; bool seen;}; // pose is the incoming one, before any rewrite
struct ResendEntry {uint32_t index; void* host; int slot; uint32_t sequence; vr::DriverPose_t pose;};
struct ResendBatch {ResendEntry entries[63]; int count=0;}; // devices 1..63; entries stay uninitialized (this lives on the stack of every headset pose update)
Transform latched;
bool latchValid{};
Remembered remembered[64]{};
std::atomic<uint32_t> sequences[64]; // bumped by process() on every normal update of a device: a re-send is dropped when a newer pose of the device went out meanwhile
std::atomic<uint32_t> syncRounds{},syncSent{},syncSkipped{};
std::atomic<DWORD> syncLogTime{};
void resetPoseSync(){latched={};latchValid=false;for(auto& r:remembered){r.seen=false;r.host=nullptr;}} // call with poseLock held
bool sameTransform(const Transform& a,const Transform& b){
 return a.rotation.w==b.rotation.w && a.rotation.x==b.rotation.x && a.rotation.y==b.rotation.y && a.rotation.z==b.rotation.z &&
        a.translation.x==b.translation.x && a.translation.y==b.translation.y && a.translation.z==b.translation.z;
}
// What every non-headset pose goes through, and a re-send too: the device's frame moves by `offset` (plus the flight velocity, which a re-send never has).
void rewriteDevice(vr::DriverPose_t& p,const Transform& offset,V flightLinear={},V flightAngular={}){
 const Q world=unit(p.qWorldFromDriverRotation);
 const V translation=readVec(p.vecWorldFromDriverTranslation);
 p.qWorldFromDriverRotation=unit(mul(offset.rotation,world));
 {
   const Q driverFrame=inverse(p.qWorldFromDriverRotation);
   V linear=rotate(driverFrame,flightLinear),angular=rotate(inverse(unit(mul(p.qWorldFromDriverRotation,p.qRotation))),flightAngular);
   p.vecVelocity[0]+=linear.x;p.vecVelocity[1]+=linear.y;p.vecVelocity[2]+=linear.z;
   p.vecAngularVelocity[0]+=angular.x;p.vecAngularVelocity[1]+=angular.y;p.vecAngularVelocity[2]+=angular.z;
 }
 V t=rotate(offset.rotation,translation)+offset.translation;
 p.vecWorldFromDriverTranslation[0]=t.x;p.vecWorldFromDriverTranslation[1]=t.y;p.vecWorldFromDriverTranslation[2]=t.z;
}

void process(uint32_t index,vr::DriverPose_t& p,bool capture=false,const PoseSource* source=nullptr,ResendBatch* resend=nullptr){
 if(resend)resend->count=0;
 std::lock_guard<std::mutex> guard(poseLock);
 if(!channel)return;
 InterlockedIncrement(index==0 ? &channel->hmdPoseUpdates : &channel->otherPoseUpdates);
 DWORD now=GetTickCount();
 const double clockNow=flightClock(); // every dt below comes from this clock; `now` is only for the heartbeat, freshness and timeout checks
 if(index>0 && index<64){ // the pose as it came in, so pose sync can send it again with a newer offset
   Remembered& r=remembered[index];
   r.pose=p;r.host=source ? source->host : nullptr;r.slot=source ? source->slot : 0;r.time=clockNow;r.sequence=sequences[index].fetch_add(1)+1;r.seen=true;
 }
 const int cmd=channel->command;
 readFlip(now);
 if(cmd==0 || now-static_cast<DWORD>(channel->heartbeat)>2000){previousGlide={};previousSpin={};applied={};heldDevice=-1;suppress=false;glideVelocity={};angularVelocity={};gravitySpeed=0;flightTotal={};}
 else if(cmd<16){
   if(cmd==3 && heldDevice>=0)applied=beforeHold;
   if(cmd>=0 || (heldDevice>=0 && clockNow-handSample>.12)){glideVelocity={};angularVelocity={};gravitySpeed=0;}
   if(cmd<0 && heldDevice>=0 && clockNow-handSample<=.12){
     glideVelocity=glideVelocity+previousGlide;
     angularVelocity=angularVelocity+previousSpin;
   }
   previousGlide={};previousSpin={};
   if(cmd<0 && index==0 && p.poseIsValid && p.deviceIsConnected){
     double seconds=clampTo(clockNow-glideTime,0,.1);
     coastRotation(applied,rotationPivot,angularVelocity,channel->spinResistance,seconds);
     coast(applied,glideVelocity,-1-cmd,seconds);
     V normal{channel->floorX,channel->floorY,channel->floorZ};
     Q frame=unit(p.qWorldFromDriverRotation);
     V raw=readVec(p.vecWorldFromDriverTranslation)+rotate(frame,readVec(p.vecPosition));
     for(int i=0;i<channel->wallCount && i<4;++i){
       const auto& wall=channel->walls[i];
       V inward{wall[0],wall[1],wall[2]};
       double approach=dot(glideVelocity,inward);
       double distance=dot(applied.translation+rotate(applied.rotation,raw),inward)-wall[3];
       if(distance<=0 && approach<0){
         double penetration=(std::min)(-distance,-approach*seconds);
         applied.translation=applied.translation+scaled(inward,2*penetration);
         glideVelocity=glideVelocity-scaled(inward,2*approach);
       }
     }
     double acceleration= -9.80665*channel->gravity/100.0;
     applied.translation=applied.translation+scaled(normal,(gravitySpeed+.5*acceleration*seconds)*seconds);
     gravitySpeed+=acceleration*seconds;
     double height=dot(applied.translation+rotate(applied.rotation,raw),normal)-channel->floorOffset;
     double speed=dot(glideVelocity,normal)+gravitySpeed;
     double floor=channel->bounce ? channel->bounceOffset : dot(raw,normal)-channel->floorOffset;
     bool belowFloor=(channel->bounce || channel->gravity>0) && height<=floor && speed<0;
     bool aboveCeiling=channel->ceiling>0 && height>=channel->ceiling && speed>0;
     if(belowFloor || aboveCeiling){
       double boundary=belowFloor ? floor : channel->ceiling;
       bool rebound=aboveCeiling || channel->bounce;
       applied.translation=applied.translation+scaled(normal,boundary-height);
       // Discard overshoot and the extra acceleration accumulated past contact.
       double excess=(std::max)(0.0,2*acceleration*(height-boundary));
       double impactSpeed=std::sqrt((std::max)(0.0,speed*speed-excess));
       double reflection=0;
       if(rebound){
         if(cmd==-1 && impactSpeed>1e-6)reflection=-impactSpeed/std::abs(speed);
         else if(impactSpeed>.12)reflection=-.95*impactSpeed/std::abs(speed);
       }
       glideVelocity=glideVelocity+scaled(normal,(reflection-1)*dot(glideVelocity,normal));
       gravitySpeed*=reflection;
     }
   }
   if(index==0 || heldDevice>=0)glideTime=clockNow;
   heldDevice=-1;suppress=false;
 }
 Q world=unit(p.qWorldFromDriverRotation);
 V translation=readVec(p.vecWorldFromDriverTranslation);
 if(index<64){
   rawPositionTimes[index]=p.poseIsValid && p.deviceIsConnected ? now : 0;
   if(rawPositionTimes[index])rawPositions[index]=translation+rotate(world,readVec(p.vecPosition));
 }
 if(index==0 && p.poseIsValid && p.deviceIsConnected){
   headOrientation=unit(mul(world,p.qRotation)); headset=translation+rotate(world,readVec(p.vecPosition)); headTime=now; channel->active=now;
   static LONG lastReplay{};
   LONG seq=channel->replaySequence;
   if(cmd==4 && !(seq&1) && seq!=lastReplay && now-static_cast<DWORD>(channel->heartbeat)<=2000){
     MemoryBarrier();
     auto r=channel->replayRotation;
     Q target{r[3],r[0],r[1],r[2]};
     MemoryBarrier();
     if(seq==channel->replaySequence){
       Q next=unit(mul(target,inverse(headOrientation)));
       applied.translation=applied.translation+rotate(applied.rotation,headset)-rotate(next,headset);
       applied.rotation=next;
       lastReplay=seq;
     }
   }
 }
 readFlight(now,cmd);
 stepFlight(now);
 if(cmd>=16 && now-static_cast<DWORD>(channel->heartbeat)<=2000 && index==static_cast<unsigned>((cmd-16)%64)){
   if(!p.poseIsValid || !p.deviceIsConnected || !headTime || now-headTime>300){
     heldDevice=-1;suppress=true;glideVelocity={};angularVelocity={};gravitySpeed=0;previousGlide={};previousSpin={};
     
   }else if(!suppress){
     Q physical=unit(mul(world,p.qRotation));
          V hand=translation+rotate(world,readVec(p.vecPosition));
     const double brake=channel->brake*.12;
     if(heldDevice!=int(index)){
       V normal{channel->floorX,channel->floorY,channel->floorZ};
       previousGlide=channel->brake<100 ? glideVelocity+scaled(normal,gravitySpeed) : V{};
       previousSpin=channel->brake<100 ? angularVelocity : V{};
       previousPivot=rotationPivot;
       initial=physical;beforeHold=applied;heldDevice=int(index);previousHand=hand;
       glideVelocity={};angularVelocity={};gravitySpeed=0;sampledHandRotation=physical;handSample=clockNow;planeRate={};rotationDebt={1,0,0,0};
     }
     double driftSeconds=clampTo(clockNow-glideTime,0,.1);
     if(driftSeconds>0){
       coastRotation(applied,previousPivot,previousSpin,0,driftSeconds,brake);
       coast(applied,previousGlide,0,driftSeconds,brake);
       if(brake>0 && dot(previousGlide,previousGlide)<=.0004)previousGlide={};
       if(brake>0 && dot(previousSpin,previousSpin)<=.0004)previousSpin={};
     }
     Q delta=unit(mul(physical,inverse(initial)));
     const bool rotationOnly=(cmd-16)>=32768;
     const bool planeSteering=(cmd-16)>=65536;
     // Flight's Rotation smoothing (0-100, 0 = none) low-passes the turn with tau = .004*smoothing seconds.
     const LONG smoothing=(std::min)((std::max)(static_cast<LONG>(channel->smoothing),0L),100L);
     const double seconds=clampTo(clockNow-handSample,0,.06);
     const double follow=smoothing>0 ? -std::expm1(-seconds/(.004*smoothing)) : 1.0;
     const bool smoothedTurn=planeSteering || (rotationOnly && smoothing>0);
     if(planeSteering){
       V deflection=angularStep(delta);
       double angle=std::sqrt(dot(deflection,deflection));
       double rate=(std::min)(2.4,(std::max)(0.0,angle-.045)*2.0);
       V target=angle>1e-8 ? scaled(deflection,rate/angle) : V{};
       planeRate=planeRate+scaled(target-planeRate,follow);
       delta=fromVector(scaled(planeRate,seconds));
     }else if(rotationOnly && smoothing>0){
       // Direct 3D Flight: the controller's rotation is queued and applied through the same low-pass.
       rotationDebt=unit(mul(rotationDebt,delta));
       delta=fromVector(scaled(angularStep(rotationDebt),follow));
       rotationDebt=unit(mul(inverse(delta),rotationDebt));
     }
     Transform previous=applied;
     applied.rotation=unit(mul(previous.rotation,delta));
     if(!planeSteering)initial=physical;
     int pivotDevice=channel->pivotDevice-1;
     V pivot=previousHand;
     if(pivotDevice>=0 && pivotDevice<64 && pivotDevice!=int(index) &&
        rawPositionTimes[pivotDevice] && now-rawPositionTimes[pivotDevice]<=300)
       pivot=rawPositions[pivotDevice];
     rotationPivot=pivotDevice>=0 && pivotDevice!=int(index) ? pivot : hand;
     V handMotion=rotationOnly ? V{} : previousHand-hand;
     applied.translation=previous.translation+rotate(previous.rotation,pivot)-rotate(applied.rotation,pivot)
       +rotate(applied.rotation,handMotion);
     V pull=rotate(previous.rotation,handMotion);
     double multiplier=((cmd-16)/64+1)*.25;
     if(channel->accelerationSteps>0){
       V velocity=readVec(p.vecVelocity);
       double speed=std::hypot(std::hypot(velocity.x,velocity.y),velocity.z);
       if(std::isfinite(speed))multiplier*=1+.75*(std::min)(speed,3.0)*(channel->accelerationSteps*.25);
     }
     applied.translation=applied.translation+V{pull.x*(multiplier-1),pull.y*(multiplier-1),pull.z*(multiplier-1)};
     pull={pull.x*multiplier,pull.y*multiplier,pull.z*multiplier};
     const double elapsed=(clockNow-handSample)*1000.0; // milliseconds
     if(elapsed>=.5){ // a gap under half a millisecond is a burst of poses, with no speed in it (and the sample time stays, so the next one covers it)
       double blend=-std::expm1(-elapsed/35.0);
       double scale=1000.0*blend/elapsed;
       // Momentum follows the rotation actually applied. With plane steering (3D Flight) a steady tilt keeps turning while
       // the hand barely moves, so measuring the hand's own rotation would leave no momentum to coast with on release.
       V spin=rotate(previous.rotation,angularStep(smoothedTurn ? delta : unit(mul(physical,inverse(sampledHandRotation)))));
       angularVelocity=scaled(angularVelocity,1-blend)+scaled(spin,scale);
       sampledHandRotation=physical;
       handSample=clockNow;
       glideVelocity={glideVelocity.x*(1-blend)+pull.x*scale,glideVelocity.y*(1-blend)+pull.y*scale,glideVelocity.z*(1-blend)+pull.z*scale};
     }
     previousHand=hand;glideTime=clockNow;
   }
 }

 if(index==0 && p.poseIsValid && p.deviceIsConnected){
   InterlockedIncrement(&channel->poseSequence);
   const double values[]={applied.translation.x,applied.translation.y,applied.translation.z,
                          applied.rotation.x,applied.rotation.y,applied.rotation.z,applied.rotation.w};
   for(int i=0;i<7;++i)channel->poseOffset[i]=static_cast<float>(values[i]);
   InterlockedIncrement(&channel->poseSequence);
   InterlockedIncrement(&channel->flightOffsetSequence);
   channel->flightOffset[0]=static_cast<float>(flightTotal.x);channel->flightOffset[1]=static_cast<float>(flightTotal.y);channel->flightOffset[2]=static_cast<float>(flightTotal.z);
   InterlockedIncrement(&channel->flightOffsetSequence);
 }
 if(capture && !captureFinished && cmd>=16 && heldDevice>=0 && sampleCount<sampleLimit &&
    p.deviceIsConnected && p.poseIsValid){
   LARGE_INTEGER tick{},frequency{};
   QueryPerformanceCounter(&tick);
   QueryPerformanceFrequency(&frequency);
   V raw=translation+rotate(world,readVec(p.vecPosition));
   samples[sampleCount++]={double(tick.QuadPart)/frequency.QuadPart,p.poseTimeOffset,index,
     raw,rotate(applied.rotation,raw)+applied.translation,applied.translation,applied.rotation};
 }
 const Transform scene=compose(flipFrame,applied);
 const bool valid=p.poseIsValid && p.deviceIsConnected;
 if(index==0 && valid)headSamples[headWritten++%headHistory]={scene,headOrientation,headset,flightClock()};
 // Pose sync: only with a streamed headset whose pose is fresh (headTime was just set for a valid headset update). Otherwise every device gets `scene` as before.
 const bool sync=channel->requiresDisplayCorrection && headTime && now-headTime<=100;
 bool latchChanged=false;
 if(!sync)latchValid=false;
 else if(index==0 && valid){latchChanged=!latchValid || !sameTransform(latched,scene);latched=scene;latchValid=true;}
 const Transform& offset=index!=0 && latchValid ? latched : scene; // the offset this device is rewritten with (the headset always uses `scene`)
 if(index>0 && index<64)remembered[index].applied=offset;
 if(latchChanged && resend){
   // Devices that updated before this headset update still hold the old offset in SteamVR: send their last pose again with the new one.
   for(unsigned i=1;i<64;++i){
     Remembered& r=remembered[i];
     const double age=clockNow-r.time;
     if(!r.seen || age<0 || age>.1 || !r.pose.poseIsValid || !r.pose.deviceIsConnected || sameTransform(r.applied,latched))continue;
     ResendEntry& entry=resend->entries[resend->count++];
     entry.index=i;entry.host=r.host;entry.slot=r.slot;entry.sequence=r.sequence;entry.pose=r.pose;
     rewriteDevice(entry.pose,latched);
     entry.pose.poseTimeOffset-=age; // SteamVR then knows how old this pose really is
     r.applied=latched;
   }
 }
 if(!flightMoving && offset.rotation.w==1 && offset.rotation.x==0 && offset.rotation.y==0 && offset.rotation.z==0 &&
    offset.translation.x==0 && offset.translation.y==0 && offset.translation.z==0)return;
 // What Flight Mode adds to this device's motion in the frame the apps see: the space's velocity plus the turn about the pivot. SteamVR predicts a pose from the
 // velocity it is given (and never derives one from the offset changing), so without this a frame drawn between two poses is drawn where the device was.
 // Not with a streamed headset: its frames are drawn for the pose SteamVR predicted, and a pose pushed ahead by tens of metres per second no longer matches any pose
 // the display correction remembers (no frame is corrected, the runtime warps the uncorrected pose, and with no frame matched the app switches the driver features off).
 // Without it the frame is drawn for the pose of the last update, which the correction restores exactly; the picture then just trails by the update's age, evenly.
 V flightLinear{},flightAngular{};
 if(flightMoving && p.poseIsValid && !channel->requiresDisplayCorrection){
   V point=rotate(scene.rotation,index==0 ? headset : translation+rotate(world,readVec(p.vecPosition)))+scene.translation;
   flightAngular=scaled(flightAxis,flightRate);
   flightLinear=flightVelocity;
   if(flightHasPivot)flightLinear=flightLinear+cross(flightAngular,point-(rotate(scene.rotation,flightPivot)+scene.translation));
 }
 if(index==0){
   if(!p.poseIsValid || !p.deviceIsConnected)return;
   Q local=unit(mul(mul(inverse(world),scene.rotation),world));
   p.qRotation=unit(mul(local,p.qRotation));
   V position=rotate(inverse(world),rotate(scene.rotation,headset)+scene.translation-translation);
   p.vecPosition[0]=position.x;p.vecPosition[1]=position.y;p.vecPosition[2]=position.z;
   // Linear motion is in the driver's world frame and turns with the offset. Angular motion is in the headset's own frame, which the offset
   // leaves alone: turning it too made SteamVR predict a head turn the wrong way once the space was rolled over (upside down, looking left/right shook).
   for(double* vector : {p.vecVelocity,p.vecAcceleration}){
     V rotated=rotate(local,readVec(vector));
     vector[0]=rotated.x;vector[1]=rotated.y;vector[2]=rotated.z;
   }
   const Q driverFrame=inverse(world);
   V linear=rotate(driverFrame,flightLinear),angular=rotate(inverse(unit(mul(world,p.qRotation))),flightAngular);
   p.vecVelocity[0]+=linear.x;p.vecVelocity[1]+=linear.y;p.vecVelocity[2]+=linear.z;
   p.vecAngularVelocity[0]+=angular.x;p.vecAngularVelocity[1]+=angular.y;p.vecAngularVelocity[2]+=angular.z;
   return;
 }
 rewriteDevice(p,offset,flightLinear,flightAngular);
}
// Sends the batch of a headset update (right after the headset's own pose, with no lock held: vrserver may call back into this driver). A device whose newer pose already went out
// (its sequence moved on) is skipped, since that pose carries the new offset anyway. Entries without a host (unit tests) are never sent.
void sendAgain(const ResendBatch& batch){
 for(int i=0;i<batch.count;++i){
   const ResendEntry& entry=batch.entries[i];
   if(!entry.host || entry.slot<0 || entry.slot>1 || !original[entry.slot])continue;
   if(sequences[entry.index].load()==entry.sequence){original[entry.slot](entry.host,entry.index,entry.pose,sizeof(vr::DriverPose_t));++syncSent;}
   else ++syncSkipped;
 }
 ++syncRounds;
}
// At most one line every 30 s, and only when something was re-sent (called on headset updates, outside any lock).
void logPoseSync(DWORD now){
 DWORD last=syncLogTime.load();
 if(now-last<30000 || !syncSent.load() || !syncLogTime.compare_exchange_strong(last,now))return;
 char line[160];
 const uint32_t rounds=syncRounds.exchange(0),sent=syncSent.exchange(0),skipped=syncSkipped.exchange(0);
 std::snprintf(line,sizeof line,"OVR Space Control: pose sync, %u rounds, %u poses re-sent, %u skipped in 30 s",rounds,sent,skipped);
 if(vr::VRDriverContext() && vr::VRDriverLog())vr::VRDriverLog()->Log(line); // no context in the unit tests
}
// The headset's pose: the only update that can fill a batch. Kept out of submit() (never inlined) so the batch's 22 KB of stack is paid once per frame, not on every device pose.
template<int Slot> __declspec(noinline) void submitHeadset(void* host,const vr::DriverPose_t& incoming,uint32_t size){
 auto pose=incoming;
 const PoseSource source{host,Slot};
 ResendBatch batch;
 process(0,pose,true,&source,&batch);
 original[Slot](host,0,pose,size);
 if(batch.count)sendAgain(batch);
 logPoseSync(GetTickCount());
}
template<int Slot> void submit(void* host,uint32_t index,const vr::DriverPose_t& incoming,uint32_t size){
 if(size!=sizeof(vr::DriverPose_t)){original[Slot](host,index,incoming,size);return;}
 if(index==0){submitHeadset<Slot>(host,incoming,size);return;}
 auto pose=incoming;
 const PoseSource source{host,Slot};
 process(index,pose,true,&source);
 original[Slot](host,index,pose,size);
}
using EyeLayer=vr::IVRDriverDirectModeComponent::SubmitLayerPerEye_t;
using LayerFn=void(*)(void*,const EyeLayer(&)[2]);
using AddFn=bool(*)(void*,const char*,vr::ETrackedDeviceClass,vr::ITrackedDeviceServerDriver*);
LayerFn originalLayer{};
AddFn originalAdd[2]{};
void* layerTarget{};
void* addTargets[2]{};
void* displayComponent{};

V column(const vr::HmdMatrix34_t& m,int i){return {m.m[0][i],m.m[1][i],m.m[2][i]};}
double normSquared(V v){return v.x*v.x+v.y*v.y+v.z*v.z;}
double poseError(const vr::HmdMatrix34_t& pose,Q orientation,V position){
 return normSquared(column(pose,0)-rotate(orientation,{1,0,0}))+
        normSquared(column(pose,1)-rotate(orientation,{0,1,0}))+
        normSquared(column(pose,3)-position);
}
void physicalFrame(vr::HmdMatrix34_t& pose,const Transform& scene){
 for(int i=0;i<4;++i){
   V axis=column(pose,i);
   if(i==3)axis=axis-scene.translation;
   V physical=rotate(inverse(scene.rotation),axis);
   pose.m[0][i]=float(physical.x);pose.m[1][i]=float(physical.y);pose.m[2][i]=float(physical.z);
 }
}
void submitDisplay(void* component,const EyeLayer(&incoming)[2]){
 EyeLayer outgoing[2]={incoming[0],incoming[1]};
 {
   std::lock_guard<std::mutex> guard(poseLock);
   if(component==displayComponent && channel)InterlockedIncrement(&channel->displaySubmits);
   if(component==displayComponent && channel && GetTickCount()-headTime<300){
     const Transform latest=compose(flipFrame,applied);
     const double now=flightClock();
     for(auto& eye:outgoing){
       Transform scene=latest;
       double transformed=poseError(eye.mHmdPose,unit(mul(scene.rotation,headOrientation)),rotate(scene.rotation,headset)+scene.translation);
       for(unsigned i=0;i<headHistory && i<headWritten;++i){
         const HeadSample& sample=headSamples[i];
         const double sampleAge=now-sample.time;
         if(sampleAge<0 || sampleAge>headWindow)continue;
         double error=poseError(eye.mHmdPose,unit(mul(sample.scene.rotation,sample.orientation)),rotate(sample.scene.rotation,sample.headset)+sample.scene.translation)+agePenalty(sampleAge);
         if(error<transformed){transformed=error;scene=sample.scene;}
       }
       if(transformed<.2){
         channel->displayFrame=GetTickCount();
         InterlockedIncrement(&channel->displayMatched);
         if(transformed<poseError(eye.mHmdPose,headOrientation,headset)){
           physicalFrame(eye.mHmdPose,scene);
           InterlockedIncrement(&channel->displayCorrected);
         }
       }
     }
   }
 }
 originalLayer(component,outgoing);
}
HMODULE moduleForAddress(void* address){
 HMODULE module{};
 GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                    reinterpret_cast<LPCWSTR>(address),&module);
 return module;
}

const char* streamingDisplay(HMODULE module){
 if(!module)return nullptr;
 if(module==GetModuleHandleW(L"driver_vrlink.dll"))return "OVR Space Control: Steam Link display pose correction connected";
 if(module==GetModuleHandleW(L"driver_oculus.dll") || module==GetModuleHandleW(L"driver_oculus_legacy.dll"))
   return "OVR Space Control: Oculus display pose correction connected";
 return nullptr;
}

// File name (without folder) of the DLL that contains an address, for the diagnostics block.
void moduleName(HMODULE module,char (&out)[64]){
 out[0]=0;
 char path[MAX_PATH]{};
 if(!module || !GetModuleFileNameA(module,path,MAX_PATH))return;
 const char* name=path;
 for(const char* c=path;*c;++c)if(*c=='\\' || *c=='/')name=c+1;
 std::strncpy(out,name,63);out[63]=0;
}

// Thumbsticks. Every scalar input component created as a thumbstick axis (/input/joystick/x and y: Touch, Windows MR, Pico; /input/thumbstick/x and y: Index)
// is remembered by handle; trackpads (Vive wands, Index's /input/trackpad/x) are left alone. What is forwarded for an axis: 0 while the app holds the stick lock,
// else the left/right axis negated while the app asks for it (Australian mode), else the real value. Both only count while the app's heartbeat is alive.
// Fields of an entry other than `handle` are guarded by poseLock; `handle` and stickUsed are also read without a lock (the hot path), so an entry is filled completely before stickUsed grows.
constexpr int stickSlots=32;
struct StickAxis{
 volatile LONG64 handle; vr::PropertyContainerHandle_t container; int axis; // axis: 0 = x (left/right), 1 = y (up/down)
 LONG device; int rawIndex; // tracked device index + 1 (0 = not resolved yet); index into channel->stickRaw (-1 = none)
 float raw, sent; bool hasSent; // raw: last value the source driver sent; sent: last value forwarded to vrserver
 void* input; int slot; LONG epoch; // input object and trampoline slot of the last update; stickEpoch when `sent` was computed
};
StickAxis stickAxes[stickSlots]{};
volatile LONG stickUsed{};
LONG stickWrites{};
std::mutex stickLock; // lock order: stickLock, then poseLock
// Cached app state: bit 1 = invert, bit 2 = block, both only while the heartbeat is alive. stickEpoch counts every change of it, so a stick whose driver goes quiet can be caught up later.
volatile LONG stickState{}, stickEpoch{};
DWORD stickResolveTime{};
// 0 = left/right, 1 = up/down, -1 = not a thumbstick axis.
int stickAxisOf(const char* name){
 if(!name)return -1;
 if(!std::strcmp(name,"/input/joystick/x") || !std::strcmp(name,"/input/thumbstick/x"))return 0;
 if(!std::strcmp(name,"/input/joystick/y") || !std::strcmp(name,"/input/thumbstick/y"))return 1;
 return -1;
}
float stickForward(int axis,float raw){
 const LONG state=stickState;
 if(state&2)return 0.f;
 return axis==0 && (state&1) ? 0.f-raw : raw;
}
// Writes one axis of its device's stickRaw entry (the value the apps would get without the block). Needs poseLock.
void publishStick(const StickAxis& axis){
 if(!channel || axis.rawIndex<0 || axis.rawIndex>=8 || !axis.device)return;
 InterlockedIncrement(&channel->stickRawSequence);
 MemoryBarrier();
 StickRaw& entry=channel->stickRaw[axis.rawIndex];
 entry.device=axis.device;
 const float value=axis.axis==0 && (stickState&1) ? 0.f-axis.raw : axis.raw;
 if(axis.axis==0)entry.x=value;else entry.y=value;
 MemoryBarrier();
 InterlockedIncrement(&channel->stickRawSequence);
}
// Needs poseLock. Recomputes the cached state from the channel; a change starts a new epoch, and a changed invert bit republishes every x value.
void refreshStickState(){
 LONG state=0;
 if(channel && GetTickCount()-static_cast<DWORD>(channel->heartbeat)<=2000){
   if(channel->stickInvert)state|=1;
   if(channel->stickBlock)state|=2;
 }
 const LONG changed=state^stickState;
 if(!changed)return;
 stickState=state;
 InterlockedIncrement(&stickEpoch);
 if(changed&1)for(LONG i=0;i<stickUsed;++i)if(stickAxes[i].handle && stickAxes[i].axis==0)publishStick(stickAxes[i]);
}
void resetSticks(){
 std::lock_guard<std::mutex> guard(stickLock);
 std::lock_guard<std::mutex> state(poseLock);
 stickUsed=0;stickWrites=0;stickState=0;stickEpoch=0;stickResolveTime=0;
 std::memset(stickAxes,0,sizeof stickAxes);
}
// Returns true when the handle was not known yet. Handles are global to the driver: the same table serves every IVRDriverInput version.
// A handle created again (a reconnected controller) keeps its entry but gets the new container and is resolved to its device again.
bool noteScalar(const char* name,vr::VRInputComponentHandle_t handle,vr::PropertyContainerHandle_t container){
 const int axis=stickAxisOf(name);
 if(axis<0)return false;
 bool added=false;
 std::lock_guard<std::mutex> guard(stickLock);
 std::lock_guard<std::mutex> state(poseLock);
 StickAxis* entry=nullptr;
 for(LONG i=0;i<stickUsed && !entry;++i)if(static_cast<vr::VRInputComponentHandle_t>(stickAxes[i].handle)==handle)entry=&stickAxes[i];
 if(!entry){
   // When the table is full the oldest entry is replaced: its handle is cleared first, so a reader never pairs the old handle with new fields.
   entry=&stickAxes[stickWrites++%stickSlots];
   entry->handle=0;
   MemoryBarrier();
   entry->axis=axis;
   added=true;
 }
 entry->container=container;entry->device=0;entry->rawIndex=-1;
 entry->raw=entry->sent=0;entry->hasSent=false;entry->input=nullptr;entry->slot=0;entry->epoch=0;
 MemoryBarrier();
 entry->handle=static_cast<LONG64>(handle);
 MemoryBarrier();
 if(added && stickUsed<stickSlots)stickUsed=stickWrites;
 if(channel){
   LONG xAxes=0;
   for(LONG i=0;i<stickUsed;++i)if(stickAxes[i].handle && stickAxes[i].axis==0)++xAxes;
   channel->stickHandleCount=xAxes;
 }
 return added;
}
// Gives each stick axis that has no device yet the tracked device whose property container it was created in. `lookup` is TrackedDeviceToPropertyContainer in vrserver;
// it is called with no lock held. Each resolved device gets one stickRaw entry (the first 8 devices; the others get none).
using DeviceContainerFn=vr::PropertyContainerHandle_t(*)(uint32_t);
void resolveStickDevices(DeviceContainerFn lookup){
 vr::PropertyContainerHandle_t wanted[stickSlots]{};
 LONG count;
 bool missing=false;
 {
   std::lock_guard<std::mutex> guard(poseLock);
   if(!channel)return;
   count=stickUsed;
   for(LONG i=0;i<count;++i){
     wanted[i]=stickAxes[i].handle && !stickAxes[i].device ? stickAxes[i].container : 0;
     missing=missing || wanted[i]!=0;
   }
 }
 if(!missing)return;
 vr::PropertyContainerHandle_t found[64];
 for(uint32_t device=0;device<64;++device)found[device]=lookup(device);
 std::lock_guard<std::mutex> guard(poseLock);
 if(!channel)return;
 for(LONG i=0;i<count && i<stickUsed;++i){
   StickAxis& axis=stickAxes[i];
   if(!wanted[i] || !axis.handle || axis.device || axis.container!=wanted[i])continue; // changed meanwhile: it is looked at again next time
   for(uint32_t device=0;device<64;++device){
     if(found[device]!=wanted[i])continue;
     axis.device=static_cast<LONG>(device)+1;
     int index=-1;
     for(int e=0;e<8 && index<0;++e)if(channel->stickRaw[e].device==axis.device)index=e;
     for(int e=0;e<8 && index<0;++e)if(channel->stickRaw[e].device==0)index=e;
     axis.rawIndex=index;
     publishStick(axis);
     break;
   }
 }
}
vr::PropertyContainerHandle_t stickLookup(uint32_t device){return vr::VRProperties()->TrackedDeviceToPropertyContainer(device);}
using CreateScalarFn=vr::EVRInputError(*)(void*,vr::PropertyContainerHandle_t,const char*,vr::VRInputComponentHandle_t*,vr::EVRScalarType,vr::EVRScalarUnits);
using UpdateScalarFn=vr::EVRInputError(*)(void*,vr::VRInputComponentHandle_t,float,double);
using GenericInterfaceFn=void*(*)(void*,const char*,vr::EVRInitError*);
// SteamVR serves several IVRDriverInput versions and every driver may be handed its own object (its own vtable or at least its own functions).
// In every version the first four entries are CreateBooleanComponent, UpdateBooleanComponent, CreateScalarComponent, UpdateScalarComponent
// (later versions only append or change the skeleton/pose/eye tracking entries after them), so entries 2 and 3 are hooked in every object we get to see,
// once per distinct address. Each hooked address takes the next trampoline of a small pool and keeps its own original pointer.
constexpr int inputPool=8;
CreateScalarFn originalCreateScalar[inputPool]{};
UpdateScalarFn originalUpdateScalar[inputPool]{};
void* createTargets[inputPool]{};
void* updateTargets[inputPool]{};
void* failedTargets[inputPool*2]{};
char inputSlotVersion[2][inputPool][24]{};
volatile LONG updateSeen[inputPool]{};
int createUsed{},updateUsed{},failedUsed{};
std::mutex inputHookLock;
GenericInterfaceFn originalGenericInterface{};
void* genericInterfaceTarget{};
bool inputLogging{};
void inputLog(const char* line){if(inputLogging)vr::VRDriverLog()->Log(line);}
template<int Slot> vr::EVRInputError createScalar(void* input,vr::PropertyContainerHandle_t container,const char* name,vr::VRInputComponentHandle_t* handle,vr::EVRScalarType type,vr::EVRScalarUnits units){
 vr::EVRInputError result=originalCreateScalar[Slot](input,container,name,handle,type,units);
 if(result==vr::VRInputError_None && handle && noteScalar(name,*handle,container) && inputLogging){
   char line[192];
   std::snprintf(line,sizeof line,"OVR Space Control: stick axis recorded: %s handle=%llu via %s",name,static_cast<unsigned long long>(*handle),inputSlotVersion[0][Slot]);
   inputLog(line);
 }
 return result;
}
// Hot path: no logging here, except the very first call of each hooked function (proves that updates really pass through it).
template<int Slot> vr::EVRInputError updateScalar(void* input,vr::VRInputComponentHandle_t handle,float value,double timeOffset){
 if(!updateSeen[Slot] && InterlockedExchange(&updateSeen[Slot],1)==0 && inputLogging){
   char line[128];
   std::snprintf(line,sizeof line,"OVR Space Control: stick update path active for %s",inputSlotVersion[1][Slot]);
   inputLog(line);
 }
 // One short scan of the used entries, no lock: finds this handle, and whether another axis last updated through this same input object still shows an older state of the lock.
 const LONG used=stickUsed,epoch=stickEpoch;
 LONG hit=-1;
 bool stale=false;
 for(LONG i=0;i<used;++i){
   const StickAxis& entry=stickAxes[i];
   if(static_cast<vr::VRInputComponentHandle_t>(entry.handle)==handle)hit=i;
   else if(input && entry.input==input && entry.slot==Slot && entry.epoch!=epoch && entry.hasSent)stale=true;
 }
 if(hit<0 && !stale)return originalUpdateScalar[Slot](input,handle,value,timeOffset);
 // Values to push are collected under the lock and sent after it is released: an original must never run while a lock is held.
 struct Push{vr::VRInputComponentHandle_t handle;float value;} pushes[stickSlots];
 int pushCount=0;
 float forward=value;
 {
   std::lock_guard<std::mutex> guard(poseLock);
   StickAxis* own=nullptr;
   if(hit>=0 && hit<stickUsed && static_cast<vr::VRInputComponentHandle_t>(stickAxes[hit].handle)==handle){
     own=&stickAxes[hit];
     refreshStickState();
     own->raw=value;
     publishStick(*own);
     forward=stickForward(own->axis,value);
     own->input=input;own->slot=Slot;own->sent=forward;own->hasSent=true;own->epoch=stickEpoch;
   }
   if(stale)for(LONG i=0;i<stickUsed;++i){
     StickAxis& entry=stickAxes[i];
     if(&entry==own || !entry.handle || !input || entry.input!=input || entry.slot!=Slot || !entry.hasSent || entry.epoch==stickEpoch)continue;
     const float pushed=stickForward(entry.axis,entry.raw);
     if(pushed!=entry.sent){pushes[pushCount++]={static_cast<vr::VRInputComponentHandle_t>(entry.handle),pushed};entry.sent=pushed;}
     entry.epoch=stickEpoch;
   }
 }
 for(int i=0;i<pushCount;++i)originalUpdateScalar[Slot](input,pushes[i].handle,pushes[i].value,0.0);
 return originalUpdateScalar[Slot](input,handle,forward,timeOffset);
}
void* const createCallbacks[inputPool]={reinterpret_cast<void*>(createScalar<0>),reinterpret_cast<void*>(createScalar<1>),reinterpret_cast<void*>(createScalar<2>),reinterpret_cast<void*>(createScalar<3>),
                                        reinterpret_cast<void*>(createScalar<4>),reinterpret_cast<void*>(createScalar<5>),reinterpret_cast<void*>(createScalar<6>),reinterpret_cast<void*>(createScalar<7>)};
void* const updateCallbacks[inputPool]={reinterpret_cast<void*>(updateScalar<0>),reinterpret_cast<void*>(updateScalar<1>),reinterpret_cast<void*>(updateScalar<2>),reinterpret_cast<void*>(updateScalar<3>),
                                        reinterpret_cast<void*>(updateScalar<4>),reinterpret_cast<void*>(updateScalar<5>),reinterpret_cast<void*>(updateScalar<6>),reinterpret_cast<void*>(updateScalar<7>)};
// Hooks entries 2 and 3 of one IVRDriverInput object unless their addresses are hooked already (or failed before). Safe to call from any thread.
// Returns true when both are hooked, now or earlier. Logs only when something new happened.
bool hookInputObject(void* input,const char* version,const char* via,void* caller){
 if(!input)return false;
 void** table=*static_cast<void***>(input);
 char results[2][40]{};
 void* targets[2]{table[2],table[3]};
 bool ok[2]{},changed=false;
 {
   std::lock_guard<std::mutex> guard(inputHookLock);
   for(int k=0;k<2;++k){
     void** hooked=k ? updateTargets : createTargets;
     int& used=k ? updateUsed : createUsed;
     bool known=false;
     for(int i=0;i<used && !known;++i)known=hooked[i]==targets[k];
     if(known){std::snprintf(results[k],sizeof results[k],"ok(shared)");ok[k]=true;continue;}
     for(int i=0;i<failedUsed && !known;++i)known=failedTargets[i]==targets[k];
     if(known){std::snprintf(results[k],sizeof results[k],"failed(earlier)");continue;}
     changed=true;
     MH_STATUS status=MH_OK;
     if(used>=inputPool)std::snprintf(results[k],sizeof results[k],"failed(pool full)");
     else{
       int slot=used;
       std::snprintf(inputSlotVersion[k][slot],sizeof inputSlotVersion[k][slot],"%s",version);
       void** original=k ? reinterpret_cast<void**>(&originalUpdateScalar[slot]) : reinterpret_cast<void**>(&originalCreateScalar[slot]);
       status=MH_CreateHook(targets[k],k ? updateCallbacks[slot] : createCallbacks[slot],original);
       if(status==MH_OK){status=MH_EnableHook(targets[k]);if(status!=MH_OK)MH_RemoveHook(targets[k]);}
       if(status==MH_OK){hooked[used++]=targets[k];std::snprintf(results[k],sizeof results[k],"ok");ok[k]=true;}
       else std::snprintf(results[k],sizeof results[k],"failed(%s)",MH_StatusToString(status));
     }
     if(!ok[k] && failedUsed<inputPool*2)failedTargets[failedUsed++]=targets[k];
   }
 }
 bool complete=ok[0] && ok[1];
 bool announce=false;
 if(complete){
   std::lock_guard<std::mutex> guard(poseLock);
   if(channel && channel->flipVersion<2){channel->flipVersion=2;channel->stickLockVersion=1;announce=true;} // both hooks work: the sticks can be inverted and locked
 }
 if(changed && inputLogging){
   char module[64]{};
   if(caller)moduleName(moduleForAddress(caller),module);
   char line[256];
   std::snprintf(line,sizeof line,"OVR Space Control: stick hook via %s %s create=%s update=%s createFn=%p updateFn=%p caller=%s",
                 via,version,results[0],results[1],targets[0],targets[1],module[0] ? module : "-");
   inputLog(line);
 }
 if(announce)inputLog("OVR Space Control: thumbstick left/right inversion available");
 return complete;
}
// Every driver asks its context for its IVRDriverInput object. The contexts are (assumed to be) instances of one class, so one hook on that
// function sees the requests of the drivers that start after us (oculus, lighthouse, ...), and hooks the object each of them gets.
void* hookedGenericInterface(void* context,const char* name,vr::EVRInitError* error){
 void* caller=_ReturnAddress();
 void* result=originalGenericInterface(context,name,error);
 if(result && name && std::strncmp(name,"IVRDriverInput_",15)==0)hookInputObject(result,name,"GetGenericInterface",caller);
 return result;
}
// IVRDriverContext::GetGenericInterface is entry 0 of the vtable (GetDriverHandle is entry 1).
bool installContextHook(void* context){
 if(!context)return false;
 void* target=(*static_cast<void***>(context))[0];
 MH_STATUS status;
 {
   std::lock_guard<std::mutex> guard(inputHookLock);
   if(genericInterfaceTarget)return genericInterfaceTarget==target;
   status=MH_CreateHook(target,reinterpret_cast<void*>(hookedGenericInterface),reinterpret_cast<void**>(&originalGenericInterface));
   if(status==MH_OK){status=MH_EnableHook(target);if(status!=MH_OK)MH_RemoveHook(target);}
   if(status==MH_OK)genericInterfaceTarget=target;
 }
 char line[128];
 if(status==MH_OK)std::snprintf(line,sizeof line,"OVR Space Control: GetGenericInterface hook ok fn=%p",target);
 else std::snprintf(line,sizeof line,"OVR Space Control: GetGenericInterface hook failed(%s)",MH_StatusToString(status));
 inputLog(line);
 return status==MH_OK;
}
// `remove` false (shutdown): only disable; MH_RemoveHook frees the trampoline, which a thread already inside a detour still calls through.
void removeInputHooks(bool remove=true){
 std::lock_guard<std::mutex> guard(inputHookLock);
 for(auto& t:createTargets)if(t){MH_DisableHook(t);if(remove)MH_RemoveHook(t);t=nullptr;}
 for(auto& t:updateTargets)if(t){MH_DisableHook(t);if(remove)MH_RemoveHook(t);t=nullptr;}
 if(genericInterfaceTarget){MH_DisableHook(genericInterfaceTarget);if(remove)MH_RemoveHook(genericInterfaceTarget);genericInterfaceTarget=nullptr;}
 for(auto& t:failedTargets)t=nullptr;
 for(auto& s:updateSeen)s=0;
 createUsed=updateUsed=failedUsed=0;
}

template<int Slot> bool addDevice(void* host,const char* serial,vr::ETrackedDeviceClass type,vr::ITrackedDeviceServerDriver* device){
 bool accepted=originalAdd[Slot](host,serial,type,device);
 if(accepted && type==vr::TrackedDeviceClass_Controller && device && inputLogging){
   // Shows which driver's controllers pass through this host hook (and so whose input objects matter).
   char module[64]{},line[128];
   moduleName(moduleForAddress((*reinterpret_cast<void***>(device))[0]),module);
   std::snprintf(line,sizeof line,"OVR Space Control: controller added module=%s",module[0] ? module : "unknown");
   inputLog(line);
 }
 if(!accepted || type!=vr::TrackedDeviceClass_HMD || !device)return accepted;

 void* component=device->GetComponent(vr::IVRDriverDirectModeComponent_Version);
 void* callback=component ? (*static_cast<void***>(component))[4] : nullptr;
 const char* driver=streamingDisplay(moduleForAddress(callback));
 HMODULE deviceModule=moduleForAddress((*reinterpret_cast<void***>(device))[0]);
 bool requiresCorrection=driver || streamingDisplay(deviceModule) ||
                         (serial && std::strncmp(serial,"VRLINKHMD",9)==0);
 if(channel)InterlockedExchange(&channel->requiresDisplayCorrection,requiresCorrection ? 1 : 0);
 if(channel){
   // Record who owns the HMD and its DirectMode display (also for headsets that are not corrected) so a log shows why.
   char hmdModule[64]{},displayModule[64]{},serialPrefix[16]{};
   moduleName(deviceModule,hmdModule);moduleName(callback ? moduleForAddress(callback) : nullptr,displayModule);
   // Only the serial's leading letters and a following '-' (LHR-, VRLINKHMD): the headset type, not the unit (same rule as LogExport.MaskSerial).
   if(serial){
     int n=0;
     while(n<9 && ((serial[n]>='A' && serial[n]<='Z') || (serial[n]>='a' && serial[n]<='z')))++n;
     if(n<9 && serial[n]=='-')++n;
     if(n<2)for(n=0;n<4 && serial[n];)++n;
     std::memcpy(serialPrefix,serial,n);
   }
   std::memcpy(channel->hmdDriverModule,hmdModule,64);
   std::memcpy(channel->displayModule,displayModule,64);
   std::memcpy(channel->hmdSerialPrefix,serialPrefix,16);
   char line[256];
   std::snprintf(line,sizeof line,"OVR Space Control: HMD %s module=%s directModeDisplay=%s displayCorrectionRequired=%s",
                 serialPrefix,hmdModule[0] ? hmdModule : "unknown",displayModule[0] ? displayModule : "none",requiresCorrection ? "yes" : "no");
   vr::VRDriverLog()->Log(line);
 }
 if(!driver)return accepted;
 if(!layerTarget &&
    MH_CreateHook(callback,reinterpret_cast<void*>(submitDisplay),reinterpret_cast<void**>(&originalLayer))==MH_OK){
   layerTarget=callback;
   if(MH_EnableHook(callback)==MH_OK){vr::VRDriverLog()->Log(driver);if(channel)InterlockedExchange(&channel->displayHookInstalled,1);}
 }
 // A reconnected headset gets a new component instance behind the same hooked callback;
 // track the latest one so submitDisplay keeps correcting it.
 if(callback==layerTarget){
   std::lock_guard<std::mutex> guard(poseLock);
   displayComponent=component;
 }
 return accepted;
}
class Provider final:public vr::IServerTrackedDeviceProvider{
 bool initialized=false;
public:
 vr::EVRInitError Init(vr::IVRDriverContext* context) override{
   VR_INIT_SERVER_DRIVER_CONTEXT(context);
   mapping=CreateFileMappingW(INVALID_HANDLE_VALUE,nullptr,PAGE_READWRITE,0,sizeof(Channel),L"Local\\OVRSpaceControl.Poses.v17");
   if(mapping)channel=static_cast<Channel*>(MapViewOfFile(mapping,FILE_MAP_ALL_ACCESS,0,0,sizeof(Channel)));
   const MH_STATUS minHook=channel?MH_Initialize():MH_UNKNOWN;
   if(!channel || (minHook!=MH_OK && minHook!=MH_ERROR_ALREADY_INITIALIZED)){Cleanup();return vr::VRInitError_Driver_Failed;}
   initialized=true; channel->command=0; channel->server=0; channel->requiresDisplayCorrection=0;
   std::memset(const_cast<LONG*>(&channel->diagVersion),0,sizeof(Channel)-offsetof(Channel,diagVersion));
   channel->diagVersion=1;
   channel->flipVersion=1;
   channel->flightVersion=2;
   resetSticks();
   const char* versions[]={"IVRServerDriverHost_006","IVRServerDriverHost_005"};
   PoseFn callbacks[]={submit<0>,submit<1>};
   bool installed=false;
   for(int i=0;i<2;++i){
     vr::EVRInitError error{};
     void* host=context->GetGenericInterface(versions[i],&error);
     if(!host)continue;
     // TrackedDevicePoseUpdated is entry 1 in these two specific host interfaces.
     void* entry=(*static_cast<void***>(host))[1];
          void* add=(*static_cast<void***>(host))[0];
     AddFn addCallback=i?addDevice<1>:addDevice<0>;
     if((!i || add!=addTargets[0]) && MH_CreateHook(add,reinterpret_cast<void*>(addCallback),reinterpret_cast<void**>(&originalAdd[i]))==MH_OK){
       addTargets[i]=add;if(MH_EnableHook(add)==MH_OK)InterlockedOr(&channel->addHookMask,1L<<i);
     }
     if(i && entry==targets[0])continue;
     if(MH_CreateHook(entry,reinterpret_cast<void*>(callbacks[i]),reinterpret_cast<void**>(&original[i]))!=MH_OK)continue;
     targets[i]=entry;
     if(MH_EnableHook(entry)==MH_OK){installed=true;InterlockedOr(&channel->poseHookMask,1L<<i);}
   }
   if(!installed){Cleanup();return vr::VRInitError_Driver_Failed;}
   // Thumbstick inversion is optional: without these hooks the driver still flips the space, and the app is told it can not invert the sticks (flipVersion stays 1).
   {
     const char* versions[]={"IVRDriverInput_001","IVRDriverInput_002","IVRDriverInput_003","IVRDriverInput_004"};
     removeInputHooks();
     inputLogging=true;
     for(const char* version:versions){
       vr::EVRInitError error{};
       void* input=context->GetGenericInterface(version,&error);
       if(!input){
         char line[192];
         std::snprintf(line,sizeof line,"OVR Space Control: stick hook %s unavailable (error %d)",version,static_cast<int>(error));
         inputLog(line);
         continue;
       }
       hookInputObject(input,version,"Init",nullptr);
     }
     // Drivers that start after us get their own input objects: catch them when they ask for them.
     installContextHook(context);
   }
   channel->displayFrame=0;channel->active=0;
   {std::lock_guard<std::mutex> guard(poseLock);resetPoseSync();}
   channel->server=GetCurrentProcessId();
   return vr::VRInitError_None;
 }
 void Cleanup() override{
   if(channel)channel->server=0;
   if(initialized){inputLogging=false;removeInputHooks(false);if(layerTarget){MH_DisableHook(layerTarget);layerTarget=nullptr;}for(auto& t:addTargets)if(t){MH_DisableHook(t);t=nullptr;}for(auto& t:targets)if(t){MH_DisableHook(t);t=nullptr;}
     // No MH_RemoveHook/MH_Uninitialize here: they free the trampolines, and a driver thread already inside a detour still calls through them. vrserver is exiting, so they are leaked.
     initialized=false;}
   {
     // A pose or display callback may still be running on another thread; wait for it
     // and make later callers see a null channel before the view goes away.
     std::lock_guard<std::mutex> guard(poseLock);
     if(channel){UnmapViewOfFile(channel);channel=nullptr;}
     displayComponent=nullptr;
     resetPoseSync(); // nothing stale may be sent again after a restart
   }
   if(mapping){CloseHandle(mapping);mapping=nullptr;}
   VR_CLEANUP_SERVER_DRIVER_CONTEXT();
 }
 const char* const* GetInterfaceVersions()override{return vr::k_InterfaceVersions;}
 void RunFrame()override{
   {
     // Liveness for the app, whatever the headset does (off, asleep or untracked): every server frame stamps the channel.
     std::lock_guard<std::mutex> guard(poseLock);
     if(channel){const DWORD stamp=GetTickCount();channel->alive=static_cast<LONG>(stamp ? stamp : 1);refreshStickState();}
   }
   // Stick axes learn which tracked device they belong to; the lookups run here, on vrserver's frame thread and with no lock held.
   const DWORD now=GetTickCount();
   if(now-stickResolveTime>=250){stickResolveTime=now;resolveStickDevices(stickLookup);}
   if(captureFinished)return;
   unsigned count;
   {
     std::lock_guard<std::mutex> guard(poseLock);
     if(!channel || !sampleCount || (channel->command>=16 && sampleCount<sampleLimit))return;
     captureFinished=true;
     count=sampleCount;
   }
   // The device classes need VRProperties, so they are read here (at most 64 lookups); the file is written on a worker thread, off vrserver's frame thread.
   // `samples` is not touched any more once captureFinished is set.
   std::array<int,64> classes{};
   for(unsigned i=0;i<count;i++){
     const unsigned device=samples[i].device;
     if(device>=64 || classes[device])continue;
     auto handle=vr::VRProperties()->TrackedDeviceToPropertyContainer(device);
     classes[device]=vr::VRProperties()->GetInt32Property(handle,vr::Prop_DeviceClass_Int32);
   }
   HMODULE module=moduleForAddress(reinterpret_cast<void*>(submit<0>));
   // Pin the DLL (never unloaded) so a FreeLibrary at vrserver shutdown cannot unmap code the detached thread is running.
   HMODULE pinned=nullptr;
   GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN|GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS,reinterpret_cast<LPCWSTR>(&submit<0>),&pinned);
   try{std::thread([module,count,classes]{writeTrace(module,count,classes);}).detach();}catch(...){}
 }
 static void writeTrace(HMODULE module,unsigned count,const std::array<int,64>& classes){
   try{writeTraceFile(module,count,classes);}catch(...){} // an exception leaving a std::thread would terminate vrserver
 }
 static void writeTraceFile(HMODULE module,unsigned count,const std::array<int,64>& classes){
   std::vector<wchar_t> name(32768);
   DWORD length=GetModuleFileNameW(module,name.data(),32768);
   if(!length || length>=32768)return;
   std::filesystem::path folder(name.data());
   for(int level=0;level<5;level++)folder=folder.parent_path();
   auto path=folder/L"3d-drag-trace.csv";
   FILE* file=nullptr;
   if(_wfopen_s(&file,path.c_str(),L"w") || !file)return;
   std::fprintf(file,"arrival_s,device,class,pose_offset_s,in_x,in_y,in_z,out_x,out_y,out_z,drag_x,drag_y,drag_z,drag_qw,drag_qx,drag_qy,drag_qz\n");
   for(unsigned i=0;i<count;i++){
     const auto& v=samples[i];
     if(v.device>=64)continue;
     std::fprintf(file,"%.7f,%u,%d,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f\n",
       v.arrival-samples[0].arrival,v.device,classes[v.device],v.poseOffset,
       v.incoming.x,v.incoming.y,v.incoming.z,v.outgoing.x,v.outgoing.y,v.outgoing.z,
       v.sceneOffset.x,v.sceneOffset.y,v.sceneOffset.z,v.sceneRotation.w,v.sceneRotation.x,v.sceneRotation.y,v.sceneRotation.z);
   }
   std::fclose(file);
 }
 bool ShouldBlockStandbyMode()override{return false;}
 // Standby (headset off or asleep) must not wipe the user's 3D drag or flight offset: only the app's heartbeat timing out, the app quitting (command 0) or SteamVR shutting down resets it.
 void EnterStandby()override{}
 void LeaveStandby()override{}
};
Provider provider;
}
extern "C" __declspec(dllexport) void* HmdDriverFactory(const char* name,int* error){
 if(name && !std::strcmp(name,vr::IServerTrackedDeviceProvider_Version))return &provider;
 if(error)*error=vr::VRInitError_Init_InterfaceNotFound;
 return nullptr;
}
