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
#include <limits>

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
 volatile LONG stickLockVersion, stickBlock, stickRawSequence; StickRaw stickRaw[8];
 // Hand-over block (offset 636, flightVersion 3 and up). The app writes handoverAcceleration (m/s^2; above 0 = take over), handoverTurnAcceleration (rad/s^2) and handoverMaxSeconds (0 = 600 s) inside the
 // same flightSequence pair as a flight update with a NEW flightEpoch. On the next valid headset pose the driver advances all its own motion (glide with spin and gravity, flight, an older carry) to that
 // pose, sums it into one twist at the seen head, clears the glide and carries the twist on: it brakes it to rest on a smooth curve at those accelerations, on its own clock. What is still to come
 // is published for the app (carryLeft: translation, carryTurnLeft: rotation vector, both in the frame of the pose offset; carrySecondsLeft; carryVelocity / carrySpin: the twist now at the head),
 // inside the poseSequence pair with the pose offset. carryEpoch is the flightEpoch it was captured for (0 = never).
 float handoverAcceleration, handoverTurnAcceleration, handoverMaxSeconds; volatile LONG carryEpoch; float carryLeft[3], carryTurnLeft[3], carrySecondsLeft, carryVelocity[3], carrySpin[3];
 // Turn block (offset 704, turnVersion 1 and up; Snap Roll; version 2 adds turnPoint at offset 748, 760 bytes in all; version 3 = a JOIN: the same epoch with another turnAngle or turnSeconds, which are then the new totals of that epoch, and the roll carries on from the angle and speed it has to the new total, ending at the new total time on its own clock; no new fields). turnVersion is set by the driver. The app writes turnPivot (device index + 1, 0 = the headset,
 // 65 = the fixed raw point turnPoint, version 2: no pose is needed for it; the point is read only with pivot 65 and must be finite and within +-100000 m, else the block is ignored), turnAxis (unit, the RAW tracking frame), turnAngle
 // (radians, the total of this epoch) and turnSeconds (<= 0 = at once) between an odd and the next even turnSequence, with a NEW non-zero turnEpoch for every roll (turnEpoch 0 = no roll). The driver eases the
 // angle itself (smoothstep on its own clock) and turns `applied` about the pivot's raw position: applied.rotation = applied.rotation * turn, the pivot's seen point stays. It works with every command except 0
 // and a hold (16 and up) and never waits for them: a block read in such a state (or with a dead app) counts as done. A pivot with no pose of the last 300 ms makes the driver wait, there is no fallback to
 // the headset. turnAckEpoch / turnAckAngle (the driver's) say what has been applied; they are written inside the poseSequence pair, next to the pose offset.
 // Version 4 = SET (turnPivot 66, no new fields): turnPoint is read and checked as with 65. On the first pose that sees the epoch (with the roll's may-run rules: app alive, command not 0 and below 16, else the epoch just ends) the driver clears all motion
 // (glide, spin, gravity, flight, carry, hold, band motion, as a command 0 pose does) and `applied` becomes the turn of turnAngle about turnAxis through turnPoint, started from the IDENTITY (the old offset is dropped), all inside that one pose.
 // turnSeconds is ignored, the ack is epoch and angle as usual, nothing turns after it, and a changed angle or seconds on the same epoch does nothing.
 volatile LONG turnVersion, turnSequence, turnEpoch, turnPivot; float turnAxis[3], turnAngle, turnSeconds; volatile LONG turnAckEpoch; float turnAckAngle; float turnPoint[3];
 // Band block (offset 760, bandVersion 3 and up; Rubber Band; 840 bytes in all). bandVersion is set by the driver. The app writes bandEpoch (0 = band off, a changed epoch = anchor here, now), bandFlags
 // (bit 0: a hold may rotate, bit 1: the floor is on, bit 2: the turn stays: the band pulls only the position back, the rotation it has now becomes the anchor's and no spin is left, bit 3: the turn is free: no rotational spring,
 // the spin carries on and only bandTurnDamping slows it (bit 2 wins), bit 4: paused, the band stands still while it is set (the SteamVR dashboard is open)), bandOmega (rad/s, .01..50), bandDamping (total C in 1/s, 0..200, the position's),
 // bandGravity (m/s^2 along -bandFloorAxis, 0..200), bandFloorAxis (up in the raw tracking frame, length .5..2, needed with gravity or the floor), bandFloorLimit (the head may not sink below this displacement along up, +-100000)
 // and bandTurnDamping (total C in 1/s, 0..200, the rotation's: the spring's damping in return mode, the spin's slowing in free mode) between an odd and the next even bandSequence; only 768..803 and 812 are read.
 // With the band on (epoch != 0, the app alive) the hold works as usual but nothing glides after it: a spring pulls `applied` back to the anchor, position (of the head) and rotation, with the released motion carried on.
 // The floor never bounces and a hold cannot drag the head through it. A block that is torn or has a bad value is ignored (the previous values stay), epoch 0 always counts.
 // bandAckEpoch / bandState (0 off, 1 held, 2 returning, 3 at rest, 4 paused) are the driver's, written inside the poseSequence pair.
 volatile LONG bandVersion, bandSequence, bandEpoch, bandFlags; float bandOmega, bandDamping, bandGravity, bandFloorAxis[3], bandFloorLimit; volatile LONG bandAckEpoch, bandState; float bandTurnDamping, bandReserved[6];
 // Freeze block (offset 840, freezeVersion 1 and up). freezeVersion is set by the driver. The app writes freezeEpoch (0 = off, a new non-zero value = start counting from this pose), freezeFlags (bit 0: the height is
 // frozen too; bit n = 1..31: device n's position is held, freezeVersion 2 and up; its height only with bit 0, freezeVersion 3), freezeDevicesHigh (bit n: device 32+n is held) and freezeUp(up in the raw tracking frame, length .5..1.5) between an odd and the next even freezeSequence. While it is on the head's movement (without bit 0: without its part along freezeUp) is
 // taken off `applied`, and the head's velocity and acceleration off every device's. freezeAckEpoch and freezeShift (the movement taken off so far, raw frame, metres) are the driver's, written inside the poseSequence pair.
 volatile LONG freezeVersion, freezeSequence, freezeEpoch, freezeFlags; float freezeUp[3]; volatile LONG freezeAckEpoch; float freezeShift[3]; volatile LONG freezeDevicesHigh;
 // Swing block (offset 888, swingVersion 1 and up; 984 bytes in all; docs/Freeze-Swing-Design.md 2.2). swingVersion, swingAckEpoch, swingState, swingAngle and swingRate are the driver's, the rest is the app's
 // (between an odd and the next even swingSequence).
 // The app must never run a band and a swing together: the driver does not guard it, and the swing would take over every offset the band writes.
 volatile LONG swingVersion, swingSequence, swingEpoch, swingFlags; float swingPoint[3], swingAxis[3], swingOmega2, swingDrag, swingBrake, swingBrakeFriction, swingBrakeZone; volatile LONG swingPushCount; float swingPushRate; volatile LONG swingHomeCount, swingAckEpoch, swingState; float swingAngle, swingRate, swingReserved[2];};
