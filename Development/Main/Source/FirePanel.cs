using UnityEngine;
using UnityEngine.UI;
using UI=NOInfantry.Squads.VcsInterface;
namespace NOInfantry.Squads
{
    // A view of the existing mission map. All coordinates are global metres,
    // immune to world-origin shifts. No second map controller or scene camera.
    internal static partial class VcsFirePanel
    {
        internal const CursorFlags Flag=(CursorFlags)(1<<23);
        internal static bool Open{get;private set;}
        internal static int Salvo=1;
        internal static bool Grid=true,Contacts=true,TargetSet;
        internal static Vector2 Center,Target;
        internal static float Span;
        static Vector2 previous;
        static Member operatorAt;
        internal static Rect Map=>new Rect(Screen.width/VcsDismount.Scale*.5f-458,Screen.height/VcsDismount.Scale*.5f-253,632,508);
        internal static Rect Key(int n)
        {
            var a=Map;
            float x=a.xMax+17,y=a.y;
            return n switch {
                0=>new Rect(x,y+187,50,37),1=>new Rect(x+192,y+187,50,37),
                2=>new Rect(x,y+238,242,42),3=>new Rect(x,y+344,116,32),
                4=>new Rect(x+126,y+344,116,32),5=>new Rect(x,y+386,242,34),
                6=>new Rect(x,y+430,242,34),7=>new Rect(x,y+474,242,34),
                _=>new Rect(x,y+290,242,38)};
        }
        internal static Vector2 XZ(GlobalPosition p)=>new Vector2(p.x,p.z);
        internal static Vector2 Gun(Member m)
        {
            var field=FieldOperators.For(m)?.Field;
            return XZ((field?field.transform.position:m.Part.transform.position).ToGlobalPosition());
        }
        internal static float Range(Member m)
        {
            var f=FieldOperators.For(m)?.Field;
            var weapon=f?f.Gun:m.Weapon;
            return weapon&&weapon.info?Mathf.Max(100,weapon.info.targetRequirements.maxRange):3000;
        }
        internal static Vector2 ToMap(Vector2 pixels)=>Center+Vector2.Scale(pixels-Map.center,new Vector2(1,-1))*Span/Map.width;
        internal static void Show(Squad s,Member m)
        {
            if(!VcsKit.PanelCapable(m)||!s||!VcsView.Active)return;
            var a=FieldOperators.For(m);
            if(a!=null&&(a.Slot!=0||a.Returning||!a.Ready)){Vcs.Notify("Wait for the gunner position");return;}
            if(m!=operatorAt||!VcsIndirect.Active(m))
            {
                HomePlot(m);
                TargetSet=false;selected=null;Salvo=1;
            }
            else
            {
                // A mid-salvo correction moves the unserved balance. It
                // should not order the rounds already in the air again.
                Salvo=Mathf.Clamp(VcsIndirect.Remaining(m),1,Mathf.Max(1,VcsIndirect.Available(m)));
            }
            plotAt=0;operatorAt=m;Open=true;press=new Vector2(-1,-1);dragging=false;virtualCursor=Map.center;usingPad=VcsPad.Last;
            previous=VcsDismount.Cursor;
            CursorManager.SetFlag(Flag,true);if(!VcsSoundPack.Play("ScreenOpen"))VcsAudio.Cue(2);
        }
        internal static void Close()
        {
            if(Open){CursorManager.SetFlag(Flag,false);VcsSoundPack.Play("ScreenClose");}
            Open=false;rows.Clear();closest=null;
            if(!VcsLink.Local||!MissionManager.IsRunning)operatorAt=null;
        }
        internal static void Validate()
        {
            if(!Open)return;
            var s=VcsLink.Local;
            if(!s||s.Mode!=SquadMode.Ground||VcsKit.Slot!=2||VcsLink.Index<0||VcsLink.Index>=s.Members.Length||
               s.Members[VcsLink.Index]!=operatorAt||VcsView.Blocked||!VcsKit.PanelCapable(operatorAt)||
               Vcs.Roster||!VcsView.Active)Close();
        }
        static Unit selected;
        static Vector2 press,virtualCursor;
        static bool dragging,usingPad,awaiting;
        static float deadline;
        internal static Vector2 Pointer=>usingPad?virtualCursor:VcsDismount.Cursor;
        internal static string TargetLabel=>selected?TrackLabel(selected):TargetSet?"FIXED POINT":"PICK A TARGET";
        internal static void ResetTarget()
        {
            selected=null;TargetSet=awaiting=dragging=usingPad=false;Salvo=1;operatorAt=null;
            rows.Clear();closest=labelUnit=plottedFor=null;plottedSide=null;plotAt=0;trackText=null;Detail=false;
        }
        internal static void Follow(Squad s)
        {
            if(awaiting&&Time.unscaledTime>deadline){awaiting=false;Vcs.Notify("No confirmation from host");}
            if(ReferenceEquals(selected,null))return;
            var faction=s.Vehicle.NetworkHQ;
            if(!selected||!faction||!IndirectFire.IsTarget(faction,selected)||!faction.TryGetKnownPosition(selected,out var position))
            {selected=null;TargetSet=false;Detail=false;if(Open||VcsIndirect.Active(operatorAt))Vcs.Notify("Contact lost");return;}
            Target=XZ(position);
            if(Open&&Detail)Center=Target;
        }
        internal static void Receipt(bool accepted)
        {
            if(!awaiting)return;
            awaiting=false;
            if(accepted){Close();VcsAudio.Cue(2);}
        }
        internal static void Designate(GlobalPosition point)=>PickPoint(point,false);
        static void PickPoint(GlobalPosition point,bool terrainOnly)
        {
            if(!Open||!VcsLink.Local)return;
            selected=null;
            var own=VcsLink.Local.Vehicle.NetworkHQ;
            float best=13*Span/Map.width;
            var pick=XZ(point);
            if(Contacts&&own&&!terrainOnly)
            {
                var observer=VcsLink.Local.Vehicle;
                foreach(var c in VcsDatalink.MonitorContacts(observer,observer.transform.position))
                {
                    var u=c.Unit;
                    if(c.Friendly||!(u is GroundVehicle||u is Building))continue;
                    float d=Vector2.Distance(XZ(c.Known),pick);
                    if(d>=best||!c.LastKnown&&!IndirectFire.IsTarget(own,u))continue;
                    // A stored map fix is a ground point. Do not send an ID or
                    // let this selection start following a hidden moving unit.
                    selected=c.LastKnown?null:u;best=d;point=c.Known;
                }
            }
            if(!selected)
            {
                if(!SquadCommandUI.TryMapGround(point,out var ground))
                {TargetSet=false;Vcs.Notify("Select dry land or a reported hostile");VcsAudio.Cue(3);return;}
                point=ground;
            }
            Target=XZ(point);TargetSet=true;if(Detail)Center=Target;VcsAudio.Cue(2);
        }
        static void Confirm(Squad s)
        {
            Follow(s);
            if(!TargetSet||awaiting){if(!awaiting)Vcs.Notify("Select a contact or ground first");return;}
            if((Target-Gun(operatorAt)).magnitude>Range(operatorAt)){Vcs.Notify("Target outside range");return;}
            if(VcsCannon.Station(operatorAt,2))
            {
                if(!VcsCannonLoad.Ready){Vcs.Notify("Stow display and check the breech   /   R to load");return;}
                awaiting=true;deadline=Time.unscaledTime+3f;
                VcsTools.CannonPlot(s,new GlobalPosition(Target.x,0,Target.y));
                return;
            }
            if(Salvo>VcsIndirect.Available(operatorAt)){Vcs.Notify("Reduce salvo to available rounds");return;}
            if(!FieldOperators.Detached(operatorAt)&&(!VcsTube.Ready(s)||VcsTube.NeedsHold(s)))
            {Close();VcsTube.Prepare(operatorAt,false);return;}
            var point=new GlobalPosition(Target.x,0,Target.y);
            awaiting=true;deadline=Time.unscaledTime+3f;
            if(selected)VcsTools.Track(s,selected,point,Salvo);
            else VcsTools.Order(s,point,Salvo);
        }
        internal static void Inputs(Squad s)
        {
            if(VcsPad.Stick.sqrMagnitude>.01f)
            {
                if(!usingPad)virtualCursor=Map.center;
                usingPad=true;
                virtualCursor+=Vector2.Scale(VcsPad.Stick,new Vector2(1,-1))*Time.unscaledDeltaTime*360;
                virtualCursor=Vector2.Max(Map.min,Vector2.Min(Map.max,virtualCursor));
            }
            if(Input.GetMouseButtonDown(0)||Input.GetMouseButtonDown(1)||Input.mouseScrollDelta.y!=0)usingPad=false;
            var mouse=Pointer;
            bool left=Input.GetMouseButtonDown(0);
            bool Hit(int n)=>left&&Key(n).Contains(mouse);
            bool Press(KeyCode key)=>Input.GetKeyDown(key);
            if(KitNumbers.Pressed(VcsKit.KeyNumber(operatorAt,2))||Press(KeyCode.Tab)||Press(KeyCode.Backspace)||Hit(7)||VcsPad.Back)
            {Close();return;}
            if(awaiting)return;
            if(Press(KeyCode.H))VcsOrders.Hold(s);
            if(Press(KeyCode.X)||Hit(6)){VcsTools.Cancel(s);TargetSet=false;selected=null;Detail=false;return;}
            if(Press(KeyCode.Return)||Hit(2)||VcsPad.NextDown){Confirm(s);return;}
            bool end=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            if(!VcsCannon.Station(operatorAt,2)&&(Press(KeyCode.LeftBracket)||Hit(0)||VcsPad.Left))Salvo=end?1:Mathf.Max(1,Salvo-1);
            if(!VcsCannon.Station(operatorAt,2)&&(Press(KeyCode.RightBracket)||Hit(1)||VcsPad.Right))
            {
                int stock=Mathf.Clamp(VcsIndirect.Available(operatorAt),1,byte.MaxValue);
                Salvo=end?stock:Mathf.Min(stock,Salvo+1);
            }
            if(Hit(3))Grid=!Grid;
            if(Hit(4))Contacts=!Contacts;
            if(Hit(5)||Press(KeyCode.Home))HomePlot(operatorAt);
            if(Hit(8)&&VcsTools.Marked)Designate(VcsTools.Mark);
            else if(Press(KeyCode.End)||VcsPad.CabDown||Hit(8))InspectMark();
            if(Map.Contains(mouse))
            {
                if(left){press=mouse;dragging=false;}
                if(Input.GetMouseButton(0)&&!left)
                {
                    dragging|=(mouse-press).sqrMagnitude>16;
                    if(dragging&&Map.Contains(press)){Detail=false;if(Map.Contains(previous))Center+=ToMap(previous)-ToMap(mouse);}
                }
                float scroll=VcsPad.Up?1:VcsPad.Down?-1:Input.mouseScrollDelta.y;
                if(scroll!=0)
                {
                    Detail=false;
                    var anchor=ToMap(mouse);
                    Span=Mathf.Clamp(Span*(scroll>0?.75f:1.33333f),200,100000);
                    Center+=anchor-ToMap(mouse);
                }
                if(Input.GetMouseButtonDown(1)||VcsPad.Confirm||
                    Input.GetMouseButtonUp(0)&&Map.Contains(press)&&!dragging)
                {
                    var p=ToMap(mouse);PickPoint(new GlobalPosition(p.x,0,p.y),end);
                }
            }
            previous=mouse;
        }
    }

