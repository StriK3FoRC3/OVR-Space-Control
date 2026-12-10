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
int main(){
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
 puts("Flight Mode motion passed: smooth over uneven intervals, velocity and turn reported, flip taken out, streamed frames matched to their own pose, bad input ignored.");
 puts("Native pose tests passed: pitch, roll, offset controller pivot, release, cancellation, reset, space flip.");
}
