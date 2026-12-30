using System;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class Motorbikes
    {
        internal static bool Is(TeamSpec spec)=>spec!=null&&(spec.Key=="MOTORBIKE"||spec.Key=="MOTORBIKE_4"||spec.Key=="MOTORBIKE_2");
        internal static int Stride(TeamSpec spec)=>Is(spec)?4:1;
        internal static int Spaces(TeamSpec spec)=>spec.Members.Length*Stride(spec);
        internal static int Slot(TeamSpec spec,int first,int rank)=>Is(spec)?((first+1)/2)*2+(rank/2)*8+rank%2:first+rank;
        // Center the pair between the Super Ibis ramp and the missile bay divider.
        internal static Vector3 Offset(Aircraft a)=>Vector3.forward*(HelicopterTransport.Super(a.definition)?.85f:1f);
        internal static Vector3 Seat(Aircraft a,TeamSpec spec,int slot)
        {
            var p=Cabin.Seat(a,slot);
            if(!Is(spec))return p;
            // Each pair reserves eight seat spaces. On a four-wide deck that is
            // only two rows, so alternate the pairs between inner and outer tracks.
            if(Cabin.For(a).DoubleBenches&&FieldCabin.Passengers(a)==null)
                p.x=(slot%2==0?-1f:1f)*((slot/8)%2==0?.7f:2.05f);
            return p+Offset(a);
        }
        internal static float SeatYaw(Aircraft a,TeamSpec spec,int slot)=>Is(spec)?180f:Cabin.SeatYaw(a,slot);
        internal static bool Fits(Aircraft a,int first,int count)
        {
            try
            {
                var layout=Cabin.For(a);var bays=CargoBayOccupancy.ForLoadout(a);
                if(SharedCargo.Shared(bays))return false;
                for(int rank=0;rank<count;rank++)
                {
                    var p=Seat(a,Catalog.Specs[15],Slot(Catalog.Specs[15],first,rank));
                    if(p.z<layout.Rear+.9f||p.z>layout.Front-.95f)return false;
                    if(bays==CargoBayOccupancy.Bays.Front&&p.z>CargoBayOccupancy.Boundary(a)-.95f)return false;
                    if(bays==CargoBayOccupancy.Bays.Rear)return false; // rear cargo blocks the bike ramp
                }
                return true;
            }
            catch(InvalidOperationException){return false;}
        }
        internal static bool RampAvailable(Aircraft a)=>a!=null&&!PrimroseCompatibility.Is(a.definition)&&
            (DoorRouting.Mask(a,DoorOperation.Ground)&1)!=0&&DoorRouting.Geometry(a,0,true,out _,out _,out _);
        internal static bool Riding(Squad s)=>s!=null&&Is(s.Spec)&&(s.Mode==SquadMode.Carried||s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Ground&&s.BikeRiding);
        internal const float MaxSpeed=100f/3.6f;
        internal static float Speed(Squad s)=>s.BikeRiding?MaxSpeed:Mathf.Min(Plugin.MoveSpeed.Value,6f);
        internal static void Initialize(Squad s)
        {
            if(!Is(s.Spec))return;
            foreach(var member in s.Members)
            {var view=member.Part.GetComponent<MotorbikeView>()??member.Part.gameObject.AddComponent<MotorbikeView>();view.Bind(s,member);}
        }
        internal static void Tick(Squad s)
        {
            if(!Is(s.Spec)||!s.Server)return;
            if(s.Mode!=SquadMode.Ground){Set(s,false);return;}
            bool combat=false;
            foreach(var m in s.Members)
            {
                if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                var target=m.Turret?.GetTarget()??m.SecondaryTurret?.GetTarget();
                if(target!=null&&!target.disabled&&NativeContacts.KnownEnemy(s.Vehicle.HQ.Value,target)){combat=true;break;}
            }
            if(combat){s.BikeCombatUntil=Time.time+5f;Set(s,false);return;}
            if(!s.HasDestination||Time.time<s.BikeCombatUntil){Set(s,false);return;}
            if(s.WalkingSpeed>.1f)s.BikeLastMoved=Time.time;
            if(s.BikeRiding)
            {if(Time.time-s.BikeLastMoved>1.5f)Set(s,false);return;}
            var delta=s.Destination.ToLocalPosition()-s.transform.position;delta.y=0;
            if(delta.sqrMagnitude>500f*500f){s.BikeLastMoved=Time.time;Set(s,true);}
        }
        private static void Set(Squad s,bool mounted)
        {if(s.BikeRiding==mounted)return;s.BikeRiding=mounted;MemberNavigation.Wake(s);CombatSafety.ReleaseTriggers(s);SquadNet.Dirty=true;}
        internal static GameObject Model(Transform parent,string name)
        {
            var mesh=ModelAssets.Get("Rider motorcycle",MotorbikeModel.Build);
            var bike=ModelAssets.MeshObject(name,parent,Vector3.zero,mesh).gameObject;
            MotorbikeModel.Wheel(bike.transform,true);
            MotorbikeModel.Wheel(bike.transform,false);
            return bike;
        }
        internal static void Preview(GameObject visual)
        {
            if(visual.transform.Find("Motorbike preview")==null)Model(visual.transform,"Motorbike preview");
            var rider=visual.GetComponent<BikeRiderVisual>()??visual.AddComponent<BikeRiderVisual>();rider.Preview=true;
        }
        internal static void Adopt(GameObject visual,Squad s,Member m)
        {
            if(!Is(s.Spec))return;
            var preview=visual.transform.Find("Motorbike preview");if(preview!=null){preview.gameObject.SetActive(false);UnityEngine.Object.Destroy(preview.gameObject);}
            var rider=visual.GetComponent<BikeRiderVisual>()??visual.AddComponent<BikeRiderVisual>();rider.Owner=s;rider.Member=m;rider.Preview=false;
        }
    }
    // Bike meshes are presentation only: no Rigidbody, joints, colliders or
    // independent vehicle AI inside the carrier or on the ground.
    [DefaultExecutionOrder(700)]
    internal sealed class MotorbikeView:MonoBehaviour
    {
        private Squad owner;private Member member;private GameObject bike;
        private bool wasMounted;private GlobalPosition parked;private Quaternion parkedYaw;
        private Transform front,rear;
        private float roll;
        private BikeSound031 sound;
        internal void Bind(Squad s,Member m)
        {
            owner=s;member=m;parked=transform.position.ToGlobalPosition();parkedYaw=transform.rotation;
            if(bike==null)bike=Motorbikes.Model(transform,"Motorbike");
            front=bike.transform.Find("Front spokes");rear=bike.transform.Find("Rear spokes");
            if(!owner.TryGetComponent(out sound))sound=owner.gameObject.AddComponent<BikeSound031>();
        }
        private void LateUpdate()
        {
            if(owner==null||member==null||bike==null)return;
            bool alive=!owner.Vehicle.disabled&&!member.Model.Dead&&member.Part.hitPoints>0;
            if(bike.activeSelf!=alive)bike.SetActive(alive);if(!alive)return;
            bool mounted=Motorbikes.Riding(owner);
            if(mounted)
            {
                var motion=transform.position-parked.ToLocalPosition();
                bool moving=wasMounted&&owner.Mode!=SquadMode.Carried&&motion.sqrMagnitude<25;
                float signed=moving?Vector3.Dot(motion,transform.forward):0;
                roll=Mathf.Repeat(roll+signed*(Mathf.Rad2Deg/.32f),360);
                if(front!=null&&rear!=null)
                    front.localRotation=rear.localRotation=Quaternion.AngleAxis(roll,Vector3.right);
                if(moving&&sound!=null)sound.Roll(owner,transform.position,Mathf.Abs(signed)/Mathf.Max(.001f,Time.deltaTime));
                bike.transform.SetPositionAndRotation(transform.position,transform.rotation);
                parked=transform.position.ToGlobalPosition();parkedYaw=transform.rotation;
            }
            else{bike.transform.SetPositionAndRotation(parked.ToLocalPosition(),parkedYaw);}
            if(wasMounted&&!mounted){var appearance=member.Part.GetComponent<SoldierAppearance>();appearance?.ResetAnimation();}
            wasMounted=mounted;
        }
    }
    [DefaultExecutionOrder(800)]
    internal sealed class BikeRiderVisual:MonoBehaviour
    {
        internal Squad Owner;internal Member Member;internal bool Preview;
        private Animation animation;private Transform[] nodes;private bool bound;
        private readonly Transform[] starts=new Transform[8],ends=new Transform[8];
        private Transform pelvis,spine,head,gun,butt,bore,tip;
        private GloveFit gloves;
        private static Vector3 Point(Transform t,float x,float y,float z)=>t.position+t.rotation*new Vector3(x,y,z);

        private void LateUpdate()
        {
            if(!Preview&&(Owner==null||!Motorbikes.Riding(Owner)||Member==null||Member.Model.Dead))
            {
                return;
            }
            if(!bound){nodes=GetComponentsInChildren<Transform>(true);animation=GetComponentInChildren<Animation>();
                var names=new[]{"Thigh_L","Shin_L","Arm_L","Forearm_L","Thigh_R","Shin_R","Arm_R","Forearm_R"};
                var children=new[]{"Shin_L","Foot_L","Forearm_L","Palm_L","Shin_R","Foot_R","Forearm_R","Palm_R"};
                for(int i=0;i<8;i++){string a=names[i],b=children[i];starts[i]=Array.Find(nodes,n=>n.name==a);ends[i]=Array.Find(nodes,n=>n.name==b);}
                Transform Bone(string name)=>Array.Find(nodes,t=>t.name==name);
                pelvis=Bone("Pelvis");spine=Bone("Spine");head=Bone("Head");
                gun=Bone("Weapon");butt=Bone("ButtStock");bore=Bone("BoreRear");tip=Bone("MuzzleVisual");
                gloves=GetComponent<GloveFit>();
                bound=true;
            }
            if(animation==null||animation["Idle"]==null||pelvis==null||spine==null)return;
            if(!animation.IsPlaying("Idle"))animation.Play("Idle");
            var idle=animation["Idle"];idle.speed=0;idle.normalizedTime=.17f;animation.Sample();animation.Stop();
            // The frame, not the last turret bearing, determines the saddle,
            // handlebar and foot-peg coordinates.
            var frame=Preview?transform:Member.Part.transform;
            if(!Preview)transform.rotation=frame.rotation;
            var up=frame.up;var right=frame.right;var forward=frame.forward;
            pelvis.position=Point(frame,0,.888f,-.109f);
            spine.rotation=Quaternion.AngleAxis(18f,right)*spine.rotation;
            if(head!=null)head.rotation=Quaternion.AngleAxis(-15f,right)*head.rotation;
            if(gun!=null&&butt!=null&&bore!=null&&tip!=null)
            {
                var muzzleAxis=tip.position-bore.position;
                if(muzzleAxis.sqrMagnitude>.01f)
                {
                    var anchor=Point(frame,.223f,1.46f,-.155f);
                    var old=butt.position;
                    var turn=Quaternion.FromToRotation(muzzleAxis,-up-forward*.315f-right*.06f);
                    gun.SetPositionAndRotation(anchor+turn*(gun.position-old),turn*gun.rotation);
                }
            }
            for(int side=0;side<2;side++)
            {
                float sign=side==0?-1:1;int i=side*4;
                var peg=Point(frame,sign*.204f,.451f,-.165f);
                var bar=Point(frame,sign*.322f,1.065f,.491f);
                var sole=ends[i+1];var level=sole!=null?sole.rotation:Quaternion.identity;
                RopeGripPose.Solve(starts[i],starts[i+1],sole,peg,forward+right*(sign*.34f));
                if(sole!=null)sole.rotation=Quaternion.AngleAxis(5f,right)*level;
                RopeGripPose.Solve(starts[i+2],starts[i+3],ends[i+3],bar,right*(sign*.78f)-up*.81f);
            }
            gloves?.Steering(frame.rotation);
        }
    }
}
