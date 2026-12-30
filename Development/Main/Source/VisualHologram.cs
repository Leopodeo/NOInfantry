using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        internal static bool HolographicPlane(Member m,out Vector3 centre,out float bank)
        {
            centre=Vector3.zero;bank=0;
            if(!root||!root.activeSelf||operatorMember!=m||iron||VcsKit.Tube||!(slot==0&&role!=Role.Sniper||station))return false;
            var t=root.transform;
            var q=t.localRotation;
            centre=t.localPosition+q*P(0,VcsFieldWeapons.HoloEye,VcsFieldWeapons.HoloPlane);
            var up=q*Vector3.up;
            bank=Mathf.Atan2(up.x,up.y)*Mathf.Rad2Deg;
            return centre.z>.03f;
        }
    }

    internal static class VcsHologram
    {
        // Diameters are angular. Use the actual camera FOV and pixel height,
        // never the user's UI scale, to place the ring at the aim ray.
        const float Minute=Mathf.Deg2Rad/60;
        static readonly Texture2D[] reticles=new Texture2D[2];
        static readonly float[] radii=new float[2];
        static float Focal(float height,float fov)=>height*.5f/Mathf.Tan(Mathf.Clamp(fov,4,125)*Mathf.Deg2Rad*.5f);
        static float Radius(float focal)=>Mathf.Max(9.5f,focal*Mathf.Tan(34*Minute));

        // Rasterize once at settled magnification. Sixteen coverage samples per
        // pixel keep the diagonal arcs thin. Only the small point and stroke
        // width use a readability floor on lower-resolution displays.
        static Texture2D Raster(int index,float radius)
        {
            if(reticles[index]&&Mathf.Abs(radii[index]-radius)<.04f)return reticles[index];
            if(reticles[index])Object.Destroy(reticles[index]);
            int half=Mathf.CeilToInt(radius*1.40f+4);
            int size=2*half;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false)
            {
                hideFlags=HideFlags.DontSave,name="VCS / projected ring",
                filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
            };
            var pixels=new Color32[size*size];
            float dot=Mathf.Max(.93f,radius/68);
            float stroke=Mathf.Max(.52f,radius*.031f);
            float soft=Mathf.Max(.86f,stroke*1.68f);
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float light=0,alpha=0;
                for(int j=0;j<4;j++)for(int i=0;i<4;i++)
                {
                    float u=Mathf.Abs(x-half+(i+.5f)*.25f),v=Mathf.Abs(y-half+(j+.5f)*.25f);
                    float d=Mathf.Sqrt(u*u+v*v);
                    float ring=Mathf.Abs(d-radius)-stroke;
                    float tick=Mathf.Max(Mathf.Min(u,v)-stroke*1.15f,
                        Mathf.Abs(Mathf.Max(u,v)-radius*1.104f)-radius*.177f);
                    float edge=Mathf.Min(d-dot,Mathf.Min(ring,tick));
                    float core=Mathf.Clamp01(.5f-edge*3f);
                    float flare=Mathf.Max(0,1-Mathf.Max(0,edge)/soft);
                    float fringe=Mathf.Max(0,1-Mathf.Max(0,edge)/1.44f);
                    float red=core+(1-core)*flare*flare*.45f;
                    light+=red;
                    alpha+=red+(1-red)*fringe*.40f;
                }
                float brightness=alpha>.0001f?light/alpha:1;
                Color ink=Color.Lerp(new Color(.115f,.01f,.004f),new Color(1,.149f,.033f),brightness);
                ink.a=alpha*(1f/16);
                pixels[y*size+x]=ink;
            }
            texture.SetPixels32(pixels);texture.Apply(false,true);
            radii[index]=radius;
            return reticles[index]=texture;
        }

        internal static bool Draw(Member m,float cx,float cy,float guiHeight)
        {
            if(!VcsHands.HolographicPlane(m,out var sight,out float bank))return false;
            var camera=VcsView.Camera;
            if(!camera||guiHeight<=0||Screen.height<1)return false;
            float pixels=Screen.height;
            int index=VcsKit.Slot==2?1:0;
            float nominal=Radius(Focal(pixels,VcsKit.Fov(1)));
            var texture=Raster(index,nominal);
            float focal=Focal(pixels,camera.fieldOfView);
            float k=guiHeight/pixels;
            float half=texture.width*.5f*k*Radius(focal)/nominal;
            // Collimated reticle stays on the camera ray. As the shooter
            // raises the gun, clip it to the recessed optical aperture.
            float scale=focal*k/sight.z;
            float x0=Mathf.Max(-half,scale*(sight.x-.01465f));
            float x1=Mathf.Min(half,scale*(sight.x+.01465f));
            float y0=Mathf.Max(-half,scale*(-sight.y-.0111f));
            float y1=Mathf.Min(half,scale*(-sight.y+.0111f));
            if(x1<=x0||y1<=y0)return true;
            var old=GUI.matrix;
            var color=GUI.color;
            try
            {
                if(Mathf.Abs(bank)>.08f)VcsHud.Rotate(bank,new Vector2(cx,cy));
                GUI.color=Color.white;
                GUI.DrawTextureWithTexCoords(new Rect(cx+x0,cy+y0,x1-x0,y1-y0),texture,
                    new Rect(.5f+x0/(2*half),.5f-y1/(2*half),(x1-x0)/(2*half),(y1-y0)/(2*half)),true);
            }
            finally{GUI.matrix=old;GUI.color=color;}
            return true;
        }
    }
}
