using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // A single, reusable cut-corner glass silhouette. The map and
        // magazine face inwards, toward the unpainted part of the view.
        static Texture2D fascia,reflection,smallArc,largeArc,leadRing,boreRing;
        static readonly Color32 ice=new(233,249,249,255),subtle=new(187,212,220,255),
            aqua=new(100,246,217,255),dimLine=new(127,187,195,82),keyDim=new(154,179,187,240);
        // Bake one coverage mask per fixed optical mark. Supersample its
        // inside and outside edges, including the breaks on the cardinal axes.
        static void CircleGlyph(ref Texture2D image,Vector2 centre,int radius,Color colour,bool segmented)
        {
            int side=2*radius+8;
            if(!image)
            {
                int n=side*2;
                image=new Texture2D(n,n,TextureFormat.RGBA32,true)
                    {name="VCS / optical ring",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
                var data=SymmetricPixels.Bake(n,(x,y)=>
                {
                    float dx=Mathf.Abs((x+.5f)*.5f-side*.5f),dy=Mathf.Abs((y+.5f)*.5f-side*.5f);
                    float d=Mathf.Abs(Mathf.Sqrt(dx*dx+dy*dy)-radius);
                    float gap=segmented?radius*.259f-Mathf.Min(dx,dy):0;
                    float edge=Mathf.Max(d,segmented?gap+.69f:0f);
                    float alpha=Mathf.Clamp01((2.02f-edge)*1.7f);
                    float coverage=Mathf.Clamp01((1.08f-edge)*1.7f);
                    var ink=Color.Lerp(new Color(.014f,.042f,.053f,1),colour,coverage);
                    ink.a=alpha;
                    return ink;
                });
                image.SetPixels32(data);image.Apply(true,true);
            }
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(centre.x-side*.5f,centre.y-side*.5f,side,side),image);
        }
        static void BuildVisor()
        {
            if(fascia&&reflection)return;
            Texture2D Sheet(int width,int height,string title)
            {
                return new Texture2D(width,height,TextureFormat.RGBA32,false)
                    {name=title,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.HideAndDontSave};
            }
            if(!fascia)
            {
                const int width=384,height=216;
                fascia=Sheet(width,height,"VCS instrument face");
                var pixels=new Color32[width*height];
                for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                {
                    float t=y/(height-1f),u=x/(width-1f);
                    float cut=Mathf.Clamp01((width-1-x+(height-y)*.96f-22)*.9f);
                    float ledge=Mathf.Clamp01((1.02f-t-u*.21f)*95);
                    var rgb=Color.Lerp(new Color32(4,17,25,218),new Color32(20,46,57,230),
                        .78f*t*t+.10f*(1-u)+.16f*(1-ledge));
                    rgb.a*=cut;
                    pixels[x+y*width]=rgb;
                }
                fascia.SetPixels32(pixels);fascia.Apply(false,true);
            }
            if(!reflection)
            {
                reflection=Sheet(256,1,"VCS feather");
                for(int x=0;x<256;x++)
                    reflection.SetPixel(x,0,new Color(1,1,1,Mathf.SmoothStep(1,0,x/255f)));
                reflection.Apply(false,true);
            }
        }
        static void FadeBar(float x,float y,float w,float h,Color c,bool right=false)
        {
            GUI.color=c;
            GUI.DrawTextureWithTexCoords(new Rect(x,y,w,h),reflection,right?new Rect(1,0,-1,1):new Rect(0,0,1,1));
        }
        static void Glass(float x,float y,float w,float h,bool right=false)
        {
            GUI.color=Color.white;
            GUI.DrawTextureWithTexCoords(new Rect(x,y,w,h),fascia,right?new Rect(1,0,-1,1):new Rect(0,0,1,1));
            float notch=w*.06f;
            Tile(right?x+notch:x,y,w-notch,1,fieldRule);
            Tile(right?x+w-34:x,y,34,2,aqua);
            Tile(x,y+h-1,w,1,dimLine);
        }
        static void SmallKey(float x,float y,float w,string key,string text,float gap=68f)
        {
            Tile(x,y,w,17,new Color32(122,196,200,46));
            Tile(x,y+16,w,1,fieldRule);
            CenterAt(x+w*.5f,y+8,w,key,aqua,11);
            TypeAt(x+w+6,y+8,gap,text,ice,12,TextAnchor.MiddleLeft,true);
        }
        static Texture2D textFeather;
        static void BuildUnderlay()
        {
            if(textFeather)return;
            const int w=128,h=64;
            var data=new Color32[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                float dx=Mathf.Abs((x+.5f)*2/w-1);
                float dy=Mathf.Abs((y+.5f)*2/h-1);
                float coverage=VcsInterface.FilmAlpha(dx,dy);
                data[x+y*w]=new Color32(255,255,255,(byte)(coverage*255));
            }
            textFeather=FaceDetail("display feather",w,h,data);
        }
        static void UnderText(float x,float y,float width,float height,float strength=.60f)
        {
            GUI.color=VcsInterface.Backing(strength+.03f);
            float dx=Mathf.Max(11,width*.14f),dy=Mathf.Max(9,height*.21f);
            GUI.DrawTexture(new Rect(x-dx,y-dy,width+dx*2,height+dy*2),textFeather);
        }
        static readonly GUIContent legendMeasure=new();
        static float LegendWidth(string text,int size)
        {
            legendMeasure.text=text;
            stencil.fontSize=size;
            stencil.fontStyle=FontStyle.Bold;
            return Mathf.Ceil(stencil.CalcSize(legendMeasure).x)+2;
        }
        static int hintView;
        static float hintUntil;
        static void HintLine(float w,float h)
        {
            int view=OpticActive?1:TargetActive?2:ExteriorActive?3:4;
            if(overlayPointer||hintView!=view||Time.unscaledTime-lastSeat<.20f)
            {
                hintView=view;hintUntil=Time.unscaledTime+5;
            }
            if(overlayPointer||VcsInterface.LiveControls)return;
            if(TargetActive)
            {
                float middle=w*.5f;
                Tile(middle-120,h-ledge-29,240,26,fieldBack);
                CenterAt(middle,h-ledge-16,236,"OBSERVE ONLY     /     L   RETURN",deckOrange,12);
                return;
            }
            if(!VcsInterface.Tips||Time.unscaledTime>=hintUntil)return;
            bool driver=mine.Role==VehicleSeat.Driver;
            float y=h-ledge-23;
            float width=OpticActive?436:driver?253:392;
            if(w<width+830)return;
            float x=(w-width)*.5f;
            var shade=new Color32(4,16,24,179);
            FadeBar(x-36,y-4,36,25,shade,true);
            Tile(x,y-4,width,25,shade);
            FadeBar(x+width,y-4,36,25,shade);
            if(ChaseLook&&mine.Weapons)
            {
                string controls=VcsPad.Last?"HOLD RT   SLEW      LT   OPTIC      RS   CAB":
                    SeatDrag?"LMB   SLEW    N   IR    WHEEL   ZOOM    "+VcsSettings.SeatLabel+"   STORE":
                    mine.Input.AutoGun?"AUTO    /    LMB   TAKE OVER      RMB   OPTIC":
                    TurretActive?"LMB   SLEW     RMB   OPTIC     N   NVG     C   CHASE":"LMB   SLEW     RMB   OPTIC     C   RETURN";
                CenterAt(w*.5f,y+8,width,controls,ice,12);
                return;
            }
            if(VcsPad.Last)
            {
                CenterAt(w*.5f,y+8,width,OpticActive?"LB   LOCK       RT   FIRE       LS   IR       B   BACK":"RS   VIEW       X   PANEL       Y   SEAT",ice,12);
                return;
            }
            if(OpticActive)
            {
                SmallKey(x,y,48,"WHEEL","ZOOM");
                SmallKey(x+107,y,18,"N","DAY / IR");
                if(mine.Order!=null)
                {
                    if(sightBrowsing)SmallKey(x+199,y,39,"HOME","TRACK");
                    else SmallKey(x+199,y,18,"X","CLEAR");
                }
                else if(CurrentMount?.Weapon is Gun)SmallKey(x+199,y,18,"V","ZERO");
                else SmallKey(x+199,y,18,"F","FCS");
                SmallKey(x+(sightBrowsing?300:281),y,18,"E",mine.Order!=null&&!sightBrowsing?"UNLOCK":"LOCK");
                SmallKey(x+359,y,36,"LMB","FIRE");
            }
            else
            {
                SmallKey(x,y,32,"ALT","CONTROLS",82);
                SmallKey(x+118,y,16,"F","PANEL");
                if(!driver)SmallKey(x+193,y,35,"RMB","OPTIC");
                SmallKey(x+width-45,y,16,"C",ExteriorActive?"IN":"EXT",29);
            }
        }
    }
}

