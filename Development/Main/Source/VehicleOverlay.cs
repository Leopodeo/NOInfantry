using System;
using UnityEngine;
using BepInEx.Configuration;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The labels and commands are shared with the bezel. The outside
        // controls are a reach layer on the existing HUD, never a second desk.
        static bool overlayPointer,overlaySuppressed;
        static readonly int[] hudSpans={4000,8000,15000,25000,40000,60000,80000};
        static ConfigEntry<int> mapMetres;
        static ConfigEntry<bool> headUp;
        static int observedSpan;
        static int hullPartsLost,hullPartCount;
        static float nextCondition;
        internal static void BindMap(ConfigFile config)
        {
            mapMetres=config.Bind("View","Vehicle map width",15000,
                new ConfigDescription("Vehicle chart width in metres. Comma and period step the range.",
                new AcceptableValueList<int>(hudSpans)));
            headUp=config.Bind("View","Vehicle map heading up",false,"Rotate the exterior chart with the chassis. The cab display stays north-up.");
        }
        static void BeginOverlaySeat()
        {
            ResetOverlay();FollowHull();
            observedSpan=mapMetres?.Value??15000;
            span=crewSpan=observedSpan;nextCondition=nextCandidate=0;
            hullPartCount=hullPartsLost=0;
            candidate=null;leadSubject=null;leadWeapon=null;
            overlaySuppressed=false;
        }
        static void StepScale(int delta)
        {
            int k=0;
            for(int i=1;i<hudSpans.Length;i++)
                if(Mathf.Abs(span-hudSpans[i])<Mathf.Abs(span-hudSpans[k]))k=i;
            int value=hudSpans[Mathf.Clamp(k+delta,0,hudSpans.Length-1)];
            if(mapMetres!=null&&value!=mapMetres.Value)mapMetres.Value=value;
            span=crewSpan=observedSpan=value;nextPaint=0;
        }
        static void ResetOverlay()
        {
            if(!overlayPointer)return;
            CancelPan();
            overlayPointer=false;safe=true;triggerKey=false;heldFireCard=0;
            if(mine?.Order?.Salvo?.Running==true)EndSalvo(mine,"CEASED");
            if(!console)CursorManager.SetFlag(Flag,false);
        }

        static Vector2 HudPointer()
        {
            var p=Input.mousePosition;
            return new Vector2(p.x,Screen.height-p.y)/VcsDismount.Scale;
        }
        const float ledge=22;
        static Rect FieldMap(float w,float h)
        {
            if(OpticActive)return SightMap(w,h);
            float side=overlayPointer?Mathf.Min(310,h*.39f):Mathf.Clamp(Mathf.Min(h*.279f,w*.176f),166,244);
            return new Rect(ledge,h-ledge-side,side,side);
        }
        static Rect SoftKey(int k,float w,float h)
        {
            // Fixed arrangement throughout the press, including a change
            // from FIRE to CEASE, so the pointer cannot fall onto an adjacent key.
            if(k<12)
            {
                int slot=keyRows[k],row=slot%6;
                return new Rect(w-ledge-304+154*(slot/6),h-ledge-172-(6-row)*37,150,35);
            }
            if(k<17)return new Rect(w*.5f-252+101*(k-12),57,97,29);
            if(k<24)return new Rect(w*.5f-316+91*(k-17),89,87,28);
            var map=FieldMap(w,h);
            if(k<27)return new Rect(map.x+(k==24?0:k==25?43:86),map.y-34,k==26?map.width-86:39,30);
            return new Rect(w-ledge-304+(k-27)*154,h-ledge-165,150,31);
        }
        static bool OverFireSwitch()
        {
            float s=VcsDismount.Scale;
            return overlayPointer&&SoftKey(8,Screen.width/s,Screen.height/s).Contains(HudPointer());
        }
        static bool MayUse(int i)
        {
            if(operatorPage&&OpticActive&&i==5)return sightBrowsing;
            if(i<12)return Available(i)&&!(TargetActive&&operatorPage&&(i==8||i==5||i==9));
            if(i==13)return mine.Weapons&&CurrentMount!=null;
            if(i==15)return OverlayTarget();
            if(i==24)return span>4000;
            if(i==25)return span<80000;
            if(i==27)return mine.Weapons&&mine.Mounts.Length>1&&!LaserStation(mine);
            if(i==28)return ManualStation&&Inventory;
            return true;
        }
        static void OverlayPress(int k)
        {
            if(!MayUse(k)){CabCue(denied:true);return;}
            if(k<12)
            {
                if(k==10)
                {
                    if(operatorPage)SetOperatorPage(false);
                    else {ResetOverlay();overlaySuppressed=true;}
                    return;
                }
                if(k==5&&operatorPage&&OpticActive){CenterBore(mine);CabCue();return;}
                if(k==9&&operatorPage){ChooseView(OpticActive?SeatViewMode:Sensor);return;}
                PressSwitch(k);
                return;
            }
            if(k<17){ChooseView(k-12);return;}
            if(k<24){SensorKey(k-17);return;}
            if(k==27){NextWeapon(1);return;}
            if(k==28){ToggleWeapons();return;}
            if(k==26)headUp.Value=!headUp.Value;
            else StepScale(k==24?-1:1);
            CabCue();
        }
        static float ChartBearing=>headUp?.Value==true?Heading(mine.Unit.transform.forward):0;
        static void FieldClick(Vector2 where,Rect map)
        {
            // Invert the rotation used by the exterior chart for both
            // observed contacts and points selected by the commander.
            var p=VcsHud.MapPoint(where-map.center,-ChartBearing);
            var pos=chart.center+p*(chart.width/map.width);
            if(ShowRear){CabCue(denied:true);return;}
            if((systemsPage||drivePage)&&TrackPage&&mine.Weapons&&FireDesk(mine)&&!RouteModifier)
                SetOperatorPage(true);
            ChartClick(pos);
        }
        static bool OverlayCommands()
        {
            if(mapMetres!=null&&mapMetres.Value!=observedSpan)
            {
                observedSpan=mapMetres.Value;span=crewSpan=observedSpan;nextPaint=0;
            }
            bool alt=Held(KeyCode.LeftAlt)||Held(KeyCode.RightAlt);
            if(!alt)overlaySuppressed=false;
            if(!Active||Door||Pending||console||seatVisible||transition>.002f||
                systems==null||DynamicMap.mapMaximized||VcsView.InMenu||Time.timeScale<=0)
            {ResetOverlay();return false;}
            if(Down(KeyCode.Comma)||Down(KeyCode.Period))
            {StepScale(Down(KeyCode.Comma)?-1:1);CabCue();}
            if(!alt||overlaySuppressed)
            {
                bool was=overlayPointer;
                ResetOverlay();return was;
            }
            if(!overlayPointer)
            {
                overlayPointer=true;stickPointer=false;safe=true;
                CursorManager.SetFlag(Flag,true);
            }
            if(Down(KeyCode.Backspace)){ResetOverlay();overlaySuppressed=true;return true;}
            float scale=VcsDismount.Scale,w=Screen.width/scale,h=Screen.height/scale;
            var at=HudPointer();
            var map=FieldMap(w,h);
            float scroll=Input.mouseScrollDelta.y;
            if(ShowRear)CancelPan();
            else if(MapInput(map,at,true,Input.GetMouseButtonDown(0),Input.GetMouseButton(0),scroll))return true;
            if(Mathf.Abs(scroll)>.01f)
            {
                if(map.Contains(at)||!OpticActive)StepScale(scroll>0?-1:1);
                else SensorKey(scroll>0?0:1);
            }
            if(!Input.GetMouseButtonDown(0))return true;
            for(int i=0;i<29;i++)
            {
                if(i>=17&&i<24&&!OpticActive)continue;
                if(!SoftKey(i,w,h).Contains(at))continue;
                OverlayPress(i);return true;
            }
            if(map.Contains(at))return true;
            // Outside the keys a click may select a reported track. It never
            // starts a shot, arms the weapon or sends a destination.
            if(mine.Weapons&&FireDesk(mine))
            {
                var u=PickReported(at,23,true);
                if(u)
                {
                    if(!operatorPage)SetOperatorPage(true);
                    if(operatorPage)ToggleTrack(u);
                }
            }
            return true;
        }

        static readonly string[] viewKeys={"TURRET","OPTIC","EXTERIOR","TARGET","CABIN"};
        static readonly string[] sensorKeys={"ZOOM +","ZOOM -","W / B","GAIN +","GAIN -","FILTER","DAY / IR"};
        static void DrawKeys(float w,float h)
        {
            var at=HudPointer();
            bool scope=OpticActive;
            Color32 bright=scope?lit:aqua,dim=scope?muted:subtle,
                line=scope?new Color32(169,207,146,69):dimLine,
                legend=scope?OptInk:ice,disabled=scope?new Color32(119,134,111,241):keyDim;
            var keyCorner=new Vector2(w-ledge-304,h-ledge-394);
            Tile(keyCorner.x,keyCorner.y-27,304,247,scope?darkGlass:new Color32(5,20,29,216));
            Tile(keyCorner.x,keyCorner.y-27,304,1,scope?line:fieldRule);
            Tile(keyCorner.x,keyCorner.y-27,26,2,bright);
            string page=operatorPage?DeskLabel:systemsPage?"SYSTEMS":drivePage?"DRIVE":"CREW";
            TypeAt(keyCorner.x+10,keyCorner.y-13,151,page,bright,12,TextAnchor.MiddleLeft,true);
            TypeAt(keyCorner.x+144,keyCorner.y-13,150,Title(mine.Role),dim,11,TextAnchor.MiddleRight,true);
            Tile(keyCorner.x+151.5f,keyCorner.y,1,218,line);
            for(int i=0;i<29;i++)
            {
                if(i>=17&&i<24&&!OpticActive)continue;
                if((i==27||i==28)&&!MayUse(i))continue;
                var r=SoftKey(i,w,h);
                bool enabled=MayUse(i),hover=r.Contains(at),live=false;
                string label,note="";
                Color32 tint=deckGreen;
                if(i<12)
                {
                    KeyText(i,enabled,out label,out note,out live,out tint);
                    if(i==10){label=operatorPage?"CLEAR FCS":"CLOSE";note="";}
                    if(i==5&&operatorPage&&scope){label="CENTER";note="ON GUN";tint=bright;live=false;}
                    if(i==9&&operatorPage){label=scope?"CABIN":"OPTIC";note=scope?"RETURN":"HAND OFF";}
                }
                else if(i<17)
                {
                    label=i==12&&mine.Role==VehicleSeat.Driver?"HATCH":viewKeys[i-12];
                    live=i==13?OpticActive:!OpticActive&&(i==12?TurretActive:i==14?ExteriorActive:i==15&&TargetActive);
                }
                else if(i<24){label=sensorKeys[i-17];live=i==23&&OpticThermal||i==19&&OpticThermal&&!OpticWhite;}
                else label=i switch{24=>"+",25=>"-",26=>headUp.Value?"HEADING UP":"NORTH UP",27=>"NEXT STORE",_=>"GUN   "+(mine.Input.AutoGun?"AUTO":"MANUAL")};
                if(scope)tint=tint.r>tint.g?alert:bright;
                var fg=enabled?(live||hover?tint:legend):disabled;
                if(i<12)
                {
                    bool warning=tint.r>tint.g&&enabled;
                    if(warning)fg=scope?alert:deckOrange;
                    if(hover||live)
                    {
                        Tile(r.x,r.y,r.width,r.height,warning?new Color32(102,74,40,164):scope?new Color32(77,102,57,(byte)(hover?200:140)):new Color32(28,92,93,(byte)(hover?211:107)));
                        Tile(r.x,r.y,2,r.height,fg);
                    }
                    Tile(r.x+8,r.yMax-1,r.width-16,1,line);
                    float pad=8;
                    bool wide=label.Length>=9||note.Length>=8;
                    bool both=wide&&!string.IsNullOrEmpty(note);
                    TypeAt(r.x+pad,r.center.y-(both?6:0),both?134:93,label,fg,12,TextAnchor.MiddleLeft,true);
                    if(!string.IsNullOrEmpty(note))
                        TypeAt(r.x+(both?pad:77),r.center.y+(both?7:0),both?134:65,note,
                            enabled?live?fg:dim:disabled,10,both?TextAnchor.MiddleLeft:TextAnchor.MiddleRight,true);
                    continue;
                }
                Tile(r.x,r.y,r.width,r.height,scope?hover?new Color32(63,84,48,240):darkGlass:hover?new Color32(22,72,81,238):new Color32(5,22,31,215));
                Tile(r.x+2,r.yMax-(live?2:1),r.width-4,live?2:1,live||hover?bright:line);
                CenterAt(r.center.x,r.center.y,r.width-5,label,fg,12);
            }
            Tile(at.x-6,at.y-1,13,2,deckInk);Tile(at.x-1,at.y-6,2,13,deckInk);
            Tile(at.x-5,at.y,11,1,bright);Tile(at.x,at.y-5,1,11,bright);
        }
    }
}


