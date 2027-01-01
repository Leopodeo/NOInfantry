using System;
using System.Collections.Generic;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Unit symbols only. The aircraft HUD stays under the game's control.
    // Source candidates from this squad's faction, even in spectator mode.
    internal static partial class VcsDatalink
    {
        const int Capacity = 160;
        const float FocusRadius = 21f;

        internal struct Track
        {
            internal Unit Unit;
            internal Squad Infantry;
            internal bool Friendly,LastKnown;
            internal float FirstSeen;
        }
        struct Symbol
        {
            internal Track Source;
            internal bool Minimal,Missile,Threat,Closing,Selected;
            internal Vector2 Point;
            internal float Size, Alpha, Priority;
            internal uint Id;
            internal bool Friendly;
        }
        sealed class PriorityOrder : IComparer<Symbol>
        {
            public int Compare(Symbol a,Symbol b)
            {
                var result=a.Priority.CompareTo(b.Priority);
                return result!=0 ? result : a.Id.CompareTo(b.Id);
            }
        }
        static readonly PriorityOrder order=new PriorityOrder();
        static readonly List<Symbol> symbols=new List<Symbol>(64);
        internal static int ReportCount{get;private set;}
        static readonly Rect[] taken=new Rect[Capacity];
        // Dense formations use the same priority order and exact rectangle test.
        // Cell size exceeds the largest icon, so only adjacent cells can overlap.
        // A one-cell border lets the edge rows use the same query as the centre.
        const int Columns=32,Rows=20,Stride=Columns+2;
        static readonly int[] first=new int[Stride*(Rows+2)],next=new int[Capacity];
        static bool Occupied(Rect bounds,float cell)
        {
            if(cell<=0)
            {
                for(int i=0;i<count;i++)if(bounds.Overlaps(taken[i]))return true;
                return false;
            }
            int x=Mathf.Clamp((int)(bounds.x/cell),0,Columns-1);
            int y=Mathf.Clamp((int)(bounds.y/cell),0,Rows-1);
            int slot=(y+1)*Stride+x+1;
            for(int row=slot-Stride;row<=slot+Stride;row+=Stride)
                for(int col=row-1;col<=row+1;col++)
                    for(int i=first[col];i!=0;i=next[i-1])
                        if(bounds.Overlaps(taken[i-1]))return true;
            next[count]=first[slot];
            first[slot]=count+1;
            return false;
        }
        static Squad observer;
        static Unit owner;
        static FactionHQ faction;
        static int count,shownFrame=-1;
        static Track focus,hover;
        // Open fallback symbols for hardware without async readback, unregistered
        // definitions and the first few frames while the native artwork arrives.
        static readonly Texture2D[] contactMarks=new Texture2D[5];
        static Color32 ContactPixel(bool air,bool friendly,int i,int j,int n)
        {
            float x=Mathf.Abs((i+.5f)/n-.5f),y=(j+.5f)/n-.5f;
            float edge=air
                ?friendly?Mathf.Abs(Mathf.Max(Mathf.Sqrt(x*x+(y+.035f)*(y+.035f))-.32f,-y-.18f))
                         :Mathf.Abs(Mathf.Max(-y-.203f,x*.8660254f+y*.5f-.167f))
                :friendly?Mathf.Abs(Mathf.Max(x-.306f,Mathf.Abs(y)-.24f))
                         :Mathf.Abs(x+Mathf.Abs(y)-.376f)*.7071068f;
            float a=1-Mathf.SmoothStep(0,1,(edge-.023f)/.013f);
            return new Color32(255,255,255,(byte)(a*255));
        }
        static Texture2D ContactMark(bool air,bool friendly,bool missile)
        {
            int k=missile?4:(air?2:0)+(friendly?1:0);
            if(contactMarks[k])return contactMarks[k];
            const int n=96;
            var data=new Color32[n*n];
            for(int j=0;j<n;j++)for(int i=0;i<n;i++)
            {
                if(!missile){data[j*n+i]=ContactPixel(air,friendly,i,j,n);continue;}
                // Double chevron, visibly distinct from a single aircraft triangle.
                float x=Mathf.Abs((i+.5f)/n-.5f),y=(j+.5f)/n-.5f;
                float edge=Mathf.Max(x-.30f,Mathf.Abs(Mathf.Abs(y+x*.84f-.11f)-.15f)*.766f);
                float a=1-Mathf.SmoothStep(0,1,(edge-.034f)/.013f);
                data[j*n+i]=new Color32(255,255,255,(byte)(a*255));
            }
            // Bake the one-pixel shadow into the open contact artwork once.
            // Draw the brightest strokes at full coverage even where the
            // shadow sits behind them. Transparent texels stay white so
            // small trilinear mip levels keep a legible coloured outline.
            int shift=5*n;
            for(int i=0;i<data.Length-shift;i++)
            {
                float shade=data[i+shift].a*(.88f/255);
                if(shade<.005f)continue;
                float fg=data[i].a/255f;
                float cover=fg+shade*(1-fg);
                byte rgb=(byte)Mathf.Lerp(18,255,fg/cover);
                data[i]=new Color32(rgb,rgb,rgb,(byte)Mathf.RoundToInt(255*cover));
            }
            var tex=new Texture2D(n,n,TextureFormat.RGBA32,true){
                name="VCS / open contact "+k,hideFlags=HideFlags.DontSave,
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
            tex.SetPixels32(data);tex.Apply(true,true);return contactMarks[k]=tex;
        }
        internal static int Count=>Time.frameCount-shownFrame<=1 ? count : 0;
        static float Scale=>Mathf.Max(.65f,VcsDismount.Scale);

        static void ResetObserver()
        {
            symbols.Clear();ReportCount=0;
            focus=hover=default;
            faction=null;
            observer=null;owner=null;labelled=null;label=null;labelledId=0;
            count=0;
            shownFrame=-1;
            VcsBearing.ResetTracks();
        }

        internal static void Clear()
        {
            ResetObserver();
            ClearPicture();
            FieldInset.Clear();
            VcsBearing.Clear();
            VcsVehicle.ClearPlotIcons();
            AircraftMarks.Clear();MapSymbols.Clear();
            for(int k=0;k<contactMarks.Length;k++)
            {
                if(contactMarks[k])UnityEngine.Object.Destroy(contactMarks[k]);
                contactMarks[k]=null;
            }
        }

        static bool Visible(Squad s,Camera camera) =>
            s&&s.Vehicle&&s.Mode==SquadMode.Ground&&s==VcsLink.Local&&
            camera&&VcsView.Active&&!VcsView.InMenu&&!Vcs.Roster&&!DynamicMap.mapMaximized;

        static bool Project(Vector3 point,Camera camera,float near,int width,int height,out Vector2 pixel)
        {
            pixel=default;
            var p=camera.WorldToScreenPoint(point);
            if(!(p.z>near))return false;
            pixel=VcsOpticalGlass.Project(new Vector2(p.x,height-p.y),width,height);
            return p.x>0&&p.x<width&&p.y>0&&p.y<height;
        }

        // The goggles use the camera's full viewport, including the telemetry
        // strips. Never apply the rifle-glass warp or any forward-cone test.
        static bool DronePixel(Camera camera,Vector3 position,float near,float width,float height,out Vector2 pixel)
        {
            var point=camera.WorldToViewportPoint(position);
            pixel=new Vector2(point.x*width,(1f-point.y)*height);
            return point.z>near&&point.x>=0&&point.x<=1&&point.y>=0&&point.y<=1;
        }
        // Keep close contacts distinct in the chart thumbnail without changing
        // hover state or claiming main-sight focus. Only reported threats appear.
        static readonly bool[] chartCells=new bool[44*30];
        internal static void ChartMarks(Unit own,Camera camera,Rect image,Unit selected)
        {
            if(!own||!camera)return;
            Array.Clear(chartCells,0,chartCells.Length);
            float near=camera.nearClipPlane;
            Color was=GUI.color;
            try
            {
                foreach(var c in MonitorContacts(own,camera.transform.position))
                {
                    if(c.Friendly||!DronePixel(camera,c.Point,near,image.width,image.height,out var p))continue;
                    bool locked=!c.LastKnown&&selected&&c.Unit==selected;
                    int slot=Mathf.Clamp((int)(p.x/8),0,43)+44*Mathf.Clamp((int)(p.y/9),0,29);
                    if(!locked&&chartCells[slot])continue;
                    chartCells[slot]=true;
                    float radius=locked?6:4;
                    float x=image.x+Mathf.Clamp(p.x,radius,image.width-radius);
                    float y=image.y+Mathf.Clamp(p.y,radius,image.height-radius);
                    GUI.color=locked?new Color(1,.9f,.32f):new Color(1,.31f,.18f,c.LastKnown?.5f:.95f);
                    if(!MapSymbols.Draw(c.Unit,false,c.LastKnown,new Vector2(x,y),image,radius*2.6f,0,GUI.color,true))
                        GUI.DrawTexture(new Rect(x-radius,y-radius,radius*2,radius*2),ContactMark(c.Air,false,c.Missile));
                }
            }
            finally{GUI.color=was;}
        }

        // Local optics readout only. A request to affect a unit must always be
        // independently validated by its authoritative server-side system.
        internal static bool Hover(out Unit unit,out GlobalPosition point)
        {
            unit=null;point=default;
            var camera=VcsView.Camera;
            if(!hover.Unit||!camera||!faction||shownFrame<0||Time.frameCount-shownFrame>1||
                !Visible(observer,camera)||observer.Vehicle.NetworkHQ!=faction||
                !ReadTrack(faction,hover,camera.transform.position,out point,out _,out _))return false;
            unit=hover.Unit;return true;
        }

        internal static bool TryFocus(out Unit unit,out GlobalPosition position,out float metres)
        {
            unit=null;position=default;metres=0;
            var camera=VcsView.Camera;
            if(!faction||shownFrame<0||Time.frameCount-shownFrame>1||!Visible(observer,camera)||
                observer.Vehicle.NetworkHQ!=faction||
                !ReadTrack(faction,focus,camera.transform.position,out var known,out var d,out var local)||
                !Project(local,camera,camera.nearClipPlane,Screen.width,Screen.height,out var pixel))return false;
            float radius=FocusRadius*Scale;
            if((pixel-new Vector2(Screen.width*.5f,Screen.height*.5f)).sqrMagnitude>radius*radius)return false;
            unit=focus.Unit;position=known;metres=d;
            return true;
        }

        // Cache the sight label by native identity, even when two names match.
        static uint labelledId;
        static Unit labelled;
        static string label;
        internal static string MissileName(Missile m)
        {
            if(!m)return "MISSILE";
            var info=m.GetWeaponInfo();
            string name=info?info.shortName:null;
            if(string.IsNullOrWhiteSpace(name)&&info)name=info.weaponName;
            if(string.IsNullOrWhiteSpace(name))name=m.definition?m.definition.unitName:null;
            if(string.IsNullOrWhiteSpace(name))name=m.unitName;
            return string.IsNullOrWhiteSpace(name)?"MISSILE":name.Trim().ToUpperInvariant();
        }
        internal static string Identifier(Unit u)
        {
            if(!u)return "";
            uint id=u.persistentID.Id;
            if(labelled==u&&labelledId==id&&label!=null)return label;
            labelled=u;labelledId=id;
            string name=u is Missile guided?MissileName(guided):u.definition?u.definition.unitName:null;
            if(string.IsNullOrWhiteSpace(name))name=u is Aircraft?"Aircraft":u is Missile?"Missile":u is Ship?"Ship":"Ground";
            name=name.Trim().ToUpperInvariant();
            if(name.Length>23)name=name.Substring(0,22)+".";
            return label=name;
        }

        internal static void Draw(Squad s)
        {
            var camera=VcsView.Camera;
            if(!Visible(s,camera)||!s.Vehicle.NetworkHQ){ResetFrame();return;}
            Unit designated=VcsLauncher.Reported(s);
            DrawCore(camera,s.Vehicle,s,designated,false,true);
        }

        internal static void DrawVehicle(Unit own,Unit locked=null,bool optic=false,bool compass=false,bool airPriority=false,bool fpv=false)
        {
            var cam=VcsView.Camera;
            if(!own||!own.NetworkHQ||!cam||!VcsView.Active||VcsView.InMenu||Vcs.Roster||
                DynamicMap.mapMaximized){ResetFrame();return;}
            var matrix=GUI.matrix;
            try
            {
                GUI.matrix=Matrix4x4.identity;
                DrawCore(cam,own,null,locked,optic,compass,airPriority,fpv);
            }
            finally{GUI.matrix=matrix;}
        }
        // The AT-145 eyecup takes over the usual infantry overlay.
        internal static void DrawEyecup(Squad s,Unit target)
        {
            var cam=VcsView.Camera;
            if(!Visible(s,cam)||!s.Vehicle.NetworkHQ){ResetFrame();return;}
            DrawCore(cam,s.Vehicle,s,target,true,false);
        }

        static void ResetFrame()
        {
            count=0;focus=hover=default;ReportCount=0;symbols.Clear();
        }
        static void DrawCore(Camera camera,Unit own,Squad s,Unit locked,bool optic,bool compass,bool airPriority=false,bool fpv=false)
        {
            ResetFrame();
            if(owner!=own||observer!=s||faction!=own.NetworkHQ)
            {
                // Drop all reports on transfer, retaining only the generic HUD artwork.
                ResetObserver();
                owner=own;observer=s;faction=own.NetworkHQ;
            }
            shownFrame=Time.frameCount;
            var eye=camera.transform.position;
            float scale=Scale;
            int widthPx=Screen.width,heightPx=Screen.height;
            float sizeScale=Mathf.Max(.60f,heightPx/1080f)*PhysicalHUDScaling.UnitIconFactor;
            var styling=new MarkerStyle(Time.timeSinceLevelLoad);
            float near=camera.nearClipPlane;
            bool vehicle=VcsVehicle.Active,doorScope=VcsKit.DoorScope;
            // Resolve Unity's object lifetime checks once per draw. There is
            // no script callback or pause inside the contact walk.
            bool infantry=s,hasLock=locked;
            float squareScale=scale*scale;
            var center=new Vector2(widthPx*.5f,heightPx*.5f);
            float closest=FocusRadius*FocusRadius;
            bool scope=s?VcsKit.Zoomed:doorScope;
            float aspect=Mathf.Min(Screen.width,Screen.height*1.6f);
            float apertureX=s?.364f*aspect:.47f*Screen.width;
            float apertureY=Screen.height*(s?.31f:.45f);
            // Greater magnification reveals the more detailed symbol layer.
            // Neither the weapon envelope nor the plot width limits the HUD.
            bool optical=VcsRifleGlass.Active&&s;
            float lens=optical?Mathf.Min(8,VcsKit.Magnification):Mathf.Clamp(60f/Mathf.Max(1f,camera.fieldOfView),1,8);
            float magnification=Mathf.Sqrt(lens);
            VcsBearing.Begin(camera,s,scale);
            var contacts=MonitorContacts(own,eye);
            if(infantry)ReportCount=contacts.Count;
            foreach(var contact in contacts)
            {
                var track=contact.Source;
                if(fpv&&track.Friendly)continue;
                var u=contact.Unit;
                var point=contact.Point;
                float d=contact.Metres;
                bool air=contact.Air;
                bool primary=!contact.LastKnown&&hasLock&&u==locked;
                if(!track.Friendly)VcsBearing.Hostile(point-eye,primary&&vehicle&&optic,contact.Urgent);
                Vector2 pixel;
                bool onscreen=fpv?DronePixel(camera,point,near,widthPx,heightPx,out pixel):
                    Project(point,camera,near,widthPx,heightPx,out pixel);
                // Only an existing fresh report in front of us may continue
                // outside the rectangle while leading a moving target.
                if(infantry&&!track.Friendly&&!contact.LastKnown&&(onscreen||VcsBearing.Following(u)&&pixel!=default)&&
                    (!VcsGrenades.HasSmoke||!VcsGrenades.Blocked(eye,point)))
                    VcsBearing.Consider(u,contact.Known,d,pixel-center);
                if(!onscreen)continue;
                bool selected=primary||!contact.LastKnown&&vehicle&&!infantry&&!track.Friendly&&VcsVehicle.AdditionalMarker(own,u);
                var offset=pixel-center;
                float radius=offset.sqrMagnitude/squareScale;
                float radial=Mathf.Sqrt(radius);
                float focusFactor=1-Mathf.SmoothStep(0f,1f,radial/74f);
                float apparent=d/magnification;
                float fade=apparent/(apparent+(air?14600f:8300f));
                if(selected||contact.Urgent)fade=0;
                else fade*=1f-.62f*focusFactor;
                float age=styling.Now-track.FirstSeen;
                // New reports expand briefly. Keep the actual aircraft symbol
                // out to the horizon, even on a long-range air-defence feed.
                if(!track.Friendly&&age<4f)fade*=Mathf.SmoothStep(0f,1f,age-3f);
                bool minimal=!air&&fade>.72f;
                float size=MarkSize(contact,sizeScale,minimal,fade,apparent,focusFactor,selected);
                if(fpv)
                {
                    // The OSD is painted last. Reduce symbol footprint behind
                    // its readouts instead of losing the upper/lower 28% of the feed.
                    bool band=pixel.y<heightPx*.12f||pixel.y>heightPx*.84f;
                    size=Mathf.Max(Mathf.Max(10f,13f*sizeScale),size*(band?.65f:.82f));
                    float half=size*.5f;
                    pixel.x=Mathf.Clamp(pixel.x,half,widthPx-half);
                    pixel.y=Mathf.Clamp(pixel.y,half,heightPx-half);
                }
                else if(optic&&!doorScope)
                {
                    if(Mathf.Abs(offset.x)+size*.5f>apertureX||Mathf.Abs(offset.y)+size*.5f>apertureY)continue;
                }
                else if(scope)
                {
                    float clip=(optical?VcsRifleGlass.Radius:heightPx*VcsOpticalGlass.Radius)-size*.72f;
                    if(offset.sqrMagnitude>clip*clip)continue;
                }
                if(!fpv&&(pixel.x<size*.5f||pixel.x>widthPx-size*.5f||
                   pixel.y<size*.5f||pixel.y>heightPx-size*.5f))continue;
                if(infantry&&!contact.LastKnown&&radius<closest){closest=radius;focus=track;}
                // Screen coordinates always stay on the report. Dimming the
                // symbol over the aim point must never displace its hit area.
                float centerFade=Mathf.SmoothStep(0f,1f,radial/25f);
                float alpha=Mathf.Lerp(track.Friendly?.86f:1f,track.Friendly?.25f:.54f,fade);
                if(!contact.Urgent)alpha*=Mathf.Lerp(selected?.72f:track.Friendly?.48f:.80f,1f,centerFade);
                if(fpv)
                {
                    float edge=Mathf.Max(Mathf.Abs(offset.x)/center.x,Mathf.Abs(offset.y)/center.y);
                    alpha=Mathf.Max(.81f,alpha)*(1f-.18f*Mathf.SmoothStep(0f,1f,(edge-.74f)/.26f));
                }
                // Keep near-axis friendlies registered without covering the bore or range ticks.
                if(track.Friendly&&vehicle)
                    alpha*=Mathf.Lerp(.48f,1f,Mathf.SmoothStep(0f,1f,radial/76f));
                // Locks and incoming weapons win overlap. Keep the centre pickable,
                // then favour airborne reports in air defence and dim distant allies.
                if(contact.LastKnown)alpha=Mathf.Max(.32f,alpha*.57f);
                else if(contact.Missile)alpha=Mathf.Max(contact.Urgent?1f:.78f,alpha);
                float priority=primary?-6f:contact.Threat?-5f:contact.Closing?-4.5f:selected?-4.25f:radius<=FocusRadius*FocusRadius?
                    -4f+radius/(FocusRadius*FocusRadius):
                    contact.LastKnown?1.15f+fade:contact.Missile?(contact.Friendly?-.85f:-2.8f)+fade:airPriority&&air&&!track.Friendly?-1.6f+fade:
                    fade+(track.Friendly?.49f:0f)-(air?.09f:0f)-focusFactor*.32f;
                symbols.Add(new Symbol{
                    Source=track,Minimal=minimal,Missile=contact.Missile,Threat=contact.Threat,
                    Closing=contact.Closing,Selected=selected,
                    Point=pixel,Size=size,Friendly=track.Friendly,Alpha=alpha,Priority=priority,Id=u.persistentID.Id
                });
            }
            // Stable ties keep the same foremost contact in a dense formation.
            if(symbols.Count>1)symbols.Sort(order);
            float cell=0;
            if(symbols.Count>=48)
            {
                Array.Clear(first,0,first.Length);
                cell=1f+Mathf.Max(MaxMarkSize*sizeScale,Mathf.Max(widthPx/(float)Columns,heightPx/(float)Rows));
            }
            if(symbols.Count>0)AircraftMarks.Begin();
            Color previous=GUI.color;
            try
            {
                foreach(var icon in symbols)
                {
                    float width=icon.Size;
                    var bounds=new Rect(Mathf.Round(icon.Point.x-width*.5f),Mathf.Round(icon.Point.y-width*.5f),width,width);
                    if(Occupied(bounds,cell))
                    {
                        if(width<=10f||!fpv&&!icon.Missile&&!icon.Selected)continue;
                        // Distant formations can overlap the outer ring of a nearby
                        // contact. Keep a smaller symbol at its actual point if it fits.
                        width=9f;
                        bounds=new Rect(icon.Point.x-width*.5f,icon.Point.y-width*.5f,width,width);
                        if(Occupied(bounds,cell))continue;
                    }
                    taken[count++]=bounds;
                    if(!icon.Source.LastKnown&&bounds.Contains(center))hover=icon.Source;
                    var texture=AircraftMarks.Get(styling.SpriteFor(icon),icon.Minimal&&icon.Friendly);
                    if(!texture)texture=ContactMark(icon.Source.Unit is Aircraft||icon.Missile,icon.Friendly,icon.Missile);
                    GUI.color=styling.Tint(icon);
                    GUI.DrawTexture(bounds,texture);
                    if(count>=Capacity)break;
                }
                if(compass)VcsBearing.Draw(camera);
            }
            finally{GUI.color=previous;}
        }
    }
}