    internal static partial class VcsHud
    {
        // Map backgrounds also clear the rotating field-map render target.
        // Keep them fully opaque and tint the source image consistently.
        static Color ScreenBase=>VcsVehicle.DrawingField?new Color32(10,21,26,255):new Color32(13,18,15,255);
        static Color TerrainTint=>VcsVehicle.DrawingField?new Color(.8f,.9f,.93f,1):new Color(.90f,.93f,.86f,1);
        static void Terrain(Rect map,Vector2 center,float span)
        {
            Box(map.x,map.y,map.width,map.height,ScreenBase);
            if(!ProjectMap(map,center,span,out var tex,out var clip,out var uv))return;
            GUI.color=TerrainTint;
            GUI.DrawTextureWithTexCoords(clip,tex,uv);
        }
        internal static bool ProjectMap(Rect map,Vector2 center,float span,out Texture texture,out Rect clip,out Rect uv)
        {
            texture=null;clip=default;uv=default;
            if(float.IsInfinity(span)||float.IsNaN(span)||span<=0)return false;
            var settings=LevelInfo.i!=null?LevelInfo.i.LoadedMapSettings:null;
            Sprite terrain=settings!=null?settings.MapImage:null;
            if(!terrain&&DynamicMap.i)
            {
                var image=F.Get<GameObject>(DynamicMap.i,"mapImage");
                if(image)terrain=image.GetComponent<Image>()?.sprite;
            }
            if(!terrain||!terrain.texture)return false;
            Vector2 size=settings!=null?settings.MapSize:new Vector2(81920,81920);
            if(size.x<=0||size.y<=0)return false;
            float k=map.width/span;
            var relative=new Vector2(center.x,-center.y);
            var corner=map.center-(relative+size*.5f)*k;
            var cover=new Rect(corner,size*k);
            clip=Rect.MinMaxRect(Mathf.Max(cover.x,map.x),Mathf.Max(cover.y,map.y),
                Mathf.Min(cover.xMax,map.xMax),Mathf.Min(cover.yMax,map.yMax));
            if(clip.width<=0||clip.height<=0)return false;
            var area=terrain.rect;
            var tex=terrain.texture;
            float sx=area.width/tex.width/cover.width,sy=area.height/tex.height/cover.height;
            uv=new Rect(area.x/tex.width+(clip.x-cover.x)*sx,area.y/tex.height+(cover.yMax-clip.yMax)*sy,
                clip.width*sx,clip.height*sy);
            texture=tex;
            return true;
        }
        // Clip the projected range disc to the display. Panning moves the
        // centre with the gun, not the mouse. Keep the outline visible with grid off.
        static Texture2D rangeRing;
        static void FireRadius(Rect map,Vector2 origin,float radius,float metres,bool small)
        {
            if(radius<=0)return;
            if(!rangeRing)
            {
                const int n=1024;
                rangeRing=new Texture2D(n,n,TextureFormat.RGBA32,true)
                    {name="VCS / weapon range",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
                var data=SymmetricPixels.Bake(n,(i,j)=>
                {
                    float x=i+.5f-512,y=j+.5f-512;
                    float edge=Mathf.Sqrt(x*x+y*y)-505;
                    float dist=Mathf.Abs(edge);
                    // Bake the mask only. A style change can recolour the
                    // range circle without regenerating the 1024px texture.
                    return dist<2.1f?new Color32(255,255,255,255):
                        dist<4?new Color32(12,12,12,213):edge<0?new Color32(255,255,255,12):default;
                });
                rangeRing.SetPixels32(data);rangeRing.Apply(true,true);
            }
            float half=radius*512/505;
            var clip=Rect.MinMaxRect(Mathf.Max(map.x,origin.x-half),Mathf.Max(map.y,origin.y-half),
                Mathf.Min(map.xMax,origin.x+half),Mathf.Min(map.yMax,origin.y+half));
            if(clip.width<=0||clip.height<=0)return;
            var uv=new Rect(.5f+(clip.x-origin.x)/(2*half),.5f+(origin.y-clip.yMax)/(2*half),
                clip.width/(2*half),clip.height/(2*half));
            GUI.color=Mint;GUI.DrawTextureWithTexCoords(clip,rangeRing,uv);
            if(small)return;
            var tag=origin+new Vector2(.8f,-.6f)*radius;
            if(tag.x<map.x+62||tag.x>map.xMax-62||tag.y<map.y+24||tag.y>map.yMax-52)return;
            Box(tag.x-53,tag.y-11,106,22,ScreenBase);
            Text(tag.x-53,tag.y,106,$"MAX  {metres:0} m",Mint,12,TextAnchor.MiddleCenter,true);
        }
        static void GunMap(Squad s,Member m,Rect area,bool small)
        {
            Vector2 gun=VcsFirePanel.Gun(m),center=small?gun:VcsFirePanel.Center;
            float range=VcsFirePanel.Range(m),span=small?range*2.7f:VcsFirePanel.Span;
            float k=area.width/span;
            Vector2 Pixel(Vector2 q)=>area.center+Vector2.Scale(q-center,new Vector2(k,-k));
            bool Inside(Vector2 p)=>p.x>area.x+7&&p.x<area.xMax-7&&p.y>area.y+7&&p.y<area.yMax-7;
            Terrain(area,center,span);
            // Recover crisp roads and airfield markings at inspection scale
            // from the same cached mission geometry as the infantry map.
            if(!small&&span<=2800f)MapGeometry(area,center,span,0);
            var origin=Pixel(gun);
            float step=span>32000?5000:span>15000?2500:span>7000?1000:span>2800?500:span>1100?200:span>520?100:50;
            if(!small&&VcsFirePanel.Grid)
            {
                float width=step*k;
                var grid=Bright;grid.a=.22f;
                var zero=Pixel(Vector2.zero);
                for(float x=area.x+Mathf.Repeat(zero.x-area.x,width);x<area.xMax;x+=width)Box(x,area.y,1,area.height,grid);
                for(float y=area.y+Mathf.Repeat(zero.y-area.y,width);y<area.yMax;y+=width)Box(area.x,y,area.width,1,grid);
            }
            FireRadius(area,origin,k*range,range,small);
            VcsFirePanel.SamplePlot(s,area,center,k,small);
            if(VcsFirePanel.Contacts)
            {
                var contacts=VcsFirePanel.Plot;
                // The shared picture lists hostiles first. Draw them last.
                for(int index=contacts.Count-1;index>=0;--index)
                {
                    var dot=contacts[index];
                    var p=Pixel(dot.Fix);
                    if(!Inside(p))continue;
                    Color tone=dot.LastKnown?new Color(.65f,.7f,.72f,.86f):dot.Ally?Mint:dot.Missile?Amber:Danger;
                    if(MapSymbols.Draw(dot.Report,dot.Ally,dot.LastKnown,p,area,
                        small?(dot.Air?7:5):(dot.Missile?12:dot.Air?18:14),0,tone))continue;
                    if(small)
                    {
                        // This also runs on the physical LCD. Its map may only
                        // be a hundred pixels across. Keep the shot overlay clear.
                        float radius=dot.Missile?2f:dot.LastKnown?1f:1.55f;
                        Box(p.x-radius,p.y-radius,2*radius,2*radius,tone);
                        continue;
                    }
                    Box(p.x-5,p.y-5,10,10,Ink);
                    if(dot.Missile)
                    {
                        Box(p.x-1,p.y-4,2,2,tone);Box(p.x-1,p.y+2,2,2,tone);
                        Box(p.x-3,p.y-2,2,4,tone);Box(p.x+1,p.y-2,2,4,tone);
                    }
                    else if(dot.Air)
                    {
                        Box(p.x-1,p.y-4,2,8,tone);Box(p.x-4,p.y-1,8,2,tone);
                    }
                    else
                    {
                        Box(p.x-3,p.y-3,6,6,tone);
                        if(dot.LastKnown)Box(p.x-1.5f,p.y-1.5f,3,3,Ink);
                    }
                }
            }
            if(Inside(origin))
            {
                Box(origin.x-6,origin.y-6,12,12,Ink);Box(origin.x-4,origin.y-4,8,8,Mint);
                Box(origin.x-2,origin.y-2,4,4,Ink);
            }
            if(VcsTools.Marked)
            {
                var pin=Pixel(VcsFirePanel.XZ(VcsTools.Mark));
                if(Inside(pin)){Box(pin.x-5,pin.y-5,10,2,Amber);Box(pin.x-1,pin.y-4,2,10,Amber);}
            }
            if(VcsFirePanel.TargetSet&&(!small||VcsIndirect.Active(m)))
            {
                var p=Pixel(VcsFirePanel.Target);
                if(Inside(p))
                {
                    Box(p.x-7,p.y-1,14,2,Danger);Box(p.x-1,p.y-7,2,14,Danger);
                    if(!small&&p.x>area.x+16&&p.x<area.xMax-16&&p.y>area.y+16&&p.y<area.yMax-16)
                    {
                        for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
                        {
                            Box(p.x+(i<0?-13:6),p.y+(j<0?-13:11),7,2,Amber);
                            Box(p.x+(i<0?-13:11),p.y+(j<0?-13:6),2,7,Amber);
                        }
                    }
                }
            }
            // The same chart transform keeps in-flight rounds attached to the map
            // as it pans, zooms and projects onto the physical station display.
            var flight=VcsShellTracks.Read(VcsShellTracks.Gun(m),VcsLink.Assignment(s));
            var mouse=VcsFirePanel.Pointer;
            float hoverRange=12*12;
            VcsShellTracks.Fix hover=default;
            foreach(var t in flight)
            {
                var p=Pixel(VcsFirePanel.XZ(t.At));
                if(!Inside(p))continue;
                var trail=new Vector2(-t.Speed.x,t.Speed.z).normalized;
                // Keep the white center exactly on the round. The amber tail
                // remains distinct from even a directly overlapping map contact.
                float length=small?10:19;
                var tail=p+trail*length;
                if(!Inside(tail))tail=p+trail*6;
                if(trail.sqrMagnitude>.5f)
                {
                    Stroke(tail,p,small?4:5,Ink);
                    Stroke(tail,p,small?2:3,Amber);
                    if(!small)
                    {
                        var wing=new Vector2(-trail.y,trail.x)*6f;
                        for(int side=-1;side<=1;side+=2)
                        {
                            var q=p+trail*8+wing*side;
                            if(!Inside(q))continue;
                            Stroke(q,p,4,Ink);Stroke(q,p,2,Amber);
                        }
                    }
                }
                Box(p.x-4,p.y-4,8,8,Ink);
                Box(p.x-3,p.y-3,6,6,Amber);Box(p.x-2,p.y-2,4,4,Bright);
                var d=(p-mouse).sqrMagnitude;
                if(d<hoverRange){hoverRange=d;hover=t;}
            }
            if(small)return;
            if(flight.Count>0)
            {
                Box(area.xMax-118,area.y+7,111,22,Ink);
                Box(area.xMax-109,area.y+16,7,3,Amber);Box(area.xMax-102,area.y+15,5,5,Bright);
                Text(area.xMax-88,area.y+18,79,flight.Count+" IN FLIGHT",Bright,12,TextAnchor.MiddleCenter,true);
            }
            if(hoverRange<12*12)
            {
                float tx=Mathf.Clamp(mouse.x+12,area.x+4,area.xMax-180);
                float ty=Mathf.Clamp(mouse.y-28,area.y+31,area.yMax-54);
                Box(tx,ty,176,22,Ink);
                Text(tx+4,ty+11,168,$"Round    {hover.Speed.magnitude:0} m/s    {(hover.Speed.y<0?"↓":"↑")}",Amber,12,TextAnchor.MiddleCenter,true);
            }
            if(area.Contains(mouse))
            {
                var hair=Bright;hair.a=.58f;
                Box(area.x,mouse.y,area.width,1,hair);Box(mouse.x,area.y,1,area.height,hair);
            }
            Box(area.x+7,area.y+7,93,22,Ink);
            Text(area.x+7,area.y+18,93,"↑ N     "+step+" m",Bright,12,TextAnchor.MiddleCenter,true);
            string left=VcsFirePanel.HoverText;
            bool pad=VcsPad.Last;
            Box(area.x,area.yMax-26,area.width,26,Ink);
            Text(area.x+10,area.yMax-13,310,left??(pad?"A   Select      Y   Confirm":"Click   Select      Shift + click   Ground"),
                left==null?Bright:Amber,13,TextAnchor.MiddleLeft,left!=null);
            Text(area.xMax-312,area.yMax-13,302,pad?VcsCannon.Station(m,2)?"D-pad   Zoom       RS   Inspect":"D-pad   Zoom and salvo       RS   Inspect":
                "Drag   Pan       Wheel   Zoom",Soft,13,TextAnchor.MiddleRight);
        }
        // Each button paints the same rect that handles its click. The
        // narrow mark distinguishes active settings from a pointer hover.
        static void FireKey(int id,string label,string key=null,bool on=false,bool warn=false)
        {
            var a=VcsFirePanel.Key(id);
            bool over=a.Contains(VcsFirePanel.Pointer);
            UI.Fill(a,warn?Color.Lerp(Ink,Amber,.14f):on?UI.P.Select:UI.P.Row);
            if(over)UI.Fill(a,new Color(1,1,1,.12f));
            var color=warn?Amber:on||over?Mint:Bright;
            if(on)Box(a.x+2,a.center.y-7,2,14,color);
            bool small=a.width<120;
            if(small)
                Text(a.x,a.center.y,a.width,label,color,id<2?19:13,TextAnchor.MiddleCenter,on||id<2);
            else
            {
                Text(a.x+11,a.center.y,a.width-(key==null?22:78),label,color,id==2?15:14,TextAnchor.MiddleLeft,on||id==2);
                if(key!=null)Text(a.xMax-69,a.center.y,58,key,Soft,12,TextAnchor.MiddleRight);
            }
        }
        static void FireDisplay(Squad s)
        {
            var m=s.Members[VcsLink.Index];
            if((VcsHowitzer.Station||VcsTube.Portable(m)&&VcsVisualMotion.Screen(m))&&!VcsTube.Looking)return;
            if(VcsIndirect.Loading(m)){LoadingBar(m);return;}
            var area=VcsFirePanel.Map;
            float x=area.xMax+17,y=area.y;
            var mouse=VcsFirePanel.Pointer;
            bool pad=VcsPad.Last,selected=VcsFirePanel.TargetSet,over=area.Contains(mouse);
            bool cannon=VcsCannon.Station(m,2);
            bool loaded=cannon?VcsCannonLoad.Ready:VcsIndirect.Loaded(m),active=VcsIndirect.Active(m);
            bool deploying=FieldOperators.For(m)==null&&(!s.DugIn||s.HasDestination);
            float max=VcsFirePanel.Range(m);
            int stock=cannon?VcsLink.Ammo+VcsLink.Reserve:VcsIndirect.Available(m),airborne=VcsIndirect.InFlight(m);
            var sheet=new Rect(area.x-11,y-42,913,561);
            UI.Surface(sheet,.985f);
            Box(sheet.x,sheet.y,sheet.width,32,new Color(1,1,1,.055f));
            Text(area.x,y-26,136,"Fire control",Bright,16,TextAnchor.MiddleLeft,true);
            Text(area.x+110,y-26,310,VcsKit.Name(m,2),Mint,13,TextAnchor.MiddleLeft,true);
            Text(x-105,y-26,222,$"Max range    {max:0} m",Soft,13,TextAnchor.MiddleRight);
            Box(x+130,y-33,1,14,UI.P.Rule);
            Text(x+138,y-26,104,stock+(stock==1?" round":" rounds"),stock>0?Bright:Amber,14,TextAnchor.MiddleRight,true);
            GunMap(s,m,area,false);
            Box(x-9,y,1,area.height,UI.P.Rule);
            string state=deploying?"Deploying":loaded?"Loaded":stock<=0?"Empty":cannon?"Load round":"";
            Text(x,y+9,112,cannon?"Aim point":"Target",Soft,13);
            Text(x+113,y+9,129,state,deploying||stock<=0?Amber:Mint,13,TextAnchor.MiddleRight,true);
            // Fit wide custom names in the proportional display.
            string targetName=selected?VcsFirePanel.TargetLabel:"Select on map";
            int targetSize=15;
            while(selected&&targetSize>11&&TypeWidth(targetName,targetSize)>238)targetSize--;
            Text(x,y+31,242,targetName,selected?Bright:Soft,targetSize,TextAnchor.MiddleLeft,true);
            Box(x,y+50,242,1,UI.P.Rule);
            var origin=VcsFirePanel.Gun(m);
            var delta=(over?VcsFirePanel.ToMap(mouse):VcsFirePanel.Target)-origin;
            float distance=delta.magnitude;
            int azimuth=Mathf.RoundToInt(Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg+360)%360;
            Text(x,y+67,140,over?"Cursor range":"Target range",Soft,12);
            Text(x+140,y+67,102,"Bearing",Soft,12,TextAnchor.MiddleRight);
            Text(x,y+90,145,over||selected?$"{distance:0} m":"—",(over||selected)&&distance>max?Amber:Bright,19,TextAnchor.MiddleLeft,true);
            Text(x+145,y+90,97,over||selected?$"{azimuth:000}°":"—",Bright,19,TextAnchor.MiddleRight,true);
            var gun=FieldOperators.For(m)?.Field?.Gun??m.Weapon as Gun;
            bool guided=gun&&F.Get<MissileDefinition>(gun,"guidedProjectile")&&(Crockett.Is(m.Owner)||!VcsTube.Portable(m)||Plugin.GuidedMortarShells?.Value==true);
            string cycle=cannon?"120 MM    /    Fixed point":airborne>0?$"{VcsIndirect.Remaining(m)} left     /     {airborne} in flight":
                active?$"{VcsIndirect.Remaining(m)} remaining":guided?"Guided   /   Auto lead":"Ballistic   /   Auto lead";
            Text(x,y+121,242,cycle,active||airborne>0?Mint:Soft,13);
            Box(x,y+142,242,1,UI.P.Rule);
            if(cannon)
            {
                Text(x,y+166,242,"Single round    /    Manual breech",Bright,15,TextAnchor.MiddleLeft,true);
                Text(x,y+204,242,loaded?(pad?"Y orders one shot":"Enter orders one shot"):(pad?"Stow and load with X":"Stow and load with R"),loaded?Soft:Amber,14);
            }
            else
            {
            Text(x,y+164,86,"Salvo size",Bright,14,TextAnchor.MiddleLeft,true);
            Text(x+86,y+164,156,pad?"D-pad   ←   →":"Shift + [  ]   Min / max",Soft,12,TextAnchor.MiddleRight);
            FireKey(0,"−");FireKey(1,"+");
            int salvo=VcsFirePanel.Salvo;
            Text(x+50,y+205,142,salvo.ToString("00"),salvo>stock?Amber:Bright,21,TextAnchor.MiddleCenter,true);
            }
            bool valid=selected&&(cannon?loaded:VcsFirePanel.Salvo<=stock)&&(VcsFirePanel.Target-origin).sqrMagnitude<=max*max;
            FireKey(2,cannon?"Fire one":"Confirm",pad?"Y":"Enter",selected,selected&&!valid);
            FireKey(8,VcsTools.Marked?"Use optical mark":VcsFirePanel.Detail?"Return to plot":
                selected?"Inspect target":"No optical mark",VcsTools.Marked||!selected&&!VcsFirePanel.Detail?null:pad?"RS":"End",
                VcsTools.Marked||VcsFirePanel.Detail);
            Box(x,y+336,242,1,UI.P.Rule);
            FireKey(3,"Grid",on:VcsFirePanel.Grid);FireKey(4,"Contacts",on:VcsFirePanel.Contacts);
            FireKey(5,"Center on gun","Home");
            FireKey(6,"Cease fire","X",active,active);
            FireKey(7,"Stow display",pad?"B":VcsKit.KeyLabel(m,2));
        }
        static void LoadingBar(Member m)
        {
            float x=w*.5f-112,y=h-123;
            float part=Mathf.Clamp01(VcsIndirect.Progress(m));
            ShadeUnder(x-32,y-19,288,43,.75f);
            Text(x,y,172,"Loading   "+VcsKit.Name(m,2),Bright,14,TextAnchor.MiddleLeft,true);
            Text(x+172,y,52,Mathf.FloorToInt(part*100)+"%",Mint,13,TextAnchor.MiddleRight,true);
            Box(x,y+13,224,3,Line);
            if(part>0)Box(x,y+13,224*part,3,Mint);
        }
        static void SmallScreen(Squad s,Member m)
        {
            bool howitzer=VcsHowitzer.Station;
            bool cannon=VcsCannon.Station(m,2);
            if(cannon&&(!VcsCannonLoad.Station||Vcs.Aim>.1f))return;
            if(!cannon&&VcsIndirect.Loading(m)&&!VcsTube.Portable(m)&&!howitzer){LoadingBar(m);return;}
            if(VcsTube.Portable(m)||howitzer||cannon)
            {
                if(VcsTube.Focus>.05f)return;
                var screen=cannon?VcsCannonLoad.Body.Display:howitzer?VcsHowitzer.Body.Display:VcsVisualMotion.Screen(m);
                if(!screen||!VcsView.Camera)return;
                var cam=VcsView.Camera;
                var a=cam.WorldToScreenPoint(screen.position);
                if(a.z<=.19f||Vector3.Dot(howitzer||cannon?-screen.forward:screen.forward,cam.transform.position-screen.position)<=0)return;
                float scale=VcsDismount.Scale;
                Vector2 Project(Vector3 point)
                {
                    var q=cam.WorldToScreenPoint(point);
                    return new Vector2(q.x,Screen.height-q.y)/scale;
                }
                // Follow the physical LCD axes, including head roll. Keep the
                // map within the bezel instead of floating above the ground.
                var mid=Project(screen.position);
                var hor=screen.right*(cannon?.113f:howitzer?.175f:-.109f);
                var ver=screen.up*(cannon?.066f:howitzer?.112f:.058f);
                var dx=(Project(screen.position+hor)-Project(screen.position-hor))*.5f;
                var dy=(Project(screen.position-ver)-Project(screen.position+ver))*.5f;
                if(dx.magnitude<23||dx.magnitude>300||dy.magnitude<10||
                    mid.y>h+dy.magnitude+Mathf.Abs(dx.y)||mid.x<0||mid.x>w||dx.x*dy.y-dy.x*dx.y<0)return;
                var old=GUI.matrix;
                var mat=Matrix4x4.identity;
                mat.m00=dx.x/120;mat.m10=dx.y/120;mat.m01=dy.x/64;mat.m11=dy.y/64;
                mat.m03=mid.x-dx.x-dy.x;mat.m13=mid.y-dx.y-dy.y;
                try
                {
                    GUI.matrix=old*mat;
                    var r=new Rect(0,0,240,128);
                    GunMap(s,m,r,true);
                    Box(0,103,240,25,Ink);
                    bool loading=VcsIndirect.Loading(m);
                    int flying=VcsIndirect.InFlight(m);
                    string info=cannon?(VcsCannonLoad.Ready?VcsKit.KeyLabel(m,2)+"   INDIRECT":"R   BREECH"):loading?"LOADING":VcsIndirect.Loaded(m)?"STAGED":VcsIndirect.Active(m)?
                        VcsIndirect.Remaining(m)+" LEFT":flying==0?VcsKit.KeyLabel(m,2)+"   FIRE CONTROL":"";
                    if(flying>0)info=info==""?flying+" IN FLIGHT":info+"  /  "+flying+" AIR";
                    int stock=cannon?VcsLink.Ammo+VcsLink.Reserve:VcsIndirect.Available(m);
                    Text(8,115,155,info,Mint,13,TextAnchor.MiddleLeft,true);
                    Text(164,115,68,stock+"  RDS",stock>0?Bright:Amber,13,TextAnchor.MiddleRight,true);
                    if(loading)Box(0,101,240*Mathf.Clamp01(VcsIndirect.Progress(m)),3,Mint);
                }
                finally{GUI.matrix=old;}
                return;
            }
            if(Vcs.Aim>.1f||Vcs.Current.Sprint)return;
            var rect=VcsHands.Display;
            if(rect.width<=0)rect=new Rect(w*.5f+126,h-305,163,116);
            Box(rect.x-4,rect.y-4,rect.width+8,rect.height+8,ScreenBase);
            UI.Edge(new Rect(rect.x-4,rect.y-4,rect.width+8,rect.height+8),UI.P.Rule);
            GunMap(s,m,rect,true);
            Box(rect.x,rect.yMax-20,rect.width,20,Ink);
            Text(rect.x,rect.yMax-10,rect.width,VcsIndirect.Loaded(m)?VcsKit.KeyLabel(m,2)+"   MAP   /   READY":VcsKit.KeyLabel(m,2)+"   MAP   /   R   LOAD",Mint,11,TextAnchor.MiddleCenter,true);
        }
    }
}

