// Exercise the same pose processing used by the SteamVR provider without registering it.
#include "Driver.cpp"
#include <cstdio>

bool approximatelyEqual(double expected,double actual){return std::abs(expected-actual)<1e-8;}
// Orientation of a pose matrix (its columns are the turned axes, as poseError reads them).
Q fromMatrix(const vr::HmdMatrix34_t& pose){
 const auto& m=pose.m;
 const double trace=m[0][0]+m[1][1]+m[2][2];
 Q q{};
 if(trace>0){double s=std::sqrt(trace+1)*2;q={.25*s,(m[2][1]-m[1][2])/s,(m[0][2]-m[2][0])/s,(m[1][0]-m[0][1])/s};}
 else if(m[0][0]>m[1][1] && m[0][0]>m[2][2]){double s=std::sqrt(1+m[0][0]-m[1][1]-m[2][2])*2;q={(m[2][1]-m[1][2])/s,.25*s,(m[0][1]+m[1][0])/s,(m[0][2]+m[2][0])/s};}
 else if(m[1][1]>m[2][2]){double s=std::sqrt(1+m[1][1]-m[0][0]-m[2][2])*2;q={(m[0][2]-m[2][0])/s,(m[0][1]+m[1][0])/s,.25*s,(m[1][2]+m[2][1])/s};}
 else{double s=std::sqrt(1+m[2][2]-m[0][0]-m[1][1])*2;q={(m[1][0]-m[0][1])/s,(m[0][2]+m[2][0])/s,(m[1][2]+m[2][1])/s,.25*s};}
 return unit(q);
}
struct Fake{
  static vr::EVRInputError create(void*,vr::PropertyContainerHandle_t container,const char*,vr::VRInputComponentHandle_t* handle,vr::EVRScalarType,vr::EVRScalarUnits){*handle=container;return vr::VRInputError_None;}
  static vr::EVRInputError update(void*,vr::VRInputComponentHandle_t handle,float value,double){
    // vrserver's real function may call back into the hooks: the driver must never be holding one of its locks when it calls an original.
    for(std::mutex* lock:{&poseLock,&stickLock,&inputHookLock}){if(lock->try_lock())lock->unlock();else heldLock=true;}
    seen=value;if(calls<16){loggedHandle[calls]=handle;loggedValue[calls]=value;}++calls;return vr::VRInputError_None;}
  static inline bool heldLock=false;
  static inline float seen=0;
  static inline int calls=0; // every update that reached the original, in order (the first 16)
  static inline vr::VRInputComponentHandle_t loggedHandle[16]{};
  static inline float loggedValue[16]{};
};
// Fake drivers: a context whose GetGenericInterface hands out input objects with their own vtables, like another driver's context would.
namespace Ctx{
 inline int created=0,seenFrom=0;
 inline float seen=0;
 template<int N> vr::EVRInputError create(void*,vr::PropertyContainerHandle_t container,const char*,vr::VRInputComponentHandle_t* handle,vr::EVRScalarType,vr::EVRScalarUnits){*handle=container+N;created=N;return vr::VRInputError_None;}
 template<int N> vr::EVRInputError update(void*,vr::VRInputComponentHandle_t,float value,double){seen=value;seenFrom=N;return vr::VRInputError_None;}
 void* stub(){return nullptr;}
 struct Object{void** table;};
#define FAKE_TABLE(N) void* table##N[4]={reinterpret_cast<void*>(stub),reinterpret_cast<void*>(stub),reinterpret_cast<void*>(create<N>),reinterpret_cast<void*>(update<N>)};Object object##N{table##N};
 FAKE_TABLE(1) FAKE_TABLE(2) FAKE_TABLE(3) FAKE_TABLE(4) FAKE_TABLE(5) FAKE_TABLE(6) FAKE_TABLE(7) FAKE_TABLE(8) FAKE_TABLE(9) FAKE_TABLE(10)
 Object* const extra[]={&object3,&object4,&object5,&object6,&object7,&object8,&object9};
 int extraRequested=-1;
 void* get(void*,const char* name,vr::EVRInitError* error){
   if(error)*error=vr::VRInitError_None;
   if(!std::strcmp(name,"IVRDriverInput_003"))return &object1;
   if(!std::strcmp(name,"IVRDriverInput_002"))return &object2;
   if(!std::strcmp(name,"IVRDriverInput_001"))return &object1;
   if(!std::strcmp(name,"IVRDriverInput_004") && extraRequested>=0)return extra[extraRequested];
   if(!std::strcmp(name,"IVRSettings_003"))return &object10;
   return nullptr;
 }
 void* contextTable[2]={reinterpret_cast<void*>(get),reinterpret_cast<void*>(stub)};
 Object context{contextTable};
}
// The original pose function of a fake host: records which device was sent, in order, and the x of its world-from-driver translation.
struct Spy{
  static void send(void*,uint32_t index,const vr::DriverPose_t& pose,uint32_t){if(calls<8){order[calls]=index;x[calls]=pose.vecWorldFromDriverTranslation[0];}++calls;if(bump && index==0)sequences[2].fetch_add(1);}
  static inline int calls=0;
  static inline uint32_t order[8]{};
  static inline double x[8]{};
  static inline bool bump=false; // a newer pose of device 2 goes out while the headset's own pose is being sent
};
double flightTestTime=0;
double flightTestClock(){return flightTestTime;}
vr::HmdMatrix34_t capturedEye{};
void captureEye(void*,const EyeLayer(&layers)[2]){capturedEye=layers[0].mHmdPose;}
struct PairSnapshot{bool taken,odd;LONG epoch;float angle,offset4,offset6;} pairSnapshot;
void snapshotPair(){
 pairSnapshot={true,(channel->poseSequence&1)!=0,channel->turnAckEpoch,channel->turnAckAngle,channel->poseOffset[4],channel->poseOffset[6]};
}
void raiseCommand(){channel->command=2;turnReadHook=nullptr;}
void tearTurnBlock(){channel->turnAngle=2.0f;channel->turnSequence=channel->turnSequence+2;turnReadHook=nullptr;} // the app finishes a new block while the driver reads the old one
__declspec(noinline) int captureFrames(void** frames){return CaptureStackBackTrace(0,32,frames,nullptr);}
// Display correction behind a wrapper driver: which headsets are corrected and hooked, and that callers are visible on the stack.
int wrappedDisplayTests(){
 const auto plan=[](bool display,bool device,bool serial,bool wrapped,bool callback,bool corrected,bool hooked){
   const DisplayPlan p=planDisplay(display,device,serial,wrapped,callback);return p.requiresCorrection==corrected && p.hook==hooked;};
 if(!plan(true,true,false,false,true,true,true))return 400;    // plain Oculus
 if(!plan(false,false,false,false,true,false,false))return 401; // Lighthouse, or any unknown driver without a streaming caller
 if(!plan(false,false,false,true,true,true,true))return 402;   // wrapped Oculus
 if(!plan(false,false,false,true,false,true,false))return 403; // wrapped, no SubmitLayer
 if(!plan(false,false,true,false,true,true,false))return 404;  // VRLINKHMD serial alone
 if(!plan(false,true,false,false,true,true,false))return 405;  // known device, unknown display
 if(!plan(false,false,true,true,true,true,true))return 410;    // wrapped with the VRLINKHMD serial
 for(int bits=0;bits<32;++bits){
   const bool display=bits&1,device=bits&2,serial=bits&4,wrapped=bits&8,callback=bits&16;
   const DisplayPlan p=planDisplay(display,device,serial,wrapped,callback);
   // Without a wrapper: exactly the rule from before. With any input: a hook needs a known display or a wrapped callback.
   if(!wrapped && (p.requiresCorrection!=(display || device || serial) || p.hook!=display))return 411;
   if(p.hook && !(display || (wrapped && callback)))return 412;
 }
 int a=0,b=0,c=0;
 void* list[]={&a,&b,&c};
 if(!sharesEntry(&a,list,3) || !sharesEntry(&c,list,3))return 413;
 if(sharesEntry(&list,list,3) || sharesEntry(&a,list,0))return 414;
 if(firstStreamingCaller(list,0,[](void*){return true;})!=-1)return 406;
 if(firstStreamingCaller(list,3,[&](void* p){return p==&b || p==&c;})!=1)return 407;
 if(firstStreamingCaller(list,3,[](void*){return false;})!=-1)return 408;
 void* frames[32];
 const int count=captureFrames(frames);
 const HMODULE self=GetModuleHandleW(nullptr);
 if(firstStreamingCaller(frames,count,[&](void* p){return moduleForAddress(p)==self;})<0)return 409;
 puts("Wrapped headset display correction decisions and caller lookup passed.");
 return 0;
}
int main(){
 if(const int failed=wrappedDisplayTests())return failed;
 Channel local{};
 channel=&local;
 local.heartbeat=GetTickCount();
 vr::DriverPose_t head{};
 head.deviceIsConnected=head.poseIsValid=true;
 head.qRotation=head.qWorldFromDriverRotation={1,0,0,0};
 head.vecPosition[0]=2;head.vecPosition[1]=1;head.vecPosition[2]=3;
 auto hand=head;
 hand.vecPosition[1]=0;
 process(0,head);
 local.command=32768+17+3*64;
 local.pivotDevice=1;
 auto flightHand=head;
 process(1,flightHand);
 flightHand=head;
 flightHand.vecPosition[0]+=1;
 process(1,flightHand);
 if(dot(applied.translation,applied.translation)>1e-12)return 96;
 flightHand=head;
 flightHand.qRotation={std::sqrt(.5),std::sqrt(.5),0,0};
 process(1,flightHand);
 if(!approximatelyEqual(applied.rotation.x,std::sqrt(.5)))return 97;
 local.command=0;
 process(0,head);
 local.command=65536+17+3*64;
 flightHand=head;
 process(1,flightHand);
 for(int tick=0;tick<2;tick++){
   flightHand=head;
   flightHand.qRotation={std::sqrt(.5),0,std::sqrt(.5),0};
   handSample=flightClock()-20/1000.0;
   double previous=applied.rotation.y;
   process(1,flightHand);
   if(applied.rotation.y<=previous+.01)return 98;
 }
 auto lastTurn=applied.rotation;
 flightHand=head;
 process(1,flightHand);
 if(!approximatelyEqual(lastTurn.y,applied.rotation.y))return 99;
// Rotation smoothing slows the plane-steering ramp-up (0 keeps the unsmoothed step).
 double unsmoothedStep=0,smoothedStep=0;
 for(int pass=0;pass<2;pass++){
   local.command=0;
   process(0,head);
   local.smoothing=pass ? 100 : 0;
   local.command=65536+17+3*64;
   flightHand=head;
   process(1,flightHand);
   flightHand=head;
   flightHand.qRotation={std::sqrt(.5),0,std::sqrt(.5),0};
   handSample=flightClock()-20/1000.0;
   process(1,flightHand);
   (pass ? smoothedStep : unsmoothedStep)=std::abs(applied.rotation.y);
 }
 local.smoothing=0;
 if(!(smoothedStep>0 && smoothedStep<unsmoothedStep*.5))return 100;
 // 3D Flight: a steady tilt keeps turning; releasing with 0% rotation resistance must keep that turn going.
 local.command=0;
 process(0,head);
 local.command=65536+17+3*64;
 flightHand=head;
 process(1,flightHand);
 for(int tick=0;tick<12;tick++){
   flightHand=head;
   flightHand.qRotation={std::sqrt(.5),0,std::sqrt(.5),0};
   handSample=flightClock()-20/1000.0;
   process(1,flightHand);
 }
 {
   Q beforeCoast=applied.rotation;
   local.spinResistance=0;
   local.command=-1-100;
   glideTime=flightClock()-50/1000.0;
   auto coastHead=head;
   process(0,coastHead);
   double alignment=std::abs(beforeCoast.w*applied.rotation.w+beforeCoast.x*applied.rotation.x+
     beforeCoast.y*applied.rotation.y+beforeCoast.z*applied.rotation.z);
   double coasted=2*std::acos((std::min)(1.0,alignment));
   // Steering at 2.4 rad/s for 50 ms is ~0.12 rad; measuring the still hand would leave almost nothing.
   if(coasted<.05)return 94;
   local.spinResistance=100;
 }
 local.pivotDevice=0;
 local.command=0;
 process(0,head);
 local.command=4;
 for(int i=0;i<=12;++i){
   double half=i*3.141592653589793/12;
   local.replayRotation[0]=float(std::sin(half));
   local.replayRotation[3]=float(std::cos(half));
   local.replaySequence+=2;
   auto replay=head;
   process(0,replay);
   Q actual=unit(mul(replay.qWorldFromDriverRotation,replay.qRotation));
   if(std::abs(actual.w*std::cos(half)+actual.x*std::sin(half))<.99999)return 95;
 }
 local.command=0;
 process(0,head);
 local.command=17+3*64;
 process(1,hand);
 double k=std::sqrt(.5);
 hand.qRotation={k,k,0,0};
 process(1,hand);
 auto pitched=head;
 process(0,pitched);
 if(!approximatelyEqual(pitched.qRotation.x,k))return 1;
 auto pivot=rotate(pitched.qWorldFromDriverRotation,readVec(pitched.vecPosition))+readVec(pitched.vecWorldFromDriverTranslation);
 if(!approximatelyEqual(pivot.x,2)||!approximatelyEqual(pivot.y,0)||!approximatelyEqual(pivot.z,4))return 2;
 local.command=2;
 auto keep=head;process(0,keep);
 if(!approximatelyEqual(keep.qRotation.x,k))return 3;
 local.command=17+3*64;
 hand=head;process(1,hand);
 hand=head;hand.qRotation={k,0,0,k};process(1,hand);
 auto rolled=head;process(0,rolled);
 if(!approximatelyEqual(rolled.qRotation.z,.5))return 4;
 local.command=3;
 auto cancelled=head;process(0,cancelled);
 if(!approximatelyEqual(cancelled.qRotation.x,k)||!approximatelyEqual(cancelled.qRotation.z,0))return 5;
 local.command=0;
 auto reset=head;process(0,reset);
 if(!approximatelyEqual(reset.qRotation.w,1)||!approximatelyEqual(reset.vecWorldFromDriverTranslation[1],0))return 6;
 for(int selected : {0,2}){
   auto fixedPose=head;
   if(selected==2)fixedPose.vecPosition[1]+=2;
   process(selected,fixedPose);
   V fixedPoint=readVec(fixedPose.vecPosition);
   local.pivotDevice=selected+1;
   local.command=17+3*64;
   hand=head;hand.vecPosition[1]=0;process(1,hand);
   hand.qRotation={k,k,0,0};process(1,hand);
   V result=rotate(applied.rotation,fixedPoint)+applied.translation;
   if(!approximatelyEqual(result.x,fixedPoint.x)||!approximatelyEqual(result.y,fixedPoint.y)||
      !approximatelyEqual(result.z,fixedPoint.z))return 70+selected;
   local.command=0;
   auto clean=head;process(0,clean);
 }
 local.pivotDevice=0;
 vr::HmdMatrix34_t frame={{{0,-1,0,4},{1,0,0,3},{0,0,1,6}}};
 physicalFrame(frame,Transform{{k,0,0,k},{5,1,3}});
 if(poseError(frame,{1,0,0,0},{2,1,3})>1e-8)return 7;
 Transform glide{}; V speed{2,0,0};
 coast(glide,speed,0,1);if(!approximatelyEqual(glide.translation.x,2)||speed.x!=2)return 8;
 coast(glide,speed,50,1);if(!approximatelyEqual(speed.x,1))return 9;
 auto stop=glide.translation;coast(glide,speed,100,1);if(speed.x!=0||glide.translation.x!=stop.x)return 10;
 local.command=17+3*64;hand=head;process(1,hand);hand=head;hand.vecPosition[0]+=1;process(1,hand);
 if(!approximatelyEqual(applied.translation.x,-1))return 11;
 local.command=2;auto released=head;process(0,released);
 if(!approximatelyEqual(applied.translation.x,-1))return 12;
 local.command=17+7*64;hand=head;process(1,hand);hand=head;hand.vecPosition[0]+=1;process(1,hand);
 if(!approximatelyEqual(applied.translation.x,-3))return 13;
 // A real interval between samples exercises the velocity filter used on release.
 hand=head;hand.vecPosition[0]+=1.1;handSample=flightClock()-10/1000.0;process(1,hand);
 if(!std::isfinite(glideVelocity.x)||glideVelocity.x>=0||glideVelocity.x < -21)return 14;
 local.command=-1;glideTime=flightClock()-10/1000.0;auto moving=head;process(0,moving);
 if(!std::isfinite(moving.vecPosition[0])||applied.translation.x>=-3.2)return 15;
 auto turned=head;turned.qRotation={k,0,k,0};process(0,turned);
 if(!approximatelyEqual(turned.qRotation.y,k))return 16;
 // Rolled upside down: the headset's spin stays in its own frame (a head turn is still predicted the way it turns), its linear motion turns with the space.
 {
   applied={{0,0,0,1},{}};local.command=2;
   auto upside=head;upside.vecAngularVelocity[1]=1;upside.vecVelocity[0]=1;process(0,upside);
   if(!approximatelyEqual(upside.qRotation.z,1)||!approximatelyEqual(upside.vecAngularVelocity[1],1)||!approximatelyEqual(upside.vecAngularVelocity[0],0))return 148;
   if(!approximatelyEqual(upside.vecVelocity[0],-1)||!approximatelyEqual(upside.vecVelocity[1],0))return 149;
 }
 // The display tests below read a pose matrix back as a rotation.
 for(Q q : {Q{1,0,0,0},unit(Q{.2,.9,-.3,.1}),unit(Q{.1,-.2,.95,.2}),unit(Q{.05,.1,.2,.97}),unit(Q{.7,.1,.6,-.3})}){
   vr::HmdMatrix34_t m{};
   for(int c=0;c<3;++c){V axis=rotate(q,{c==0?1.0:0.0,c==1?1.0:0.0,c==2?1.0:0.0});m.m[0][c]=float(axis.x);m.m[1][c]=float(axis.y);m.m[2][c]=float(axis.z);}
   Q back=fromMatrix(m);
   if(std::abs(std::abs(back.w*q.w+back.x*q.x+back.y*q.y+back.z*q.z)-1)>1e-5)return 150;
 }
 puts("Timed R3 release preserves finite glide and live head tracking.");
 for(V axis : {V{0,1,0},V{0,0,1},V{1,0,0}}){
   Transform turn{};V spin=axis;V center{2,1,3};
   coastRotation(turn,center,spin,0,1);
   if(normSquared(angularStep(turn.rotation)-axis)>1e-8 || normSquared(spin-axis)>1e-8)return 17;
   if(normSquared(rotate(turn.rotation,center)+turn.translation-center)>1e-8)return 18;
   coastRotation(turn,center,spin,50,1);
   if(normSquared(spin-scaled(axis,.5))>1e-8)return 19;
 }
 local.command=0;auto restored=head;process(0,restored);
 if(normSquared(applied.translation)>1e-8 || applied.rotation.w!=1 || normSquared(angularVelocity)>0)return 20;
 local.command=17+3*64;local.accelerationSteps=4;hand=head;process(1,hand);
 hand=head;hand.vecPosition[0]+=1;hand.vecVelocity[0]=2;process(1,hand);
 if(!approximatelyEqual(applied.translation.x,-2.5))return 21;
 puts("Accelerated 3D drag passed.");
 applied={};local.command=-1;heldDevice=-1;glideVelocity={1,-2,0};angularVelocity={0,1,0};
 local.bounce=1;local.floorY=1;local.floorOffset=1;local.spinResistance=100;
 glideTime=flightClock()-50/1000.0;auto impact=head;process(0,impact);
 if(!approximatelyEqual(impact.vecPosition[1],1) || !approximatelyEqual(glideVelocity.y,2) || glideVelocity.x!=1 || normSquared(angularVelocity)!=0)return 22;
 local.command=-101;local.spinResistance=0;angularVelocity={0,0,1};
 glideTime=flightClock()-50/1000.0;auto spinning=head;process(0,spinning);
 if(normSquared(glideVelocity)!=0 || angularVelocity.z!=1 || spinning.qRotation.z<=0)return 23;
 // Reverse gravity accelerates upward even with movement resistance at 100%.
 applied={};local.bounce=0;local.floorOffset=0;local.gravity=-50;local.ceiling=0;
 local.spinResistance=100;local.command=-101;gravitySpeed=0;
 glideTime=flightClock()-50/1000.0;auto rising=head;process(0,rising);
 if(rising.vecPosition[1]<=head.vecPosition[1] || gravitySpeed<=0)return 24;
 local.gravity=0;local.ceiling=1;
 glideTime=flightClock()-50/1000.0;auto rebounding=head;process(0,rebounding);
 if(!approximatelyEqual(rebounding.vecPosition[1],1) || gravitySpeed>=0)return 25;
 local.ceiling=0;local.gravity=100;applied.translation.y=1;gravitySpeed=0;
 glideTime=flightClock()-50/1000.0;auto falling=head;process(0,falling);
 if(falling.vecPosition[1]>=2 || falling.vecPosition[1]<=1)return 26;
 puts("Positive gravity, negative gravity and ceiling rebound passed.");
 applied={};local.ceiling=0;local.gravity=0;local.wallCount=1;
 local.walls[0][0]=1;local.walls[0][3]=2;
 local.command=-1;gravitySpeed=0;glideVelocity={-2,0,1};angularVelocity={};
 glideTime=flightClock()-50/1000.0;auto wallImpact=head;process(0,wallImpact);
 if(wallImpact.vecPosition[0]<=2 || glideVelocity.x!=2 || glideVelocity.z!=1)return 27;
 puts("Wall reflection preserves tangential glide.");
 applied={};local.wallCount=0;local.gravity=100;local.bounce=1;local.floorOffset=1;
 glideVelocity={};gravitySpeed=0;
 for(int frame=0;frame<8;++frame){
   glideTime=flightClock()-50/1000.0;
   auto resting=head;process(0,resting);
   if(!approximatelyEqual(resting.vecPosition[1],1) || !approximatelyEqual(gravitySpeed,0))return 28;
 }
 puts("Gravity does not create a rebound at rest.");
 puts("Floor rebound and independent movement and rotation resistance passed.");
 puts("Angular coast, resistance, controller pivot and reset passed.");
 puts("Combined drag and release resistance tests passed.");
 puts("Streamed frame roll and pivot translation restored to physical headset pose.");
 local.gravity=0;local.bounce=0;local.spinResistance=0;
 local.command=0;auto brakeHead=head;process(0,brakeHead);
 local.command=-1;glideVelocity={2,0,0};angularVelocity={0,1,0};
 local.heartbeat=GetTickCount();local.brake=50;glideTime=flightClock();
 local.command=17;hand=head;process(1,hand);
 glideTime=flightClock()-50/1000.0;handSample=glideTime;
 hand=head;hand.vecPosition[2]-=.25;process(1,hand);
 if(!(previousGlide.x>0 && previousGlide.x<2 && previousSpin.y>0 && previousSpin.y<1 &&
     glideVelocity.z>0)){
   std::printf("Brake sample: glide %.3f, spin %.3f, new pull %.3f\n",previousGlide.x,previousSpin.y,glideVelocity.z);return 29;
 }
 for(int strength : {0,100}){
   local.command=0;brakeHead=head;process(0,brakeHead);
   glideVelocity={2,0,0};angularVelocity={0,1,0};rotationPivot={};
   local.brake=strength;local.command=17;hand=head;
   glideTime=flightClock()-50/1000.0;process(1,hand);
   const double expected=strength==0 ? 2 : 0;
   if(!approximatelyEqual(previousGlide.x,expected) ||
      !approximatelyEqual(previousSpin.y,expected/2) ||
      (strength==0 ? applied.translation.x<=0 : !approximatelyEqual(applied.translation.x,0)))return 33;
 }
 // Australian mode: the app turns the whole tracked space 180 degrees about the facing axis (z) through (2,1.25,3), which stands the
 // real floor on a ceiling plane at 2.5 m: translation (4,2.5,0), rotation (x,y,z,w) = (0,0,1,0).
 local.command=0;local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=100;
 local.heartbeat=GetTickCount();
 process(0,head);
 {
   const float flip[7]={4,2.5f,0,0,0,1,0};
   for(int i=0;i<7;++i)local.flip[i]=flip[i];
   local.flipSequence=2;
   auto flippedHead=head;process(0,flippedHead);
   if(!approximatelyEqual(flippedHead.vecPosition[0],2)||!approximatelyEqual(flippedHead.vecPosition[1],1.5)||!approximatelyEqual(flippedHead.vecPosition[2],3))return 40;
   V headUp=rotate(unit({flippedHead.qRotation.w,flippedHead.qRotation.x,flippedHead.qRotation.y,flippedHead.qRotation.z}),{0,1,0});
   V headSide=rotate(unit({flippedHead.qRotation.w,flippedHead.qRotation.x,flippedHead.qRotation.y,flippedHead.qRotation.z}),{1,0,0});
   if(!approximatelyEqual(headUp.y,-1)||!approximatelyEqual(headSide.x,-1))return 41;
   auto flippedHand=head;flippedHand.vecPosition[1]=0;process(1,flippedHand);
   V floorPoint=rotate(flippedHand.qWorldFromDriverRotation,readVec(flippedHand.vecPosition))+readVec(flippedHand.vecWorldFromDriverTranslation);
   if(!approximatelyEqual(floorPoint.x,2)||!approximatelyEqual(floorPoint.y,2.5)||!approximatelyEqual(floorPoint.z,3))return 42;
   // A drag offset sits under the flip: the user moves in the real room's frame, which the flip turns over.
   local.command=2;
   applied.translation={1,0,0};
   auto draggedHead=head;process(0,draggedHead);
   if(!approximatelyEqual(draggedHead.vecPosition[0],1)||!approximatelyEqual(draggedHead.vecPosition[1],1.5))return 43;
   // Without a live app the flip is ignored.
   local.heartbeat=GetTickCount()-5000;
   auto abandoned=head;process(0,abandoned);
   if(!approximatelyEqual(abandoned.vecPosition[1],1))return 44;
   local.heartbeat=GetTickCount();
   // Writing identity turns it off again; a half-written (odd) sequence keeps the last complete one.
   local.flipSequence=3;
   auto halfWritten=head;process(0,halfWritten);
   if(!approximatelyEqual(halfWritten.vecPosition[1],1.5))return 45;
   const float upright[7]={0,0,0,0,0,0,1};
   for(int i=0;i<7;++i)local.flip[i]=upright[i];
   local.flipSequence=4;
   auto turnedBack=head;process(0,turnedBack);
   if(!approximatelyEqual(turnedBack.vecPosition[1],1)||!approximatelyEqual(turnedBack.qRotation.w,1))return 46;
   // Driver gravity pulls toward the floor of the real room, which the flip turns into the ceiling plane: a user lifted 1 m off it
   // (in the real room's frame, drag offset y = 1) shows 1 m below the resting spot and falls up toward it.
   const float flipAgain[7]={4,2.5f,0,0,0,1,0};
   for(int i=0;i<7;++i)local.flip[i]=flipAgain[i];
   local.flipSequence=6;
   applied={};local.command=-101;local.floorX=0;local.floorY=1;local.floorZ=0;local.floorOffset=0;local.gravity=100;gravitySpeed=0;glideVelocity={};
   applied.translation.y=1;
   glideTime=flightClock()-50/1000.0;auto landing=head;process(0,landing);
   if(!(landing.vecPosition[1]>.5 && landing.vecPosition[1]<1.5 && gravitySpeed<0))return 47;
   for(int frame=0;frame<400;++frame){glideTime=flightClock()-50/1000.0;auto settling=head;process(0,settling);}
   auto rested=head;glideTime=flightClock()-50/1000.0;process(0,rested);
   if(!approximatelyEqual(rested.vecPosition[1],1.5))return 48;
   local.gravity=0;local.command=0;
   process(0,head);
 }
// Thumbstick inversion: only left/right axes of thumbsticks recorded at creation, only with the app's flag set and a fresh heartbeat.
 {
   local.heartbeat=GetTickCount();local.stickInvert=0;
   resetSticks();
   for(int v=0;v<4;++v){originalCreateScalar[v]=Fake::create;originalUpdateScalar[v]=Fake::update;}
   // What the apps get for an update of `value` on `handle` (no input object: nothing is remembered for catching up).
   auto stickValue=[](vr::VRInputComponentHandle_t handle,float value){updateScalar<0>(nullptr,handle,value,0);return Fake::seen;};
   noteScalar("/input/joystick/x",1000,1);noteScalar("/input/thumbstick/x",1001,2);noteScalar("/input/joystick/y",1002,1);
   noteScalar("/input/trackpad/x",1003,3);noteScalar("/input/trigger/value",1004,3);noteScalar("/input/joystick/x",1000,1);
   if(local.stickHandleCount!=2)return 50;
   if(stickValue(1000,.5f)!=.5f || stickValue(1001,-.25f)!=-.25f)return 51;
   local.stickInvert=1;
   if(stickValue(1000,.5f)!=-.5f || stickValue(1001,-.25f)!=.25f || stickValue(1000,0.f)!=0.f)return 52;
   if(stickValue(1002,.5f)!=.5f || stickValue(1003,.5f)!=.5f || stickValue(1004,.5f)!=.5f || stickValue(999,.5f)!=.5f)return 53;
   local.heartbeat=GetTickCount()-5000;
   if(stickValue(1000,.5f)!=.5f)return 54;
   local.heartbeat=GetTickCount();local.stickInvert=0;
   if(stickValue(1000,.5f)!=.5f)return 55;
   channel=nullptr;
   if(stickValue(1000,.5f)!=.5f)return 56;
   channel=&local;
   for(vr::VRInputComponentHandle_t extra=2000;extra<2040;++extra)noteScalar("/input/joystick/x",extra,extra);
   local.stickInvert=1;
   if(stickValue(2039,.5f)!=-.5f || local.stickHandleCount!=stickSlots)return 57;
   local.stickInvert=0;
   // Every IVRDriverInput version has its own trampolines but shares one handle table: a stick axis created through one version
   // is negated by the update path of every version, and the trampolines pass the (negated) value to their own original.
   resetSticks();
   vr::VRInputComponentHandle_t h=0;
   if(createScalar<0>(nullptr,3000,"/input/joystick/x",&h,vr::VRScalarType_Absolute,vr::VRScalarUnits_NormalizedTwoSided)!=vr::VRInputError_None)return 58;
   if(createScalar<1>(nullptr,3001,"/input/thumbstick/x",&h,vr::VRScalarType_Absolute,vr::VRScalarUnits_NormalizedTwoSided)!=vr::VRInputError_None)return 58;
   if(createScalar<2>(nullptr,3002,"/input/trackpad/x",&h,vr::VRScalarType_Absolute,vr::VRScalarUnits_NormalizedTwoSided)!=vr::VRInputError_None)return 58;
   if(createScalar<3>(nullptr,3003,"/input/joystick/x",&h,vr::VRScalarType_Absolute,vr::VRScalarUnits_NormalizedTwoSided)!=vr::VRInputError_None)return 58;
   if(local.stickHandleCount!=3)return 59;
   local.stickInvert=1;
   float values[4]{};
   updateScalar<0>(nullptr,3003,.5f,0);values[0]=Fake::seen;
   updateScalar<1>(nullptr,3000,.5f,0);values[1]=Fake::seen;
   updateScalar<2>(nullptr,3001,.5f,0);values[2]=Fake::seen;
   updateScalar<3>(nullptr,3000,.5f,0);values[3]=Fake::seen;
   for(float value:values)if(value!=-.5f)return 60;
   updateScalar<2>(nullptr,3002,.5f,0);
   if(Fake::seen!=.5f)return 61;
   local.stickInvert=0;
   updateScalar<3>(nullptr,3003,.5f,0);
   if(Fake::seen!=.5f)return 62;
 }
// Another driver's input object: found through the hooked GetGenericInterface of its context, hooked on request, once per address, pool-limited.
 {
   MH_Initialize();
   removeInputHooks();
   resetSticks();
   local.heartbeat=GetTickCount();local.stickInvert=0;local.stickHandleCount=0;local.flipVersion=1;local.stickLockVersion=0;
   auto* context=reinterpret_cast<vr::IVRDriverContext*>(&Ctx::context);
   vr::EVRInitError error{};
   if(!installContextHook(&Ctx::context) || !installContextHook(&Ctx::context))return 70;
   if(context->GetGenericInterface("IVRDriverInput_003",&error)!=&Ctx::object1 || error!=vr::VRInitError_None)return 71;
   if(createUsed!=1 || updateUsed!=1 || local.flipVersion!=2)return 72;
   if(context->GetGenericInterface("IVRDriverInput_002",&error)!=&Ctx::object2 || createUsed!=2 || updateUsed!=2)return 73;
   // The same object again, an object of another interface, an unknown interface: nothing new is hooked.
   if(context->GetGenericInterface("IVRDriverInput_001",&error)!=&Ctx::object1 || context->GetGenericInterface("IVRSettings_003",&error)!=&Ctx::object10 ||
      context->GetGenericInterface("IVRNothing_001",&error)!=nullptr || createUsed!=2 || updateUsed!=2)return 74;
   auto create1=reinterpret_cast<CreateScalarFn>(Ctx::table1[2]),create2=reinterpret_cast<CreateScalarFn>(Ctx::table2[2]);
   auto update1=reinterpret_cast<UpdateScalarFn>(Ctx::table1[3]),update2=reinterpret_cast<UpdateScalarFn>(Ctx::table2[3]);
   vr::VRInputComponentHandle_t h=0;
   if(create1(&Ctx::object1,5000,"/input/joystick/x",&h,vr::VRScalarType_Absolute,vr::VRScalarUnits_NormalizedTwoSided)!=vr::VRInputError_None || h!=5001 || Ctx::created!=1)return 75;
   if(create2(&Ctx::object2,6000,"/input/thumbstick/x",&h,vr::VRScalarType_Absolute,vr::VRScalarUnits_NormalizedTwoSided)!=vr::VRInputError_None || h!=6002 || Ctx::created!=2)return 75;
   if(create2(&Ctx::object2,7000,"/input/trackpad/x",&h,vr::VRScalarType_Absolute,vr::VRScalarUnits_NormalizedTwoSided)!=vr::VRInputError_None || h!=7002)return 75;
   if(local.stickHandleCount!=2)return 76;
   local.stickInvert=1;
   update1(&Ctx::object1,5001,.5f,0);
   if(Ctx::seen!=-.5f || Ctx::seenFrom!=1)return 77;
   update2(&Ctx::object2,6002,.5f,0);
   if(Ctx::seen!=-.5f || Ctx::seenFrom!=2)return 78;
   update2(&Ctx::object2,7002,.5f,0);
   if(Ctx::seen!=.5f)return 79;
   local.stickInvert=0;
   update1(&Ctx::object1,5001,.5f,0);
   if(Ctx::seen!=.5f)return 80;
   // The pool holds 8 addresses per kind; the ninth object is passed through unhooked, reported once, and not retried.
   for(int i=0;i<7;++i){
     Ctx::extraRequested=i;
     if(context->GetGenericInterface("IVRDriverInput_004",&error)!=Ctx::extra[i])return 81;
   }
   if(createUsed!=inputPool || updateUsed!=inputPool || failedUsed!=2)return 82;
   Ctx::extraRequested=6;
   context->GetGenericInterface("IVRDriverInput_004",&error);
   if(failedUsed!=2)return 83;
   removeInputHooks();
   MH_Uninitialize();
   local.stickInvert=1;
   update1(&Ctx::object1,5001,.5f,0);
   if(Ctx::seen!=.5f || createUsed!=0)return 84;
   local.stickInvert=0;
 }
 puts("Thumbstick left/right inversion passed: recorded axes only, flag and heartbeat gated, other drivers' input objects hooked through GetGenericInterface.");

// Stick lock: both axes recorded, block forwards 0 (raw kept), the app's per-device copy, and a still stick caught up through any update of the same input object.
 {
   resetSticks();
   local.heartbeat=GetTickCount();local.stickInvert=0;local.stickBlock=0;local.stickRawSequence=0;
   std::memset(const_cast<StickRaw*>(local.stickRaw),0,sizeof local.stickRaw);
   for(int v=0;v<4;++v)originalUpdateScalar[v]=Fake::update;
   auto send=[](void* input,vr::VRInputComponentHandle_t handle,float value){updateScalar<0>(input,handle,value,0);return Fake::seen;};
   auto refresh=[]{std::lock_guard<std::mutex> guard(poseLock);refreshStickState();};
   noteScalar("/input/joystick/x",1100,11);noteScalar("/input/joystick/y",1101,11);noteScalar("/input/thumbstick/y",1102,12);noteScalar("/input/trackpad/y",1103,12);
   if(stickUsed!=3 || stickAxes[0].axis!=0 || stickAxes[1].axis!=1 || stickAxes[2].axis!=1)return 200;
   if(local.stickHandleCount!=1)return 201;
   local.stickInvert=1;
   if(send(nullptr,1100,.5f)!=-.5f || send(nullptr,1101,.5f)!=.5f || send(nullptr,1102,-.25f)!=-.25f)return 202;
   local.stickBlock=1;
   if(send(nullptr,1100,.5f)!=0.f || send(nullptr,1101,.25f)!=0.f || send(nullptr,1102,.75f)!=0.f)return 203;
   if(stickAxes[0].raw!=.5f || stickAxes[1].raw!=.25f || stickAxes[2].raw!=.75f)return 204;
   local.stickInvert=0;
   if(send(nullptr,1100,.5f)!=0.f)return 205;
   local.heartbeat=GetTickCount()-5000; // the app is gone: everything passes again
   if(send(nullptr,1100,.5f)!=.5f || send(nullptr,1101,.25f)!=.25f)return 206;
   local.heartbeat=GetTickCount();local.stickInvert=1;
   // The app's copy: device 4 (container 11) and device 6 (container 12) are found through the lookup, each gets one entry, with the value before the block.
   if(send(nullptr,1100,.5f)!=0.f || send(nullptr,1101,-.25f)!=0.f || send(nullptr,1102,.5f)!=0.f)return 223;
   DeviceContainerFn lookup=[](uint32_t device)->vr::PropertyContainerHandle_t{return device==3 ? 11 : device==5 ? 12 : device>=10 && device<19 ? 100+device : 0;};
   resolveStickDevices(lookup);
   const StickRaw* four=nullptr;const StickRaw* six=nullptr;int entries=0;
   for(const StickRaw& entry:local.stickRaw){if(entry.device==4)four=&entry;if(entry.device==6)six=&entry;if(entry.device)++entries;}
   if(!four || !six || four==six || entries!=2)return 207;
   if(four->x!=-.5f || four->y!=-.25f)return 208;
   if(local.stickRawSequence==0 || (local.stickRawSequence&1))return 209;
   send(nullptr,1100,.75f);send(nullptr,1102,.125f);
   if(four->x!=-.75f || six->y!=.125f || (local.stickRawSequence&1))return 210;
   local.stickInvert=0;refresh(); // the invert bit changed: every x is written again, now plain
   if(four->x!=.75f || (local.stickRawSequence&1))return 211;
   // More than 8 devices: the extra ones get no entry.
   for(vr::VRInputComponentHandle_t i=0;i<9;++i)noteScalar("/input/joystick/x",1200+i,110+i);
   resolveStickDevices(lookup);
   entries=0;for(const StickRaw& entry:local.stickRaw)if(entry.device)++entries;
   int without=0;for(LONG i=0;i<stickUsed;++i)if(stickAxes[i].device && stickAxes[i].rawIndex<0)++without;
   if(entries!=8 || without!=3)return 212;
   // A handle created again is resolved again, to wherever its new container is.
   noteScalar("/input/joystick/x",1100,12);
   if(stickAxes[0].device!=0 || stickAxes[0].rawIndex!=-1 || stickAxes[0].container!=12)return 213;

   // Catching up a still stick: the driver of input object A only sends a button-like scalar (1199 is no stick), the sticks 1300 (x) and 1301 (y) last sent through A, 1302 through B.
   resetSticks();
   local.heartbeat=GetTickCount();local.stickInvert=0;local.stickBlock=0;
   int objectA=0,objectB=0;
   noteScalar("/input/joystick/x",1300,21);noteScalar("/input/joystick/y",1301,21);noteScalar("/input/joystick/x",1302,22);
   send(&objectA,1300,.5f);send(&objectA,1301,.25f);send(&objectB,1302,.5f);
   Fake::calls=0;
   local.stickBlock=1;refresh();
   if(send(&objectA,1199,.9f)!=.9f || Fake::calls!=3)return 214;
   const bool pushedBoth=(Fake::loggedHandle[0]==1300 && Fake::loggedHandle[1]==1301) || (Fake::loggedHandle[0]==1301 && Fake::loggedHandle[1]==1300);
   if(!pushedBoth || Fake::loggedValue[0]!=0.f || Fake::loggedValue[1]!=0.f || Fake::loggedHandle[2]!=1199)return 215;
   Fake::calls=0;send(&objectA,1199,.9f); // no second push
   if(Fake::calls!=1)return 216;
   local.stickBlock=0;refresh();
   Fake::calls=0;send(&objectA,1199,.9f);
   if(Fake::calls!=3 || Fake::loggedHandle[2]!=1199)return 217;
   const float back0=Fake::loggedValue[0],back1=Fake::loggedValue[1];
   if(!((Fake::loggedHandle[0]==1300 && back0==.5f && back1==.25f) || (Fake::loggedHandle[0]==1301 && back0==.25f && back1==.5f)))return 218;
   Fake::calls=0;send(&objectA,1199,.9f);
   if(Fake::calls!=1)return 219;
   // Object B: its stick ended up with its real value again, so there is nothing to push.
   Fake::calls=0;send(&objectB,1199,.9f);
   if(Fake::calls!=1)return 220;
   // An update of the stick itself brings the others of its input object up to date in the same call; and the app's heartbeat running out releases the lock.
   local.stickBlock=1;refresh();
   Fake::calls=0;
   if(send(&objectA,1300,.5f)!=0.f || Fake::calls!=2 || Fake::loggedHandle[0]!=1301 || Fake::loggedValue[0]!=0.f)return 221;
   local.heartbeat=GetTickCount()-5000;refresh();
   Fake::calls=0;send(&objectA,1199,.9f);
   if(Fake::calls!=3)return 222;
   // The lock ran out with the heartbeat: the held stick gets its real value back, not just "some" push.
   {bool real=false;for(int i=0;i<2;++i)real=real || (Fake::loggedHandle[i]==1300 && Fake::loggedValue[i]==.5f);if(!real)return 224;}
   if(Fake::heldLock)return 225;
   resetSticks();
   local.stickBlock=0;local.stickInvert=0;local.heartbeat=GetTickCount();
 }
 puts("Stick lock passed: both axes recorded, block forwards 0 and keeps the raw value, heartbeat gated, per-device copy for the app, a still stick caught up through any update of its input object.");

 // Flight Mode's motion is integrated here, on every pose, with its own clock.
 {
   flightClock=flightTestClock;
   const double fk=std::sqrt(.5);
   // Fresh poses: the earlier checks leave `head` turned over by the flip.
   vr::DriverPose_t head{};
   head.deviceIsConnected=head.poseIsValid=true;
   head.qRotation=head.qWorldFromDriverRotation={1,0,0,0};
   head.vecPosition[0]=2;head.vecPosition[1]=1;head.vecPosition[2]=3;
   auto hand=head;hand.vecPosition[1]=0;
   auto touch=[&](int device){auto pose=device ? hand : head;process(device,pose);};
   auto setFlight=[&](V velocity,V axis,double rate,int pivot){
     LONG seq=local.flightSequence&~1;
     local.flightSequence=seq+1;
     local.flight[0]=float(velocity.x);local.flight[1]=float(velocity.y);local.flight[2]=float(velocity.z);
     local.flight[3]=float(axis.x);local.flight[4]=float(axis.y);local.flight[5]=float(axis.z);local.flight[6]=float(rate);
     local.flightPivot=pivot;local.flightStamp=static_cast<LONG>(GetTickCount());
     local.flightEpoch=0;local.flightTargetSpeed=local.flightDecay=local.flightTurnDecay=local.flightFall=local.flightGravity=0;
     local.flightSequence=seq+2;
   };
   auto fresh=[&]{local.heartbeat=GetTickCount();local.flightStamp=static_cast<LONG>(GetTickCount());};
   // No turn of the whole space left over from the earlier checks.
   {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=100;
   local.heartbeat=GetTickCount();local.command=0;touch(0);
   // Constant velocity over uneven pose intervals: the position is exactly velocity * time at every pose, never a step.
   local.command=2;
   setFlight({10,0,0},{0,1,0},0,0);
   flightTestTime=100;
   auto begin=head;process(0,begin);
   if(!approximatelyEqual(begin.vecPosition[0],2))return 111;
   for(double at:{100.0113,100.0231,100.0245,100.0412,100.0888,100.0903}){
     flightTestTime=at;fresh();
     auto sample=head;process(0,sample);
     if(!approximatelyEqual(sample.vecPosition[0],2+10*(at-100)) || !approximatelyEqual(sample.vecPosition[1],1) || !approximatelyEqual(sample.vecPosition[2],3)){std::printf("sample %.9f %.9f %.9f expected x %.9f\n",sample.vecPosition[0],sample.vecPosition[1],sample.vecPosition[2],2+10*(at-100));return 112;}
     auto sampleHand=hand;process(1,sampleHand);
     if(!approximatelyEqual(sampleHand.vecWorldFromDriverTranslation[0],10*(at-100)))return 113;
   }
   // The offset the app reads back is the same movement, written between an even pair of sequence numbers.
   if((local.flightOffsetSequence&1) || local.flightOffsetSequence==0 || std::abs(local.flightOffset[0]-10*.0903)>1e-5)return 114;
   // A stalled driver moves at most 100 ms of flight at once.
   flightTestTime=105;fresh();
   {auto stalled=head;process(0,stalled);if(!approximatelyEqual(stalled.vecPosition[0],2+10*.0903+1))return 115;}
   // The reported velocity includes the flight, in the driver's own frame (a quarter turn of the world here) and on top of the device's own.
   {
     auto turnedHead=head;turnedHead.qWorldFromDriverRotation={fk,0,fk,0};turnedHead.vecVelocity[2]=1;
     flightTestTime=105.01;fresh();process(0,turnedHead);
     V seen=rotate(turnedHead.qWorldFromDriverRotation,readVec(turnedHead.vecVelocity));
     V own=rotate(turnedHead.qWorldFromDriverRotation,{0,0,1});
     if(!approximatelyEqual(seen.x,10+own.x)||!approximatelyEqual(seen.y,own.y)||!approximatelyEqual(seen.z,own.z))return 116;
     auto controller=hand;controller.vecVelocity[0]=3;flightTestTime=105.02;fresh();process(1,controller);
     V controllerSeen=rotate(controller.qWorldFromDriverRotation,readVec(controller.vecVelocity));
     if(!approximatelyEqual(controllerSeen.x,13)||!approximatelyEqual(controllerSeen.y,0)||!approximatelyEqual(controllerSeen.z,0))return 117;
   }
   // The flip is taken out: the apps still see the movement as asked, whichever way up the tracked space is turned.
   {
     const float flip[7]={4,2.5f,0,0,0,1,0};
     for(int i=0;i<7;++i)local.flip[i]=flip[i];
     local.flipSequence+=2;
     flightTestTime=106;fresh();auto before=head;process(0,before);
     flightTestTime=106.02;fresh();auto after=head;process(0,after);
     if(!approximatelyEqual(after.vecPosition[0]-before.vecPosition[0],10*.02)||!approximatelyEqual(after.vecPosition[1],before.vecPosition[1]))return 118;
     const float upright[7]={0,0,0,0,0,0,1};
     for(int i=0;i<7;++i)local.flip[i]=upright[i];
     local.flipSequence+=2;
   }
   // Turning: about the headset, a device 1 m beside it swings round it at the rate asked and the headset itself stays put.
   setFlight({0,0,0},{0,1,0},1,0);
   local.command=0;flightTestTime=110;fresh();touch(0);
   local.command=2;flightTestTime=110.001;fresh();touch(0);
   auto beside=head;beside.vecPosition[0]=3;
   double turned=0;
   for(double step:{.0103,.0171,.0089,.0222,.0105,.0161,.012,.0091,.0187}){
     flightTestTime+=step;turned+=step;fresh();
     auto turnedHead=head;process(0,turnedHead);
     auto next=beside;process(1,next);
     V where=readVec(next.vecWorldFromDriverTranslation)+rotate(unit(next.qWorldFromDriverRotation),readVec(next.vecPosition));
     if(!approximatelyEqual(turnedHead.vecPosition[0],2)||!approximatelyEqual(turnedHead.vecPosition[2],3))return 119;
     if(!approximatelyEqual(where.x,2+std::cos(turned))||!approximatelyEqual(where.z,3-std::sin(turned)))return 120;
     V spin=rotate(unit(mul(next.qWorldFromDriverRotation,next.qRotation)),readVec(next.vecAngularVelocity));
     V swing=rotate(unit(next.qWorldFromDriverRotation),readVec(next.vecVelocity));
     if(!approximatelyEqual(spin.y,1)||!approximatelyEqual(swing.x,-std::sin(turned))||!approximatelyEqual(swing.z,-std::cos(turned)))return 121;
     Q look=unit({turnedHead.qRotation.w,turnedHead.qRotation.x,turnedHead.qRotation.y,turnedHead.qRotation.z});
     if(!approximatelyEqual(look.w,std::cos(turned/2))||!approximatelyEqual(look.y,std::sin(turned/2)))return 122;
   }
   // A streamed frame drawn for an older pose is put back with the offset of that pose, not the newest one.
   {
     setFlight({20,0,0},{0,1,0},0,0);
     local.command=0;touch(0);local.command=2;
     flightTestTime=120;fresh();touch(0);
     vr::DriverPose_t shown{};
     for(int i=1;i<=6;++i){
       flightTestTime=120+i*.011;fresh();
       auto sample=head;process(0,sample);
       if(i==3)shown=sample;
     }
     originalLayer=captureEye;
     displayComponent=&local;
     EyeLayer layers[2]{};
     for(auto& layer:layers){
       layer.mHmdPose={{{1,0,0,float(shown.vecPosition[0])},{0,1,0,float(shown.vecPosition[1])},{0,0,1,float(shown.vecPosition[2])}}};
     }
     submitDisplay(&local,layers);
     if(std::abs(capturedEye.m[0][3]-2)>1e-4||std::abs(capturedEye.m[1][3]-1)>1e-4||std::abs(capturedEye.m[2][3]-3)>1e-4)return 123;
     displayComponent=nullptr;
   }
   // Looking back to where the head pointed a second ago, while the tilted space still turns: the frame keeps today's offset, not that pose's old one.
   {
     setFlight({0,0,0},{0,1,0},0,0);
     local.command=0;touch(0);local.command=2;
     const Q turnedHead{std::cos(.1),0,std::sin(.1),0};
     flightTestTime=400;fresh();
     applied={unit(Q{std::cos(.02),std::sin(.02),0,0}),{}};
     {auto earlier=head;earlier.qRotation=turnedHead;process(0,earlier);}
     flightTestTime=401;fresh();
     applied={unit(Q{std::cos(.03),std::sin(.03),0,0}),{}};
     {auto current=head;process(0,current);}
     const Q drawn=unit(mul(applied.rotation,turnedHead));
     const V seen=rotate(applied.rotation,V{2,1,3})+applied.translation;
     EyeLayer layers[2]{};
     for(auto& layer:layers){
       for(int c=0;c<3;++c){V axis=rotate(drawn,{c==0?1.0:0.0,c==1?1.0:0.0,c==2?1.0:0.0});layer.mHmdPose.m[0][c]=float(axis.x);layer.mHmdPose.m[1][c]=float(axis.y);layer.mHmdPose.m[2][c]=float(axis.z);}
       layer.mHmdPose.m[0][3]=float(seen.x);layer.mHmdPose.m[1][3]=float(seen.y);layer.mHmdPose.m[2][3]=float(seen.z);
     }
     originalLayer=captureEye;displayComponent=&local;
     submitDisplay(&local,layers);
     displayComponent=nullptr;
     const Q back=fromMatrix(capturedEye);
     if(std::abs(std::abs(back.w*turnedHead.w+back.x*turnedHead.x+back.y*turnedHead.y+back.z*turnedHead.z)-1)>1e-5)return 151;
     applied={};
   }
   // The same a tenth of a second later (inside the window): the head back where it was fits a frame drawn a little ahead better than the newest pose,
   // but the newer offset still wins unless the older pose fits clearly better.
   {
     local.command=0;touch(0);local.command=2;
     const Q aheadHead{std::cos(.03),0,std::sin(.03),0};
     flightTestTime=500;fresh();
     applied={unit(Q{std::cos(.0275),std::sin(.0275),0,0}),{}};
     {auto earlier=head;earlier.qRotation=aheadHead;process(0,earlier);}
     flightTestTime=500.15;fresh();
     applied={unit(Q{std::cos(.03),std::sin(.03),0,0}),{}};
     {auto current=head;process(0,current);}
     const Q drawn=unit(mul(applied.rotation,aheadHead));
     const V seen=rotate(applied.rotation,V{2,1,3})+applied.translation;
     EyeLayer layers[2]{};
     for(auto& layer:layers){
       for(int c=0;c<3;++c){V axis=rotate(drawn,{c==0?1.0:0.0,c==1?1.0:0.0,c==2?1.0:0.0});layer.mHmdPose.m[0][c]=float(axis.x);layer.mHmdPose.m[1][c]=float(axis.y);layer.mHmdPose.m[2][c]=float(axis.z);}
       layer.mHmdPose.m[0][3]=float(seen.x);layer.mHmdPose.m[1][3]=float(seen.y);layer.mHmdPose.m[2][3]=float(seen.z);
     }
     originalLayer=captureEye;displayComponent=&local;
     submitDisplay(&local,layers);
     displayComponent=nullptr;
     const Q back=fromMatrix(capturedEye);
     if(normSquared(angularStep(unit(mul(back,inverse(aheadHead)))))>1e-8)return 152;
     applied={};
   }
   // A small offset (a 3 degree tilt about the head, 1 cm) and a head that rolls: the frame is drawn 2.5 degrees ahead of the newest pose, the way that undoes the
   // tilt, so the newest pose without the offset fits it better than any pose with it. It is still a frame of the offset space and is put back
   // (it was left alone, and with frames flipping between the two the view jumped by the offset while looking around).
   {
     local.command=0;touch(0);local.command=2;
     flightTestTime=700;fresh();
     const Q tilt=unit(Q{.99966,.00166,.00627,.02527});
     const V at{2,1,3};
     applied={tilt,at-rotate(tilt,at)+V{.01,0,0}};
     {auto current=head;process(0,current);}
     const Q rolledHead{std::cos(.0218),0,0,-std::sin(.0218)};
     const Q drawn=unit(mul(applied.rotation,rolledHead));
     const V seen=rotate(applied.rotation,at)+applied.translation;
     EyeLayer layers[2]{};
     for(auto& layer:layers){
       for(int c=0;c<3;++c){V axis=rotate(drawn,{c==0?1.0:0.0,c==1?1.0:0.0,c==2?1.0:0.0});layer.mHmdPose.m[0][c]=float(axis.x);layer.mHmdPose.m[1][c]=float(axis.y);layer.mHmdPose.m[2][c]=float(axis.z);}
       layer.mHmdPose.m[0][3]=float(seen.x);layer.mHmdPose.m[1][3]=float(seen.y);layer.mHmdPose.m[2][3]=float(seen.z);
     }
     // the case this is about: without the offset the newest pose fits the frame better than with it
     if(!(poseError(layers[0].mHmdPose,headOrientation,headset)<poseError(layers[0].mHmdPose,unit(mul(applied.rotation,headOrientation)),rotate(applied.rotation,headset)+applied.translation)))return 153;
     originalLayer=captureEye;displayComponent=&local;
     LONG matched=local.displayMatched,corrected=local.displayCorrected;
     submitDisplay(&local,layers);
     const Q back=fromMatrix(capturedEye);
     if(normSquared(angularStep(unit(mul(back,inverse(rolledHead)))))>1e-8)return 154;
     if(std::abs(capturedEye.m[0][3]-2)>1e-4||std::abs(capturedEye.m[1][3]-1)>1e-4||std::abs(capturedEye.m[2][3]-3)>1e-4)return 155;
     if(local.displayMatched-matched!=2||local.displayCorrected-corrected!=2)return 156;
     // No offset at all: the frame is matched, goes through untouched and does not count as corrected.
     local.command=0;touch(0);local.command=2;
     flightTestTime=701;fresh();
     {auto current=head;process(0,current);}
     const vr::HmdMatrix34_t before=layers[0].mHmdPose;
     matched=local.displayMatched;corrected=local.displayCorrected;
     submitDisplay(&local,layers);
     displayComponent=nullptr;
     if(memcmp(&capturedEye,&before,sizeof(before))!=0)return 157;
     if(local.displayMatched-matched!=2||local.displayCorrected-corrected!=0)return 158;
     applied={};
   }
   // Gliding down onto the floor the app gave: the driver does the moving, stops exactly at the floor and keeps the user there however long the velocity goes on.
   {
     setFlight({3,-10,0},{0,1,0},0,0);
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightFloorAxis[0]=0;local.flightFloorAxis[1]=2;local.flightFloorAxis[2]=0;local.flightFloorLimit=-.5f;local.flightFloorOn=1;local.flightSequence=seq+2;}
     local.command=0;touch(0);local.command=2;
     flightTestTime=300;fresh();touch(0);
     double lowest=0;
     for(int i=1;i<=60;++i){
       flightTestTime=300+i*.0137;fresh();
       auto sample=head;process(0,sample);
       lowest=(std::min)(lowest,sample.vecPosition[1]-1);
       if(sample.vecPosition[1]-1<-.5-1e-6)return 134;
     }
     auto landed=head;process(0,landed);
     if(!approximatelyEqual(landed.vecPosition[1]-1,-.5)||!approximatelyEqual(local.flightOffset[1],-.5)||landed.vecPosition[0]<2+1)return 135;
     if(!(lowest<-.49))return 136;
     // Without the floor it keeps going down.
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightFloorOn=0;local.flightSequence=seq+2;}
     fresh();flightTestTime+=.05;
     auto through=head;process(0,through);
     if(!(through.vecPosition[1]-1<-.9))return 137;
   }
   // A streamed headset (display correction required): no velocity is added to any pose, so the frame SteamVR draws is the pose of an update the correction remembers.
   // At 100 m/s and 90 updates a second every frame is still matched and put back (the app switches the driver off after a second without one), whichever of the last updates it was drawn for.
   {
     local.requiresDisplayCorrection=1;
     setFlight({100,0,0},{0,1,0},0,0);
     local.command=0;touch(0);local.command=2;
     flightTestTime=200;fresh();touch(0);
     originalLayer=captureEye;displayComponent=&local;
     LONG matched=local.displayMatched,corrected=local.displayCorrected;
     vr::DriverPose_t drawn[3]{};
     int frames=0;
     for(int i=1;i<=400;++i){
       flightTestTime=200+i*.0111;fresh();
       auto sample=head;process(0,sample);
       auto hands=hand;hands.vecVelocity[0]=1;process(1,hands);
       if(sample.vecVelocity[0]!=0||sample.vecVelocity[1]!=0||sample.vecVelocity[2]!=0||sample.vecAngularVelocity[1]!=0)return 129;
       if(hands.vecVelocity[0]!=1||hands.vecAngularVelocity[1]!=0)return 130;
       drawn[i%3]=sample;
       // drawn for the previous or the one before the previous update (frames are late), and a head that moved 2 cm meanwhile
       auto shown=drawn[(i+1+(i&1))%3];
       if(i<3)continue;
       EyeLayer layers[2]{};
       for(auto& layer:layers)layer.mHmdPose={{{1,0,0,float(shown.vecPosition[0])},{0,1,0,float(shown.vecPosition[1]+.02)},{0,0,1,float(shown.vecPosition[2])}}};
       local.displayFrame=0;
       submitDisplay(&local,layers);
       if(local.displayFrame==0)return 131;
       if(std::abs(capturedEye.m[0][3]-2)>1e-3||std::abs(capturedEye.m[1][3]-1.02)>1e-3||std::abs(capturedEye.m[2][3]-3)>1e-3)return 132;
       frames++;
     }
     if(local.displayMatched-matched!=2*frames||local.displayCorrected-corrected!=2*frames)return 133;
     displayComponent=nullptr;local.requiresDisplayCorrection=0;
   }
   // The decay is the driver's: a boost fade or a glide is parameters (speed, target, rate), integrated in closed form on every pose, so the app's tick does not matter.
   {
     auto setDecay=[&](V velocity,int epoch,double target,double decay){
       LONG seq=local.flightSequence&~1;
       local.flightSequence=seq+1;
       local.flight[0]=float(velocity.x);local.flight[1]=float(velocity.y);local.flight[2]=float(velocity.z);
       local.flight[3]=0;local.flight[4]=1;local.flight[5]=0;local.flight[6]=0;
       local.flightPivot=0;local.flightStamp=static_cast<LONG>(GetTickCount());
       local.flightEpoch=epoch;local.flightTargetSpeed=float(target);local.flightDecay=float(decay);
       local.flightSequence=seq+2;
     };
     setFlight({0,0,0},{0,1,0},0,0);
     local.command=0;touch(0);local.command=2;
     setDecay({100,0,0},7,3.5,1.6);
     flightTestTime=400;fresh();touch(0);
     auto expected=[&](double seconds){return 3.5*seconds+(100-3.5)*(1-std::exp(-double(1.6f)*seconds))/double(1.6f);};
     double at=0;
     for(double step:{.0112,.0109,.0231,.0108,.0113,.0502,.011,.0111}){
       at+=step;flightTestTime=400+at;fresh();
       auto sample=head;process(0,sample);
       if(!approximatelyEqual(sample.vecPosition[0],2+expected(at))){std::printf("decay %.9f %.9f at %.4f\n",sample.vecPosition[0]-2,expected(at),at);return 138;}
     }
     // A late update from an app whose own model has lagged (same epoch, a higher speed): nothing jumps, the driver carries on from its own speed.
     const double speedNow=3.5+(100-3.5)*std::exp(-double(1.6f)*at);
     setDecay({90,0,0},7,3.5,1.6);
     at+=.0123;flightTestTime=400+at;fresh();
     auto late=head;process(0,late);
     if(!approximatelyEqual(late.vecPosition[0],2+expected(at)))return 139;
     if(!(std::abs(flightVelocity.x-(3.5+(speedNow-3.5)*std::exp(-double(1.6f)*.0123)))<1e-6))return 140;
     // A new epoch loads the app's speed.
     setDecay({40,0,0},8,3.5,1.6);
     at+=.0111;flightTestTime=400+at;fresh();
     auto reloaded=head;process(0,reloaded);
     if(!(std::abs(flightVelocity.x-(3.5+(40-3.5)*std::exp(-double(1.6f)*.0111)))<1e-6))return 141;
     // The app stalls: the motion goes on for up to 250 ms, then fades out smoothly rather than stopping; the position never jumps.
     double x=reloaded.vecPosition[0],lastStep=1;
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightStamp=static_cast<LONG>(GetTickCount())-300;local.flightSequence=seq+2;}
     for(int i=1;i<=40;++i){
       flightTestTime+=.0111;local.heartbeat=GetTickCount();
       auto stalled=head;process(0,stalled);
       double step=stalled.vecPosition[0]-x;x=stalled.vecPosition[0];
       if(step<0||step>lastStep*1.0001+1e-9)return 142;
       lastStep=step;
       {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightStamp=static_cast<LONG>(GetTickCount())-300;local.flightSequence=seq+2;}
     }
     if(!(lastStep<.02 && lastStep>0)){std::printf("stall last step %.6f speed %.6f\n",lastStep,flightSpeed);return 143;}
     // Long dead: stopped.
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightStamp=static_cast<LONG>(GetTickCount())-3000;local.flightSequence=seq+2;}
     flightTestTime+=.0111;{auto dead=head;process(0,dead);if(!approximatelyEqual(dead.vecPosition[0],x))return 144;}
     // Gravity from rest: y = -g t^2 / 2, in closed form, with the floor holding it.
     setFlight({0,0,0},{0,1,0},0,0);
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flight[1]=0;local.flightEpoch=9;local.flightGravity=-9.80665f;local.flightFall=0;local.flightFloorAxis[0]=0;local.flightFloorAxis[1]=1;local.flightFloorAxis[2]=0;local.flightFloorLimit=-1;local.flightFloorOn=1;local.flightStamp=static_cast<LONG>(GetTickCount());local.flightSequence=seq+2;}
     local.command=0;touch(0);local.command=2;
     flightTestTime=410;fresh();touch(0);
     double fell=0;
     for(double step:{.0111,.0113,.0107,.0111,.0111,.0112}){
       fell+=step;flightTestTime=410+fell;fresh();
       auto sample=head;process(0,sample);
       if(!approximatelyEqual(sample.vecPosition[1]-1,-.5*9.80665*fell*fell))return 145;
     }
     for(int i=0;i<80;++i){flightTestTime+=.0111;fresh();auto sample=head;process(0,sample);if(sample.vecPosition[1]-1<-1-1e-9)return 146;}
     {auto landed=head;flightTestTime+=.0111;fresh();process(0,landed);if(!approximatelyEqual(landed.vecPosition[1]-1,-1)||flightFall!=0)return 147;}
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightFloorOn=0;local.flightGravity=0;local.flightEpoch=0;local.flightSequence=seq+2;}
     local.flightDecay=0;local.flightTargetSpeed=0;
     // A stalled app in a fall (far above the floor): the fall fades out like the speed, it does not keep accelerating and then stop dead.
     setFlight({0,0,0},{0,1,0},0,0);
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flight[1]=0;local.flightEpoch=10;local.flightGravity=-9.80665f;local.flightFall=0;local.flightFloorAxis[0]=0;local.flightFloorAxis[1]=1;local.flightFloorAxis[2]=0;local.flightFloorLimit=-1000;local.flightFloorOn=1;local.flightStamp=static_cast<LONG>(GetTickCount());local.flightSequence=seq+2;}
     local.command=0;touch(0);local.command=2;
     flightTestTime=520;fresh();touch(0);
     double y=0;
     for(int i=0;i<30;++i){flightTestTime+=.0111;fresh();auto sample=head;process(0,sample);y=sample.vecPosition[1];}
     double fallBefore=flightFall,lastDrop=1e9;
     if(!(fallBefore<-.1))return 148;
     for(int i=0;i<60;++i){
       {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightStamp=static_cast<LONG>(GetTickCount())-300;local.flightSequence=seq+2;}
       flightTestTime+=.0111;local.heartbeat=GetTickCount();
       auto stalled=head;process(0,stalled);
       if(!(flightFall>=fallBefore-1e-9 && flightFall<=0))return 149;
       fallBefore=flightFall;
       const double drop=y-stalled.vecPosition[1];y=stalled.vecPosition[1];
       if(i>0 && drop>lastDrop*1.0001+1e-9)return 150;
       lastDrop=drop;
     }
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightFloorOn=0;local.flightGravity=0;local.flightEpoch=0;local.flightSequence=seq+2;}
   }
   // Nothing the app writes can hurt: a stale stamp, a dead app, a NaN, a huge speed, a command that no longer keeps the offset.
   {
     setFlight({10,0,0},{0,1,0},0,0);
     flightTestTime=130;fresh();touch(0);
     flightTestTime=130.01;fresh();auto base=head;process(0,base);
     double x=base.vecPosition[0];
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightStamp=static_cast<LONG>(GetTickCount())-3000;local.flightSequence=seq+2;}flightTestTime=130.02;
     auto stale=head;process(0,stale);
     if(!approximatelyEqual(stale.vecPosition[0],x))return 124;
     setFlight({10,0,0},{0,1,0},0,0);local.heartbeat=GetTickCount()-5000;flightTestTime=130.03;
     auto dead=head;process(0,dead);
     if(!approximatelyEqual(dead.vecPosition[0],2))return 125;
     local.heartbeat=GetTickCount();
     setFlight({float(NAN),0,0},{0,1,0},float(NAN),0);local.command=2;flightTestTime=130.04;touch(0);flightTestTime=130.05;
     auto nan=head;process(0,nan);
     if(!std::isfinite(nan.vecPosition[0])||!std::isfinite(nan.qRotation.y))return 126;
     setFlight({1e9,0,0},{0,1,0},0,0);local.command=2;flightTestTime=131;fresh();touch(0);
     flightTestTime=131.01;fresh();auto fast=head;process(0,fast);
     if(!(fast.vecPosition[0]<1e4))return 127;
     local.command=0;flightTestTime=131.02;fresh();auto cleared=head;process(0,cleared);
     if(!approximatelyEqual(cleared.vecPosition[0],2)||local.flightOffset[0]!=0)return 128;
   }
   setFlight({},{},0,0);local.command=0;touch(0);
   flightClock=realFlightClock;
 }

 // Glide, drift and plane steering take their time step from the QueryPerformanceCounter clock, not GetTickCount (which moves in ~15.6 ms steps): at 90 Hz every pose moves by
 // exactly velocity * dt, however many poses fall into one GetTickCount tick. The driver also stamps its liveness every frame and standby keeps the offset.
 {
   flightClock=flightTestClock;
   vr::DriverPose_t head{};
   head.deviceIsConnected=head.poseIsValid=true;
   head.qRotation=head.qWorldFromDriverRotation={1,0,0,0};
   head.vecPosition[0]=2;head.vecPosition[1]=1;head.vecPosition[2]=3;
   const double frame=1.0/90;
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=100;local.smoothing=0;local.accelerationSteps=0;
   local.heartbeat=GetTickCount();local.command=0;process(0,head);
   // Glide (resistance 0 keeps the speed): three poses a frame apart move the space by exactly v*dt each, although they share one GetTickCount value.
   local.command=-1;
   glideVelocity={1.5,0,0};
   flightTestTime=500;glideTime=flightTestTime;
   double lastX=applied.translation.x;
   for(int tick=0;tick<3;tick++){
     flightTestTime+=frame;local.heartbeat=GetTickCount();
     auto coasting=head;process(0,coasting);
     if(std::abs(std::abs(applied.translation.x-lastX)-1.5*frame)>1e-9)return 130;
     lastX=applied.translation.x;
   }
   // A pause longer than 100 ms is still capped at 100 ms, and a clock that went backwards moves nothing.
   flightTestTime+=5;local.heartbeat=GetTickCount();
   {auto stalled=head;process(0,stalled);}
   if(std::abs(std::abs(applied.translation.x-lastX)-.15)>1e-9)return 131;
   lastX=applied.translation.x;
   flightTestTime-=1;local.heartbeat=GetTickCount();
   {auto backwards=head;process(0,backwards);}
   if(std::abs(applied.translation.x-lastX)>1e-12)return 132;
   // 3D Flight plane steering: a held tilt turns by the same step on every pose, none of them is skipped.
   local.command=0;local.heartbeat=GetTickCount();process(0,head);
   local.pivotDevice=1;local.command=65536+17+3*64;
   flightTestTime=600;
   auto steer=head;process(1,steer);
   double previousY=0,smallest=1e9,largest=0;
   for(int tick=0;tick<8;tick++){
     flightTestTime+=frame;local.heartbeat=GetTickCount();
     steer=head;steer.qRotation={std::sqrt(.5),0,std::sqrt(.5),0};
     process(1,steer);
     const double step=std::abs(applied.rotation.y)-previousY;
     previousY=std::abs(applied.rotation.y);
     smallest=(std::min)(smallest,step);largest=(std::max)(largest,step);
   }
   if(!(smallest>1e-6 && smallest>largest*.9))return 133;
   local.command=0;local.heartbeat=GetTickCount();process(0,head);
   // The driver writes a liveness stamp every server frame (also with no headset pose) and standby leaves the offset and the command alone.
   local.alive=0;
   provider.RunFrame();
   if(local.alive==0 || GetTickCount()-static_cast<DWORD>(local.alive)>1000)return 134;
   local.command=2;local.heartbeat=GetTickCount();
   applied.translation={1,2,3};flightTotal={0,0,4};
   provider.EnterStandby();
   if(local.command!=2)return 135;
   {auto resumed=head;process(0,resumed);}
   if(!approximatelyEqual(applied.translation.x,1) || !approximatelyEqual(applied.translation.z,3) || !approximatelyEqual(flightTotal.z,4))return 136;
   // Only the app going away (command 0, or a heartbeat that timed out) still resets it.
   local.command=0;
   {auto gone=head;process(0,gone);}
   if(dot(applied.translation,applied.translation)>1e-12 || dot(flightTotal,flightTotal)>1e-12)return 137;
   applied.translation={1,2,3};flightTotal={0,0,4};local.command=2;local.heartbeat=GetTickCount()-5000;
   {auto timedOut=head;process(0,timedOut);}
   if(dot(applied.translation,applied.translation)>1e-12 || dot(flightTotal,flightTotal)>1e-12)return 138;
   local.heartbeat=GetTickCount();local.command=0;
   flightClock=realFlightClock;
 }
 puts("Time steps passed: glide, drift and plane steering follow the QueryPerformanceCounter clock; the liveness stamp is written every frame; standby keeps the offset.");

 // Pose sync (streamed headset): every other device wears the offset of the last headset update, and the devices that updated before it are sent again with it.
 {
   flightClock=flightTestClock;
   {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=100;local.smoothing=0;local.accelerationSteps=0;local.pivotDevice=0;
   auto pose=[](double x){vr::DriverPose_t q{};q.deviceIsConnected=q.poseIsValid=true;q.qRotation=q.qWorldFromDriverRotation={1,0,0,0};q.vecPosition[0]=x;
     q.vecWorldFromDriverTranslation[0]=.5;q.vecWorldFromDriverTranslation[1]=.25;q.poseTimeOffset=-.004;return q;};
   auto at=[&](double t){flightTestTime=t;local.heartbeat=GetTickCount();};
   ResendBatch batch;
   auto find=[&](uint32_t device)->const ResendEntry*{for(int i=0;i<batch.count;++i)if(batch.entries[i].index==device)return &batch.entries[i];return nullptr;};
   auto headUpdate=[&](double t){at(t);auto h=pose(2);process(0,h,false,nullptr,&batch);return h;};
   resetPoseSync();
   local.requiresDisplayCorrection=1;
   local.command=0;
   headUpdate(699.8); // the first latch is the identity; nothing is remembered yet
   if(batch.count!=0 || !latchValid)return 300;
   // Devices that must never be sent again: stale by then (0.21 s), an invalid pose, a disconnected device.
   {auto stale=pose(.1),invalid=pose(.2),gone=pose(.3);invalid.poseIsValid=false;gone.deviceIsConnected=false;process(3,stale);process(4,invalid);process(5,gone);}
   // The held controller drags the space by -1 m (applied changes), but the headset has not updated yet.
   at(700.0);local.command=17+3*64;
   {auto start=pose(0);process(1,start);}
   {auto moved=pose(1);process(1,moved);if(!approximatelyEqual(moved.vecWorldFromDriverTranslation[0],.5))return 301;} // the held controller itself still wears the latch
   if(!approximatelyEqual(applied.translation.x,-1))return 302;
   at(700.003);
   const auto trackerIn=pose(.7);
   {auto tracker=trackerIn;process(2,tracker);if(!approximatelyEqual(tracker.vecWorldFromDriverTranslation[0],.5)||!approximatelyEqual(tracker.vecWorldFromDriverTranslation[1],.25))return 303;} // the old offset, not the drag's
   // A device that updated while the headset was silent (old behaviour) wears the offset at once, so it is already at the new latch later.
   headTime=GetTickCount()-200;
   at(700.004);
   {auto six=pose(.6);process(6,six);if(!approximatelyEqual(six.vecWorldFromDriverTranslation[0],-.5) || latchValid)return 304;}
   // The headset updates: the latch changes, and the batch holds exactly the two devices that still wear the old offset.
   headUpdate(700.01);
   if(batch.count!=2 || !latchValid)return 305;
   const ResendEntry* e1=find(1);const ResendEntry* e2=find(2);
   if(!e1 || !e2 || find(3) || find(4) || find(5) || find(6) || find(0))return 306;
   if(e1->sequence!=sequences[1].load() || e2->sequence!=sequences[2].load() || e1->host || e2->host)return 307;
   if(!approximatelyEqual(e2->pose.vecWorldFromDriverTranslation[0],-.5) || !approximatelyEqual(e1->pose.vecWorldFromDriverTranslation[0],-.5))return 308;
   if(!approximatelyEqual(e2->pose.poseTimeOffset,trackerIn.poseTimeOffset-(700.01-700.003)) || !approximatelyEqual(e1->pose.poseTimeOffset,trackerIn.poseTimeOffset-(700.01-700.0)))return 309;
   // The re-sent pose is what a normal update of that incoming pose gets after the headset update: the tracker wears the new offset now.
   {
     const ResendEntry sent=*e2;
     auto normal=trackerIn;at(700.011);process(2,normal);
     if(normal.vecWorldFromDriverTranslation[0]!=sent.pose.vecWorldFromDriverTranslation[0] || normal.vecWorldFromDriverTranslation[1]!=sent.pose.vecWorldFromDriverTranslation[1] ||
        normal.vecWorldFromDriverTranslation[2]!=sent.pose.vecWorldFromDriverTranslation[2] || normal.qWorldFromDriverRotation.w!=sent.pose.qWorldFromDriverRotation.w ||
        normal.qWorldFromDriverRotation.x!=sent.pose.qWorldFromDriverRotation.x || normal.qWorldFromDriverRotation.y!=sent.pose.qWorldFromDriverRotation.y ||
        normal.qWorldFromDriverRotation.z!=sent.pose.qWorldFromDriverRotation.z)return 310;
     for(int i=0;i<3;++i)if(normal.vecVelocity[i]!=sent.pose.vecVelocity[i] || normal.vecAngularVelocity[i]!=sent.pose.vecAngularVelocity[i])return 311;
   }
   // No change of the latch: nothing to send.
   headUpdate(700.02);
   if(batch.count!=0)return 312;
   // Another drag step changes it again: the devices still inside 0.1 s (1, 2 and 6) are sent, the stale ones (3, 4, 5) are not.
   at(700.03);
   {auto moved=pose(3);process(1,moved);}
   headUpdate(700.035);
   if(batch.count!=3 || !find(1) || !find(2) || !find(6) || find(3))return 313;
   // After a driver restart nothing remembered is sent.
   resetPoseSync();
   applied.translation.x-=1;
   headUpdate(700.04);
   if(batch.count!=0)return 314;
   // A tracker updating on the new latch, then a headset update that keeps it: nothing to send.
   {auto again=pose(.7);at(700.05);process(2,again);}
   headUpdate(700.06);
   if(batch.count!=0)return 315;
   // requiresDisplayCorrection 0: old behaviour, the tracker follows the offset at once and the batch is always empty.
   local.requiresDisplayCorrection=0;local.command=2;applied={};applied.translation={2,0,0};
   headUpdate(701);
   if(batch.count!=0 || latchValid)return 316;
   {auto tracker=pose(.7);process(2,tracker);if(!approximatelyEqual(tracker.vecWorldFromDriverTranslation[0],2.5))return 317;}
   applied.translation={3,0,0};
   {auto tracker=pose(.7);process(2,tracker);if(!approximatelyEqual(tracker.vecWorldFromDriverTranslation[0],3.5))return 318;}
   headUpdate(701.01);
   if(batch.count!=0)return 319;
   // A streamed headset that went silent for more than 100 ms: old behaviour as well, until it updates again.
   local.requiresDisplayCorrection=1;
   headUpdate(702);
   applied.translation={4,0,0};
   headTime=GetTickCount()-200;
   {auto tracker=pose(.7);process(2,tracker);if(!approximatelyEqual(tracker.vecWorldFromDriverTranslation[0],4.5) || latchValid)return 320;}
   // The headset is back: the tracker already wears this very offset (it updated without a latch), so there is nothing to send.
   headUpdate(702.01);
   if(!latchValid || batch.count!=0 || !approximatelyEqual(latched.translation.x,4))return 321;
   // submit(): the headset's own pose goes out first, then the re-sent poses, none while a lock is held; a re-send is dropped when a newer pose of that device went out meanwhile.
   {
     resetPoseSync();
     local.command=2;applied={};
     int hostObject=0;
     original[0]=Spy::send;
     syncRounds=0;syncSent=0;syncSkipped=0;syncLogTime=GetTickCount();
     auto h=pose(2),t=pose(.7);
     at(710);submit<0>(&hostObject,0,h,sizeof h);submit<0>(&hostObject,2,t,sizeof t);
     if(Spy::calls!=2 || Spy::order[0]!=0 || Spy::order[1]!=2)return 322;
     applied.translation={1,0,0};
     at(710.01);submit<0>(&hostObject,0,h,sizeof h);
     if(Spy::calls!=4 || Spy::order[2]!=0 || Spy::order[3]!=2 || !approximatelyEqual(Spy::x[3],1.5) || syncSent!=1 || syncSkipped!=0)return 323;
     applied.translation={2,0,0};Spy::bump=true;
     at(710.02);submit<0>(&hostObject,0,h,sizeof h);
     Spy::bump=false;
     if(Spy::calls!=5 || syncSent!=1 || syncSkipped!=1 || syncRounds!=2)return 324;
     // The log line: due after 30 s and only with something sent; it clears the counters (nothing is logged without a driver context).
     logPoseSync(GetTickCount());
     if(syncSent!=1)return 325;
     syncLogTime=GetTickCount()-31000;logPoseSync(GetTickCount());
     if(syncSent!=0 || syncRounds!=0 || syncSkipped!=0)return 326;
     original[0]=nullptr;
   }
   local.requiresDisplayCorrection=0;local.command=0;applied={};
   headUpdate(720);
   resetPoseSync();
   flightClock=realFlightClock;
 }
 {
   // App stamps: alive when at most maxAge old or up to 1 s newer than `now` (the app wrote after the driver sampled it); far-off values stay dead, also across the 32-bit wrap.
   if(!stampAlive(10000,10000,2000) || !stampAlive(10000,8000,2000) || stampAlive(10000,7999,2000))return 327;
   if(!stampAlive(10000,10001,2000) || !stampAlive(10000,11000,2000) || stampAlive(10000,11001,2000))return 328;
   if(stampAlive(3000000000u,0,2000) || stampAlive(100000,0,2000) || stampAlive(10000,3000000000u,2000))return 329;
   if(!stampAlive(5,0xFFFFFFFFu-2,2000) || !stampAlive(0xFFFFFFFFu-2,5,2000))return 330; // across the wrap, both directions
   Channel beat{};Channel* saved=channel;channel=&beat;
   const DWORD at=GetTickCount();
   beat.heartbeat=static_cast<LONG>(at+1); // written a tick after `at` was sampled
   const bool newer=appAlive(at);
   beat.heartbeat=static_cast<LONG>(at-2500);
   const bool old=appAlive(at);
   channel=saved;
   if(!newer || old)return 331;
 }
 puts("Pose sync passed: latched offset for every other device, re-send batch with age and sequence, old behaviour without a streamed headset or with a silent one.");
 // Smooth Reset's hand-over: the driver takes the motion it has (glide with spin and gravity, a decaying flight, an older carry), sums it at the seen head and brakes it itself.
 {
   flightClock=flightTestClock;
   {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=0;local.smoothing=0;local.accelerationSteps=0;local.pivotDevice=0;local.requiresDisplayCorrection=0;
   local.floorX=0;local.floorY=1;local.floorZ=0;local.floorOffset=0;
   vr::DriverPose_t base{};
   base.deviceIsConnected=base.poseIsValid=true;
   base.qRotation=base.qWorldFromDriverRotation={1,0,0,0};
   base.vecPosition[0]=2;base.vecPosition[1]=1;base.vecPosition[2]=3;
   auto at=[&](double t){flightTestTime=t;local.heartbeat=GetTickCount();local.flightStamp=static_cast<LONG>(GetTickCount());};
   auto pose=[&](double t){at(t);auto p=base;process(0,p);return p;};
   // A flight update written the way the app does: velocity, turn about the headset (axis up), epoch, decay, and the hand-over fields.
   auto update=[&](V velocity,double spin,LONG epoch,double acceleration,double turnAcceleration,double maxSeconds,double target=0,double decay=0){
     LONG seq=local.flightSequence&~1;
     local.flightSequence=seq+1;
     local.flight[0]=float(velocity.x);local.flight[1]=float(velocity.y);local.flight[2]=float(velocity.z);
     local.flight[3]=0;local.flight[4]=1;local.flight[5]=0;local.flight[6]=float(spin);
     local.flightPivot=0;local.flightStamp=static_cast<LONG>(GetTickCount());
     local.flightFloorOn=0;local.flightFloorLimit=0;local.flightFloorAxis[0]=local.flightFloorAxis[1]=local.flightFloorAxis[2]=0;
     local.flightEpoch=epoch;local.flightTargetSpeed=float(target);local.flightDecay=float(decay);local.flightTurnDecay=0;local.flightFall=0;local.flightGravity=0;
     local.handoverAcceleration=float(acceleration);local.handoverTurnAcceleration=float(turnAcceleration);local.handoverMaxSeconds=float(maxSeconds);
     local.flightSequence=seq+2;
   };
   auto H=[](double x){x=(std::min)((std::max)(x,0.0),1.0);const double x4=x*x*x*x;return x-(2.5*x4-3*x4*x+x4*x*x);};
   auto closeTo=[](V a,V b,double tolerance=1e-8){return std::abs(a.x-b.x)<tolerance && std::abs(a.y-b.y)<tolerance && std::abs(a.z-b.z)<tolerance;};
   // A glide of the 3D Space Drag kind (command -1: no resistance) with a spin about the headset, loaded flight epoch 20 (no hand-over yet), 2 poses in.
   auto glide=[&](double t,V velocity,V spin){
     local.command=0;pose(t);
     local.command=-1;glideVelocity=velocity;angularVelocity=spin;gravitySpeed=0;rotationPivot={2,1,3};glideTime=t;
     update({0,0,0},0,20,0,0,0);
     pose(t+.0111);
   };
   const double A=8,alpha=3;
   // 1. Capture in a glide with spin and gravity speed: the next poses follow the closed form exactly, the spin turns about the head.
   {
     glide(1000,{2,0,0},{0,.5,0});
     gravitySpeed=-1;
     pose(1000.0222);
     update({0,0,0},0,21,A,alpha,0);
     auto captured=pose(1000.0333);
     if(local.carryEpoch!=21 || !carryActive || !glideTaken)return 340;
     const V v{2,-1,0};
     const double tau=1.875*std::sqrt(5.0)/A,tauSpin=1.875*.5/alpha;
     if(!closeTo(carryParts[0].velocity,v) || !approximatelyEqual(carryParts[0].seconds,tau) || !approximatelyEqual(carrySpinSeconds,tauSpin) || carryParts[1].seconds!=0)return 341;
     if(glideVelocity.x!=0 || angularVelocity.y!=0 || gravitySpeed!=0)return 341;
     if(std::abs(local.carryVelocity[0]-2)>1e-6 || std::abs(local.carryVelocity[1]+1)>1e-6 || std::abs(local.carrySpin[1]-.5)>1e-6)return 342;
     // Published with the offset: left = half the way at the capture, secondsLeft = the longest tau, consistent pair.
     if((local.poseSequence&1) || std::abs(local.carryLeft[0]-.5*v.x*tau)>1e-6 || std::abs(local.carryLeft[1]-.5*v.y*tau)>1e-6 || std::abs(local.carrySecondsLeft-tau)>1e-6 || std::abs(local.carryTurnLeft[1]-.5*.5*tauSpin)>1e-6)return 343;
     const double x0=captured.vecPosition[0],y0=captured.vecPosition[1],z0=captured.vecPosition[2],begin=1000.0333,turn0=2*std::atan2(captured.qRotation.y,captured.qRotation.w);
     double e=0,lastMoved=0;
     const double steps[]={.0112,.0109,.0231,.0108,.0113,.0502,.011,.0111};
     for(int i=0;e<tau+.15;++i){
       e+=steps[i%8];
       auto sample=pose(begin+e);
       if(!approximatelyEqual(x0+v.x*tau*H(e/tau),sample.vecPosition[0]) || !approximatelyEqual(y0+v.y*tau*H(e/tau),sample.vecPosition[1]) || !approximatelyEqual(z0,sample.vecPosition[2])){std::printf("carry %.9f %.9f at %.4f\n",sample.vecPosition[0]-x0,v.x*tau*H(e/tau),e);return 344;}
       const double angle=turn0+.5*tauSpin*H(e/tauSpin);
       if(!approximatelyEqual(std::sin(angle/2),sample.qRotation.y) || !approximatelyEqual(std::cos(angle/2),sample.qRotation.w))return 345;
       if(std::abs(local.carryLeft[0]-v.x*tau*(.5-H(e/tau)))>1e-5 || (e>=tau && (local.carryLeft[0]!=0 || local.carrySecondsLeft!=0)))return 343;
       lastMoved=sample.vecPosition[0]-x0;
     }
     if(!approximatelyEqual(lastMoved,.5*v.x*tau) || carryActive || local.carryEpoch!=21 || local.carryVelocity[0]!=0 || local.carrySpin[1]!=0)return 346;
   }
   // 2. Capture of a decaying flight (kind 2): the speed at the capture pose is the closed form of the driver's own decay.
   {
     local.command=0;pose(1100);
     local.command=2;
     update({100,0,0},0,30,0,0,0,3.5,1.6);
     pose(1100.0001);
     double at2=0;
     for(double step:{.0112,.0109,.0231,.0108}){at2+=step;pose(1100.0001+at2);}
     update({0,0,0},0,31,A,alpha,0);
     at2+=.0113;
     pose(1100.0001+at2);
     const double speed=3.5+(100-3.5)*std::exp(-double(1.6f)*at2);
     if(local.carryEpoch!=31 || !closeTo(carryParts[0].velocity,{speed,0,0},1e-7) || !approximatelyEqual(carryParts[0].seconds,1.875*speed/A))return 347;
     if(flightSpeed!=0 || glideTaken)return 347;
   }
   // 3. Glide and flight together: both are summed (and the spins too).
   {
     glide(1200,{2,0,0},{0,.5,0});
     local.command=-1;
     update({0,0,3},.2,40,0,0,0);
     pose(1200.0222);
     gravitySpeed=-1;
     pose(1200.0333);
     update({0,0,0},0,41,A,alpha,0);
     pose(1200.0444);
     if(!closeTo(carryParts[0].velocity,{2,-1,3}) || std::abs(std::sqrt(dot(carrySpinVector,carrySpinVector))-.7)>1e-6 || !approximatelyEqual(carrySpinSeconds,1.875*.7/alpha))return 348;
     // The carry is summed once more by a second hand-over (a stall replan): the carry itself is part of the new one.
     pose(1200.0555);
     update({0,0,0},0,42,A,alpha,0);
     pose(1200.0666);
     const double e=.0222,tau=1.875*std::sqrt(14.0)/A;
     const V now=carryParts[0].velocity;
     const double k=1-(10*std::pow(e/tau,3)-15*std::pow(e/tau,4)+6*std::pow(e/tau,5));
     if(std::abs(now.x-2*k)>1e-6 || std::abs(now.z-3*k)>1e-6)return 349;
   }
   // 4. Floor guard: a glide down towards the real floor, one metre above it, stops its way down at the floor.
   {
     local.command=0;pose(1300);
     applied.translation={0,1,0};
     local.command=-1;local.gravity=1;glideVelocity={0,-5,0};angularVelocity={};gravitySpeed=0;glideTime=1300;
     update({0,0,0},0,50,0,0,0);
     pose(1300.0111);
     update({0,0,0},0,51,A,alpha,0);
     auto captured=pose(1300.0222);
     if(!(carryParts[1].seconds>0 && carryParts[1].seconds<carryParts[0].seconds+1 && carryParts[0].seconds==0) || carryParts[1].velocity.y>-4.9)return 350;
     double lowest=9,e=0;
     for(int i=0;e<1;++i){e+=.0111;auto sample=pose(1300.0222+e);lowest=(std::min)(lowest,sample.vecPosition[1]);}
     const double gap=captured.vecPosition[1]-1;
     if(lowest<1-1e-6 || std::abs(lowest-1)>1e-6 || gap<.5)return 351;
     local.gravity=0;
   }
   // 5. Cleared by epoch 0, by command 0 and by a hold; a taken glide builds up no gravity; command 3 ends it.
   {
     glide(1400,{2,0,0},{});
     update({0,0,0},0,60,A,alpha,0);pose(1400.0222);
     if(!carryActive)return 352;
     update({0,0,0},0,0,0,0,0);
     auto first=pose(1400.0333);auto second=pose(1400.0444);
     if(carryActive || !approximatelyEqual(first.vecPosition[0],second.vecPosition[0]) || local.carryLeft[0]!=0 || local.carryEpoch!=60)return 353;
     glide(1500,{2,0,0},{});
     update({0,0,0},0,61,A,alpha,0);pose(1500.0222);
     local.command=0;pose(1500.0333);
     if(carryActive || glideTaken || local.carryEpoch!=0)return 354;
     glide(1600,{2,0,0},{});
     update({0,0,0},0,62,A,alpha,0);pose(1600.0222);
     local.command=17+3*64;local.pivotDevice=1;
     {at(1600.0333);auto held=base;held.vecPosition[1]=0;process(1,held);}
     if(carryActive || glideTaken)return 355;
     local.pivotDevice=0;
     // A taken glide: gravity builds nothing up while the command stays negative.
     glide(1700,{},{});
     update({0,0,0},0,63,A,alpha,0);pose(1700.0222);
     if(!glideTaken)return 356;
     local.gravity=100;
     auto before=pose(1700.0333);auto after=pose(1700.0444);
     if(gravitySpeed!=0 || !approximatelyEqual(before.vecPosition[1],after.vecPosition[1]))return 356;
     local.command=3;pose(1700.0555);
     if(glideTaken)return 356;
     local.gravity=0;
   }
   // 6. A hand-over seen on a controller pose waits for the headset pose.
   {
     glide(1800,{2,0,0},{});
     update({0,0,0},0,70,A,alpha,0);
     {at(1800.0222);auto touched=base;touched.vecPosition[1]=0;process(1,touched);}
     if(carryActive || carryEpochNow==70 || glideTaken || glideVelocity.x!=2)return 357;
     pose(1800.0333);
     if(!carryActive || carryEpochNow!=70 || !glideTaken)return 357;
   }
   // 7. Hand-over fields at 0: the old behaviour, nothing is taken.
   {
     glide(1900,{2,0,0},{});
     update({0,0,0},0,80,0,0,0);
     pose(1900.0222);
     if(carryActive || glideTaken || glideVelocity.x!=2 || flightEpoch!=80)return 358;
   }
   // 8. The longest carry time is the one the app set.
   {
     glide(2000,{100,0,0},{});
     update({0,0,0},0,90,A,alpha,5);
     pose(2000.0222);
     if(!approximatelyEqual(carryParts[0].seconds,5) || local.carrySecondsLeft>5.0001)return 359;
   }
   // 9. The velocity SteamVR is given does not step at the capture (no display correction): the glide was never reported and still is not, the flight block's share goes on and brakes with the carry.
   {
     glide(2200,{6,0,0},{0,1.2,0});
     auto idle=pose(2200.0222);
     if(std::abs(idle.vecVelocity[0])>1e-9 || std::abs(idle.vecAngularVelocity[1])>1e-9)return 360;
     update({0,0,3},.2,200,0,0,0);
     pose(2200.0333);
     auto before=pose(2200.0444);
     if(std::abs(before.vecVelocity[2]-3)>1e-6 || std::abs(before.vecVelocity[0])>1e-9 || std::abs(before.vecAngularVelocity[1]-.2)>1e-6)return 361;
     update({0,0,0},0,201,A,alpha,0);
     auto at=pose(2200.0555);
     if(!carryActive || std::abs(at.vecVelocity[0])>1e-9 || std::abs(at.vecVelocity[2]-3)>1e-6 || std::abs(at.vecAngularVelocity[1]-.2)>1e-6)return 362;
     const double tau=1.875*std::sqrt(45.0)/A,tauSpin=1.875*1.4/alpha,e=.05;
     auto later=pose(2200.0555+e);
     const double k=1-(10*std::pow(e/tau,3)-15*std::pow(e/tau,4)+6*std::pow(e/tau,5)),kSpin=1-(10*std::pow(e/tauSpin,3)-15*std::pow(e/tauSpin,4)+6*std::pow(e/tauSpin,5));
     if(std::abs(later.vecVelocity[0])>1e-9 || std::abs(later.vecVelocity[2]-3*k)>1e-5 || std::abs(later.vecAngularVelocity[1]-.2*kSpin)>1e-5)return 363;
   }
   // 10. A decaying-free flight fall onto the flight floor (flightFloorOn, a fall speed): the capture takes the fall, the floor guard stops the way down at the floor, the reported velocity does not step.
   {
     local.command=0;pose(2300);
     local.command=2;
     update({0,0,0},0,210,0,0,0);
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightFloorOn=1;local.flightFloorAxis[1]=1;local.flightFloorLimit=-.5f;local.flightFall=-3;local.flightSequence=seq+2;}
     flightTotal={};
     pose(2300.0001);
     double t=0;
     for(double step:{.0112,.0109,.0231})pose(2300.0001+(t+=step));
     auto before=pose(2300.0001+(t+=.0113));
     if(!flightFloorOn || std::abs(before.vecVelocity[1]+3)>1e-6)return 364;
     update({0,0,0},0,211,A,alpha,0);
     auto captured=pose(2300.0001+(t+=.0111));
     const double gap=flightTotal.y+.5;
     if(!carryActive || !(carryParts[1].seconds>0 && carryParts[0].seconds==0) || std::abs(carryParts[1].velocity.y+3)>1e-6 || std::abs(captured.vecVelocity[1]+3)>1e-6)return 365;
     if(gap<.2 || gap>.4)return 366;
     double lowest=captured.vecPosition[1],e=0;
     for(int i=0;e<1.5;++i){e+=.0111;auto sample=pose(2300.0001+t+e);lowest=(std::min)(lowest,sample.vecPosition[1]);}
     if(std::abs(lowest-(captured.vecPosition[1]-gap))>1e-6)return 367;
   }
   // 11. Floor guard with little or no gap: the way down ends exactly at the floor (never below), the reported fall is scaled with it; with a long way (2 m, 3 m/s) nothing changes.
   {
     double base11=2400;
     auto fallCase=[&](double fall,double wantedGap,LONG epoch,double& gapOut,double& lowestOut,vr::DriverPose_t& capturedOut,double& secondsOut,double& speedOut){
       local.command=0;pose(base11);
       local.command=2;
       update({0,0,0},0,epoch,0,0,0);
       {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightFloorOn=1;local.flightFloorAxis[1]=1;local.flightFloorLimit=-100;local.flightFall=float(fall);local.flightSequence=seq+2;}
       flightTotal={};
       pose(base11+.0001);
       double t=0;
       for(double step:{.0112,.0109,.0231})pose(base11+.0001+(t+=step));
       flightFloorLimit=flightTotal.y-wantedGap;const double limit=flightFloorLimit;
       update({0,0,0},0,epoch+1,A,alpha,0);
       capturedOut=pose(base11+.0001+t+.00001);
       gapOut=flightTotal.y-limit;
       secondsOut=carryParts[1].seconds;speedOut=carryParts[1].velocity.y;
       lowestOut=capturedOut.vecPosition[1];
       double e=0;
       for(int i=0;e<2.5;++i){e+=.0111;auto sample=pose(base11+.0001+t+.00001+e);lowestOut=(std::min)(lowestOut,sample.vecPosition[1]);}
       base11+=100;
     };
     double gap=0,lowest=0,seconds=0,speed=0;vr::DriverPose_t captured{};
     // no gap, 20 m/s down: the downward part is dropped, the head stays at the floor
     fallCase(-20,0,220,gap,lowest,captured,seconds,speed);
     if(gap<-1e-9 || gap>1e-3 || lowest<captured.vecPosition[1]-1e-3 || carryParts[1].seconds!=0 || std::abs(captured.vecVelocity[1])>1e-3){std::printf("no gap: gap %.6f lowest %.6f start %.6f\n",gap,lowest,captured.vecPosition[1]);return 368;}
     // 5 cm gap, 20 m/s down: ends exactly at the floor; the speed is 2*gap/0.02 over 0.02 s, reported the same
     fallCase(-20,.05,230,gap,lowest,captured,seconds,speed);
     if(gap<.04 || gap>.05 || std::abs(lowest-(captured.vecPosition[1]-gap))>1e-3){std::printf("small gap: gap %.6f lowest %.6f start %.6f\n",gap,lowest,captured.vecPosition[1]);return 369;}
     if(std::abs(seconds-.02)>1e-9 || std::abs(speed+2*gap/.02)>1e-6 || std::abs(captured.vecVelocity[1]-speed)>1e-6 || captured.vecVelocity[1]<-20-1e-6)return 370;
     // 2 m gap, 3 m/s down: unchanged (time 2*gap/speed, full speed)
     fallCase(-3,2,240,gap,lowest,captured,seconds,speed);
     // the plain carry (not split) already stops above the floor: 1.875*speed/A seconds, half of speed*seconds of travel
     if(gap<1.9 || carryParts[1].seconds!=0 || std::abs(carryParts[0].seconds-1.875*3/A)>1e-6 || std::abs(carryParts[0].velocity.y+3)>1e-6 || std::abs(captured.vecVelocity[1]+3)>1e-6 || std::abs(lowest-(captured.vecPosition[1]-.5*3*carryParts[0].seconds))>1e-3)return 371;
     local.flightFloorOn=0;
   }
   // 12. Old app after a new one: the hand-over fields are cleared when the app is gone, so an old app's epoch change (it never writes them) is no hand-over.
   {
     glide(3000,{2,0,0},{});
     update({0,0,0},0,300,A,alpha,0); // a new app's update, fields set
     local.heartbeat=GetTickCount()-5000;flightTestTime=3000.05;
     {auto gone=base;process(0,gone);}
     if(local.handoverAcceleration!=0 || local.handoverTurnAcceleration!=0 || local.handoverMaxSeconds!=0)return 372;
     local.heartbeat=GetTickCount();local.command=-1;glideVelocity={2,0,0};gravitySpeed=0;
     {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightEpoch=301;local.flightStamp=static_cast<LONG>(GetTickCount());local.flightSequence=seq+2;}
     pose(3000.1);
     if(carryActive || glideTaken || glideVelocity.x!=2 || flightEpoch!=301)return 373;
   }
   local.command=0;pose(2100);
   local.handoverAcceleration=local.handoverTurnAcceleration=local.handoverMaxSeconds=0;
   local.spinResistance=100;local.gravity=0;
   flightClock=realFlightClock;
 }
 // Snap Roll's turn block: the driver eases the roll itself and turns `applied` about the pivot's raw position.
 {
   flightClock=flightTestClock;
   static_assert(offsetof(Channel,turnVersion)==offsetof(Channel,carrySpin)+sizeof(float[3]),"the turn block starts where the 704-byte channel ended");
   static_assert(offsetof(Channel,turnPoint)==offsetof(Channel,turnAckAngle)+sizeof(float) && offsetof(Channel,bandVersion)==offsetof(Channel,turnPoint)+sizeof(float[3]) && sizeof(Channel)==984,"the turn point follows the 748-byte version 1 block, the band block follows the turn point");
   {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=0;local.smoothing=0;local.accelerationSteps=0;local.pivotDevice=0;local.requiresDisplayCorrection=0;
   local.floorX=0;local.floorY=1;local.floorZ=0;local.floorOffset=0;
   local.handoverAcceleration=local.handoverTurnAcceleration=local.handoverMaxSeconds=0;
   vr::DriverPose_t base{};
   base.deviceIsConnected=base.poseIsValid=true;
   base.qRotation=base.qWorldFromDriverRotation={1,0,0,0};
   base.vecPosition[0]=2;base.vecPosition[1]=1;base.vecPosition[2]=3;
   double clk=0;
   auto at=[&](double t){clk=t;flightTestTime=t;local.heartbeat=GetTickCount();};
   auto poseOf=[&](unsigned device,double x,double y,double z){auto q=base;q.vecPosition[0]=x;q.vecPosition[1]=y;q.vecPosition[2]=z;process(device,q);return q;};
   auto head3=[&](double t){at(t);auto q=base;process(0,q);return q;};
   auto runTo=[&](double t){while(t-clk>.05)head3(clk+.05);head3(t);}; // the driver caps one step of its roll clock at .1 s: poses come every .05 s
   auto turn=[&](LONG epoch,LONG pivot,V axis,double angle,double seconds,V point={0,0,0}){
     LONG seq=local.turnSequence&~1;
     local.turnSequence=seq+1;
     local.turnEpoch=epoch;local.turnPivot=pivot;local.turnAxis[0]=float(axis.x);local.turnAxis[1]=float(axis.y);local.turnAxis[2]=float(axis.z);
     local.turnAngle=float(angle);local.turnSeconds=float(seconds);
     local.turnPoint[0]=float(point.x);local.turnPoint[1]=float(point.y);local.turnPoint[2]=float(point.z);
     local.turnSequence=seq+2;
   };
   // Everything back to a clean offset with command 2 and a known hand (device 3) and a second hand (device 5).
   auto fresh=[&](double t){
     local.command=0;at(t);turn(0,0,{0,1,0},0,0);
     local.flightSequence=0;local.flightStamp=0;
     {auto q=base;process(0,q);process(0,q);}
     rotationPivot={};previousPivot={};glideVelocity={};angularVelocity={};
     local.command=2;
     poseOf(3,0,1,1);poseOf(5,-1,1,2);
     head3(t);
   };
   auto angleOf=[](Q q){return 2*std::atan2(std::sqrt(q.x*q.x+q.y*q.y+q.z*q.z),q.w);};
   auto seen=[&](V p){return rotate(applied.rotation,p)+applied.translation;};
   auto closeTo=[](V a,V b,double tolerance=1e-6){return std::abs(a.x-b.x)<tolerance && std::abs(a.y-b.y)<tolerance && std::abs(a.z-b.z)<tolerance;};
   const double quarter=std::acos(-1.0)/2;
   // (a) Right-multiply about the axis (a turn in the raw frame); the pivot's seen point stays fixed (headset pivot, then a device pivot).
   {
     fresh(5000);
     const double h=quarter*.5;
     const Q start=unit(Q{std::cos(h*.6),std::sin(h*.6),0,0});
     applied.rotation=start;applied.translation={.3,-.2,.1};
     const V head{2,1,3},hand{0,1,1};
     const V headSeen=seen(head),handSeen=seen(hand);
     turn(1,0,{0,1,0},quarter,0);
     head3(5000.01);
     const Q q{std::cos(quarter*.5),0,std::sin(quarter*.5),0};
     const Q expected=unit(mul(start,q)),wrong=unit(mul(q,start));
     if(std::abs(std::abs(expected.w*applied.rotation.w+expected.x*applied.rotation.x+expected.y*applied.rotation.y+expected.z*applied.rotation.z)-1)>1e-9)return 374;
     if(std::abs(std::abs(wrong.w*applied.rotation.w+wrong.x*applied.rotation.x+wrong.y*applied.rotation.y+wrong.z*applied.rotation.z)-1)<1e-3)return 375;
     if(!closeTo(seen(head),headSeen))return 376;
     if(closeTo(seen(hand),handSeen,1e-3))return 377; // the rest of the space did turn
     const V handSeen2=seen(hand);
     turn(2,4,{0,0,1},.7,0); // device 3 + 1
     head3(5000.02);
     if(!closeTo(seen(hand),handSeen2) || closeTo(seen(head),headSeen,1e-3))return 378; // the device pivot stays, the head moves
   }
   // (b) Easing on the driver's clock: smoothstep at start, half, end; instant; a repeated pose does not step; a new epoch restarts from 0.
   {
     fresh(5100);
     const double total=1.2;
     turn(10,0,{0,1,0},total,2);
     head3(5100);
     if(turnApplied!=0 || std::abs(angleOf(applied.rotation))>1e-9)return 379;
     runTo(5101);
     if(std::abs(turnApplied-total*.5)>1e-6 || std::abs(angleOf(applied.rotation)-total*.5)>1e-5)return 380;
     const Transform before=applied;
     head3(5101);poseOf(3,0,1,1);
     if(mul(before.rotation,inverse(applied.rotation)).w<1-1e-12 || !closeTo(before.translation,applied.translation,1e-12))return 381;
     runTo(5101.5);
     const double p=.75,w=total*p*p*(3-2*p);
     if(std::abs(turnApplied-w)>1e-6 || std::abs(angleOf(applied.rotation)-w)>1e-5)return 382;
     runTo(5110);
     if(std::abs(angleOf(applied.rotation)-total)>1e-5 || local.turnAckEpoch!=10 || std::abs(local.turnAckAngle-total)>1e-5)return 383;
     turn(11,0,{0,1,0},-.4,0); // instant, all at once
     head3(5110.001);
     if(std::abs(angleOf(applied.rotation)-(total-.4))>1e-5 || std::abs(turnApplied+.4)>1e-6)return 384;
     turn(12,0,{0,1,0},.6,3); // a new epoch starts at 0 on its own start time
     head3(5200);
     if(turnApplied!=0)return 385;
     runTo(5201.5);
     if(std::abs(turnApplied-.3)>1e-6 || std::abs(angleOf(applied.rotation)-(total-.4+.3))>1e-5)return 386;
     // the roll's turn rate goes to SteamVR for the pose prediction: angle * 6 p (1-p) / seconds about the axis
     auto q=base;process(0,q);
     fresh(5300);
     turn(13,0,{0,1,0},total,2);
     head3(5300);runTo(5300.95);
     at(5301);auto mid=base;process(0,mid);
     if(std::abs(mid.vecAngularVelocity[1]-total*6*.25/2)>1e-6 || std::abs(mid.vecAngularVelocity[0])>1e-9)return 387;
   }
   // (c) Epoch 0, command 0, a hold command and a dead app: no step, and nothing is applied later when the state allows it again.
   {
     fresh(5400);
     turn(0,0,{0,1,0},1,0);head3(5400.01);
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnEpochSeen!=0)return 388;
     turn(20,0,{0,1,0},1,0);
     local.command=0;head3(5400.02);
     if(turnEpochSeen!=20 || turnApplied!=0 || !turnEnded)return 389; // over: nothing applied, and the ack says so
     local.command=2;head3(5400.03);
     if(std::abs(angleOf(applied.rotation))>1e-9)return 390;
     turn(21,0,{0,1,0},1,0);
     local.command=16+5;head3(5400.04); // a hold of device 5
     local.command=2;head3(5400.05);
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnEpochSeen!=21)return 391;
     turn(22,0,{0,1,0},1,0);
     local.heartbeat=GetTickCount()-5000;
     {auto q=base;flightTestTime=5400.06;process(0,q);}
     local.heartbeat=GetTickCount();head3(5400.07);
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnEpochSeen!=22)return 392;
     turn(23,0,{0,1,0},1,0);head3(5400.08); // and the next one runs again
     if(std::abs(angleOf(applied.rotation)-1)>1e-5)return 393;
   }
   // (d) A pivot with no (or an old) pose: no step, no fallback to the headset; it goes on when the pivot is back.
   {
     fresh(5500);
     rawPositionTimes[6]=0;
     turn(30,7,{0,1,0},1,0); // device 6 never posed
     head3(5500.01);
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnApplied!=0 || local.turnAckEpoch!=30)return 394;
     poseOf(6,1,1,1);
     if(std::abs(angleOf(applied.rotation)-1)>1e-5 || !closeTo(seen({1,1,1}),{1,1,1}))return 395;
     fresh(5510);
     rawPositionTimes[3]=GetTickCount()-1000;
     turn(31,4,{0,1,0},1,0);
     head3(5510.01);
     if(std::abs(angleOf(applied.rotation))>1e-9)return 396;
     poseOf(3,0,1,1);
     if(std::abs(angleOf(applied.rotation)-1)>1e-5)return 397;
     fresh(5520);
     headTime=GetTickCount()-1000;
     turn(32,0,{0,1,0},1,0);
     poseOf(5,-1,1,2); // not a headset pose: headTime stays old
     if(std::abs(angleOf(applied.rotation))>1e-9)return 398;
     head3(5520.01);
     if(std::abs(angleOf(applied.rotation)-1)>1e-5)return 399;
     fresh(5530);
     turn(33,200,{0,1,0},1,0); // an index that does not exist
     head3(5530.01);poseOf(5,-1,1,2);
     if(std::abs(angleOf(applied.rotation))>1e-9)return 400;
   }
   // (e) An odd sequence, a NaN field and a zero axis are ignored (the valid block after them still runs).
   {
     fresh(5600);
     turn(40,0,{0,1,0},1,0);
     local.turnSequence=local.turnSequence|1; // the app is in the middle of a write
     head3(5600.01);
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnEpochSeen!=0)return 401;
     turn(41,0,{0,1,0},std::nanf(""),0);head3(5600.02);
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnEpochSeen!=0)return 402;
     turn(42,0,{0,1,0},1,std::numeric_limits<float>::infinity());head3(5600.03);
     if(std::abs(angleOf(applied.rotation))>1e-9)return 403;
     turn(43,0,{0,0,0},1,0);head3(5600.04);
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnEpochSeen!=0)return 404;
     turn(44,0,{0,3,0},1,0);head3(5600.05); // an axis of any length counts as its direction
     if(std::abs(angleOf(applied.rotation)-1)>1e-5)return 405;
   }
   // (f) With a glide (velocity and spin unchanged, the spin pivot's seen point kept), with stepFlight (flightTotal unchanged) and with the carry.
   {
     fresh(5700);
     local.command=-1;glideVelocity={1,0,0};angularVelocity={0,.5,0};gravitySpeed=0;rotationPivot={1,2,3};previousPivot={-1,0,2};glideTime=5700;
     applied.translation={.2,.1,-.3};
     const V pivotSeen=seen(rotationPivot),previousSeen=seen(previousPivot);
     turn(50,4,{1,0,0},.8,0);
     poseOf(2,0,0,0);
     if(std::abs(angleOf(applied.rotation)-.8)>1e-5)return 406;
     if(glideVelocity.x!=1 || glideVelocity.y!=0 || angularVelocity.y!=.5 || angularVelocity.x!=0)return 407;
     if(!closeTo(seen(rotationPivot),pivotSeen) || !closeTo(seen(previousPivot),previousSeen))return 408;
     if(closeTo(rotationPivot,{1,2,3},1e-3))return 409; // the raw point itself moved
     // stepFlight: 1 m/s along x, the roll leaves its distance alone
     fresh(5800);
     {
       LONG seq=local.flightSequence&~1;
       local.flightSequence=seq+1;
       local.flight[0]=1;local.flight[1]=0;local.flight[2]=0;local.flight[3]=0;local.flight[4]=1;local.flight[5]=0;local.flight[6]=0;
       local.flightPivot=0;local.flightFloorOn=0;local.flightEpoch=60;local.flightTargetSpeed=0;local.flightDecay=0;local.flightTurnDecay=0;local.flightFall=0;local.flightGravity=0;
       local.flightStamp=static_cast<LONG>(GetTickCount());
       local.flightSequence=seq+2;
     }
     auto flightPose=[&](double t){at(t);local.flightStamp=static_cast<LONG>(GetTickCount());head3(t);};
     flightPose(5800.1);flightPose(5800.2);
     if(std::abs(flightTotal.x-.1)>1e-6)return 410;
     turn(61,0,{0,1,0},1.1,0);
     flightPose(5800.3);
     if(std::abs(flightTotal.x-.2)>1e-6 || std::abs(flightTotal.y)>1e-9 || std::abs(flightTotal.z)>1e-9 || std::abs(angleOf(applied.rotation)-1.1)>1e-5)return 411;
     // the carry: a captured glide goes on braking in the seen frame
     fresh(5900);
     local.command=-1;glideVelocity={2,0,0};angularVelocity={0,.5,0};gravitySpeed=0;rotationPivot={2,1,3};glideTime=5900;
     {
       LONG seq=local.flightSequence&~1;
       local.flightSequence=seq+1;
       local.flight[0]=0;local.flight[1]=0;local.flight[2]=0;local.flight[3]=0;local.flight[4]=1;local.flight[5]=0;local.flight[6]=0;
       local.flightPivot=0;local.flightFloorOn=0;local.flightEpoch=70;local.flightTargetSpeed=0;local.flightDecay=0;local.flightTurnDecay=0;local.flightFall=0;local.flightGravity=0;
       local.handoverAcceleration=8;local.handoverTurnAcceleration=3;local.handoverMaxSeconds=0;
       local.flightStamp=static_cast<LONG>(GetTickCount());
       local.flightSequence=seq+2;
     }
     head3(5900.0111);head3(5900.0222);
     if(!carryActive || local.carryEpoch!=70)return 412;
     const V carryVelocity=carryParts[0].velocity;const double carrySeconds=carryParts[0].seconds,spinSeconds=carrySpinSeconds;
     turn(71,0,{1,0,0},.9,0);
     head3(5900.0333);
     if(!carryActive || !closeTo(carryParts[0].velocity,carryVelocity,1e-12) || carryParts[0].seconds!=carrySeconds || carrySpinSeconds!=spinSeconds || std::abs(turnApplied-.9)>1e-6 || local.turnAckEpoch!=71)return 413; // (the carry's own spin turns the offset too, so only the roll's share is checked)
     local.handoverAcceleration=local.handoverTurnAcceleration=local.handoverMaxSeconds=0;
     local.flightSequence=0;local.flightStamp=0;
   }
   // (g) The ack is written inside the poseSequence pair with the offset, on a headset pose only.
   {
     fresh(6000);
     const LONG sequence=local.poseSequence;
     turn(80,4,{0,1,0},.6,0);
     poseOf(2,0,0,0); // another device's pose: it does turn, but nothing is published
     if(local.turnAckEpoch==80 || local.poseSequence!=sequence)return 414;
     head3(6000.01);
     if((local.poseSequence&1) || local.poseSequence!=sequence+2 || local.turnAckEpoch!=80 || std::abs(local.turnAckAngle-.6)>1e-5)return 415;
     const double angle=2*std::atan2(local.poseOffset[4],local.poseOffset[6]);
     if(std::abs(angle-.6)>1e-5)return 416; // the ack and the offset it belongs to agree
     turn(0,0,{0,1,0},0,0);head3(6000.02);
     if(local.turnAckEpoch!=0 || local.turnAckAngle!=0)return 417;
   }
   // (g2) The ack is written before the closing poseSequence increment: a hook sees it while the sequence is still odd.
   {
     fresh(6050);
     turn(81,4,{0,1,0},.6,0);
     pairSnapshot={};poseClosingHook=snapshotPair;
     head3(6050.01);
     poseClosingHook=nullptr;
     if(!pairSnapshot.taken || !pairSnapshot.odd)return 419;
     if(pairSnapshot.epoch!=81 || std::abs(pairSnapshot.angle-.6)>1e-5 || std::abs(2*std::atan2(pairSnapshot.offset4,pairSnapshot.offset6)-.6)>1e-5)return 420;
   }
   // (g3) A block that changes while it is read is not applied; the next pose applies the new one.
   {
     fresh(6060);
     turn(82,0,{0,1,0},1,0);
     turnReadHook=tearTurnBlock;
     head3(6060.01);
     turnReadHook=nullptr;
     if(std::abs(angleOf(applied.rotation))>1e-9 || turnEpochSeen==82)return 421;
     head3(6060.02);
     if(std::abs(angleOf(applied.rotation)-2)>1e-5 || turnEpochSeen!=82)return 422;
   }
   // (c2) Cmd / hold / dead app on a roll that is already easing: it ends there, nothing more lands later, the ack keeps the angle really applied.
   for(int kind=0;kind<3;++kind){
     const double t0=6500+kind*10;
     fresh(t0);
     turn(100+kind,0,{0,1,0},1,1);
     head3(t0);runTo(t0+.5);
     const double midway=turnApplied;
     if(midway<.4 || midway>.6)return 423;
     if(kind==0){local.command=0;head3(t0+.55);}
     else if(kind==1){local.command=16+5;head3(t0+.55);}
     else{local.heartbeat=GetTickCount()-5000;auto q=base;flightTestTime=t0+.55;process(0,q);}
     local.command=2;local.heartbeat=GetTickCount();
     const double held=angleOf(applied.rotation);
     runTo(t0+2);
     if(!turnEnded || std::abs(turnApplied-midway)>1e-9 || std::abs(angleOf(applied.rotation)-held)>1e-9 || std::abs(local.turnAckAngle-midway)>1e-5 || local.turnAckEpoch!=100+kind)return 424+kind;
   }
   // (c3) A block that lands while process() holds the command 0 it read at its start, with the command already 2 when the block is read: it runs (the first roll after a Reset).
   {
     fresh(6550);
     local.command=0;
     turn(105,0,{0,1,0},.9,0);
     turnReadHook=raiseCommand; // the app's two writes land while process() runs: it read command 0 at its start
     head3(6550.01);
     turnReadHook=nullptr;
     if(std::abs(angleOf(applied.rotation)-.9)>1e-5 || std::abs(local.turnAckAngle-.9)>1e-5)return 427;
   }
   // (d2) A pivot gone mid-easing: the roll waits (no jump when the pivot is back), and the 300 ms age limit for both pivots.
   {
     fresh(6600);
     turn(110,4,{0,1,0},1,1);
     head3(6600);runTo(6600.4);
     const double before=turnApplied;
     rawPositionTimes[3]=GetTickCount()-1000;
     runTo(6600.9);
     if(turnApplied!=before)return 428;
     poseOf(3,0,1,1);head3(6600.95);
     if(turnApplied<=before || turnApplied>.7)return 429; // old code: the whole missed share (about .99) at once
     runTo(6602);
     if(std::abs(turnApplied-1)>1e-6)return 430; // it still ends at the full angle
     fresh(6610);rawPositionTimes[3]=GetTickCount()-280;turn(111,4,{0,1,0},1,0);head3(6610.01);
     if(std::abs(angleOf(applied.rotation)-1)>1e-5)return 431;
     fresh(6620);rawPositionTimes[3]=GetTickCount()-320;turn(112,4,{0,1,0},1,0);head3(6620.01);
     if(std::abs(angleOf(applied.rotation))>1e-9)return 432;
     fresh(6630);headTime=GetTickCount()-280;turn(113,0,{0,1,0},1,0);poseOf(5,-1,1,2);
     if(std::abs(angleOf(applied.rotation)-1)>1e-5)return 433;
     fresh(6640);headTime=GetTickCount()-320;turn(114,0,{0,1,0},1,0);poseOf(5,-1,1,2);
     if(std::abs(angleOf(applied.rotation))>1e-9)return 434;
   }
   // (i) Pose prediction: the roll's turn about a device pivot, tilted offset, for the headset and another device (a streamed headset gets none and wears the latched offset).
   {
     fresh(6700);
     {const double h=.25;applied.rotation=unit(Q{std::cos(h),std::sin(h)*.6,std::sin(h)*.8,0});}
     applied.translation={.3,-.2,.1};
     const double total=1.2,seconds=2;
     turn(120,4,{0,0,1},total,seconds);
     head3(6700);runTo(6700.95);
     auto spy=[&](unsigned device,double x,double y,double z){
       at(6701+device*.004); // each device's pose steps the roll a little further
       auto q=base;q.vecPosition[0]=x;q.vecPosition[1]=y;q.vecPosition[2]=z;process(device,q);
       const double p=turnClock/seconds,rate=total*6*p*(1-p)/seconds;
       const V spin=scaled(rotate(applied.rotation,{0,0,1}),rate);
       const V pivot{0,1,1};
       const V expected=cross(spin,rotate(applied.rotation,V{x,y,z}-pivot));
       return std::make_tuple(q,expected,spin);
     };
     for(int device : {0,5}){
       auto [q,expected,spin]=spy(device,device==0 ? 2 : -1,1,device==0 ? 3 : 2);
       if(std::abs(spin.x)+std::abs(spin.y)+std::abs(spin.z)<.1 || std::abs(expected.x)+std::abs(expected.y)+std::abs(expected.z)<.1)return 435;
       const V linearInDevice=rotate(inverse(unit(q.qWorldFromDriverRotation)),expected); // a device's vectors are in its driver frame, which wears the offset's rotation
       if(!closeTo({q.vecVelocity[0],q.vecVelocity[1],q.vecVelocity[2]},linearInDevice,1e-5))return 436;
       const V inDevice=rotate(inverse(unit(mul(q.qWorldFromDriverRotation,q.qRotation))),spin); // the spin in the device's own frame
       if(!closeTo({q.vecAngularVelocity[0],q.vecAngularVelocity[1],q.vecAngularVelocity[2]},inDevice,1e-5))return 437;
     }
     // streamed headset: no velocity terms, the others wear the offset of the last headset update, a re-send carries the rolled offset
     fresh(6800);
     resetPoseSync();local.requiresDisplayCorrection=1;
     ResendBatch batch;
     auto headUp=[&](double t){at(t);auto q=base;process(0,q,false,nullptr,&batch);return q;};
     turn(121,4,{0,1,0},total,seconds);
     headUp(6800);
     {for(double t=6800.05;t<6801.001;t+=.05){poseOf(3,0,1,1);headUp(t);}}
     const Transform before=latched;
     if(!latchValid || std::abs(before.translation.x)+std::abs(before.translation.y)+std::abs(before.translation.z)<1e-3)return 438;
     at(6801.02);
     auto tracker=base;process(5,tracker);
     if(!closeTo(readVec(tracker.vecWorldFromDriverTranslation),before.translation,1e-9) || closeTo(applied.translation,before.translation,1e-6))return 439;
     if(tracker.vecVelocity[0]!=0 || tracker.vecVelocity[1]!=0 || tracker.vecVelocity[2]!=0 || tracker.vecAngularVelocity[0]!=0 || tracker.vecAngularVelocity[1]!=0 || tracker.vecAngularVelocity[2]!=0)return 440;
     auto h=headUp(6801.05);
     if(h.vecVelocity[0]!=0 || h.vecVelocity[1]!=0 || h.vecVelocity[2]!=0 || h.vecAngularVelocity[0]!=0 || h.vecAngularVelocity[1]!=0 || h.vecAngularVelocity[2]!=0)return 441;
     const ResendEntry* sent=nullptr;for(int i=0;i<batch.count;++i)if(batch.entries[i].index==5)sent=&batch.entries[i];
     if(!sent || !closeTo(readVec(sent->pose.vecWorldFromDriverTranslation),latched.translation,1e-9) || closeTo(latched.translation,before.translation,1e-6))return 442;
     local.requiresDisplayCorrection=0;resetPoseSync();
   }
   // (h) The channel before the turn block is unchanged: a block of zeros (an older app) does nothing and the pose offset is the plain one.
   {
     fresh(6100);
     local.turnSequence=0;local.turnEpoch=0;local.turnAngle=0;local.turnSeconds=0;
     applied.translation={.5,0,0};
     head3(6100.01);
     if(std::abs(local.poseOffset[0]-.5)>1e-6 || local.poseOffset[6]!=1 || turnEpochSeen!=0)return 418;
   }
   // (j) A fixed raw point as the pivot (turnPivot 65, turnPoint; turn version 2): no pose is needed, the point's seen position stays, bad points apply nothing.
   {
     const V point{1.5,.25,-2.5},axis{.6,.8,0};
     const double total=1.1,seconds=2;
     const Q start=unit(Q{std::cos(.15),std::sin(.15)*.6,std::sin(.15)*.8,0});
     auto turned=[&](double a){const double s=std::sin(a*.5);return unit(mul(start,Q{std::cos(a*.5),axis.x*s,axis.y*s,axis.z*s}));};
     auto gap=[&](Q a,Q b){const Q d=mul(inverse(unit(a)),unit(b));return 2*std::atan2(std::sqrt(d.x*d.x+d.y*d.y+d.z*d.z),std::abs(d.w));};
     auto begin=[&](double t){fresh(t);applied.rotation=start;applied.translation={.3,-.2,.1};};
     // eased, with a stale headset pose (a headset-pivot roll would wait for it): it runs on any device's pose
     begin(7000);
     const V pointSeen=seen(point),headSeen=seen({2,1,3});
     turn(200,65,axis,total,seconds,point);
     headTime=GetTickCount()-1000;
     at(7000);poseOf(5,-1,1,2);
     if(turnApplied!=0 || turnEpochSeen!=200)return 443;
     for(int i=1;i<=45;++i){
       at(7000+i*.05);poseOf(5,-1,1,2);
       if(!closeTo(seen(point),pointSeen,1e-5))return 444;
       if(i==20 && (std::abs(turnApplied-total*.5)>1e-6 || turnRate<=0 || !closeTo(turnPivotNow,point,1e-12) || gap(turned(total*.5),applied.rotation)>1e-5))return 445;
     }
     if(gap(turned(total),applied.rotation)>1e-6 || std::abs(turnApplied-total)>1e-6)return 446;
     if(closeTo(seen({2,1,3}),headSeen,1e-3))return 447; // the rest of the space did turn
     if(local.turnAckEpoch==200)return 448; // no headset pose yet: nothing published
     head3(7002.3);
     if(local.turnAckEpoch!=200 || std::abs(local.turnAckAngle-total)>1e-5)return 449;
     // instant
     begin(7010);
     turn(201,65,axis,.8,0,point);
     headTime=GetTickCount()-1000;
     at(7010.01);poseOf(5,-1,1,2);
     if(!closeTo(seen(point),pointSeen,1e-5) || gap(turned(.8),applied.rotation)>1e-6 || std::abs(turnApplied-.8)>1e-6)return 450;
     head3(7010.02);
     if(local.turnAckEpoch!=201 || std::abs(local.turnAckAngle-.8)>1e-5)return 451;
     // a point that is not finite or too far applies nothing (and no epoch is taken); the limit itself is allowed; another pivot ignores the point
     const V bad[]={{std::nan(""),0,0},{0,std::numeric_limits<double>::infinity(),0},{100001,0,0},{0,-100001,0},{0,0,1e30}};
     for(int k=0;k<5;++k){
       begin(7020+k);
       turn(210+k,65,axis,1,0,bad[k]);
       head3(7020.01+k);poseOf(5,-1,1,2);
       if(gap(start,applied.rotation)>1e-9 || turnEpochSeen!=0 || local.turnAckEpoch!=0)return 452;
       turn(220+k,65,axis,1,0,point); // the valid block after it runs
       head3(7020.02+k);
       if(gap(turned(1),applied.rotation)>1e-6)return 453;
     }
     begin(7030);
     turn(230,65,axis,1,0,{100000,0,-100000});
     head3(7030.01);
     if(gap(turned(1),applied.rotation)>1e-6 || turnEpochSeen!=230)return 454;
     begin(7031);
     turn(231,0,axis,1,0,{std::nan(""),1e9,0});
     const V headSeen2=seen({2,1,3});
     head3(7031.01);
     if(gap(turned(1),applied.rotation)>1e-6 || !closeTo(seen({2,1,3}),headSeen2,1e-5))return 455;
     // pivots 0 and 1..64 do not look at the point; a headset pivot with a stale headset still waits
     begin(7032);
     const V handSeen=seen({0,1,1});
     turn(232,4,axis,1,0,point);
     poseOf(5,-1,1,2);
     if(gap(turned(1),applied.rotation)>1e-6 || !closeTo(seen({0,1,1}),handSeen,1e-5) || closeTo(seen(point),pointSeen,1e-3))return 456;
     begin(7033);
     poseOf(63,.5,1,.5);
     const V deviceSeen=seen({.5,1,.5});
     turn(233,64,axis,1,0,point);
     poseOf(5,-1,1,2);
     if(gap(turned(1),applied.rotation)>1e-6 || !closeTo(seen({.5,1,.5}),deviceSeen,1e-5))return 457;
     begin(7034);
     turn(234,0,axis,1,0,point);
     headTime=GetTickCount()-1000;
     poseOf(5,-1,1,2);
     if(gap(start,applied.rotation)>1e-9 || turnApplied!=0)return 458;
     // pivot 67 and beyond apply nothing (the epoch is seen, nothing lands)
     {
       const LONG others[]={67,100,-1,2147483647}; // 66 is SET since turn version 4 (section (m) below)
       for(int k=0;k<4;++k){
         begin(7040+k);
         turn(240+k,others[k],axis,1,0,point);
         head3(7040.01+k);poseOf(5,-1,1,2);poseOf(3,0,1,1);
         if(gap(start,applied.rotation)>1e-9 || turnApplied!=0 || local.turnAckEpoch!=240+k)return 459;
       }
     }
     // cmd 0, a hold and a dead app end a point roll that is easing, like every roll
     for(int kind=0;kind<3;++kind){
       const double t0=7100+kind*10;
       begin(t0);
       turn(250+kind,65,axis,1,1,point);
       head3(t0);runTo(t0+.5);
       const double midway=turnApplied;
       if(midway<.4 || midway>.6)return 460;
       if(kind==0){local.command=0;head3(t0+.55);}
       else if(kind==1){local.command=16+5;head3(t0+.55);}
       else{local.heartbeat=GetTickCount()-5000;auto q=base;flightTestTime=t0+.55;process(0,q);}
       local.command=2;local.heartbeat=GetTickCount();
       const Q held=applied.rotation;
       runTo(t0+2);
       if(!turnEnded || std::abs(turnApplied-midway)>1e-9 || gap(held,applied.rotation)>1e-9 || std::abs(local.turnAckAngle-midway)>1e-5 || local.turnAckEpoch!=250+kind)return 461+kind;
     }
     // epoch 0 clears the block's state
     begin(7200);
     turn(260,65,axis,1,0,point);head3(7200.01);
     turn(0,65,axis,0,0,point);head3(7200.02);
     if(turnEpochSeen!=0 || local.turnAckEpoch!=0 || local.turnAckAngle!=0)return 464;
     // (k) turn version 3: the same epoch with another turnAngle / turnSeconds is a JOIN (new totals); the motion carries on from the angle and speed it has
     {
       const double PIK=std::acos(-1.0);(void)PIK;
       auto smooth=[](double u){u=(std::max)(0.0,(std::min)(1.0,u));return u*u*(3-2*u);};
       // a single roll is the plain smoothstep, as before
       begin(8000);
       turn(300,65,axis,1.2,2,point);head3(8000);
       for(int i=1;i<=50;++i){
         at(8000+i*.05);poseOf(5,-1,1,2);
         if(std::abs(turnApplied-1.2*smooth(i*.05/2))>1e-6)return 707;
       }
       if(std::abs(turnApplied-1.2)>1e-6 || turnRate!=0)return 708;
       // a join in the middle: angle and speed go on, no standstill, ends exactly at the total on the total time, the point stays
       {
         begin(8100);
         const V pointSeen=seen(point);
         turn(301,65,axis,1,2,point);head3(8100);
         double last=0,lastRate=0;
         for(int i=1;i<=20;++i){at(8100+i*.05);poseOf(5,-1,1,2);last=turnApplied;lastRate=turnRate;}
         if(std::abs(last-.5)>1e-6 || std::abs(lastRate-.75)>1e-6)return 709;
         turn(301,65,axis,2,4,point); // total 2 rad, total 4 s (2 s more)
         for(int i=21;i<=79;++i){
           at(8100+i*.05);poseOf(5,-1,1,2);
           const double speed=(turnApplied-last)/.05;
           if(i==21 && (std::abs(turnApplied-(last+lastRate*.05))>2e-3 || turnRate<.5))return 710; // the speed goes on
           if(i<=70 && (turnRate<.1 || speed<.1))return 711; // no standstill, also not at the old end (t = 2 s)
           if(std::abs(.5*(turnRate+lastRate)-speed)>5e-3)return 712; // the rate predicts the step
           if(!closeTo(seen(point),pointSeen,1e-5))return 713;
           last=turnApplied;lastRate=turnRate;
         }
         if(turnApplied>=2 || turnEnded)return 714;
         at(8104);poseOf(5,-1,1,2);
         if(std::abs(turnApplied-2)>1e-6 || gap(turned(2),applied.rotation)>1e-6 || turnRate!=0)return 715;
         head3(8104.05);
         if(local.turnAckEpoch!=301 || std::abs(local.turnAckAngle-2)>1e-5)return 716;
       }
       // a join near the end, and one after the finish (it starts softly from rest and gets its full added time)
       {
         begin(8200);
         turn(302,65,axis,1,2,point);head3(8200);
         for(int i=1;i<=38;++i){at(8200+i*.05);poseOf(5,-1,1,2);}
         const double nearEnd=turnApplied;
         turn(302,65,axis,2,4,point);
         at(8201.95);poseOf(5,-1,1,2);
         if(turnApplied<nearEnd || turnApplied-nearEnd>.02 || turnRate<=0)return 717;
         for(int i=40;i<=79;++i){at(8200+i*.05);poseOf(5,-1,1,2);}
         at(8204);poseOf(5,-1,1,2);
         if(std::abs(turnApplied-2)>1e-6)return 718;
         begin(8300);
         turn(303,65,axis,1,2,point);head3(8300);
         for(int i=1;i<=60;++i){at(8300+i*.05);poseOf(5,-1,1,2);}
         if(std::abs(turnApplied-1)>1e-9)return 719; // finished at t = 2, the clock stays capped
         turn(303,65,axis,2,4,point); // joined at t = 3: two more seconds
         at(8303.05);poseOf(5,-1,1,2);
         if(turnApplied-1<=0 || turnApplied-1>.01 || turnRate<=0)return 720; // soft start from rest
         for(int i=62;i<=96;++i){at(8300+i*.05);poseOf(5,-1,1,2);}
         if(turnApplied>=2-1e-3 || turnApplied<1.9)return 721;
         for(int i=97;i<=101;++i){at(8300+i*.05);poseOf(5,-1,1,2);}
         if(std::abs(turnApplied-2)>1e-6)return 722;
       }
       // two joins between two poses = only the last is seen, and the result is the same as a single join to it
       {
         double two[3]={},one[3]={};
         for(int run=0;run<2;++run){
           begin(8400);
           turn(304,65,axis,1,2,point);head3(8400);
           for(int i=1;i<=10;++i){at(8400+i*.05);poseOf(5,-1,1,2);}
           if(run==0)turn(304,65,axis,2,4,point);
           turn(304,65,axis,3,6,point);
           double* out=run==0?two:one;
           at(8400.55);poseOf(5,-1,1,2);out[0]=turnApplied;
           for(int i=12;i<=40;++i){at(8400+i*.05);poseOf(5,-1,1,2);}
           out[1]=turnApplied;
           for(int i=41;i<=120;++i){at(8400+i*.05);poseOf(5,-1,1,2);}
           out[2]=turnApplied;
         }
         if(std::abs(two[0]-one[0])>1e-12 || std::abs(two[1]-one[1])>1e-12 || std::abs(two[2]-3)>1e-6 || std::abs(one[2]-3)>1e-6)return 723;
       }
       // an opposite join: the motion slows, comes back, and ends at the sum
       {
         begin(8500);
         turn(305,65,axis,1,2,point);head3(8500);
         double top=0;
         for(int i=1;i<=20;++i){at(8500+i*.05);poseOf(5,-1,1,2);}
         turn(305,65,axis,-.5,4,point);
         for(int i=21;i<=90;++i){at(8500+i*.05);poseOf(5,-1,1,2);top=(std::max)(top,turnApplied);}
         if(top<=.5+1e-3 || top>1.2 || std::abs(turnApplied+.5)>1e-6 || gap(turned(-.5),applied.rotation)>1e-6)return 724;
       }
       // a join while the pivot is gone: nothing moves, the join is kept, the roll goes on when the pivot is back
       {
         begin(8600);
         turn(306,0,axis,1,2,point);head3(8600);
         for(int i=1;i<=20;++i)head3(8600+i*.05);
         const double mid=turnApplied;
         headTime=GetTickCount()-1000;
         turn(306,0,axis,2,4,point);
         at(8601.05);poseOf(5,-1,1,2);
         if(turnApplied!=mid || turnGoal!=2 || turnEnd!=4 || turnFrom!=mid || std::abs(turnSpeed-.75)>1e-6)return 725;
         for(int i=22;i<=26;++i){at(8600+i*.05);poseOf(5,-1,1,2);}
         if(turnApplied!=mid)return 726;
         for(int i=27;i<=130;++i)head3(8600+i*.05);
         if(std::abs(turnApplied-2)>1e-6)return 727;
       }
       // a join on an ended epoch applies nothing
       {
         begin(8700);
         turn(307,65,axis,1,2,point);head3(8700);
         for(int i=1;i<=20;++i)head3(8700+i*.05);
         const double mid=turnApplied;
         local.command=0;head3(8701.05);
         if(!turnEnded)return 728;
         local.command=2;
         turn(307,65,axis,2,4,point);
         for(int i=22;i<=100;++i)head3(8700+i*.05);
         if(turnApplied!=mid || !turnEnded || std::abs(local.turnAckAngle-mid)>1e-5)return 729;
       }
       // a torn block at a join is not taken; the next read is
       {
         begin(8800);
         turn(308,65,axis,1,2,point);head3(8800);
         for(int i=1;i<=20;++i)head3(8800+i*.05);
         const double mid=turnApplied;
         turn(308,65,axis,3,6,point);
         turnReadHook=tearTurnBlock; // the app lands another block (angle 2) while the driver reads
         head3(8801.05);
         if(turnApplied!=mid || turnGoal!=1 || turnEnd!=2)return 730;
         head3(8801.1);
         if(turnGoal!=2 || turnEnd!=6 || turnApplied<=mid)return 731;
       }
     }
     // (m) turn version 4, SET (turnPivot 66): the offset becomes the turn about the raw point from the IDENTITY, in the first pose that may run it, with all motion cleared
     {
       auto qOf=[&](double a){const double sn=std::sin(a*.5);return unit(Q{std::cos(a*.5),axis.x*sn,axis.y*sn,axis.z*sn});};
       auto exact=[&](double a){const Q q=qOf(a);return gap(q,applied.rotation)<1e-6 && closeTo(applied.translation,point-rotate(q,point),1e-6);};
       auto flightUpdate=[&](V velocity,double spin,LONG epoch){
         LONG seq=local.flightSequence&~1;
         local.flightSequence=seq+1;
         local.flight[0]=float(velocity.x);local.flight[1]=float(velocity.y);local.flight[2]=float(velocity.z);
         local.flight[3]=0;local.flight[4]=1;local.flight[5]=0;local.flight[6]=float(spin);
         local.flightPivot=0;local.flightStamp=static_cast<LONG>(GetTickCount());
         local.flightFloorOn=0;local.flightFloorLimit=0;local.flightFloorAxis[0]=local.flightFloorAxis[1]=local.flightFloorAxis[2]=0;
         local.flightEpoch=epoch;local.flightTargetSpeed=0;local.flightDecay=0;local.flightTurnDecay=0;local.flightFall=0;local.flightGravity=0;
         local.handoverAcceleration=local.handoverTurnAcceleration=local.handoverMaxSeconds=0;
         local.flightSequence=seq+2;
       };
       auto still=[&](Transform before){return gap(before.rotation,applied.rotation)<1e-12 && closeTo(before.translation,applied.translation,1e-12);};
       // from the identity: exact in the very pose that sees it (a pose of any device), ack epoch and angle, nothing turns on, turnSeconds is ignored
       fresh(9000);
       turn(400,66,axis,.8,5,point);
       poseOf(5,-1,1,2);
       if(!exact(.8) || std::abs(turnApplied-.8)>1e-6 || turnRate!=0 || turnEpochSeen!=400 || turnEnded)return 740;
       head3(9000.05);
       if(local.turnAckEpoch!=400 || std::abs(local.turnAckAngle-.8)>1e-5 || std::abs(local.poseOffset[0]-(point-rotate(qOf(.8),point)).x)>1e-5)return 741;
       const Transform setOnce=applied;
       for(int i=2;i<=40;++i)head3(9000+i*.05);
       if(!still(setOnce) || !exact(.8) || turnRate!=0)return 742;
       // from a tilted, moved offset: the old offset is dropped, not composed with
       begin(9010);
       turn(401,66,axis,.8,0,point);
       head3(9010.01);
       if(!exact(.8) || gap(unit(mul(start,qOf(.8))),applied.rotation)<1e-3)return 743;
       // the same epoch again with another angle or seconds does nothing (no join); a SET epoch seen again after epoch 0 acts again
       turn(401,66,axis,1.5,3,point);
       head3(9010.05);head3(9010.1);
       if(!exact(.8) || std::abs(turnApplied-.8)>1e-6 || local.turnAckEpoch!=401 || std::abs(local.turnAckAngle-.8)>1e-5)return 744;
       turn(0,66,axis,0,0,point);head3(9010.15);
       if(turnEpochSeen!=0 || local.turnAckEpoch!=0)return 745;
       turn(401,66,axis,-1.1,0,point);head3(9010.2);
       if(!exact(-1.1) || local.turnAckEpoch!=401 || std::abs(local.turnAckAngle+1.1)>1e-5)return 746;
       // a roll after it adds on (headset pivot, the head's seen point stays)
       {
         const V headBefore=seen({2,1,3});
         turn(402,0,{0,1,0},.5,0);
         head3(9010.25);
         const Q q=unit(mul(qOf(-1.1),Q{std::cos(.25),0,std::sin(.25),0}));
         if(gap(q,applied.rotation)>1e-6 || !closeTo(seen({2,1,3}),headBefore,1e-6) || std::abs(turnApplied-.5)>1e-9)return 747;
       }
       // a bad point (not finite, too far) is ignored: no epoch taken, nothing changes; the valid block after it runs
       {
         const V badPoints[]={{std::nan(""),0,0},{0,std::numeric_limits<double>::infinity(),0},{100001,0,0},{0,0,-1e30}};
         for(int k=0;k<4;++k){
           begin(9020+k);
           const Transform before=applied;
           turn(410+k,66,axis,1,0,badPoints[k]);
           head3(9020.01+k);poseOf(5,-1,1,2);
           if(!still(before) || turnEpochSeen!=0 || local.turnAckEpoch!=0)return 748;
           turn(420+k,66,axis,1,0,point);
           head3(9020.02+k);
           if(!exact(1))return 749;
         }
       }
       // during a glide (command -1 with spin and gravity speed): the pose that sees it has the new offset and nothing goes on
       {
         fresh(9100);
         local.command=-1;glideTaken=false;glideVelocity={2,0,0};angularVelocity={0,.5,0};gravitySpeed=-1;rotationPivot={2,1,3};glideTime=9100;
         head3(9100.05);
         if(closeTo(applied.translation,{0,0,0},1e-3))return 750; // the glide moves it
         turn(430,66,axis,.8,0,point);
         head3(9100.1);
         if(!exact(.8) || glideVelocity.x!=0 || angularVelocity.y!=0 || gravitySpeed!=0)return 751;
         const Transform held=applied;
         head3(9100.15);head3(9100.2);
         if(!still(held))return 752;
       }
       // during a flight: its way and fall are cleared, the old update is not read again, a new update starts it again
       {
         fresh(9200);
         flightUpdate({1,0,0},.5,40);
         head3(9200.05);head3(9200.1);
         if(!flightMoving || closeTo(applied.translation,{0,0,0},1e-3))return 753;
         turn(431,66,axis,.8,0,point);
         head3(9200.15);
         if(!exact(.8) || flightMoving || flightSpeed!=0 || flightSpin!=0 || flightTotal.x!=0 || flightTotal.y!=0 || flightTotal.z!=0 || local.flightOffset[0]!=0)return 754;
         const Transform held=applied;
         head3(9200.2);head3(9200.25);
         if(!still(held) || flightMoving)return 755;
         flightUpdate({1,0,0},0,41);
         head3(9200.3);head3(9200.35);
         if(!flightMoving || still(held))return 756;
       }
       // during a carry (Smooth Reset's hand-over): cleared, and the carry fields published as 0
       {
         fresh(9300);
         carryParts[0]={{1,0,0},2,{}};carryParts[1]={};carryActive=true;carryElapsed=0;carryLast=9300;carryEpochNow=77;
         head3(9300.05);head3(9300.1);
         if(!carryActive || closeTo(applied.translation,{0,0,0},1e-3))return 757;
         turn(432,66,axis,.8,0,point);
         head3(9300.15);
         if(!exact(.8) || carryActive || carryEpochNow!=0 || local.carryEpoch!=0 || local.carrySecondsLeft!=0)return 758;
         const Transform held=applied;
         head3(9300.2);head3(9300.25);
         if(!still(held))return 759;
       }
       // a hold: command 16 + device, and a held device moving its hand; the SET is not run (the epoch ends), the hold goes on and the ack keeps 0
       {
         fresh(9400);
         local.command=16+3;poseOf(3,0,1,1);head3(9400.05);poseOf(3,.1,1,1);
         const Transform held=applied;
         turn(433,66,axis,.8,0,point);
         poseOf(3,.2,1,1);head3(9400.1);
         if(!turnEnded || turnApplied!=0 || local.turnAckEpoch!=433 || local.turnAckAngle!=0 || gap(held.rotation,applied.rotation)>1e-12 || exact(.8))return 760;
         local.command=2;head3(9400.2);head3(9400.25);
         if(exact(.8) || !turnEnded)return 761; // later it does not run either
       }
       // command 0 and a dead app: nothing (command 0 also leaves the identity), and the epoch is over for good
       for(int kind=0;kind<2;++kind){
         begin(9500+kind*10);
         const double t=9500+kind*10;
         turn(440+kind,66,axis,.8,0,point);
         if(kind==0){local.command=0;head3(t+.05);}
         else{local.heartbeat=GetTickCount()-5000;auto q=base;flightTestTime=t+.05;process(0,q);}
         local.command=2;local.heartbeat=GetTickCount();
         const Transform held=applied;
         head3(t+.1);head3(t+.15);
         if(!turnEnded || turnApplied!=0 || exact(.8) || !still(held) || local.turnAckEpoch!=440+kind || local.turnAckAngle!=0)return 762+kind;
       }
       // pivot 0..65 and epoch 0 behave as before: a point roll still eases and a SET leaves no state behind for the next epoch
       begin(9600);
       turn(450,66,axis,.5,0,point);head3(9600.01);
       turn(451,65,axis,1,2,point);head3(9600.05);
       for(int i=2;i<=60;++i){at(9600+i*.05);poseOf(5,-1,1,2);}
       if(std::abs(turnApplied-1)>1e-6 || gap(unit(mul(qOf(.5),qOf(1))),applied.rotation)>1e-6)return 765;
     }
   }
   local.command=0;turn(0,0,{0,1,0},0,0);head3(6200);head3(6200.01);
   local.heartbeat=GetTickCount();
   flightClock=realFlightClock;
 }
 // Rubber Band (Channel band block): a spring in the driver pulls `applied` back to the anchor; the hold's release carries on; nothing glides while the band is on.
 {
   flightClock=flightTestClock;
   resetBand();
   static_assert(offsetof(Channel,bandSequence)==764 && offsetof(Channel,bandEpoch)==768 && offsetof(Channel,bandFlags)==772 && offsetof(Channel,bandOmega)==776 && offsetof(Channel,bandDamping)==780 && offsetof(Channel,bandGravity)==784 && offsetof(Channel,bandFloorAxis)==788 && offsetof(Channel,bandFloorLimit)==800 && offsetof(Channel,bandAckEpoch)==804 && offsetof(Channel,bandState)==808 && offsetof(Channel,bandTurnDamping)==812 && offsetof(Channel,bandReserved)==816 && offsetof(Channel,freezeVersion)==offsetof(Channel,bandReserved)+sizeof(float[6]) && offsetof(Channel,freezeVersion)==840,"the band block: 760 version, 768..803 and 812 the app's, 804 / 808 the driver's, 816..839 reserved");
   {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=100;local.spinResistance=0;local.smoothing=0;local.accelerationSteps=0;local.pivotDevice=0;local.requiresDisplayCorrection=0;
   local.floorX=0;local.floorY=1;local.floorZ=0;local.floorOffset=0;
   local.handoverAcceleration=local.handoverTurnAcceleration=local.handoverMaxSeconds=0;
   local.flightSequence=0;local.flightStamp=0;
   vr::DriverPose_t base{};
   base.deviceIsConnected=base.poseIsValid=true;
   base.qRotation=base.qWorldFromDriverRotation={1,0,0,0};
   base.vecPosition[0]=2;base.vecPosition[1]=1;base.vecPosition[2]=3;
   const V rawHead{2,1,3},up{0,1,0};
   const double PI=std::acos(-1.0),dt90=1.0/90;
   double clk=0;
   auto at=[&](double t){clk=t;flightTestTime=t;local.heartbeat=GetTickCount();};
   auto head3=[&](double t){at(t);auto q=base;process(0,q);};
   auto deviceAt=[&](unsigned device,double t,V position){at(t);auto q=base;q.vecPosition[0]=position.x;q.vecPosition[1]=position.y;q.vecPosition[2]=position.z;process(device,q);};
   auto zetaOf=[&](double s){const double l=std::log(s);return -l/std::sqrt(PI*PI+l*l);}; // the first overshoot from rest is s of the release distance
   // turnDamping < 0 (the default) = the same as the damping, so a block written without it is the old one: the rotation is damped like the position
   auto band=[&](LONG epoch,LONG flags,double omega,double damping,double gravity,V axis,double limit,double turnDamping=-1){
     LONG seq=local.bandSequence&~1;
     local.bandSequence=seq+1;
     local.bandEpoch=epoch;local.bandFlags=flags;local.bandOmega=float(omega);local.bandDamping=float(damping);local.bandGravity=float(gravity);
     local.bandTurnDamping=float(turnDamping<0 ? damping : turnDamping);
     local.bandFloorAxis[0]=float(axis.x);local.bandFloorAxis[1]=float(axis.y);local.bandFloorAxis[2]=float(axis.z);local.bandFloorLimit=float(limit);
     local.bandSequence=seq+2;
   };
   auto gap=[](Q a,Q b){return 2*std::acos((std::min)(1.0,std::abs(a.w*b.w+a.x*b.x+a.y*b.y+a.z*b.z)));};
   auto closeTo=[](V a,V b,double tolerance){return std::abs(a.x-b.x)<tolerance && std::abs(a.y-b.y)<tolerance && std::abs(a.z-b.z)<tolerance;};
   auto seen=[&](V p){return rotate(applied.rotation,p)+applied.translation;};
   auto heightNow=[&](){return dot(seen(rawHead)-rawHead,up);};
   // Everything back to a clean offset (command 2, band off, nothing pending).
   auto fresh=[&](double t){
     local.command=0;at(t);band(0,0,5,0,0,up,0);
     {auto q=base;process(0,q);process(0,q);}
     resetBand();
     glideVelocity={};angularVelocity={};gravitySpeed=0;rotationPivot={};previousPivot={};previousGlide={};previousSpin={};
     local.command=2;
     head3(t);
   };
   auto startBand=[&](LONG epoch,LONG flags,double omega,double damping,double gravity,double limit,double t,double turnDamping=-1){band(epoch,flags,omega,damping,gravity,up,limit,turnDamping);head3(t);};
   auto displace=[&](V d){applied.translation=applied.translation+d;}; // something else moved the offset: the band starts from rest there
   auto runFor=[&](double t,double seconds,int perSecond=90){const int n=int(std::lround(seconds*perSecond));for(int i=1;i<=n;++i)head3(t+i/double(perSecond));return t+seconds;};
   // A drag with the hand (device 1, 1x): it moves with `velocity` m/s and turns about +y at `yaw` rad/s, poses at 90 Hz.
   V handPos{0,1,1};Q handRot{1,0,0,0};
   const LONG holdCommand=16+1+64*3;
   auto handPose=[&](double t){at(t);auto q=base;q.vecPosition[0]=handPos.x;q.vecPosition[1]=handPos.y;q.vecPosition[2]=handPos.z;q.qRotation=handRot;process(1,q);};
   auto holdStart=[&](double t){local.command=holdCommand;handPos={0,1,1};handRot={1,0,0,0};head3(t);handPose(t);return t;};
   auto holdFor=[&](double t,double seconds,V velocity,double yaw){
     const int n=int(std::lround(seconds/dt90));
     for(int i=1;i<=n;++i){
       t+=dt90;handPos=handPos+scaled(velocity,dt90);
       const double a=yaw*dt90*.5;handRot=unit(mul(Q{std::cos(a),0,std::sin(a),0},handRot));
       head3(t);handPose(t);
     }
     return t;
   };
   const double s30=.3,omega5=5,c30=2*zetaOf(s30)*omega5;
   // (a) The epoch anchors where `applied` is, on the pose that reads it; a displaced offset comes back (position and rotation, tilted anchor); state 3 when it rests.
   {
     fresh(9000);
     applied.rotation=unit(Q{std::cos(.15),0,0,std::sin(.15)});applied.translation={.2,.1,-.1};
     const Transform start=applied;
     startBand(1,0,omega5,c30,0,0,9000.01);
     if(!bandOn || !bandSame(bandAnchor,start) || bandEpochSeen!=1 || local.bandAckEpoch!=1 || !bandSame(applied,start))return 465;
     applied.rotation=unit(mul(Q{std::cos(.3),0,std::sin(.3),0},applied.rotation));applied.translation=applied.translation+V{.4,-.2,.3};
     runFor(9000.01,6);
     if(!closeTo(applied.translation,start.translation,1e-3) || gap(applied.rotation,start.rotation)>.05*PI/180 || bandStateNow!=3 || local.bandState!=3)return 466;
     if(!bandSame(applied,bandWritten) || !closeTo(applied.translation,start.translation,1e-9) || gap(applied.rotation,start.rotation)>1e-9)return 467; // snapped exactly
   }
   // (a2) A SET (turn version 4, turnPivot 66) with the band on and pulling: the pose that reads it has exactly the new offset, the band's motion is over and the band holds that pose (it is its anchor now).
   {
     fresh(9050);
     applied.translation={.2,.1,-.1};
     startBand(1,0,omega5,c30,0,0,9050.01);
     displace({.4,-.2,.3});
     runFor(9050.01,.3);
     if(bandStateNow!=2 || closeTo(bandVelocity,{0,0,0},1e-6))return 770;
     {
       LONG seq=local.turnSequence&~1;
       local.turnSequence=seq+1;
       local.turnEpoch=600;local.turnPivot=66;local.turnAxis[0]=0;local.turnAxis[1]=1;local.turnAxis[2]=0;local.turnAngle=.75f;local.turnSeconds=0;
       local.turnPoint[0]=1.5f;local.turnPoint[1]=.25f;local.turnPoint[2]=-2.5f;
       local.turnSequence=seq+2;
     }
     head3(9050.4);
     const Q q{std::cos(.375),0,std::sin(.375),0};
     const V point{1.5,.25,-2.5};
     if(gap(q,applied.rotation)>1e-6 || !closeTo(applied.translation,point-rotate(q,point),1e-6) || !bandSame(bandAnchor,applied) || bandVelocity.x!=0 || bandVelocity.y!=0 || bandVelocity.z!=0)return 771;
     const Transform setPose=applied;
     runFor(9050.4,2);
     if(gap(setPose.rotation,applied.rotation)>1e-9 || !closeTo(setPose.translation,applied.translation,1e-9) || local.turnAckEpoch!=600)return 772;
     local.turnSequence=(local.turnSequence&~1)+1;local.turnEpoch=0;local.turnPivot=0;local.turnSequence+=1;
     head3(9052.5);
   }
   // (b) The first overshoot from rest is Springiness % of the release distance (resistance 0).
   {
     fresh(9100);
     startBand(2,0,omega5,c30,0,0,9100.01);
     const double release=.5;
     displace({release,0,0});
     double lowest=0;
     for(int i=1;i<=270;++i){head3(9100.01+i*dt90);lowest=(std::min)(lowest,applied.translation.x);}
     if(std::abs(-lowest-s30*release)>.02*s30*release)return 468;
   }
   // (c) The path does not depend on the pose rate (90 Hz, 30 Hz), and poses of other devices between headset poses change nothing.
   {
     auto path=[&](int hz,bool others,double seconds){
       fresh(9200);
       startBand(3,0,omega5,c30,0,0,9200.01);
       displace({.5,-.2,.3});
       const double t0=9200.01;
       const int n=int(std::lround(seconds*hz));
       for(int i=1;i<=n;++i){
         const double t=t0+i/double(hz);
         if(others){deviceAt(3,t-.2/hz,{0,1,1});deviceAt(5,t-.1/hz,{-1,1,2});}
         head3(t);
         if(others)deviceAt(3,t+.1/hz,{0,1,1});
       }
       return applied.translation;
     };
     const V a90=path(90,false,.9),a30=path(30,false,.9),others=path(90,true,.9);
     if(!closeTo(a90,a30,1e-9) || !closeTo(a90,others,1e-12) || closeTo(a90,{0,0,0},1e-3))return 469;
   }
   // (d) A release carries on: the first step after it moves by about the hand's speed times dt (no step in speed); a cancel (3) keeps nothing.
   {
     fresh(9300);
     const double omega=2.5,c=2*zetaOf(s30)*omega;
     startBand(4,0,omega,c,0,0,9300.01);
     runFor(9300.01,.1);
     const V anchor=applied.translation;
     double t=holdStart(9300.2);
     t=holdFor(t,.5,{1,0,.5},0);
     const V held=applied.translation;
     if(std::abs(held.x-anchor.x+.5)>.02 || std::abs(held.z-anchor.z+.25)>.02 || bandStateNow!=1 || local.bandState!=1)return 470; // the world moved against the hand
     local.command=2;t+=dt90;handPose(t); // the hand's pose is the first one after the release
     const V before=applied.translation;
     head3(t);
     const V step=applied.translation-before;
     if(std::abs(step.x+1*dt90)>.1*dt90 || std::abs(step.z+.5*dt90)>.1*dt90 || std::abs(step.y)>1e-6 || bandStateNow!=2)return 471;
     // the same release seen first on the headset's pose
     fresh(9310);
     startBand(5,0,omega,c,0,0,9310.01);
     t=holdStart(9310.2);t=holdFor(t,.5,{1,0,.5},0);
     local.command=2;t+=dt90;head3(t);
     const V before2=applied.translation;
     t+=dt90;head3(t);
     const V step2=applied.translation-before2;
     if(std::abs(step2.x+1*dt90)>.12*dt90 || std::abs(step2.z+.5*dt90)>.12*dt90)return 472;
     // a cancel: beforeHold is back and the band starts from rest there
     fresh(9320);
     startBand(6,0,omega,c,0,0,9320.01);
     const V start=applied.translation;
     t=holdStart(9320.2);t=holdFor(t,.5,{1,0,.5},0);
     local.command=3;t+=dt90;handPose(t);
     if(!closeTo(applied.translation,start,1e-12) || bandCapture==false)return 473;
     head3(t+dt90);
     if(!closeTo(applied.translation,start,1e-12) || bandNorm(bandVelocity)!=0 || bandNorm(bandERate)!=0)return 474;
   }
   // (e) Bit 0 of the flags: clear = the hold only moves (no rotation, no spin to carry); set = it rotates (and the spin carries on).
   {
     for(int rotates=0;rotates<2;++rotates){
       fresh(9400+rotates*10);
       startBand(10+rotates,rotates,omega5,c30,0,0,9400.01+rotates*10);
       const Q anchorRotation=applied.rotation;
       double t=holdStart(9400.2+rotates*10);
       t=holdFor(t,.5,{.5,0,0},1.2);
       const double turned=gap(applied.rotation,anchorRotation);
       if(rotates==0 && (turned>1e-12 || bandNorm(angularVelocity)>1e-12))return 475;
       if(rotates==1 && (std::abs(turned-.6)>.05 || bandNorm(angularVelocity)<.5))return 476;
       local.command=2;t+=dt90;head3(t);
       const Q released=applied.rotation;
       t=runFor(t,10);
       if(gap(applied.rotation,anchorRotation)>.05*PI/180 || bandStateNow!=3)return 477;
       if(rotates==0 && gap(released,anchorRotation)>1e-12)return 478;
     }
   }
   // (f) A 3D hold turned past 180 degrees: no jump on the way back (no step above 50 rad/s), and it ends at the anchor.
   {
     fresh(9500);
     startBand(20,1,omega5,2*zetaOf(.1)*omega5,0,0,9500.01);
     const Q anchorRotation=applied.rotation;
     double t=holdStart(9500.2);
     t=holdFor(t,1,{0,0,0},3.6); // 3.6 rad = 206 degrees: past half a turn, the shortest way back is the other way round
     const Q heldRotation=applied.rotation;
     if(std::abs(gap(heldRotation,anchorRotation)-(2*PI-3.6))>.05)return 513;
     local.command=2;t+=dt90;head3(t);
     if(gap(applied.rotation,heldRotation)>3.6*dt90*1.2+1e-3)return 514; // no jump at the release pose: it turns on by about the hand's spin
     Q last=applied.rotation;double biggest=0;
     for(int i=1;i<=90*25;++i){
       t+=dt90;head3(t);
       biggest=(std::max)(biggest,gap(applied.rotation,last));last=applied.rotation;
     }
     if(biggest>50*dt90 || biggest<1e-4)return 479;
     if(gap(applied.rotation,anchorRotation)>.05*PI/180 || bandStateNow!=3)return 480;
   }
   // (g) Gravity alone: it settles at g / omega^2 below the anchor and stays at rest (state 3, no write) for 200 poses.
   {
     fresh(9600);
     const double g=9.80665;
     startBand(30,0,omega5,c30,g,0,9600.01);
     double t=runFor(9600.01,12);
     if(std::abs(applied.translation.y+g/(omega5*omega5))>1e-3 || bandStateNow!=3)return 481;
     const Transform rest=applied;
     for(int i=1;i<=200;++i){t+=dt90;head3(t);if(bandStateNow!=3 || local.bandState!=3 || !bandSame(applied,rest))return 482;}
   }
   // (h) The floor: never below the limit once armed, no bounce (after the first contact the height never rises), it comes to rest on the floor.
   {
     fresh(9700);
     const double g=9.80665,omega=2.5,c=2*zetaOf(s30)*omega,limit=-.5;
     startBand(40,2,omega,c,g,limit,9700.01);
     double t=9700.01,previous=heightNow(),lowest=0;
     bool touched=false,rose=false;
     for(int i=1;i<=90*60 && bandStateNow!=3;++i){
       t+=dt90;head3(t);
       const double height=heightNow();
       lowest=(std::min)(lowest,height);
       if(touched && height>previous+1e-9)rose=true;
       if(height<=limit+1e-9)touched=true;
       previous=height;
     }
     if(lowest<limit-1e-9)return 483;
     if(bandStateNow!=3 || std::abs(heightNow()-limit)>1e-3)return 484;
     if(!touched)return 485;
     if(rose)return 486;
     // at rest on the floor it stays (gravity pushes down): no writes over 200 poses
     const Transform rest=applied;
     for(int i=1;i<=200;++i){t+=dt90;head3(t);if(bandStateNow!=3 || !bandSame(applied,rest))return 487;}
   }
   // (i) A swing along the floor does not come to rest away from the anchor's foot point.
   {
     fresh(9800);
     const double g=9.80665,omega=2.5,c=2*zetaOf(.2)*omega,limit=-.5;
     startBand(50,2,omega,c,g,limit,9800.01);
     displace({.6,-.5,-.4}); // on the floor, off to the side
     double t=9800.01,lowest=0;
     for(int i=1;i<=90*40 && bandStateNow!=3;++i){t+=dt90;head3(t);lowest=(std::min)(lowest,heightNow());}
     if(bandStateNow!=3 || lowest<limit-1e-9 || std::abs(applied.translation.x)>1e-3 || std::abs(applied.translation.z)>1e-3 || std::abs(heightNow()-limit)>1e-3)return 488;
   }
   // (j) Armed at the anchor, then a hold that drags the world 0.5 m down: the head stays on the limit (no drag through the floor, still armed), also after the release; a start below the floor is left alone.
   {
     fresh(9900);
     const double omega=2.5,c=2*zetaOf(s30)*omega;
     startBand(60,2,omega,c,0,0,9900.01);
     double t=runFor(9900.01,.2);
     if(!bandFloorArmed)return 489; // at the anchor the head is at the limit: armed
     t=holdStart(t+.1);
     t=holdFor(t,.5,{0,1,0},0); // the hand pulls the world down 0.5 m
     if(heightNow()<-1e-9 || heightNow()>1e-9 || !bandFloorArmed)return 490;
     local.command=2;t+=dt90;head3(t);
     t+=dt90;head3(t);
     if(heightNow()<-1e-9 || !bandFloorArmed)return 491;
     // below the floor from the start: the head is not put on the floor, and gravity does not pull while it is not armed
     fresh(9910);
     startBand(61,2,omega,c,9.80665,.3,9910.01); // the anchor's height 0 is below the limit .3
     const Transform start=applied;
     runFor(9910.01,2);
     if(bandFloorArmed || !bandSame(applied,start) || bandStateNow!=3)return 492;
   }
   // (k) Command 0 rests at the identity and integrates nothing (also with gravity); the epoch is acknowledged; the next command picks it up from there.
   {
     fresh(10000);
     startBand(70,0,omega5,c30,9.80665,0,10000.01);
     displace({.3,.2,.1});
     double t=runFor(10000.01,.2);
     local.command=0;
     for(int i=1;i<=90;++i){t+=dt90;head3(t);if(!bandSame(applied,Transform{}) || bandStateNow!=3 || local.bandState!=3 || local.bandAckEpoch!=70 || !bandSame(bandAnchor,Transform{}))return 493;}
     local.command=2;
     t+=dt90;head3(t);t+=dt90;head3(t);
     if(local.bandAckEpoch!=70 || applied.translation.y>=0)return 494; // gravity works again from the identity
   }
   // (l) A negative command glides nothing while the band is on (the band's own motion goes on); with the band off the glide still runs.
   {
     fresh(10100);
     startBand(80,0,omega5,c30,0,0,10100.01);
     displace({.4,0,0});
     head3(10100.02);
     local.command=-1;glideVelocity={1,0,0};angularVelocity={0,1,0};gravitySpeed=0;
     const double before=applied.translation.x;
     head3(10100.03);
     if(glideVelocity.x!=0 || angularVelocity.y!=0 || applied.translation.x>=before)return 495; // the spring pulled back, nothing glided out
     fresh(10110);
     head3(10110.01);
     local.command=-1;glideVelocity={1,0,0};
     const double offBefore=applied.translation.x;
     head3(10110.06);
     if(std::abs(applied.translation.x-offBefore-.05)>1e-9)return 496;
   }
   // (m) A new epoch anchors again where the offset is; epoch 0 leaves it where it is; a dead app clears it.
   {
     fresh(10200);
     startBand(90,0,omega5,c30,0,0,10200.01);
     displace({.5,0,0});
     double t=runFor(10200.01,.1);
     const Transform mid=applied;
     startBand(91,0,omega5,c30,0,0,t+dt90);
     t+=dt90;
     if(bandEpochSeen!=91 || !closeTo(bandAnchor.translation,mid.translation,.05) || bandNorm(bandVelocity)!=0 || local.bandAckEpoch!=91)return 497;
     startBand(92,0,omega5,c30,0,0,t+dt90);t+=dt90;
     displace({.2,0,0});
     const Transform atEnd=applied;
     band(0,0,omega5,c30,0,up,0);
     for(int i=1;i<=30;++i){t+=dt90;head3(t);if(!bandSame(applied,atEnd) || bandStateNow!=0 || local.bandState!=0 || local.bandAckEpoch!=0 || bandOn)return 498;}
     startBand(93,0,omega5,c30,0,0,t+dt90);t+=dt90;
     displace({.2,0,0});
     local.heartbeat=GetTickCount()-5000;
     {auto q=base;flightTestTime=t+dt90;process(0,q);}
     if(!bandSame(applied,Transform{}) || bandOn || bandStateNow!=0 || local.bandState!=0 || local.bandAckEpoch!=0 || bandNorm(bandVelocity)!=0)return 499;
     local.heartbeat=GetTickCount();
   }
   // (n) A block with a bad value is ignored as a whole (the previous values stay, no new anchor); epoch 0 counts whatever the other fields say; a torn read is ignored; epoch with no valid read is off.
   {
     fresh(10300);
     local.bandSequence=0;local.bandEpoch=9; // never written by the app: the band never runs on a block it did not read
     head3(10300.01);head3(10300.02);
     if(bandOn || bandStateNow!=0)return 500;
     const float nan=std::nanf(""),inf=std::numeric_limits<float>::infinity();
     band(5,1,5,3,0,up,-.5);head3(10300.03);
     if(bandNow.turnDamping!=3)return 608; // the block's turn damping is read with the others
     if(!bandOn || bandNow.epoch!=5 || bandNow.omega!=5 || bandNow.damping!=3 || bandNow.limit!=-.5 || bandEpochSeen!=5)return 501;
     struct Bad{LONG flags;double omega,damping,gravity;V axis;double limit;};
     const Bad bad[]={
       {0,nan,3,0,up,0},{0,inf,3,0,up,0},{0,.009,3,0,up,0},{0,50.5,3,0,up,0},{0,5,-.1,0,up,0},{0,5,200.5,0,up,0},{0,5,nan,0,up,0},
       {0,5,3,-1,up,0},{0,5,3,200.5,up,0},{0,5,3,nan,up,0},{0,5,3,0,up,100001},{0,5,3,0,up,nan},{0,5,3,0,{nan,1,0},0},
       {2,5,3,0,{0,0,0},0},{0,5,3,5,{0,.1,0},0},{0,5,3,5,{0,3,0},0},{2,5,3,0,{0,.4,0},0},{0,5,3,5,{0,0,0},0}};
     int k=0;
     for(const Bad& b:bad){
       band(6,b.flags,b.omega,b.damping,b.gravity,b.axis,b.limit);head3(10300.04+k*.001);++k;
       if(bandNow.epoch!=5 || bandNow.omega!=5 || bandNow.damping!=3 || bandEpochSeen!=5 || !bandOn)return 502;
     }
     band(0,2,nan,nan,nan,{nan,nan,nan},nan);head3(10300.2); // epoch 0 is honoured even with bad floats
     if(bandOn || bandNow.epoch!=0 || bandStateNow!=0)return 503;
     band(7,0,8,2,0,{0,0,0},0);head3(10300.21); // the axis is not needed without gravity and the floor
     if(!bandOn || bandNow.epoch!=7 || bandNow.omega!=8)return 504;
     // a torn read keeps the previous values (the app finishes a new block while the driver reads the old one)
     band(8,0,9,2,0,up,0);
     bandReadHook=[]{channel->bandOmega=20.f;channel->bandSequence=channel->bandSequence+2;bandReadHook=nullptr;};
     head3(10300.22);
     if(bandNow.epoch!=7 || bandNow.omega!=8)return 505;
     head3(10300.23);
     if(bandNow.epoch!=8 || bandNow.omega!=20.f)return 506;
   }
   // (o) The ack and the state are published inside the poseSequence pair; the driver never writes 768..803, 812 or 816..839 and never reads the ack fields as input.
   {
     fresh(10400);
     static struct{bool odd;LONG ack,state;int calls;}pair;
     pair={};
     band(100,0,omega5,c30,0,up,0,7);
     char before[36],reservedBefore[24];
     std::memcpy(before,reinterpret_cast<const char*>(&local)+768,36);
     const float turnDampingBefore=local.bandTurnDamping;
     std::memset(const_cast<float*>(local.bandReserved),0xAB,sizeof local.bandReserved);
     std::memcpy(reservedBefore,const_cast<const float*>(local.bandReserved),24);
     local.bandAckEpoch=999;local.bandState=999; // garbage the app might leave: the driver overwrites it on its own
     poseClosingHook=[]{pair.odd=(channel->poseSequence&1)!=0;pair.ack=channel->bandAckEpoch;pair.state=channel->bandState;++pair.calls;};
     head3(10400.01);
     poseClosingHook=nullptr;
     if(pair.calls!=1 || !pair.odd || pair.ack!=100 || pair.state!=2)return 507;
     displace({.3,0,0});
     runFor(10400.01,4);
     if(local.bandAckEpoch!=100 || local.bandState!=3)return 508;
     if(std::memcmp(before,reinterpret_cast<const char*>(&local)+768,36)!=0 || std::memcmp(reservedBefore,const_cast<const float*>(local.bandReserved),24)!=0 || local.bandTurnDamping!=turnDampingBefore)return 509;
   }
   // (p) Never a NaN into `applied`: a headset position that is not finite writes nothing and drops the motion.
   {
     fresh(10500);
     startBand(110,0,omega5,c30,0,0,10500.01);
     displace({.4,0,0});
     head3(10500.02);
     const Transform before=applied;
     const V good=headset;
     bandVelocity={1,0,0};
     headset={std::nan(""),1,3};
     bandLast=10500.02;
     stepBand(10500.03,2,true);
     headset=good;
     if(!bandSame(applied,before) || bandNorm(bandVelocity)!=0 || !bandFinite(applied.translation))return 510;
     head3(10500.04);
     if(!bandFinite(applied.translation) || !std::isfinite(applied.rotation.w))return 511;
   }
   // (q) With the band off (never written, or epoch 0) the hold, the release and the glide are the old ones.
   {
     fresh(10600);
     double t=holdStart(10600.2);
     t=holdFor(t,.5,{1,0,0},0);
     const double heldX=applied.translation.x;
     local.command=-1;
     for(int i=1;i<=9;++i){t+=dt90;head3(t);}
     if(!(applied.translation.x<heldX-.02) || bandOn || bandStateNow!=0 || local.bandState!=0 || local.bandAckEpoch!=0)return 974; // glided on in the direction of the drag
   }
   // (r) The floor arms where the head is, before the rest check and before the step: after a Reset (command 0, then 2) gravity works (the sag, or the floor); a release above the limit with a downward speed that crosses it on the first step is caught; below the limit nothing arms.
   {
     const double g=9.80665;
     for(int k=0;k<2;++k){
       const double limit=k==0 ? -.5 : -.2; // the sag g / omega^2 = 0.39 m is above the first floor (rest in the air) and below the second (rest on the floor)
       fresh(11100+k*10);
       local.command=0;
       startBand(120+k,2,omega5,c30,g,limit,11100.01+k*10);
       if(bandStateNow!=3 || !bandSame(applied,Transform{}))return 515;
       local.command=2;
       runFor(11100.01+k*10,12);
       const double want=k==0 ? -g/(omega5*omega5) : limit;
       if(bandStateNow!=3 || !bandFloorArmed || std::abs(heightNow()-want)>1e-3 || std::abs(applied.translation.x)>1e-9)return 516;
     }
     fresh(11200);
     const double omega=2.5,c=2*zetaOf(s30)*omega,limit=-.47;
     startBand(130,2,omega,c,0,limit,11200.01);
     double t=runFor(11200.01,.2);
     t=holdStart(t+.1);
     t=holdFor(t,15*dt90,{0,2.7,0},0); // the world goes down 0.45 m at 2.7 m/s: above the limit, still armed (a hold keeps the floor)
     if(heightNow()>-.44 || heightNow()<limit || !bandFloorArmed)return 517;
     local.command=2;t+=dt90;head3(t); // released above the limit: and this first step (2.7 / 90 = 0.03 m) crosses it
     if(!bandFloorArmed || heightNow()<limit-1e-9)return 518;
     double lowest=heightNow();
     for(int i=1;i<=90*20;++i){t+=dt90;head3(t);lowest=(std::min)(lowest,heightNow());}
     if(lowest<limit-1e-9 || bandStateNow!=3)return 519;
   }
   // (s) The release capture keeps the hand's frames: the first released step moves the seen head and turns the offset as the last held step did (the cross(w, head - pivot) term, its sign, and a seen-frame turn on a tilted anchor with a spin about a different axis).
   {
     fresh(11300);
     const double omega=2.5,c=2*zetaOf(s30)*omega;
     applied.rotation=unit(Q{std::cos(.25),std::sin(.25),0,0}); // the anchor is tilted about x, the hold spins about y
     startBand(140,1,omega,c,0,0,11300.01);
     double t=holdStart(11300.2);
     handRot=unit(Q{std::cos(.4),std::sin(.4),0,0}); // the hand turned 0.8 rad about x first: the offset's turn is not about the spin's axis (y), so the order of the two turns shows
     t=holdFor(t,.5,{.5,0,0},1.2);
     if(bandNorm(angularVelocity)<.5)return 520;
     const Transform beforeHold=applied;
     t=holdFor(t,dt90,{.5,0,0},1.2); // one more held step: its seen-head move and turn are the reference
     const V headHeld=seen(rawHead);const Q turnHeld=unit(mul(applied.rotation,inverse(beforeHold.rotation)));
     const V moveHeld=headHeld-(rotate(beforeHold.rotation,rawHead)+beforeHold.translation);
     const Transform lastHeld=applied;
     local.command=2;t+=dt90;head3(t);
     const V moveReleased=seen(rawHead)-headHeld;
     const Q turnReleased=unit(mul(applied.rotation,inverse(lastHeld.rotation)));
     const V turnHeldVector=angularStep(turnHeld),turnReleasedVector=angularStep(turnReleased);
     if(bandNorm(moveHeld)<.05*dt90*10 || bandNorm(turnHeldVector)<.5*dt90)return 521;
     if(bandNorm(moveReleased-moveHeld)>.1*bandNorm(moveHeld))return 522; // the head's seen velocity: the hand's move plus cross(w, head - pivot)
     if(bandNorm(turnReleasedVector-turnHeldVector)>.1*bandNorm(turnHeldVector))return 523; // the seen-frame turn, not turned by the tilted anchor
   }
   // (t) The critical and the over-damped branch of the step (Springiness 0 gives zeta 1, plus Movement resistance over-damps): the position after N steps from rest equals the closed form.
   {
     struct Case{double omega,damping;};
     const Case cases[]={{5,10},{8,16},{5,15},{4,12},{2.5,20}};
     int k=0;
     for(const Case& cs:cases){
       fresh(11400+k*10);
       startBand(150+k,0,cs.omega,cs.damping,0,0,11400.01+k*10);
       const double x0=.5;
       displace({x0,0,0});
       const int steps=45;
       runFor(11400.01+k*10,steps*dt90);
       const double time=steps*dt90,alpha=cs.damping/2,disc=alpha*alpha-cs.omega*cs.omega;
       double x;
       if(disc==0)x=x0*std::exp(-alpha*time)*(1+alpha*time);
       else{const double root=std::sqrt(disc),r1=-alpha+root,r2=-alpha-root;x=x0*(r1*std::exp(r2*time)-r2*std::exp(r1*time))/(r1-r2);}
       if(std::abs(applied.translation.x-x)>1e-9 || std::abs(applied.translation.y)>1e-12 || std::abs(applied.translation.z)>1e-12)return 524+k;
       ++k;
     }
   }
   // (u) A block left by an app that is gone is forgotten: an app that comes back (heartbeat again) without writing a band gets none; one that writes its own block gets it.
   {
     fresh(11500);
     startBand(160,0,omega5,c30,0,0,11500.01);
     if(!bandOn || bandNow.epoch!=160)return 529;
     local.heartbeat=GetTickCount()-5000;
     {auto q=base;flightTestTime=11500.02;process(0,q);}
     if(bandOn || bandNow.epoch!=0 || local.bandAckEpoch!=0)return 530;
     head3(11500.03);head3(11500.04); // alive again, the old block is still in the channel
     if(bandOn || bandNow.epoch!=0 || bandStateNow!=0 || local.bandAckEpoch!=0)return 531;
     band(161,0,omega5,c30,0,up,0);head3(11500.05);
     if(!bandOn || bandNow.epoch!=161 || local.bandAckEpoch!=161)return 532;
   }
   // (v) The same epoch with another floor limit (or axis) arms the floor again where the head is: a changed limit never moves the head by the difference in one pose. A re-sent identical block keeps it armed.
   {
     fresh(11600);
     startBand(170,2,omega5,c30,0,-1,11600.01);
     double t=runFor(11600.01,.2);
     if(!bandFloorArmed)return 533;
     band(170,2,omega5,c30,0,up,-1);t+=dt90;head3(t); // the same block again (the app's re-send)
     if(!bandFloorArmed)return 534;
     band(170,2,omega5,c30,0,up,.3);displace({0,.1,0});t+=dt90;head3(t); // the limit is now 0.2 m above the head
     if(bandFloorArmed || heightNow()>.12 || heightNow()<.05)return 535; // no jump up to the new limit
     runFor(t,6);
     if(std::abs(heightNow())>1e-3 || bandFloorArmed || bandStateNow!=3)return 536; // it came back to the anchor, never pushed up by a floor it is not on
     fresh(11610);
     startBand(171,2,omega5,c30,0,-1,11610.01);
     t=runFor(11610.01,.2);
     band(171,0,omega5,c30,0,up,-1);t+=dt90;head3(t); // the floor flag cleared: not armed (it is off)
     if(bandFloorArmed)return 537;
     band(171,2,omega5,c30,0,up,-1);t+=dt90;head3(t); // and set again: armed again where the head is
     if(!bandFloorArmed)return 539;
   }
   // (w) An air rest never ends below the floor: the sag is 0.0003 m under the limit, the head sits on the limit and snaps no lower.
   {
     fresh(11700);
     const double g=9.80665,limit=double(float(-g/(omega5*omega5)+.0003));
     startBand(180,2,omega5,c30,g,limit,11700.01);
     displace({0,-.1,0});
     runFor(11700.01,12);
     if(!bandFloorArmed || bandStateNow!=3 || heightNow()<limit-1e-12 || heightNow()>limit+1e-3)return 538;
   }
   // (x) Flags bit 2 (the turn stays, band version 2): the band pulls only the position back; the rotation `applied` has becomes the anchor's, no spin carries on.
   {
     const LONG keepFlags=1|4;
     auto drag=[&](double t,double yaw){t=holdStart(t);return holdFor(t,.5,{.5,0,0},yaw);};
     // the release after a 3D hold keeps the turn; the head's seen point returns to the anchor point; nothing spins on; the anchor takes the rotation
     fresh(11800);
     startBand(190,keepFlags,omega5,c30,0,0,11800.01);
     const V anchorHead=seen(rawHead);const Q anchorRotation=applied.rotation;
     double t=drag(11800.2,1.2);
     const Q heldRotation=applied.rotation;
     if(gap(heldRotation,anchorRotation)<.4 || bandNorm(angularVelocity)<.5)return 540;
     local.command=2;t+=dt90;head3(t);
     if(gap(applied.rotation,heldRotation)>1e-9 || bandNorm(bandE)!=0 || bandNorm(bandERate)!=0 || bandStateNow!=2)return 541; // no spin at the release pose
     double worst=0;
     for(int i=1;i<=90*12 && bandStateNow!=3;++i){t+=dt90;head3(t);worst=(std::max)(worst,gap(applied.rotation,heldRotation));}
     if(worst>1e-9 || bandStateNow!=3 || local.bandState!=3)return 542; // the rotation stayed for the whole return, then it rests
     if(!closeTo(seen(rawHead),anchorHead,1e-3) || gap(bandAnchor.rotation,heldRotation)>1e-9)return 543;
     // the same drag with the flag clear spins on after the release (the check above can fail)
     fresh(11805);
     startBand(190,1,omega5,c30,0,0,11805.01);
     t=drag(11805.2,1.2);
     const Q heldPlain=applied.rotation;
     local.command=2;t+=dt90;head3(t);
     if(gap(applied.rotation,heldPlain)<.5*1.2*dt90)return 544;
     // the head's linear velocity carries on with the flag set (no step in speed)
     fresh(11807);
     startBand(190,keepFlags,omega5*.5,2*zetaOf(s30)*omega5*.5,0,0,11807.01);
     t=holdStart(11807.2);t=holdFor(t,.5,{1,0,.5},0);
     local.command=2;t+=dt90;head3(t);
     const V before=applied.translation;
     t+=dt90;head3(t);
     const V step=applied.translation-before;
     if(std::abs(step.x+1*dt90)>.12*dt90 || std::abs(step.z+.5*dt90)>.12*dt90)return 545;
     // set while the band returns: the rotation freezes where it is, the head still comes back
     fresh(11810);
     startBand(191,1,omega5,c30,0,0,11810.01);
     const V anchorHead2=seen(rawHead);const Q anchorRotation2=applied.rotation;
     t=drag(11810.2,1.2);
     local.command=2;t+=dt90;head3(t);
     t=runFor(t,.25);
     const Q midRotation=applied.rotation;
     if(gap(midRotation,anchorRotation2)<.05 || bandStateNow!=2)return 546; // still returning
     band(191,keepFlags,omega5,c30,0,up,0);t+=dt90;head3(t);
     if(gap(applied.rotation,midRotation)>1e-9 || bandNorm(bandERate)!=0 || bandNorm(bandE)!=0)return 547;
     t=runFor(t,10);
     if(gap(applied.rotation,midRotation)>1e-9 || !closeTo(seen(rawHead),anchorHead2,1e-3) || bandStateNow!=3)return 548;
     // and cleared again: nothing moves by itself (the adopted rotation is the anchor's now)
     band(191,1,omega5,c30,0,up,0);
     const Transform rest=applied;
     for(int i=1;i<=100;++i){t+=dt90;head3(t);if(bandStateNow!=3 || !bandSame(applied,rest))return 549;}
     if(gap(bandAnchor.rotation,midRotation)>1e-9)return 550;
     // a new drag with the flag clear comes back to the adopted rotation, not to the first one
     t=drag(t+.2,-1.0);
     local.command=2;t+=dt90;head3(t);
     t=runFor(t,12);
     if(gap(applied.rotation,midRotation)>.05*PI/180 || gap(midRotation,anchorRotation2)<.05 || bandStateNow!=3)return 551;
     // a Reset (command 0) is the identity as before, also with the flag set
     band(191,keepFlags,omega5,c30,0,up,0);t+=dt90;head3(t);
     local.command=0;t+=dt90;head3(t);t+=dt90;head3(t);
     if(!bandSame(applied,Transform{}) || bandStateNow!=3 || !bandSame(bandAnchor,Transform{}))return 552;
     local.command=2;
     for(int i=1;i<=100;++i){t+=dt90;head3(t);if(bandStateNow!=3 || !bandSame(applied,Transform{}))return 553;}
     // without 3D mode (bit 0 clear) the flag changes no motion at all
     V pathEnd[2];Q rotationEnd[2];
     for(int k=0;k<2;++k){
       fresh(11820+k*10);
       startBand(192+k,k==0 ? 0 : 4,omega5,c30,0,0,11820.01+k*10);
       t=holdStart(11820.2+k*10);t=holdFor(t,.5,{.5,0,.3},1.2);
       local.command=2;t+=dt90;head3(t);
       t=runFor(t,.5);
       pathEnd[k]=applied.translation;rotationEnd[k]=applied.rotation;
     }
     if(!closeTo(pathEnd[0],pathEnd[1],1e-12) || gap(rotationEnd[0],rotationEnd[1])>1e-12 || closeTo(pathEnd[0],{0,0,0},1e-3))return 554;
   }
   // (y) Smooth Reset's hand-over with the band on: the band's own velocity and spin join the carry (no step in the head's seen speed or turn), nothing is added to the reported shares, and the band yields: the same
   // epoch stays off, another non-zero epoch anchors where `applied` is then, epoch 0 / a dead app clear the memory. A band at rest yields with a zero carry; the keep-turn flag leaves the spin out; band off = the old capture.
   {
     auto flightUpdate=[&](V velocity,LONG epoch,double acceleration,double turnAcceleration){
       LONG seq=local.flightSequence&~1;
       local.flightSequence=seq+1;
       local.flight[0]=float(velocity.x);local.flight[1]=float(velocity.y);local.flight[2]=float(velocity.z);
       local.flight[3]=0;local.flight[4]=1;local.flight[5]=0;local.flight[6]=0;
       local.flightPivot=0;local.flightStamp=static_cast<LONG>(GetTickCount());
       local.flightFloorOn=0;local.flightFloorLimit=0;local.flightFloorAxis[0]=local.flightFloorAxis[1]=local.flightFloorAxis[2]=0;
       local.flightEpoch=epoch;local.flightTargetSpeed=0;local.flightDecay=0;local.flightTurnDecay=0;local.flightFall=0;local.flightGravity=0;
       local.handoverAcceleration=float(acceleration);local.handoverTurnAcceleration=float(turnAcceleration);local.handoverMaxSeconds=0;
       local.flightSequence=seq+2;
     };
     auto clearFlight=[&](){local.flightSequence=0;local.flightStamp=0;local.handoverAcceleration=local.handoverTurnAcceleration=local.handoverMaxSeconds=0;}; // a block left in the channel would be read by the next test's first pose
     auto H=[](double x){x=(std::min)((std::max)(x,0.0),1.0);const double x4=x*x*x*x;return x-(2.5*x4-3*x4*x+x4*x*x);};
     const double A=8,alpha=3;
     // A band that returns after a 3D drag with a turn (flags bit 0, or with bit 2 too): two poses of a released band, then the hand-over written, then the capture pose.
     struct Handover{double t;V h1,vBand,preV,preW;Q r1;V hC;Q rC;}; // h1 / r1: the pose before the capture pose, vBand: the band's velocity there; hC / rC: the capture pose
     auto releaseThenHandOver=[&](LONG epoch,LONG flags,double t0,LONG flightEpoch)->Handover{
       clearFlight();fresh(t0);
       startBand(epoch,flags,omega5,c30,0,0,t0+.01);
       double t=holdStart(t0+.2);t=holdFor(t,.5,{1,0,.5},1.2);
       local.command=2;t+=dt90;head3(t);
       t=runFor(t,.15);
       t+=dt90;head3(t);const V h0=seen(rawHead);const Q r0=applied.rotation;
       t+=dt90;head3(t);const V h1=seen(rawHead);const Q r1=applied.rotation;
       Handover h{t,h1,bandVelocity,scaled(h1-h0,1/dt90),scaled(angularStep(unit(mul(r1,inverse(r0)))),1/dt90),r1,{},{}};
       flightUpdate({0,0,0},flightEpoch,A,alpha);
       t+=dt90;head3(t);h.t=t;
       h.hC=seen(rawHead);h.rC=applied.rotation;
       return h;
     };
     // 1. Returning band, 3D mode: the carry starts with the band's head velocity and spin, the band yields, the carry follows its closed form.
     {
       Handover h=releaseThenHandOver(200,1,12000,41);
       if(bandNorm(h.vBand)<.3 || bandNorm(h.preW)<.3)return 555; // the band was really moving and turning
       const V vCap=carryParts[0].velocity;
       if(local.carryEpoch!=41 || !carryActive || carryParts[1].seconds!=0 || bandNorm(vCap-h.vBand)>.2*bandNorm(h.vBand))return 556; // the band's velocity at the capture pose (it stepped once more first)
       if(bandNorm(carryParts[0].reported)!=0 || bandNorm(carrySpinReported)!=0)return 557; // the band reports nothing to SteamVR
       if(bandNorm(carrySpinVector-h.preW)>.2*bandNorm(h.preW) || carrySpinSeconds<=0)return 558;
       if(bandOn || bandStateNow!=0 || local.bandAckEpoch!=0 || bandYieldEpoch!=200 || bandNow.epoch!=200)return 559; // yielded in this very pose
       const V stepC=scaled(h.hC-h.h1,1/dt90); // the capture pose is not lost: the band stepped to it before it yielded
       if(bandNorm(stepC-h.preV)>.2*bandNorm(h.preV) || bandNorm(stepC-vCap)>.2*bandNorm(vCap))return 560;
       const V anchorHead=bandAnchor.translation+rotate(bandAnchor.rotation,rawHead);
       double t=h.t;
       const double tau=carryParts[0].seconds,begin=t;
       if(std::abs(tau-1.875*bandNorm(vCap)/A)>1e-9)return 561;
       t+=dt90;head3(t);
       const V postV=scaled(seen(rawHead)-h.hC,1/dt90);
       const V postW=scaled(angularStep(unit(mul(applied.rotation,inverse(h.rC)))),1/dt90);
       if(bandNorm(postV-stepC)>.2*bandNorm(stepC) || bandNorm(postW-h.preW)>.2*bandNorm(h.preW))return 562; // no step in the head's seen speed or turn across the capture
       if(bandNorm(postV-vCap)>.01*bandNorm(vCap))return 563; // the carry's own first step is the captured velocity
       for(int i=0;i<90*5 && carryActive;++i){
         const V want=h.hC+scaled(vCap,tau*H((t-begin)/tau));
         if(!closeTo(seen(rawHead),want,1e-8))return 585; // the band no longer moves `applied`: the closed form of the carry alone
         t+=dt90;head3(t);
       }
       t=runFor(t,.3);
       const V place=seen(rawHead);const Transform stay=applied;
       if(carryActive || bandNorm(place-anchorHead)<.05 || bandOn)return 564;
       t=runFor(t,1.5); // the same epoch stays off however far the head is from the anchor
       if(bandOn || bandNow.epoch!=200 || bandYieldEpoch!=200 || !bandSame(applied,stay) || local.bandAckEpoch!=0)return 565;
       // another epoch anchors where `applied` is now, and a drag from there returns there
       band(201,1,omega5,c30,0,up,0);t+=dt90;head3(t);
       if(!bandOn || bandEpochSeen!=201 || local.bandAckEpoch!=201 || !bandSame(bandAnchor,applied) || bandYieldEpoch!=0)return 566;
       t=runFor(t,1);
       if(bandStateNow!=3 || !bandSame(applied,stay))return 567;
       t=holdStart(t+.1);t=holdFor(t,.4,{.6,0,0},0);
       if(closeTo(seen(rawHead),place,.2))return 568;
       local.command=2;t+=dt90;head3(t);t=runFor(t,12);
       if(!closeTo(seen(rawHead),place,1e-3) || bandStateNow!=3)return 569;
     }
     // 2. A band at rest yields with a zero carry; epoch 0 clears the memory (the same epoch written again runs and anchors), and so does a dead app.
     {
       clearFlight();fresh(12100);
       startBand(210,1,omega5,c30,0,0,12100.01);
       double t=runFor(12100.01,.2);
       if(bandStateNow!=3)return 570;
       const Transform rest=applied;
       flightUpdate({0,0,0},42,A,alpha);
       t+=dt90;head3(t);
       if(local.carryEpoch!=42 || carryActive || bandNorm(carryParts[0].velocity)!=0 || bandNorm(carrySpinVector)!=0 || bandOn || bandYieldEpoch!=210 || !bandSame(applied,rest))return 571;
       t=runFor(t,.5);
       if(bandOn || !bandSame(applied,rest) || local.bandAckEpoch!=0)return 572;
       band(0,0,omega5,0,0,up,0);t+=dt90;head3(t);
       if(bandOn || bandYieldEpoch!=0 || bandNow.epoch!=0)return 573; // epoch 0 clears the memory
       band(210,1,omega5,c30,0,up,0);t+=dt90;head3(t);
       if(!bandOn || bandEpochSeen!=210 || local.bandAckEpoch!=210)return 574; // never stuck off: the next write of this epoch runs
       // a dead app's forgotten block clears it too
       clearFlight();fresh(12110);
       startBand(211,1,omega5,c30,0,0,12110.01);
       flightUpdate({0,0,0},43,A,alpha);
       t=12110.02;head3(t);
       if(bandOn || bandYieldEpoch!=211)return 575;
       local.heartbeat=GetTickCount()-5000;
       {auto q=base;flightTestTime=12110.03;process(0,q);}
       if(bandYieldEpoch!=0 || bandNow.epoch!=0)return 576;
     }
     // 3. The keep-turn flag (bit 2): no spin in the carry, the head's velocity is still handed over, the rotation stays through the carry.
     {
       Handover h=releaseThenHandOver(220,1|4,12200,44);
       if(bandNorm(h.vBand)<.3 || local.carryEpoch!=44 || bandNorm(carryParts[0].velocity-h.vBand)>.2*bandNorm(h.vBand))return 577;
       if(bandNorm(carrySpinVector)!=0 || carrySpinSeconds!=0 || bandOn || bandYieldEpoch!=220)return 578;
       double t=h.t;
       for(int i=0;i<90 && carryActive;++i){t+=dt90;head3(t);if(gap(applied.rotation,h.r1)>1e-9)return 579;}
       // the flag set in the very pose of the hand-over, while the band still turns (its rotation error is cleared only by the step that follows): no spin either
       clearFlight();fresh(12250);
       startBand(221,1,omega5,c30,0,0,12250.01);
       t=holdStart(12250.2);t=holdFor(t,.5,{1,0,.5},1.2);
       local.command=2;t+=dt90;head3(t);t=runFor(t,.15);
       if(bandNorm(bandERate)<.3 || bandStateNow!=2)return 583;
       const V vBand=bandVelocity;
       band(221,1|4,omega5,c30,0,up,0);flightUpdate({0,0,0},47,A,alpha);
       t+=dt90;head3(t);
       if(local.carryEpoch!=47 || bandNorm(carryParts[0].velocity-vBand)>.2*bandNorm(vBand) || bandNorm(carrySpinVector)!=0 || bandOn)return 584;
     }
     // 4. A spin rate over 50 rad/s is limited to 50, a state that is not finite gives no spin.
     {
       clearFlight();fresh(12300);
       startBand(230,1,omega5,c30,0,0,12300.01);
       bandStateNow=2;bandVelocity={0,0,0};bandE={0,0,0};bandERate={0,200,0};
       flightUpdate({0,0,0},45,A,alpha);
       head3(12300.02);
       if(std::abs(bandNorm(carrySpinVector)-50)>1e-3 || carrySpinVector.y<=0 || bandOn)return 580;
       clearFlight();fresh(12310);
       startBand(231,1,omega5,c30,0,0,12310.01);
       bandStateNow=2;bandVelocity={0,0,0};bandE={0,0,0};bandERate={std::nan(""),0,0};
       flightUpdate({0,0,0},46,A,alpha);
       head3(12310.02);
       if(bandNorm(carrySpinVector)!=0 || bandOn || bandYieldEpoch!=231)return 581;
     }
     // 5. Band off: the capture gives the old numbers. A stopped band block (epoch 0) with stale band velocity in the globals adds nothing to a flight's capture.
     {
       clearFlight();fresh(12400);
       local.command=2;
       flightUpdate({2,0,0},50,0,0); // a flight with no hand-over: only loads
       head3(12400.01);head3(12400.02);
       bandStateNow=2;bandVelocity={5,0,0};bandERate={0,3,0};
       flightUpdate({0,0,0},51,A,alpha);
       head3(12400.03);
       if(local.carryEpoch!=51 || !closeTo(carryParts[0].velocity,V{2,0,0},1e-9) || bandNorm(carrySpinVector)!=0 || bandOn || bandYieldEpoch!=0)return 582;
     }
     // 6. The band's armed floor goes to the carry's floor guard: a band that falls onto its floor and a hand-over never take the head below the limit; the downward part travels exactly the gap.
     {
       clearFlight();fresh(12500);
       const double g=9.80665,omega=2.5,c=2*zetaOf(s30)*omega,limit=-.5;
       startBand(240,2,omega,c,g,limit,12500.01);
       double t=12500.01;
       for(int i=0;i<90*3 && !(bandVelocity.y<-1.5 && heightNow()-limit<.3);++i){t+=dt90;head3(t);}
       if(!bandFloorArmed || bandStateNow!=2 || bandVelocity.y>-1.5 || heightNow()-limit<=0)return 586; // falling onto the floor, armed
       flightUpdate({0,0,0},48,A,alpha);
       t+=dt90;head3(t);
       const double gapNow=heightNow()-limit,fall=-carryParts[1].velocity.y;
       if(local.carryEpoch!=48 || bandOn || bandYieldEpoch!=240 || gapNow<=0 || carryParts[1].seconds<=.02 || fall<1)return 587;
       if(std::abs(.5*fall*carryParts[1].seconds-gapNow)>1e-9 || carryParts[0].velocity.y!=0)return 588; // the downward part travels exactly the gap, the rest is flat
       double lowest=heightNow();
       for(int i=0;i<90*8 && carryActive;++i){t+=dt90;head3(t);lowest=(std::min)(lowest,heightNow());}
       if(carryActive || lowest<limit-1e-6 || std::abs(heightNow()-limit)>1e-6)return 589; // never below the limit, ends on it
       // no floor flag, or a floor not armed: the guard stays out (the old numbers: the whole speed carries)
       clearFlight();fresh(12510);
       startBand(241,0,omega,c,g,0,12510.01);
       t=12510.01;
       for(int i=0;i<90*3 && !(bandVelocity.y<-1.5);++i){t+=dt90;head3(t);}
       flightUpdate({0,0,0},49,A,alpha);
       t+=dt90;head3(t);
       if(bandNorm(carryParts[1].velocity)!=0 || carryParts[0].velocity.y>-1.5)return 590;
       // The floor flag set but the floor never armed (the head starts below the limit, a drag down, then the release): the guard stays out, the whole downward speed carries. The same release + hand-over with the flag
       // clear must give the very same carry parts (unarmed, the band's own motion is the same: no gravity, no floor), compared exactly.
       auto unarmedRun=[&](LONG epoch,LONG flags,double t0,LONG flightEpoch,bool& armedOut,double& vBandY,bool withFlightFloor)->std::array<CarryPart,2>{
         clearFlight();fresh(t0);
         startBand(epoch,flags,omega5,c30,0,.3,t0+.01); // the anchor's height 0 is below the limit .3
         double tt=holdStart(t0+.2);tt=holdFor(tt,.3,{0,4,0},0);
         local.command=2;tt+=dt90;head3(tt);
         tt=runFor(tt,.05);
         tt+=dt90;head3(tt);
         armedOut=bandFloorArmed;vBandY=bandVelocity.y;
         if(withFlightFloor){ // the capture reads the floor of the block loaded BEFORE it: load a flight block with a floor first (no hand-over fields), then the hand-over block
           flightUpdate({0,0,0},flightEpoch+100,0,0);
           {LONG seq=local.flightSequence&~1;local.flightSequence=seq+1;local.flightFloorOn=1;local.flightFloorAxis[1]=1;local.flightFloorLimit=float(flightTotal.y-.001);local.flightSequence=seq+2;}
           tt+=dt90;head3(tt);
         }
         flightUpdate({0,0,0},flightEpoch,A,alpha);
         tt+=dt90;head3(tt);
         return {carryParts[0],carryParts[1]};
       };
       bool armedSet=true,armedClear=true;double vSet=0,vClear=0;
       const auto partsSet=unarmedRun(260,2,12800,52,armedSet,vSet,false);
       if(armedSet || vSet>-.3)return 603; // flag set, never armed, really moving down
       if(partsSet[1].seconds!=0 || bandNorm(partsSet[1].velocity)!=0 || partsSet[0].velocity.y>.5*vSet || partsSet[0].seconds<=0)return 604; // the guard stays out: no second part, the downward speed kept
       const auto partsClear=unarmedRun(261,0,12850,53,armedClear,vClear,false);
       if(armedClear || vClear!=vSet)return 605; // the same band motion
       for(int k=0;k<2;++k){
         if(partsSet[k].velocity.x!=partsClear[k].velocity.x || partsSet[k].velocity.y!=partsClear[k].velocity.y || partsSet[k].velocity.z!=partsClear[k].velocity.z || partsSet[k].seconds!=partsClear[k].seconds
            || partsSet[k].reported.x!=partsClear[k].reported.x || partsSet[k].reported.y!=partsClear[k].reported.y || partsSet[k].reported.z!=partsClear[k].reported.z)return 606; // exact, bit for bit
       }
       // No band floor (flag clear) and a flight floor in the hand-over's block: the old flightFloorOn branch still guards the carry (the downward part ends at the floor).
       bool armedFlight=true;double vFlight=0;
       const auto partsFlight=unarmedRun(262,0,12900,54,armedFlight,vFlight,true);
       if(armedFlight || vFlight>-.3 || partsFlight[0].velocity.y!=0 || partsFlight[1].seconds<=0 || partsFlight[1].velocity.y>=0 || std::abs(.5*-partsFlight[1].velocity.y*partsFlight[1].seconds-.001)>1e-6)return 607;
     }
     // 7. The hand-over's spin is the band's world-frame angular velocity at the capture pose: a tilted anchor and a drag about two axes (bandE and bandERate are not parallel, the anchor is not the identity).
     {
       clearFlight();fresh(12600);
       applied.rotation=unit(Q{std::cos(.15),0,0,std::sin(.15)});applied.translation={.2,.1,-.1};
       startBand(250,1,omega5,c30,0,0,12600.01);
       double t=holdStart(12600.2);
       const V firstAxis=scaled(V{.6,.8,.3},1/std::sqrt(.36+.64+.09)),lastAxis{0,0,1}; // the drag turns about one axis, then about another: the rotation error and its rate end up on different axes
       const int holdPoses=int(std::lround(.5/dt90));
       for(int i=1;i<=holdPoses;++i){t+=dt90;handPos=handPos+scaled(V{1,0,.5},dt90);handRot=unit(mul(fromVector(scaled(i<=holdPoses/2 ? firstAxis : lastAxis,1.5*dt90)),handRot));head3(t);handPose(t);}
       local.command=2;t+=dt90;head3(t);t=runFor(t,.15);
       t+=dt90;head3(t);const Q rA=applied.rotation;
       t+=dt90;head3(t);const Q rB=applied.rotation;
       if(bandStateNow!=2 || bandNorm(cross(bandE,bandERate))<.2*bandNorm(bandE)*bandNorm(bandERate) || bandNorm(bandE)<.1)return 591; // really two axes
       flightUpdate({0,0,0},52,A,alpha);
       t+=dt90;head3(t);const Q rC=applied.rotation;
       // the rate at the end of the capture step from the two steps before it (second order: the end value = 1.5 x the last step's mean - 0.5 x the one before)
       const V dB=scaled(angularStep(unit(mul(rB,inverse(rA)))),1/dt90),dC=scaled(angularStep(unit(mul(rC,inverse(rB)))),1/dt90);
       const V wEnd=scaled(dC,1.5)-scaled(dB,.5);
       if(bandNorm(wEnd)<.1 || bandOn || bandYieldEpoch!=250)return 592;
       if(bandNorm(carrySpinVector-wEnd)>.03*bandNorm(wEnd))return 593;
     }
     // 8. Two hand-overs in the very pose of another band event. (a) the pose that ends a hold: the release capture and the hand-over capture in one pose give exactly what the plain release pose gives (velocity, spin), the band yields, nothing glides.
     {
       auto holdEnds=[&](bool handOver,LONG epoch,LONG flightEpoch){
         clearFlight();fresh(12700);
         startBand(epoch,1,omega5,c30,0,0,12700.01);
         double t=holdStart(12700.2);t=holdFor(t,.5,{1,0,.5},1.2);
         local.command=2;
         if(handOver)flightUpdate({0,0,0},flightEpoch,A,alpha);
         t+=dt90;head3(t);
         return t;
       };
       holdEnds(false,260,0);
       if(bandStateNow!=2 || bandNorm(bandVelocity)<.3)return 594;
       const V plainV=bandVelocity;
       const Q Ra=bandAnchor.rotation;
       const Q R0=unit(mul(fromVector(bandE),Ra)),R1=unit(mul(fromVector(bandE+scaled(bandERate,1e-3)),Ra));
       const V plainW=scaled(angularStep(unit(mul(R1,inverse(R0)))),1e3);
       if(bandNorm(plainW)<.3)return 595;
       const double t=holdEnds(true,260,61);
       if(local.carryEpoch!=61 || !carryActive || bandOn || bandYieldEpoch!=260 || bandNorm(glideVelocity)!=0 || bandNorm(angularVelocity)!=0)return 596;
       if(!closeTo(carryParts[0].velocity,plainV,1e-9) || !closeTo(carrySpinVector,plainW,1e-9))return 597;
       const V hC=seen(rawHead);
       head3(t+dt90);
       if(bandOn || bandNorm(scaled(seen(rawHead)-hC,1/dt90)-plainV)>.05*bandNorm(plainV))return 598; // the carry goes on at the band's speed, the band does not move the head
     }
     // (b) the pose that carries a new band epoch: the anchor is taken inside the capture (where `applied` is, before anything moves it), the old band's motion is dropped, the carry is zero, the new epoch yields.
     {
       clearFlight();fresh(12800);
       startBand(270,0,omega5,c30,0,0,12800.01);
       displace({.5,-.2,.3});
       double t=runFor(12800.01,.1);
       if(bandStateNow!=2 || bandNorm(bandVelocity)<.05)return 599;
       const Transform before=applied;
       band(271,0,omega5,c30,0,up,0);flightUpdate({0,0,0},62,A,alpha);
       t+=dt90;head3(t);
       if(!bandSame(bandAnchor,before))return 600; // the anchor is where `applied` was before the pose (the old band's displacement is not the anchor)
       if(local.carryEpoch!=62 || carryActive || bandNorm(carryParts[0].velocity)!=0 || bandNorm(carrySpinVector)!=0 || bandOn || bandYieldEpoch!=271)return 601;
       if(!closeTo(applied.translation,before.translation,1e-12) || gap(applied.rotation,before.rotation)>1e-12)return 602;
     }
     // 9. The free turn (flags bit 3): its spin joins the carry too (bandE is 0 there, the 1 ms formula gives the rate).
     {
       clearFlight();fresh(13500);
       startBand(280,1|8,omega5,c30,0,0,13500.01,.2);
       double t=holdStart(13500.2);t=holdFor(t,.5,{1,0,.5},1.2);
       local.command=2;t+=dt90;head3(t);t=runFor(t,.15);
       t+=dt90;head3(t);const Q r0=applied.rotation;
       t+=dt90;head3(t);const Q r1=applied.rotation;
       const V preW=scaled(angularStep(unit(mul(r1,inverse(r0)))),1/dt90),vBand=bandVelocity;
       if(bandNorm(preW)<.5 || bandNorm(vBand)<.3 || bandStateNow!=2)return 701;
       flightUpdate({0,0,0},63,A,alpha);
       t+=dt90;head3(t);
       if(local.carryEpoch!=63 || bandOn || bandYieldEpoch!=280 || bandNorm(carrySpinVector-preW)>.1*bandNorm(preW) || carrySpinSeconds<=0)return 702;
       if(bandNorm(carryParts[0].velocity-vBand)>.2*bandNorm(vBand))return 703;
     }
     // 10. A paused band (state 4) hands over no velocity and no spin; it still yields.
     {
       clearFlight();fresh(13600);
       startBand(281,1,omega5,c30,0,0,13600.01);
       double t=holdStart(13600.2);t=holdFor(t,.5,{1,0,.5},1.2);
       local.command=2;t+=dt90;head3(t);t=runFor(t,.15);
       if(bandStateNow!=2 || bandNorm(bandVelocity)<.3)return 704;
       band(281,1|16,omega5,c30,0,up,0);t+=dt90;head3(t);
       if(bandStateNow!=4 || local.bandState!=4)return 705;
       const Transform still=applied;
       flightUpdate({0,0,0},64,A,alpha);
       t+=dt90;head3(t);
       if(local.carryEpoch!=64 || carryActive || bandNorm(carryParts[0].velocity)!=0 || bandNorm(carrySpinVector)!=0 || bandOn || bandYieldEpoch!=281 || !bandSame(applied,still))return 706;
     }
     clearFlight();
   }
   // (z) Rubber Band, band version 3: the turn damping, the free turn (flags bit 3), a floor that never bounces, no drag through the floor, the 5 mm arming tolerance, the pause (bit 4, state 4).
   {
     auto turnVec=[&](Q a,Q b){return angularStep(unit(mul(b,inverse(a))));}; // the left turn from a to b
     auto turnBy=[&](Q a,Q b){return bandNorm(turnVec(a,b));};
     auto axisHeight=[&](V axis){return dot(seen(rawHead)-rawHead,axis);};
     auto turnAboutHead=[&](double angle){ // the offset turns by `angle` about +y, the head stays where it is seen
       const Q turned=unit(mul(Q{std::cos(angle/2),0,std::sin(angle/2),0},applied.rotation));
       applied.translation=applied.translation+rotate(applied.rotation,rawHead)-rotate(turned,rawHead);applied.rotation=turned;
     };
     auto drag=[&](double t,double yaw){t=holdStart(t);return holdFor(t,.5,{.5,0,0},yaw);};
     const double omega=2.5,c=2*zetaOf(s30)*omega,g=9.80665;
     const LONG freeFlags=1|8;
     // (z1) Turn damping, return mode: the rotation's spring uses the block's turn damping, the position keeps its own; a bad value ignores the block; .01 is the lowest omega.
     {
       fresh(13000);
       startBand(300,1,omega5,3,0,0,13000.01,10); // omega 5 with a turn damping of 10 is critical for the rotation; the position's damping 3 is another thing
       const Q anchorRotation=applied.rotation;const V anchorHead=seen(rawHead);
       const double x0=.5,alpha=5;
       turnAboutHead(x0);
       const int steps=45;
       runFor(13000.01,steps*dt90);
       const double time=steps*dt90;
       if(std::abs(gap(applied.rotation,anchorRotation)-x0*std::exp(-alpha*time)*(1+alpha*time))>1e-9 || !closeTo(seen(rawHead),anchorHead,1e-12))return 609;
       V headEnd[2];Q rotationEnd[2];
       const double turnC[2]={c30,12};
       for(int k=0;k<2;++k){
         fresh(13010+k*10);
         startBand(301+k,1,omega5,c30,0,0,13010.01+k*10,turnC[k]);
         double t=drag(13010.2+k*10,1.2);
         local.command=2;t+=dt90;head3(t);
         t=runFor(t,.6);
         headEnd[k]=seen(rawHead);rotationEnd[k]=applied.rotation;
       }
       if(!closeTo(headEnd[0],headEnd[1],1e-12))return 610; // the head's path does not depend on the turn damping
       if(gap(rotationEnd[0],rotationEnd[1])<.01)return 611; // the rotation's does
       fresh(13100);
       band(5,1,5,3,0,up,0,2);head3(13100.01);
       if(!bandOn || bandNow.turnDamping!=2 || bandNow.epoch!=5)return 612;
       const double badTurn[]={std::nan(""),-.1,-1e-9,200.5,201,std::numeric_limits<double>::infinity()};
       int k=0;
       for(double bad:badTurn){
         band(6,1,5,3,0,up,0,2);local.bandTurnDamping=float(bad);head3(13100.02+k*.001);++k;
         if(bandNow.epoch!=5 || bandNow.turnDamping!=2 || bandEpochSeen!=5 || !bandOn)return 613;
       }
       band(7,1,5,3,0,up,0,0);head3(13100.03);
       if(bandNow.epoch!=7 || bandNow.turnDamping!=0)return 614;
       band(8,1,5,3,0,up,0,200);head3(13100.04);
       if(bandNow.epoch!=8 || bandNow.turnDamping!=200)return 615;
       band(9,1,.036,3,0,up,0,2);head3(13100.05); // 1 % band strength
       if(bandNow.epoch!=9 || bandNow.omega!=double(.036f))return 616;
       band(10,1,.01,3,0,up,0,2);head3(13100.06);
       if(bandNow.epoch!=10)return 617;
       band(11,1,.009,3,0,up,0,2);head3(13100.07);
       if(bandNow.epoch!=10)return 618;
       // an older app never writes 812 (the mapping is zero there): a turn damping of 0 in return mode must not leave an undamped spring, the position's damping is used and the turn comes back to rest
       fresh(13110);
       startBand(320,1,omega5,c30,0,0,13110.01,0);
       const Q anchorRotationOld=applied.rotation;
       double tOld=drag(13110.2,1.2);
       local.command=2;tOld+=dt90;head3(tOld);
       if(turnBy(applied.rotation,anchorRotationOld)<.1)return 700;
       tOld=runFor(tOld,20);
       if(bandStateNow!=3 || turnBy(applied.rotation,anchorRotationOld)>1e-3)return 701;
     }
     // (z2) The free turn: no rotational spring, the spin carries on and only the turn damping slows it. The head is the pivot, so the spin never moves it.
     {
       // C = 0: the spin stays constant for seconds and the band never rests; the release keeps the hold's spin; the head's path is the return mode's
       V headAt[2][2];V anchorHead{};
       for(int mode=0;mode<2;++mode){ // 0 = free, 1 = return (the same drag)
         fresh(13200+mode*10);
         startBand(310+mode,mode==0 ? freeFlags : 1,omega5,c30,0,0,13200.01+mode*10,mode==0 ? 0 : 1e-6); // return mode with a tiny turn damping (0 there means "not written": the position's damping)
         if(mode==0)anchorHead=seen(rawHead);
         double t=drag(13200.2+mode*10,1.2);
         const Q held=applied.rotation;
         local.command=2;t+=dt90;head3(t);
         const double w=bandNorm(bandCaptureSpin);
         if(mode==0 && (w<.5 || bandStateNow!=2 || std::abs(turnBy(held,applied.rotation)-w*dt90)>1e-9))return 619; // the release keeps the hold's spin
         Q last=applied.rotation;double worst=0;
         for(int i=1;i<=90*6;++i){
           t+=dt90;head3(t);
           if(mode==0){worst=(std::max)(worst,std::abs(turnBy(last,applied.rotation)/dt90-w));last=applied.rotation;}
           if(i==90*2)headAt[mode][0]=seen(rawHead);
         }
         headAt[mode][1]=seen(rawHead);
         if(mode==0 && (worst>1e-7 || bandStateNow!=2 || local.bandState!=2))return 620;
       }
       for(int k=0;k<2;++k)if(!closeTo(headAt[0][k],headAt[1][k],1e-10))return 621; // the spin does not move the head
       if(!closeTo(headAt[0][1],anchorHead,1e-3))return 622;
       // C > 0: the spin decays as exp(-C t) and the total angle is w / C
       {
         fresh(13220);
         const double C=.8;
         startBand(312,freeFlags,omega5,c30,0,0,13220.01,C);
         double t=drag(13220.2,1.2);
         const Q held=applied.rotation;
         local.command=2;t+=dt90;head3(t);
         const double w=bandNorm(bandCaptureSpin);
         double total=turnBy(held,applied.rotation),worst=0;Q last=applied.rotation;
         for(int i=1;i<=90*20;++i){
           t+=dt90;head3(t);
           total+=turnBy(last,applied.rotation);last=applied.rotation;
           if(i==90*3)worst=std::abs(bandNorm(bandERate)/(w*std::exp(-C*(i+1)*dt90))-1);
         }
         if(w<.5 || worst>1e-5)return 623;
         if(std::abs(total-w/C)>.004 || bandStateNow!=3)return 624; // the rest snap leaves less than .002 / C
       }
       // return -> free at a large rotation error: the spin goes on without a jump (the free step's turn is the return step's, to a few percent; a rate taken as the spin would be far off)
       {
         const double c10=2*zetaOf(.1)*omega5;
         V stepOf[2];
         for(int k=0;k<2;++k){
           fresh(13300+k*10);
           startBand(320,1,omega5,c10,0,0,13300.01+k*10,c10);
           double t=holdStart(13300.2+k*10);
           const V firstAxis=scaled(V{.6,.8,.3},1/std::sqrt(.36+.64+.09)),lastAxis{0,0,1}; // a turn about one axis, then about another: the rotation error and its rate are not parallel (then the rate is not the spin)
           for(int i=1;i<=54;++i){t+=dt90;handRot=unit(mul(fromVector(scaled(i<=27 ? firstAxis : lastAxis,5*dt90)),handRot));head3(t);handPose(t);}
           local.command=2;t+=dt90;head3(t);
           t=runFor(t,.05);
           if(bandNorm(bandE)<1.5 || bandStateNow!=2 || bandNorm(cross(bandE,bandERate))<.2*bandNorm(bandE)*bandNorm(bandERate))return 625; // a large error, still returning, on two axes
           t+=dt90;head3(t);
           const Q earlier=applied.rotation;
           t+=dt90;head3(t);
           const Q before=applied.rotation;
           if(k==1)band(320,freeFlags,omega5,c10,0,up,0,0);
           t+=dt90;head3(t);
           stepOf[k]=turnVec(before,applied.rotation);
           if(k==0){ // the return mode's own steps around the switch: the free step carries on with the spin at the switch, which is the mean of the step before it and the step after it
             stepOf[0]=scaled(turnVec(earlier,before)+stepOf[0],.5);
           }
           if(k==1){ // free from here on: the same turn every step
             Q last=applied.rotation;
             for(int i=1;i<=30;++i){t+=dt90;head3(t);const double step=turnBy(last,applied.rotation);last=applied.rotation;if(std::abs(step-bandNorm(stepOf[1]))>1e-7)return 626;}
           }
         }
         if(bandNorm(stepOf[0])<.02 || bandNorm(stepOf[1]-stepOf[0])>.01*bandNorm(stepOf[0]))return 627;
       }
       // free -> return: the anchor has the adopted rotation, so nothing turns back: it ends where the rotation was at the switch
       {
         fresh(13320);
         startBand(321,freeFlags,omega5,c30,0,0,13320.01,0);
         double t=drag(13320.2,1.2);
         local.command=2;t+=dt90;head3(t);t=runFor(t,.5);
         if(bandNorm(bandERate)<.5)return 628;
         const Q atSwitch=applied.rotation;
         band(321,1,omega5,c30,0,up,0);
         double most=0;
         for(int i=1;i<=90*25 && bandStateNow!=3;++i){t+=dt90;head3(t);most=(std::max)(most,turnBy(applied.rotation,atSwitch));}
         if(bandStateNow!=3 || turnBy(applied.rotation,atSwitch)>1e-9 || most<.01)return 629;
       }
       // free -> keep turn: it freezes at once; keep wins over free from the start
       {
         fresh(13330);
         startBand(322,freeFlags,omega5,c30,0,0,13330.01,0);
         double t=drag(13330.2,1.2);
         local.command=2;t+=dt90;head3(t);t=runFor(t,.5);
         const Q atSwitch=applied.rotation;
         band(322,1|4|8,omega5,c30,0,up,0,0);
         for(int i=1;i<=90*12;++i){t+=dt90;head3(t);if(turnBy(applied.rotation,atSwitch)>1e-9)return 630;}
         if(bandStateNow!=3 || bandNorm(bandERate)!=0)return 631;
         fresh(13335);
         startBand(323,1|4|8,omega5,c30,0,0,13335.01,0);
         t=drag(13335.2,1.2);
         const Q held=applied.rotation;
         local.command=2;t+=dt90;head3(t);
         if(turnBy(applied.rotation,held)>1e-9 || bandNorm(bandERate)!=0)return 632;
         t=runFor(t,10);
         if(turnBy(applied.rotation,held)>1e-9 || bandStateNow!=3)return 633;
       }
       // something else moves the offset while it spins: the spin is gone
       {
         fresh(13340);
         startBand(324,freeFlags,omega5,c30,0,0,13340.01,0);
         double t=drag(13340.2,1.2);
         local.command=2;t+=dt90;head3(t);t=runFor(t,.2);
         if(bandNorm(bandERate)<.5)return 634;
         displace({.1,0,0});
         t+=dt90;head3(t);
         if(bandNorm(bandERate)!=0)return 635;
         const Q stopped=applied.rotation;
         t=runFor(t,2);
         if(turnBy(applied.rotation,stopped)>1e-9)return 636;
       }
     }
     // (z3) The floor never bounces: after the first contact the height never rises and never goes below the limit (soft and hard band, with and without sideways speed); the sideways motion is the floor-less one.
     {
       struct Case{double omega,springiness,limit,side;};
       const Case cases[]={{3.6,.6,-.5,0},{3.6,.6,-.5,1.5},{.5,.3,-3,0},{.5,.3,-3,1.5},{2.5,.3,-1,0},{2.5,.3,-1,1.5}};
       int k=0;
       for(const Case& cs:cases){
         V sideAt[2];
         for(int floorOn=0;floorOn<2;++floorOn){
           const double t0=20000+k*20+floorOn*10;
           fresh(t0);
           startBand(330+k*2+floorOn,floorOn ? 2 : 0,cs.omega,2*zetaOf(cs.springiness)*cs.omega,g,cs.limit,t0+.01);
           bandVelocity={cs.side,0,0};
           double t=t0+.01,previous=heightNow(),lowest=0;
           bool touched=false,rose=false;
           for(int i=1;i<=90*5;++i){
             t+=dt90;head3(t);
             const double height=heightNow();
             lowest=(std::min)(lowest,height);
             if(floorOn){
               if(touched && height>previous+1e-9)rose=true;
               if(height<=cs.limit+1e-9)touched=true;
             }
             previous=height;
             if(i==90*2){const V d=seen(rawHead)-rawHead;sideAt[floorOn]={d.x,0,d.z};}
           }
           if(floorOn){
             if(lowest<cs.limit-1e-9)return 641;
             if(!touched)return 642;
             if(rose)return 643;
           }
         }
         if(!closeTo(sideAt[0],sideAt[1],1e-9))return 644; // the floor leaves the sideways motion alone
         ++k;
       }
     }
     // (z4) A drag cannot go through the floor.
     {
       // dragging 2 m down: the head is never below the limit at any pose (headset and controller poses), 3D rotation on, the pivot (the hand) away from the head, a tilted axis too; a pure down drag sits on the limit, and the way back up moves at once
       const V tilted=scaled(V{.1,1,.05},1/std::sqrt(.01+1+.0025));
       struct Case{V axis;double pitch;};
       const Case cases[]={{up,0},{up,.6},{tilted,0},{tilted,.6}};
       int k=0;
       for(const Case& cs:cases){
         const double t0=21000+k*20;
         fresh(t0);
         band(340+k,3,omega,c,0,cs.axis,0);head3(t0+.01);
         double t=runFor(t0+.01,.2);
         if(!bandFloorArmed)return 651;
         t=holdStart(t+.1);
         double lowest=0;
         for(int i=1;i<=180;++i){ // the hand rises 2 m in 2 s: the world goes down
           t+=dt90;handPos=handPos+scaled(V{0,1,0},dt90);
           const double a=cs.pitch*dt90*.5;handRot=unit(mul(Q{std::cos(a),std::sin(a),0,0},handRot));
           head3(t);lowest=(std::min)(lowest,axisHeight(cs.axis));
           handPose(t);lowest=(std::min)(lowest,axisHeight(cs.axis));
         }
         if(lowest<-1e-9 || !bandFloorArmed)return 652;
         if(cs.pitch==0){
           if(std::abs(axisHeight(cs.axis))>1e-9)return 653;
           t+=dt90;handPos=handPos+scaled(V{0,-1,0},dt90);head3(t);handPose(t);
           if(axisHeight(cs.axis)<.004)return 654; // back up: it moves at once
         }
         ++k;
       }
       // a hold that starts 1e-6 below the limit cannot go through (the floor comes on while holding: the hold itself arms it)
       {
         fresh(21100);
         const double limit=double(float(1e-6));
         startBand(350,1,omega,c,0,limit,21100.01);
         double t=holdStart(21100.2);t=holdFor(t,.1,{0,0,0},0);
         band(350,3,omega,c,0,up,limit);t+=dt90;head3(t);handPose(t);
         if(!bandFloorArmed || heightNow()<limit-1e-9 || heightNow()>limit+1e-9)return 655;
         double lowest=heightNow();
         for(int i=1;i<=180;++i){t+=dt90;handPos=handPos+scaled(V{0,1,0},dt90);head3(t);lowest=(std::min)(lowest,heightNow());handPose(t);lowest=(std::min)(lowest,heightNow());}
         if(lowest<limit-1e-9 || heightNow()>limit+1e-9)return 656;
       }
       // a hold that starts .5 m below the limit stays free (no snap, not armed), arms when the head comes up to the limit, and holds from there
       {
         fresh(21200);
         startBand(351,3,omega,c,0,.5,21200.01);
         double t=runFor(21200.01,.2);
         if(bandFloorArmed || std::abs(heightNow())>1e-9)return 657;
         t=holdStart(t+.1);
         if(std::abs(heightNow())>1e-9 || bandFloorArmed)return 658; // no snap up to the floor
         t=holdFor(t,1,{0,1,0},0);
         if(bandFloorArmed || std::abs(heightNow()+1)>.02)return 659; // dragged on down, not clamped
         t=holdFor(t,3,{0,-1,0},0);
         if(!bandFloorArmed || heightNow()<1.9)return 660; // through the limit, upward: armed there
         double lowest=heightNow();
         for(int i=1;i<=270;++i){t+=dt90;handPos=handPos+scaled(V{0,1,0},dt90);head3(t);lowest=(std::min)(lowest,heightNow());handPose(t);lowest=(std::min)(lowest,heightNow());}
         if(lowest<.5-1e-9 || std::abs(heightNow()-.5)>1e-9)return 661;
       }
       // a cancel (command 3) puts the offset from before the hold back: a hold that began below the floor is not lifted onto it; one that began above is back there
       {
         fresh(21300);
         startBand(352,3,omega,c,0,.5,21300.01);
         double t=runFor(21300.01,.2);
         t=holdStart(t+.1);t=holdFor(t,.8,{0,-1,0},0); // up through the limit: armed (the hold began below it)
         if(!bandFloorArmed || heightNow()<.6)return 667;
         local.command=3;t+=dt90;handPose(t);head3(t+dt90);t+=dt90;
         local.command=2;
         if(std::abs(heightNow())>1e-9 || bandFloorArmed)return 662;
         t=runFor(t,3);
         if(std::abs(heightNow())>1e-3 || bandFloorArmed || bandStateNow!=3)return 663;
         fresh(21310);
         startBand(353,3,omega,c,0,0,21310.01);
         t=runFor(21310.01,.2);
         const double before=heightNow();
         t=holdStart(t+.1);t=holdFor(t,.5,{0,1,0},0);
         if(std::abs(heightNow())>1e-9)return 664;
         local.command=3;t+=dt90;handPose(t);head3(t+dt90);local.command=2;
         if(std::abs(heightNow()-before)>1e-9 || !bandFloorArmed)return 665;
       }
       // the floor flag off: a drag goes through as before
       {
         fresh(21400);
         startBand(354,1,omega,c,0,0,21400.01);
         double t=runFor(21400.01,.2);
         t=holdStart(t+.1);t=holdFor(t,2,{0,1,0},0);
         if(heightNow()>-1.9)return 666;
       }
     }
     // (z5) The floor arms from 5 mm below the limit and then puts the head on it; from 6 mm it does not. In the step and in the hold.
     {
       for(int k=0;k<2;++k){
         const double limit=double(float(k==0 ? .004 : .006));
         fresh(22000+k*10);
         startBand(360+k,2,omega,c,0,limit,22000.01+k*10);
         runFor(22000.01+k*10,.3);
         if(bandFloorArmed!=(k==0) || std::abs(heightNow()-(k==0 ? limit : 0))>1e-9)return 671;
         fresh(22100+k*10);
         startBand(362+k,1,omega,c,0,limit,22100.01+k*10);
         double t=holdStart(22100.2+k*10);t=holdFor(t,.05,{0,0,0},0);
         band(362+k,3,omega,c,0,up,limit);t+=dt90;head3(t);handPose(t);
         if(bandFloorArmed!=(k==0) || std::abs(heightNow()-(k==0 ? limit : 0))>1e-9)return 672;
       }
     }
     // (z6) The pause (flags bit 4, state 4): the band stands still in the pose that sees the flag (any device's), keeps the anchor, the epoch and the armed floor, and goes on from speed 0 when the flag is gone.
     {
       // a moving band, the flag is seen on a controller's pose
       {
         fresh(23000);
         startBand(370,3,omega,c,0,0,23000.01);
         displace({.5,0,0});
         double t=runFor(23000.01,.1);
         if(bandStateNow!=2 || bandNorm(bandVelocity)<.1 || !bandFloorArmed)return 677;
         const Transform before=applied,anchorBefore=bandAnchor;
         band(370,3|16,omega,c,0,up,0);
         t+=dt90/2;deviceAt(3,t,{0,1,1});
         if(!bandSame(applied,before) || bandStateNow!=4 || bandNorm(bandVelocity)!=0 || bandNorm(bandERate)!=0)return 678;
         for(int i=1;i<=90*3;++i){
           t+=dt90;head3(t);
           if(i%3==0)deviceAt(3,t+.001,{0,1,1});
           if(!bandSame(applied,before) || bandStateNow!=4 || local.bandState!=4)return 679;
         }
         if(local.bandAckEpoch!=370 || !bandSame(bandAnchor,anchorBefore) || bandEpochSeen!=370 || !bandFloorArmed)return 680;
         band(370,3,omega,c,0,up,0);t+=dt90;head3(t);
         if(bandStateNow!=2 || local.bandState!=2 || !bandSame(applied,before) || bandNorm(bandVelocity)!=0)return 681; // goes on from speed 0, through "returning", not "at rest"
         t+=dt90;head3(t);
         const double firstStep=bandNorm(applied.translation-before.translation);
         if(firstStep<=0 || firstStep>1e-3)return 682;
         t=runFor(t,12);
         if(!closeTo(applied.translation,anchorBefore.translation,1e-3) || bandStateNow!=3)return 683;
       }
       // a band at rest: paused, then free again: 4 -> 2 -> 3, never 4 -> 3
       {
         fresh(23100);
         startBand(371,3,omega,c,0,0,23100.01);
         displace({.5,0,0});
         double t=runFor(23100.01,12);
         if(bandStateNow!=3)return 684;
         const Transform rest=applied;
         band(371,3|16,omega,c,0,up,0);t+=dt90;head3(t);
         if(bandStateNow!=4 || local.bandState!=4)return 685;
         for(int i=1;i<=90;++i){t+=dt90;head3(t);if(bandStateNow!=4 || !bandSame(applied,rest))return 686;}
         band(371,3,omega,c,0,up,0);t+=dt90;head3(t);
         if(bandStateNow!=2 || local.bandState!=2)return 687;
         t+=dt90;head3(t);
         if(bandStateNow!=3 || !bandSame(applied,rest))return 688;
       }
       // a new epoch while paused: it anchors where the offset is and stays paused
       {
         fresh(23200);
         startBand(372,3,omega,c,0,0,23200.01);
         displace({.5,0,0});
         double t=runFor(23200.01,.1);
         band(372,3|16,omega,c,0,up,0);t+=dt90;head3(t);
         displace({.3,0,0});
         band(373,3|16,omega,c,0,up,0);t+=dt90;head3(t);
         const Transform here=applied;
         if(bandEpochSeen!=373 || local.bandAckEpoch!=373 || !bandSame(bandAnchor,here) || bandStateNow!=4 || bandNorm(bandVelocity)!=0)return 689;
         for(int i=1;i<=90;++i){t+=dt90;head3(t);if(!bandSame(applied,here) || bandStateNow!=4)return 690;}
         band(373,3,omega,c,0,up,0);t+=dt90;head3(t);
         t=runFor(t,2);
         if(!closeTo(applied.translation,here.translation,1e-9) || bandStateNow!=3)return 691; // it rests at the new anchor
       }
       // the release pose with the flag already set (the app lets go into the band when the dashboard opens): the head stays, nothing is carried
       {
         fresh(23300);
         startBand(374,1,omega,c,0,0,23300.01);
         const V anchorHead=seen(rawHead);
         double t=holdStart(23300.2);t=holdFor(t,.5,{1,0,.5},0);
         const V heldHead=seen(rawHead);
         band(374,1|16,omega,c,0,up,0);
         local.command=2;t+=dt90;head3(t);
         if(!closeTo(seen(rawHead),heldHead,1e-9) || bandStateNow!=4 || bandNorm(bandVelocity)!=0 || bandCapture)return 692;
         for(int i=1;i<=90*2;++i){t+=dt90;head3(t);if(!closeTo(seen(rawHead),heldHead,1e-9) || bandStateNow!=4)return 693;}
         band(374,1,omega,c,0,up,0);t+=dt90;head3(t);
         const V woken=seen(rawHead);
         t+=dt90;head3(t);
         if(!closeTo(woken,heldHead,1e-9) || bandNorm(seen(rawHead)-woken)>1.2e-3)return 694; // from speed 0, not at the hand's speed of 0.011 m per pose
         t=runFor(t,12);
         if(!closeTo(seen(rawHead),anchorHead,1e-3) || bandStateNow!=3)return 695;
       }
       // a free turn that spins: the dashboard stops it; Return rotation switched on during the pause turns nothing back (the anchor takes the rotation of the pause pose), and the same when the switch comes in the very block of the pause
       for(int k=0;k<3;++k){
         fresh(23400+k*20);
         startBand(375+k,freeFlags,omega5,c30,0,0,23400.01+k*20,0);
         double t=drag(23400.2+k*20,1.2);
         local.command=2;t+=dt90;head3(t);t=runFor(t,.3);
         if(bandNorm(bandERate)<.5)return 696;
         band(375+k,(k==1 ? 1 : freeFlags)|16,omega5,c30,0,up,0,k==1 ? c30 : 0);t+=dt90;head3(t); // k == 1: Return rotation comes on in the same block as the pause
         const Q atPause=applied.rotation;
         if(bandStateNow!=4)return 697;
         for(int i=1;i<=90;++i){
           t+=dt90;head3(t);
           if(k==2 && i==30)band(375+k,1|16,omega5,c30,0,up,0,c30); // k == 2: the switch comes later during the pause
           if(turnBy(applied.rotation,atPause)>1e-12)return 698;
         }
         band(375+k,k==0 ? freeFlags : 1,omega5,c30,0,up,0,k==0 ? 0 : c30);t+=dt90;head3(t); // k == 0: it stays free
         t=runFor(t,20);
         if(bandStateNow!=3 || turnBy(applied.rotation,atPause)>1e-9)return 699;
       }
     }
     resetBand();
   }
   resetBand();
   local.command=0;{auto q=base;at(11000);process(0,q);process(0,q);}
   local.heartbeat=GetTickCount();
   flightClock=realFlightClock;
 }
 // Freeze (Channel freeze block): the head's movement is taken off `applied`, its velocity and acceleration off every device.
 {
   flightClock=flightTestClock;
   static_assert(offsetof(Channel,freezeVersion)==offsetof(Channel,bandReserved)+sizeof(float[6]) && offsetof(Channel,swingVersion)==offsetof(Channel,freezeDevicesHigh)+sizeof(LONG) && sizeof(Channel)==offsetof(Channel,swingReserved)+sizeof(float[2]),"the freeze block follows the 840 bytes of the band's channel, the swing block follows it");
   resetBand();resetFreeze();resetPoseSync();
   {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=0;local.smoothing=0;local.accelerationSteps=0;local.pivotDevice=0;local.requiresDisplayCorrection=0;
   local.floorX=0;local.floorY=1;local.floorZ=0;local.floorOffset=0;
   local.bandSequence=0;local.turnSequence=0;turnEpochSeen=0;local.flightSequence=0;local.flightStamp=0;local.freezeSequence=0;
   const V up{0,1,0},rawHead{2,1.7,3},walk{.8,0,.6},headMotion{1,.5,2},headPush{.2,.3,.4},handSpeed{2,0,0};
   const Transform turned{unit(Q{std::cos(.4),0,std::sin(.4),0}),{1,.2,-2}}; // an offset with a yaw, so a frame mix-up shows
   const LONG holdCommand=16+1+64*3; // device 1, 1x
   auto at=[&](double t){flightTestTime=t;local.heartbeat=GetTickCount();};
   auto freeze=[&](LONG epoch,LONG flags,V axis){
     const LONG seq=local.freezeSequence&~1;
     local.freezeSequence=seq+1;
     local.freezeEpoch=epoch;local.freezeFlags=flags;local.freezeUp[0]=float(axis.x);local.freezeUp[1]=float(axis.y);local.freezeUp[2]=float(axis.z);
     local.freezeSequence=seq+2;
   };
   auto pose=[](V position,V velocity=V{},V acceleration=V{}){
     vr::DriverPose_t q{};q.deviceIsConnected=q.poseIsValid=true;q.qRotation=q.qWorldFromDriverRotation={1,0,0,0};
     q.vecPosition[0]=position.x;q.vecPosition[1]=position.y;q.vecPosition[2]=position.z;
     q.vecVelocity[0]=velocity.x;q.vecVelocity[1]=velocity.y;q.vecVelocity[2]=velocity.z;
     q.vecAcceleration[0]=acceleration.x;q.vecAcceleration[1]=acceleration.y;q.vecAcceleration[2]=acceleration.z;
     return q;
   };
   auto run=[&](unsigned device,double t,vr::DriverPose_t q){at(t);process(device,q);return q;};
   auto head=[&](double t,V position){return run(0,t,pose(position));};
   auto hand=[&](double t,V position){return run(1,t,pose(position));};
   auto closeTo=[](V a,V b,double tolerance=1e-9){return std::abs(a.x-b.x)<tolerance && std::abs(a.y-b.y)<tolerance && std::abs(a.z-b.z)<tolerance;};
   auto seen=[&](V p){return rotate(applied.rotation,p)+applied.translation;};
   auto posed=[](const vr::DriverPose_t& q){return rotate(q.qWorldFromDriverRotation,readVec(q.vecPosition))+readVec(q.vecWorldFromDriverTranslation);}; // where the apps see a rewritten pose
   auto moving=[](const vr::DriverPose_t& q){return rotate(q.qWorldFromDriverRotation,readVec(q.vecVelocity));};
   auto pushing=[](const vr::DriverPose_t& q){return rotate(q.qWorldFromDriverRotation,readVec(q.vecAcceleration));};
   auto published=[&](){return V{local.freezeShift[0],local.freezeShift[1],local.freezeShift[2]};};
   // A clean offset (command 2, Freeze off, the head at rawHead).
   auto clean=[&](double t){
     local.command=0;freeze(0,0,up);head(t,rawHead);head(t,rawHead);
     resetFreeze();swingEpochOn=false;glideVelocity={};angularVelocity={};gravitySpeed=0;rotationPivot={};previousPivot={};previousGlide={};previousSpin={};
     local.command=2;head(t,rawHead);
   };
   // A new epoch: acked, nothing shifted in that pose, wherever the head is by then.
   {
     clean(12000);applied=turned;freeze(1,0,up);
     const auto out=head(12000.01,rawHead+V{.5,0,0});
     if(!bandSame(applied,turned) || local.freezeAckEpoch!=1 || !closeTo(published(),{0,0,0}) || !closeTo(posed(out),seen(rawHead+V{.5,0,0})))return 773;
     // A 1 m walk leaves the seen head where it is; the shift is published with the offset.
     const V before=posed(out);
     const auto walked=head(12000.02,rawHead+V{.5,0,0}+walk);
     if(!closeTo(posed(walked),before) || !closeTo(freezeShift,walk) || !closeTo(published(),walk,1e-6) || std::abs(local.poseOffset[0]-applied.translation.x)>1e-6 || std::abs(local.poseOffset[2]-applied.translation.z)>1e-6)return 774;
     // Without bit 0 the height passes through.
     const auto low=head(12000.03,rawHead+V{.5,-.4,0}+walk);
     if(!closeTo(posed(low),before+V{0,-.4,0}) || std::abs(freezeShift.y)>1e-9)return 775;
   }
   // Bit 0: the height is pinned as well.
   {
     clean(12010);applied=turned;freeze(2,1,up);
     const auto first=head(12010.01,rawHead);
     const V step{.3,-.6,.2};
     const auto out=head(12010.02,rawHead+step);
     if(!closeTo(posed(out),posed(first)) || !closeTo(freezeShift,step))return 776;
   }
   // The height is along freezeUp (here z, and not of length 1), not along the raw y.
   {
     clean(12020);freeze(3,0,{0,0,1.2});head(12020.01,rawHead);
     const auto out=head(12020.02,rawHead+V{.3,.4,.5});
     if(!closeTo(freezeShift,{.3,.4,0},1e-6) || !closeTo(posed(out),rawHead+V{0,0,.5},1e-6))return 777;
   }
   // A hand keeps its place relative to the head.
   {
     clean(12030);applied=turned;freeze(4,0,up);
     const V reach{.3,-.4,.1},extra{0,.1,-.2};
     const auto h0=head(12030.01,rawHead);const auto c0=hand(12030.011,rawHead+reach);
     const auto h1=head(12030.02,rawHead+walk);const auto c1=hand(12030.021,rawHead+walk+reach);
     const auto c2=hand(12030.03,rawHead+walk+reach+extra);
     if(!closeTo(posed(h1),posed(h0)) || !closeTo(posed(c1),posed(c0)) || !closeTo(posed(c1)-posed(h1),rotate(turned.rotation,reach)) || !closeTo(posed(c2)-posed(c1),rotate(turned.rotation,extra)))return 778;
   }
   // Velocity and acceleration of the head are taken off the headset (through a turned driver frame); the angular velocity stays.
   {
     clean(12040);applied=turned;freeze(5,0,up);
     head(12040.01,rawHead);
     const Q frame{std::cos(.7),0,std::sin(.7),0};
     auto in=pose(rotate(inverse(frame),rawHead+walk),rotate(inverse(frame),headMotion),rotate(inverse(frame),headPush));
     in.qWorldFromDriverRotation=frame;in.vecAngularVelocity[0]=.1;in.vecAngularVelocity[1]=.2;in.vecAngularVelocity[2]=.3;
     const auto out=run(0,12040.02,in);
     if(!closeTo(moving(out),rotate(turned.rotation,{0,headMotion.y,0})) || !closeTo(pushing(out),rotate(turned.rotation,{0,headPush.y,0})) ||
        out.vecAngularVelocity[0]!=.1 || out.vecAngularVelocity[1]!=.2 || out.vecAngularVelocity[2]!=.3)return 779;
     // A hand: its own motion less the head's.
     const auto held=run(1,12040.021,pose(rawHead,handSpeed,handSpeed));
     const V want=rotate(turned.rotation,handSpeed-V{headMotion.x,0,headMotion.z}),push=rotate(turned.rotation,handSpeed-V{headPush.x,0,headPush.z});
     if(!closeTo(moving(held),want) || !closeTo(pushing(held),push))return 780;
     // With bit 0 the vertical part is taken off as well.
     freeze(5,1,up);run(0,12040.03,pose(rawHead+walk,headMotion,headPush));
     const auto pinned=run(1,12040.031,pose(rawHead,handSpeed));
     if(!closeTo(moving(pinned),rotate(turned.rotation,handSpeed-headMotion)))return 781;
   }
   // An identity offset (armed, not walked yet) still takes the velocity off.
   {
     clean(12050);freeze(6,0,up);
     const auto out=run(0,12050.01,pose(rawHead,headMotion));
     const auto held=run(1,12050.011,pose(rawHead,handSpeed));
     if(!bandSame(applied,Transform{}) || !closeTo(moving(out),{0,.5,0}) || !closeTo(moving(held),handSpeed-V{1,0,2}))return 782;
   }
   // Streamed headset (display correction): taken off in the normal update and in the pose-sync resend alike.
   {
     clean(12060);local.requiresDisplayCorrection=1;resetPoseSync();freeze(7,0,up);
     ResendBatch batch;
     auto headBatch=[&](double t,V position){at(t);auto q=pose(position,headMotion,headPush);process(0,q,false,nullptr,&batch);return q;};
     headBatch(12060.01,rawHead);
     const auto input=pose(rawHead,handSpeed,handSpeed);
     run(1,12060.011,input);
     headBatch(12060.02,rawHead+walk);
     const V want=handSpeed-V{headMotion.x,0,headMotion.z},push=handSpeed-V{headPush.x,0,headPush.z};
     if(batch.count!=1 || !closeTo(moving(batch.entries[0].pose),want) || !closeTo(pushing(batch.entries[0].pose),push))return 783;
     const auto normal=run(1,12060.021,input);
     if(!closeTo(moving(normal),want) || !closeTo(pushing(normal),push))return 784;
     local.requiresDisplayCorrection=0;resetPoseSync();
   }
   // A head pose older than 300 ms: its velocity no longer counts.
   {
     clean(12070);freeze(8,0,up);run(0,12070.01,pose(rawHead,headMotion));
     headTime=GetTickCount()-100;
     const auto young=run(1,12070.011,pose(rawHead,handSpeed));
     headTime=GetTickCount()-400;
     const auto old=run(1,12070.012,pose(rawHead,handSpeed));
     if(!closeTo(moving(young),handSpeed-V{1,0,2}) || !closeTo(moving(old),handSpeed))return 785;
   }
   // Epoch 0 keeps the place: nothing jumps, walking moves again, the velocity is the device's own.
   {
     clean(12080);applied=turned;freeze(9,1,up);head(12080.01,rawHead);head(12080.02,rawHead+walk);
     const Transform kept=applied;
     freeze(0,0,up);
     const auto first=head(12080.03,rawHead+walk);
     const auto next=run(0,12080.04,pose(rawHead+walk+V{1,0,0},headMotion));
     if(!bandSame(applied,kept) || !closeTo(posed(next)-posed(first),rotate(turned.rotation,{1,0,0})) || !closeTo(moving(next),rotate(turned.rotation,headMotion)) || local.freezeAckEpoch!=0)return 786;
     // Off counts even with no up axis in the block.
     freeze(10,1,up);head(12080.05,rawHead);freeze(0,0,{0,0,0});head(12080.06,rawHead);
     const Transform off=applied;
     head(12080.07,rawHead+walk);
     if(!bandSame(applied,off) || freezeEpochSeen!=0)return 787;
   }
   // Command 0 clears the offset and the shift; with command 2 it pins again from where the head is then.
   {
     clean(12090);freeze(11,0,up);head(12090.01,rawHead);head(12090.02,rawHead+walk);
     local.command=0;
     const auto out=run(0,12090.03,pose(rawHead+walk+walk,headMotion));
     if(!bandSame(applied,Transform{}) || !closeTo(published(),{0,0,0}) || !closeTo(freezeShift,{0,0,0}) || !closeTo(moving(out),headMotion))return 788;
     local.command=2;
     const auto first=head(12090.04,rawHead+walk+walk);
     const auto next=head(12090.05,rawHead+walk);
     if(!closeTo(posed(first),rawHead+walk+walk) || !closeTo(posed(next),posed(first)) || !closeTo(freezeShift,V{}-walk))return 789;
   }
   // A dead app: cleared; its block does not run again when the app is back, only a new write does.
   {
     clean(12100);freeze(12,0,up);head(12100.01,rawHead);head(12100.02,rawHead+walk);
     local.heartbeat=static_cast<LONG>(GetTickCount())-5000;flightTestTime=12100.03;
     auto q=pose(rawHead+walk,headMotion);process(0,q);
     if(!bandSame(applied,Transform{}) || !closeTo(published(),{0,0,0}) || !closeTo(moving(q),headMotion))return 790;
     head(12100.04,rawHead+walk);head(12100.05,rawHead);
     if(!bandSame(applied,Transform{}) || local.freezeAckEpoch!=0 || !closeTo(freezeShift,{0,0,0}))return 791;
     freeze(12,0,up);head(12100.06,rawHead);head(12100.07,rawHead+walk);
     if(local.freezeAckEpoch!=12 || !closeTo(freezeShift,walk))return 792;
   }
   // Torn and unfinished blocks are ignored.
   {
     clean(12110);freeze(13,0,up);head(12110.01,rawHead);
     freeze(14,0,up);
     freezeReadHook=[](){channel->freezeEpoch=0;channel->freezeSequence=channel->freezeSequence+2;freezeReadHook=nullptr;}; // the app finishes another block while the driver reads this one
     head(12110.02,rawHead+walk);
     if(local.freezeAckEpoch!=13 || !closeTo(freezeShift,walk))return 793;
     freeze(13,0,up);head(12110.03,rawHead+walk);
     local.freezeSequence=local.freezeSequence+1;local.freezeEpoch=0; // odd: being written
     head(12110.04,rawHead+walk+walk);
     if(local.freezeAckEpoch!=13 || !closeTo(freezeShift,walk+walk))return 794;
     local.freezeSequence=local.freezeSequence+1;
   }
   // A bad up axis: the whole block is ignored (epoch and flag), the last good one stays. Lengths just inside 0.5..1.5 are good.
   {
     clean(12120);freeze(15,0,up);head(12120.01,rawHead);
     const V bad[]={{0,std::nan(""),0},{0,.4,0},{0,1.6,0},{0,std::numeric_limits<double>::infinity(),0},{0,0,0}};
     int k=0;
     for(const V& axis:bad){
       freeze(20+k,1,axis);
       const V at0=rawHead+V{.1*(k+1),-.1*(k+1),0};
       const auto out=head(12120.02+k*.01,at0);
       if(local.freezeAckEpoch!=15 || !closeTo(posed(out),{rawHead.x,at0.y,rawHead.z}))return 795;
       ++k;
     }
     freeze(26,0,{0,.6,0});head(12120.1,rawHead);
     if(local.freezeAckEpoch!=26)return 796;
     freeze(27,0,{0,1.4,0});head(12120.11,rawHead);
     if(local.freezeAckEpoch!=27)return 796;
   }
   // A head pose that is not finite changes nothing, and the next good one counts from the last good one.
   {
     clean(12130);applied=turned;freeze(28,0,up);head(12130.01,rawHead);
     const auto good=head(12130.02,rawHead+walk);
     rotationPivot={1,2,3};
     const Transform kept=applied;const V shift=freezeShift;
     head(12130.03,{std::nan(""),1,1});
     auto spun=pose(rawHead+V{5,0,0});spun.qWorldFromDriverRotation={std::nan(""),0,0,0};
     run(0,12130.04,spun);
     if(!bandSame(applied,kept) || !closeTo(freezeShift,shift) || !closeTo(rotationPivot,{1,2,3}))return 797;
     const auto after=head(12130.05,rawHead+walk+walk);
     if(!closeTo(posed(after),posed(good)) || !closeTo(freezeShift,walk+walk))return 798;
     rotationPivot={};
     // A head velocity that is not finite is not passed on to the other devices.
     run(0,12130.06,pose(rawHead+walk+walk,{std::nan(""),0,0},{0,std::numeric_limits<double>::infinity(),0}));
     const auto held=run(1,12130.061,pose(rawHead,handSpeed,handSpeed));
     if(!closeTo(moving(held),rotate(turned.rotation,handSpeed)) || !closeTo(pushing(held),rotate(turned.rotation,handSpeed)))return 799;
   }
   // A hold while frozen drags only by the hand's movement relative to the body.
   {
     clean(12140);applied=turned;freeze(29,0,up);
     const V reach{0,-.5,-.3},pull{.1,.2,-.15};
     local.command=holdCommand;head(12140.01,rawHead);hand(12140.011,rawHead+reach);
     head(12140.02,rawHead+walk);hand(12140.021,rawHead+walk+reach);
     if(heldDevice!=1 || !closeTo(applied.translation,turned.translation-rotate(turned.rotation,walk)) || gravitySpeed!=0)return 800;
     const Transform before=applied;
     hand(12140.03,rawHead+walk+reach+pull);
     if(!closeTo(applied.translation,before.translation-rotate(turned.rotation,pull)))return 801;
     // A new epoch in the middle of the hold (armed again) does not lose what the hand has not seen yet.
     head(12140.04,rawHead+walk+walk);
     const V hold=rawHead+walk+walk+reach+pull;
     freeze(30,0,up);head(12140.05,rawHead+walk+walk);
     const Transform still=applied;
     hand(12140.051,hold);
     if(!closeTo(applied.translation,still.translation))return 802;
     local.command=2;head(12140.06,rawHead+walk+walk);
   }
   // Turning the hand while walking keeps the hand's seen point (also rotation only, where the pivot alone decides it).
   for(int only=0;only<2;++only){
     clean(12150+only);applied=turned;freeze(31,0,up);
     const V reach{.4,-.5,-.3};
     local.command=holdCommand+only*32768;head(12150.01+only,rawHead);
     const auto first=hand(12150.011+only,rawHead+reach);
     head(12150.02+only,rawHead+walk);
     auto twisted=pose(rawHead+walk+reach);twisted.qRotation=unit(Q{std::cos(.2),0,std::sin(.2),0});
     const auto out=run(1,12150.021+only,twisted);
     if(gravitySpeed!=0 || !closeTo(posed(out),posed(first)) || std::abs(applied.rotation.y-turned.rotation.y)<.05)return 803;
     local.command=2;head(12150.03+only,rawHead+walk);
   }
   // The drag acceleration uses the hand's speed less the head's.
   {
     clean(12160);local.accelerationSteps=4;freeze(32,0,up);
     const V reach{0,-.5,-.3},pull{.1,0,0},pace{1.5,0,0};
     local.command=holdCommand;run(0,12160.01,pose(rawHead,pace));run(1,12160.011,pose(rawHead+reach,pace));
     run(0,12160.02,pose(rawHead+walk,pace));
     const Transform before=applied;
     run(1,12160.021,pose(rawHead+walk+reach+pull,pace));
     if(!closeTo(applied.translation,before.translation-pull))return 804;
     local.accelerationSteps=0;local.command=2;head(12160.03,rawHead+walk);
   }
   // A cancelled hold after walking does not jump by the walk.
   {
     clean(12170);applied=turned;freeze(33,0,up);
     const V reach{0,-.5,-.3};
     local.command=holdCommand;const auto first=head(12170.01,rawHead);hand(12170.011,rawHead+reach);
     hand(12170.02,rawHead+reach+V{.5,0,0});
     head(12170.03,rawHead+walk);
     local.command=3;
     const auto out=head(12170.04,rawHead+walk);
     if(!closeTo(posed(out),posed(first)))return 805;
   }
   // A spin glide while walking keeps its pivot.
   {
     clean(12180);applied=turned;freeze(34,0,up);head(12180.01,rawHead);
     rotationPivot=rawHead+V{.5,-.3,.2};angularVelocity={0,1,0};
     const V pivotSeen=seen(rotationPivot);
     local.command=-1;
     for(int i=1;i<=10;++i){
       head(12180.01+i*.01,rawHead+scaled(walk,i*.1));
       if(!closeTo(seen(rotationPivot),pivotSeen,1e-7))return 806;
     }
     if(std::abs(applied.rotation.y-turned.rotation.y)<.02)return 807;
     local.command=2;angularVelocity={};rotationPivot={};head(12180.2,rawHead+walk);
   }
   // Pinned height over the glide floor: crouching does not let gravity pull the head down.
   {
     clean(12190);freeze(35,1,up);head(12190.01,rawHead);
     local.gravity=100;local.command=-1;
     const V crouched=rawHead+V{0,-.5,0};
     for(int i=1;i<=90;++i){
       const auto out=head(12190.01+i/90.0,crouched);
       if(std::abs(posed(out).y-rawHead.y)>.01)return 808;
     }
     local.gravity=0;local.command=2;gravitySpeed=0;glideVelocity={};head(12191.5,crouched);
   }
   // A Reset Offset SET (turn pivot 66): its offset exactly, the walked shift dropped with the old one, and Freeze goes on from there.
   {
     clean(12200);freeze(36,0,up);head(12200.01,rawHead);head(12200.02,rawHead+walk);
     {
       const LONG seq=local.turnSequence&~1;
       local.turnSequence=seq+1;
       local.turnEpoch=700;local.turnPivot=66;local.turnAxis[0]=0;local.turnAxis[1]=1;local.turnAxis[2]=0;local.turnAngle=.75f;local.turnSeconds=0;
       local.turnPoint[0]=1.5f;local.turnPoint[1]=.25f;local.turnPoint[2]=-2.5f;
       local.turnSequence=seq+2;
     }
     const auto set=head(12200.03,rawHead+walk);
     const Q q{std::cos(.375),0,std::sin(.375),0};
     const V point{1.5,.25,-2.5};
     if(std::abs(applied.rotation.y-q.y)>1e-6 || !closeTo(applied.translation,point-rotate(q,point),1e-6) || !closeTo(published(),{0,0,0}))return 809;
     const auto next=head(12200.04,rawHead);
     if(!closeTo(posed(next),posed(set),1e-6) || !closeTo(freezeShift,V{}-walk))return 810;
     local.turnSequence=(local.turnSequence&~1)+1;local.turnEpoch=0;local.turnPivot=0;local.turnSequence=local.turnSequence+1;
     head(12200.05,rawHead);
   }
   // A band epoch on: no shift and no velocity taken off; after it Freeze counts from where the head is then.
   {
     clean(12210);freeze(37,0,up);head(12210.01,rawHead);
     auto band=[&](LONG epoch){
       const LONG seq=local.bandSequence&~1;
       local.bandSequence=seq+1;
       local.bandEpoch=epoch;local.bandFlags=0;local.bandOmega=5;local.bandDamping=1;local.bandTurnDamping=1;local.bandGravity=0;local.bandFloorAxis[0]=0;local.bandFloorAxis[1]=1;local.bandFloorAxis[2]=0;local.bandFloorLimit=0;
       local.bandSequence=seq+2;
     };
     band(3);head(12210.02,rawHead);
     const auto out=run(0,12210.03,pose(rawHead+walk,headMotion));
     if(!bandSame(applied,Transform{}) || !closeTo(freezeShift,{0,0,0}) || !closeTo(moving(out),headMotion))return 811;
     band(0);head(12210.04,rawHead+walk);head(12210.05,rawHead+walk+walk);
     if(!closeTo(freezeShift,walk) || !closeTo(applied.translation,V{}-walk))return 812;
     local.bandSequence=0;resetBand();
   }
   // A swing epoch on: the same.
   {
     clean(12220);freeze(38,0,up);head(12220.01,rawHead);
     auto swing=[&](LONG epoch){
       const LONG seq=local.swingSequence&~1;
       local.swingSequence=seq+1;
       local.swingEpoch=epoch;local.swingFlags=0;local.swingAxis[0]=1;local.swingAxis[1]=0;local.swingAxis[2]=0;local.swingPoint[0]=2;local.swingPoint[1]=4;local.swingPoint[2]=3;
       local.swingOmega2=1;local.swingDrag=local.swingBrake=local.swingBrakeFriction=local.swingPushRate=0;local.swingBrakeZone=.45f;
       local.swingSequence=seq+2;
     };
     swing(3);head(12220.015,rawHead);
     const auto out=run(0,12220.02,pose(rawHead+walk,headMotion));
     if(!bandSame(applied,Transform{}) || !closeTo(freezeShift,{0,0,0}) || !closeTo(moving(out),headMotion))return 813;
     swing(0);head(12220.025,rawHead+walk);head(12220.03,rawHead+walk+walk);
     if(!closeTo(freezeShift,walk))return 814;
     local.swingSequence=0;resetSwing();
   }
   // Ack and shift are written inside the poseSequence pair.
   {
     static LONG closedSequence,closedAck;static float closedShift;
     clean(12230);freeze(39,0,up);head(12230.01,rawHead);
     poseClosingHook=[](){closedSequence=channel->poseSequence;closedAck=channel->freezeAckEpoch;closedShift=channel->freezeShift[0];};
     head(12230.02,rawHead+walk);
     poseClosingHook=nullptr;
     if(!(closedSequence&1) || closedAck!=39 || std::abs(closedShift-walk.x)>1e-6)return 815;
   }
   // A head position that is finite but absurd is treated like a broken pose: the offset keeps its precision.
   {
     clean(12290);applied=turned;freeze(55,1,up);head(12290.01,rawHead);head(12290.02,rawHead+walk);
     const Transform kept=applied;
     for(const V& wild:{V{1e17,1.7,3},V{2,-1e7,3},V{2,1.7,2e6}})head(12290.03,wild);
     head(12290.04,rawHead+walk);
     if(!bandSame(applied,kept) || !closeTo(freezeShift,walk))return 816;
   }
   // Off and on again (a new epoch) keeps the shift: the glide floor stays where the pinned height is.
   {
     clean(12280);freeze(53,1,up);head(12280.01,rawHead);
     const V sat=rawHead+V{0,-.5,0};
     head(12280.02,sat);freeze(0,0,up);head(12280.03,sat);freeze(54,1,up);head(12280.04,sat);
     if(local.freezeAckEpoch!=54 || !closeTo(freezeShift,{0,-.5,0}))return 817;
     local.gravity=100;local.command=-1;
     for(int i=1;i<=90;++i){
       const auto out=head(12280.04+i/90.0,sat);
       if(std::abs(posed(out).y-rawHead.y)>.01)return 817;
     }
     local.gravity=0;local.command=2;gravitySpeed=0;glideVelocity={};head(12281.5,sat);
   }
   // A hand or tracker gets the shift of its own sample time: the head has walked on since its last pose.
   const V pace{1,0,.5},reach{.3,-.4,.1};
   {
     clean(12250);applied=turned;freeze(50,0,up);run(0,12250.01,pose(rawHead,pace));
     const V raw=rawHead+scaled(pace,.01)+reach;
     const auto out=run(1,12250.02,pose(raw,pace));
     if(!closeTo(posed(out),seen(rawHead+reach)))return 818;
     // A stale head pose: no extrapolation. The time and the length are capped.
     headTime=GetTickCount()-400;
     const auto old=run(1,12250.021,pose(raw));
     headTime=GetTickCount();
     const auto late=run(1,12250.5,pose(raw));
     if(!closeTo(posed(old),seen(raw)) || !closeTo(posed(late),seen(raw-scaled(pace,.1))))return 820;
     run(0,12250.51,pose(rawHead,{90,0,0})); // 3.6 m by the hand's sample
     const auto thrown=run(1,12250.55,pose(raw));
     if(!closeTo(posed(thrown),seen(raw-V{1,0,0})))return 821;
     run(0,12250.56,pose(rawHead,{1e30,0,0})); // garbage: no speed at all, so no lead
     const auto garbage=run(1,12250.6,pose(raw));
     if(!closeTo(posed(garbage),seen(raw)))return 821;
   }
   // Also with the offset still the identity (no early return).
   {
     clean(12300);freeze(56,0,up);run(0,12300.01,pose(rawHead,pace));
     const auto out=run(1,12300.02,pose(rawHead,pace));
     if(!bandSame(applied,Transform{}) || !closeTo(posed(out),rawHead-scaled(pace,.01)))return 822;
   }
   // Streamed headset: the pose-sync resend (a sample older than the head pose) and the latched normal update alike.
   {
     clean(12260);applied=turned;local.requiresDisplayCorrection=1;resetPoseSync();freeze(51,0,up);
     ResendBatch batch;
     auto headBatch=[&](double t,V position){at(t);auto q=pose(position,pace);process(0,q,false,nullptr,&batch);return q;};
     auto on=[&](double t){return rawHead+scaled(pace,t-12260.02);}; // the head walks at `pace`
     headBatch(12260.01,rawHead);headBatch(12260.02,rawHead);
     run(1,12260.027,pose(on(12260.027)+reach,pace));
     const auto walked=headBatch(12260.031,on(12260.031));
     const V want=posed(walked)+rotate(turned.rotation,reach);
     if(batch.count!=1 || !closeTo(posed(batch.entries[0].pose),want))return 819;
     const auto normal=run(1,12260.04,pose(on(12260.04)+reach,pace));
     if(!closeTo(posed(normal),want))return 819;
     local.requiresDisplayCorrection=0;resetPoseSync();
   }
   // The hold uses the same shift: a hand sampled before the head in each frame drags nothing while you walk.
   {
     clean(12270);applied=turned;freeze(52,0,up);
     const V below{0,-.5,-.3};
     auto on=[&](double t){return rawHead+scaled(pace,t-12270.01);};
     local.command=holdCommand;run(0,12270.01,pose(rawHead,pace));
     run(1,12270.02,pose(on(12270.02)+below,pace));run(1,12270.03,pose(on(12270.03)+below,pace));
     if(heldDevice!=1 || !closeTo(applied.translation,turned.translation))return 824;
     run(0,12270.04,pose(on(12270.04),pace));run(1,12270.05,pose(on(12270.05)+below,pace));
     if(!closeTo(applied.translation,turned.translation-rotate(turned.rotation,scaled(pace,.03))))return 824;
     local.command=2;head(12270.06,on(12270.06));
   }
   // A garbage head velocity or acceleration is not taken off a hand; each is judged on its own, and a normal one still is.
   {
     clean(12310);freeze(57,1,up);head(12310.01,rawHead);
     const V own{.5,-.25,2},ownPush{3,1,-2},slow{1,0,0};
     double t=12310.02;
     auto handAfter=[&](V velocity,V acceleration){run(0,t,pose(rawHead,velocity,acceleration));const auto out=run(1,t+.001,pose(rawHead,own,ownPush));t+=.01;return out;};
     for(const double bad:{1e6,-1e6,1e308,std::numeric_limits<double>::infinity(),std::numeric_limits<double>::quiet_NaN()}){
       const auto out=handAfter({bad,0,0},{0,bad*1000,0});
       if(!closeTo(moving(out),own) || !closeTo(pushing(out),ownPush))return 913; // NaN and Inf fail closeTo
     }
     const auto speedOnly=handAfter(slow,{0,0,1e9}),pushOnly=handAfter({0,1e6,0},headPush);
     if(!closeTo(moving(speedOnly),own-slow) || !closeTo(pushing(speedOnly),ownPush) || !closeTo(moving(pushOnly),own) || !closeTo(pushing(pushOnly),ownPush-headPush))return 913;
     const auto normal=handAfter(slow,headPush);
     if(!closeTo(moving(normal),own-slow) || !closeTo(pushing(normal),ownPush-headPush))return 913;
   }
   // Held devices (freezeFlags bit n = device n, freezeDevicesHigh bit n = device 32+n): the position is held, the rotation stays the device's own.
   {
     LONG heightBit=1; // the height held too (all three axes), until the height-free cases below clear it
     auto keep=[&](LONG epoch,LONG flags,uint64_t devices,V axis=V{0,1,0}){
       const LONG seq=local.freezeSequence&~1;
       local.freezeSequence=seq+1;
       local.freezeEpoch=epoch;local.freezeFlags=static_cast<LONG>(static_cast<uint32_t>(devices))|flags|heightBit;local.freezeDevicesHigh=static_cast<LONG>(static_cast<uint32_t>(devices>>32));
       local.freezeUp[0]=float(axis.x);local.freezeUp[1]=float(axis.y);local.freezeUp[2]=float(axis.z);
       local.freezeSequence=seq+2;
     };
     const uint64_t one=2; // device 1
     const V a=rawHead+V{.3,-.4,.1},b=a+V{.2,.1,-.3},c=a+V{-.5,.3,.2};
     // The hand moves, its seen place does not; rotation and angular velocity are those of a device that is not held, linear motion is zero.
     {
       clean(12500);applied=turned;keep(60,0,one);head(12500.01,rawHead);
       const auto first=run(1,12500.011,pose(a,handSpeed,handSpeed));
       if(!closeTo(posed(first),seen(a)) || !closeTo(moving(first),rotate(turned.rotation,handSpeed)))return 948; // the pinning pose is unchanged
       auto in=pose(b,handSpeed,handSpeed);in.qRotation=unit(Q{std::cos(.3),std::sin(.3),0,0});
       in.vecAngularVelocity[0]=.1;in.vecAngularVelocity[1]=.2;in.vecAngularVelocity[2]=.3;in.vecAngularAcceleration[1]=.4;
       const auto out=run(1,12500.02,in),loose=run(2,12500.021,in);
       if(!closeTo(posed(out),posed(first)) || !closeTo(moving(out),{0,0,0}) || !closeTo(pushing(out),{0,0,0}))return 949;
       if(std::memcmp(&out.qRotation,&loose.qRotation,sizeof out.qRotation) || std::memcmp(&out.qWorldFromDriverRotation,&loose.qWorldFromDriverRotation,sizeof out.qRotation) ||
          std::memcmp(out.vecAngularVelocity,loose.vecAngularVelocity,sizeof out.vecAngularVelocity) || std::memcmp(out.vecAngularAcceleration,loose.vecAngularAcceleration,sizeof out.vecAngularAcceleration))return 950;
       // Bit clear: as without the feature.
       if(!closeTo(posed(loose),seen(b)) || !closeTo(moving(loose),rotate(turned.rotation,handSpeed)) || !closeTo(pushing(loose),rotate(turned.rotation,handSpeed)) || freezePinned[2])return 951;
       // Through a turned and moved driver frame the held place is the same.
       const Q frame{std::cos(.7),0,std::sin(.7),0};const V origin{.5,.2,-.1};
       auto framed=pose(rotate(inverse(frame),c-origin));framed.qWorldFromDriverRotation=frame;
       framed.vecWorldFromDriverTranslation[0]=origin.x;framed.vecWorldFromDriverTranslation[1]=origin.y;framed.vecWorldFromDriverTranslation[2]=origin.z;
       if(!closeTo(posed(run(1,12500.03,framed)),posed(first)))return 952;
       // The head walks 1 m: head and device are both seen in place. It crouches (height held): head and device keep their height.
       const auto before=head(12500.04,rawHead);
       const auto walked=head(12500.05,rawHead+walk);
       if(!closeTo(posed(walked),posed(before)) || !closeTo(posed(run(1,12500.051,pose(b+walk))),posed(first)))return 953;
       const auto low=head(12500.06,rawHead+walk+V{0,-.5,0});
       if(!closeTo(posed(low),posed(before)) ||!closeTo(posed(run(1,12500.061,pose(b+walk+V{0,-.5,0}))),posed(first)))return 954;
     }
     // Devices 31, 32 and 63 through the two words; their neighbours are free. Flags bit 0 (the height) never holds the headset.
     {
       clean(12510);applied=turned;const uint64_t set=(1ull<<31)|(1ull<<32)|(1ull<<63);
       keep(61,1,set);head(12510.01,rawHead);
       for(unsigned device:{31u,32u,63u,30u,33u,62u})run(device,12510.011,pose(a));
       for(unsigned device:{31u,32u,63u})if(!closeTo(posed(run(device,12510.02,pose(b))),seen(a)))return 955;
       for(unsigned device:{30u,33u,62u})if(!closeTo(posed(run(device,12510.02,pose(b))),seen(b)))return 956;
       if(freezeNow.devices!=set || freezePinned[0])return 957;
       freezeNow.devices|=1;auto own=pose(a);
       holdFrozenPlace(own,0,12510.03,GetTickCount());holdFrozenPlace(own,0,12510.04,GetTickCount());
       if(freezePinned[0] || own.vecPosition[0]!=a.x || own.vecPosition[1]!=a.y || own.vecPosition[2]!=a.z)return 958;
       local.freezeDevicesHigh=0;
     }
     // Epoch 0, and the bit cleared on the same epoch: at its real place again. Set again: held from where it is then.
     for(int off=0;off<2;++off){
       const double t=12520+off;
       clean(t);applied=turned;keep(62,0,one);head(t+.01,rawHead);run(1,t+.011,pose(a));
       keep(off ? 62 : 0,0,off ? 0 : one);head(t+.02,rawHead);
       if(!closeTo(posed(run(1,t+.021,pose(b))),seen(b)))return 959;
       keep(off ? 62 : 63,0,one);head(t+.03,rawHead);run(1,t+.031,pose(c));
       if(!closeTo(posed(run(1,t+.04,pose(a))),seen(c)))return 960;
     }
     // Command 0 drops the pins, whether the device sends a pose meanwhile or not.
     {
       clean(12530);applied=turned;keep(64,0,one);head(12530.01,rawHead);run(1,12530.011,pose(a));
       local.command=0;head(12530.02,rawHead);
       if(!closeTo(posed(run(1,12530.021,pose(b))),b))return 961;
       local.command=2;head(12530.03,rawHead);
       if(!closeTo(posed(run(1,12530.031,pose(c))),b))return 962;
       local.command=0;head(12530.04,rawHead);local.command=2;head(12530.05,rawHead);
       if(!closeTo(posed(run(1,12530.051,pose(c))),c) || !closeTo(posed(run(1,12530.06,pose(a))),c))return 963;
     }
     // A dead app drops them too.
     {
       clean(12540);keep(65,0,one);head(12540.01,rawHead);run(1,12540.011,pose(a));
       local.heartbeat=static_cast<LONG>(GetTickCount())-5000;flightTestTime=12540.02;
       auto q=pose(rawHead);process(0,q);
       if(freezePinned[1])return 964;
       keep(65,0,one);head(12540.03,rawHead);
       if(!closeTo(posed(run(1,12540.031,pose(b))),b) || !closeTo(posed(run(1,12540.04,pose(c))),b))return 965;
     }
     // So does a SET (turn pivot 66).
     {
       clean(12550);keep(66,0,one);head(12550.01,rawHead);run(1,12550.011,pose(a));
       const LONG seq=local.turnSequence&~1;
       local.turnSequence=seq+1;
       local.turnEpoch=710;local.turnPivot=66;local.turnAxis[0]=0;local.turnAxis[1]=1;local.turnAxis[2]=0;local.turnAngle=.75f;local.turnSeconds=0;
       local.turnPoint[0]=1.5f;local.turnPoint[1]=.25f;local.turnPoint[2]=-2.5f;
       local.turnSequence=seq+2;
       head(12550.02,rawHead);
       if(!closeTo(posed(run(1,12550.021,pose(b))),seen(b)) || !closeTo(posed(run(1,12550.03,pose(c))),seen(b)))return 966;
       local.turnSequence=(local.turnSequence&~1)+1;local.turnEpoch=0;local.turnPivot=0;local.turnSequence=local.turnSequence+1;
       head(12550.04,rawHead);
     }
     // A broken pose of a held device: nothing is written and the pin stays.
     {
       clean(12560);applied=turned;keep(67,0,one);head(12560.01,rawHead);run(1,12560.011,pose(a));
       const V pin=freezePin[1];
       auto broken=pose({std::nan(""),1,1},handSpeed);
       auto spun=pose(b,handSpeed);spun.qWorldFromDriverRotation={std::nan(""),0,0,0};
       auto wild=pose({1e17,0,0},handSpeed);
       auto invalid=pose(b,handSpeed);invalid.poseIsValid=false;
       double t=12560.02;
       for(const auto& in:{broken,spun,wild,invalid}){
         auto q=in;holdFrozenPlace(q,1,t,GetTickCount());
         if(std::memcmp(&q,&in,sizeof q) || !freezePinned[1] || !closeTo(freezePin[1],pin))return 967;
         run(1,t,in);t+=.001;
       }
       if(!closeTo(freezePin[1],pin) || !closeTo(posed(run(1,12560.03,pose(b))),seen(a)))return 968;
     }
     // Streamed headset: the pose-sync resend carries the held place, with no linear motion, while the head walks.
     {
       clean(12570);applied=turned;local.requiresDisplayCorrection=1;resetPoseSync();keep(68,0,one);
       ResendBatch batch;
       const V pace{1,0,.5};
       auto headBatch=[&](double t,V position){at(t);auto q=pose(position,pace);process(0,q,false,nullptr,&batch);};
       headBatch(12570.01,rawHead);headBatch(12570.02,rawHead);
       const auto first=run(1,12570.027,pose(a,handSpeed,handSpeed));
       run(1,12570.028,pose(b,handSpeed,handSpeed));
       headBatch(12570.031,rawHead+walk);
       if(batch.count!=1 || !closeTo(posed(batch.entries[0].pose),posed(first)) || !closeTo(moving(batch.entries[0].pose),{0,0,0}) || !closeTo(pushing(batch.entries[0].pose),{0,0,0}))return 969;
       if(!closeTo(posed(run(1,12570.04,pose(c,handSpeed))),posed(first)))return 970;
       local.requiresDisplayCorrection=0;resetPoseSync();
     }
     // A hold (cmd >= 16) by a held device still drags by the real hand movement, and the held device moves with the space.
     {
       clean(12580);applied=turned;keep(69,0,one);
       const V pull{.1,.2,-.15};
       local.command=holdCommand;head(12580.01,rawHead);hand(12580.011,a);
       const Transform before=applied;
       const auto out=hand(12580.02,a+pull);
       if(heldDevice!=1 || !closeTo(applied.translation,before.translation-rotate(turned.rotation,pull)) || !closeTo(posed(out),seen(a)))return 971;
       local.command=2;head(12580.03,rawHead);
     }
     // A torn block: the device words are not taken.
     {
       clean(12590);keep(70,0,one);head(12590.01,rawHead);
       freezeReadHook=[](){channel->freezeFlags=1<<2;channel->freezeDevicesHigh=1;channel->freezeSequence=channel->freezeSequence+2;freezeReadHook=nullptr;};
       keep(70,0,(1ull<<3)|(1ull<<40));head(12590.02,rawHead);
       if(freezeNow.devices!=one)return 972;
       head(12590.03,rawHead);
       if(freezeNow.devices!=((1ull<<2)|(1ull<<32)))return 973;
       local.freezeDevicesHigh=0;
     }
     // Turned off while the device sleeps (bit cleared, or epoch 0) and on again: it is held from where it wakes up, not at the old pin.
     for(int off=0;off<2;++off){
       const double t=12600+off;
       clean(t);applied=turned;keep(71,0,one);head(t+.01,rawHead);run(1,t+.011,pose(a));
       keep(off ? 0 : 71,0,off ? one : 0);head(t+.02,rawHead);head(t+.03,rawHead);
       keep(off ? 72 : 71,0,one);head(t+.04,rawHead);
       if(!closeTo(posed(run(1,t+.041,pose(c))),seen(c)) || !closeTo(posed(run(1,t+.05,pose(b))),seen(c)))return 975+off;
     }
     // The device's origin is held, not its tracking point: turning a held device moves the point around the lever.
     {
       clean(12610);applied=turned;keep(73,0,one);head(12610.01,rawHead);
       const V offset{0,0,.1};
       auto levered=[&](V position,Q turn){auto q=pose(position);q.qRotation=turn;q.vecDriverFromHeadTranslation[2]=offset.z;return q;};
       auto origin=[&](const vr::DriverPose_t& q){return posed(q)+rotate(unit(mul(q.qWorldFromDriverRotation,q.qRotation)),offset);};
       const Q straight{1,0,0,0},quarter{std::sqrt(.5),0,std::sqrt(.5),0};
       run(1,12610.011,levered(a,straight));
       const V moved=a+offset-rotate(quarter,offset);
       const auto still=run(1,12610.02,levered(a,quarter)),away=run(1,12610.03,levered(b,quarter));
       if(!closeTo(origin(still),seen(a+offset)) || !closeTo(readVec(still.vecPosition),moved))return 977;
       if(!closeTo(origin(away),seen(a+offset)) || !closeTo(readVec(away.vecPosition),moved) || !closeTo(moving(away),{0,0,0}))return 978;
       const V pin=freezePin[1];
       auto lost=levered(b,straight);lost.vecDriverFromHeadTranslation[0]=std::nan("");
       auto long_=levered(b,straight);long_.vecDriverFromHeadTranslation[1]=11;
       auto spun=levered(b,{std::nan(""),0,0,0});
       for(const auto& in:{lost,long_,spun}){
         auto q=in;holdFrozenPlace(q,1,12610.04,GetTickCount());
         if(std::memcmp(&q,&in,sizeof q) || !freezePinned[1] || !closeTo(freezePin[1],pin))return 979;
       }
     }
     // The velocity of a Snap Roll is taken at the held point, not where the real hand is (1 m away).
     {
       clean(12620);keep(74,0,one);head(12620.01,rawHead);run(1,12620.011,pose(a));
       const V point{1.5,.25,-2.5};
       const LONG seq=local.turnSequence&~1;
       local.turnSequence=seq+1;
       local.turnEpoch=711;local.turnPivot=65;local.turnAxis[0]=0;local.turnAxis[1]=1;local.turnAxis[2]=0;local.turnAngle=1.2f;local.turnSeconds=2;
       local.turnPoint[0]=float(point.x);local.turnPoint[1]=float(point.y);local.turnPoint[2]=float(point.z);
       local.turnSequence=seq+2;
       for(int i=1;i<=10;++i)head(12620.02+i*.05,rawHead);
       const auto out=run(1,12620.57,pose(a+V{1,0,0}));
       const V spin=scaled(rotate(applied.rotation,{0,1,0}),turnRate);
       if(turnRate<.1 || !closeTo(posed(out),seen(a),1e-6) || !closeTo(moving(out),cross(spin,posed(out)-seen(point)),1e-6))return 980;
       local.turnSequence=(local.turnSequence&~1)+1;local.turnEpoch=0;local.turnPivot=0;local.turnSequence=local.turnSequence+1;
       head(12620.6,rawHead);turnEpochSeen=0;
     }
     // Without the height flag a held device is held only across freezeUp: along it, it is where it really is. Velocity and acceleration likewise.
     heightBit=0;
     {
       clean(12700);applied=turned;keep(80,0,one);head(12700.01,rawHead);
       const V pace{2,.5,-1},push{1,-3,4},high=a+V{0,.3,0};
       run(1,12700.011,pose(a,handSpeed,handSpeed));
       const auto out=run(1,12700.02,pose(a+V{.4,.3,.3},pace,push));
       if(!closeTo(posed(out),seen(high)) || !closeTo(freezePin[1],high))return 981;
       if(!closeTo(moving(out),rotate(turned.rotation,{0,pace.y,0})) || !closeTo(pushing(out),rotate(turned.rotation,{0,push.y,0})))return 982;
       // The flag set on the same epoch: it stays at the height it has, not at the first one. Cleared again: the height follows at once.
       heightBit=1;keep(80,0,one);head(12700.03,rawHead);
       const auto locked=run(1,12700.031,pose(b,pace,push)),later=run(1,12700.04,pose(a+V{.1,-.6,.1},pace,push));
       for(const auto& q:{locked,later})if(!closeTo(posed(q),seen(high)) || !closeTo(moving(q),{0,0,0}) || !closeTo(pushing(q),{0,0,0}))return 983;
       heightBit=0;keep(80,0,one);head(12700.05,rawHead);
       if(!closeTo(posed(run(1,12700.051,pose(b))),seen({a.x,b.y,a.z})))return 984;
       // The head walks and crouches: a device that stays where it is does not move.
       const auto still=run(1,12700.06,pose(a));
       head(12700.07,rawHead+walk+V{0,-.5,0});
       if(!closeTo(posed(run(1,12700.071,pose(a+walk))),posed(still)))return 985;
       // NaN, Inf and absurd motion: nothing of it gets into the pose or the pin.
       const double bad=std::numeric_limits<double>::quiet_NaN();
       double t=12700.08;
       for(const V& wrong:{V{bad,bad,bad},V{0,std::numeric_limits<double>::infinity(),0},V{0,1e9,0}}){
         const auto q=run(1,t,pose(a+walk,wrong,wrong));t+=.001;
         if(!closeTo(posed(q),posed(still)) || !closeTo(moving(q),{0,0,0}) || !closeTo(pushing(q),{0,0,0}) || !bandFinite(freezePin[1]))return 986;
       }
     }
     // A tilted freezeUp is the free axis, not world Y; the device's driver frame is turned as well.
     {
       const V tilt{.6,.8,0},side{.8,-.6,0},pace{2,.5,-1},origin{.5,.2,-.1};
       const Q frame{std::cos(.7),std::sin(.7),0,0};
       auto framed=[&](V position){
         const V own=rotate(inverse(frame),pace);
         auto q=pose(rotate(inverse(frame),position-origin),own,own);q.qWorldFromDriverRotation=frame;
         q.vecWorldFromDriverTranslation[0]=origin.x;q.vecWorldFromDriverTranslation[1]=origin.y;q.vecWorldFromDriverTranslation[2]=origin.z;
         return q;
       };
       clean(12710);applied=turned;keep(81,0,one,tilt);head(12710.01,rawHead);run(1,12710.011,framed(a));
       const auto out=run(1,12710.02,framed(a+scaled(tilt,.3)+scaled(side,.2)+V{0,0,.4}));
       const V part=rotate(turned.rotation,scaled(tilt,dot(pace,tilt)));
       if(!closeTo(posed(out),seen(a+scaled(tilt,.3)),1e-6) || !closeTo(moving(out),part,1e-6) || !closeTo(pushing(out),part,1e-6))return 987;
     }
     // The pose-sync resend of a held device follows the same rule.
     {
       clean(12720);applied=turned;local.requiresDisplayCorrection=1;resetPoseSync();keep(82,0,one);
       ResendBatch batch;
       const V pace{1,0,.5},own{2,.5,-1};
       auto headBatch=[&](double t,V position){at(t);auto q=pose(position,pace);process(0,q,false,nullptr,&batch);};
       headBatch(12720.01,rawHead);headBatch(12720.02,rawHead);
       const auto first=run(1,12720.027,pose(a,own,own));
       run(1,12720.028,pose(b,own,own));
       headBatch(12720.031,rawHead+walk);
       const V raised=posed(first)+V{0,b.y-a.y,0},part{0,own.y,0};
       if(batch.count!=1 || !closeTo(posed(batch.entries[0].pose),raised) || !closeTo(moving(batch.entries[0].pose),part) || !closeTo(pushing(batch.entries[0].pose),part))return 988;
       local.requiresDisplayCorrection=0;resetPoseSync();
     }
     // The shift already has a part along up (crouched with the height held), then the height is freed on the same epoch: the device is at its real height at once.
     {
       const V low=rawHead+V{0,-.5,0},to=a+V{.4,.3,.3};
       heightBit=1;clean(12730);applied=turned;keep(83,0,one);head(12730.01,rawHead);run(1,12730.011,pose(a));
       head(12730.02,low);
       heightBit=0;keep(83,0,one);head(12730.03,low);
       if(!closeTo(freezeShift,{0,-.5,0}) || !closeTo(posed(run(1,12730.031,pose(to))),seen({a.x,to.y,a.z})))return 989;
     }
     // With the height free it is still the origin that counts: its height is the real origin's (raw + lever), its sideways place the held one.
     {
       const V offset{0,0,.1},to=a+V{.4,.3,.3};
       const Q tipped{std::sqrt(.5),-std::sqrt(.5),0,0};
       auto levered=[&](V position,Q turn){auto q=pose(position);q.qRotation=turn;q.vecDriverFromHeadTranslation[2]=offset.z;return q;};
       clean(12740);applied=turned;keep(84,0,one);head(12740.01,rawHead);run(1,12740.011,levered(a,{1,0,0,0}));
       const auto out=run(1,12740.02,levered(to,tipped));
       const V real=to+rotate(tipped,offset),origin=posed(out)+rotate(unit(mul(out.qWorldFromDriverRotation,out.qRotation)),offset);
       if(std::abs(real.y-to.y)<.05 || !closeTo(origin,seen({a.x,real.y,a.z+offset.z})))return 990;
     }
     local.command=2;
   }
   // What Provider::Init does with the mapping: the driver's fields are zero but for the versions.
   {
     static Channel fresh;
     std::memset(&fresh,0x5A,sizeof fresh);
     channel=&fresh;initChannel();channel=&local;
     if(fresh.freezeVersion!=3 || fresh.freezeDevicesHigh!=0 || fresh.swingVersion!=1 || fresh.freezeSequence!=0 || fresh.freezeEpoch!=0 || fresh.swingSequence!=0 || fresh.swingEpoch!=0)return 823;
   }
   local.command=0;freeze(0,0,up);head(12240,rawHead);head(12240,rawHead);
   resetFreeze();
   local.heartbeat=GetTickCount();
   flightClock=realFlightClock;
 }
 // Swing (Channel swing block): a pendulum about a fixed raw point, run at 90 poses a second.
 {
   flightClock=flightTestClock;
   resetBand();resetFreeze();resetSwing();resetPoseSync();
   {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   local.gravity=0;local.bounce=0;local.ceiling=0;local.wallCount=0;local.brake=0;local.spinResistance=0;local.smoothing=0;local.accelerationSteps=0;local.pivotDevice=0;local.requiresDisplayCorrection=0;
   local.bandSequence=0;local.turnSequence=0;turnEpochSeen=0;local.flightSequence=0;local.flightStamp=0;local.swingSequence=0;local.freezeSequence=0;
   const double dt=1.0/90,pi=3.14159265358979323846;
   const V rawHead{2,1.5,3},pivot{2,4.5,3},axis{1,0,0}; // 3 m of rope; a positive angle moves the head forward (-z)
   const Transform turned{unit(Q{std::cos(.4),0,std::sin(.4),0}),{1,.2,-2}}; // an offset with a yaw, so a frame mix-up shows
   const float omega2=3.27f,strength=.28f;
   struct Block{LONG epoch,flags,pushes,homes;V point,axis;float omega2,drag,brake,friction,zone,push;};
   const Block plain{0,0,0,0,pivot,axis,omega2,0,0,0,.45f,strength};
   Block block=plain;
   LONG epochs=0;
   double t=13000;
   auto write=[&]{
     const LONG seq=local.swingSequence&~1;
     local.swingSequence=seq+1;
     local.swingEpoch=block.epoch;local.swingFlags=block.flags;local.swingPushCount=block.pushes;local.swingHomeCount=block.homes;
     local.swingPoint[0]=float(block.point.x);local.swingPoint[1]=float(block.point.y);local.swingPoint[2]=float(block.point.z);
     local.swingAxis[0]=float(block.axis.x);local.swingAxis[1]=float(block.axis.y);local.swingAxis[2]=float(block.axis.z);
     local.swingOmega2=block.omega2;local.swingDrag=block.drag;local.swingBrake=block.brake;local.swingBrakeFriction=block.friction;local.swingBrakeZone=block.zone;local.swingPushRate=block.push;
     local.swingSequence=seq+2;
   };
   auto pose=[](V position){
     vr::DriverPose_t q{};q.deviceIsConnected=q.poseIsValid=true;q.qRotation=q.qWorldFromDriverRotation={1,0,0,0};
     q.vecPosition[0]=position.x;q.vecPosition[1]=position.y;q.vecPosition[2]=position.z;
     return q;
   };
   auto run=[&](unsigned device,vr::DriverPose_t q){local.heartbeat=GetTickCount();process(device,q);return q;};
   auto head=[&]{t+=dt;flightTestTime=t;return run(0,pose(rawHead));};
   auto steps=[&](double seconds){for(long long i=std::llround(seconds*90);i>0;--i)head();};
   auto closeTo=[](V a,V b,double tolerance=1e-9){return std::abs(a.x-b.x)<tolerance && std::abs(a.y-b.y)<tolerance && std::abs(a.z-b.z)<tolerance;};
   auto same=[&](const Transform& a,const Transform& b){return std::abs(a.rotation.w-b.rotation.w)<1e-9 && std::abs(a.rotation.x-b.rotation.x)<1e-9 && std::abs(a.rotation.y-b.rotation.y)<1e-9 && std::abs(a.rotation.z-b.rotation.z)<1e-9 && closeTo(a.translation,b.translation);};
   auto seen=[&](V p){return rotate(applied.rotation,p)+applied.translation;};
   auto posed=[](const vr::DriverPose_t& q){return rotate(q.qWorldFromDriverRotation,readVec(q.vecPosition))+readVec(q.vecWorldFromDriverTranslation);};
   auto moving=[](const vr::DriverPose_t& q){return rotate(q.qWorldFromDriverRotation,readVec(q.vecVelocity));};
   auto turning=[](const vr::DriverPose_t& q){return rotate(unit(mul(q.qWorldFromDriverRotation,q.qRotation)),readVec(q.vecAngularVelocity));};
   auto length=[](V v){return std::sqrt(dot(v,v));};
   // A clean offset `from` with the swing off (the push and home counts run on, as the app's do).
   auto clean=[&](const Transform& from){
     local.command=0;const LONG pushes=block.pushes,homes=block.homes;block=plain;block.pushes=pushes;block.homes=homes;write();head();
     resetSwing();local.command=2;head();applied=from;
   };
   auto start=[&](const Transform& from){clean(from);block.epoch=++epochs;write();head();};
   // A running swing at this angle and speed (the offset that goes with them).
   auto put=[&](double angle,double rate){swingAngle=angle;swingRate=rate;applied=compose(swingStart,turnAbout(swingAxis,angle,swingPoint));swingWritten=applied;};
   auto energy=[&]{return .5*swingRate*swingRate+omega2*(1-std::cos(swingAngle));};
   // At rest without a push: nothing moves; ack and state are published.
   start({});steps(3);
   if(!same(applied,Transform{}) || local.swingAckEpoch!=block.epoch || local.swingState!=1 || local.swingAngle!=0 || local.swingRate!=0)return 830;
   // One push from exact rest: forward, paid out over .4 s, adds the push rate.
   start({});block.omega2=.01f;block.push=.25f;++block.pushes;write();steps(.2);
   if(std::abs(swingRate-.125)>.002)return 831;
   steps(.3);
   if(std::abs(swingRate-.25)>.001 || swingAngle<=0 || seen(rawHead).z>=rawHead.z)return 832;
   // From a small angle at rest, either side: forward. Further out: toward the low point. Moving: the way it moves.
   for(double from : {.01,-.01}){
     start({});put(from,0);++block.pushes;write();steps(.2);
     if(swingRate<.1)return 833;
   }
   for(double from : {.5,-.5}){
     start({});block.omega2=.01f;write();put(from,0);++block.pushes;write();steps(.2);
     if(swingRate*from>=0 || std::abs(swingRate)<.1)return 834;
   }
   start({});block.omega2=.01f;write();put(0,-.5);++block.pushes;write();steps(.5);
   if(swingRate>-.7)return 835;
   // A small swing: period 2 pi / sqrt(omega2); the pivot's seen point never moves and the head stays a rope's length from it.
   {
     start(turned);block.push=.05f;++block.pushes;write();
     const V fixedPivot=rotate(turned.rotation,pivot)+turned.translation;
     double last=swingAngle,first=0,latest=0;int crossings=0;
     for(int i=0;i<90*20;++i){
       head();
       if(!closeTo(seen(pivot),fixedPivot) || std::abs(length(seen(rawHead)-fixedPivot)-3)>1e-9)return 836;
       if(last<0 && swingAngle>=0){latest=t-dt*swingAngle/(swingAngle-last);if(!crossings++)first=latest;}
       last=swingAngle;
     }
     const double period=2*pi/std::sqrt(static_cast<double>(omega2));
     if(crossings<4 || std::abs((latest-first)/(crossings-1)-period)>.01*period)return 837;
   }
   // No drag: the energy stays. Air drag .1 takes it away as exp(-.1 t).
   {
     start({});put(2,0);
     const double full=energy();
     for(int i=0;i<900;++i){head();if(std::abs(energy()-full)>.01*full)return 838;}
     start({});block.drag=.1f;write();put(.05,0);
     const double small=energy();steps(10);
     if(std::abs(energy()/small-std::exp(-1.0))>.05)return 839;
   }
   // Foot brake: nothing outside the zone, it slows inside.
   {
     start({});block.brake=1.5f;block.friction=2.4f;write();put(2,0);
     const double full=energy();
     int outside=0;
     while(outside<900){head();if(swingAngle<=.5)break;++outside;if(std::abs(energy()-full)>.001*full)return 840;}
     if(outside<20 || outside>=900)return 840;
     start({});block.brake=1.5f;block.friction=2.4f;write();put(0,1);steps(.1);
     if(swingRate>.7 || swingRate<.4)return 841;
     // It never reverses the motion.
     start({});block.omega2=.01f;block.brake=50;block.friction=200;write();put(0,.3);
     for(int i=0;i<45;++i){head();if(swingRate<0)return 842;}
     if(swingRate!=0)return 842;
     // A slow swing is held still at the low point, and one near it does not start.
     start({});block.brake=1.5f;block.friction=2.4f;write();put(.02,0);
     for(int i=0;i<90;++i){head();if(swingRate!=0 || std::abs(swingAngle-.02)>.0005)return 843;}
     put(0,.2);steps(1);
     if(swingRate!=0 || std::abs(swingAngle)>.05)return 843;
     // Stable at the limits.
     start({});block.brake=50;block.friction=200;write();put(0,20);
     for(int i=0;i<180;++i){head();if(!std::isfinite(swingAngle) || !(swingRate>=0 && swingRate<=20))return 844;}
     if(swingRate!=0 || swingAngle<=0 || swingAngle>.45)return 844;
     start({});block.omega2=.01f;block.push=50;block.pushes+=3;write();
     for(int i=0;i<90;++i){head();if(std::abs(swingRate)>20)return 845;}
     if(swingRate<19.9)return 845;
   }
   // Enough pushes take it over the top.
   {
     start({});block.drag=.03f;write();
     bool over=false;
     for(int i=0;i<90*200 && !over;++i){if(i%150==0){++block.pushes;write();}head();over=std::abs(swingAngle)>pi;}
     if(!over)return 846;
   }
   // Home: in one pose, the push under way dropped; the swing stays on.
   start(turned);put(1,.8);++block.pushes;write();head();
   ++block.homes;write();head();
   if(!same(applied,turned) || swingAngle!=0 || swingRate!=0 || local.swingState!=1)return 847;
   steps(1);
   if(!same(applied,turned) || swingRate!=0)return 848;
   // Epoch 0 homes.
   put(1,.5);block.epoch=0;write();head();
   if(!bandSame(applied,turned) || local.swingState!=0 || local.swingAckEpoch!=0 || local.swingAngle!=0 || local.swingRate!=0)return 849;
   // Settle: 2 s without a jump, exactly on the start; also from 10 rad/s, from the top and with pause set.
   {
     struct Case{double angle,rate,target;LONG flags;int code;};
     for(const Case& c : {Case{1,1.5,0,1,850},Case{.2,10,2*pi,1,851},Case{pi,0,2*pi,1,852},Case{1,1,0,3,853}}){
       start(turned);put(c.angle,c.rate);block.flags=c.flags;write();
       double last=swingAngle;
       for(int i=1;i<180;++i){head();if(local.swingState!=2 || std::abs(swingAngle-last)>.2)return c.code;last=swingAngle;}
       head();
       if(local.swingState!=3 || !bandSame(applied,turned) || local.swingRate!=0 || std::abs(swingAngle-c.target)>1e-9 || std::abs(swingAngle-last)>.2)return c.code;
       ++block.pushes;write();steps(1);
       if(local.swingState!=3 || !bandSame(applied,turned))return c.code;
     }
   }
   // Pause: any device's pose holds it; pushes are dropped; it goes on from speed 0.
   {
     start({});put(.5,1);block.flags=2;write();run(1,pose(rawHead));
     if(swingRate!=0 || swingStateNow!=4)return 854;
     const Transform held=applied;
     ++block.pushes;write();steps(1);
     if(local.swingState!=4 || !bandSame(applied,held) || local.swingRate!=0 || std::abs(local.swingAngle-.5f)>1e-6)return 855;
     block.flags=0;write();head();
     if(swingAngle!=.5 || swingRate!=0 || local.swingState!=1)return 856;
     head();
     if(!(swingRate<0 && swingRate>-.03))return 856;
   }
   // A 1 s pose gap moves at most .1 s.
   start({});block.omega2=.01f;write();put(0,1);t+=1;head();
   if(std::abs(swingAngle-.1)>.001)return 857;
   // Command 0: the swing hangs at rest on the identity and stays on; counts of that time fire nothing.
   start(turned);put(1,1);local.command=0;++block.pushes;write();head();
   if(!bandSame(applied,Transform{}) || swingAngle!=0 || swingRate!=0 || local.swingAckEpoch!=block.epoch)return 858;
   local.command=2;steps(1);
   if(!same(applied,Transform{}) || local.swingState!=1 || swingRate!=0)return 859;
   ++block.pushes;write();steps(.4);
   if(swingRate<.1 || !closeTo(seen(pivot),pivot))return 860;
   // A dead app: all swing state gone, the block it left does not run again, a new write does.
   {
     start({});put(1,1);
     local.heartbeat=GetTickCount()-5000;{auto q=pose(rawHead);t+=dt;flightTestTime=t;process(0,q);}
     if(!bandSame(applied,Transform{}) || local.swingState!=0 || local.swingAckEpoch!=0 || local.swingRate!=0 || swingEpochOn)return 861;
     steps(1);
     if(!bandSame(applied,Transform{}) || local.swingState!=0 || swingEpochSeen!=0)return 862;
     write();head();
     if(local.swingState!=1 || local.swingAckEpoch!=block.epoch)return 863;
   }
   // Bad blocks are ignored as a whole, torn ones too; the limits themselves are taken.
   {
     start({});
     const Block good=block;
     auto refused=[&](Block bad){
       bad.epoch=good.epoch+100;bad.flags=2;block=bad;write();head();
       const bool kept=swingNow.epoch==good.epoch && swingNow.flags==0 && local.swingState==1 && local.swingAckEpoch==good.epoch;
       block=good;return kept;
     };
     const float nan=std::nanf("");
     float Block::* const fields[]={&Block::omega2,&Block::drag,&Block::brake,&Block::friction,&Block::zone,&Block::push};
     const float wrong[6][3]={{nan,.005f,2000},{nan,-1,51},{nan,-1,51},{nan,-1,201},{nan,.005f,3.2f},{nan,-1,51}};
     for(int i=0;i<6;++i)for(float x : wrong[i]){Block bad=good;bad.*fields[i]=x;if(!refused(bad))return 864;}
     for(V point : {V{nan,0,0},V{0,200000,0},V{0,0,INFINITY}}){Block bad=good;bad.point=point;if(!refused(bad))return 865;}
     for(V wrongAxis : {V{0,0,0},V{.4,0,0},V{1.6,0,0},V{nan,0,0}}){Block bad=good;bad.axis=wrongAxis;if(!refused(bad))return 866;}
     swingReadHook=[](){channel->swingSequence=channel->swingSequence+2;};
     block.epoch=good.epoch+100;write();head();
     swingReadHook=nullptr;
     if(swingNow.epoch!=good.epoch)return 867;
     block={++epochs,0,good.pushes,good.homes,{100000,-100000,100000},{0,0,1.5},1000,50,50,200,3.15f,50};write();head();
     if(local.swingAckEpoch!=block.epoch || !closeTo(swingAxis,{0,0,1}))return 868;
   }
   // The counts seen first are the base. A count that jumped or went back is one push, at most 3 wait.
   {
     clean({});block.pushes+=5;block.homes+=7;block.epoch=++epochs;write();steps(1);
     if(swingRate!=0 || swingAngle!=0 || swingBudget!=0)return 869;
     auto pushed=[&](LONG by,LONG then){
       start({});block.omega2=.01f;block.push=.25f;block.pushes+=by;write();head();block.pushes+=then;write();steps(1.5);
       return swingRate;
     };
     if(std::abs(pushed(10,0)-.25)>.02 || std::abs(pushed(-2,0)-.25)>.02 || std::abs(pushed(4,0)-.25)>.02)return 870;
     if(std::abs(pushed(3,0)-.75)>.03 || std::abs(pushed(3,3)-.75)>.03)return 871;
   }
   // Ack, state, angle and rate are written inside the poseSequence pair.
   {
     static LONG closedSequence,closedAck,closedState;static float closedAngle,closedRate;
     start({});put(.5,1);
     poseClosingHook=[](){closedSequence=channel->poseSequence;closedAck=channel->swingAckEpoch;closedState=channel->swingState;closedAngle=channel->swingAngle;closedRate=channel->swingRate;};
     head();
     poseClosingHook=nullptr;
     if(!(closedSequence&1) || closedAck!=block.epoch || closedState!=1 || closedAngle!=float(swingAngle) || closedRate!=float(swingRate) || closedAngle==.5f)return 872;
   }
   // Velocities for SteamVR's prediction, as for a turn: headset and hand.
   {
     start(turned);put(.3,1.2);
     const auto a=head(),b=head();
     const V spin=scaled(rotate(turned.rotation,axis),swingRate),centre=rotate(turned.rotation,pivot)+turned.translation;
     const auto hand=run(1,pose(rawHead+V{.3,-.4,.1}));
     const auto c=head();
     if(!closeTo(moving(b),cross(spin,posed(b)-centre)) || !closeTo(turning(b),spin) || !closeTo(moving(b),scaled(posed(c)-posed(a),.5/dt),.04))return 873;
     if(!closeTo(moving(hand),cross(spin,posed(hand)-centre)) || !closeTo(turning(hand),spin))return 874;
     // Also while the offset is the identity (no early return).
     start({});put(0,1);
     const auto level=run(1,pose(rawHead));
     if(!closeTo(moving(level),cross(axis,rawHead-pivot)) || !closeTo(turning(level),axis))return 875;
     local.requiresDisplayCorrection=1;
     const auto streamed=run(1,pose(rawHead));
     local.requiresDisplayCorrection=0;
     headTime=GetTickCount()-400;
     const auto stale=run(1,pose(rawHead));
     head();block.flags=2;write();head();
     const auto paused=run(1,pose(rawHead));
     if(length(moving(streamed))!=0 || length(moving(stale))!=0 || length(moving(paused))!=0 || length(turning(paused))!=0)return 876;
   }
   // A hold ends the swing for this epoch and keeps `applied`; epoch 0 then homes nothing.
   {
     start({});put(.5,0);
     const Transform before=applied;
     local.command=16+1+64*3;run(1,pose({0,1,0}));run(1,pose({.2,1,0}));
     const Transform held=applied;
     head();local.command=2;steps(.5);
     if(bandSame(held,before) || !bandSame(applied,held) || local.swingState!=0 || local.swingRate!=0)return 877;
     block.epoch=0;write();head();
     if(!bandSame(applied,held))return 878;
   }
   // A Reset Offset SET: the new offset is the low point, the swing hangs at rest there (also in mid-settle and with a stop in the same pose gap).
   {
     auto turn=[&](LONG epoch,LONG kind){
       const LONG seq=local.turnSequence&~1;
       local.turnSequence=seq+1;
       local.turnEpoch=epoch;local.turnPivot=kind;local.turnAxis[0]=0;local.turnAxis[1]=1;local.turnAxis[2]=0;local.turnAngle=.75f;local.turnSeconds=0;
       local.turnPoint[0]=1.5f;local.turnPoint[1]=.25f;local.turnPoint[2]=-2.5f;
       local.turnSequence=seq+2;
     };
     const Transform set=turnAbout({0,1,0},.75,{1.5,.25,-2.5});
     start({});put(.5,.5);
     turn(900,66);head();
     if(!same(applied,set) || swingAngle!=0 || swingRate!=0 || local.swingState!=1)return 879;
     steps(.5);
     if(!same(applied,set))return 880;
     ++block.homes;write();head();
     if(!same(applied,set))return 880;
     start({});put(1,1);block.flags=1;write();steps(.5);
     turn(901,66);head();
     if(!same(applied,set) || local.swingState!=2)return 887;
     for(int i=0;i<180;++i){head();if(!same(applied,set))return 887;}
     if(local.swingState!=3)return 887;
     start({});put(1,0);turn(902,66);block.epoch=0;write();head();
     if(!same(applied,set))return 888;
     turn(0,0);head();
   }
   // Smooth Reset's hand-over: the swing yields and leaves the offset; a new epoch swings again.
   {
     start({});put(.5,1);
     captureCarry(GetTickCount(),2,1,10,10,0);
     const Transform left=applied;
     steps(.5);
     if(!bandSame(applied,left) || local.swingState!=0)return 881;
     block.epoch=0;write();head();
     if(!bandSame(applied,left))return 881;
     block.epoch=++epochs;write();head();
     if(local.swingState!=1)return 882;
     clearCarry();carryEpochNow=0;
   }
   // A new epoch over a running one homes it first.
   start(turned);put(1,0);block.epoch=++epochs;write();head();
   if(!same(applied,turned) || swingAngle!=0)return 883;
   // Freeze takes nothing off while a swing epoch is on, not even in the pose that homes it.
   {
     auto freeze=[&](LONG epoch){
       const LONG seq=local.freezeSequence&~1;
       local.freezeSequence=seq+1;
       local.freezeEpoch=epoch;local.freezeFlags=0;local.freezeUp[0]=0;local.freezeUp[1]=1;local.freezeUp[2]=0;
       local.freezeSequence=seq+2;
     };
     const V walk{.8,0,.6};
     start({});freeze(50);head();run(0,pose(rawHead+walk));
     if(!closeTo(freezeShift,{0,0,0}))return 884;
     block.epoch=0;write();head();
     if(!closeTo(freezeShift,{0,0,0}) || !same(applied,Transform{}))return 885;
     run(0,pose(rawHead+walk));
     if(!closeTo(freezeShift,walk))return 886;
     freeze(0);head();
   }
   static const LONG holdCommand=16+1+64*3; // device 1, 1x
   const V reach{.3,-.4,.1};
   // Off or a new epoch with a hold command in the same pose gap: home first, the hold takes the homed offset.
   {
     start(turned);put(1.2,0);block.epoch=0;write();local.command=holdCommand;
     run(1,pose({0,1,0}));
     if(!same(applied,turned) || !same(beforeHold,turned) || swingEpochSeen!=0)return 889;
     head();local.command=2;head();
     if(!same(applied,turned) || local.swingState!=0)return 889;
     start(turned);put(1,0);block.epoch=++epochs;write();local.command=holdCommand;
     run(1,pose({0,1,0}));head();
     if(!same(applied,turned) || local.swingState!=0 || local.swingAckEpoch!=block.epoch)return 890;
     local.command=2;head();
     // Both written between the block's read and the step of one pose: that pose leaves the swing alone, the next one homes it.
     start(turned);put(1.2,0);
     swingReadHook=[](){channel->swingSequence=channel->swingSequence+1;channel->swingEpoch=0;channel->swingSequence=channel->swingSequence+1;channel->command=holdCommand;swingReadHook=nullptr;};
     head();run(1,pose({0,1,0}));head();
     if(!same(applied,turned) || local.swingState!=0)return 911;
     local.command=2;head();
   }
   // Command 0 that only the second read sees: the offset is cleared with the swing's state, in that pose.
   {
     auto zeroMidPose=[&]{swingReadHook=[](){channel->command=0;swingReadHook=nullptr;};head();};
     start(turned);put(1.2,0);freezeShift={1,0,0};zeroMidPose();
     if(!bandSame(applied,Transform{}) || !closeTo(freezeShift,{0,0,0}) || swingAngle!=0 || local.swingState!=1)return 891;
     local.command=2;steps(.5);
     if(!same(applied,Transform{}))return 891;
     start(turned);put(1.2,0);block.epoch=0;write();zeroMidPose();
     if(!bandSame(applied,Transform{}) || local.swingState!=0)return 892;
     local.command=2;
     start(turned);put(1.2,0);block.epoch=++epochs;write();zeroMidPose();
     if(!bandSame(applied,Transform{}) || local.swingState!=1)return 893;
     local.command=2;head();block.epoch=0;write();head();
     if(!same(applied,Transform{}))return 893;
   }
   // A hand between two headset poses is turned by the angle of its own time; the swing itself is not stepped.
   {
     start(turned);put(.3,1.2);head();
     const double angle=swingAngle,rate=swingRate;const Transform kept=applied;
     for(double late : {.008,.5}){
       flightTestTime=t+late;
       const auto hand=run(1,pose(rawHead+reach));
       const Transform then=compose(turned,turnAbout(axis,angle+rate*(std::min)(late,.1),pivot));
       const V spin=scaled(rotate(turned.rotation,axis),rate),centre=rotate(turned.rotation,pivot)+turned.translation;
       if(!closeTo(posed(hand),rotate(then.rotation,rawHead+reach)+then.translation) || !closeTo(moving(hand),cross(spin,posed(hand)-centre)))return 894;
       if(swingAngle!=angle || swingRate!=rate || !bandSame(applied,kept))return 894;
     }
     // On the streamed latch path the device keeps the headset's offset.
     local.requiresDisplayCorrection=1;resetPoseSync();head();
     const Transform latch=applied;
     flightTestTime=t+.008;
     const auto hand=run(1,pose(rawHead+reach));
     local.requiresDisplayCorrection=0;resetPoseSync();
     if(!closeTo(posed(hand),rotate(latch.rotation,rawHead+reach)+latch.translation))return 895;
     // Streamed with a head pose too old for the latch (150 ms): still no lead over the headset's offset.
     local.requiresDisplayCorrection=1;head();
     headTime=GetTickCount()-150;flightTestTime=t+.008;
     const auto stale=run(1,pose(rawHead+reach));
     local.requiresDisplayCorrection=0;resetPoseSync();
     if(!closeTo(posed(stale),rotate(applied.rotation,rawHead+reach)+applied.translation))return 912;
   }
   // Freeze counts again once the swing is off, also when a bad or unfinished block follows epoch 0.
   {
     auto freeze=[&](LONG epoch){
       const LONG seq=local.freezeSequence&~1;
       local.freezeSequence=seq+1;
       local.freezeEpoch=epoch;local.freezeFlags=0;local.freezeUp[0]=0;local.freezeUp[1]=1;local.freezeUp[2]=0;
       local.freezeSequence=seq+2;
     };
     const V walk{.8,0,.6};
     for(int odd=0;odd<2;++odd){
       start({});freeze(60+odd);head();
       block.epoch=0;write();head();
       if(odd)local.swingSequence=local.swingSequence+1;
       else{block.epoch=++epochs;block.push=99;write();}
       head();run(0,pose(rawHead+walk));
       if(!closeTo(freezeShift,walk) || swingEpochOn)return 897;
       freeze(0);head();
     }
   }
   // A hand-over in the same pose as epoch 0 (or a new epoch): home first.
   {
     auto handOver=[&](LONG epoch){
       const LONG seq=local.flightSequence&~1;
       local.flightSequence=seq+1;
       for(int i=0;i<7;++i)local.flight[i]=0;
       local.flightStamp=GetTickCount();local.flightPivot=0;local.flightFloorOn=0;local.flightEpoch=epoch;
       local.flightTargetSpeed=local.flightDecay=local.flightTurnDecay=local.flightFall=local.flightGravity=0;
       local.handoverAcceleration=10;local.handoverTurnAcceleration=10;local.handoverMaxSeconds=0;
       local.flightSequence=seq+2;
     };
     for(int fresh=0;fresh<2;++fresh){
       start(turned);put(1,0);block.epoch=fresh ? ++epochs : 0;write();handOver(7000+fresh);head();
       if(!same(applied,turned) || local.carryEpoch!=7000+fresh || local.swingState!=0)return 898;
     }
     local.handoverAcceleration=0;local.handoverTurnAcceleration=0;local.flightSequence=0;local.flightStamp=0;
     flightSeqSeen=0;flightLoaded=false;clearCarry();carryEpochNow=0;
   }
   // The heartbeat is sampled once per pose: an app that goes quiet in mid-pose counts as alive for all of it.
   {
     start(turned);put(1,0);
     swingReadHook=[](){channel->heartbeat=static_cast<LONG>(GetTickCount())-5000;swingReadHook=nullptr;};
     head();
     if(!same(applied,compose(turned,turnAbout(axis,swingAngle,pivot))) || swingAngle<=.9 || local.swingState!=1)return 899;
   }
   // An emptied push budget forgets its direction.
   {
     start({});block.omega2=.01f;write();put(.5,0);++block.pushes;write();head();
     if(swingDirection!=-1)return 900;
     block.push=0;write();head();
     if(swingBudget!=0 || swingDirection!=0)return 900;
     block.push=strength;write();put(0,0);++block.pushes;write();steps(.2);
     if(swingRate<.1)return 900;
   }
   // Only a valid headset pose moves the swing.
   {
     start(turned);put(.5,1);
     const Transform held=applied;
     flightTestTime=t+=dt;
     run(1,pose(rawHead));
     auto lost=pose(rawHead);lost.poseIsValid=false;run(0,lost);
     lost=pose(rawHead);lost.deviceIsConnected=false;run(0,lost);
     if(swingAngle!=.5 || swingRate!=1 || !bandSame(applied,held))return 901;
   }
   // The pivot and the axis are latched at the epoch.
   {
     start({});put(.5,0);block.point={0,9,0};block.axis={0,0,1};write();head();head();
     if(!closeTo(swingPoint,pivot) || !closeTo(swingAxis,axis) || !closeTo(seen(pivot),pivot))return 902;
     block.point=pivot;block.axis=axis;
   }
   // The reported velocity follows the settle.
   {
     start({});put(1,0);block.flags=1;write();steps(.5);
     const auto a=head();
     if(local.swingState!=2 || std::abs(swingRate)<.1 || !closeTo(turning(a),scaled(axis,swingRate)) || length(moving(a))<.1)return 903;
   }
   // With the space flipped the velocities are in the frame the apps see.
   {
     {const float flipped[7]={.5f,0,0,0,1,0,0};for(int i=0;i<7;++i)local.flip[i]=flipped[i];local.flipSequence=(local.flipSequence&~1)+2;}
     start(turned);put(.3,1.2);
     const auto b=head();
     const Transform scene=compose(flipFrame,applied);
     const V spin=scaled(rotate(scene.rotation,axis),swingRate),centre=rotate(scene.rotation,pivot)+scene.translation;
     if(closeTo(rotate(scene.rotation,axis),rotate(applied.rotation,axis),.1) || !closeTo(moving(b),cross(spin,posed(b)-centre)) || !closeTo(turning(b),spin))return 904;
     {const float upright[7]={0,0,0,0,0,0,1};for(int i=0;i<7;++i)local.flip[i]=upright[i];local.flipSequence=(local.flipSequence&~1)+2;}
   }
   // Pushes still waiting are dropped when settle starts.
   {
     start({});block.omega2=.01f;write();++block.pushes;write();head();
     if(!(swingBudget>0))return 905;
     block.flags=1;write();head();
     if(swingBudget!=0 || swingDirection!=0)return 905;
     block.flags=0;write();head();
     const double rate=swingRate;steps(.5);
     if(std::abs(swingRate-rate)>.01)return 905;
   }
   // A block left half written (odd sequence) is not read.
   {
     start({});
     local.swingSequence=local.swingSequence+1;local.swingEpoch=0;local.swingFlags=2;
     steps(.2);
     if(swingNow.epoch!=block.epoch || swingNow.flags!=0 || local.swingState!=1)return 906;
   }
   // Epoch 0 turns it off whatever the other fields say.
   {
     start(turned);put(1,.5);
     const float nan=std::nanf("");
     block={0,0,block.pushes,block.homes,{nan,0,0},{0,0,0},nan,-1,51,201,4,nan};write();head();
     if(!bandSame(applied,turned) || local.swingState!=0)return 907;
   }
   // Count differences at the ends of the range: more than 3 (or back) is one push, a wrap-around counts as usual.
   {
     auto pushed=[&](LONG base,LONG next){
       block.pushes=base;start({});block.omega2=.01f;block.push=.25f;block.pushes=next;write();head();steps(1.5);
       return swingRate;
     };
     if(std::abs(pushed(0,LONG_MIN)-.25)>.02 || std::abs(pushed(LONG_MIN,LONG_MAX)-.25)>.02 || std::abs(pushed(LONG_MAX,LONG_MIN+1)-.5)>.02)return 908;
     block.pushes=0;
   }
   // The golden runs of the law (the C# copy is held to these): one push from exact rest, poses every 1/90 s; then the same with the foot brake from 3 s on.
   {
     auto golden=[&](bool brake,double* out){
       start({});block.omega2=3.924f;block.drag=.03f;block.zone=.4510f;block.push=.28f;write();head();
       ++block.pushes;write();
       for(int k=1;k<=(brake ? 540 : 900);++k){
         head();
         if(k==90 && !brake){out[0]=swingAngle;out[1]=swingRate;}
         if(k==270 && !brake){out[2]=swingAngle;out[3]=swingRate;}
         if(k==270 && brake){block.brake=.75f;block.friction=1.2f;write();}
       }
       out[brake ? 0 : 4]=swingAngle;out[brake ? 1 : 5]=swingRate;
     };
     double a[6]{},b[2]{};
     golden(false,a);golden(true,b);
     printf("Swing golden A (angle, rate): 1 s %.6g %.6g, 3 s %.6g %.6g, 10 s %.6g %.6g\n",a[0],a[1],a[2],a[3],a[4],a[5]);
     printf("Swing golden B (angle, rate): 6 s %.6g %.6g\n",b[0],b[1]);
     const double wantA[6]={.13614,-.00517577,-.0894464,.193754,.061419,.200691},wantB[2]={-.0682355,0};
     for(int i=0;i<6;++i)if(std::abs(a[i]-wantA[i])>1e-4)return 909;
     for(int i=0;i<2;++i)if(std::abs(b[i]-wantB[i])>1e-4)return 910;
   }
   local.command=0;block.epoch=0;write();head();head();
   resetSwing();resetFreeze();
   local.swingSequence=0;
   local.heartbeat=GetTickCount();
   flightClock=realFlightClock;
 }
 // Input checks: garbage in the glide fields, the replay rotation, the flip, the turn block and the hold's pivot (any program can write the shared memory), and the safety net under `applied`.
 {
   flightClock=flightTestClock;
   resetBand();resetFreeze();resetSwing();resetPoseSync();
   const double dt=1.0/90;
   const float nan=std::numeric_limits<float>::quiet_NaN(),inf=std::numeric_limits<float>::infinity();
   const float badFloats[]={nan,inf,-inf,1e30f,-1e30f,1e-40f};
   const LONG badLongs[]={LONG_MIN,LONG_MAX,-1000};
   const V rawHead{2,1.5,3},rawHand{2.3,1.1,2.6},up{0,1,0};
   const LONG holdCommand=16+1+64*3; // device 1, 1x
   const Transform turned{unit(Q{std::cos(.4),0,std::sin(.4),0}),{1,.2,-2}};
   double t=14000;
   LONG epochs=100000;
   auto pose=[](V position,Q rotation=Q{1,0,0,0}){
     vr::DriverPose_t q{};q.deviceIsConnected=q.poseIsValid=true;q.qRotation=rotation;q.qWorldFromDriverRotation={1,0,0,0};
     q.vecPosition[0]=position.x;q.vecPosition[1]=position.y;q.vecPosition[2]=position.z;
     return q;
   };
   auto run=[&](unsigned device,vr::DriverPose_t q){local.heartbeat=GetTickCount();flightTestTime=t;process(device,q);return q;};
   auto headAt=[&](V position){t+=dt;return run(0,pose(position));};
   auto head=[&]{return headAt(rawHead);};
   auto closeTo=[](V a,V b,double tolerance=1e-9){return std::abs(a.x-b.x)<tolerance && std::abs(a.y-b.y)<tolerance && std::abs(a.z-b.z)<tolerance;}; // NaN and Inf fail
   auto same=[&](const Transform& a,const Transform& b){return std::abs(a.rotation.w-b.rotation.w)<1e-9 && std::abs(a.rotation.x-b.rotation.x)<1e-9 && std::abs(a.rotation.y-b.rotation.y)<1e-9 && std::abs(a.rotation.z-b.rotation.z)<1e-9 && closeTo(a.translation,b.translation);};
   auto seen=[&](V p){return rotate(applied.rotation,p)+applied.translation;};
   auto posed=[](const vr::DriverPose_t& q){return rotate(q.qWorldFromDriverRotation,readVec(q.vecPosition))+readVec(q.vecWorldFromDriverTranslation);};
   auto turning=[](const vr::DriverPose_t& q){return rotate(unit(mul(q.qWorldFromDriverRotation,q.qRotation)),readVec(q.vecAngularVelocity));};
   auto length=[](V v){return std::sqrt(dot(v,v));};
   // Every number of a pose that went out, of the offset and of what is published with it is finite.
   auto sound=[&](const vr::DriverPose_t& q){
     bool ok=offsetFinite(applied);
     for(double x:{q.qRotation.w,q.qRotation.x,q.qRotation.y,q.qRotation.z,q.qWorldFromDriverRotation.w,q.qWorldFromDriverRotation.x,q.qWorldFromDriverRotation.y,q.qWorldFromDriverRotation.z})ok=ok && std::isfinite(x);
     for(const double* v:{q.vecPosition,q.vecWorldFromDriverTranslation,q.vecVelocity,q.vecAcceleration,q.vecAngularVelocity})ok=ok && bandFinite(readVec(v));
     for(float x:local.poseOffset)ok=ok && std::isfinite(x);
     for(int i=0;i<3;++i)ok=ok && std::isfinite(local.carryLeft[i]) && std::isfinite(local.carryVelocity[i]) && std::isfinite(local.flightOffset[i]) && std::isfinite(local.freezeShift[i]);
     return ok;
   };
   auto turn=[&](LONG epoch,LONG pivot,V axis,float angle,float seconds){
     const LONG seq=local.turnSequence&~1;
     local.turnSequence=seq+1;
     local.turnEpoch=epoch;local.turnPivot=pivot;local.turnAxis[0]=float(axis.x);local.turnAxis[1]=float(axis.y);local.turnAxis[2]=float(axis.z);local.turnAngle=angle;local.turnSeconds=seconds;
     local.turnSequence=seq+2;
   };
   auto flip=[&](const float(&v)[7]){const LONG seq=local.flipSequence&~1;local.flipSequence=seq+1;for(int i=0;i<7;++i)local.flip[i]=v[i];local.flipSequence=seq+2;};
   const float noFlip[7]={0,0,0,0,0,0,1};
   // A legal room: floor plane y = 0 with a bounce floor at .5 m, a ceiling at 3 m, walls at x = 0 and x = 5.
   auto room=[&](LONG gravity){
     local.floorX=0;local.floorY=1;local.floorZ=0;local.floorOffset=0;local.gravity=gravity;local.bounce=1;local.bounceOffset=.5f;local.ceiling=3;
     local.wallCount=2;
     const float walls[2][4]={{1,0,0,0},{-1,0,0,-5}};
     for(int i=0;i<2;++i)for(int k=0;k<4;++k)local.walls[i][k]=walls[i][k];
     local.spinResistance=0;local.brake=0;local.smoothing=0;local.accelerationSteps=0;local.pivotDevice=0;local.requiresDisplayCorrection=0;
   };
   auto clean=[&]{
     local.command=0;turn(0,0,up,0,0);flip(noFlip);
     local.bandSequence=0;local.freezeSequence=0;local.swingSequence=0;local.flightSequence=0;local.flightStamp=0;local.handoverAcceleration=local.handoverTurnAcceleration=local.handoverMaxSeconds=0;
     resetBand();resetFreeze();resetSwing();
     head();head();
     rotationPivot={};previousPivot={};
     local.command=2;head();
   };
   // The glide everything runs in: 4 m/s toward a wall, a slow spin about the head, no resistance.
   auto glide=[&](LONG gravity){
     clean();room(gravity);
     glideVelocity={4,0,0};angularVelocity={0,.3,0};rotationPivot=rawHead;glideTime=t;
     local.command=-1;
     for(int i=0;i<10;++i)head();
   };
   // The poses are sound and the head never moves more than 20 cm in one (the glide's fastest legal pose is 10 cm).
   auto calm=[&](int poses){
     V last=seen(rawHead);
     for(int i=0;i<poses;++i){
       const auto out=head();
       if(!sound(out) || !closeTo(posed(out),last,.2))return false;
       last=posed(out);
     }
     return true;
   };
   // The whole glide works: it bounces between floor and ceiling and off both walls, and it spins.
   auto glides=[&]{
     for(int i=0;i<120;++i)head(); // back into the room
     int bounces=0,walls=0;double low=100,high=-100;
     const Q from=applied.rotation;
     for(int i=0;i<360;++i){
       const double fall=gravitySpeed,along=glideVelocity.x;
       if(!sound(head()))return false;
       const V at=seen(rawHead);
       if(gravitySpeed*fall<0)++bounces;
       if(glideVelocity.x*along<0)++walls;
       low=(std::min)(low,at.y);high=(std::max)(high,at.y);
       if(at.x<-.1 || at.x>5.1)return false;
     }
     return bounces>=2 && walls>=2 && low>.5-1e-6 && high<3+1e-6 && (low<.51 || high>2.99) && std::abs(from.w*applied.rotation.w+from.y*applied.rotation.y)<.99;
   };
   // `field` holds each bad value for 30 poses of the glide; then the legal one again.
   auto fieldHolds=[&](auto& field,const auto& bad,LONG gravity){
     for(const auto value:bad){
       glide(gravity);
       const auto legal=field;
       field=value;
       if(!calm(30))return false;
       field=legal;
       if(!glides())return false;
     }
     return true;
   };
   glide(100);if(!glides())return 914;
   glide(-100);if(!glides())return 914;
   // The floor normal in the glide.
   for(float* field:{&local.floorX,&local.floorY,&local.floorZ})if(!fieldHolds(*field,badFloats,100))return 915;
   for(LONG bounce:{0,1}){ // the walls and the coast go on without a floor, nothing falls
     glide(100);local.bounce=bounce;local.floorX=nan;
     const double height=seen(rawHead).y;int walls=0;
     for(int i=0;i<300;++i){const double along=glideVelocity.x;head();if(glideVelocity.x*along<0)++walls;}
     if(walls<2 || gravitySpeed!=0 || std::abs(seen(rawHead).y-height)>1e-9)return 916;
   }
   // The floor's height with and without a bounce, the bounce floor, the ceiling (a tiny one would put the head on the floor plane at once), the gravity, the spin resistance and the counts.
   if(!fieldHolds(local.floorOffset,badFloats,100))return 917;
   for(float value:badFloats){
     glide(100);local.bounce=0;local.floorOffset=value;
     if(!calm(30))return 917;
   }
   if(!fieldHolds(local.bounceOffset,badFloats,100) || !fieldHolds(local.bounceOffset,badFloats,-100))return 918;
   {
     const float badCeilings[]={nan,inf,-inf,1e30f,-1e30f,1e-40f,.01f,.49f};
     if(!fieldHolds(local.ceiling,badCeilings,-100))return 919;
     glide(100);local.ceiling=.01f;
     for(int i=0;i<90;++i)head();
     if(std::abs(gravitySpeed)<.1)return 919; // no ceiling, but the floor part stays on
   }
   if(!fieldHolds(local.gravity,badLongs,100))return 920;
   for(LONG value:badLongs){ // clamped to -100..100: one second changes the speed by at most 9.81 m/s
     glide(100);local.bounce=0;local.ceiling=0;local.gravity=value;gravitySpeed=0;
     for(int i=0;i<10;++i)head();
     if(std::abs(gravitySpeed)>9.80665*10*dt+1e-9)return 920;
   }
   for(LONG value:badLongs){
     glide(100);local.spinResistance=value;
     if(!calm(90) || length(angularVelocity)>.3+1e-9)return 921; // never faster
     local.spinResistance=0;angularVelocity={0,.3,0}; // LONG_MAX is 100: the spin stopped
     if(!glides())return 921;
   }
   if(!fieldHolds(local.wallCount,badLongs,100))return 922;
   {volatile LONG& bounce=local.bounce;for(LONG value:badLongs){glide(100);bounce=value;if(!calm(30))return 922;bounce=1;if(!glides())return 922;}}
   // The walls: a bad one is skipped, the other still turns the glide round.
   for(int wall=0;wall<2;++wall)for(int k=0;k<4;++k)if(!fieldHolds(local.walls[wall][k],badFloats,100))return 923;
   for(float value:{nan,inf,1e30f}){
     glide(100);local.walls[0][0]=value;
     int hits=0;
     for(int i=0;i<200;++i){const double along=glideVelocity.x;head();if(glideVelocity.x*along<0)++hits;}
     if(hits!=1 || std::abs(glideVelocity.x+4)>1e-9)return 924;
   }
   // A normal that is not a unit vector is made one (a wall's distance with it); outside .5 .. 1.5 it is refused.
   {
     auto path=[&](float floorLength,float wallLength){
       glide(100);local.floorY=floorLength;for(int i=0;i<2;++i){local.walls[i][0]*=wallLength;local.walls[i][3]*=wallLength;}
       for(int i=0;i<300;++i)head();
       return seen(rawHead);
     };
     const V want=path(1,1);
     if(!closeTo(path(1.4f,1),want,1e-4) || !closeTo(path(.6f,1),want,1e-4) || !closeTo(path(1,1.4f),want,1e-4) || !closeTo(path(1,.6f),want,1e-4))return 925;
     for(float wrong:{.45f,1.55f}){path(wrong,1);if(gravitySpeed!=0)return 925;path(1,wrong);if(glideVelocity.x!=4)return 925;}
     // A unit vector as float is taken bit for bit.
     local.floorX=.6f;local.floorY=.8f;local.command=2;head();
     if(glideNow.normal.x!=double(.6f) || glideNow.normal.y!=double(.8f))return 925;
   }
   // A normal of zero length is no garbage: only the floor part is off, the walls and the coast go on.
   {
     glide(100);local.floorY=0;local.gravity=0;local.bounce=0;local.ceiling=0;gravitySpeed=0;
     const V from=seen(rawHead);head();
     if(!closeTo(seen(rawHead),from+V{4*dt,0,0}))return 926;
     int walls=0;
     for(int i=0;i<300;++i){const double along=glideVelocity.x;if(!sound(head()))return 926;if(glideVelocity.x*along<0)++walls;}
     if(walls<2 || std::abs(std::abs(glideVelocity.x)-4)>1e-9 || std::abs(seen(rawHead).y-from.y)>1e-9)return 926;
   }
   // The highest ceiling the app can write keeps the gravity and the floor, and is no ceiling at 3 m.
   {
     auto path=[&](float ceiling){glide(100);local.ceiling=ceiling;gravitySpeed=8;double high=0;for(int i=0;i<300;++i){head();high=(std::max)(high,seen(rawHead).y);}return V{seen(rawHead).x,seen(rawHead).y,high};};
     const V none=path(0),highest=path(21474836.f);
     if(!closeTo(highest,none) || highest.z<4 || !glideNow.floorOk || glideNow.ceiling!=21474836.0)return 927;
   }
   // The hold that grabs a running glide: normal and brake.
   {
     auto grab=[&](auto& field,auto value){
       glide(100);
       const auto legal=field;
       field=value;local.command=holdCommand;
       V last=seen(rawHead);
       for(int i=0;i<60;++i){
         const auto out=head();const auto hand=run(1,pose(rawHand));
         if(!sound(out) || !sound(hand) || !closeTo(posed(out),last,.2))return false;
         last=posed(out);
       }
       field=legal;
       return calm(5);
     };
     for(float* field:{&local.floorX,&local.floorY,&local.floorZ})for(float value:badFloats)if(!grab(*field,value))return 928;
     for(LONG value:badLongs)if(!grab(local.brake,value))return 929;
     glide(100);local.brake=50;local.command=holdCommand; // and a legal brake slows it
     head();run(1,pose(rawHand));const double first=previousGlide.x;
     for(int i=0;i<10;++i){head();run(1,pose(rawHand));}
     if(!(first>3 && previousGlide.x>.1 && previousGlide.x<first*.7))return 929;
   }
   // The hand-over in the pose that has the garbage.
   auto handOver=[&]{
     const LONG seq=local.flightSequence&~1;
     local.flightSequence=seq+1;
     for(int i=0;i<7;++i)local.flight[i]=0;
     local.flight[4]=1;local.flightPivot=0;local.flightStamp=static_cast<LONG>(GetTickCount());local.flightFloorOn=0;local.flightEpoch=++epochs;
     local.flightTargetSpeed=local.flightDecay=local.flightTurnDecay=local.flightFall=local.flightGravity=0;
     local.handoverAcceleration=10;local.handoverTurnAcceleration=10;local.handoverMaxSeconds=0;
     local.flightSequence=seq+2;
   };
   {
     auto taken=[&](auto& field,auto value){
       for(LONG bounce:{0,1}){
         glide(100);local.bounce=bounce;
         const auto legal=field;
         field=value;handOver();
         if(!calm(150) || local.carryEpoch!=epochs || carryActive)return false;
         field=legal;
       }
       glide(100);handOver(); // repaired: braked to rest, never through the floor
       for(int i=0;i<150;++i)if(!sound(head()) || seen(rawHead).y<.5-1e-6)return false;
       return local.carryEpoch==epochs && !carryActive;
     };
     for(float* field:{&local.floorX,&local.floorY,&local.floorZ,&local.floorOffset,&local.bounceOffset})for(float value:badFloats)if(!taken(*field,value))return 930;
     for(LONG value:badLongs)if(!taken(local.gravity,value))return 930;
   }
   // The replay rotation: a bad one leaves the offset alone (the head is turned: with a level one an Inf fell back to the identity by luck), the next good one counts.
   {
     clean();
     const Q tilted=unit(Q{std::cos(.35),std::sin(.35)*.6,std::sin(.35)*.8,0}),target{.6f,.8f,0,0};
     local.command=4;
     auto replay=[&](const float(&v)[4]){
       const LONG seq=local.replaySequence&~1;
       local.replaySequence=seq+1;for(int i=0;i<4;++i)local.replayRotation[i]=v[i];local.replaySequence=seq+2;
       t+=dt;return run(0,pose(rawHead,tilted));
     };
     auto works=[&]{const float good[4]={.8f,0,0,.6f};const auto out=replay(good);return sound(out) && std::abs(out.qRotation.w*target.w+out.qRotation.x*target.x)>1-1e-9 && closeTo(posed(out),rawHead,1e-6);};
     if(!works())return 931;
     auto refused=[&](const float(&v)[4]){const Transform before=applied;return sound(replay(v)) && bandSame(applied,before) && sound(run(0,pose(rawHead,tilted))) && bandSame(applied,before) && works();};
     for(int i=0;i<4;++i)for(float value:{nan,inf,-inf,1e30f,-1e30f}){float v[4]={.8f,0,0,.6f};v[i]=value;if(!refused(v))return 931;}
     for(float value:{0.f,1e-40f,.2f,.8f,nan,inf}){const float v[4]={value,value,value,value};if(!refused(v))return 931;}
   }
   // The flip's translation: the last good flip stays.
   {
     clean();
     const float good[7]={4,2.5f,0,0,0,1,0},edge[7]={-1e8f,1e8f,0,0,0,1,0};
     flip(good);
     const V want=posed(head());
     if(!closeTo(want,{2,1,3}))return 932;
     for(int i=0;i<3;++i)for(float value:{nan,inf,-inf,1e30f,-1e30f,1.1e8f}){
       float v[7];for(int k=0;k<7;++k)v[k]=good[k];
       v[i]=value;flip(v);
       const auto out=head();
       if(!sound(out) || !closeTo(posed(out),want))return 932;
     }
     for(int i=3;i<7;++i)for(float value:badFloats){float v[7];for(int k=0;k<7;++k)v[k]=good[k];v[i]=value;flip(v);if(!sound(head()))return 932;}
     flip(edge);if(!closeTo(posed(head()),{-1e8-2,1e8-1.5,3},1e-3))return 932; // the limit itself is legal
     flip(noFlip);if(!closeTo(posed(head()),rawHead))return 932;
   }
   // The turn block's angle and seconds: a bad block does nothing, the most the app can write runs.
   {
     auto refused=[&](float angle,float seconds){
       clean();turn(++epochs,0,up,angle,seconds);
       for(int i=0;i<5;++i)if(!sound(head()))return false;
       if(!bandSame(applied,Transform{}) || local.turnAckEpoch!=0)return false;
       turn(epochs,0,up,.5f,0);head(); // repaired: the epoch runs
       return std::abs(turnApplied-.5)<1e-6 && local.turnAckEpoch==epochs;
     };
     for(float bad:{nan,inf,-inf,1e30f,-1e30f,701.f,-701.f})if(!refused(bad,1))return 933;
     for(float bad:{nan,inf,1e30f,701.f})if(!refused(.4f,bad))return 933;
     for(float seconds:{600.f,1e-40f,-1e30f}){
       clean();turn(++epochs,0,up,628.3f,seconds);
       if(!calm(20) || local.turnAckEpoch!=epochs || (seconds==600 ? !(turnApplied>0 && turnApplied<.1) : std::abs(turnApplied-628.3)>1e-3))return 933;
     }
     clean();turn(++epochs,0,up,1e-40f,1);if(!calm(20) || local.turnAckEpoch!=epochs)return 933;
     // A bad block over a running roll: it waits and then finishes.
     clean();turn(++epochs,0,up,1.2f,1);for(int i=0;i<30;++i)head();
     const LONG epoch=epochs;
     for(float bad:{nan,1e30f,-1e30f}){const double before=turnApplied;turn(epoch,0,up,bad,1);if(!calm(5) || turnApplied!=before)return 934;}
     turn(epoch,0,up,1.2f,1);for(int i=0;i<90;++i)head();
     if(std::abs(turnApplied-1.2)>1e-6 || std::abs(applied.rotation.y-std::sin(.6))>1e-6)return 934;
   }
   // The turn rate SteamVR gets is at most 1000 rad/s, the turn itself is not touched; a slower one is reported as it is.
   {
     auto fastest=[&](float angle,float seconds,bool& exact){
       clean();turn(++epochs,0,up,angle,seconds);
       double most=0;exact=true;
       for(int i=0;i<40;++i){
         t+=.001;const auto out=run(0,pose(rawHead));
         if(std::abs(turnApplied-turnPos(turnClock))>1e-6)exact=false;
         most=(std::max)(most,length(turning(out)));
         if(turnClock<turnEnd && std::abs(length(turning(out))-(std::min)(1000.0,std::abs(turnSpeedAt(turnClock))))>1e-6)exact=false;
       }
       if(std::abs(turnApplied-double(angle))>1e-6)exact=false;
       return most;
     };
     bool exact{};
     for(float angle:{628.3f,-628.3f})if(std::abs(fastest(angle,.03f,exact)-1000)>1e-6 || !exact)return 935;
     const double calmTurn=fastest(4,.03f,exact);
     if(!exact || calmTurn<190 || calmTurn>201)return 935;
   }
   // The hold's pivot device: a number that is no device means the hand, as 0 does.
   {
     auto drag=[&](LONG device){
       clean();room(0);local.pivotDevice=device;local.command=holdCommand;
       run(1,pose(rawHand));t+=dt;
       const auto out=run(1,pose(rawHand+V{.1,.05,0},unit(Q{std::cos(.2),std::sin(.2),0,0})));
       return sound(out) ? applied : Transform{};
     };
     const Transform want=drag(0);
     if(bandSame(want,Transform{}))return 936;
     for(LONG value:badLongs)if(!bandSame(drag(value),want))return 936;
     for(LONG value:{65L,0L-1})if(!bandSame(drag(value),want))return 936;
     if(bandSame(drag(1),want))return 936; // the headset is still another pivot
   }
   // The safety net. A roll about a tracker (device 3) whose pose is garbage makes `applied` not finite.
   const V bad{std::numeric_limits<double>::quiet_NaN(),std::numeric_limits<double>::infinity(),0},rawTracker{1,.2,2};
   auto tracker=[&](V position){return run(3,pose(position));};
   // A garbage headset pose: the last good offset, in the same pose; all motion is over.
   {
     for(double value:{std::numeric_limits<double>::quiet_NaN(),std::numeric_limits<double>::infinity(),-std::numeric_limits<double>::infinity()}){
       clean();applied=turned;turn(++epochs,0,up,1,1);
       for(int i=0;i<10;++i)head();
       const Transform before=applied;
       const double angle=turnApplied;
       glideVelocity={1,2,3};angularVelocity={1,0,0};previousGlide={1,0,0};previousSpin={0,1,0};gravitySpeed=1;
       headAt({value,1.5,3});
       if(!bandSame(applied,before) || turnApplied!=angle || local.poseOffset[0]!=float(before.translation.x) || local.poseOffset[4]!=float(before.rotation.y))return 937;
       if(length(glideVelocity)!=0 || length(angularVelocity)!=0 || length(previousGlide)!=0 || length(previousSpin)!=0 || gravitySpeed!=0 || turnRate!=0 || carryActive)return 937;
       if(!calm(120) || std::abs(turnApplied-1)>1e-6 || !closeTo(seen(rawHead),rotate(turned.rotation,rawHead)+turned.translation))return 937; // the roll still ends where it should
     }
     // An offset that was garbage before the pose: the identity.
     clean();applied.translation.x=std::numeric_limits<double>::quiet_NaN();freezeShift={1,0,0};
     if(!sound(head()) || !bandSame(applied,Transform{}) || length(freezeShift)!=0)return 938;
     clean();applied.rotation.w=std::numeric_limits<double>::infinity();
     if(!sound(head()) || !bandSame(applied,Transform{}))return 938;
   }
   // With Freeze on: the walk of the garbage pose is still taken off, freezeShift and `applied` agree, and all ends as without the garbage.
   {
     const V walk{.3,.1,-.2};
     auto rolled=[&](bool garbage,Transform& end){
       clean();applied=turned;
       local.freezeSequence=1;local.freezeEpoch=++epochs;local.freezeFlags=1;local.freezeUp[0]=0;local.freezeUp[1]=1;local.freezeUp[2]=0;local.freezeSequence=2;
       tracker(rawTracker);head();headAt(rawHead+walk);
       turn(++epochs,4,up,1,.5f);
       for(int i=0;i<10;++i){tracker(rawTracker);headAt(rawHead+walk);}
       const Transform before=applied;
       if(garbage){tracker(bad);if(!bandSame(applied,before))return false;}
       const auto out=headAt(rawHead+walk+walk);
       if(garbage && (!sound(out) || !closeTo(applied.translation,before.translation-rotate(before.rotation,walk)) || !closeTo(posed(out),rotate(before.rotation,rawHead+walk)+before.translation)))return false;
       if(!closeTo(freezeShift,walk+walk) || !closeTo(freezeRaw,rawHead+walk+walk))return false;
       for(int i=0;i<90;++i){tracker(rawTracker);if(!sound(headAt(rawHead+walk+walk)))return false;}
       end=applied;
       return closeTo(freezeShift,walk+walk) && std::abs(turnApplied-1)<1e-6;
     };
     Transform clear,dirty;
     if(!rolled(false,clear) || !rolled(true,dirty) || !same(clear,dirty))return 939;
   }
   // With a swing: it goes on pose by pose as if nothing had happened, and its stop ends level at the start.
   {
     auto swing=[&](LONG epoch){
       const LONG seq=local.swingSequence&~1;
       local.swingSequence=seq+1;
       local.swingEpoch=epoch;local.swingFlags=0;local.swingPushCount=0;local.swingHomeCount=0;
       local.swingPoint[0]=2;local.swingPoint[1]=4.5f;local.swingPoint[2]=3;local.swingAxis[0]=1;local.swingAxis[1]=local.swingAxis[2]=0;
       local.swingOmega2=3.27f;local.swingDrag=local.swingBrake=local.swingBrakeFriction=0;local.swingBrakeZone=.45f;local.swingPushRate=.28f;
       local.swingSequence=seq+2;
     };
     Transform path[2][60];
     for(int garbage=0;garbage<2;++garbage){
       clean();applied=turned;swing(++epochs);head();
       swingAngle=.6;swingRate=.5;applied=compose(swingStart,turnAbout(swingAxis,.6,swingPoint));swingWritten=applied;
       for(int i=0;i<60;++i){
         if(garbage && i==20){tracker(bad);turn(++epochs,4,up,1,1);} // the roll never gets a good pivot
         if(garbage && i==40)turn(0,0,up,0,0);
         if(!sound(head()))return 940;
         path[garbage][i]=applied;
       }
       swing(0);
       if(!sound(head()) || !same(applied,turned))return 940;
     }
     for(int i=0;i<60;++i)if(!same(path[0][i],path[1][i]))return 940;
     if(same(path[0][0],path[0][59]))return 940;
     // Garbage in the swing's own base: the offset stays and the swing hangs there.
     clean();applied=turned;swing(++epochs);head();swingRate=1;head();
     const Transform before=applied;
     swingStart.translation.x=std::numeric_limits<double>::quiet_NaN();
     if(!sound(head()) || !bandSame(applied,before) || swingRate!=0)return 941;
     for(int i=0;i<30;++i)if(!sound(head()) || !same(applied,before))return 941;
     // An offset that was garbage before the pose: at rest at the identity, as after a Reset.
     clean();applied=turned;swing(++epochs);head();swingRate=1;head();
     applied.translation.y=std::numeric_limits<double>::infinity();
     for(int i=0;i<5;++i)if(!sound(head()) || !same(applied,Transform{}))return 941;
     swing(0);head();
   }
   // With a band: it pulls on from the last good offset without a jump and ends at its anchor. A garbage headset position does not get into the anchor, also with the turn kept or free.
   {
     auto band=[&](LONG epoch,LONG flags){
       const LONG seq=local.bandSequence&~1;
       local.bandSequence=seq+1;
       local.bandEpoch=epoch;local.bandFlags=flags;local.bandOmega=5;local.bandDamping=local.bandTurnDamping=8;local.bandGravity=0;local.bandFloorLimit=0;local.bandFloorAxis[0]=local.bandFloorAxis[2]=0;local.bandFloorAxis[1]=1;
       local.bandSequence=seq+2;
     };
     for(int way=0;way<2;++way)for(LONG flags:{0L,bandKeepTurnFlag,bandFreeTurnFlag}){
       clean();band(++epochs,flags);head();
       applied.rotation=turned.rotation;applied.translation={.4,.1,-.3};
       head();head();
       Q last=applied.rotation;
       if(way){tracker(bad);turn(++epochs,4,up,1,1);head();turn(0,0,up,0,0);}
       else headAt(bad);
       for(int i=0;i<540;++i){
         if(!offsetFinite(applied) || !offsetFinite(bandAnchor) || std::abs(last.w*applied.rotation.w+last.y*applied.rotation.y)<std::cos(.05))return 942;
         last=applied.rotation;head();
       }
       if(bandStateNow!=3 || !closeTo(seen(rawHead),rawHead,.001))return 942;
     }
     band(0,0);head();
   }
   // A hold: one garbage hand pose moves nothing and the drag goes on from there; a cancel in a garbage pose still goes back.
   {
     clean();room(0);local.command=holdCommand;
     run(1,pose(rawHand));t+=dt;run(1,pose(rawHand+V{.1,0,0}));
     const Transform before=applied;
     t+=dt;run(1,pose(bad));
     if(!bandSame(applied,before))return 943;
     t+=dt;run(1,pose(rawHand+V{.1,0,0}));
     if(!bandSame(applied,before))return 943;
     t+=dt;const auto out=run(1,pose(rawHand+V{.2,0,0}));
     if(!sound(out) || !closeTo(applied.translation,before.translation-V{.1,0,0}))return 943;
     clean();room(0);applied=turned;local.command=holdCommand;head();
     run(1,pose(rawHand));t+=dt;run(1,pose(rawHand+V{.1,0,0}));
     tracker(bad);turn(++epochs,4,up,1,0);local.command=3;head(); // 0 s: the roll acts (and breaks) in this very pose
     if(!bandSame(applied,turned))return 943;
     // A Reset stays a Reset.
     applied.translation.x=std::numeric_limits<double>::quiet_NaN();local.command=0;
     if(!sound(head()) || !bandSame(applied,Transform{}))return 943;
   }
   // Flight about a tracker with a garbage pose: flightOffset stays with the offset, and what SteamVR is told is finite (also with no turn, where the offset itself is fine).
   {
     auto fly=[&](float spin){
       const LONG seq=local.flightSequence&~1;
       local.flightSequence=seq+1;
       local.flight[0]=1;local.flight[1]=local.flight[2]=local.flight[3]=local.flight[5]=0;local.flight[4]=1;local.flight[6]=spin;
       local.flightPivot=4;local.flightStamp=static_cast<LONG>(GetTickCount());local.flightFloorOn=0;local.flightEpoch=++epochs;
       local.flightTargetSpeed=local.flightDecay=local.flightTurnDecay=local.flightFall=local.flightGravity=0;local.handoverAcceleration=0;
       local.flightSequence=seq+2;
     };
     for(float spin:{0.f,.5f}){
       clean();tracker(rawTracker);fly(spin);head();head();
       const Transform before=applied;const V total=flightTotal;
       tracker(bad);
       for(int i=0;i<3;++i)if(!sound(head()))return 944;
       if(spin!=0 && (!bandSame(applied,before) || !closeTo(flightTotal,total)))return 944;
       tracker(rawTracker);
       const V from=flightTotal;head();
       if(!closeTo(flightTotal,from+V{dt,0,0}) || bandSame(applied,before))return 944;
     }
   }
   // A garbage pose during a hold does not forget where the hold started: a cancel goes back there, at once or after more of the drag.
   for(double value:{bad.x,bad.y,1e308})for(int after=0;after<3;++after){
     clean();room(0);applied.translation={5,0,0};
     const Transform from=applied;
     local.command=holdCommand;head();
     run(1,pose(rawHand));
     for(int i=1;i<=10;++i){head();run(1,pose(rawHand+V{.1*i,0,0}));}
     if(!closeTo(applied.translation,{4,0,0}))return 945;
     head();run(1,pose({value,1.1,2.6}));
     if(!closeTo(applied.translation,{4,0,0}))return 945;
     for(int i=1;i<=after;++i){head();run(1,pose(rawHand+V{1+.1*i,0,0}));}
     if(!closeTo(applied.translation,{after==2 ? 3.9 : 4,0,0}))return 945; // the first good pose only takes the grip
     local.command=3;
     if(!sound(head()) || !bandSame(applied,from))return 945;
     // The next hold has its own start.
     applied.translation={7,0,0};local.command=holdCommand;head();
     run(1,pose(rawHand));t+=dt;run(1,pose(rawHand+V{.1,0,0}));
     local.command=3;head();
     if(!closeTo(applied.translation,{7,0,0}))return 945;
   }
   // Finite numbers no float holds (1e308) from another driver: during a hold that ends in a glide, in a hold that only turns, as a roll's pivot. Every later pose, the offset and what is published stay finite.
   {
     for(double value:{1e308,-1e308,1e39,3e37})for(LONG hold:{holdCommand,holdCommand+32768L})for(int late=0;late<3;++late){
       clean();room(100);local.wallCount=0;local.ceiling=0;applied.translation={1,0,0};
       local.command=hold;head();
       run(1,pose(rawHand));
       for(int i=1;i<=5;++i){head();run(1,pose(rawHand+V{.02*i,0,0},unit(Q{1,0,.02*i,0})));}
       const V last=seen(rawHead);
       const auto hand=run(1,pose({value,1.1,2.6},unit(Q{1,0,.12,0})));t+=.001;
       if(value!=3e37 && (!offsetFinite(applied) || !closeTo(seen(rawHead),last,.2) || !std::isfinite(hand.qRotation.w)))return 946;
       for(int i=0;i<late;++i){if(!sound(head()) || !sound(run(1,pose(rawHand+V{.1+.02*i,0,0}))))return 946;}
       local.command=-1;
       for(int i=0;i<200;++i){
         const auto out=head();
         if(!sound(out) || !motionFinite() || !sound(run(1,pose(rawHand))))return 946;
         if(value!=3e37 && !closeTo(posed(out),last,12))return 946;
       }
     }
     // The motion alone is garbage and the offset is not (a hand-over in a garbage headset pose): only the motion goes, at once, nothing bad is published.
     for(double value:{bad.x,bad.y,1e308}){
       glide(100);local.bounce=0;local.gravity=0;gravitySpeed=0;handOver();
       const V total=applied.translation;const Q rotation=applied.rotation;
       const auto out=headAt({value,1.5,3});
       (void)out;
       if(!offsetFinite(applied) || !motionFinite() || carryActive)return 946;
       for(int i=0;i<3;++i)if(!std::isfinite(local.carryLeft[i]) || !std::isfinite(local.carryVelocity[i]) || !std::isfinite(local.poseOffset[i]))return 946;
       if(std::abs(applied.rotation.w-rotation.w)>.01 || (std::isfinite(value) ? false : !closeTo(applied.translation,total,.1)))return 946;
       if(!calm(60))return 946;
     }
     // A finite offset is not touched when only the motion is bad, and the hold keeps its grip.
     for(double value:{bad.x,bad.y,1e308}){
       clean();room(0);applied=turned;local.command=holdCommand;head();
       run(1,pose(rawHand));t+=dt;run(1,pose(rawHand+V{.1,0,0}));
       const Transform before=applied;
       V* motions[]={&glideVelocity,&angularVelocity,&previousGlide,&previousSpin,&bandVelocity,&bandERate};
       for(V* motion:motions){
         motion->y=value;t+=dt;run(3,pose(rawTracker));
         if(!bandSame(applied,before) || !motionFinite() || length(*motion)!=0 || heldDevice!=1 || holdAgain)return 946;
       }
       gravitySpeed=value;t+=dt;run(3,pose(rawTracker));
       if(!bandSame(applied,before) || gravitySpeed!=0)return 946;
       t+=dt;run(1,pose(rawHand+V{.2,0,0}));
       if(!closeTo(applied.translation,before.translation-rotate(before.rotation,{.1,0,0})))return 946;
     }
   }
   // The new grip after a garbage hand position does not take the hold's own spin for a grabbed glide's: with the hand still the space stays, in the hold and after the release.
   for(LONG hold:{holdCommand+32768L,holdCommand})for(LONG device:{1,0})for(double value:{bad.x,bad.y,1e308}){
     clean();room(0);local.wallCount=0;local.pivotDevice=device;local.command=hold;head();
     Q hand{1,0,0,0};
     for(int i=0;i<20;++i){hand=unit(Q{std::cos(.01*i),0,std::sin(.01*i),0});run(1,pose(rawHand,hand));head();} // 1.8 rad/s
     if(length(angularVelocity)<.5)return 947;
     run(1,pose({value,1.1,2.6},hand));
     const Transform still=applied;
     auto stays=[&]{return sound(head()) && std::abs(still.rotation.w*applied.rotation.w+still.rotation.y*applied.rotation.y)>std::cos(.0005) && closeTo(seen(rawHead),rotate(still.rotation,rawHead)+still.translation,.005);}; // within .001 rad
     for(int i=0;i<180;++i){run(1,pose(rawHand,hand));if(!stays())return 947;}
     local.command=-1;
     for(int i=0;i<180;++i)if(!stays())return 947;
   }
   clean();room(0);local.bounce=0;local.ceiling=0;local.wallCount=0;
   local.command=0;head();
   local.turnSequence=0;local.flightSequence=0;local.flightStamp=0;local.heartbeat=GetTickCount();
   turnEpochSeen=0;resetBand();resetFreeze();resetSwing();
   flightClock=realFlightClock;
 }
 puts("Input checks passed: every glide field, the replay rotation, the flip, the turn block and the hold's pivot with NaN, Inf, huge, tiny and LONG_MIN / LONG_MAX (finite poses, no jump, working again after the repair), zero normal, highest ceiling, reported turn rate; safety net with Freeze, a swing, a band, a hold (a cancel still goes back to its start), flight, and for the motion alone (NaN, Inf, 1e308).");
 puts("Swing passed: rest, push (direction, .4 s, counts), period, energy and air drag, foot brake (zone, never reverses, holds still, limits), over the top, pivot fixed, home, epoch 0, settle, pause, pose gap, command 0, dead app, bad and torn blocks, published with the offset, velocities, hold, SET, hand-over, new epoch, no Freeze shift.");
 puts("Freeze passed: a walk leaves the seen head in place (height passes, or is pinned with bit 0, along freezeUp), hands stay with the head, velocity and acceleration taken off (also resent and with display correction), epoch 0 keeps the place, command 0 / dead app clear, stale, torn and bad blocks and NaN poses ignored, holds drag only relative to the body, cancel and spin glide keep their place, pinned height over the glide floor, SET, no shift with a band or swing on, published with the offset, held devices (position held, rotation their own).");
 puts("Rubber Band passed: anchor at the epoch, return to the anchor (position and rotation, tilted anchor), overshoot = Springiness %, same path at 90 / 30 Hz and with other devices' poses, release carries on, bit 0 (hold rotates), spin past 180 degrees, gravity sag at rest, floor (never below, no bounce, rest on the floor, swing along it, below-floor start), command 0 / 3 / negative, new epoch / epoch 0 / dead app, bad and torn blocks ignored, ack inside the pose pair, block bytes untouched, no NaN, band off = old behaviour; floor arms where the head is (after a Reset, release crossing the limit), release keeps the hand's velocity (cross term) and a seen-frame turn, critical and over-damped steps = closed form, a dead app's block is forgotten; a changed floor limit / flag arms the floor again where the head is, an identical re-send does not; an air rest never ends below the floor; flags bit 2 (the turn stays): the release keeps the rotation and no spin, the head returns to the anchor point, set / cleared while returning, a Reset is the identity, without 3D mode the flag changes nothing; Smooth Reset's hand-over with the band on: the band's velocity and spin join the carry without a step and report nothing, the band yields (same epoch stays off, a new epoch anchors there, epoch 0 / a dead app clear it), at rest a zero carry, keep-turn = no spin, spin limit, band off = the old capture; the band's armed floor guards the carry (never below the limit), the spin on a tilted anchor with a drag about two axes, a hand-over in the pose that ends a hold and in the pose of a new epoch; band version 3: the turn damping (rotation only, bad values and the .01 omega limit), the free turn (constant spin at C = 0, exp(-C t) and w / C, mode changes, hand-over), the floor never bounces, a drag cannot go through the floor (every pose, 3D rotation, tilted axis, cancel), the 5 mm arming tolerance, the pause (state 4, same pose, a new epoch, a release, free -> return during the pause).");
 puts("Snap Roll turn block passed: right-multiply about the pivot, easing on the driver's clock, nothing consumed late, no pivot fallback, bad blocks ignored, glide / flight / carry untouched, ack with the offset, fixed raw point pivot (65).");
 puts("Hand-over passed: the glide, flight and an older carry are summed at the seen head and braked by the driver on its own clock, floor guard, published with the offset, cleared by epoch 0 / command 0 / a hold, nothing without the fields.");
 puts("Flight Mode motion passed: smooth over uneven intervals, velocity and turn reported, flip taken out, streamed frames matched to their own pose, bad input ignored.");
 puts("Native pose tests passed: pitch, roll, offset controller pivot, release, cancellation, reset, space flip.");
}
