using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One static mesh per gait phase. These are shared by all squads of
    // either faction. No skeleton evaluation, extra transforms or material
    // instances are required to draw the small figure at range.
    internal static class MarchingSilhouette
    {
        private static readonly Material[] finishes=new Material[4];

        internal static void Dress(Renderer[] renderers,InfantryFactionLook look,bool special)
        {
            if(renderers==null||renderers.Length==0||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            ModelAssets.Init();
            int key=(look==InfantryFactionLook.PALA?1:0)+(special?2:0);
            if(!finishes[key])
            {
                Color32 C(int r,int g,int b)=>new Color32((byte)r,(byte)g,(byte)b,255);
                var cloth=special?C(49,58,50):key==1?C(156,137,102):C(84,101,70);
                var webbing=special?C(42,44,40):key==1?C(111,94,69):C(50,66,46);
                var colours=new[]{cloth,webbing,C(31,35,36),C(66,63,53),C(36,67,72),webbing,C(113,119,111),
                    C(55,57,51),C(122,104,75),cloth,webbing,cloth,C(112,92,81),C(137,113,72),C(187,188,168),C(19,22,22)};
                // Small swatches avoid re-baking the close-view uniform atlas
                // for a character only a few pixels high.
                const int size=24;
                var tex=new Texture2D(16*size,size,TextureFormat.RGBA32,true){name="Infantry field cloth "+key,wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                var pixels=new Color32[tex.width*tex.height];
                for(int y=0;y<size;y++)for(int x=0;x<tex.width;x++)
                {
                    int swatch=x/size;
                    var c=colours[swatch];
                    int tone=swatch==0||swatch==1?((x/4*73+y/3*13+x*y/31)%23-11):0;
                    pixels[y*tex.width+x]=C(c.r+tone,c.g+tone,c.b+tone);
                }
                tex.SetPixels32(pixels);tex.Apply(true,true);
                var mat=new Material(ModelAssets.Material){name="Infantry field kit "+key,mainTexture=tex,enableInstancing=true};
                if(mat.HasProperty("_BaseMap"))mat.SetTexture("_BaseMap",tex);
                finishes[key]=mat;
            }
            foreach(var renderer in renderers)if(renderer)renderer.sharedMaterial=finishes[key];
        }

        internal static void Build(MeshBuild b,Role role,float phase,float stride,float crouch=0f)
        {
            float shift=Mathf.Cos(phase)*.021f*stride;
            float lift=.030f*stride*Mathf.Sin(phase)*Mathf.Sin(phase);
            float h=1.28f+lift-.287f*crouch;
            Vector3 P(float x,float y,float z)=>new Vector3(x+shift,h+y,z);
            var tilt=Quaternion.Euler(7f+9f*crouch+1.6f*Mathf.Cos(2f*phase)*stride,5f*Mathf.Sin(phase)*stride,0);
            b.Box(P(0,-.35f,-.015f),new Vector3(.35f,.2f,.25f),0);
            b.Box(P(0,-.105f,0),new Vector3(.37f,.43f,.28f),1,tilt);
            b.Box(P(0,-.145f,.158f),new Vector3(.316f,.17f,.113f),5,tilt);
            b.Box(P(0,-.09f,-.202f),new Vector3(.315f,.40f,.165f),0,tilt);
            b.Ellipsoid(P(.018f,.205f,.063f),new Vector3(.113f,.152f,.111f),3,6,3);
            b.Ellipsoid(P(.016f,.302f,.052f),new Vector3(.139f,.118f,.149f),0,7,3);
            b.Box(P(.021f,.23f,.161f),new Vector3(.18f,.077f,.044f),4);
            for(int side=-1;side<=1;side+=2)
            {
                float t=phase+(side<0?Mathf.PI:0f);
                float forward=Mathf.Cos(t)*.335f*stride+.173f*side*crouch;
                float air=Mathf.Max(0,-Mathf.Sin(t))*stride;
                var hip=P(side*.10f,-.428f,-.02f);
                var ankle=new Vector3(side*.103f,.085f+.174f*air,forward-.015f);
                var half=(ankle-hip)*.5f;
                var normal=new Vector3(0,half.z,-half.y).normalized;
                var knee=hip+half+normal*Mathf.Sqrt(Mathf.Max(.002f,.424f*.424f-half.sqrMagnitude));
                b.Beam(hip,knee,.147f,0);b.Beam(knee,ankle,.123f,0);
                b.Box(knee+Vector3.forward*.05f,new Vector3(.14f,.134f,.076f),1);
                var foot=Quaternion.Euler((Mathf.Max(0,-Mathf.Cos(t))*30f-7f)*air,side*4,0);
                b.Box(ankle+foot*new Vector3(0,0,.048f),new Vector3(.136f,.15f,.254f),2,foot);
                var upper=P(side*.203f,.023f,.015f);
                var lower=P(side*.243f,-.236f,side<0?.209f:.021f);
                var palm=P(side<0?.063f:.112f,side<0?-.112f:-.106f,side<0?.485f:.252f);
                b.Beam(upper,lower,.143f,0);b.Beam(lower,palm,.114f,0);
                b.Box(palm,new Vector3(.092f,.102f,.093f),2);
            }
            // Rifle, LMG, long gun and shoulder tube read differently at zoom.
            bool heavy=role==Role.MachineGun||role==Role.LightMachineGun;
            bool tube=role==Role.AntiTank||role==Role.Manpads||role==Role.GuidedAntiTank;
            b.Beam(P(.131f,.027f,.061f),P(.082f,-.055f,.53f),heavy?.101f:.075f,2);
            b.Beam(P(.082f,-.055f,.53f),P(.055f,-.116f,role==Role.Sniper?.998f:heavy?.89f:.737f),heavy?.046f:.032f,2);
            b.Box(P(.092f,-.134f,.363f),new Vector3(heavy?.125f:.052f,.185f,heavy?.147f:.092f),2,tilt);
            b.Box(P(.098f,.045f,.32f),new Vector3(.066f,.071f,role==Role.Sniper?.201f:.099f),2,tilt);
            if(tube)b.Cylinder(P(-.224f,-.545f,-.211f),P(-.185f,.47f,-.251f),.076f,5,6);
        }
    }
}
