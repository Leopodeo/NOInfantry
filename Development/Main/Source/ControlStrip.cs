using UnityEngine;

namespace NOInfantry.Squads
{
    // One small reference, packed into rows around the status instruments.
    // Read-only: never claims a cursor, a key or a GUI focus ID.
    internal static class VcsControlStrip
    {
        struct Item { internal string Key,Use; internal float KeyWidth,Width; }
        static readonly Item[] items=new Item[48];
        static readonly float[] widths=new float[48];
        static readonly int[] ends=new int[48];
        static readonly GUIContent content=new GUIContent();
        static GUIStyle face;
        static int count,rows,lastCount;
        static bool dirty=true;
        static float lastWidth;
        static bool lastScope;
        static float Width(string text){content.text=text;return Mathf.Ceil(face.CalcSize(content).x);}
        internal static void Add(string key,string use)
        {
            if(string.IsNullOrEmpty(key)||string.IsNullOrEmpty(use)||count>=items.Length)return;
            ref var it=ref items[count++];
            if(it.Key==key&&it.Use==use)return;
            it=new Item{Key=key,Use=use};dirty=true;
        }
        static void Wrap(float width,int size)
        {
            face.fontSize=size;rows=0;
            float line=0;
            for(int i=0;i<count;i++)
            {
                ref var it=ref items[i];
                it.KeyWidth=Mathf.Max(15,Width(it.Key)+7)+5;
                it.Width=it.KeyWidth+Width(it.Use)+17;
                if(line>0&&line+it.Width>width){ends[rows]=i;widths[rows++]=line;line=0;}
                line+=it.Width;
            }
            ends[rows]=count;widths[rows++]=line;
        }
        static void Label(float x,float y,float width,string text,Color ink)
        {
            content.text=text;GUI.color=ink;
            GUI.Label(new Rect(Mathf.Round(x),Mathf.Round(y),width,17),content,face);
        }
        static void Paint(float span,float bottom,bool scope)
        {
            if(count==0)return;
            if(face==null)face=new GUIStyle(GUI.skin.label){padding=new RectOffset(),margin=new RectOffset(),
                wordWrap=false,alignment=TextAnchor.MiddleLeft,clipping=TextClipping.Clip};
            var font=VcsInterface.ListFace;
            if(face.font!=font){face.font=font;dirty=true;}
            face.normal.textColor=Color.white;
            float scale=VcsDismount.Scale;
            var old=GUI.matrix;var tint=GUI.color;int depth=GUI.depth;
            try
            {
                GUI.depth=-36;GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
                float w=Screen.width/scale,h=Screen.height/scale;
                float available=Mathf.Max(190,Mathf.Min(w-20,span));
                if(dirty||lastWidth!=available||lastScope!=scope||lastCount!=count)
                {
                    Wrap(available,13);
                    if(rows>(scope?2:3))Wrap(available,12);
                    lastCount=count;lastScope=scope;lastWidth=available;dirty=false;
                }
                float y=h-bottom-rows*17;
                Color key=scope?new Color(.83f,.94f,.66f,.88f):new Color(.86f,.93f,.77f,.92f);
                Color ink=new Color(.91f,.93f,.89f,.8f);
                int start=0;
                for(int line=0;line<rows;line++)
                {
                    float x=(w-widths[line])*.5f;
                    GUI.color=new Color(.018f,.027f,.025f,.57f);
                    GUI.DrawTexture(new Rect(x,y,widths[line],17),Texture2D.whiteTexture);
                    x+=8;
                    for(int i=start;i<ends[line];i++)
                    {
                        ref var it=ref items[i];
                        GUI.color=key;
                        GUI.DrawTexture(new Rect(x,y+1,it.KeyWidth-5,15),Texture2D.whiteTexture);
                        face.alignment=TextAnchor.MiddleCenter;
                        Label(x,y,it.KeyWidth-5,it.Key,new Color(.035f,.055f,.05f,1));
                        face.alignment=TextAnchor.MiddleLeft;
                        Label(x+it.KeyWidth,y,it.Width-it.KeyWidth,it.Use,ink);
                        x+=it.Width;
                    }
                    y+=17;start=ends[line];
                }
            }
            finally{GUI.matrix=old;GUI.color=tint;GUI.depth=depth;}
        }
        static void LandingSight(Squad squad)
        {
            var cam=VcsView.Camera;
            if(!cam)return;
            var old=GUI.color;
            var matrix=GUI.matrix;
            try
            {
                GUI.matrix=Matrix4x4.identity;
                float scale=Mathf.Max(1f,Screen.height/1080f);
                float x=Screen.width*.5f,y=Screen.height*.5f;
                void Dot(float cx,float cy,float radius,Color color)
                {
                    GUI.color=color;
                    float r=radius*scale;
                    GUI.DrawTexture(new Rect(cx-r,cy-r,r*2,r*2),Texture2D.whiteTexture);
                }
                Dot(x,y,2.4f,new Color(0,0,0,.65f));
                Dot(x,y,1.3f,new Color(1,1,1,.93f));
            }
            finally{GUI.color=old;GUI.matrix=matrix;}
        }
        internal static void Draw()
        {
            if(Event.current.type!=EventType.Repaint||VcsDeath.Blocked||VcsView.InMenu||VcsCommand.Busy||Vcs.Roster||VcsPad.Wheel||VcsTactical.Open)return;
            var s=VcsLink.Local;bool pad=VcsPad.Last;
            float width=Screen.width/VcsDismount.Scale;
            count=0;
            if(GlideOrders.Active)
            {
                bool map=DynamicMap.mapMaximized;
                Add(pad?"D-pad up":map?"RMB":"MMB",map?"Redirect squad LZ":"Set squad LZ at dot");
                if(VcsInterface.LiveControls&&!map)
                {
                    Add(pad?"RB+View":Vcs.ReturnKey,"Release");
                    Add(pad?"View":"Ctrl+Tab",pad?"Squad":"Switch");
                    Add(VcsInterface.KeyText,"Orders");
                }
                if(!map)LandingSight(s);
                Paint(width-650,6,false);return;
            }
            if(!VcsInterface.LiveControls||DynamicMap.mapMaximized||!VcsView.Active)return;
            if(VcsVehicle.Active)
            {
                VcsVehicle.CrewReference(pad);
                Paint(width-(VcsVehicle.OpticActive?80:638),4,VcsVehicle.OpticActive);
                return;
            }
            if(!s||(uint)VcsLink.Index>=s.Members.Length)return;
            var m=s.Members[VcsLink.Index];
            // These dedicated screens carry their own persistent control labels.
            if(VcsCannonLoad.Active||VcsDirectLoad.Active||VcsHowitzer.Active||VcsFirePanel.Open)return;
            if(VcsScout.Open)
            {
                // The receiver already labels launch, return and sensor mode.
                if(!VcsFpv.Live(s))return;
                Add(pad?"RS":VcsKit.DroneKey,"Close");
                Add(pad?"RT/LT":"W/S",VcsFpv.WingTeam(s)?"Power/glide":"Thrust");Add(pad?"RS X":"A/D","Yaw");
                Add(pad?"LS X":"Mouse X","Roll");Add(pad?"RS Y":"Mouse Y","Pitch");
                Add(pad?"Hold RB":"Hold X","Discard");
                Add(pad?"Y":"N","Thermal");
                Paint(width-430,4,false);return;
            }
            bool ads=VcsLean.AdsQ;
            if(!ads||VcsInterface.Key!=KeyCode.Q)Add(VcsInterface.KeyText,"Orders");
            else if(!pad&&!VcsKit.Crew(m))Add(VcsKit.Optical?"Q":"Q / E",VcsKit.Optical?"Lean left":"Lean");
            if(!pad&&TacticalInput.FootRoster)Add("Tab","Squad");
            Add(pad?"View":"Ctrl+Tab",pad?"Squad":"Switch");
            if(VcsDismount.InSeat)
            {
                // Cabin actions have their own contextual keycaps above this strip.
                if(VcsTransit.Supported)Add(pad?"X":"F",VcsTransit.Cabin(s,VcsLink.Index)?"Sit":"Stand");
                Add(pad?"Y":VcsSettings.SeatLabel,"Seats");
                if(!pad){if(VcsJourney.OtherPilot)Add("MMB","Ping cabin");Add("Alt","Handset");Add("U","Transport");if(VcsJourney.JumpOption)Add("P","Drop");}
            }
            else if(VcsTransit.OnFoot(s,VcsLink.Index))
            {
                bool fixedPort=FieldOperators.Detached(m)&&VcsFortification.Is(FieldOperators.For(m)?.Field);
                if(VcsMotorcycle.Active)
                {
                    Add(pad?"X":"R","Ignition");Add(pad?"Hold X":"E","Dismount");
                    Add(pad?"RT":"Space","Brake");
                }
                // A fixed port already shows its own station controls in KitHint.
                // Keep the command shortcuts, without advertising on-foot actions.
                else if(!fixedPort)Foot(s,m,pad);
                if(s.Mode==SquadMode.Ground&&!fixedPort)
                {
                    if(pad||TacticalInput.FollowLabel!="")Add(pad?"D-left":TacticalInput.FollowLabel,VcsFollow.Active(s)?"Resume":"Follow");
                    Add(pad?"D-down":"H","Hold");
                    if(!VcsMotorcycle.Active)Add(pad?"Hold LB":"Hold MMB","Orders wheel");
                }
            }
            Add(pad?"RB+View":Vcs.ReturnKey,"Release");
            Paint(width-560,5,false);
        }
        static void Foot(Squad s,Member m,bool pad)
        {
            if(pad)Add("RB","Loadout");
            if(VcsOrders.Nearby)Add(pad?"Hold X":"E",VcsOrders.BoardHint);
            if(FieldOperators.Detached(m)||VcsKit.Nearby)Add(pad?"Hold X":"F",FieldOperators.Detached(m)?"Leave gun":"Crew gun");
            if(VcsKit.KeyNumber(m,VcsKit.Count)>0)Add(pad?"RS":VcsKit.KeyLabel(m,VcsKit.Count),"Drone");
            if(VcsKit.Optical)
            {
                Add(pad?"LT":"Wheel","Zoom");Add(pad?"RT":"LMB",VcsKit.Slot==3?"3 rounds":"Mark");
                if(!pad){if(VcsKit.Slot==3)Add("Shift+LMB","Artillery mark");Add("E","Select");Add("X","Clear");}
                Add(pad?"D-right":"L","Laser");Add(pad?"Y":"N","Air support");
            }
            else if(VcsKit.Slot==5)
            {
                if(VcsRepairs.Project(s,out var job))
                {
                    if(job.Recipe==EngineeringWork.RepairIndex&&!pad)Add("X","Cancel repair");
                }
                else if(VcsRepairs.Recent(s))
                {
                    if(VcsRepairs.Problem==null)Add(pad?"RT":"LMB","Repair");
                }
                else{Add("Wheel","Project");Add(pad?"RT":"LMB","Build");}
            }
            else if(VcsKit.Slot>=6){Add(pad?"LT":"RMB","Short throw");Add(pad?"B":"X","Cancel");}
            else if(VcsKit.Slot==1&&m.Secondary is DemolitionWeapon)
            {
                Add(pad?"RT":"Hold LMB","Place");Add(pad?"LT+RT":"Shift+LMB","Timed");
                Add(pad?"X":"R","Detonate");
            }
            else if(VcsKit.Slot==2&&VcsKit.PanelCapable(m))
            {
                bool gun=VcsCannon.Station(m,2);
                Add(pad?"Y":VcsKit.KeyLabel(m,2),gun?"Indirect fire":"Fire control");
                if(!gun)Add(pad?"X":"R","Load round");
                else if(!pad){Add(VcsKit.KeyLabel(m,1),"ATGM");if(VcsTools.Marked)Add("Shift+LMB","Spotted shot");}
                Add("X","Cease fire");
            }
            else if(VcsCannon.Station(m,1))Add(pad?"Y":VcsKit.KeyLabel(m,2),"Cannon");
            else if(!pad)
            {
                if(VcsKit.Dual)Add(VcsInterface.SightLabel,VcsKit.TopDot?"Prism":"Top dot");
                if(VcsKit.Tube&&!VcsKit.TopDot)Add("Wheel","Zoom");
                if(VcsThermal.Active){Add("P","Polarity");Add("−/+","Gain");Add("\\","Filter");Add("Alt","Controls");}
            }
            if(!pad)
            {
                if(VcsSettings.MapInset&&!VcsKit.Zoomed&&!VcsThermal.Active&&!VcsView.Blocked)
                {Add(", / .","Map scale");Add("Home","Map orientation");}
                if(!VcsKit.Optical&&VcsKit.Available(m,3))Add("B","Binoculars");
                if(VcsKit.Available(m,4)&&VcsKit.Slot!=4)Add("V","Scope");
                if(VcsKit.Available(m,5)&&VcsKit.Slot!=5)Add(VcsKit.KeyLabel(m,5),"Build");
                if(!FieldOperators.Detached(m)&&VcsKit.Slot<6)Add("G","Frag / smoke");
                if(VcsKit.Available(m,1)&&VcsKit.Slot==0)Add(VcsKit.KeyLabel(m,1),VcsKit.Name(m,1));
                if(s.Mode==SquadMode.Ground){Add("MMB","Ping / focus");Add("U","Transport");Add("Hold J","Treat");Add("K","Drag");}
            }
        }
    }

