using UnityEngine;

namespace NOInfantry.Squads
{
    // Shared, textured rigid sections, with no Animation, Animator, colliders,
    // scripts on individual crew, per-frame allocations or transforms on a gun.
    internal sealed partial class DeckHand
    {
        internal readonly DeckPost Post;
        internal Transform Stand; // Ground crews serve their own aircraft position first.
        internal readonly Transform Root,Chest,Head,Left,Right,LeftWrist,RightWrist;
        static Material material;
        readonly float phase;
        static Material luminous;
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        static Transform Part(string key,Transform parent,Vector3 position,System.Action<MeshBuild> geometry)
        {
            var shared=ModelAssets.Get("Deck "+key,geometry);
            if(!material)
            {
                var map=EquipmentFinish.Build(new [] {
                    new Color(.21f,.31f,.29f),new Color(.14f,.22f,.26f),new Color(.11f,.14f,.18f),
                    new Color(.89f,.62f,.42f),new Color(.07f,.25f,.31f),new Color(1,.38f,.06f),
                    Color.gray,new Color(.17f,.49f,.95f),new Color(1,.78f,.07f),new Color(1,.98f,.7f),
                    new Color(.2f,.77f,.37f),new Color(1,.16f,.12f),new Color(.68f,.35f,.86f),
                    new Color(.57f,.36f,.25f),Color.white,Color.black});
                material=new Material(ModelAssets.Material){name="NOInfantry flight deck workwear",mainTexture=map};
                if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",map);
            }
            var r=ModelAssets.MeshObject(key,parent,position,shared);
            r.sharedMaterial=material;
            return r.transform;
        }
        internal DeckHand(Transform parent,DeckPost post,int index)
        {
            Post=post;phase=index*2.39f+.1f;
            Root=new GameObject("Deck "+post.Job).transform;Root.SetParent(parent,false);
            Root.localPosition=post.Local;Root.localRotation=Quaternion.Euler(0,post.Yaw,0);
            var badge=post.Job==DeckJob.Director?8:post.Job==DeckJob.Fuel?12:post.Job==DeckJob.Ordnance?11:
                post.Job==DeckJob.Mechanic?10:post.Job==DeckJob.Safety?14:post.Job==DeckJob.Rescue?5:post.Driving?5:7;
            if(post.Mobile)MakeWorkGear();
            else Part("boots and trousers",Root,Vector3.zero,Legs);
            Chest=Part("vest "+badge,Root,P(0,.88f,0),b=>Vest(b,badge));
            int face=(index%3==1?13:3);
            Head=Part("cranial "+badge+" "+face,Chest,P(0,.65f,.016f),b=>Helmet(b,badge,face));
            Transform Sleeve(int s)=>Part("sleeve "+badge,Chest,P(s*.218f,.53f,0),b=>
            {
                b.Ellipsoid(Vector3.zero,P(.079f,.084f,.09f),badge);
                b.Frustum(Vector3.zero,P(0,-.31f,0),.078f,.062f,badge,10);
                b.Cylinder(P(0,-.105f,0),P(0,-.13f,0),.076f,14,10);
                b.Ellipsoid(P(0,-.31f,0),P(.064f,.067f,.065f),badge,8,4);
            });
            Left=Sleeve(-1);Right=Sleeve(1);
            bool wand=post.Job==DeckJob.Director;
            Transform Glove(Transform shoulder)=>Part(wand?"baton":"work glove",shoulder,P(0,-.31f,0),b=>
            {
                b.Frustum(Vector3.zero,P(0,-.235f,0),.061f,.047f,1,10);
                b.Cylinder(P(0,-.22f,0),P(0,-.254f,0),.054f,2,10);
                b.Ellipsoid(P(0,-.292f,.006f),P(.044f,.078f,.058f),2,8,5);
                b.Ellipsoid(P(.023f,-.292f,.048f),P(.022f,.041f,.029f),15,7,4);
                if(!wand)return;
                b.Cylinder(P(0,-.275f,0),P(0,-.404f,0),.026f,15,10);
                b.Cylinder(P(0,-.375f,0),P(0,-.41f,0),.041f,9,10);
                b.Cylinder(P(0,-.41f,0),P(0,-.428f,0),.039f,2,10);
            });
            LeftWrist=Glove(Left);RightWrist=Glove(Right);
            if(post.Cart)
            {
                var cart=Part(post.Job+" trolley",parent,post.Gear,b=>Cart(b,post.Job==DeckJob.Fuel));
                cart.localRotation=Root.localRotation;
            }
            if(wand){LightWand(LeftWrist);LightWand(RightWrist);}
            Pose(0);
        }
        static void Legs(MeshBuild b)
        {
            foreach(int s in new[]{-1,1})
            {
                Vector3 foot=P(s*.17f,.12f,s*.088f),knee=P(s*.144f,.49f,s*.038f+.048f);
                b.BevelBox(foot+P(0,-.037f,.045f),P(.147f,.122f,.275f),2,.03f);
                b.BevelBox(foot+P(0,-.092f,.045f),P(.151f,.056f,.289f),15,.02f);
                b.Frustum(foot,foot+P(0,.133f,0),.083f,.076f,2,9);
                b.Frustum(foot+P(0,.105f,0),knee,.081f,.094f,1,10);
                b.Ellipsoid(knee,P(.092f,.108f,.102f),1);
                b.Frustum(knee,P(s*.095f,.878f,0),.096f,.121f,1,10);
                b.BevelBox(P(s*.219f,.688f,.023f),P(.054f,.166f,.157f),1,.015f);
                b.Box(P(s*.22f,.731f,.023f),P(.062f,.038f,.166f),2);
            }
            b.Ellipsoid(P(0,.858f,0),P(.211f,.131f,.153f),1);
            b.BevelBox(P(0,.935f,0),P(.393f,.062f,.274f),2,.024f);
            b.Box(P(0,.934f,.143f),P(.073f,.048f,.012f),6);
        }
        static void Vest(MeshBuild b,int c)
        {
            b.Ellipsoid(P(0,.313f,0),P(.218f,.333f,.157f),c,14,9);
            b.BevelBox(P(0,.342f,0),P(.395f,.472f,.296f),c,.068f);
            b.Ellipsoid(P(0,.514f,0),P(.258f,.104f,.134f),c);
            foreach(int s in new[]{-1,1})
            {
                b.Box(P(s*.098f,.363f,0),P(.054f,.484f,.309f),c==14?5:9);
                b.Box(P(s*.098f,.363f,0),P(.026f,.484f,.313f),14);
                b.Beam(P(s*.10f,.553f,-.155f),P(s*.10f,.573f,.155f),.042f,9);
                b.Box(P(s*.196f,.248f,0),P(.035f,.07f,.255f),2);
                b.BevelBox(P(s*.084f,.252f,.159f),P(.135f,.135f,.064f),c,.018f);
                b.Box(P(s*.084f,.283f,.192f),P(.13f,.021f,.005f),2);
            }
            b.Box(P(0,.196f,0),P(.395f,.043f,.315f),14);
            b.Box(P(0,.345f,.166f),P(.023f,.45f,.008f),2);
            b.Box(P(0,.459f,-.154f),P(.275f,.101f,.017f),2);
            // Stencilled role markings and reflective tape on the back panel.
            int stripes=c==8?3:c==12||c==11?2:1;
            for(int i=0;i<stripes;i++)
                b.Box(P(0,.46f+(i-(stripes-1)*.5f)*.026f,-.165f),P(.203f,.018f,.009f),c);
            b.Box(P(0,.197f,-.16f),P(.36f,.044f,.018f),c==14?5:9);
            b.Box(P(.11f,.446f,.162f),P(.092f,.059f,.014f),2);
            b.Box(P(.11f,.448f,.173f),P(.066f,.024f,.01f),14);
            b.BevelBox(P(-.107f,.419f,.161f),P(.079f,.121f,.052f),2,.009f);
            b.Cylinder(P(-.127f,.42f,.166f),P(-.127f,.595f,.166f),.006f,15,6);
            b.Cylinder(P(0,.54f,0),P(0,.716f,0),.09f,2,10);
        }
        static void Helmet(MeshBuild b,int c,int face)
        {
            b.Ellipsoid(P(0,.093f,.028f),P(.103f,.137f,.108f),face,12,8);
            b.Ellipsoid(P(0,.15f,0),P(.129f,.126f,.14f),c,14,8);
            b.Box(P(0,.274f,0),P(.041f,.009f,.119f),14);
            b.BevelBox(P(0,.114f,.122f),P(.222f,.081f,.064f),2,.02f);
            b.BevelBox(P(0,.114f,.147f),P(.202f,.059f,.029f),4,.011f);
            b.Ellipsoid(P(0,.067f,.13f),P(.021f,.035f,.022f),face,7,4);
            foreach(int s in new[]{-1,1})
            {
                b.Cylinder(P(s*.088f,.1f,0),P(s*.146f,.1f,0),.069f,2,10);
                b.Cylinder(P(s*.144f,.1f,0),P(s*.152f,.1f,0),.051f,c,9);
                b.Beam(P(s*.125f,.106f,0),P(s*.097f,.213f,0),.018f,2);
            }
            b.Cylinder(P(-.14f,.094f,0),P(-.04f,.035f,.156f),.006f,2,6);
            b.Ellipsoid(P(-.04f,.035f,.156f),P(.026f,.016f,.016f),15,7,4);
        }
        static void Cart(MeshBuild b,bool fuel)
        {
            b.BevelBox(P(0,.274f,0),P(1.42f,.14f,.71f),6,.038f);
            foreach(int s in new[]{-1,1})
            {
                foreach(int axis in new[]{-1,1})
                {
                    b.Cylinder(P(s*.521f,.14f,axis*.275f),P(s*.521f,.14f,axis*.389f),.14f,15,14);
                    b.Cylinder(P(s*.521f,.14f,axis*.389f),P(s*.521f,.14f,axis*.397f),.073f,6,9);
                }
                b.Cylinder(P(-.68f,.28f,s*.235f),P(-.85f,.88f,s*.235f),.025f,6,8);
                b.Box(P(0,.295f,s*.356f),P(1.3f,.048f,.012f),8);
            }
            b.Cylinder(P(-.85f,.88f,.245f),P(-.85f,.88f,-.245f),.032f,2,9);
            if(fuel)
            {
                b.Cylinder(P(-.613f,.63f,.014f),P(.229f,.63f,.014f),.281f,14,18);
                foreach(float x in new[]{-.55f,.15f})b.Cylinder(P(x,.63f,.014f),P(x+.054f,.63f,.014f),.286f,12,16);
                // Handwheel and nozzle handle just above the hose reel.
                b.Cylinder(P(-.22f,.84f,-.08f),P(-.22f,1.005f,-.2f),.04f,6);
                b.Cylinder(P(-.22f,1.005f,-.2f),P(-.22f,1.032f,-.2f),.042f,11);
                Vector3 Rim(float a)=>P(-.22f+.094f*Mathf.Sin(a),1.02f,-.2f-.094f*Mathf.Cos(a));
                for(int i=0;i<16;i++)
                {
                    float a=i*Mathf.PI/8f;
                    b.Cylinder(Rim(a),Rim(a+Mathf.PI/8f),.014f,11,7);
                    if(i%4==0)b.Cylinder(Rim(a),P(-.22f,1.02f,-.2f),.008f,6,6);
                }
                b.Cylinder(P(.15f,.84f,-.08f),P(.15f,1.03f,-.24f),.024f,6,8);
                b.Cylinder(P(.32f,.89f,-.15f),P(.32f,1.03f,-.24f),.024f,6,8);
                b.Cylinder(P(.15f,1.03f,-.24f),P(.32f,1.03f,-.24f),.025f,2,9);
                b.BevelBox(P(.47f,.46f,0),P(.39f,.228f,.56f),12,.03f);
                b.Cylinder(P(.46f,.73f,-.26f),P(.46f,.73f,.26f),.193f,15);
                foreach(int s in new[]{-1,1})b.Cylinder(P(.46f,.73f,s*.235f),P(.46f,.73f,s*.267f),.233f,6);
                Vector3 Hose(float t)=>P(.46f-.2f*t,.738f-.196f*Mathf.Sin(t*Mathf.PI),-.3f-.143f*t);
                for(int i=0;i<9;i++)b.Cylinder(Hose(i/9f),Hose((i+1)/9f),.023f,2,7);
                b.Cylinder(Hose(1),P(.13f,.77f,-.423f),.039f,12,7);
            }
            else
            {
                foreach(float x in new[]{-.411f,.445f})b.Box(P(x,.419f,0),P(.123f,.183f,.624f),11);
                foreach(int s in new[]{-1,1})
                {
                    b.Cylinder(P(s*.372f,.39f,-.321f),P(s*.372f,.794f,-.3f),.019f,6,8);
                    b.Cylinder(P(s*.181f,.39f,-.321f),P(s*.181f,.794f,-.3f),.019f,6,8);
                    b.Cylinder(P(s*.181f,.794f,-.3f),P(s*.372f,.794f,-.3f),.023f,11,8);
                }
                for(int i=0;i<3;i++)
                {
                    float z=(i-1)*.201f;
                    b.Cylinder(P(-.611f,.575f,z),P(.418f,.575f,z),.087f,0,12);
                    b.Cylinder(P(.272f,.575f,z),P(.316f,.575f,z),.088f,8,12);
                    b.Frustum(P(.418f,.575f,z),P(.666f,.575f,z),.087f,.015f,6,12);
                    b.Box(P(-.49f,.575f,z),P(.196f,.307f,.024f),0);
                }
            }
        }
        // Solve elbow and forearm together, holding a point fixed on the cart
        // as the shoulders rock. The left glove traces the handwheel rim.
        void Grip(Transform upper,Transform wrist,int side,float t)
        {
            float a=.69f*Mathf.Sin(t*1.65f);
            Vector3 handle=Post.Job==DeckJob.Fuel?
                (side<0?P(-.22f+.094f*Mathf.Sin(a),1.02f,.74f-.094f*Mathf.Cos(a)):P(.23f,1.03f,.7f)):
                P(side*(.253f+.035f*Mathf.Sin(t*1.2f)),.794f,.64f);
            Reach(upper,wrist,side,handle);
        }
        void Reach(Transform upper,Transform wrist,int side,Vector3 handle)
        {
            var origin=upper.position;
            Vector3 toHand=Root.TransformPoint(handle)-origin;
            float distance=Mathf.Clamp(toHand.magnitude,.04f,.6019f);
            Vector3 axis=toHand.normalized;
            var pole=Vector3.ProjectOnPlane(Root.TransformDirection(P(side*.62f,-.65f,-.28f)),axis).normalized;
            float first=(.31f*.31f-.292f*.292f+distance*distance)/(2*distance);
            var elbow=axis*first+pole*Mathf.Sqrt(Mathf.Max(0,.31f*.31f-first*first));
            upper.rotation=Root.rotation*Quaternion.FromToRotation(Vector3.down,Root.InverseTransformDirection(elbow));
            wrist.rotation=Root.rotation*Quaternion.FromToRotation(Vector3.down,Root.InverseTransformDirection(toHand-elbow));
        }
        static void LightWand(Transform wrist)
        {
            if(!luminous)
            {
                var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Color")??
                    Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard")??material.shader;
                luminous=new Material(shader){name="NOInfantry illuminated launch batons"};
                var amber=new Color(5.2f,1.08f,.095f,1);
                if(luminous.HasProperty("_BaseColor"))luminous.SetColor("_BaseColor",amber);
                if(luminous.HasProperty("_Color"))luminous.SetColor("_Color",amber);
                if(luminous.HasProperty("_EmissionColor"))
                {
                    luminous.EnableKeyword("_EMISSION");
                    luminous.SetColor("_EmissionColor",amber);
                }
            }
            var wand=Part("illuminated baton",wrist,P(0,-.415f,0),b=>
            {
                b.Frustum(Vector3.zero,P(0,-.371f,0),.035f,.026f,14,12);
                b.Ellipsoid(P(0,-.368f,0),P(.026f,.027f,.026f),14);
            }).GetComponent<MeshRenderer>();
            wand.sharedMaterial=luminous;
            wand.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        static float Blend(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        internal DeckCue Cue {get;private set;}
        float cueAt,faceAt,startYaw,targetYaw;
        Quaternion startL,startR,startChest;
        internal void Signal(DeckCue next,float now,float yaw)
        {
            if(Cue!=next)
            {
                startL=Left.localRotation;startR=Right.localRotation;startChest=Chest.localRotation;
                Cue=next;cueAt=now;
            }
            if(Mathf.Abs(Mathf.DeltaAngle(targetYaw,yaw))>1.5f||faceAt==0)
            {startYaw=Root.localEulerAngles.y;targetYaw=yaw;faceAt=now;}
        }
        void Direct(float now)
        {
            float t=Mathf.Max(0,now-cueAt);
            float blend=Blend(0,.27f,t);
            float wave=.5f-.5f*Mathf.Cos(t*5f);
            float dip=Cue==DeckCue.Launch?Blend(0,.37f,t):0;
            if(faceAt!=0)Root.localRotation=Quaternion.Euler(0,Mathf.LerpAngle(startYaw,targetYaw,Blend(0,.42f,now-faceAt)),0);
            Chest.localRotation=Quaternion.Slerp(startChest,Quaternion.Euler(3+22*dip,-18*dip,5*dip),blend);
            Head.localRotation=Quaternion.Euler(-2-12*dip,11*dip+(Cue==DeckCue.Idle?17:3)*Mathf.Sin((now+phase)*1.5f),0);
            for(int s=-1;s<=1;s+=2)
            {
                var upper=s<0?Left:Right;
                var wrist=s<0?LeftWrist:RightWrist;
                var dir=P(s*.24f,-.95f,.25f);
                switch(Cue)
                {
                    case DeckCue.Stop:dir=P(-s*.41f,1,.25f);break;
                    case DeckCue.Ready:dir=P(s*.35f,1,.22f);break;
                    case DeckCue.Launch:dir=s<0?P(-.14f,.29f,1):P(1,.14f,0);break;
                    case DeckCue.WaveOff:dir=P(s*(.12f+.87f*wave),1-wave,.16f);break;
                    case DeckCue.OnSlope:dir=P(s,.22f,.33f);break;
                    case DeckCue.Rollout:dir=P(s,-.68f,.6f);break;
                    case DeckCue.Hover:dir=P(s,0,.03f);break;
                    case DeckCue.Land:dir=P(-s*.52f,-.96f,.32f);break;
                    case DeckCue.Lower:dir=P(s,-.08f-wave*1.25f,.08f);break;
                    case DeckCue.Lift:dir=P(s,.08f+wave*1.25f,.08f);break;
                    case DeckCue.Ahead:dir=P(s*.34f,.03f+wave,.95f-.59f*wave);break;
                    case DeckCue.Back:dir=P(s*.39f,-1+wave,.45f+wave*.54f);break;
                    case DeckCue.Left:
                    case DeckCue.Right:
                        bool point=Cue==DeckCue.Left?s>0:s<0;
                        dir=point?P(s,.01f,.14f):P(s*(.55f-wave),.56f,.6f);
                        break;
                }
                upper.localRotation=Quaternion.Slerp(s<0?startL:startR,Quaternion.FromToRotation(Vector3.down,dir),blend);
                wrist.localRotation=Quaternion.Euler(-8+5*dip,0,-s*3);
            }
        }

        internal void Pose(float now)
        {
            if(Post.Job==DeckJob.Director){Direct(now);return;}
            if(Post.Mobile){Work(now);return;}
            if(Duty!=CrewDuty.Routine){StandBy(now);return;}
            float t=now+phase,glance=Mathf.Sin(t*.61f),work=.5f+.5f*Mathf.Sin(t*1.21f);
            float radio=Blend(.56f,.92f,Mathf.Cos(t*.66f));
            float bend=Post.Cart?(Post.Job==DeckJob.Fuel?26+9*work:42+9*work):0;
            Chest.localRotation=Quaternion.Euler(bend+1.25f*Mathf.Sin(t*2.25f),glance*(Post.Cart?3:6),1.2f*Mathf.Cos(t));
            Head.localRotation=Quaternion.Euler(Post.Cart?10+10*work:glance*3,Mathf.Sin(t*.85f)*(Post.Cart?12:29),2*glance);
            for(int s=-1;s<=1;s+=2)
            {
                var upper=s<0?Left:Right;var elbow=s<0?LeftWrist:RightWrist;
                if(Post.Cart){Grip(upper,elbow,s,t*.14f);continue;}
                float raise=6+2*Mathf.Sin(t*1.47f+s),flex=23;
                if(s<0){raise+=26*radio;flex+=112*radio;}
                upper.localRotation=Quaternion.Euler(-raise,0,s*10);
                elbow.localRotation=Quaternion.Euler(-flex,0,-s*3);
            }
        }
    }
}
