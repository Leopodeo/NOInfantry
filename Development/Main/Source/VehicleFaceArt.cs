using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The rim and fixed azimuth graduations never move relative to their
        // glass. Generate these small masks once and leave the live bore, hull,
        // lock and pitch indicators independent. No extra canvas or camera.
        static Texture2D compassPlate,cornerSeal,edgeShadeH,edgeShadeV;
        static Texture2D FaceDetail(string name,int w,int h,Color32[] data)
        {
            var image=new Texture2D(w,h,TextureFormat.RGBA32,false)
            {
                hideFlags=HideFlags.DontSave,filterMode=FilterMode.Bilinear,
                wrapMode=TextureWrapMode.Clamp,name="VCS / "+name
            };
            image.SetPixels32(data);image.Apply(false,true);return image;
        }
        static void FreeFaceArt()
        {
            void Free(ref Texture2D item)
            {
                if(item)Object.Destroy(item);
                item=null;
            }
            Free(ref compassPlate);Free(ref cornerSeal);Free(ref edgeShadeH);Free(ref edgeShadeV);
            Free(ref textFeather);Free(ref fascia);Free(ref reflection);Free(ref smallArc);Free(ref largeArc);Free(ref leadRing);Free(ref boreRing);
        }
        static void FixedAzimuth(Vector2 center)
        {
            const int size=76,n=size*2;
            if(!compassPlate)
            {
                var pixels=new Color32[n*n];
                // Generate the scale in radial order, avoiding trigonometry
                // for every pixel of the plate. The display is symmetric.
                for(int s=0;s<=1160;s++)
                {
                    float theta=(-145f+s*.25f)*Mathf.Deg2Rad;
                    int x=Mathf.RoundToInt(n*.5f-.5f+64*Mathf.Sin(theta));
                    int y=Mathf.RoundToInt(n*.5f-.5f+64*Mathf.Cos(theta));
                    for(int i=-1;i<=1;i++)for(int j=-1;j<=1;j++)
                    {
                        float a=x+i-n*.5f+.5f,b=y+j-n*.5f+.5f;
                        float opacity=Mathf.Clamp01(1.82f-Mathf.Abs(Mathf.Sqrt(a*a+b*b)-64));
                        var tint=fieldRule;tint.a=(byte)(tint.a*opacity);
                        pixels[x+i+n*(y+j)]=tint;
                    }
                }
                for(int i=-4;i<=4;i++)
                {
                    var tint=i==0?ice:subtle;
                    var d=CompassAxis(i*30);
                    var p=new Vector2(d.x,-d.y);
                    for(int r=58;r<=(i==0?70:64);r++)
                    {
                        int x=Mathf.RoundToInt(n*.5f-.5f+p.x*r),y=Mathf.RoundToInt(n*.5f-.5f+p.y*r);
                        int half=i==0?2:1;
                        for(int j=-half;j<half;j++)
                            pixels[x+Mathf.RoundToInt(j*p.y)+n*(y-Mathf.RoundToInt(j*p.x))]=tint;
                    }
                }
                compassPlate=FaceDetail("hull bearing ticks",n,n,pixels);
            }
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(center.x-size*.5f,center.y-size*.5f,size,size),compassPlate);
        }
        static void Seal(float w,float h,float rim)
        {
            if(!cornerSeal||!edgeShadeH||!edgeShadeV)
            {
                const int size=64;
                var pixels=new Color32[size*size];
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                {
                    float d=x+y+1f-54f;
                    var c=new Color32(4,10,12,249);
                    float ink=Mathf.Clamp01(1.75f-Mathf.Abs(d)*.7071f);
                    Color32 tint=Color.Lerp(c,fieldRule,ink);
                    if(d>0)tint.a=(byte)(fieldRule.a*ink);
                    pixels[x+(size-1-y)*size]=tint;
                }
                cornerSeal=FaceDetail("optic corner",size,size,pixels);
                var edge=new Color32[24];
                for(int i=0;i<edge.Length;i++)
                {
                    float a=1-i/23f;
                    edge[i]=new Color32(2,9,12,(byte)(70*a*a));
                }
                edgeShadeH=FaceDetail("seal horizontal",24,1,edge);
                edgeShadeV=FaceDetail("seal vertical",1,24,edge);
            }
            var backing=new Color32(2,7,9,239);
            Tile(0,0,w,rim,backing);Tile(0,h-rim,w,rim,backing);
            Tile(0,rim,rim,h-2*rim,backing);Tile(w-rim,rim,rim,h-2*rim,backing);
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(rim,rim,24,h-2*rim),edgeShadeH);
            GUI.DrawTextureWithTexCoords(new Rect(w-rim-24,rim,24,h-2*rim),edgeShadeH,new Rect(1,0,-1,1));
            GUI.DrawTexture(new Rect(rim,h-rim-24,w-2*rim,24),edgeShadeV);
            GUI.DrawTextureWithTexCoords(new Rect(rim,rim,w-2*rim,24),edgeShadeV,new Rect(0,1,1,-1));
            for(int i=0;i<4;i++)
            {
                bool left=(i&1)==0,top=i<2;
                GUI.DrawTextureWithTexCoords(new Rect(left?rim:w-rim-32,top?rim:h-rim-32,32,32),cornerSeal,
                    new Rect(left?0:1,top?0:1,left?1:-1,top?1:-1));
            }
        }
    }
}
