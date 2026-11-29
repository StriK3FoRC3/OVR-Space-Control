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
 volatile LONG stickInvert, stickHandleCount;};
static_assert(offsetof(Channel,smoothing)==192 && offsetof(Channel,diagVersion)==196 && offsetof(Channel,flipVersion)==376 && offsetof(Channel,stickInvert)==412 && sizeof(Channel)==420,"Channel layout is shared with RotationDriver.cs");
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
   if(seq==channel->flipSequence)flipRead={unit({f[6],f[3],f[4],f[5]}),{f[0],f[1],f[2]}};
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
DWORD handSample{}, glideTime{};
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

void process(uint32_t index,vr::DriverPose_t& p,bool capture=false){
 std::lock_guard<std::mutex> guard(poseLock);
 if(!channel)return;
 InterlockedIncrement(index==0 ? &channel->hmdPoseUpdates : &channel->otherPoseUpdates);
 DWORD now=GetTickCount();
 const int cmd=channel->command;
 readFlip(now);
 if(cmd==0 || now-static_cast<DWORD>(channel->heartbeat)>2000){previousGlide={};previousSpin={};applied={};heldDevice=-1;suppress=false;glideVelocity={};angularVelocity={};gravitySpeed=0;}
 else if(cmd<16){
   if(cmd==3 && heldDevice>=0)applied=beforeHold;
   if(cmd>=0 || (heldDevice>=0 && now-handSample>120)){glideVelocity={};angularVelocity={};gravitySpeed=0;}
   if(cmd<0 && heldDevice>=0 && now-handSample<=120){
     glideVelocity=glideVelocity+previousGlide;
     angularVelocity=angularVelocity+previousSpin;
   }
   previousGlide={};previousSpin={};
   if(cmd<0 && index==0 && p.poseIsValid && p.deviceIsConnected){
     double seconds=(std::min)(now-glideTime,100ul)/1000.0;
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
   if(index==0 || heldDevice>=0)glideTime=now;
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
       glideVelocity={};angularVelocity={};gravitySpeed=0;sampledHandRotation=physical;handSample=now;planeRate={};rotationDebt={1,0,0,0};
     }
     double driftSeconds=(std::min)(now-glideTime,100ul)/1000.0;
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
     const double seconds=(std::min)(now-handSample,60ul)/1000.0;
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
     DWORD elapsed=now-handSample;
     if(elapsed>0){
       double blend=-std::expm1(-static_cast<double>(elapsed)/35.0);
       double scale=1000.0*blend/elapsed;
       // Momentum follows the rotation actually applied. With plane steering (3D Flight) a steady tilt keeps turning while
       // the hand barely moves, so measuring the hand's own rotation would leave no momentum to coast with on release.
       V spin=rotate(previous.rotation,angularStep(smoothedTurn ? delta : unit(mul(physical,inverse(sampledHandRotation)))));
       angularVelocity=scaled(angularVelocity,1-blend)+scaled(spin,scale);
       sampledHandRotation=physical;
       handSample=now;
       glideVelocity={glideVelocity.x*(1-blend)+pull.x*scale,glideVelocity.y*(1-blend)+pull.y*scale,glideVelocity.z*(1-blend)+pull.z*scale};
     }
     previousHand=hand;glideTime=now;
   }
 }

 if(index==0 && p.poseIsValid && p.deviceIsConnected){
   InterlockedIncrement(&channel->poseSequence);
   const double values[]={applied.translation.x,applied.translation.y,applied.translation.z,
                          applied.rotation.x,applied.rotation.y,applied.rotation.z,applied.rotation.w};
   for(int i=0;i<7;++i)channel->poseOffset[i]=static_cast<float>(values[i]);
   InterlockedIncrement(&channel->poseSequence);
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
 if(scene.rotation.w==1 && scene.rotation.x==0 && scene.rotation.y==0 && scene.rotation.z==0 &&
    scene.translation.x==0 && scene.translation.y==0 && scene.translation.z==0)return;
 if(index==0){
   if(!p.poseIsValid || !p.deviceIsConnected)return;
   Q local=unit(mul(mul(inverse(world),scene.rotation),world));
   p.qRotation=unit(mul(local,p.qRotation));
   V position=rotate(inverse(world),rotate(scene.rotation,headset)+scene.translation-translation);
   p.vecPosition[0]=position.x;p.vecPosition[1]=position.y;p.vecPosition[2]=position.z;
   for(double* vector : {p.vecVelocity,p.vecAcceleration,p.vecAngularVelocity,p.vecAngularAcceleration}){
     V rotated=rotate(local,readVec(vector));
     vector[0]=rotated.x;vector[1]=rotated.y;vector[2]=rotated.z;
   }
   return;
 }
 p.qWorldFromDriverRotation=unit(mul(scene.rotation,world));
 V t=rotate(scene.rotation,translation)+scene.translation;
 p.vecWorldFromDriverTranslation[0]=t.x;p.vecWorldFromDriverTranslation[1]=t.y;p.vecWorldFromDriverTranslation[2]=t.z;
}
template<int Slot> void submit(void* host,uint32_t index,const vr::DriverPose_t& incoming,uint32_t size){
 if(size!=sizeof(vr::DriverPose_t)){original[Slot](host,index,incoming,size);return;}
 auto pose=incoming;
 process(index,pose,true);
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
     const Transform scene=compose(flipFrame,applied);
     Q virtualHead=unit(mul(scene.rotation,headOrientation));
     V virtualPosition=rotate(scene.rotation,headset)+scene.translation;
     for(auto& eye:outgoing){
       double transformed=poseError(eye.mHmdPose,virtualHead,virtualPosition);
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

// Thumbstick inversion. Every scalar input component created as a thumbstick's X axis (/input/joystick/x: Touch, Windows MR, Pico; /input/thumbstick/x: Index)
// is remembered by handle; trackpads (Vive wands, Index's /input/trackpad/x) are left alone. Its updates are negated while the app asks for it.
constexpr int stickSlots=32;
volatile LONG64 stickHandles[stickSlots]{};
volatile LONG stickUsed{};
LONG stickWrites{};
std::mutex stickLock;
bool isStickX(const char* name){return name && (!std::strcmp(name,"/input/joystick/x") || !std::strcmp(name,"/input/thumbstick/x"));}
// Returns true when the handle was not known yet. Handles are global to the driver: the same table serves every IVRDriverInput version.
bool noteScalar(const char* name,vr::VRInputComponentHandle_t handle){
 if(!isStickX(name))return false;
 LONG used;
 {
   std::lock_guard<std::mutex> guard(stickLock);
   for(LONG i=0;i<stickUsed;++i)if(static_cast<vr::VRInputComponentHandle_t>(stickHandles[i])==handle)return false;
   stickHandles[stickWrites++%stickSlots]=static_cast<LONG64>(handle);
   MemoryBarrier();
   if(stickUsed<stickSlots)stickUsed=stickWrites;
   used=stickUsed;
 }
 std::lock_guard<std::mutex> guard(poseLock);
 if(channel)channel->stickHandleCount=used;
 return true;
}
// The hot path: a scalar that is not a known stick axis costs one short scan and nothing else.
float stickValue(vr::VRInputComponentHandle_t handle,float value){
 LONG used=stickUsed;
 bool known=false;
 for(LONG i=0;i<used && !known;++i)known=static_cast<vr::VRInputComponentHandle_t>(stickHandles[i])==handle;
 if(!known)return value;
 std::lock_guard<std::mutex> guard(poseLock);
 if(!channel || !channel->stickInvert || GetTickCount()-static_cast<DWORD>(channel->heartbeat)>2000)return value;
 return 0.f-value;
}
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
 if(result==vr::VRInputError_None && handle && noteScalar(name,*handle) && inputLogging){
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
 return originalUpdateScalar[Slot](input,handle,stickValue(handle,value),timeOffset);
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
   if(channel && channel->flipVersion<2){channel->flipVersion=2;announce=true;}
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
void removeInputHooks(){
 std::lock_guard<std::mutex> guard(inputHookLock);
 for(auto& t:createTargets)if(t){MH_DisableHook(t);MH_RemoveHook(t);t=nullptr;}
 for(auto& t:updateTargets)if(t){MH_DisableHook(t);MH_RemoveHook(t);t=nullptr;}
 if(genericInterfaceTarget){MH_DisableHook(genericInterfaceTarget);MH_RemoveHook(genericInterfaceTarget);genericInterfaceTarget=nullptr;}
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
   if(!channel || MH_Initialize()!=MH_OK){Cleanup();return vr::VRInitError_Driver_Failed;}
   initialized=true; channel->command=0; channel->server=0; channel->requiresDisplayCorrection=0;
   std::memset(const_cast<LONG*>(&channel->diagVersion),0,sizeof(Channel)-offsetof(Channel,diagVersion));
   channel->diagVersion=1;
   channel->flipVersion=1;
   stickUsed=0;stickWrites=0;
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
   channel->server=GetCurrentProcessId();
   return vr::VRInitError_None;
 }
 void Cleanup() override{
   if(channel)channel->server=0;
   if(initialized){inputLogging=false;removeInputHooks();if(layerTarget){MH_DisableHook(layerTarget);MH_RemoveHook(layerTarget);layerTarget=nullptr;}for(auto& t:addTargets)if(t){MH_DisableHook(t);MH_RemoveHook(t);t=nullptr;}for(auto& t:targets)if(t){MH_DisableHook(t);MH_RemoveHook(t);t=nullptr;}MH_Uninitialize();initialized=false;}
   {
     // A pose or display callback may still be running on another thread; wait for it
     // and make later callers see a null channel before the view goes away.
     std::lock_guard<std::mutex> guard(poseLock);
     if(channel){UnmapViewOfFile(channel);channel=nullptr;}
     displayComponent=nullptr;
   }
   if(mapping){CloseHandle(mapping);mapping=nullptr;}
   VR_CLEANUP_SERVER_DRIVER_CONTEXT();
 }
 const char* const* GetInterfaceVersions()override{return vr::k_InterfaceVersions;}
 void RunFrame()override{
   if(captureFinished)return;
   unsigned count;
   {
     std::lock_guard<std::mutex> guard(poseLock);
     if(!channel || !sampleCount || (channel->command>=16 && sampleCount<sampleLimit))return;
     captureFinished=true;
     count=sampleCount;
   }
   wchar_t name[32768];
   HMODULE module=moduleForAddress(reinterpret_cast<void*>(submit<0>));
   DWORD length=GetModuleFileNameW(module,name,32768);
   if(!length || length>=32768)return;
   std::filesystem::path folder(name);
   for(int level=0;level<5;level++)folder=folder.parent_path();
   auto path=folder/L"3d-drag-trace.csv";
   FILE* file=nullptr;
   if(_wfopen_s(&file,path.c_str(),L"w") || !file)return;
   std::fprintf(file,"arrival_s,device,class,pose_offset_s,in_x,in_y,in_z,out_x,out_y,out_z,drag_x,drag_y,drag_z,drag_qw,drag_qx,drag_qy,drag_qz\n");
   int classes[64]{};
   for(unsigned i=0;i<count;i++){
     const auto& v=samples[i];
     if(v.device>=64)continue;
     if(!classes[v.device]){
       auto handle=vr::VRProperties()->TrackedDeviceToPropertyContainer(v.device);
       classes[v.device]=vr::VRProperties()->GetInt32Property(handle,vr::Prop_DeviceClass_Int32);
     }
     std::fprintf(file,"%.7f,%u,%d,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f,%.7f\n",
       v.arrival-samples[0].arrival,v.device,classes[v.device],v.poseOffset,
       v.incoming.x,v.incoming.y,v.incoming.z,v.outgoing.x,v.outgoing.y,v.outgoing.z,
       v.sceneOffset.x,v.sceneOffset.y,v.sceneOffset.z,v.sceneRotation.w,v.sceneRotation.x,v.sceneRotation.y,v.sceneRotation.z);
   }
   std::fclose(file);
 }
 bool ShouldBlockStandbyMode()override{return false;}
 void EnterStandby()override{if(channel)channel->command=0;}
 void LeaveStandby()override{}
};
Provider provider;
}
extern "C" __declspec(dllexport) void* HmdDriverFactory(const char* name,int* error){
 if(name && !std::strcmp(name,vr::IServerTrackedDeviceProvider_Version))return &provider;
 if(error)*error=vr::VRInitError_Init_InterfaceNotFound;
 return nullptr;
}
