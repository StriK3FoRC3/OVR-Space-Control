// Exercise the same pose processing used by the SteamVR provider without registering it.
#include "Driver.cpp"
#include <cstdio>

bool approximatelyEqual(double expected,double actual){return std::abs(expected-actual)<1e-8;}
struct Fake{
  static vr::EVRInputError create(void*,vr::PropertyContainerHandle_t container,const char*,vr::VRInputComponentHandle_t* handle,vr::EVRScalarType,vr::EVRScalarUnits){*handle=container;return vr::VRInputError_None;}
  static vr::EVRInputError update(void*,vr::VRInputComponentHandle_t,float value,double){seen=value;return vr::VRInputError_None;}
  static inline float seen=0;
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
   handSample=GetTickCount()-20;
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
   handSample=GetTickCount()-20;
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
   handSample=GetTickCount()-20;
   process(1,flightHand);
 }
 {
   Q beforeCoast=applied.rotation;
   local.spinResistance=0;
   local.command=-1-100;
   glideTime=GetTickCount()-50;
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
 hand=head;hand.vecPosition[0]+=1.1;handSample=GetTickCount()-10;process(1,hand);
 if(!std::isfinite(glideVelocity.x)||glideVelocity.x>=0||glideVelocity.x < -21)return 14;
 local.command=-1;glideTime=GetTickCount()-10;auto moving=head;process(0,moving);
 if(!std::isfinite(moving.vecPosition[0])||applied.translation.x>=-3.2)return 15;
 auto turned=head;turned.qRotation={k,0,k,0};process(0,turned);
 if(!approximatelyEqual(turned.qRotation.y,k))return 16;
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
 glideTime=GetTickCount()-50;auto impact=head;process(0,impact);
 if(!approximatelyEqual(impact.vecPosition[1],1) || !approximatelyEqual(glideVelocity.y,2) || glideVelocity.x!=1 || normSquared(angularVelocity)!=0)return 22;
 local.command=-101;local.spinResistance=0;angularVelocity={0,0,1};
 glideTime=GetTickCount()-50;auto spinning=head;process(0,spinning);
 if(normSquared(glideVelocity)!=0 || angularVelocity.z!=1 || spinning.qRotation.z<=0)return 23;
 // Reverse gravity accelerates upward even with movement resistance at 100%.
 applied={};local.bounce=0;local.floorOffset=0;local.gravity=-50;local.ceiling=0;
 local.spinResistance=100;local.command=-101;gravitySpeed=0;
 glideTime=GetTickCount()-50;auto rising=head;process(0,rising);
 if(rising.vecPosition[1]<=head.vecPosition[1] || gravitySpeed<=0)return 24;
 local.gravity=0;local.ceiling=1;
 glideTime=GetTickCount()-50;auto rebounding=head;process(0,rebounding);
 if(!approximatelyEqual(rebounding.vecPosition[1],1) || gravitySpeed>=0)return 25;
 local.ceiling=0;local.gravity=100;applied.translation.y=1;gravitySpeed=0;
 glideTime=GetTickCount()-50;auto falling=head;process(0,falling);
 if(falling.vecPosition[1]>=2 || falling.vecPosition[1]<=1)return 26;
 puts("Positive gravity, negative gravity and ceiling rebound passed.");
 applied={};local.ceiling=0;local.gravity=0;local.wallCount=1;
 local.walls[0][0]=1;local.walls[0][3]=2;
 local.command=-1;gravitySpeed=0;glideVelocity={-2,0,1};angularVelocity={};
 glideTime=GetTickCount()-50;auto wallImpact=head;process(0,wallImpact);
 if(wallImpact.vecPosition[0]<=2 || glideVelocity.x!=2 || glideVelocity.z!=1)return 27;
 puts("Wall reflection preserves tangential glide.");
 applied={};local.wallCount=0;local.gravity=100;local.bounce=1;local.floorOffset=1;
 glideVelocity={};gravitySpeed=0;
 for(int frame=0;frame<8;++frame){
   glideTime=GetTickCount()-50;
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
 local.heartbeat=GetTickCount();local.brake=50;glideTime=GetTickCount();
 local.command=17;hand=head;process(1,hand);
 glideTime=GetTickCount()-50;handSample=glideTime;
 hand=head;hand.vecPosition[2]-=.25;process(1,hand);
 if(!(previousGlide.x>0 && previousGlide.x<2 && previousSpin.y>0 && previousSpin.y<1 &&
     glideVelocity.z>0)){
   std::printf("Brake sample: glide %.3f, spin %.3f, new pull %.3f\n",previousGlide.x,previousSpin.y,glideVelocity.z);return 29;
 }
 for(int strength : {0,100}){
   local.command=0;brakeHead=head;process(0,brakeHead);
   glideVelocity={2,0,0};angularVelocity={0,1,0};rotationPivot={};
   local.brake=strength;local.command=17;hand=head;
   glideTime=GetTickCount()-50;process(1,hand);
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
   glideTime=GetTickCount()-50;auto landing=head;process(0,landing);
   if(!(landing.vecPosition[1]>.5 && landing.vecPosition[1]<1.5 && gravitySpeed<0))return 47;
   for(int frame=0;frame<400;++frame){glideTime=GetTickCount()-50;auto settling=head;process(0,settling);}
   auto rested=head;glideTime=GetTickCount()-50;process(0,rested);
   if(!approximatelyEqual(rested.vecPosition[1],1.5))return 48;
   local.gravity=0;local.command=0;
   process(0,head);
 }
// Thumbstick inversion: only left/right axes of thumbsticks recorded at creation, only with the app's flag set and a fresh heartbeat.
 {
   local.heartbeat=GetTickCount();local.stickInvert=0;
   noteScalar("/input/joystick/x",1000);noteScalar("/input/thumbstick/x",1001);noteScalar("/input/joystick/y",1002);
   noteScalar("/input/trackpad/x",1003);noteScalar("/input/trigger/value",1004);noteScalar("/input/joystick/x",1000);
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
   for(vr::VRInputComponentHandle_t extra=2000;extra<2040;++extra)noteScalar("/input/joystick/x",extra);
   local.stickInvert=1;
   if(stickValue(2039,.5f)!=-.5f || local.stickHandleCount!=stickSlots)return 57;
   local.stickInvert=0;
   // Every IVRDriverInput version has its own trampolines but shares one handle table: a stick axis created through one version
   // is negated by the update path of every version, and the trampolines pass the (negated) value to their own original.
   for(int v=0;v<4;++v){originalCreateScalar[v]=Fake::create;originalUpdateScalar[v]=Fake::update;}
   stickUsed=0;stickWrites=0;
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
   stickUsed=0;stickWrites=0;
   local.heartbeat=GetTickCount();local.stickInvert=0;local.stickHandleCount=0;local.flipVersion=1;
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
 puts("Native pose tests passed: pitch, roll, offset controller pivot, release, cancellation, reset, space flip.");
}