    internal static partial class VcsVehicle
    {
        internal static void CrewReference(bool pad)
        {
            if(mine==null||Pending)return;
            void Key(string key,string label)=>VcsControlStrip.Add(key,label);
            Key(VcsInterface.KeyText,"Orders");
            if(TargetActive){Key("L","Return from observation");Key(pad?"RB+View":Vcs.ReturnKey,"Release");return;}
            if(!console)
            {
                bool weapons=mine.Stabilized&&!Door&&(peeking||SeatDrag||ChaseLook&&mine.Order!=null);
                if(pad)Key("Y","Seat");
                else if(!weapons||mine.Weapons)Key(VcsSettings.SeatLabel,weapons?"Weapon":"Seat");
            }
            if(Door)Key(pad?"B":"E","Bench");
            else
            {
                Key(pad?"Hold X":"F",console?"Return":"Panel");
                if(console)
                {
                    Key(pad?"D-pad":"LMB","Select");Key(pad?"A":"Drag","Operate");
                    if(!pad)Key("Wheel","Zoom");
                }
                else
                {
                    if(!pad)Key("Alt","Controls");
                    Key(pad?"View":"C","Chase");Key(pad?"RS":"V",peeking||inside&&SeatDrag?"Zero":inside?"Roof":"Cabin");
                    if(!pad){Key("L","Target cam");Key("Home","Center");}
                    if(mine.Helm)Key(pad?"D-down":"H","Driver AI");
                    if(ManualStation)
                    {
                        if(!pad){Key("G","Gunner AI");if(CanMarkPoint)Key("R","Mark");}
                        if(!peeking&&!pad&&(inside||ChaseLook))Key("Hold LMB","Slew");
                        if(inside||peeking||ChaseLook)Key(pad?"LB":"E","Lock / clear");
                    }
                    if(mine.Stabilized)Key(pad?"LT":"RMB",peeking?"Exit optic":"Optic");
                    if(!pad&&TurretActive&&!SeatDrag)Key("N","NVG");
                    if(OpticActive||SeatDrag||inside&&ManualStation)
                    {
                        Key(pad?"LS":"N","Thermal");
                        if(!pad&&(OpticActive||SeatDrag)){Key("P","Polarity");Key("−/+","Gain");Key("\\","Filter");}
                    }
                    if(!pad)Key("Wheel","Zoom");
                }
                if(mine.Weapons&&mine.Mounts.Length>1&&!LaserStation(mine)&&!pad)Key("1–"+(mine.Mounts.Length>=10?"0":mine.Mounts.Length.ToString()),"Weapon");
                if(SpaceFireMode)Key(pad?"RT":"Space","Fire");
                if(mine.Order!=null||volleyActive)Key(pad?"RB+B":"X",volleyActive?"Cease":"Clear");
                if(mine.Borrowed)Key(pad?"B":"Shift+E","Leave");
            }
            Key(pad?"RB+View":Vcs.ReturnKey,"Release");
        }
    }
}
