using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsLauncher
    {
        internal static string Channel(Squad team,out Vector3 track,out float progress,out bool valid,out bool locked,out Unit unit)
        {
            track=default;progress=0;valid=locked=false;unit=null;
            if(!team||(uint)VcsLink.Index>=team.Members.Length||
                !sights.TryGetValue(team.Members[VcsLink.Index],out var sight))return "STBY";
            var phase=Visible(sight);
            unit=Reported(team,sight,out var known);
            if(unit)
            {
                valid=true;track=known.ToLocalPosition();progress=Mathf.Clamp01(sight.Progress);
                locked=phase==Phase.Locked;
            }
            else if(phase==Phase.Acquire||phase==Phase.Locked)phase=Phase.Scan;
            return phase switch{
                Phase.None or Phase.Aim=>"STBY",Phase.Scan=>"SEARCH",Phase.Acquire=>"ACQ",
                Phase.Locked=>"LOCK",Phase.Unsafe=>"INHIBIT  FRIENDLY",Phase.Obstructed=>"MASKED",
                Phase.Fired=>"AWAY",Phase.Out=>"RANGE",_=>labels[(int)phase]};
        }
    }

    internal static partial class VcsThermal
    {
        static readonly string[] cap={"+","–","POL","+","–","FLT"};
        static readonly string[] legend={"FOV","FOV","W / B","GAIN","GAIN","LINES"};
        static readonly string[] keys={"WHEEL UP","WHEEL DN","P","+","−","\\"};
        static readonly Color phosphor=new Color32(228,245,233,251);
        static readonly Color white=new Color32(251,255,247,254);
        static readonly Color amber=new Color32(255,182,76,255);
        static readonly Color unlit=new Color32(205,204,194,255);
        static readonly Color dim=new Color32(179,180,167,255);
        static readonly Color shadow=new Color32(0,7,5,205);
        static Texture2D seal;
        static GUIStyle lettering;
        static float WidthScale=>Mathf.Min(Screen.width/1600f,Screen.height/1000f);
        static Vector2 ScreenPoint(float x,float y)=>new Vector2(Screen.width*.5f+x*WidthScale,Screen.height*(.5f+y*.001f));
        static int Hover()
        {
            Vector2 mouse=Input.mousePosition;mouse.y=Screen.height-mouse.y;
            for(int i=0;i<6;i++)
            {
                Vector2 c=ScreenPoint(i<3?-701:701,168*(i%3-1));
                if(Mathf.Abs(mouse.x-c.x)<=45*WidthScale&&Mathf.Abs(mouse.y-c.y)<=Screen.height*.045f)return i;
            }
            return -1;
        }
        static void Bake()
        {
            if(seal)return;
            using var stream=typeof(VcsThermal).Assembly.GetManifestResourceStream("VCS.Eyecup");
            using var buffer=new MemoryStream();
            stream.CopyTo(buffer);
            seal=new Texture2D(2,2,TextureFormat.RGBA32,false)
                {name="VCS / AT-145 eye seal",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                    hideFlags=HideFlags.HideAndDontSave};
            ImageConversion.LoadImage(seal,buffer.ToArray(),true);
        }
        static void Strip(float x,float y,float width,float height,Color color)
        {
            if(width<=0||height<=0)return;
            GUI.color=color;
            GUI.DrawTexture(new Rect(Mathf.Round(x),Mathf.Round(y),
                Mathf.Max(1f,Mathf.Round(width)),Mathf.Max(1f,Mathf.Round(height))),Texture2D.whiteTexture);
        }
        static void Line(float x,float y,float w,float h)
        {
            Strip(x-1,y-1,w+2,h+2,new Color(0,0,0,.4f));
            Strip(x,y,w,h,phosphor);
        }
        static void Label(float x,float y,string value,float points,Color color,bool raised=false,bool bold=true)
        {
            if(lettering==null)lettering=new GUIStyle(GUI.skin.label)
                {alignment=TextAnchor.MiddleCenter,padding=new RectOffset(),wordWrap=false,richText=false};
            float size=Mathf.Max(10,Mathf.Round(points*WidthScale));
            lettering.fontSize=(int)size;lettering.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            var bounds=new Rect(Mathf.Round(x-13*size),Mathf.Round(y-size)+1,26*size,2*size);
            GUI.color=Color.white;
            lettering.normal.textColor=shadow;GUI.Label(bounds,value,lettering);
            bounds.y-=1;
            if(raised)bounds.y-=1;
            lettering.normal.textColor=color;GUI.Label(bounds,value,lettering);
        }
        static void Keys()
        {
            float s=WidthScale;
            int hot=Pointer?Hover():-1;
            for(int i=0;i<6;i++)
            {
                Vector2 c=ScreenPoint(i<3?-701:701,168*(i%3-1));
                bool push=i==held&&Time.unscaledTime<glowUntil;
                if(push)Strip(c.x-29*s,c.y-28*s,58*s,56*s,new Color(0,0,0,.22f));
                Label(c.x,c.y+(push?0:-3*s),cap[i],i%3==2?20:34,push?amber:i==hot?white:unlit,!push);
                Label(c.x,c.y-65*s,Pointer?keys[i]:legend[i],14,Pointer?phosphor:dim);
            }
            if(Pointer)
            {
                var mouse=Input.mousePosition;
                float px=mouse.x,py=Screen.height-mouse.y;
                Line(px-5,py,11,1);Line(px,py-5,1,11);
            }
        }
        static void Gate(float x,float y,float radius,float size,bool locked)
        {
            float w=locked?2*size:size,arm=Mathf.Max(8*size,radius*.38f);
            for(int i=0;i<4;i++)
            {
                float a=i<2?x-radius:x+radius,b=i%2==0?y-radius:y+radius;
                Line(i<2?a:a-arm+w,b,arm,w);
                Line(a,i%2==0?b:b-arm+w,w,arm);
            }
        }
        internal static void Draw(Squad s)
        {
            var camera=VcsView.Camera;
            if(!camera)return;
            Bake();
            float cx=Screen.width*.5f,cy=Screen.height*.5f,u=WidthScale,v=Screen.height*.001f;
            float w=u*1600f;
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(cx-w*.5f,0,w,Screen.height),seal,ScaleMode.StretchToFill,true);
            float margin=cx-w*.5f;
            if(margin>.01f)
            {
                Strip(0,0,margin+1,Screen.height,Color.black);
                Strip(cx+w*.5f-1,0,margin+1,Screen.height,Color.black);
            }
            Keys();
            string phase=VcsLauncher.Channel(s,out var known,out var progress,out var valid,out var ready,out var lockedUnit);
            VcsDatalink.DrawEyecup(s,lockedUnit);
            bool day=unavailable||Frames==0;
            void Print(float x,float y,string text,float pt,bool solid=true)
            {
                var p=ScreenPoint(x,y);
                Label(p.x,p.y,text,pt,solid?white:phosphor,false,solid);
            }
            // Stencil on the upper stop, pilot light in the optic, not in the world.
            Label(cx,cy-463*v,"A T   1 4 5       /       C L U",15,dim);
            Label(cx,cy+462*v,Pointer?"ALT    /    RELEASE TO AIM":"ALT    •    CONTROLS",14,Pointer?phosphor:dim);
            Print(-481,-354,day?"DAY":White?"WHT HOT":"BLK HOT",20);
            Print(-320,-354,(Zoom==2?"WFOV":Zoom==4?"MFOV":"NFOV")+"   "+Zoom+"×",19);
            Print(336,-354,"G  "+Gain.ToString("0.00"),19);
            Print(495,-354,day?"VIS":lines?"IR   1":"IR   2",20);
            // Field-index strokes and a clean, open sight center.
            float thick=Mathf.Max(1,1.66f*u);
            for(int i=-1;i<=1;i+=2)
            {
                Line(cx+(i<0?-93:13)*u,cy,80*u,thick);
                Line(cx,cy+(i<0?-75:13)*u,thick,62*u);
                for(int k=1;k<=3;k++)
                {
                    float tick=(k==2?7:4)*u;
                    Line(cx+i*25*k*u,cy-tick,1.2f*u,2*tick);
                    Line(cx-tick,cy+i*21*k*u,2*tick,1.2f*u);
                }
                Line(cx+(i<0?-548:460)*u,cy,88*u,thick);
                Line(cx+i*460*u,cy-8*u,1.3f*u,16*u);
                Line(cx+i*540*u,cy-11*u,1.3f*u,22*u);
            }
            Line(cx-u,cy-u,2*u+1,2*u+1);
            string range=null;
            if(valid)
            {
                var q=camera.WorldToScreenPoint(known);
                float y=Screen.height-q.y;
                if(q.z>0&&Mathf.Abs(q.x-cx)<505*u&&Mathf.Abs(y-cy)<270*v)
                {
                    float meters=(known-camera.transform.position).magnitude;
                    range="TRK  "+meters.ToString("0000")+"  M";
                    float projected=cy*1.94f/(Mathf.Max(15,meters)*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f));
                    float r=Mathf.Clamp(projected,28*u,84*u)+(1-progress)*31*u;
                    Gate(q.x,y,r,u,ready);
                }
            }
            Print(0,-347,phase,22);
            if(valid)Print(0,-298,VcsDatalink.Identifier(lockedUnit),17);
            if(progress>0)
            {
                Line(cx-62*u,cy-325*v,124*u*progress,2*u);
            }
            int az=Mathf.RoundToInt(Mathf.Repeat(camera.transform.eulerAngles.y,360))%360;
            float tilt=-Mathf.DeltaAngle(0,camera.transform.eulerAngles.x);
            Print(-489,346,"AZ   "+az.ToString("000")+"°",18);
            Print(-313,346,"EL   "+tilt.ToString("+00.0;-00.0;00.0")+"°",18);
            if(range==null)
            {
                VcsKit.ReadLens();
                range="RNG  "+(VcsKit.Measured?VcsKit.Range.ToString("0000"):"----")+"  M";
            }
            Print(0,345,range,22);
            int total=Mathf.Max(0,VcsLink.Ammo)+Mathf.Max(0,VcsLink.Reserve);
            Print(315,346,ready?"RDY":VcsDirectLoad.Ready?"SAFE":"LOAD",19);
            Print(494,346,"MSL   "+total.ToString("00"),19);
            GUI.color=Color.white;
        }
    }
}
