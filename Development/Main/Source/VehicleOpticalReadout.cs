using UnityEngine;
using System;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // This is the optical channel. Exterior observation and infantry retain
        // their own presentation. The same chart, station and sight data feed all three.
        static Texture2D ocular;
        static Font readoutFont;
        static bool fontTried;
        static readonly Color32 lit=new(228,255,194,255),muted=new(175,206,151,255),
            darkGlass=new(6,10,7,213),alert=new(255,191,67,255),ruby=new(255,95,67,255);
        static Color32 OptInk=>OpticThermal?new Color32(235,255,212,255):lit;
        static readonly string[] headings=MakeHeadings();
        static string[] MakeHeadings()
        {
            var a=new string[360];
            for(int i=0;i<360;i++)a[i]=i.ToString("000");
            return a;
        }
        static string Az(float x)=>headings[(Mathf.RoundToInt(Mathf.Repeat(x,360))%360+360)%360];
        static float RingBearing(Station l)
        {
            var m=l.Input.Weapon<l.Mounts.Length?l.Mounts[l.Input.Weapon]:null;
            return m?.Turret?Heading(m.Turret.transform.forward):Heading(l.Unit.transform.forward);
        }
        static void BuildEye()
        {
            if(!fontTried)
            {
                fontTried=true;
                readoutFont=Font.CreateDynamicFontFromOSFont(new[]{"Consolas","Lucida Console","DejaVu Sans Mono","Courier New"},18);
            }
            if(ocular)return;
            // A quarter of a soft, multistep rubber guard, mirrored about
            // both axes. The center is transparent. No per-frame CPU noise.
            const int w=1024,h=576;
            var t=new Texture2D(w,h,TextureFormat.RGBA32,false)
                {name="VCS / observation head",filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,
                    hideFlags=HideFlags.HideAndDontSave};
            var px=new Color32[w*h];
            uint seed=127;
            for(int y=0;y<h/2;y++)for(int x=0;x<w/2;x++)
            {
                float dx=56f-x,dy=56f-y;
                float u=Mathf.Max(0,dx),v=Mathf.Max(0,dy);
                float r=43f-Mathf.Sqrt(u*u+v*v)-Mathf.Min(Mathf.Max(dx,dy),0);
                if(r>146)continue;
                seed=unchecked(seed*1664525u+1013904223u);
                float grain=((int)(seed>>24)-128)*.041f;
                float luma=8+grain;
                if(r<-1f)
                {
                    float lip=1f-Mathf.Min(1,Mathf.Abs(r+5.25f)*.38f);
                    luma+=(r<-10?9:0)+19*lip+Mathf.Max(0,1-Mathf.Abs(r+8.8f)*2)*25;
                }
                else if(r<1.6f)luma=0;
                else if(r<2.35f)luma=38;
                float shade=Mathf.Max(0,1-r/144);
                float a=r<=1.9f?255:Mathf.Min(255,155*shade*shade*shade+Mathf.Max(0,1-r/18f)*89);
                byte value=(byte)Mathf.Clamp(luma,0,85);
                var color=new Color32(value,(byte)(value+2),value,(byte)a);
                int y0=y*w,y1=(h-1-y)*w;
                px[y0+x]=px[y1+x]=px[y0+w-1-x]=px[y1+w-1-x]=color;
            }
            t.SetPixels32(px);t.Apply(false,true);ocular=t;
        }
        static void ReleaseEye()
        {
            if(ocular)UnityEngine.Object.Destroy(ocular);
            if(readoutFont)UnityEngine.Object.Destroy(readoutFont);
            ocular=null;readoutFont=null;fontTried=false;
        }
        static void OptText(float x,float y,float width,string s,Color ink,int size=15,
            TextAnchor align=TextAnchor.MiddleLeft)
        {
            FrameText(x,y,width,s,ink,size,align,true);
        }
        static void CenterOpt(float x,float y,float width,string s,Color ink,int size=15)
            =>OptText(x-width*.5f,y,width,s,ink,size,TextAnchor.MiddleCenter);
        static float TapeReach(float h)=>Mathf.Min(h*.16f,150);
        static void EdgeAxes(float w,float h,Transform gun)
        {
            float cy=h*.5f,left=w*.025f+2,right=w-left;
            var light=OptInk;
            int n=OpticMax switch{16=>6,12=>5,8=>4,_=>3};
            int zoom=(int)OpticZoom;
            float reach=TapeReach(h);
            // The ticks, text and highlighted readouts share a centreline.
            const float stem=22,badge=88;
            for(int i=0;i<n;i++)
            {
                int power=i<4?1<<i:i==4?12:16;
                float y=cy+reach-i*reach*2/(n-1);
                bool selected=zoom==power;
                if(selected)
                {
                    Tile(left+stem,y-15,badge,30,light);
                    CenterAt(left+stem+badge*.5f,y,badge,power+"x",Color.black,23);
                }
                else OptText(left+stem,y,54,power+"x",light,17);
                SightStroke(left,y-.8f,selected?stem:15,1.6f,light);
                if(i==0)continue;
                for(int j=1;j<=3;j++)SightStroke(left,y+j*reach*.5f/(n-1)-.5f,j==2?10:6,1,muted);
            }
            if(!gun)return;
            float el=Mathf.Asin(Mathf.Clamp(gun.forward.y,-1,1))*Mathf.Rad2Deg;
            for(int i=Mathf.CeilToInt(el-8);i<=Mathf.FloorToInt(el+8);i++)
            {
                float y=cy+(el-i)*reach/8;
                bool major=i%5==0;
                if(i<-90||i>90||Mathf.Abs(y-cy)<(major?29:17))continue;
                float tick=major?15:7;
                SightStroke(right-tick,y-.8f,tick,1.6f,light);
                if(major)OptText(right-stem-42,y,42,i.ToString(),light,17,TextAnchor.MiddleRight);
            }
            float x=right-stem-badge;
            Tile(x,cy-15,badge,30,light);
            CenterAt(x+15,cy,26,"EL",Color.black,16);
            CenterAt(x+56,cy,61,el.ToString("+0.0;-0.0;0.0"),Color.black,19);
            SightStroke(right-stem,cy-.8f,stem,1.6f,light);
        }
        static void OptCompass(float w,float y)
        {
            float cx=w*.5f,arc=Mathf.Clamp(w*.44f,300,738),px=arc/120;
            float yaw=Heading(VcsView.Camera.transform.forward);
            var col=OptInk;
            int k=Mathf.RoundToInt(yaw/5);
            for(int i=k-12;i<=k+12;i++)
            {
                float x=cx+Mathf.DeltaAngle(yaw,i*5)*px;
                float d=Mathf.Abs(x-cx);
                if(d<39||d>arc*.5f)continue;
                bool major=i%3==0;
                SightStroke(x-.65f,y+17,1.3f,major?10:5,col);
                if(major&&d>52)CenterOpt(x,y+3,48,Az(i*5),col,16);
            }
            Tile(cx-33,y-10,66,29,darkGlass);
            Corners(new Vector2(cx,y+4.5f),33,14,7,col,1.3f);
            CenterAt(cx,y+4.5f,64,Az(yaw),col,23);
            for(int n=0;n<5;n++)SightStroke(cx-4+n,y+23+n,9-n*2,1.2f,col);
            bool moreLeft=false,moreRight=false;
            for(int i=0;i<120;i++)
            {
                int priority=VcsBearing.Bin(i,out var azimuth);
                if(priority==0)continue;
                float a=Mathf.DeltaAngle(yaw,azimuth);
                if(a<-60){moreLeft=true;continue;}
                if(a>60){moreRight=true;continue;}
                var at=new Vector2(cx+a*px,y+33);
                float r=priority==1?3:5;
                Color ink=priority==2?alert:ruby;
                for(int j=0;j<=r;j++)Tile(at.x-j,at.y+j,1+2*j,1.2f,ink);
                if(priority>1)Tile(at.x-r,at.y+r+2,r*2+1,2,ink);
            }
            for(int s=-1;s<=1;s+=2)
            {
                if(s==-1?!moreLeft:!moreRight)continue;
                var edge=new Vector2(cx+s*(arc*.5f+6),y+20);
                BeamLine(edge,edge+new Vector2(-s*6,5),2,ruby);
                BeamLine(edge,edge+new Vector2(-s*6,-5),2,ruby);
            }
            if(VcsDatalink.ClosestThreat)
            {
                var delta=VcsDatalink.ThreatPosition-VcsView.Camera.transform.position;
                string msg=(VcsDatalink.EstimatedThreat?"MSL?  ":"MSL   ")+Az(Heading(delta))+"  "+Distance(delta.magnitude);
                Tile(cx-98,y+46,196,22,darkGlass);
                CenterAt(cx,y+57,194,msg,ruby,16);
            }
        }
        static Rect SightMap(float w,float h)
        {
            float side=overlayPointer?Mathf.Min(304,h*.38f):Mathf.Clamp(Mathf.Min(w*.148f,h*.247f),145,253);
            return new Rect(w*.027f+9,h-h*.049f-side-5,side,side);
        }
        static void OptHull(float w,Rect map,float gun)
        {
            // Both angles are relative to the eye, so free look preserves
            // the actual angle between the nose and the gun.
            var center=new Vector2(w*.5f,map.yMax-72);
            float view=Heading(VcsView.Camera.transform.forward);
            var nose=CompassAxis(Heading(mine.Unit.transform.forward)-view);
            var side=new Vector2(-nose.y,nose.x)*16;
            var front=center+nose*22;
            var back=center-nose*26;
            var point=center+nose*34;
            var bore=center+CompassAxis(gun-view)*51;
            void Line(Vector2 a,Vector2 b,Color tint)
            {
                BeamLine(a,b,3.8f,fieldDark);
                BeamLine(a,b,1.9f,tint);
            }
            Line(back-side,back+side,OptInk);
            for(int s=-1;s<=1;s+=2)
            {
                Line(back+side*s,front+side*s,OptInk);
                Line(front+side*s,point,OptInk);
            }
            Line(center,bore,alert);
        }
        const float StoreWidth=252;
        static void OptMobility(float w,Rect map)
        {
            float x=w-map.x-StoreWidth-168,y=map.yMax-4;
            var col=OptInk;
            float speed=Speed(mine);
            OptText(x,y-85,156,(speed<-.8f?"R":"")+Mathf.Abs(speed).ToString("00")+" KM/H",col,23);
            OptText(x,y-54,156,PowerLabel(),mine.ParkBrake?alert:col,18);
            InspectHull();
            string damage=hullPartsLost>0?"DMG  "+hullPartsLost+" LOST":hullPartCount>0?"HULL OK":"HULL  --";
            OptText(x,y-27,156,damage,hullPartsLost>0?alert:col,17);
            OptText(map.xMax+17,y-28,187,Fit(PlatformName(),17),col,17);
            OptText(map.xMax+17,y-4,164,Title(Seat),col,15);
        }
        static void OptStore(float w,Rect map,Station channel)
        {
            float right=w-map.x,y=map.yMax-4;
            int mount=channel.Input.Weapon;
            var m=channel.Selected;
            Color32 col=OptInk;
            bool laser=LaserStation(channel);
            bool gun=channel==mine&&mine.Weapons&&m?.Weapon;
            bool auto=channel.Input.AutoGun;
            string state=!gun?"OBS":(mount+1)+" / "+channel.Mounts.Length;
            Color32 status=!gun||auto?muted:col;
            bool hasReserve=gun&&SupplyCurrent&&mine.Reserve>0&&!laser;
            float left=right-StoreWidth;
            SightStroke(left,y-103,StoreWidth,1.2f,col);
            string store=m!=null?Fit(Armament(channel),23):"NO STORE";
            OptText(left,y-121,StoreWidth,store,col,store.Length>20?17:19);
            Tile(right-74,y-90,74,26,status);
            CenterAt(right-37,y-77,72,state,Color.black,17);
            string loaded=!gun?"--":laser?LaserState(mine):!SupplyCurrent?"--":mine.Loaded.ToString("00");
            OptText(left,y-77,172,loaded,col,laser?17:32);
            if(hasReserve)
            {
                float dx=loaded.Length>3?86:loaded.Length==3?68:52;
                OptText(left+dx,y-74,88,"/ "+mine.Reserve.ToString("00"),col,19);
            }
            string readiness=volleyActive?"RIPPLE "+VolleyLeft:mine.Order?.Salvo?.Running==true?"PROGRAM  "+mine.Order.Salvo.Remaining:
                !gun?"OBSERVE":auto?"AI GUNNER":Indicator(mine);
            float range=MountRange(m);
            bool cycling=ReloadProgress(channel,out float progress,out float seconds);
            if(cycling)
            {
                OptText(left,y-44,67,"RELOAD",alert,16);
                OptText(left+67,y-44,82,CycleLabel(seconds),col,16,TextAnchor.MiddleRight);
            }
            else if(readiness==loaded||readiness==state)
            {
                if(range>0)OptText(left,y-44,153,"MAX RANGE",muted,15);
            }
            else OptText(left,y-44,153,readiness,!gun||auto||mine.Signal==VehicleSignal.Ready?col:alert,16);
            OptText(right-98,y-44,98,range>0?Distance(range):"---",col,15,TextAnchor.MiddleRight);
            SightStroke(left,y-26,StoreWidth,cycling?3:1.2f,muted);
            if(cycling)Tile(left,y-26,StoreWidth*progress,3,alert);
            if(channel.Mounts.Length<=1)
            {
                string sensor=AirDesk?systems.RadarState:systems.Role;
                string detail=targets.Count>0?targets.Count+" SEL":DeskLabel;
                bool same=sensor==detail||sensor=="ARTILLERY"&&detail=="ARTY";
                OptText(left,y-5,StoreWidth,same?sensor:Fit(sensor,13)+"   "+detail,col,15);
            }
            else
            {
                int n=0;
                for(int i=0;i<channel.Mounts.Length&&n<2;i++)
                {
                    if(i==mount)continue;
                    OptText(left+n*128,y-5,124,(i+1)+" "+BackupName(channel.Mounts[i].Label),col,15);
                    n++;
                }
            }
        }
        static void OpticalReadout(float w,float h,Unit selected)
        {
            BuildEye();
            GUI.color=Color.white;
            GUI.DrawTexture(new Rect(0,0,w,h),ocular);
            var old=stencil.font;
            if(readoutFont)stencil.font=readoutFont;
            try
            {
                Color32 col=OptInk;
                var map=SightMap(w,h);
                // All instrument readings share the same seat for this frame.
                var channel=FeedSeat(mine);
                float bearing=RingBearing(channel);
                float left=map.x+15,y=h*.044f+11;
                bool thermal=OpticThermal&&VcsThermal.Available;
                string band=thermal?OpticWhite?"WHOT":"BHOT":"DAY";
                string family=OpticGeneration==3?"III":OpticGeneration==2?"II":"I";
                string title=AirDesk?"AD / EO":ArtilleryDesk?"IND / EO":systems.Role=="MBT"?"GNR / GPS":"GNR / EO";
                OptText(left,y,256,title+"  "+family,col,21);
                OptText(left,y+28,260,band+"   "+(int)OpticZoom+"x"+(thermal?"   G"+OpticGain.ToString("0.0"):""),col,20);
                if(!overlayPointer)
                {
                    OptCompass(w,y);
                    EdgeAxes(w,h,channel.Selected?.Muzzle);
                }
                SightMarks(w,h);
                TrackGate(w,h);
                FieldChart(map);
                OptHull(w,map,bearing);
                if(!overlayPointer)
                {
                    OptMobility(w,map);
                    OptStore(w,map,channel);
                }
                else DrawKeys(w,h);
                float now=Time.unscaledTime;
                if(hintView!=1||now-lastSeat<.20f){hintView=1;hintUntil=now+5;}
                float free=w-2*Mathf.Max(map.xMax+209,map.x+StoreWidth+178);
                if(!overlayPointer&&free>=230)
                {
                    string text=null;
                    if(now<Vcs.Until&&!string.IsNullOrEmpty(Vcs.Notice))text=Vcs.Notice;
                    else if(!VcsInterface.LiveControls&&VcsInterface.Tips&&now<hintUntil)
                    {
                        if(!ManualStation||!FireDesk(mine))text=VcsPad.Last?"LS IR   B EXIT":"N IR   WHEEL ZOOM   RMB EXIT";
                        else if(mine.Input.AutoGun)text=VcsPad.Last?"LB LOCK   LS IR   B EXIT":"E LOCK   G MANUAL   N IR";
                        else if(VcsPad.Last)text="LB LOCK   RT FIRE   LS IR   B EXIT";
                        else if(mine.Order!=null)text="E LOCK/DROP   HOME CENTER   X CLEAR";
                        else if(selected)text="E LOCK   N IR   LMB FIRE";
                        else
                        {
                            text="E LOCK  "+(CanMarkPoint?"R POINT  ":"")+(CurrentMount?.Weapon is Gun?"V ZERO":"LMB FIRE")+"  N IR";
                            if(mine.Mounts.Length>1&&!LaserStation(mine))text+="  "+VcsSettings.SeatLabel+" WPN";
                            if(text.Length*8>free)text=text.Replace("  "," ");
                        }
                    }
                    if(!string.IsNullOrEmpty(text))
                        CenterOpt(w*.5f,map.yMax-4,free,Fit(text,Mathf.FloorToInt(free/8f)),col,13);
                }
            }
            finally{stencil.font=old;}
        }
    }
}
