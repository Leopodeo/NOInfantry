using UnityEngine;
namespace NOInfantry.Squads
{
    // Shared, authored game-art finish. Each swatch has independent microtexture and surface response.
    internal static class EquipmentFinish
    {
        internal const int Size=192;
        private static Texture2D normal,fabricNormal,surface,fabricSurface;
        private static bool Paint(int i)=>i==0||i==1||i==5||i==10;
        private static bool Fabric(int i)=>i==3||i==11||i==13;
        private static bool Metal(int i)=>i==6||i==15;
        private static bool Optical(int i)=>i==4||i==7;
        internal static float Noise(int x,int y,int seed)
        {
            unchecked {uint h=(uint)(x*73856093 ^ y*19349663 ^ seed*83492791);h^=h>>16;h*=0x7feb352du;h^=h>>15;return (h&255u)*(1f/255f)-.5f;}
        }
        private static float SmoothNoise(int x,int y,int cell,int seed)
        {
            int ix=Mathf.FloorToInt(x/(float)cell),iy=Mathf.FloorToInt(y/(float)cell);
            float u=Mathf.SmoothStep(0,1,x/(float)cell-ix),v=Mathf.SmoothStep(0,1,y/(float)cell-iy);
            return Mathf.Lerp(Mathf.Lerp(Noise(ix,iy,seed),Noise(ix+1,iy,seed),u),Mathf.Lerp(Noise(ix,iy+1,seed),Noise(ix+1,iy+1,seed),u),v);
        }
        internal static Texture2D Build(Color[] palette,bool composite=false,bool fabricOnly=false)
        {
            var pixels=new Color32[Size*Size*16];
            for(int i=0;i<16;i++)for(int y=0;y<Size;y++)for(int x=0;x<Size;x++) {
                float d=Noise(x,y,i), stain=SmoothNoise(x,y,20,i+71);float v=1;var c=palette[i];
                if(fabricOnly||Fabric(i)) {
                    float weave=((x+2*y)%5<2?.04f:-.025f)+((2*x-y+Size*3)%7<2?.019f:-.011f);
                    v=.92f+stain*.14f+d*.17f+weave;
                    if(!fabricOnly&&i==11)v*=.90f;
                    c*=fabricOnly?(i==9?.55f:i==13?.63f:.74f):.77f;
                } else if(composite) {
                    v=Optical(i)?1:.91f+stain*.13f+d*.12f;c*=Optical(i)?1f:.84f;
                } else if(Paint(i)) {
                    float mottling=SmoothNoise(x,y,30,313)+SmoothNoise(x,y,11,11)*.40f;
                    v=.93f+mottling*.21f+stain*.065f+d*.12f;
                    if(d>.487f&&stain>.14f)v+=.14f; // subtle paint abrasion, not shiny panels
                    c*=.78f;
                } else if(i==12) {
                    float grain=Mathf.Sin((y+SmoothNoise(x,y,14,92)*7)*1.6f)*.075f+SmoothNoise(x/3,y,9,13)*.11f;
                    v=.94f+grain+d*.09f;c*=.82f;
                } else if(Metal(i)) {v=.91f+d*.16f+SmoothNoise(x/2,y,9,92)*.12f;c*=.83f;}
                else if(i==2){v=.92f+d*.17f+stain*.11f;c*=.83f;}
                else {v=.96f+stain*.05f+d*.045f;c*=Optical(i)?1f:.88f;}
                if(!composite&&!fabricOnly&&i==15)c=new Color(.035f,.043f,.045f);
                if(!composite&&!fabricOnly&&i==6)c=new Color(.33f,.36f,.35f);
                if(!composite&&!fabricOnly&&i==10)c=new Color(.29f,.31f,.265f);
                Color result=c*v;result.a=1;pixels[(y*16+i)*Size+x]=result;
            }
            var texture=new Texture2D(16*Size,Size,TextureFormat.RGBA32,true,false){name=fabricOnly?"NOInfantry woven canopy cloth":composite?"NOInfantry textured equipment composite":"NOInfantry matte equipment paint, metal and fabric",filterMode=FilterMode.Trilinear,anisoLevel=4,wrapMode=TextureWrapMode.Clamp};
            texture.SetPixels32(pixels);texture.Apply(true,true);return texture;
        }
        internal static Texture2D Surface(bool fabricOnly=false)
        {
            if(fabricOnly&&fabricSurface)return fabricSurface;if(!fabricOnly&&surface)return surface;
            var data=new Color32[16*Size*Size];for(int i=0;i<16;i++) {
                float metallic=fabricOnly?0:Metal(i)?(i==6?.52f:.025f):Paint(i)?.025f:0;
                float smooth=fabricOnly?.025f:Optical(i)?.32f:Metal(i)?(i==6?.18f:.055f):Paint(i)?.063f:Fabric(i)?.028f:i==2?.025f:.045f;
                for(int y=0;y<Size;y++)for(int x=0;x<Size;x++) {float variation=fabricOnly?.006f:.012f;var c=new Color(metallic,0,0,Mathf.Clamp01(smooth+Noise(x,y,i)*variation));data[(y*16+i)*Size+x]=c;}
            }
            var texture=new Texture2D(16*Size,Size,TextureFormat.RGBA32,true,true){name=fabricOnly?"NOInfantry canopy roughness":"NOInfantry material surface response",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};texture.SetPixels32(data);texture.Apply(true,true);if(fabricOnly)fabricSurface=texture;else surface=texture;return texture;
        }
        internal static Texture2D Normal(bool fabricOnly=false)
        {
            if(fabricOnly&&fabricNormal)return fabricNormal;if(!fabricOnly&&normal)return normal;
            var data=new Color32[16*Size*Size];for(int i=0;i<16;i++)for(int y=0;y<Size;y++)for(int x=0;x<Size;x++) {
                bool cloth=fabricOnly||Fabric(i);float amp=Optical(i)&&!fabricOnly?0f:cloth?.075f:Metal(i)?.035f:.06f;
                float nx=Noise(x,y,17+i)*amp+(cloth?(x%5<2?.025f:-.018f):0f);float ny=Noise(x,y,66+i)*amp+(cloth?(y%7<3?.025f:-.02f):0f);
                data[(y*16+i)*Size+x]=new Color(nx*.5f+.5f,ny*.5f+.5f,Mathf.Sqrt(1-nx*nx-ny*ny)*.5f+.5f,1);
            }
            var texture=new Texture2D(16*Size,Size,TextureFormat.RGBA32,true,true){name=fabricOnly?"NOInfantry canopy weave normal":"NOInfantry fine surface normal",filterMode=FilterMode.Trilinear,anisoLevel=4,wrapMode=TextureWrapMode.Clamp};texture.SetPixels32(data);texture.Apply(true,true);if(fabricOnly)fabricNormal=texture;else normal=texture;return texture;
        }
        internal static int Plane(Vector3 a,Vector3 b,Vector3 c){var n=Vector3.Cross(b-a,c-a);float x=Mathf.Abs(n.x),y=Mathf.Abs(n.y),z=Mathf.Abs(n.z);return x>y&&x>z?0:y>z?1:2;}
        private static float Map(float a)=>.5f+.45f*a/(.69f+Mathf.Abs(a));
        internal static Vector2 UV(Vector3 p,int plane,int swatch){float u=plane==0?p.z:p.x,v=plane==1?p.z:p.y;return new Vector2((swatch+Map(u))/16f,Map(v));}
    }
}
