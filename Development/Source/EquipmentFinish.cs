using UnityEngine;

namespace NOInfantry.Squads
{
    // One shared texture for the procedural equipment. Project in model space
    // so wear stays glued to opening panels, moving gun parts and wheel rims.
    internal static class EquipmentFinish
    {
        private const int Size=96;
        private static float Noise(int x,int y,int seed)
        {
            unchecked
            {
                uint h=(uint)(x*73856093 ^ y*19349663 ^ seed*83492791);
                h^=h>>16; h*=0x7feb352du; h^=h>>15;
                return (h&255u)*(1f/255f)-.5f;
            }
        }
        internal static Texture2D Build(Color[] palette,bool composite=false)
        {
            var pixels=new Color32[Size*Size*16];
            for(int i=0;i<16;i++)
            {
                bool paint=i==0||i==1||i==5||i==10||i==12;
                bool metal=i==2||i==6||i==15;
                bool fabric=i==3||i==11||i==13;
                for(int y=0;y<Size;y++)
                for(int x=0;x<Size;x++)
                {
                    float d=Noise(x,y,i), stain=Noise(x/7,y/5,i);
                    float v=1;
                    if(composite)
                    {
                        // Matte woven skin, clean optical inserts, machined rings.
                        v=(i==7||i>=12)?1f:i==5?.97f+Noise(x/9,y,92)*.135f:
                            .98f+stain*.065f+d*.078f+((x-y+96)%4<2?.025f:-.025f);
                    }
                    else if(paint)
                    {
                        float cells=Noise(x/19,y/23,313)+Noise((x+y/4)/9,y/12,11)*.55f+stain*.37f;
                        v=(cells<-.30f?.89f:cells>.29f?1.08f:.98f)+d*.091f+stain*.048f;
                        if(d>.483f&&stain>.1f)v+=.14f;
                    }
                    else if(metal)v=.92f+d*.19f+Noise(x/9,y,92)*.146f;
                    else if(fabric)v=.98f+stain*.075f+d*.125f+((x+y)%3==0?.045f:0);
                    var baseColor=palette[i];
                    if(!composite&&i==15)baseColor=new Color(.039f,.044f,.041f);
                    if(!composite&&i==6)baseColor=new Color(.458f,.504f,.48f);
                    if(!composite&&i==10)baseColor=new Color(.37f,.397f,.333f);
                    if(i==13&&!composite)
                    {
                        float grain=y+Mathf.Sin(x*.116f+y*.13f)*1.3f+Mathf.Sin((x-y)*.213f)*.38f;
                        v=.983f+.083f*Mathf.Sin(grain*1.52f)+.037f*Mathf.Sin(grain*3.1f)+.07f*stain+.046f*d;
                    }
                    var result=baseColor*v;
                    result.a=1;
                    pixels[(y*16+i)*Size+x]=result;
                }
            }
            var texture=new Texture2D(16*Size,Size,TextureFormat.RGBA32,true){
                name="Infantry equipment paint, metal and fabric",filterMode=FilterMode.Trilinear,
                anisoLevel=2,wrapMode=TextureWrapMode.Clamp};
            texture.SetPixels32(pixels);texture.Apply(true,true);return texture;
        }
        internal static int Plane(Vector3 a,Vector3 b,Vector3 c)
        {
            var n=Vector3.Cross(b-a,c-a);
            float x=Mathf.Abs(n.x),y=Mathf.Abs(n.y),z=Mathf.Abs(n.z);
            return x>y&&x>z?0:y>z?1:2;
        }
        private static float Map(float a)=>.5f+.45f*a/(.69f+Mathf.Abs(a));
        internal static Vector2 UV(Vector3 p,int plane,int swatch)
        {
            float u=plane==0?p.z:p.x,v=plane==1?p.z:p.y;
            return new Vector2((swatch+Map(u))/16f,Map(v));
        }
    }
}