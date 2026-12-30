using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DroneRailArt
    {
        private const string Pack="Five shelf launcher";
        private const int Paint=0, Shade=2, Steel=5, Amber=6, Mint=8, Light=9, Dark=10, Red=15;
        private static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        private readonly GroundDroneLauncher owner;
        private readonly Transform root,pack;
        private readonly Transform[] rounds;
        private readonly Transform[] rams=new Transform[2],pistons=new Transform[2];
        private float pitch;
        internal Transform ReadyDrone=>rounds[owner.Slot];

        internal static void BuildTruck(Transform root,GroundDroneLauncher launcher)
        {
            DroneModel.Part("MSV mounting frame",root,Vector3.zero,"MSV chassis",Bed);
            var pack=DroneModel.Part(Pack,root,P(0,.31f,.70f),"MSV magazine",Magazine);
            pack.localRotation=Quaternion.Euler(0,180,0);
            for(int i=0;i<2;i++)
            {
                var piston=DroneModel.Part("Lift "+i,root,P(i==0?-.92f:.92f,.26f,-1.18f),"MSV hydraulic jack",m=>{
                    m.Cylinder(Vector3.zero,Vector3.forward*.79f,.092f,Dark,12);
                    m.Cylinder(Vector3.forward*.73f,Vector3.forward*.82f,.108f,Shade,12);
                    m.Cylinder(Vector3.forward*.06f,Vector3.forward*.20f,.102f,Amber,12);
                });
                piston.localRotation=Quaternion.Euler(0,180,0);
                DroneModel.Part("Ram "+i,piston,Vector3.zero,"MSV piston",m=>
                    m.Cylinder(Vector3.zero,Vector3.forward,.054f,Steel,12));
            }
            for(int i=0;i<GroundDroneLauncher.Capacity;i++)
            {
                float y=.255f+.426f*(4-i);
                var model=new DronePresentation(0,pack,true).Root;
                model.name="Ready "+i;
                model.localPosition=P(0,y,3.54f);
                bool scout=launcher.Scout(i);
                DroneModel.Part("Load stripe",model,P(0,.003f,.319f),scout?"recon band":"strike band",
                    m=>m.Cylinder(P(0,0,-.045f),P(0,0,.045f),.149f,scout?Mint:Amber,20));
                DroneModel.Part("Tray index",model,P(0,-.174f,.74f),scout?"recon index":"strike index",m=>{
                    for(int side=-1;side<=1;side+=2)
                        m.Box(P(side*.92f,0,0),P(.23f,.076f,.03f),scout?Mint:Amber);
                });
                // Avoid drawing every blade, optic and wing separately at map distances.
                var close=model.GetComponentsInChildren<Renderer>(true);
                var distant=DroneModel.Part("Stowed silhouette",model,Vector3.zero,scout?"recon silhouette":"strike silhouette",m=>{
                    m.Frustum(P(0,0,-.7f),P(0,0,.4f),.055f,.14f,Paint,8);
                    m.Frustum(P(0,0,.4f),P(0,0,.72f),.14f,.02f,Light,8);
                    m.Box(P(0,.01f,0),P(1.62f,.04f,.26f),Light);
                    m.Box(P(0,-.018f,.42f),P(.27f,.15f,.08f),scout?Mint:Amber);
                });
                var lod=model.gameObject.AddComponent<LODGroup>();
                lod.SetLODs(new[]{new LOD(.017f,close),new LOD(.0012f,new Renderer[]{distant.GetComponent<Renderer>()})});
                lod.RecalculateBounds();
            }
        }

        private static void Bed(MeshBuild m)
        {
            m.BevelBox(P(0,.20f,-1.62f),P(2.54f,.19f,4.78f),Shade,.04f);
            m.Box(P(0,-.12f,-3.93f),P(2.47f,.17f,.17f),Dark);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*1.155f;
                m.Box(P(x,-.01f,-1.59f),P(.1f,.32f,4.46f),Paint);
                m.Box(P(s*.87f,-.1f,-4.022f),P(.42f,.11f,.025f),Red);
                m.Box(P(s*1.15f,-.1f,-4.022f),P(.12f,.11f,.03f),Amber);
                m.BevelBox(P(s*.97f,-.15f,.46f),P(.54f,.53f,.72f),Paint,.04f);
                m.Box(P(s*1.25f,-.14f,.45f),P(.02f,.06f,.19f),Steel);
                for(int i=0;i<8;i++)m.Box(P(s*1.216f,-.04f,-.54f-.36f*i),P(.012f,.056f,.2f),i%2==0?Amber:Light);
                m.Cylinder(P(s*1.12f,.34f,.52f),P(s*1.31f,.34f,.52f),.114f,Dark,12);
            }
        }

        private static void Magazine(MeshBuild m)
        {
            // A recessed, open end exposes the stacked airframes and empty trays.
            m.BevelBox(P(0,1.10f,.12f),P(2.43f,2.2f,.19f),Shade,.04f);
            m.BevelBox(P(0,2.23f,2.25f),P(2.52f,.105f,4.54f),Paint,.032f);
            for(int i=0;i<5;i++)
            {
                float h=.426f*i;
                m.Box(P(0,h+.033f,2.32f),P(2.35f,.047f,4.24f),Shade);
                for(int s=-1;s<=1;s+=2)
                {
                    m.Box(P(s*.116f,h+.081f,2.31f),P(.045f,.058f,4.24f),Steel);
                    m.Box(P(s*1.123f,h+.082f,2.29f),P(.052f,.087f,4.26f),Dark);
                    m.Box(P(s*.98f,h+.045f,4.448f),P(.3f,.032f,.028f),Light);
                }
            }
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*1.189f;
                m.Box(P(x,1.11f,2.24f),P(.067f,2.15f,4.36f),Paint);
                for(int n=0;n<6;n++)
                {
                    float z=.13f+.85f*n;
                    m.BevelBox(P(s*1.228f,1.12f,z),P(.095f,2.19f,.095f),Shade,.014f);
                    for(int j=0;j<3;j++)
                        m.Box(P(s*1.28f,.22f+j*.9f,z),P(.023f,.067f,.065f),Steel);
                }
                for(int n=0;n<5;n++)
                {
                    float z=.56f+.85f*n;
                    m.Box(P(s*1.228f,1.12f,z),P(.017f,1.86f,.69f),Light);
                    m.Box(P(s*1.24f,1.12f,z),P(.02f,1.78f,.62f),Paint);
                    for(int k=0;k<6;k++)
                        m.Box(P(s*1.254f,.43f+k*.075f,z),P(.025f,.033f,.41f),Shade);
                    if(n==3)
                    {
                        m.Box(P(s*1.259f,1.42f,z),P(.018f,.55f,.52f),Shade);
                        m.Box(P(s*1.273f,1.38f,z),P(.012f,.28f,.036f),Light);
                        for(int j=-1;j<=1;j+=2)
                        {
                            m.Beam(P(s*1.273f,1.5f,z),P(s*1.273f,1.38f,z+j*.205f),.036f,Light);
                            m.Beam(P(s*1.273f,1.3f,z),P(s*1.273f,1.25f,z+j*.082f),.03f,Light);
                        }
                    }
                }
                m.Box(P(x,1.11f,4.437f),P(.116f,2.2f,.07f),Dark);
                for(int n=0;n<9;n++)
                    m.Box(P(x,.12f+.242f*n,4.48f),P(.107f,.085f,.023f),Amber,Quaternion.Euler(0,0,28*s));
                m.Box(P(s*.99f,2.23f,4.533f),P(.31f,.062f,.03f),Red);
                m.Beam(P(s*.04f,2.228f,4.55f),P(s*.29f,2.19f,4.55f),.032f,Light);
            }
        }

        internal DroneRailArt(GroundDroneLauncher launcher)
        {
            owner=launcher;
            root=launcher.transform;
            rounds=new Transform[owner.Count];
            if(owner.Team){BuildKit();return;}
            pack=root.Find(Pack);
            for(int i=0;i<rounds.Length;i++)rounds[i]=pack.Find("Ready "+i);
            for(int i=0;i<2;i++)
            {
                pistons[i]=root.Find("Lift "+i);
                rams[i]=pistons[i].Find("Ram "+i);
            }
        }

        internal void Present()
        {
            if(owner.Team){PresentKit();return;}
            if(pack==null)return;
            for(int i=0;i<rounds.Length;i++)
                if(rounds[i].gameObject.activeSelf==owner.Gone(i))rounds[i].gameObject.SetActive(!owner.Gone(i));
            pitch=owner.SettingUp?Mathf.SmoothStep(0,21,Mathf.Clamp01(owner.Elapsed/2f)):
                Mathf.MoveTowards(pitch,0,Time.deltaTime*12f);
            pack.localRotation=Quaternion.Euler(-pitch,180,0);
            for(int i=0;i<2;i++)
            {
                var stroke=pack.TransformPoint(P(i==0?.92f:-.92f,0,3.54f))-pistons[i].position;
                pistons[i].rotation=Quaternion.LookRotation(stroke,root.up);
                rams[i].localScale=P(1,1,stroke.magnitude);
            }
        }
    }
}