static_assert(offsetof(Channel,smoothing)==192 && offsetof(Channel,diagVersion)==196 && offsetof(Channel,flipVersion)==376 && offsetof(Channel,stickInvert)==412 && offsetof(Channel,flightVersion)==420 && offsetof(Channel,flightOffsetSequence)==464 && offsetof(Channel,flightFloorAxis)==480 && offsetof(Channel,flightEpoch)==500 && offsetof(Channel,alive)==524 && offsetof(Channel,stickLockVersion)==528 && offsetof(Channel,stickBlock)==532 && offsetof(Channel,stickRawSequence)==536 && offsetof(Channel,stickRaw)==540 && offsetof(Channel,handoverAcceleration)==636 && offsetof(Channel,handoverTurnAcceleration)==640 && offsetof(Channel,handoverMaxSeconds)==644 && offsetof(Channel,carryEpoch)==648 && offsetof(Channel,carryLeft)==652 && offsetof(Channel,carryTurnLeft)==664 && offsetof(Channel,carrySecondsLeft)==676 && offsetof(Channel,carryVelocity)==680 && offsetof(Channel,carrySpin)==692 && offsetof(Channel,turnVersion)==704 && offsetof(Channel,turnSequence)==708 && offsetof(Channel,turnEpoch)==712 && offsetof(Channel,turnPivot)==716 && offsetof(Channel,turnAxis)==720 && offsetof(Channel,turnAngle)==732 && offsetof(Channel,turnSeconds)==736 && offsetof(Channel,turnAckEpoch)==740 && offsetof(Channel,turnAckAngle)==744 && offsetof(Channel,turnPoint)==748 && offsetof(Channel,bandVersion)==760 && offsetof(Channel,bandSequence)==764 && offsetof(Channel,bandEpoch)==768 && offsetof(Channel,bandFlags)==772 && offsetof(Channel,bandOmega)==776 && offsetof(Channel,bandDamping)==780 && offsetof(Channel,bandGravity)==784 && offsetof(Channel,bandFloorAxis)==788 && offsetof(Channel,bandFloorLimit)==800 && offsetof(Channel,bandAckEpoch)==804 && offsetof(Channel,bandState)==808 && offsetof(Channel,bandTurnDamping)==812 && offsetof(Channel,bandReserved)==816 && offsetof(Channel,freezeVersion)==840 && offsetof(Channel,freezeSequence)==844 && offsetof(Channel,freezeEpoch)==848 && offsetof(Channel,freezeFlags)==852 && offsetof(Channel,freezeUp)==856 && offsetof(Channel,freezeAckEpoch)==868 && offsetof(Channel,freezeShift)==872 && offsetof(Channel,swingVersion)==888 && offsetof(Channel,swingSequence)==892 && offsetof(Channel,swingEpoch)==896 && offsetof(Channel,swingFlags)==900 && offsetof(Channel,swingPoint)==904 && offsetof(Channel,swingAxis)==916 && offsetof(Channel,swingOmega2)==928 && offsetof(Channel,swingDrag)==932 && offsetof(Channel,swingBrake)==936 && offsetof(Channel,swingBrakeFriction)==940 && offsetof(Channel,swingBrakeZone)==944 && offsetof(Channel,swingPushCount)==948 && offsetof(Channel,swingPushRate)==952 && offsetof(Channel,swingHomeCount)==956 && offsetof(Channel,swingAckEpoch)==960 && offsetof(Channel,swingState)==964 && offsetof(Channel,swingAngle)==968 && offsetof(Channel,swingRate)==972 && offsetof(Channel,swingReserved)==976 && sizeof(Channel)==984,"Channel layout is shared with RotationDriver.cs");
HANDLE mapping{};
Channel* channel{};
std::mutex poseLock;
Transform applied, beforeHold;
Transform flipFrame, flipRead; // flipFrame: the app's whole-space flip as used now (identity without a live app), applied on top of `applied`
Transform compose(Transform outer,Transform inner){return {unit(mul(outer.rotation,inner.rotation)),outer.translation+rotate(outer.rotation,inner.translation)};}
// An app stamp (GetTickCount the app wrote) counts as alive when it is at most maxAgeMs old, or up to 1 s newer than `now`: the app can write its stamp after this thread sampled `now`.
// A far-off value (0 after a long uptime, garbage) stays dead. Read the stamp, compare with a `now` taken before it.
bool stampAlive(DWORD now,DWORD stamp,LONG maxAgeMs){const LONG age=static_cast<LONG>(now-stamp);return age<=maxAgeMs && age>=-1000;}
bool appAlive(DWORD now){return stampAlive(now,static_cast<DWORD>(channel->heartbeat),2000);}
constexpr float maxPlace=1e8f; // metres: a place or distance from the app beyond this is garbage (no legal value is near it)
void readFlip(bool alive){
 if(!alive){flipFrame={};return;}
 LONG seq=channel->flipSequence;
 if(seq!=0 && !(seq&1)){
   MemoryBarrier();
   float f[7];for(int i=0;i<7;++i)f[i]=channel->flip[i];
   MemoryBarrier();
   bool valid=true;for(float x:f)valid=valid && std::isfinite(x); // an Inf would make the rotation NaN, which flight would then bake into `applied`
   for(int i=0;i<3;++i)valid=valid && std::abs(f[i])<=maxPlace;
   if(valid && seq==channel->flipSequence)flipRead={unit({f[6],f[3],f[4],f[5]}),{f[0],f[1],f[2]}};
 }
 flipFrame=seq==0 ? Transform{} : flipRead;
}
Q initial{};
V headset{};
Q headOrientation{1,0,0,0};
DWORD headTime{};
int heldDevice=-1;
bool holdAgain=false; // the running hold takes a new grip on its next pose (after catchGarbage); beforeHold stays, so a cancel still goes back to its real start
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
// The glide fields of the channel (gravity, floor, bounce, ceiling, walls, brake, spin resistance), read once per pose by readGlide: they have no sequence word, so two reads could differ. The hand-over, the
// glide and the hold use only this. floorOk false = no gravity, floor, bounce or ceiling in this pose (a bad value, or a normal of zero length: no floor given); the coast, the spin and the walls go on.
struct GlideWall{V normal{};double distance{};};
struct GlideParams{bool floorOk{},bounce{};V normal{};double floorOffset{},bounceOffset{},ceiling{};LONG gravity{},spinResistance{},brake{};int walls{};GlideWall wall[4];}; // normal is zero without floorOk, ceiling 0 = none, walls counts the usable ones
GlideParams glideNow;
// A normal the app wrote: finite and of length .5..1.5, else false. A unit vector (within .001) is used bit for bit, another is made one and `length` says by how much (1 = untouched).
bool usableNormal(V& normal,double& length){
 length=std::sqrt(dot(normal,normal));
 if(!(length>=.5 && length<=1.5))return false; // NaN and Inf fail this too
 if(std::abs(length-1)<=.001)length=1;
 else normal={normal.x/length,normal.y/length,normal.z/length};
 return true;
}
void readGlide(){
 MemoryBarrier(); // the app writes the command last, and process() has read it
 const float up[3]={channel->floorX,channel->floorY,channel->floorZ},floorOffset=channel->floorOffset,bounceOffset=channel->bounceOffset,ceiling=channel->ceiling;
 const LONG gravity=channel->gravity,bounce=channel->bounce,spinResistance=channel->spinResistance,brake=channel->brake,wallCount=channel->wallCount;
 float walls[4][4];for(int i=0;i<4;++i)for(int k=0;k<4;++k)walls[i][k]=channel->walls[i][k];
 MemoryBarrier();
 auto percent=[](LONG v,LONG low){return (std::min)((std::max)(v,low),100L);};
 auto place=[](float v){return std::abs(v)<=maxPlace;}; // NaN and Inf fail
 GlideParams next;
 double length{};
 V normal{up[0],up[1],up[2]};
 next.bounce=bounce!=0;
 next.gravity=percent(gravity,-100);next.spinResistance=percent(spinResistance,0);next.brake=percent(brake,0);
 next.floorOk=usableNormal(normal,length) && place(floorOffset) && (!next.bounce || place(bounceOffset));
 if(next.floorOk){next.normal=normal;next.floorOffset=floorOffset;next.bounceOffset=next.bounce ? bounceOffset : 0;}
 next.ceiling=ceiling>=.5f && place(ceiling) ? ceiling : 0;
 for(int i=0;i<wallCount && i<4;++i){
   V inward{walls[i][0],walls[i][1],walls[i][2]};
   if(usableNormal(inward,length) && place(walls[i][3]))next.wall[next.walls++]={inward,walls[i][3]/length};
 }
 glideNow=next;
}
// Freeze (Channel freeze block; readFreeze / stepFreeze are further down). freezeShift is the raw head movement taken off `applied` so far; freezeRaw the head at the last pose (valid while freezeEpochSeen is not 0);
// freezeVelocity / freezeAcceleration the head's frozen motion, raw frame (zero while nothing is pinned). previousShift belongs to previousHand: the hand's movement is taken relative to the body.
V freezeShift{}, previousShift{}, freezeRaw{}, freezeVelocity{}, freezeAcceleration{};
double freezeHeadTime{}; // flightClock() at the headset pose freezeRaw and freezeVelocity are from
LONG freezeEpochSeen{};
bool swingEpochOn{}; // true while a swing epoch is on (Freeze then does not shift), in the pose that homes the swing too; process() sets it every pose
// Held devices (holdFrozenPlace). A pin is the device's place in the frozen frame (raw - shift), so it is worth nothing once freezeShift is dropped: every such place drops the pins too.
V freezePin[64]; bool freezePinned[64];
void dropFreezePins(){for(bool& pinned:freezePinned)pinned=false;}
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
void stepFlight(DWORD now);
void bandStepToPose(int cmd); // Rubber Band's part of the hand-over capture, in two calls (defined with the band below)
void bandHandOver(V& velocity,V& spin,bool& floorOn,V& floorNormal,double& floorGap);
void swingHandOver(); // Swing's part of the capture: it yields (defined with the swing below)
// Smooth Reset's hand-over (see Channel.handoverAcceleration). The twist the space had at the capture pose (v at the seen head, w about it, in the frame of `applied`) is braked to rest on a smooth
// curve: v(t)=v0*(1-S(t/tau)) with S the smoother step 10x^3-15x^4+6x^5, so the way gone is v0*tau*H(t/tau) with H(x)=x-P(x), P(x)=2.5x^4-3x^5+x^6, H(1)=.5 and a peak deceleration of 1.875|v0|/tau. The
// translation has up to two parts (the part into a floor stops sooner), the spin one; every part has its own tau. It runs on this driver's clock, whatever the app does.
struct CarryPart{V velocity{};double seconds{};V reported{};}; // reported: the share of velocity SteamVR was already told about (the flight block's), braked with it
CarryPart carryParts[2];
V carrySpinVector{},carrySpinReported{};
double carrySpinSeconds{},carryElapsed{},carryLast=-1;
bool carryActive{},glideTaken{}; // glideTaken: the command glide (cmd < 0) was taken into the carry; its block does nothing until the command leaves the glide
LONG carryEpochNow{};
constexpr double carrySmootherPeak=1.875,carryDefaultSeconds=600;
double brakeIntegral(double x){ // H
 if(!(x>0))return 0;
 if(x>=1)return .5;
 const double x4=x*x*x*x;
 return x-x4*(2.5+x*(-3+x));
}
double brakeLeft(double x){return .5-brakeIntegral(x);} // what is still to come, in units of v0*tau
double brakeSpeed(double x){ // 1-S
 x=clampTo(x,0,1);
 return 1-x*x*x*(10+x*(-15+6*x));
}
double carryEnd(){return (std::max)((std::max)(carryParts[0].seconds,carryParts[1].seconds),carrySpinSeconds);}
void clearCarry(){carryParts[0]={};carryParts[1]={};carrySpinVector={};carrySpinReported={};carrySpinSeconds=0;carryElapsed=0;carryActive=false;}
V carryVelocityNow(){
 V sum{};
 if(!carryActive)return sum;
 for(const CarryPart& part:carryParts)if(part.seconds>0)sum=sum+scaled(part.velocity,brakeSpeed(carryElapsed/part.seconds));
 return sum;
}
V carrySpinNow(){return carryActive && carrySpinSeconds>0 ? scaled(carrySpinVector,brakeSpeed(carryElapsed/carrySpinSeconds)) : V{};}
// The part of the carry's twist that SteamVR was already told about before the capture (the flight block's); only this is reported while it brakes.
V carryReportedVelocityNow(){
 V sum{};
 if(!carryActive)return sum;
 for(const CarryPart& part:carryParts)if(part.seconds>0)sum=sum+scaled(part.reported,brakeSpeed(carryElapsed/part.seconds));
 return sum;
}
V carryReportedSpinNow(){return carryActive && carrySpinSeconds>0 ? scaled(carrySpinReported,brakeSpeed(carryElapsed/carrySpinSeconds)) : V{};}
// Moves `applied` along the carry by the time since the last pose of any device (at most 100 ms). The spin turns the space about the headset, which stays where it is.
void stepCarry(DWORD now){
 const double t=flightClock();
 if(!carryActive){carryLast=t;return;}
 const double last=carryLast;
 carryLast=t;
 const double seconds=clampTo(t-last,0,.1);
 if(!(seconds>0))return;
 const double e=carryElapsed,e2=e+seconds;
 V move{};
 for(const CarryPart& part:carryParts)if(part.seconds>0)move=move+scaled(part.velocity,part.seconds*(brakeIntegral(e2/part.seconds)-brakeIntegral(e/part.seconds)));
 applied.translation=applied.translation+move;
 if(carrySpinSeconds>0 && headTime && now-headTime<=300){
   const double spin=std::sqrt(dot(carrySpinVector,carrySpinVector));
   const double angle=spin*carrySpinSeconds*(brakeIntegral(e2/carrySpinSeconds)-brakeIntegral(e/carrySpinSeconds));
   if(spin>0 && angle!=0){
     const Q turn=fromVector(scaled(carrySpinVector,angle/spin));
     const Transform previous=applied;
     applied.rotation=unit(mul(turn,previous.rotation));
     applied.translation=previous.translation+rotate(previous.rotation,headset)-rotate(applied.rotation,headset);
   }
 }
 carryElapsed=e2;
 if(carryElapsed>=carryEnd())carryActive=false;
}
double carryTime(V velocity,double acceleration,double cap){
 const double speed=std::sqrt(dot(velocity,velocity));
 return speed<1e-3 ? 0 : (std::min)(carrySmootherPeak*speed/acceleration,cap);
}
// The hand-over: advances the old motion to this pose, sums all of it at the seen head and starts the carry (steps 1-6 of the design). Called by readFlight before it loads the new update.
void captureCarry(DWORD now,int cmd,LONG epoch,double acceleration,double turnAcceleration,double maxSeconds){
 stepCarry(now);
 stepFlight(now);
 bandStepToPose(cmd); // the band's share of this pose first (it normally steps last, after this): its velocity and spin below are those at this pose, and no pose of the band's motion is lost at the capture
 const Q undo=inverse(flipFrame.rotation);
 const V head=rotate(applied.rotation,headset)+applied.translation;
 V v{},w{},reportedV{},reportedW{};
 const V normal=glideNow.normal; // zero without a usable floor
 if(cmd<0 && !glideTaken){
   v=v+glideVelocity+scaled(normal,gravitySpeed)+cross(angularVelocity,head-(rotate(applied.rotation,rotationPivot)+applied.translation));
   w=w+angularVelocity;
 }
 if(flightMoving){
   reportedV=reportedV+rotate(undo,flightVelocity);
   if(flightHasPivot){
     const V spin=scaled(rotate(undo,flightAxis),flightSpin);
     reportedV=reportedV+cross(spin,head-(rotate(applied.rotation,flightPivot)+applied.translation));
     reportedW=reportedW+spin;
   }
 }
 v=v+reportedV;w=w+reportedW;
 if(carryActive){v=v+carryVelocityNow();w=w+carrySpinNow();reportedV=reportedV+carryReportedVelocityNow();reportedW=reportedW+carryReportedSpinNow();}
 bool bandFloor=false;V bandNormal{};double bandGap=0;
 bandHandOver(v,w,bandFloor,bandNormal,bandGap); // Rubber Band on: the band's own motion joins the sum (SteamVR was never told about it: nothing is added to the reported shares), its armed floor goes to the guard below, and the band yields
 swingHandOver();
 const double accel=(std::max)(acceleration,.01),cap=maxSeconds>0 ? (std::min)(maxSeconds,carryDefaultSeconds) : carryDefaultSeconds;
 CarryPart parts[2]{{v,carryTime(v,accel,cap),reportedV},{}};
 // Floor guard: a carry that would sink the head through an active floor stops its way down at the floor instead (harder than the set acceleration).
 V floorNormal{};double gap=0;bool floorActive=false;
 if(bandFloor){floorNormal=bandNormal;gap=bandGap;floorActive=true;} // the band's armed floor (the band is on only with command 2: no glide, no flight block)
 else if(cmd<0 && (glideNow.bounce || glideNow.gravity>0)){
   const double length=std::sqrt(dot(normal,normal));
   if(glideNow.floorOk){
     floorNormal=scaled(normal,1/length);
     const double height=dot(head,floorNormal)-glideNow.floorOffset;
     const double floor=glideNow.bounce ? glideNow.bounceOffset : dot(headset-freezeShift,floorNormal)-glideNow.floorOffset; // as the glide's floor: Freeze's share does not count
     gap=height-floor;floorActive=true;
   }
 }
 else if(flightFloorOn){
   floorNormal=rotate(undo,flightFloorAxis);
   gap=dot(flightTotal,flightFloorAxis)-flightFloorLimit;floorActive=true;
 }
 if(floorActive && std::isfinite(gap)){
   const double along=dot(v,floorNormal);
   if(along<0 && parts[0].seconds>0 && .5*-along*parts[0].seconds>gap){
     const V vertical=scaled(floorNormal,along),flat=v-vertical;
     parts[0]={flat,carryTime(flat,accel,cap)};
     const V reportedVertical=scaled(floorNormal,dot(reportedV,floorNormal));
     parts[0].reported=reportedV-reportedVertical;
     // The downward part travels exactly `gap`: 0.5*speed*seconds. No gap (or less than 0.02 s of it): the speed is scaled down, the time stays at 0.02 s; a gap of 0 or less drops the part.
     if(gap>0){
       const double seconds=(std::min)((std::max)(.02,2*gap/-along),cap);
       const double scale=2*gap/-along<.02 ? 2*gap/.02/-along : 1;
       parts[1]={scaled(vertical,scale),seconds,scaled(reportedVertical,scale)};
     }
   }
 }
 const double spinSpeed=std::sqrt(dot(w,w));
 clearCarry();
 carryParts[0]=parts[0];carryParts[1]=parts[1];
 carrySpinVector=w;carrySpinReported=reportedW;
 carrySpinSeconds=spinSpeed<1e-4 ? 0 : (std::min)(carrySmootherPeak*spinSpeed/(std::max)(turnAcceleration,.01),cap);
 carryActive=carryEnd()>0;
 carryEpochNow=epoch;
 carryLast=flightClock();
 glideVelocity={};angularVelocity={};previousGlide={};previousSpin={};gravitySpeed=0;
 glideTaken=cmd<0;
}
// What is still to come, written inside the pose offset's sequence pair (so the app reads it with the offset it belongs to): the translation and the rotation vector not yet applied, the seconds
// left, and the twist now at the head. Zeros once the carry is over; carryEpoch stays.
void publishCarry(){
 V left{},turnLeft{},velocity{},spin{};
 double secondsLeft=0;
 if(carryActive){
   for(const CarryPart& part:carryParts)if(part.seconds>0)left=left+scaled(part.velocity,part.seconds*brakeLeft(carryElapsed/part.seconds));
   if(carrySpinSeconds>0){
     const double speed=std::sqrt(dot(carrySpinVector,carrySpinVector));
     if(speed>0)turnLeft=scaled(carrySpinVector,carrySpinSeconds*brakeLeft(carryElapsed/carrySpinSeconds));
   }
   velocity=carryVelocityNow();spin=carrySpinNow();
   secondsLeft=(std::max)(0.0,carryEnd()-carryElapsed);
 }
 channel->carryEpoch=carryEpochNow;
 channel->carryLeft[0]=static_cast<float>(left.x);channel->carryLeft[1]=static_cast<float>(left.y);channel->carryLeft[2]=static_cast<float>(left.z);
 channel->carryTurnLeft[0]=static_cast<float>(turnLeft.x);channel->carryTurnLeft[1]=static_cast<float>(turnLeft.y);channel->carryTurnLeft[2]=static_cast<float>(turnLeft.z);
 channel->carrySecondsLeft=static_cast<float>(secondsLeft);
 channel->carryVelocity[0]=static_cast<float>(velocity.x);channel->carryVelocity[1]=static_cast<float>(velocity.y);channel->carryVelocity[2]=static_cast<float>(velocity.z);
 channel->carrySpin[0]=static_cast<float>(spin.x);channel->carrySpin[1]=static_cast<float>(spin.y);channel->carrySpin[2]=static_cast<float>(spin.z);
}
// Reads what the app asked for (every float is checked and clamped) and whether it counts now: only with a live app and a command that keeps the offset. An app that
// stops updating does not stop the motion at once: it goes on with the last parameters (its decay included) and fades out when the update is older than 250 ms.
// An update with a new epoch and handoverAcceleration above 0 is a hand-over (Channel.handoverAcceleration): it is loaded only on a valid headset pose (`headsetPose`), after the old motion has been
// advanced to that pose and taken into the carry; on any other pose it stays unread.
void readFlight(DWORD now,int cmd,bool alive,bool headsetPose){
 const bool wasMoving=flightMoving;
 flightMoving=false;
 if(cmd==0 || !alive){
   flightLast=-1;flightSpeed=flightSpin=flightFall=flightRate=0;flightVelocity={};flightSeqSeen=0;flightLoaded=false;
   clearCarry();carryEpochNow=0;glideTaken=false;
   // An app that is gone leaves its hand-over fields behind: an old app (never writes them) must not find them. A live app (cmd 0 only) writes them with every update, so it is left alone.
   if(!alive){channel->handoverAcceleration=0;channel->handoverTurnAcceleration=0;channel->handoverMaxSeconds=0;}
   return;
 }
 LONG seq=channel->flightSequence;
 if(seq!=0 && !(seq&1) && seq!=flightSeqSeen){
   MemoryBarrier();
   float f[7];for(int i=0;i<7;++i)f[i]=channel->flight[i];
   LONG stamp=channel->flightStamp,pivot=channel->flightPivot,floorOn=channel->flightFloorOn,epoch=channel->flightEpoch;
   float g[4];for(int i=0;i<3;++i)g[i]=channel->flightFloorAxis[i];g[3]=channel->flightFloorLimit;
   float q[5]={channel->flightTargetSpeed,channel->flightDecay,channel->flightTurnDecay,channel->flightFall,channel->flightGravity};
   float h[3]={channel->handoverAcceleration,channel->handoverTurnAcceleration,channel->handoverMaxSeconds};
   MemoryBarrier();
   const bool handover=(epoch!=flightEpoch || !flightLoaded) && std::isfinite(h[0]) && h[0]>0;
   if(seq==channel->flightSequence && (!handover || headsetPose)){
     flightSeqSeen=seq;
     if(handover){
       flightMoving=wasMoving;
       captureCarry(now,cmd,epoch,h[0],std::isfinite(h[1]) ? h[1] : 0,std::isfinite(h[2]) ? h[2] : 0);
       flightMoving=false;
     }
     else if(epoch!=flightEpoch || !flightLoaded)clearCarry(); // another kind of motion took over: a carry is not kept under it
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
 flightMoving=stampAlive(now,static_cast<DWORD>(flightStamp),static_cast<LONG>(deadFlightMs)) &&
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
   const bool stale=!stampAlive(now,static_cast<DWORD>(flightStamp),static_cast<LONG>(staleFlightMs));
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

// Snap Roll (Channel turn block). State is global so the tests can reset it.
LONG turnEpochSeen{};
double turnFrom{}, turnSpeed{}, turnStart{}, turnGoal{}, turnEnd{}; // the running segment (see turnPos): angle and rad/s at its start, the roll clock at its start, the block's angle and seconds (a changed pair = a join)
double turnApplied{}, turnClock{}, turnLast{}; // angle applied so far for turnEpochSeen; the roll's own clock (seconds of roll: each pose adds at most .1, none while the pivot is gone); flightClock() at the last pose
bool turnEnded{}; // the epoch met a state where it may not run: no more steps, the ack keeps what was really applied
bool turnSet{},turnSetPending{}; // the epoch is a SET (turnPivot 66): it acts once, on the first pose that may run it
void bandTurnSet(); // Rubber Band's part of a SET (defined with the band below)
void swingTurnSet(); // Swing's part of a SET (defined with the swing below)
void(*turnReadHook)()=nullptr; void(*poseClosingHook)()=nullptr; // test seams: between readTurn's field reads and its recheck; right before the closing poseSequence increment
double turnRate{}; V turnAxisNow{}, turnPivotNow{}; // what the last step reported for pose prediction: rad/s about the raw axis through the raw pivot (0 = not turning)
double smoothstep3(double t){t=clampTo(t,0,1);return t*t*(3-2*t);}
// The join curve (also Swing's settle), u = 0..1 of `span` seconds: from -> goal, leaving with `speed` rad/s and arriving at rest.
double joinPos(double u,double from,double goal,double speed,double span){return from+(goal-from)*smoothstep3(u)+speed*span*u*(1-u)*(1-u);}
double joinSpeed(double u,double from,double goal,double speed,double span){return (goal-from)*6*u*(1-u)/span+speed*(1-u)*(1-3*u);}
// The segment's angle and speed (rad/s) on the roll clock: from -> goal over turnStart..turnEnd, leaving with speed turnSpeed. With from = speed = start = 0 this is the plain smoothstep.
double turnPos(double clock){
 const double span=turnEnd-turnStart;
 if(span<=0 || clock>=turnEnd)return turnGoal;
 return joinPos(clampTo((clock-turnStart)/span,0,1),turnFrom,turnGoal,turnSpeed,span);
}
double turnSpeedAt(double clock){
 const double span=turnEnd-turnStart;
 if(span<=0 || clock>=turnEnd)return 0;
 return joinSpeed(clampTo((clock-turnStart)/span,0,1),turnFrom,turnGoal,turnSpeed,span);
}
// Reads the block like readFlip does: false when the read is not consistent (nothing happens this pose).
constexpr LONG turnPointPivot=65; // turnPivot: the fixed raw point turnPoint
constexpr LONG turnSetPivot=66; // turnPivot (turnVersion 4): SET, the offset becomes the turn about the fixed raw point turnPoint, from the identity
constexpr float maxTurnPoint=100000,maxTurnAngle=700,maxTurnSeconds=700; // the app writes at most 100 turns (628.3 rad) and 600 s
constexpr double maxTurnRate=1000; // rad/s REPORTED to SteamVR; the turn itself is not limited
bool readTurn(LONG& epoch,LONG& pivot,V& axis,double& angle,double& seconds,V& point){
 LONG seq=channel->turnSequence;
 if(seq==0 || (seq&1))return false;
 MemoryBarrier();
 epoch=channel->turnEpoch;pivot=channel->turnPivot;
 float a[3]={channel->turnAxis[0],channel->turnAxis[1],channel->turnAxis[2]},ang=channel->turnAngle,sec=channel->turnSeconds;
 float pt[3]={channel->turnPoint[0],channel->turnPoint[1],channel->turnPoint[2]};
 if(turnReadHook)turnReadHook();
 MemoryBarrier();
 if(seq!=channel->turnSequence)return false;
 bool valid=true;for(float x:a)valid=valid && std::isfinite(x);
 valid=valid && std::isfinite(ang) && std::isfinite(sec) && std::abs(ang)<=maxTurnAngle && sec<=maxTurnSeconds;
 if(pivot==turnPointPivot || pivot==turnSetPivot){for(float x:pt)valid=valid && std::isfinite(x) && std::abs(x)<=maxTurnPoint;} // the point only counts with its own pivots
 if(!valid)return false;
 point=pivot==turnPointPivot || pivot==turnSetPivot ? V{pt[0],pt[1],pt[2]} : V{};
 V v{a[0],a[1],a[2]};const double length=std::sqrt(dot(v,v));
 if(epoch!=0 && length<=.5)return false;
 axis=length>.5 ? scaled(v,1/length) : V{};angle=ang;seconds=sec;
 return true;
}
// SET (turnVersion 4): all motion stops as a command 0 pose stops it (glide, spin, gravity speed, flight and its fall, the carry, the hold, the band's motion), and `applied` is the turn of `angle` about `axis`
// through the raw `point` from the IDENTITY: seen = rotate(q,raw)+point-rotate(q,point). The flight block that is written now is taken as read (a new update starts it again) and its stamp is dropped.
void applyTurnSet(V axis,double angle,V point){
 previousGlide={};previousSpin={};heldDevice=-1;suppress=false;glideVelocity={};angularVelocity={};gravitySpeed=0;flightTotal={};
 flightLast=-1;flightSpeed=flightSpin=flightFall=flightRate=0;flightGravity=0;flightVelocity={};flightHasPivot=false;flightMoving=false;flightStamp=0;flightLoaded=false;
 {const LONG seq=channel->flightSequence;flightSeqSeen=(seq&1) ? 0 : seq;}
 clearCarry();carryEpochNow=0;glideTaken=false;
 freezeShift={};previousShift={};dropFreezePins(); // the walk Freeze took off is dropped with the old offset (Freeze goes on from the new one)
 const double half=angle*.5,s=std::sin(half);
 const Q q=unit(Q{std::cos(half),axis.x*s,axis.y*s,axis.z*s});
 applied.rotation=q;
 applied.translation=point-rotate(q,point);
 turnApplied=angle;turnRate=0;
 bandTurnSet();
 swingTurnSet();
}
// One pose's share of the roll (see the Channel comment). Runs after the hold block, before the offset is published.
void stepTurn(DWORD now,bool alive){
 turnRate=0;
 LONG epoch{},pivot{};V axis{},point{};double angle{},seconds{};
 if(!readTurn(epoch,pivot,axis,angle,seconds,point))return;
 if(epoch==0){turnEpochSeen=0;turnApplied=0;turnEnded=false;turnSet=turnSetPending=false;turnFrom=turnSpeed=turnStart=turnGoal=turnEnd=0;return;}
 const double t=flightClock();
 if(epoch!=turnEpochSeen){turnEpochSeen=epoch;turnApplied=0;turnClock=0;turnLast=t;turnEnded=false;turnFrom=0;turnSpeed=0;turnStart=0;turnGoal=angle;turnEnd=seconds;turnSet=pivot==turnSetPivot;turnSetPending=turnSet;}
 else if(!turnSet && (angle!=turnGoal || seconds!=turnEnd)){ // a join (turnVersion 3): the totals of this epoch changed; carry on from the angle and speed it has
   turnSpeed=turnSpeedAt(turnClock);turnFrom=turnApplied;turnStart=turnClock;turnGoal=angle;turnEnd=seconds;
 }
 // The command is read again: the app writes it before the block, and process() read it before this block may have landed.
 MemoryBarrier();
 const int cmd=channel->command;
 if(!alive || cmd==0 || cmd>=16){turnEnded=true;turnSetPending=false;return;} // never later: a roll that may not run now is over, and the ack keeps the angle really applied
 if(turnSet){ // SET: once, in this very pose; a later pose, or a changed angle or seconds on the same epoch, does nothing
   if(turnSetPending && !turnEnded){turnSetPending=false;applyTurnSet(axis,angle,point);}
   return;
 }
 if(turnEnded)return;
 const double dt=clampTo(t-turnLast,0,.1);turnLast=t;
 V pivotRaw{};
 const int device=pivot>=1 && pivot<=64 ? static_cast<int>(pivot)-1 : -1; // no signed overflow for LONG_MIN
 if(pivot==turnPointPivot){
   pivotRaw=point; // a fixed raw point: no pose needed
 }else if(pivot==0){
   if(!headTime || now-headTime>300)return;
   pivotRaw=headset;
 }else{
   if(device<0 || !rawPositionTimes[device] || now-rawPositionTimes[device]>300)return;
   pivotRaw=rawPositions[device];
 }
 turnClock+=dt; // a pose gap or a missing pivot stretches the roll instead of releasing the missed share at once
 if(seconds>0)turnClock=std::min(turnClock,turnEnd); // capped: a join after the finish gets its full added time
 const double wanted=turnPos(turnClock);
 const double delta=wanted-turnApplied;
 if(std::abs(delta)<=1e-7)return;
 const Q old=applied.rotation;
 const double half=delta*.5,s=std::sin(half);
 const Q q{std::cos(half),axis.x*s,axis.y*s,axis.z*s};
 const Q next=unit(mul(old,q));
 const V oldT=applied.translation;
 const V newT=oldT+rotate(old,pivotRaw)-rotate(next,pivotRaw);
 // The glide's spin pivots are raw points: move them so the point they mean in the seen space stays.
 const Q back=inverse(next);
 rotationPivot=rotate(back,rotate(old,rotationPivot)+oldT-newT);
 previousPivot=rotate(back,rotate(old,previousPivot)+oldT-newT);
 applied.rotation=next;applied.translation=newT;turnApplied=wanted;
 if(seconds>0 && turnClock<turnEnd){turnRate=clampTo(turnSpeedAt(turnClock),-maxTurnRate,maxTurnRate);turnAxisNow=axis;turnPivotNow=pivotRaw;}
}

// Rubber Band (Channel band block, see the comment there). State is global so the tests can reset it with resetBand(). Everything here is behind bandOn: with the band off the offset paths above are untouched.
// The band works on `applied` only. A seen-frame (left) turn is mul(turn, rotation), as in coastRotation: E = mul(R, inverse(Ra)), R1 = mul(fromVector(e1), Ra).
constexpr LONG bandRotateFlag=1,bandFloorFlag=2,bandKeepTurnFlag=4,bandFreeTurnFlag=8,bandPauseFlag=16; // bit 2: the turn the user made stays (no spin), bit 3: free turn (the spin carries on, slowed by turnDamping only), bit 4: paused (the dashboard is open)
constexpr double bandFloorTolerance=.005; // the floor arms from this far below the limit (the limit is a float made from other floats), and then the head is put on the limit
struct BandParams{LONG epoch{},flags{};double omega{},damping{},gravity{},limit{};V up{};double turnDamping{};};
BandParams bandNow; // the last valid block (epoch 0 = off); never default or zero parameters while the epoch is not 0
bool bandOn{}; // the app is alive and the last valid epoch is not 0 (set by readBand once per pose)
Transform bandAnchor,bandWritten; // the pose the band pulls back to; the last transform the band itself wrote to `applied`
V bandVelocity{},bandE{},bandERate{},bandCaptureSpin{}; // the head's seen velocity; the rotation-vector error and its rate (the band's own continuous state, may pass pi); the hold's spin at its release
bool bandCapture{},bandFloorArmed{},bandFreeSeen{}; // bandFreeSeen: the last step ran in free turn mode
LONG bandSeqAtDeath{}; // the band sequence at the last pose the app was dead: a block with this sequence was left by an app that is gone
LONG bandYieldEpoch{}; // the epoch of the block that yielded to a hand-over (Smooth Reset): bandOn stays false while the block has this epoch; readBand forgets it when the epoch changes (0 and a dead app included)
double bandLast=-1;LONG bandEpochSeen{};int bandStateNow{}; // flightClock() at the last step; the epoch anchored for; 0 off, 1 held, 2 returning, 3 at rest, 4 paused
void(*bandReadHook)()=nullptr; // test seam: between readBand's field reads and its recheck
void resetBand(){bandNow={};bandOn=false;bandAnchor={};bandWritten={};bandVelocity={};bandE={};bandERate={};bandCaptureSpin={};bandCapture=false;bandFloorArmed=false;bandFreeSeen=false;bandLast=-1;bandEpochSeen=0;bandStateNow=0;bandSeqAtDeath=0;bandYieldEpoch=0;bandReadHook=nullptr;}
void clearBandMotion(){bandVelocity={};bandE={};bandERate={};bandCapture=false;}
void bandTurnSet(){ // a SET: the band's motion is over and, with the band on, it holds the new offset as its anchor (the same pose: it must not pull back to the old one)
 clearBandMotion();
 if(bandOn){bandAnchor=applied;bandWritten=applied;bandFloorArmed=false;bandFreeSeen=false;}
}
double bandNorm(V a){return std::sqrt(dot(a,a));}
bool bandFinite(V a){return std::isfinite(a.x) && std::isfinite(a.y) && std::isfinite(a.z);}
bool bandSame(const Transform& a,const Transform& b){
 return a.rotation.w==b.rotation.w && a.rotation.x==b.rotation.x && a.rotation.y==b.rotation.y && a.rotation.z==b.rotation.z &&
   a.translation.x==b.translation.x && a.translation.y==b.translation.y && a.translation.z==b.translation.z;
}
// The exact step of x'' + C x' + omega^2 x = 0 (x1 = a x0 + b v0, v1 = c x0 + d v0), the same law as Core/RubberBand.cs Transition, with the same relative critical band.
struct BandStep{double a,b,c,d;};
BandStep bandTransition(double omega,double damping,double dt){
 const double alpha=damping/2,w2=omega*omega,disc=alpha*alpha-w2,band=1e-6*w2;
 if(disc<-band){
   const double wd=std::sqrt(-disc),e=std::exp(-alpha*dt),s=std::sin(wd*dt),c=std::cos(wd*dt);
   return {e*(c+alpha/wd*s),e*s/wd,-e*w2/wd*s,e*(c-alpha/wd*s)};
 }
 if(disc<=band){
   const double e=std::exp(-alpha*dt);
   return {e*(1+alpha*dt),e*dt,-e*alpha*alpha*dt,e*(1-alpha*dt)};
 }
 const double root=std::sqrt(disc),r1=-alpha+root,r2=-alpha-root,e1=std::exp(r1*dt),e2=std::exp(r2*dt),gap=r1-r2;
 return {(r1*e2-r2*e1)/gap,(e1-e2)/gap,r1*r2*(e2-e1)/gap,(r1*e1-r2*e2)/gap};
}
// Reads the band block once per pose, like readTurn: a torn read keeps the previous values, epoch 0 always means off, and a block with any bad value is ignored as a whole.
void readBand(bool alive){
 if(!alive){ // a dead app's block is forgotten: an app that comes back only gets a band it writes itself (a new write changes the sequence), never one a crashed app left behind
   bandNow={};bandSeqAtDeath=channel->bandSequence;
   bandYieldEpoch=0;
   bandOn=false;
   return;
 }
 const LONG seq=channel->bandSequence;
 if(seq!=0 && !(seq&1) && seq!=bandSeqAtDeath){
   MemoryBarrier();
   const LONG epoch=channel->bandEpoch,flags=channel->bandFlags;
   const float omega=channel->bandOmega,damping=channel->bandDamping,gravity=channel->bandGravity,limit=channel->bandFloorLimit,turnDamping=channel->bandTurnDamping;
   const float axis[3]={channel->bandFloorAxis[0],channel->bandFloorAxis[1],channel->bandFloorAxis[2]};
   if(bandReadHook)bandReadHook();
   MemoryBarrier();
   if(seq==channel->bandSequence){
     if(epoch==0)bandNow.epoch=0;
     else{
       bool valid=std::isfinite(omega) && std::isfinite(damping) && std::isfinite(gravity) && std::isfinite(limit) && std::isfinite(turnDamping);
       for(float x:axis)valid=valid && std::isfinite(x);
       valid=valid && omega>=.01f && omega<=50.f && damping>=0.f && damping<=200.f && turnDamping>=0.f && turnDamping<=200.f && gravity>=0.f && gravity<=200.f && std::abs(limit)<=100000.f;
       const V up{axis[0],axis[1],axis[2]};
       const double length=valid ? std::sqrt(dot(up,up)) : 0;
       const bool usable=length>=.5 && length<=2;
       if(valid && (gravity>0.f || (flags&bandFloorFlag)) && !usable)valid=false; // the axis is needed for gravity and for the floor
       if(valid){
         const BandParams next{epoch,flags,omega,damping,gravity,limit,usable ? scaled(up,1/length) : V{},turnDamping};
         // the same epoch with another floor limit, axis or floor flag: the floor arms again where the head is (a changed limit must never move the head by the difference in one pose)
         if(next.epoch==bandNow.epoch && (next.limit!=bandNow.limit || (next.flags&bandFloorFlag)!=(bandNow.flags&bandFloorFlag) || next.up.x!=bandNow.up.x || next.up.y!=bandNow.up.y || next.up.z!=bandNow.up.z))bandFloorArmed=false;
         bandNow=next;
       }
     }
   }
 }
 if(bandNow.epoch!=bandYieldEpoch)bandYieldEpoch=0; // another epoch (0 too): the yield is over
 bandOn=alive && bandNow.epoch!=0 && bandNow.epoch!=bandYieldEpoch;
}
// Smooth Reset's hand-over capture (called by captureCarry, on a valid headset pose): the band first steps to this pose (bandStepToPose; the pose's own stepBand comes after the capture and finds the band yielded).
void stepBand(double clockNow,int cmd,bool validHeadsetPose);
void bandStepToPose(int cmd){
 if(bandOn)stepBand(flightClock(),cmd,true);
}
// The second part: while the band is returning (state 2, its block anchored) its head velocity joins `velocity` and its spin `spin`, both in the frame of `applied` like the glide's.
// The spin is the world-frame angular velocity of the band's rotation R = mul(fromVector(bandE), anchor rotation), from a 1 ms step of bandE / bandERate (the rate is not the spin when bandE is large); not finite = 0, at most 50 rad/s,
// and 0 with the keep-turn flag. Then the band yields in this very pose, whatever its state: bandOn is false while the block has this epoch (stepBand clears the band's motion), so the band never fights the carry or the flight.
V bandWorldSpin(V e,V rate,Q Ra){ // the spin of the rotation R = mul(fromVector(e), Ra) moving at `rate` (a 1 ms step); not finite = 0, at most 50 rad/s
 const Q R0=unit(mul(fromVector(e),Ra)),R1=unit(mul(fromVector(e+scaled(rate,1e-3)),Ra));
 V w=scaled(angularStep(unit(mul(R1,inverse(R0)))),1e3);
 const double speed=bandNorm(w);
 if(!bandFinite(w) || !std::isfinite(speed))return V{};
 return speed>50 ? scaled(w,50/speed) : w;
}
void bandHandOver(V& velocity,V& spin,bool& floorOn,V& floorNormal,double& floorGap){
 if(!bandOn)return;
 if((bandNow.flags&bandFloorFlag) && bandFloorArmed && bandNow.epoch==bandEpochSeen){ // the armed floor goes to the carry's floor guard (the band yields below): the gap is what stepBand compares, the head's displacement along the axis minus the limit
   const V head=rotate(applied.rotation,headset)+applied.translation;
   floorNormal=bandNow.up;floorGap=dot(head-headset,bandNow.up)-bandNow.limit;floorOn=true;
 }
 if(bandStateNow==2 && bandNow.epoch==bandEpochSeen && bandFinite(bandVelocity)){
   velocity=velocity+bandVelocity;
   if(!(bandNow.flags&bandKeepTurnFlag))spin=spin+bandWorldSpin(bandE,bandERate,bandAnchor.rotation); // also the free turn's spin (bandE is 0 there)
 }
 bandYieldEpoch=bandNow.epoch;
 bandOn=false;
}
// The hold's release: the first command < 16 pose after a hold, before the glide state is cleared. The head's seen velocity and the hold's spin carry on in the band.
void captureBandRelease(int cmd,DWORD now,double clockNow){
 if(heldDevice<0)return;
 if(cmd==3)bandFloorArmed=false; // a cancel puts the offset from before the hold back: the floor arms again from there. A normal release keeps the floor armed
 bandVelocity={};bandCaptureSpin={};
 if(cmd!=3 && clockNow-handSample<=.12){ // a cancel (3) keeps no motion
   const V w=angularVelocity;
   V velocity=glideVelocity;
   if(headTime && now-headTime<=300)velocity=velocity+cross(w,rotate(applied.rotation,headset-rotationPivot));
   if(bandFinite(w) && bandFinite(velocity)){bandCaptureSpin=w;bandVelocity=velocity;}
 }
 bandCapture=true; // stepBand converts the spin once `applied` is final for this pose
}
// The rotation `cur` has becomes the anchor's, with the anchor's head point (for the head h) kept; returns the anchor's rotation.
Q bandAdoptRotation(const Transform& cur,V h){
 Q Ra=bandAnchor.rotation;
 if(cur.rotation.w!=Ra.w || cur.rotation.x!=Ra.x || cur.rotation.y!=Ra.y || cur.rotation.z!=Ra.z){
   const V Ha=rotate(Ra,h)+bandAnchor.translation;
   Ra=cur.rotation;bandAnchor.rotation=Ra;bandAnchor.translation=Ha-rotate(Ra,h);
 }
 return Ra;
}
// One pose's share of the band (see the Channel comment). Runs after stepTurn, before the offset is published, on every pose; integrates only on a valid headset pose.
void stepBand(double clockNow,int cmd,bool validHeadsetPose){
 if(!bandOn){
   clearBandMotion();bandStateNow=0;bandLast=-1;bandEpochSeen=0;bandFloorArmed=false;bandFreeSeen=false;
   return;
 }
 if(cmd==0){ // `applied` was just cleared: the band rests at the identity, nothing is integrated
   bandAnchor={};bandWritten={};bandEpochSeen=bandNow.epoch;clearBandMotion();bandLast=-1;bandFloorArmed=false;bandFreeSeen=false;bandStateNow=3;
   return;
 }
 if(bandNow.epoch!=bandEpochSeen){ // a new epoch: anchor here, now (after every other block of this pose)
   bandAnchor=applied;bandWritten=applied;bandEpochSeen=bandNow.epoch;clearBandMotion();bandFloorArmed=false;bandFreeSeen=false;bandStateNow=2;
 }
 if(cmd>=16){
   bandStateNow=1;bandLast=clockNow;
   if((bandNow.flags&bandFloorFlag) && headTime){ // a drag cannot go through the floor: after the hold's move of this pose the head is lifted back onto the limit (the hold is incremental, so moving up works at once)
     const double height=dot(rotate(applied.rotation,headset)+applied.translation-headset,bandNow.up);
     if(!bandFloorArmed && height>=bandNow.limit-bandFloorTolerance)bandFloorArmed=true;
     if(bandFloorArmed && height<bandNow.limit)applied.translation=applied.translation+scaled(bandNow.up,bandNow.limit-height);
   }
   return;
 }
 if(bandNow.flags&bandPauseFlag){ // the dashboard is open: stand still in this very pose (any device's), keep the anchor, the epoch and the armed floor; the first step after it wakes from speed 0
   // the last step was a free turn's: the anchor's rotation is one step older than the offset's, so adopt it now (a switch to return mode during the pause must not turn that step back)
   if(bandFreeSeen && bandFinite(headset))bandAdoptRotation(applied,headset);
   clearBandMotion();bandLast=-1;bandWritten=applied;bandFreeSeen=false;bandStateNow=4;
   return;
 }
 if(bandStateNow==4)bandStateNow=2; // the pause is over: it pulls again (never straight to "at rest")
 if(!validHeadsetPose)return;
 if(!bandFinite(headset)){clearBandMotion();bandLast=-1;return;} // a garbage headset position must not get into the anchor; -1: the next good pose measures the way back to it again
 const double dt=bandLast<0 ? 0 : clampTo(clockNow-bandLast,0,.1);
 const bool wake=bandLast<0;
 bandLast=clockNow;
 const V h=headset;
 Q Ra=bandAnchor.rotation;
 const V Ha=rotate(Ra,h)+bandAnchor.translation;
 const Transform cur=applied;
 const bool keepTurn=(bandNow.flags&bandKeepTurnFlag)!=0;
 const bool freeTurn=!keepTurn && (bandNow.flags&bandFreeTurnFlag)!=0; // the turn is free: no spring on the rotation, the spin carries on
 const bool toFree=freeTurn && !bandFreeSeen && !bandCapture; // from return mode: the spin goes on without a jump
 const V carriedSpin=toFree ? bandWorldSpin(bandE,bandERate,Ra) : V{};
 if(keepTurn || freeTurn || bandFreeSeen){ // the rotation `applied` has now becomes the anchor's, with this pose's anchor head point kept: only the position is pulled back, the turn left is the spin (free) or nothing (keep). Free -> return does it once more, so nothing turns back
   Ra=bandAdoptRotation(cur,h);
   bandE={};
   if(toFree)bandERate=carriedSpin;
 }
 bandFreeSeen=freeTurn;
 if(keepTurn)bandCaptureSpin={};
 const V p=(rotate(cur.rotation,h)+cur.translation)-Ha; // from `applied` on every step: real head walking is absorbed
 const bool moved=!bandSame(cur,bandWritten);
 if(bandCapture){
   if(freeTurn){bandE={};bandERate=bandCaptureSpin;} // the release keeps the hold's spin
   else{
     const Q E=unit(mul(cur.rotation,inverse(Ra)));
     bandE=angularStep(E);
     if(bandNorm(bandE)>3.14159265358979-.05)bandERate=bandCaptureSpin;
     else bandERate=scaled(angularStep(unit(mul(fromVector(scaled(bandCaptureSpin,1e-3)),E)))-bandE,1e3);
   }
   const double rate=bandNorm(bandERate);
   if(!(rate<=50))bandERate=std::isfinite(rate) ? scaled(bandERate,50/rate) : V{};
   bandCapture=false;bandStateNow=2;
 }else if(wake || moved){
   bandE=angularStep(unit(mul(cur.rotation,inverse(Ra))));
   if(moved){bandVelocity={};bandERate={};bandStateNow=2;} // something else moved the offset: start from there
 }
 if(keepTurn){bandE={};bandERate={};} // the rotation error is zero by the adoption above
 else if(freeTurn)bandE={}; // the spin is all there is (bandERate: left turn in the frame of `applied`)
 const V up=bandNow.up;
 const bool floorOn=(bandNow.flags&bandFloorFlag)!=0;
 const double omega=bandNow.omega,omega2=omega*omega,damping=bandNow.damping,gravity=bandNow.gravity,limit=bandNow.limit;
 // The floor arms on where the head is NOW (before the rest check and the step), so gravity works after a Reset and a fall that crosses the limit on its first step is caught. Below the limit it stays unarmed: no snap.
 if(floorOn && !bandFloorArmed && dot(Ha+p-h,up)>=limit-bandFloorTolerance)bandFloorArmed=true;
 // gravity only while the floor is off or armed: the sag the spring settles at
 auto sagFor=[&](bool armed){return gravity>0 && (!floorOn || armed) ? scaled(up,-gravity/omega2) : V{};};
 // 0 = moving, 1 = at rest in the air (at the sag), 2 = at rest on the floor
 auto restKind=[&](V pp,V vv,V ee,V ss,bool armed,double position){
   if(bandNorm(vv)>=.002 || bandNorm(ss)>=.002 || bandNorm(ee)>=.0005)return 0;
   const V sag=sagFor(armed);
   if(bandNorm(pp-sag)<position)return 1;
   if(floorOn && armed){
     const V side=pp-scaled(up,dot(pp,up));
     if(dot(Ha+pp-h,up)-limit<position && dot(scaled(pp-sag,-omega2),up)<0 && bandNorm(side)<position)return 2;
   }
   return 0;
 };
 if(bandStateNow==3){ // at rest: stay without writing while it still holds (doubled position limit: no flicker)
   if(restKind(p,V{},bandE,V{},bandFloorArmed,.001)!=0)return;
   bandStateNow=2;
 }
 if(dt<=0)return;
 const V sag=sagFor(bandFloorArmed);
 const V q=p-sag;
 const BandStep step=bandTransition(omega,damping,dt);
 const V q1=scaled(q,step.a)+scaled(bandVelocity,step.b);
 V v1=scaled(q,step.c)+scaled(bandVelocity,step.d);
 V p1=q1+sag;
 V e1,s1; // the rotation: the spring on the rotation vector error with the turn damping (return), or the spin slowed by the turn damping alone (free: e1 = the turn made this step, bandE is 0)
 if(freeTurn){
   const double slow=bandNow.turnDamping,gain=slow>0 ? -std::expm1(-slow*dt)/slow : dt;
   e1=scaled(bandERate,gain);s1=scaled(bandERate,std::exp(-slow*dt));
 }else{
   // A turn damping of 0 in return mode is an older app (it never writes 812, the mapping is zero there): an undamped spring would swing forever, so the position's damping is used.
   const BandStep turn=bandTransition(omega,bandNow.turnDamping>0 ? bandNow.turnDamping : damping,dt);
   e1=scaled(bandE,turn.a)+scaled(bandERate,turn.b);
   s1=scaled(bandE,turn.c)+scaled(bandERate,turn.d);
 }
 bool armed=bandFloorArmed;
 if(floorOn && bandFinite(p1) && bandFinite(v1)){
   const double height=dot(Ha+p1-h,up);
   if(!armed && height>=limit-bandFloorTolerance)armed=true;
   if(armed && height<limit){
     // The head came through the floor: put it on it. The floor never bounces: the speed along up that went into it is 0, the sideways speed stays.
     const double vn=dot(v1,up);
     p1=p1+scaled(up,limit-height);
     if(vn<0)v1=v1-scaled(up,vn);
   }
 }
 const Q R1=unit(mul(fromVector(e1),Ra));
 const V T1=Ha+p1-rotate(R1,h);
 if(!bandFinite(p1) || !bandFinite(v1) || !bandFinite(e1) || !bandFinite(s1) || !bandFinite(T1) || !std::isfinite(R1.w) || !std::isfinite(R1.x) || !std::isfinite(R1.y) || !std::isfinite(R1.z)){
   clearBandMotion(); // never a NaN into `applied`
   return;
 }
 bandFloorArmed=armed;
 const int kind=restKind(p1,v1,freeTurn ? V{} : e1,s1,armed,.0005);
 if(kind!=0){ // at rest: snap exactly (the rotation to the anchor's, the position to the sag, or on the floor to the floor), never through the floor
   V settled=kind==1 ? sagFor(armed) : scaled(up,dot(p1,up));
   if(floorOn && armed){const double below=limit-dot(Ha+settled-h,up);if(below>0)settled=settled+scaled(up,below);} // an air rest never ends below the floor
   applied.rotation=Ra;applied.translation=Ha+settled-rotate(Ra,h);
   bandWritten=applied;
   bandVelocity={};bandE={};bandERate={};
   bandStateNow=3;
   return;
 }
 applied.rotation=R1;applied.translation=T1;
 bandWritten=applied;
 bandVelocity=v1;bandE=freeTurn ? V{} : e1;bandERate=s1; // free: the next step adopts this rotation
 bandStateNow=2;
}

// Freeze (Channel freeze block). State is global (further up) so the tests can reset it with resetFreeze().
constexpr LONG freezeHeightFlag=1;
constexpr double freezeMaxSpeed=100,freezeMaxPush=10000; // m/s and m/s^2: a reported head motion with a component beyond this is garbage and is not taken off
struct FreezeParams{LONG epoch{},flags{};V up{};uint64_t devices{};}; // devices: bit n = hold device n's position (bit 0, the headset, is never set)
FreezeParams freezeNow; // the last valid block (epoch 0 = off)
LONG freezeSeqAtDeath{}; // like bandSeqAtDeath: a block with this sequence was left by an app that is gone
void(*freezeReadHook)()=nullptr; // test seam: between readFreeze's field reads and its recheck
void resetFreeze(){freezeNow={};freezeShift={};previousShift={};freezeRaw={};freezeVelocity={};freezeAcceleration={};freezeHeadTime=0;freezeEpochSeen=0;freezeSeqAtDeath=0;freezeReadHook=nullptr;dropFreezePins();for(V& pin:freezePin)pin={};}
// Reads the block once per pose, like readBand: a torn read keeps the previous values, epoch 0 always means off, and a block with a bad value is ignored as a whole.
void readFreeze(bool alive){
 if(!alive){freezeNow={};freezeSeqAtDeath=channel->freezeSequence;return;} // a dead app's block is forgotten: only a new write counts again
 const LONG seq=channel->freezeSequence;
 if(seq==0 || (seq&1) || seq==freezeSeqAtDeath)return;
 MemoryBarrier();
 const LONG epoch=channel->freezeEpoch,flags=channel->freezeFlags,high=channel->freezeDevicesHigh;
 const float axis[3]={channel->freezeUp[0],channel->freezeUp[1],channel->freezeUp[2]};
 if(freezeReadHook)freezeReadHook();
 MemoryBarrier();
 if(seq!=channel->freezeSequence)return;
 if(epoch==0){freezeNow.epoch=0;return;}
 const V up{axis[0],axis[1],axis[2]};
 const double length=std::sqrt(dot(up,up));
 if(!(length>=.5 && length<=1.5))return; // NaN and Inf fail this too
 freezeNow={epoch,flags,scaled(up,1/length),(static_cast<uint32_t>(flags)&~1u) | (static_cast<uint64_t>(static_cast<uint32_t>(high))<<32)};
}
// The part of a head movement, velocity or acceleration that Freeze takes off: all of it with the height flag, else without its part along up. Never a NaN.
V frozenPart(V v){
 if(!(freezeNow.flags&freezeHeightFlag))v=v-scaled(freezeNow.up,dot(v,freezeNow.up));
 return bandFinite(v) ? v : V{};
}
// A reported head velocity or acceleration, or zero when a component is not finite or beyond `limit`.
V freezeSane(V v,double limit){
 return bandFinite(v) && std::abs(v.x)<=limit && std::abs(v.y)<=limit && std::abs(v.z)<=limit ? v : V{};
}
// Freeze's share of one pose: the head's movement since the last headset pose is taken off `applied`, so the publish, the latch, the resend, the display correction and command 0 all carry it.
// Runs before the command 0 clear and the glide. With a band or a swing on, with command 0 and with a dead app it only follows the head.
void stepFreeze(uint32_t index,const vr::DriverPose_t& p,int cmd,bool alive,double clockNow){
 const bool cleared=cmd==0 || !alive,excluded=bandNow.epoch!=0 || swingEpochOn;
 if(cleared){freezeShift={};previousShift={};dropFreezePins();} // `applied` is cleared right after, on every pose
 if(cleared || excluded || freezeNow.epoch==0){freezeVelocity={};freezeAcceleration={};}
 if(freezeNow.epoch==0){freezeEpochSeen=0;return;}
 if(index!=0 || !p.poseIsValid || !p.deviceIsConnected)return;
 const Q frame=p.qWorldFromDriverRotation;
 if(!std::isfinite(frame.w) || !std::isfinite(frame.x) || !std::isfinite(frame.y) || !std::isfinite(frame.z))return; // unit() would make it the identity: a wrong place, not a movement
 const Q world=unit(frame);
 const V raw=readVec(p.vecWorldFromDriverTranslation)+rotate(world,readVec(p.vecPosition));
 if(!bandFinite(raw) || std::abs(raw.x)>1e6 || std::abs(raw.y)>1e6 || std::abs(raw.z)>1e6)return; // a far-off garbage position would use up the offset's precision for good
 const V moved=raw-freezeRaw;
 freezeRaw=raw;freezeHeadTime=clockNow;
 const bool start=freezeNow.epoch!=freezeEpochSeen; // a new epoch: count from this pose, no shift in it
 if(start)freezeEpochSeen=freezeNow.epoch; // the shift so far stays: the offset still holds it
 if(cleared || excluded)return;
 freezeVelocity=frozenPart(freezeSane(rotate(world,readVec(p.vecVelocity)),freezeMaxSpeed));
 freezeAcceleration=frozenPart(freezeSane(rotate(world,readVec(p.vecAcceleration)),freezeMaxPush));
 if(start)return;
 const V delta=frozenPart(moved);
 applied.translation=applied.translation-rotate(applied.rotation,delta);
 beforeHold.translation=beforeHold.translation-rotate(beforeHold.rotation,delta); // a cancelled hold does not jump by the walk
 rotationPivot=rotationPivot+delta;previousPivot=previousPivot+delta; // the spin pivots are raw points: the seen point they mean stays
 freezeShift=freezeShift+delta;
}
// A hand's or tracker's sample is newer than the last headset pose (sent again: older), and the head has walked on in between, at its frozen speed. Added to freezeShift it is the shift at that sample's own time.
V freezeLead(double time,DWORD now){
 if(!headTime || now-headTime>300)return {};
 const V lead=scaled(freezeVelocity,clampTo(time-freezeHeadTime,-.1,.1));
 return {clampTo(lead.x,-1,1),clampTo(lead.y,-1,1),clampTo(lead.z,-1,1)}; // capped in time and length: a garbage velocity must not throw the space
}
Transform walkedOn(Transform offset,double time,DWORD now){ // the offset a device sampled at `time` is rewritten with
 offset.translation=offset.translation-rotate(offset.rotation,freezeLead(time,now));
 return offset;
}
// The frozen head motion off a device's reported velocity and acceleration, before any rewrite (driver frame, so it holds whatever offset turns the pose next).
void takeFrozenMotion(vr::DriverPose_t& p,DWORD now){
 if(!p.poseIsValid || !headTime || now-headTime>300)return;
 const Q back=inverse(unit(p.qWorldFromDriverRotation));
 const V velocity=rotate(back,freezeVelocity),acceleration=rotate(back,freezeAcceleration);
 p.vecVelocity[0]-=velocity.x;p.vecVelocity[1]-=velocity.y;p.vecVelocity[2]-=velocity.z;
 p.vecAcceleration[0]-=acceleration.x;p.vecAcceleration[1]-=acceleration.y;p.vecAcceleration[2]-=acceleration.z;
}
// Keeps a hand's or tracker's position where it was in the frozen frame (its height only with the height flag); its rotation and angular motion stay its own. Runs before the offset rewrite, so whatever moves the space carries it along.
void holdFrozenPlace(vr::DriverPose_t& p,unsigned index,double time,DWORD now){
 if(index==0 || index>=64)return;
 if(freezeNow.epoch==0 || !((freezeNow.devices>>index)&1)){freezePinned[index]=false;return;}
 if(!p.poseIsValid || !p.deviceIsConnected)return; // as stepFreeze: a broken pose touches neither the pose nor the pin
 const Q frame=p.qWorldFromDriverRotation;
 if(!std::isfinite(frame.w) || !std::isfinite(frame.x) || !std::isfinite(frame.y) || !std::isfinite(frame.z))return;
 const Q world=unit(frame);
 const V translation=readVec(p.vecWorldFromDriverTranslation),raw=translation+rotate(world,readVec(p.vecPosition));
 if(!bandFinite(raw) || std::abs(raw.x)>1e6 || std::abs(raw.y)>1e6 || std::abs(raw.z)>1e6)return;
 // What is held is the device's origin (what is seen), not its tracking point: the lever between them turns with the hand.
 const Q turn=p.qRotation;
 const V offset=readVec(p.vecDriverFromHeadTranslation);
 if(!std::isfinite(turn.w) || !std::isfinite(turn.x) || !std::isfinite(turn.y) || !std::isfinite(turn.z))return;
 if(!bandFinite(offset) || std::abs(offset.x)>10 || std::abs(offset.y)>10 || std::abs(offset.z)>10)return;
 const V lever=rotate(unit(mul(world,turn)),offset);
 if(!bandFinite(lever))return;
 const V shift=freezeShift+freezeLead(time,now);
 if(!freezePinned[index]){freezePin[index]=raw+lever-shift;freezePinned[index]=true;return;} // the same place: the pose and its velocity stay true
 const bool high=(freezeNow.flags&freezeHeightFlag)!=0;
 // Height free: along up the device is where it really is, and the pin takes that height, so that switching the flag on holds it there and not at an old one.
 const V rise=high ? V{} : scaled(freezeNow.up,dot(raw+lever-(freezePin[index]+shift),freezeNow.up));
 const V position=rotate(inverse(world),freezePin[index]+shift+rise-lever-translation);
 if(!bandFinite(position))return; // a finite position means a finite rise: the pin stays finite
 freezePin[index]=freezePin[index]+rise;
 p.vecPosition[0]=position.x;p.vecPosition[1]=position.y;p.vecPosition[2]=position.z;
 auto keep=[&](double* vector,double limit){ // no linear motion, but with the height free the device's own part along up
  const V own=high ? V{} : freezeSane(rotate(world,readVec(vector)),limit);
  const V left=rotate(inverse(world),scaled(freezeNow.up,dot(own,freezeNow.up)));
  vector[0]=left.x;vector[1]=left.y;vector[2]=left.z;
 };
 keep(p.vecVelocity,freezeMaxSpeed);keep(p.vecAcceleration,freezeMaxPush);
}

// Swing (Channel swing block): a pendulum about a fixed raw point, integrated here. State is global so the tests can reset it with resetSwing(). The offset is absolute, applied = start * turn(angle about the point),
// so the pivot's seen point stays, an end lands exactly on `start` and nothing drifts. The app's Swing.cs holds the same law and numbers.
constexpr LONG swingSettleFlag=1,swingPauseFlag=2; // bit 0 wins over bit 1
constexpr double swingPi=3.14159265358979323846,swingStep=.004,swingSettleSeconds=2,swingPushSeconds=.4,swingMaxRate=20,swingMoving=.02,swingLow=.05;
struct SwingParams{LONG epoch{},flags{},pushCount{},homeCount{};V point{},axis{};double omega2{},drag{},brake{},friction{},zone{},pushRate{};};
SwingParams swingNow; // the last valid block (epoch 0 = off)
LONG swingSeqAtDeath{}; // like bandSeqAtDeath: a block with this sequence was left by an app that is gone
LONG swingEpochSeen{},swingYieldEpoch{}; // the epoch running (0 = off); the epoch of the block that yielded to a hand-over
bool swingWrites{},swingSettling{}; // swingWrites: the swing owns `applied` (not after a hold or a hand-over ended it for this epoch)
Transform swingStart,swingWritten; // the offset at angle 0; the last offset the swing wrote (or took over)
V swingPoint{},swingAxis{}; // latched at the epoch
double swingAngle{},swingRate{},swingReport{}; // swingReport: the rate of this pose's reported velocities
double swingBudget{},swingDirection{}; // rad/s of push still to pay out, and its direction (0 = not latched)
double swingSettleTime{},swingSettleFrom{},swingSettleSpeed{},swingSettleTarget{},swingLast=-1; // swingLast: flightClock() at the last step, -1 = the next one starts from dt 0
LONG swingPushSeen{},swingHomeSeen{};int swingStateNow{}; // 0 off, 1 swinging, 2 settling, 3 at rest after settle, 4 paused
void(*swingReadHook)()=nullptr; // test seam: between readSwing's field reads and its recheck
void swingRest(){swingAngle=swingRate=swingBudget=swingDirection=0;swingSettling=false;swingLast=-1;}
void clearSwing(){swingRest();swingStart={};swingWritten={};swingEpochSeen=0;swingWrites=false;swingReport=0;swingStateNow=0;}
void resetSwing(){clearSwing();swingNow={};swingSeqAtDeath=0;swingYieldEpoch=0;swingPoint={};swingAxis={};swingEpochOn=false;swingReadHook=nullptr;}
void swingHandOver(){swingYieldEpoch=swingNow.epoch;swingWrites=false;}
void swingTurnSet(){ // a SET is the new low point: the swing hangs at rest there (a settle under way stays there too)
 swingAngle=swingRate=swingBudget=swingDirection=0;swingSettleFrom=swingSettleSpeed=swingSettleTarget=0;
 swingStart=swingWritten=applied;
}
Transform turnAbout(V axis,double angle,V point){ // the turn of `angle` about the unit `axis` through `point`
 const double s=std::sin(angle*.5);
 const Q q{std::cos(angle*.5),axis.x*s,axis.y*s,axis.z*s};
 return {q,point-rotate(q,point)};
}
// Reads the block once per pose, like readBand: a torn read keeps the previous values, epoch 0 always means off, and a block with any bad value is ignored as a whole.
void readSwing(bool alive){
 if(!alive){clearSwing();swingNow={};swingSeqAtDeath=channel->swingSequence;swingYieldEpoch=0;return;} // `applied` is cleared by command 0's rule, never homed
 const LONG seq=channel->swingSequence;
 if(seq==0 || (seq&1) || seq==swingSeqAtDeath)return;
 MemoryBarrier();
 const LONG epoch=channel->swingEpoch,flags=channel->swingFlags,pushes=channel->swingPushCount,homes=channel->swingHomeCount;
 const float point[3]={channel->swingPoint[0],channel->swingPoint[1],channel->swingPoint[2]},axis[3]={channel->swingAxis[0],channel->swingAxis[1],channel->swingAxis[2]};
 const float omega2=channel->swingOmega2,drag=channel->swingDrag,brake=channel->swingBrake,friction=channel->swingBrakeFriction,zone=channel->swingBrakeZone,pushRate=channel->swingPushRate;
 if(swingReadHook)swingReadHook();
 MemoryBarrier();
 if(seq!=channel->swingSequence)return;
 if(epoch==0)swingNow.epoch=0;
 else{
   auto in=[](float x,float low,float high){return x>=low && x<=high;}; // NaN and Inf fail
   bool valid=in(omega2,.01f,1000.f) && in(drag,0,50) && in(brake,0,50) && in(friction,0,200) && in(zone,.01f,3.15f) && in(pushRate,0,50);
   for(float x:point)valid=valid && in(x,-maxTurnPoint,maxTurnPoint);
   const V a{axis[0],axis[1],axis[2]};
   const double length=std::sqrt(dot(a,a));
   if(!valid || !(length>=.5 && length<=1.5))return;
   swingNow={epoch,flags,pushes,homes,{point[0],point[1],point[2]},scaled(a,1/length),omega2,drag,brake,friction,zone,pushRate};
 }
}
// The law over dt seconds, in steps of at most 4 ms: half damping and half friction (the foot brake, by how close to the low point), half kick, drift, and the three halves again in reverse.
void swingLaw(double dt){
 const int steps=static_cast<int>(std::ceil(dt/swingStep));
 const double h=dt/steps,cosZone=std::cos(swingNow.zone);
 for(int i=0;i<steps;++i){
   double push=0;
   if(swingBudget>0){
     if(std::abs(swingRate)>=swingMoving)swingDirection=swingRate>0 ? 1 : -1; // the way it moves
     else if(swingDirection==0){ // at rest: forward at the low point, else toward it
       const double a=std::remainder(swingAngle,2*swingPi);
       swingDirection=std::abs(a)<swingLow || a<0 ? 1 : -1;
     }
     const double amount=(std::min)(swingBudget,swingNow.pushRate/swingPushSeconds*h);
     push=swingDirection*amount/h;
     swingBudget-=amount;
     if(swingBudget<=1e-12){swingBudget=0;swingDirection=0;}
   }
   auto feet=[&]{return (std::max)(0.0,(std::cos(swingAngle)-cosZone)/(1-cosZone));}; // 1 at the low point, 0 from the zone's angle on
   auto damp=[&](double w){swingRate*=std::exp(-(swingNow.drag+w*swingNow.brake)*h/2);};
   auto rub=[&](double w){const double by=w*swingNow.friction*h/2;swingRate=swingRate>by ? swingRate-by : swingRate<-by ? swingRate+by : 0;}; // never past 0
   auto kick=[&]{swingRate+=(-swingNow.omega2*std::sin(swingAngle)+push)*h/2;};
   const double before=feet();
   damp(before);rub(before);kick();
   swingAngle+=swingRate*h;
   const double after=feet();
   kick();rub(after);damp(after);
   swingRate=clampTo(swingRate,-swingMaxRate,swingMaxRate);
 }
}
// The offset at angle 0 follows whatever else set `applied` (a Reset Offset turn): it is where the swing is now.
void swingRebase(){
 if(bandSame(applied,swingWritten))return;
 swingStart=compose(applied,turnAbout(swingAxis,-swingAngle,swingPoint));swingWritten=applied;
}
// A swing whose epoch is over (0 = off, or a new one) goes home: every stop ends level at the low point. Runs before the hold, a SET and a hand-over, so they take the homed offset.
void stopSwing(int cmd){
 if(swingEpochSeen==0 || swingNow.epoch==swingEpochSeen)return;
 MemoryBarrier();
 if(swingWrites && cmd!=0){
   if(channel->command==0){applied={};freezeShift={};previousShift={};dropFreezePins();} // written after process() read the command: honoured in this very pose
   else{swingRebase();applied=swingStart;}
 }
 clearSwing();
}
// One pose's share of the swing. Runs after stepTurn, before the band and the publish, on every pose; integrates only on a valid headset pose.
void stepSwing(double clockNow,int cmd,bool validHeadsetPose,DWORD now){
 swingReport=0;
 if(swingNow.epoch!=swingYieldEpoch)swingYieldEpoch=0; // another epoch (0 too): the yield is over
 if(swingNow.epoch==0)return; // stopSwing has ended what ran
 // The command is read again, as in stepTurn: the app writes it before the block.
 MemoryBarrier();
 const int current=channel->command;
 const bool cleared=cmd==0 || current==0,held=cmd>=16 || current>=16;
 if(cmd!=0 && current==0){applied={};freezeShift={};previousShift={};dropFreezePins();} // only this read saw command 0: the offset goes with the swing state below
 if(current>=16 && cmd<16 && cmd!=0 && swingWrites)return; // a hold process() has not acted on yet: the next pose
 if(held)swingWrites=false; // the hold has `applied` now
 if(swingWrites && !cleared)swingRebase();
 if(swingNow.epoch!=swingEpochSeen){ // (a running one was homed by stopSwing: a new one never starts tilted)
   swingRest();
   swingEpochSeen=swingNow.epoch;swingPoint=swingNow.point;swingAxis=swingNow.axis;
   swingStart=cleared ? Transform{} : applied;swingWritten=swingStart;
   swingPushSeen=swingNow.pushCount;swingHomeSeen=swingNow.homeCount; // the first counts are only the base
   swingWrites=!held && swingNow.epoch!=swingYieldEpoch;
   swingStateNow=1;
 }
 const unsigned pushes=static_cast<unsigned>(swingNow.pushCount)-static_cast<unsigned>(swingPushSeen);
 swingPushSeen=swingNow.pushCount;
 const bool home=swingNow.homeCount!=swingHomeSeen;
 swingHomeSeen=swingNow.homeCount;
 const bool settle=(swingNow.flags&swingSettleFlag)!=0,pause=!settle && (swingNow.flags&swingPauseFlag)!=0;
 if(!swingWrites){swingRest();swingStateNow=0;return;}
 if(cleared){swingRest();swingStart={};swingWritten={};swingStateNow=settle ? 3 : pause ? 4 : 1;return;} // `applied` was cleared: it hangs at rest at the identity
 if(home){swingRest();applied=swingStart;swingWritten=applied;swingStateNow=1;}
 if(pause){ // the angle stays; it goes on from speed 0
   swingRate=0;swingBudget=swingDirection=0;swingSettling=false;swingLast=-1;swingStateNow=4;
   return;
 }
 if(pushes!=0 && !settle)swingBudget+=(pushes<=3 ? pushes : 1)*swingNow.pushRate; // a count that went back, or jumped, is one push
 swingBudget=(std::min)(swingBudget,3*swingNow.pushRate);
 if(swingBudget<=0)swingDirection=0; // nothing left to pay out: the next push picks its own direction
 if(!settle){swingSettling=false;swingStateNow=1;}
 if(validHeadsetPose){
   const double dt=swingLast<0 ? 0 : clampTo(clockNow-swingLast,0,.1);
   swingLast=clockNow;
   if(settle && !swingSettling){ // the target is picked once: the low point nearest to where it is heading
     swingSettling=true;swingSettleTime=0;swingSettleFrom=swingAngle;swingSettleSpeed=swingRate;
     swingSettleTarget=2*swingPi*std::round((swingAngle+swingRate*.3)/(2*swingPi));
     swingBudget=swingDirection=0;swingStateNow=2;
   }
   if(settle && swingStateNow==2){
     swingSettleTime+=dt;
     const double u=swingSettleTime/swingSettleSeconds;
     if(u>=1-1e-9){ // done: exactly on the start
       swingAngle=swingSettleTarget;swingRate=0;swingStateNow=3;
       applied=swingStart;swingWritten=applied;
     }else{
       swingAngle=joinPos(u,swingSettleFrom,swingSettleTarget,swingSettleSpeed,swingSettleSeconds);
       swingRate=joinSpeed(u,swingSettleFrom,swingSettleTarget,swingSettleSpeed,swingSettleSeconds);
       applied=compose(swingStart,turnAbout(swingAxis,swingAngle,swingPoint));swingWritten=applied;
     }
   }else if(!settle && dt>0){
     swingLaw(dt);
     applied=compose(swingStart,turnAbout(swingAxis,swingAngle,swingPoint));swingWritten=applied;
   }
 }
 if((swingStateNow==1 || swingStateNow==2) && headTime && now-headTime<=300)swingReport=swingRate;
}

// The safety net: whatever made it (a field nobody checked, another driver's garbage pose), an offset with a NaN or an Inf never leaves process(), and no motion with one gets into the next pose.
// Finite means finite as a float too, which is how the offset is published and what SteamVR makes of a pose (1e308 is an Inf there). There is no other size limit: a legal offset has none.
// PoseCopy is what `applied` was before this pose's motion (after the swing's homing and Freeze's share, so it already agrees with swingStart and freezeShift), with the counters that say how much of the
// flight and of the roll it holds.
struct PoseCopy{Transform applied;V flightTotal{};double turnApplied{},turnClock{};LONG turnEpoch{};};
bool fits(V v){auto in=[](double x){return std::abs(x)<=(std::numeric_limits<float>::max)();};return in(v.x) && in(v.y) && in(v.z);} // NaN and Inf fail
bool offsetFinite(const Transform& t){return fits(t.translation) && std::isfinite(t.rotation.w) && std::isfinite(t.rotation.x) && std::isfinite(t.rotation.y) && std::isfinite(t.rotation.z);}
PoseCopy copyPose(){return {applied,flightTotal,turnApplied,turnClock,turnEpochSeen};}
bool motionFinite(){ // everything clearMotion() clears
 bool ok=fits({gravitySpeed,carrySpinSeconds,0});
 for(const V& v:{glideVelocity,angularVelocity,previousGlide,previousSpin,rotationPivot,previousPivot,bandVelocity,bandE,bandERate,bandCaptureSpin,carrySpinVector,carrySpinReported})ok=ok && fits(v);
 for(const CarryPart& part:carryParts)ok=ok && fits(part.velocity) && fits(part.reported) && fits(scaled(part.velocity,part.seconds));
 return ok;
}
void clearMotion(){
 glideVelocity={};angularVelocity={};previousGlide={};previousSpin={};gravitySpeed=0;rotationPivot={};previousPivot={};
 clearCarry();
 clearBandMotion();bandCaptureSpin={};bandLast=-1; // -1: the band's next step measures the way back to its anchor again
}
void catchGarbage(const PoseCopy& good){
 if(offsetFinite(applied)){
   if(!motionFinite())clearMotion(); // the offset is good: it stays, and so does a hold's grip
   if(!fits(previousHand))holdAgain=true; // but a garbage hand sample (a hold that only turns does not move the offset by it) is no place to go on from
   return;
 }
 const bool usable=offsetFinite(good.applied);
 applied=usable ? good.applied : Transform{};
 flightTotal=usable ? good.flightTotal : V{};
 clearMotion();
 holdAgain=true; // its samples may be garbage too
 // the roll did not turn in this pose: it goes on from where it was, like a roll whose pivot is gone
 turnApplied=turnEpochSeen==good.turnEpoch ? good.turnApplied : 0;turnClock=turnEpochSeen==good.turnEpoch ? good.turnClock : 0;turnRate=0;
 if(!usable){freezeShift={};previousShift={};dropFreezePins();swingRest();swingStart={};swingWritten={};} // the identity holds no walk and no swing, as after command 0
 // a swing or band whose own base is garbage starts here
 if(!offsetFinite(swingStart) || !offsetFinite(swingWritten)){swingRest();swingStart=swingWritten=applied;}
 if(!offsetFinite(bandAnchor))bandAnchor=applied;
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
 const bool alive=appAlive(now); // once per pose: a heartbeat that comes or goes mid-pose must not split it
 readFlip(alive);
 readGlide();
 readBand(alive); // once per pose, so the release capture, the hold and the step all see this pose's values
 readSwing(alive);
 swingEpochOn=swingNow.epoch!=0 || swingEpochSeen!=0; // before stopSwing: Freeze does not shift in the pose that homes the swing either
 stopSwing(cmd);
 readFreeze(alive);
 // Every pose releases what is not held any more: a sleeping controller sends none while it is off, and would wake up at its old pin.
 for(unsigned i=1;i<64;++i)if(freezeNow.epoch==0 || !((freezeNow.devices>>i)&1))freezePinned[i]=false;
 stepFreeze(index,p,cmd,alive,clockNow);
 PoseCopy good=copyPose();
 if(cmd==0 || !alive){previousGlide={};previousSpin={};applied={};heldDevice=-1;suppress=false;glideVelocity={};angularVelocity={};gravitySpeed=0;flightTotal={};clearBandMotion();good=copyPose();} // a cleared offset stays cleared
 else if(cmd<16){
   if(bandOn)captureBandRelease(cmd,now,clockNow); // the hold's motion goes to the band, before anything below clears it
   if(cmd>=0)glideTaken=false;
   if(cmd==3 && heldDevice>=0){applied=beforeHold;good.applied=applied;}
   if(bandOn || cmd>=0 || (heldDevice>=0 && clockNow-handSample>.12)){glideVelocity={};angularVelocity={};gravitySpeed=0;} // with the band on nothing glides, also under a negative command
   if(!bandOn && cmd<0 && heldDevice>=0 && clockNow-handSample<=.12){
     glideVelocity=glideVelocity+previousGlide;
     angularVelocity=angularVelocity+previousSpin;
   }
   previousGlide={};previousSpin={};
   if(!bandOn && cmd<0 && index==0 && p.poseIsValid && p.deviceIsConnected && !glideTaken){
     double seconds=clampTo(clockNow-glideTime,0,.1);
     coastRotation(applied,rotationPivot,angularVelocity,glideNow.spinResistance,seconds);
     coast(applied,glideVelocity,-1-cmd,seconds);
     Q frame=unit(p.qWorldFromDriverRotation);
     V raw=readVec(p.vecWorldFromDriverTranslation)+rotate(frame,readVec(p.vecPosition));
     for(int i=0;i<glideNow.walls;++i){
       const V inward=glideNow.wall[i].normal;
       double approach=dot(glideVelocity,inward);
       double distance=dot(applied.translation+rotate(applied.rotation,raw),inward)-glideNow.wall[i].distance;
       if(distance<=0 && approach<0){
         double penetration=(std::min)(-distance,-approach*seconds);
         applied.translation=applied.translation+scaled(inward,2*penetration);
         glideVelocity=glideVelocity-scaled(inward,2*approach);
       }
     }
     if(!glideNow.floorOk)gravitySpeed=0;
     else{
       const V normal=glideNow.normal;
       double acceleration= -9.80665*glideNow.gravity/100.0;
       applied.translation=applied.translation+scaled(normal,(gravitySpeed+.5*acceleration*seconds)*seconds);
       gravitySpeed+=acceleration*seconds;
       double height=dot(applied.translation+rotate(applied.rotation,raw),normal)-glideNow.floorOffset;
       double speed=dot(glideVelocity,normal)+gravitySpeed;
       double floor=glideNow.bounce ? glideNow.bounceOffset : dot(raw-freezeShift,normal)-glideNow.floorOffset; // Freeze's share does not count: a pinned height does not fall when crouching
       bool belowFloor=(glideNow.bounce || glideNow.gravity>0) && height<=floor && speed<0;
       bool aboveCeiling=glideNow.ceiling>0 && height>=glideNow.ceiling && speed>0;
       if(belowFloor || aboveCeiling){
         double boundary=belowFloor ? floor : glideNow.ceiling;
         bool rebound=aboveCeiling || glideNow.bounce;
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
   if(cmd==4 && !(seq&1) && seq!=lastReplay && alive){
     MemoryBarrier();
     auto r=channel->replayRotation;
     Q target{r[3],r[0],r[1],r[2]};
     MemoryBarrier();
     V axis{target.x,target.y,target.z};const double length=std::sqrt(target.w*target.w+dot(axis,axis));
     if(seq==channel->replaySequence && length>=.5 && length<=1.5){ // a bad rotation (NaN and Inf fail this) is ignored
       Q next=unit(mul(target,inverse(headOrientation)));
       applied.translation=applied.translation+rotate(applied.rotation,headset)-rotate(next,headset);
       applied.rotation=next;
       lastReplay=seq;
     }
   }
 }
 if(cmd>=16){clearCarry();glideTaken=false;} // a hold takes over: the carry and a taken glide are over
 takeFrozenMotion(p,now); // before the hold, so its drag acceleration uses the hand's speed relative to the body
 readFlight(now,cmd,alive,index==0 && p.poseIsValid && p.deviceIsConnected);
 stepFlight(now);
 stepCarry(now);
 if(cmd>=16 && alive && index==static_cast<unsigned>((cmd-16)%64)){
   if(!p.poseIsValid || !p.deviceIsConnected || !headTime || now-headTime>300){
     heldDevice=-1;suppress=true;glideVelocity={};angularVelocity={};gravitySpeed=0;previousGlide={};previousSpin={};
     
   }else if(!suppress){
     Q physical=unit(mul(world,p.qRotation));
          V hand=translation+rotate(world,readVec(p.vecPosition));
     const double brake=glideNow.brake*.12;
     const V shift=freezeShift+freezeLead(clockNow,now); // Freeze's shift at this hand sample
     if(heldDevice!=int(index) || holdAgain){
       if(heldDevice!=int(index)){ // a real new hold: it grabs what glides and remembers its start. A new grip does neither: the motion here is the hold's own
         previousGlide=glideNow.brake<100 ? glideVelocity+scaled(glideNow.normal,gravitySpeed) : V{};
         previousSpin=glideNow.brake<100 ? angularVelocity : V{};
         previousPivot=rotationPivot;
         beforeHold=applied;
       }
       holdAgain=false;
       initial=physical;heldDevice=int(index);previousHand=hand;previousShift=shift;
       glideVelocity={};angularVelocity={};gravitySpeed=0;sampledHandRotation=physical;handSample=clockNow;planeRate={};rotationDebt={1,0,0,0};
       if(bandOn){bandVelocity={};bandERate={};bandCapture=false;bandFreeSeen=false;} // a new hold: the band's own motion is over (the floor stays armed)
     }
     double driftSeconds=clampTo(clockNow-glideTime,0,.1);
     if(driftSeconds>0){
       coastRotation(applied,previousPivot,previousSpin,0,driftSeconds,brake);
       coast(applied,previousGlide,0,driftSeconds,brake);
       if(brake>0 && dot(previousGlide,previousGlide)<=.0004)previousGlide={};
       if(brake>0 && dot(previousSpin,previousSpin)<=.0004)previousSpin={};
     }
     Q delta=unit(mul(physical,inverse(initial)));
     const bool bandMovesOnly=bandOn && !(bandNow.flags&bandRotateFlag); // Rubber Band without 3D mode: the hold only moves
     if(bandMovesOnly)delta={1,0,0,0};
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
     const LONG pivotWanted=channel->pivotDevice;
     const int pivotDevice=pivotWanted>=1 && pivotWanted<=64 ? static_cast<int>(pivotWanted)-1 : -1; // no signed overflow for LONG_MIN
     const V last=previousHand+(shift-previousShift); // where the last hand sample is now: walking with Freeze on carries it along, so it drags nothing
     V pivot=last;
     if(pivotDevice>=0 && pivotDevice<64 && pivotDevice!=int(index) &&
        rawPositionTimes[pivotDevice] && now-rawPositionTimes[pivotDevice]<=300)
       pivot=rawPositions[pivotDevice];
     rotationPivot=pivotDevice>=0 && pivotDevice!=int(index) ? pivot : hand;
     V handMotion=rotationOnly ? V{} : last-hand;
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
       if(bandMovesOnly)spin={};
       angularVelocity=scaled(angularVelocity,1-blend)+scaled(spin,scale);
       sampledHandRotation=physical;
       handSample=clockNow;
       glideVelocity={glideVelocity.x*(1-blend)+pull.x*scale,glideVelocity.y*(1-blend)+pull.y*scale,glideVelocity.z*(1-blend)+pull.z*scale};
     }
     previousHand=hand;previousShift=shift;glideTime=clockNow;
   }
 }
 stepTurn(now,alive);
 catchGarbage(good); // before the swing and the band, so neither takes a garbage offset as its base
 good=copyPose();
 stepSwing(clockNow,cmd,index==0 && p.poseIsValid && p.deviceIsConnected,now);
 stepBand(clockNow,cmd,index==0 && p.poseIsValid && p.deviceIsConnected);
 catchGarbage(good);

 if(index==0 && p.poseIsValid && p.deviceIsConnected){
   InterlockedIncrement(&channel->poseSequence);
   const double values[]={applied.translation.x,applied.translation.y,applied.translation.z,
                          applied.rotation.x,applied.rotation.y,applied.rotation.z,applied.rotation.w};
   for(int i=0;i<7;++i)channel->poseOffset[i]=static_cast<float>(values[i]);
   publishCarry();
   channel->turnAckEpoch=turnEpochSeen;channel->turnAckAngle=static_cast<float>(turnApplied);
   channel->bandAckEpoch=bandEpochSeen;channel->bandState=bandStateNow;
   channel->freezeAckEpoch=freezeEpochSeen;
   channel->freezeShift[0]=static_cast<float>(freezeShift.x);channel->freezeShift[1]=static_cast<float>(freezeShift.y);channel->freezeShift[2]=static_cast<float>(freezeShift.z);
   channel->swingAckEpoch=swingEpochSeen;channel->swingState=swingStateNow;channel->swingAngle=static_cast<float>(swingAngle);channel->swingRate=static_cast<float>(swingRate);
   if(poseClosingHook)poseClosingHook();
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
 if(index!=0)holdFrozenPlace(p,index,clockNow,now); // before the identity's early return, and so that the flight velocity is taken at the held point
 const Transform scene=compose(flipFrame,applied);
 const bool valid=p.poseIsValid && p.deviceIsConnected;
 if(index==0 && valid)headSamples[headWritten++%headHistory]={scene,headOrientation,headset,flightClock()};
 // Pose sync: only with a streamed headset whose pose is fresh (headTime was just set for a valid headset update). Otherwise every device gets `scene` as before.
 const bool sync=channel->requiresDisplayCorrection && headTime && now-headTime<=100;
 bool latchChanged=false;
 if(!sync)latchValid=false;
 else if(index==0 && valid){latchChanged=!latchValid || !sameTransform(latched,scene);latched=scene;latchValid=true;}
 Transform offset=index!=0 && latchValid ? latched : scene; // the offset this device is rewritten with (the headset always uses `scene`)
 if(index>0 && index<64)remembered[index].applied=offset;
 if(latchChanged && resend){
   // Devices that updated before this headset update still hold the old offset in SteamVR: send their last pose again with the new one.
   for(unsigned i=1;i<64;++i){
     Remembered& r=remembered[i];
     const double age=clockNow-r.time;
     if(!r.seen || age<0 || age>.1 || !r.pose.poseIsValid || !r.pose.deviceIsConnected || sameTransform(r.applied,latched))continue;
     ResendEntry& entry=resend->entries[resend->count++];
     entry.index=i;entry.host=r.host;entry.slot=r.slot;entry.sequence=r.sequence;entry.pose=r.pose;
     takeFrozenMotion(entry.pose,now); // as its normal update does
     holdFrozenPlace(entry.pose,i,r.time,now);
     rewriteDevice(entry.pose,walkedOn(latched,r.time,now));
     entry.pose.poseTimeOffset-=age; // SteamVR then knows how old this pose really is
     r.applied=latched;
   }
 }
 if(index!=0){ // a hand or tracker is sampled at its own time, not at the last headset pose: without this it trails the head
   if(!channel->requiresDisplayCorrection && swingReport!=0 && swingLast>=0)offset=compose(offset,turnAbout(swingAxis,swingReport*clampTo(clockNow-swingLast,0,.1),swingPoint)); // the angle by now; the swing itself is not stepped
   offset=walkedOn(offset,clockNow,now);
 }
 if(!flightMoving && !carryActive && turnRate==0 && swingReport==0 && offset.rotation.w==1 && offset.rotation.x==0 && offset.rotation.y==0 && offset.rotation.z==0 &&
    offset.translation.x==0 && offset.translation.y==0 && offset.translation.z==0)return;
 // What Flight Mode adds to this device's motion in the frame the apps see: the space's velocity plus the turn about the pivot. SteamVR predicts a pose from the
 // velocity it is given (and never derives one from the offset changing), so without this a frame drawn between two poses is drawn where the device was.
 // Not with a streamed headset: its frames are drawn for the pose SteamVR predicted, and a pose pushed ahead by tens of metres per second no longer matches any pose
 // the display correction remembers (no frame is corrected, the runtime warps the uncorrected pose, and with no frame matched the app switches the driver features off).
 // Without it the frame is drawn for the pose of the last update, which the correction restores exactly; the picture then just trails by the update's age, evenly.
 V flightLinear{},flightAngular{};
 if((flightMoving || carryActive || turnRate!=0 || swingReport!=0) && p.poseIsValid && !channel->requiresDisplayCorrection){
   V point=rotate(offset.rotation,index==0 ? headset : translation+rotate(world,readVec(p.vecPosition)))+offset.translation;
   if(flightMoving){
     flightAngular=scaled(flightAxis,flightRate);
     flightLinear=flightVelocity;
     if(flightHasPivot)flightLinear=flightLinear+cross(flightAngular,point-(rotate(scene.rotation,flightPivot)+scene.translation));
   }
   if(turnRate!=0){ // a Snap Roll in progress: its turn about its pivot, in the frame the apps see (the flip included)
     const V spin=scaled(rotate(scene.rotation,turnAxisNow),turnRate);
     flightAngular=flightAngular+spin;
     flightLinear=flightLinear+cross(spin,point-(rotate(scene.rotation,turnPivotNow)+scene.translation));
   }
   if(swingReport!=0){ // the swing's turn about its pivot, in the same form
     const V spin=scaled(rotate(scene.rotation,swingAxis),swingReport);
     flightAngular=flightAngular+spin;
     flightLinear=flightLinear+cross(spin,point-(rotate(scene.rotation,swingPoint)+scene.translation));
   }
   if(carryActive){ // the hand-over's carry, only the share SteamVR was already told about before the capture (the flight block's; the glide was never reported): its twist at the head, in the frame the apps see
     const V spin=rotate(flipFrame.rotation,carryReportedSpinNow());
     flightAngular=flightAngular+spin;
     flightLinear=flightLinear+rotate(flipFrame.rotation,carryReportedVelocityNow())+cross(spin,point-(rotate(scene.rotation,headset)+scene.translation));
   }
 }
 if(!fits(flightLinear) || !fits(flightAngular))flightLinear=flightAngular={}; // a pivot with a garbage pose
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
HMODULE layerModule{}; // the DLL that held layerTarget when it was hooked (may be a third-party wrapper)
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
         // A frame that fits a remembered pose is a frame of the offset space (SteamVR only ever gets the rewritten headset pose), so it is always put back.
         // It used to be left alone when the newest pose without the offset fit it better. With a small offset (a few degrees, a few cm) a turning head's frame is
         // drawn further ahead of every remembered pose than the offset is big, that test then flipped from frame to frame and the view jumped by the offset.
         if(!sameTransform(scene,Transform{})){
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

// Wrapper drivers (AmplifiedFrames) patch the host's vtable, so they run before our inline hook and hand us their own shim of the headset.
// The driver that really owns it is then only visible as a caller of TrackedDeviceAdded: the first stack frame `known` accepts, or -1.
template<class Known> int firstStreamingCaller(void* const* frames,int count,Known known){
 for(int i=0;i<count;++i)if(known(frames[i]))return i;
 return -1;
}
struct DisplayPlan{bool requiresCorrection,hook;};
// wrappedFound: a streaming driver is behind a display and device we do not know; the SubmitLayer to hook is then the wrapper's.
DisplayPlan planDisplay(bool displayKnown,bool deviceKnown,bool vrlinkSerial,bool wrappedFound,bool hasCallback){
 return {displayKnown || deviceKnown || vrlinkSerial || wrappedFound, displayKnown || (wrappedFound && hasCallback)};
}
// The linker can fold identical functions (/OPT:ICF): a thin wrapper's SubmitLayer may then be the very code of another method, which our hook would take over.
bool sharesEntry(void* callback,void* const* entries,int count){
 for(int i=0;i<count;++i)if(entries[i]==callback)return true;
 return false;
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
 if(channel && appAlive(GetTickCount())){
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
 const bool deviceKnown=streamingDisplay(deviceModule)!=nullptr;
 HMODULE wrapped{};
 if(!driver && !deviceKnown){
   void* frames[32];
   const int count=CaptureStackBackTrace(0,32,frames,nullptr);
   const int found=firstStreamingCaller(frames,count,[](void* frame){return streamingDisplay(moduleForAddress(frame))!=nullptr;});
   if(found>=0)wrapped=moduleForAddress(frames[found]);
 }
 const DisplayPlan plan=planDisplay(driver!=nullptr,deviceKnown,serial && std::strncmp(serial,"VRLINKHMD",9)==0,wrapped!=nullptr,callback!=nullptr);
 const bool requiresCorrection=plan.requiresCorrection;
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
   char wrappedModule[64]{},line[384];
   moduleName(wrapped,wrappedModule);
   std::snprintf(line,sizeof line,"OVR Space Control: HMD %s module=%s directModeDisplay=%s displayCorrectionRequired=%s wrappedDriver=%s",
                 serialPrefix,hmdModule[0] ? hmdModule : "unknown",displayModule[0] ? displayModule : "none",requiresCorrection ? "yes" : "no",
                 wrappedModule[0] ? wrappedModule : "none");
   vr::VRDriverLog()->Log(line);
 }
 if(!plan.hook)return accepted;
 // Only a wrapper's SubmitLayer is checked against the 6 ITrackedDeviceServerDriver methods of its shim; a known display is hooked as before.
 if(wrapped && sharesEntry(callback,*reinterpret_cast<void***>(device),6)){
   char module[64]{},line[192];
   moduleName(moduleForAddress(callback),module);
   std::snprintf(line,sizeof line,"OVR Space Control: display hook skipped, the wrapper's SubmitLayer is shared with another method module=%s",module);
   vr::VRDriverLog()->Log(line);
   return accepted;
 }
 if(!layerTarget){
   MH_STATUS status=MH_CreateHook(callback,reinterpret_cast<void*>(submitDisplay),reinterpret_cast<void**>(&originalLayer));
   if(status==MH_OK){
     layerTarget=callback;
     layerModule=moduleForAddress(callback);
     status=MH_EnableHook(callback);
     if(status==MH_OK){
       if(wrapped){
         char through[64]{},real[64]{},line[256];
         moduleName(layerModule,through);moduleName(wrapped,real);
         std::snprintf(line,sizeof line,"OVR Space Control: display pose correction connected through %s (real display %s)",through,real);
         vr::VRDriverLog()->Log(line);
       }else vr::VRDriverLog()->Log(driver);
       if(channel)InterlockedExchange(&channel->displayHookInstalled,1);
     }
   }
   if(status!=MH_OK){
     char module[64]{},line[192];
     moduleName(moduleForAddress(callback),module);
     std::snprintf(line,sizeof line,"OVR Space Control: display hook failed (%s) module=%s",MH_StatusToString(status),module);
     vr::VRDriverLog()->Log(line);
   }
 }
 // A reconnected headset gets a new component instance behind the same hooked callback;
 // track the latest one so submitDisplay keeps correcting it.
 if(callback==layerTarget){
   std::lock_guard<std::mutex> guard(poseLock);
   displayComponent=component;
 }
 return accepted;
}
void initChannel(){ // the driver's fields back to zero, then the versions of what it supports
 std::memset(const_cast<LONG*>(&channel->diagVersion),0,sizeof(Channel)-offsetof(Channel,diagVersion));
 channel->diagVersion=1;
 channel->flipVersion=1;
 channel->flightVersion=3;
 channel->turnVersion=4;
 channel->bandVersion=3;
 channel->freezeVersion=3;
 channel->swingVersion=1;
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
   initChannel();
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
   if(initialized){inputLogging=false;removeInputHooks(false);if(layerTarget){if(moduleForAddress(layerTarget)==layerModule)MH_DisableHook(layerTarget);layerTarget=nullptr;}for(auto& t:addTargets)if(t){MH_DisableHook(t);t=nullptr;}for(auto& t:targets)if(t){MH_DisableHook(t);t=nullptr;}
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
