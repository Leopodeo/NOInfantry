using UnityEngine;
namespace NOInfantry.Squads
{
    // Original fictional textile art, generated in-memory. Fine weave is shared by every faction palette.
    internal static class UniformFinish
    {
        private static Texture2D normal;
        internal static bool Fabric(int tile)=>tile==0||tile==1||tile==6||tile==9||tile==10||tile==12||tile==13||tile==14||tile==16||tile==17;
        private static float Noise(int x,int y,int seed) {unchecked{uint h=(uint)(x*73856093^y*19349663^seed*83492791);h^=h>>16;h*=0x7feb352du;h^=h>>15;return (h&255)/255f;}}
        private static float SmoothNoise(int x,int y,int cell,int seed)
        {
            int ix=Mathf.FloorToInt(x/(float)cell),iy=Mathf.FloorToInt(y/(float)cell);
            float u=Mathf.SmoothStep(0,1,x/(float)cell-ix),v=Mathf.SmoothStep(0,1,y/(float)cell-iy);
            return Mathf.Lerp(Mathf.Lerp(Noise(ix,iy,seed),Noise(ix+1,iy,seed),u),Mathf.Lerp(Noise(ix,iy+1,seed),Noise(ix+1,iy+1,seed),u),v);
        }
        internal static Color32 Cloth(Color32 source,int x,int y,int w,int h,InfantryFactionLook faction,bool special)
        {
            // Four tones in a layered studio-authored digital fabric pattern. Preserve the source garment's shading.
            int u=x*384*4/w,v=y*384*6/h;float coarse=SmoothNoise(u,v,13,20)+.60f*SmoothNoise(u+v/3,v,6,41)+.25f*Noise(u/2,v/2,73);
            int tone=coarse<.49f?0:coarse<.85f?1:coarse<1.15f?2:3;
            Color color;
            if(faction==InfantryFactionLook.BDF) {
                if(special)color=tone==0?new Color(.12f,.15f,.19f):tone==1?new Color(.19f,.23f,.27f):tone==2?new Color(.25f,.29f,.33f):new Color(.30f,.34f,.37f);
                else color=tone==0?new Color(.13f,.17f,.13f):tone==1?new Color(.19f,.24f,.18f):tone==2?new Color(.26f,.31f,.23f):new Color(.33f,.36f,.28f);
            } else {
                if(special)color=tone==0?new Color(.15f,.12f,.10f):tone==1?new Color(.22f,.175f,.13f):tone==2?new Color(.30f,.235f,.18f):new Color(.36f,.29f,.23f);
                else color=tone==0?new Color(.30f,.245f,.18f):tone==1?new Color(.40f,.33f,.24f):tone==2?new Color(.49f,.42f,.30f):new Color(.56f,.48f,.36f);
            }
            float thread=.94f+.095f*Noise(u,v,11)+((u+v)%4<2?.011f:-.011f);
            float sourceL=(source.r*.25f+source.g*.6f+source.b*.15f)/255f;
            float shading=Mathf.Lerp(.92f,1.08f,Mathf.InverseLerp(.25f,.65f,sourceL));
            color*=thread*shading*(special?.82f:.90f);color.a=source.a/255f;return color;
        }
        internal static Color32 Detail(Color32 source,int x,int y,int tile)
        {
            if(!Fabric(tile))return source;
            float thread=.93f+Noise(x,y,61)*.13f+((x+2*y)%4==0?.022f:-.009f);
            if(tile==6||tile==16||tile==17){thread*=.96f+.07f*Noise(x/3,y/2,104);if(y%12==1&&x%8<5)thread*=1.08f;}
            Color c=(Color)source;c*=thread;c.a=source.a/255f;return c;
        }
        static byte Channel(float c)=>(byte)(c>255?255:c<0?0:c);
        internal static Color32 Weave(Color32 pixel,int x,int y,bool hard)
        {
            float grain=EquipmentFinish.Noise(x,y,82);
            float bleach=EquipmentFinish.Noise(x>>3,y>>3,143);
            float rib=hard?0:((x+2*y)%6<2?.024f:-.012f);
            float tone=hard?.955f+grain*.08f:.98f+grain*.13f+bleach*.045f+rib;
            pixel.r=Channel(pixel.r*tone);pixel.g=Channel(pixel.g*tone);pixel.b=Channel(pixel.b*tone);
            return pixel;
        }
        // Apply the same finish over fresh and baked art. Work in the existing
        // mutable colour buffer before Apply strips CPU access, keeping badges
        // and original atlas alpha untouched. No new texture per soldier.
        internal static void Layer(Texture2D image,InfantryFactionLook look,bool special)
        {
            if(!image||!image.isReadable||image.format!=TextureFormat.RGBA32)return;
            var data=image.GetPixelData<Color32>(0);
            int w=image.width,h=image.height;
            for(int tile=0;tile<24;tile++)
            {
                bool shell=tile==8;
                bool web=tile==6||tile==16||tile==17;
                bool lining=tile==11||tile==15||tile==19;
                if(!shell&&!Fabric(tile)&&!lining)continue;
                bool sand=look==InfantryFactionLook.PALA;
                float lift=tile==19?9f:tile==15?6f:tile==11?4f:0;
                int left=(tile%4)*w/4,top=(tile/4)*h/6;
                for(int y=top;y<top+h/6;y++)for(int x=left;x<left+w/4;x++)
                {
                    int i=y*w+x;
                    var c=Weave(data[i],x,y,shell||lining);
                    if(lining)
                    {
                        // Keep the tonal separation between black fittings,
                        // rubber and knitted underlayers in a shadowed cabin.
                        c.r=Channel(c.r+lift);c.g=Channel(c.g+lift);c.b=Channel(c.b+lift);
                    }
                    else if((tile==13||tile==1||web)&&!special)
                    {
                        float fleece=EquipmentFinish.Noise(x/7,y/4,52)*.048f;
                        if(sand)
                        {
                            c.r=Channel(c.r*(1.06f+fleece)+9);
                            c.g=Channel(c.g*(.93f+fleece)+5);
                            c.b=Channel(c.b*(1.13f+fleece)+7);
                        }
                        else
                        {
                            c.r=Channel(c.r*(1.07f+fleece)+5);
                            c.g=Channel(c.g*(.99f+fleece)+5);
                            c.b=Channel(c.b*(1.08f+fleece)+7);
                        }
                    }
                    if(web)
                    {
                        // Cross-stitched rows on straps and webbing.
                        int stitch=(y-top)%32;
                        float wear=stitch==4&&x%11<8?1.18f:stitch==5?.84f:stitch%4==0?.956f:1.014f;
                        c.r=Channel(c.r*wear);c.g=Channel(c.g*wear);c.b=Channel(c.b*wear);
                    }
                    data[i]=c;
                }
            }
        }
        internal static void Response(Texture2D image)
        {
            if(!image||!image.isReadable||image.format!=TextureFormat.RGBA32)return;
            var data=image.GetPixelData<Color32>(0);
            int w=image.width,h=image.height;
            for(int tile=0;tile<24;tile++)
            {
                bool metal=tile==4||tile==18||tile==23;
                bool optic=tile==5||tile==22;
                float smooth=optic?203:metal?123:tile==2?49:tile==15||tile==19?60:Fabric(tile)?20:33;
                int left=(tile%4)*w/4,top=(tile/4)*h/6;
                for(int y=top;y<top+h/6;y++)for(int x=left;x<left+w/4;x++)
                {
                    float grain=EquipmentFinish.Noise(x,y,32);
                    data[y*w+x]=new Color32(metal?(byte)108:(byte)0,255,0,Channel(smooth*(1+.14f*grain)));
                }
            }
        }
        internal static Texture2D FabricNormal()
        {
            if(normal)return normal;
            const int w=1536,h=2304;
            normal=VisualBakeCache0910.ReadTexture("fabric-normal",w,h,true);
            if(normal){normal.name="NOInfantry woven fabric normal";normal.filterMode=FilterMode.Trilinear;normal.wrapMode=TextureWrapMode.Clamp;normal.anisoLevel=4;normal.Apply(true,true);return normal;}
            var data=new Color32[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                int tile=(y*6/h)*4+x*4/w;
                float dx=0,dy=0;
                if(Fabric(tile)) {
                    // Woven threads, muted directional twill and finely varying fiber depth.
                    dx=(Noise(x,y,41)-.5f)*.15f+(Noise(x/3,y/2,83)-.5f)*.045f;
                    dy=(Noise(x,y,71)-.5f)*.13f+(Noise(x/2,y/3,92)-.5f)*.045f;
                }
                data[y*w+x]=new Color32((byte)Mathf.RoundToInt((dx*.5f+.5f)*255),(byte)Mathf.RoundToInt((dy*.5f+.5f)*255),(byte)Mathf.RoundToInt((Mathf.Sqrt(1-dx*dx-dy*dy)*.5f+.5f)*255),255);
            }
            VisualBakeCache0910.ExportTexture("fabric-normal",w,h,true,data);normal=new Texture2D(w,h,TextureFormat.RGBA32,true,true){name="NOInfantry woven fabric normal",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,anisoLevel=4};normal.SetPixels32(data);normal.Apply(true,true);return normal;
        }
    }
}
