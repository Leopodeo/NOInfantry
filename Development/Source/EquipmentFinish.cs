using UnityEngine;
namespace NOInfantry.Squads
{
    // One contiguous texture per pass. The 16 cells all have a power-of-two
    // footprint so the small details survive oblique, mipmapped camera views.
    internal static class EquipmentFinish
    {
        internal const int Size=256;
        static Texture2D normal,fabricNormal,surface,fabricSurface;
        static bool Paint(int i)=>i==0||i==1||i==5||i==10;
        static bool Fabric(int i)=>i==3||i==11||i==13;
        static bool Optical(int i)=>i==4||i==7;
        internal static float Noise(int x,int y,int seed)
        {
            unchecked {uint h=(uint)(x*73856093 ^ y*19349663 ^ seed*83492791);h^=h>>16;h*=0x7feb352du;h^=h>>15;return (h&255u)*(1f/255f)-.5f;}
        }
        // Precompute two scales of value noise once per pattern instead of
        // evaluating four samples of a field for every pixel of every skin.
        static float[] Grain(int cell,int seed)
        {
            var field=new float[Size*Size];
            for(int y=0;y<Size;y+=cell)for(int x=0;x<Size;x+=cell)
            {
                var ax=x/cell;var ay=y/cell;
                // Match opposite edges when a swatch starts partway through the field.
                int nextX=(ax+1)%(Size/cell),nextY=(ay+1)%(Size/cell);
                float a=Noise(ax,ay,seed),b=Noise(nextX,ay,seed);
                float c=Noise(ax,nextY,seed),d=Noise(nextX,nextY,seed);
                for(int v=0;v<cell;v++)
                {
                    float f=(float)v/cell;f=f*f*(3-2*f);
                    float left=a+f*(c-a),right=b+f*(d-b);
                    for(int u=0;u<cell;u++)
                    {
                        float g=(float)u/cell;g=g*g*(3-2*g);
                        field[(y+v)*Size+x+u]=left+g*(right-left);
                    }
                }
            }
            return field;
        }
        static readonly float[] soil=Grain(32,192),rub=Grain(8,51);
        static int At(int x,int y,int i)=>((y+i*61)&255)*Size+((x+i*91)&255);
        static float Scuff(int x,int y,int i,float worn)
        {
            // Short scuffs follow the brushed direction, with interruptions
            // instead of a continuous bright stripe down every flat panel.
            int row=y+((x+i*59)>>4);
            var ridge=Noise((x+i*31)>>5,row,i+73);
            if(ridge<.452f||worn<-.045f)return 0;
            return (ridge-.452f)*14*(worn+.10f);
        }
        static Texture2D Atlas(Color32[] pixels,string name,bool linear)
        {
            var tex=new Texture2D(16*Size,Size,TextureFormat.RGBA32,true,linear){
                name=name,filterMode=FilterMode.Trilinear,anisoLevel=6,wrapMode=TextureWrapMode.Clamp};
            tex.SetPixels32(pixels);tex.Apply(true,true);return tex;
        }
        internal static Texture2D Build(Color[] palette,bool composite=false,bool fabricOnly=false)
        {
            var pixels=new Color32[Size*Size*16];
            for(int i=0;i<16;i++)
            {
                bool textile=fabricOnly||Fabric(i),glass=!textile&&Optical(i);
                bool coated=Paint(i)||i==2;
                Color baseColor=palette[i];
                if(!fabricOnly&&!composite)
                {
                    if(i==15)baseColor=new Color(.065f,.071f,.073f);
                    if(i==6)baseColor=new Color(.32f,.347f,.34f);
                    if(i==10)baseColor=new Color(.255f,.277f,.254f);
                }
                if(composite&&i==4)baseColor=new Color(.104f,.225f,.244f);
                baseColor*=textile?(fabricOnly?(i==9?.55f:i==13?.63f:.74f):.77f):
                    glass?1f:composite?.91f:coated?.84f:.88f;
                for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)
                {
                    float speck=Noise(x,y,i),broad=soil[At(x,y,i)],abrade=rub[At(x,y,i)];
                    float value;
                    if(textile)
                    {
                        float twill=((x+2*y)%7<3?.049f:-.030f)+((2*x-y+Size*3)%5<2?.026f:-.018f);
                        float ripstop=(x%37==0||y%37==0)?.037f:x%37==1||y%37==1?-.04f:0;
                        value=.91f+speck*.18f+abrade*.095f+broad*.15f+twill+ripstop;
                        if(i==11)value*=.92f;
                    }
                    else if(glass)
                    {
                        float rim=(x*.55f+y*.45f)/Size;
                        float slope=Mathf.Max(0,1-Mathf.Abs(rim-.67f)*12);
                        value=composite&&i==4?.43f+rim*.51f+slope*.32f:
                            .52f+rim*.36f+slope*.17f;
                    }
                    else if(i==6||i==10||i==8)
                    {
                        float brush=Noise(x>>6,y,22)*.092f+Noise(x>>4,y+2,71)*.066f;
                        value=.91f+brush+speck*.125f+broad*.14f+Scuff(x,y,i,abrade)*.45f;
                    }
                    else if(coated)
                    {
                        float exposed=Scuff(x,y,i,abrade);
                        value=.95f+broad*.165f+abrade*.132f+speck*.15f+exposed*.84f;
                        if(speck>.474f&&abrade>.155f)value+=.19f;
                    }
                    else if(i==12)value=.91f+Noise(x>>3,y,13)*.11f+speck*.06f+broad*.18f;
                    else value=.94f+broad*.08f+speck*.09f;
                    var c=baseColor*value;c.a=1;
                    pixels[(y*16+i)*Size+x]=c;
                }
            }
            return Atlas(pixels,fabricOnly?"NOInfantry woven canopy cloth":composite?
                "NOInfantry textured equipment composite":"NOInfantry matte equipment paint, metal and fabric",false);
        }
        internal static Texture2D Surface(bool fabricOnly=false)
        {
            if(fabricOnly&&fabricSurface)return fabricSurface;if(!fabricOnly&&surface)return surface;
            var data=new Color32[16*Size*Size];
            for(int i=0;i<16;i++)
            {
                bool cloth=fabricOnly||Fabric(i),glass=!cloth&&Optical(i);
                float spec=cloth?0:i==6?.64f:i==8?.52f:i==10?.40f:glass?.13f:.012f;
                float smooth=cloth?.073f:glass?.80f:i==6?.57f:i==8?.52f:i==10?.43f:
                    i==2?.21f:Paint(i)?.25f:.14f;
                for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)
                {
                    float n=Noise(x,y,i);
                    float wear=cloth||glass?0:Scuff(x,y,i,rub[At(x,y,i)]);
                    float polish=cloth||glass?n*.024f:soil[At(x,y,i)]*.10f+n*.062f+wear*.36f;
                    data[(y*16+i)*Size+x]=new Color(spec+wear*.28f,1,0,smooth+polish);
                }
            }
            var texture=Atlas(data,fabricOnly?"NOInfantry canopy roughness":"NOInfantry material surface response",true);
            if(fabricOnly)fabricSurface=texture;else surface=texture;return texture;
        }
        internal static Texture2D Normal(bool fabricOnly=false)
        {
            if(fabricOnly&&fabricNormal)return fabricNormal;if(!fabricOnly&&normal)return normal;
            var data=new Color32[16*Size*Size];
            for(int i=0;i<16;i++)for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)
            {
                bool cloth=fabricOnly||Fabric(i);
                float amp=Optical(i)&&!cloth?0f:cloth?.16f:i==6||i==10?.054f:.093f;
                float nx=Noise(x,y,17+i)*amp,ny=Noise(x,y,66+i)*amp;
                if(cloth)
                {
                    float diagonal=(x+2*y)%7<3?.047f:-.036f;
                    nx+=diagonal+(x%37==0?.058f:x%37==1?-.052f:0f);
                    ny+=diagonal+(y%37==0?.058f:y%37==1?-.052f:0f);
                }
                else if(amp>0)
                {
                    if(i==6||i==10)ny+=Noise(x>>5,y,22)*.063f;
                    ny+=Scuff(x,y,i,rub[At(x,y,i)])*.145f;
                }
                data[(y*16+i)*Size+x]=new Color(nx*.5f+.5f,ny*.5f+.5f,Mathf.Sqrt(1-nx*nx-ny*ny)*.5f+.5f,1);
            }
            var texture=Atlas(data,fabricOnly?"NOInfantry canopy weave normal":"NOInfantry fine surface normal",true);
            if(fabricOnly)fabricNormal=texture;else normal=texture;return texture;
        }
        internal static int Plane(Vector3 a,Vector3 b,Vector3 c){var n=Vector3.Cross(b-a,c-a);float x=Mathf.Abs(n.x),y=Mathf.Abs(n.y),z=Mathf.Abs(n.z);return x>y&&x>z?0:y>z?1:2;}
        static float Map(float a)=>.5f+.455f*a/(.4f+Mathf.Abs(a));
        internal static Vector2 UV(Vector3 p,int plane,int swatch){float u=plane==0?p.z:p.x,v=plane==1?p.z:p.y;return new Vector2((swatch+Map(u))/16f,Map(v));}
    }
}
