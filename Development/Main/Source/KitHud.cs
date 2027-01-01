using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static Texture2D lens;
        static Unit moving;
        static GlobalPosition waypoint;
        static float closing,previousDistance,sample;
        static readonly Color Shade=new Color32(4,8,11,255);
        internal static void ClearScope()
        {
            ClearRifleSight();VcsOpticalGlass.Clear();
            VcsRangeScale.Clear();
            if(glints)Object.Destroy(glints);glints=null;
            ResetStatus();DestroyDisplay();if(symbols)Object.Destroy(symbols);symbols=null;
            if(rangeRing)Object.Destroy(rangeRing);rangeRing=null;
            if(lens)Object.Destroy(lens);
            lens=null;moving=null;
        }
        // Measure progress to this particular waypoint, not airspeed or the
        // vehicle's speed across the ground while orbiting / holding short.
        internal static string Estimate(Unit unit,GlobalPosition mark,Vector3 delta,float initial)
        {
            float distance=delta.magnitude,now=Time.time,elapsed=now-sample;
            if(moving!=unit||(waypoint-mark).sqrMagnitude>4||elapsed<0||elapsed>2.5f)
            {
                moving=unit;waypoint=mark;sample=now;previousDistance=distance;
                closing=Mathf.Max(0,initial);
            }
            else if(elapsed>=.4f)
            {
                float progress=(previousDistance-distance)/elapsed;
                float gain=1-Mathf.Exp(-elapsed*(progress<.2f?2.8f:1.55f));
                closing=Mathf.Lerp(closing,Mathf.Clamp(progress,0,350),gain);
                previousDistance=distance;sample=now;
            }
            int seconds=distance<4?0:closing<.32f?-1:Mathf.CeilToInt(distance/closing);
            string eta=seconds<0?"--:--":seconds>5999?">99 min":$"{seconds/60}:{seconds%60:00}";
            return "ETA "+eta+"   /   "+(distance<1000?$"{distance:0} m":$"{distance/1000f:0.0} km");
        }
        static string FollowKey(Squad s)=>s&&s==VcsLink.Local?
            TacticalInput.FollowLabel==""?"":TacticalInput.FollowLabel+(VcsFollow.Active(s)?"   Resume     ":"   Follow     "):"";
        internal static string RangeLabel()
        {
            VcsKit.ReadLens();
            return VcsKit.Measured?$"{VcsKit.Range:0} m":"— m";
        }
        // The door has a vehicle HUD, but a borrowed personal weapon keeps
        // the infantry reticle. Never display a ground reading in flight.
        internal static void DoorOptic(float width,float height,float distance)
        {
            if(style==null)style=new GUIStyle(GUI.skin.label)
                {padding=new RectOffset(),clipping=TextClipping.Clip,wordWrap=false};
            float oldW=w,oldH=h;
            try
            {
                w=width;h=height;
                Scope(distance>0?$"{distance:0} m":"— m");
            }
            finally{w=oldW;h=oldH;}
        }
        static bool Sights(Squad s)
        {
            var m=s.Members[VcsLink.Index];
            bool launcher=VcsKit.Secondary||VcsKit.Slot==2&&FieldOperators.For(m)?.Field?.Kind==2;
            bool etched=VcsKit.Slot==2&&VcsDirectLoad.Station&&
                VcsDirectLoad.Kind==VcsRecoilless.FeedKind&&Vcs.Aim>.94f;
            bool ocular=VcsKit.Tube&&Vcs.Aim>.80f;
            if(!ocular&&VcsKit.Zoomed)Scope();
            else if(etched)
            {
                // The VR-96 has a modelled eyepiece and a physical range ladder.
                // Leave both visible through its 4x coating.
                Coating(w*.5f,h*.5f,h*.344f);
                VcsReticle.ScopeCentre(w*.5f,h*.5f,h,false);
                GlassNumbers(w*.5f,h*.732f,RangeLabel());
            }
            var transform=GUI.matrix;
            try
            {
                GUI.matrix=Matrix4x4.identity;
                VcsDatalink.Draw(s);
                if(launcher)VcsLauncher.Draw(s,VcsLink.Index);
            }
            finally{GUI.matrix=transform;}
            if(VcsTools.Marked&&VcsView.Camera)
            {
                var pixel=VcsView.Camera.WorldToScreenPoint(VcsTools.Mark.ToLocalPosition());
                var p=VcsOpticalGlass.Project(new Vector2(pixel.x*w/Screen.width,h-pixel.y*h/Screen.height),w,h);
                float k=h/Screen.height;
                float r=(p-(VcsRifleGlass.Active?VcsRifleGlass.Center*k:new Vector2(w*.5f,h*.5f))).magnitude;
                float clip=VcsRifleGlass.Active?Mathf.Max(0,VcsRifleGlass.Radius*k-17):h*.40f;
                if(pixel.z>0&&(!VcsKit.Zoomed||r<clip)&&p.x>15&&p.y>15&&p.x<w-15&&p.y<h-110)
                {
                    Box(p.x-5,p.y-17,10,2,Amber);Box(p.x-1,p.y-17,2,10,Amber);
                    Box(p.x-6,p.y-18,12,1,Shade);
                }
            }
            // The glowing aiming mark must remain on top of a coincident datalink symbol.
            if(ocular)RifleReticle();
            return ocular||VcsKit.Zoomed||launcher||etched;
        }
        // Keep the entire HUD usable on cores predating the optional meter.
        delegate bool BuildMeter(EngineeringWork work,out int index,out bool building,out float fraction,out int seconds);
        static readonly BuildMeter readBuildMeter=FindMeter();
        static BuildMeter FindMeter()
        {
            var method=typeof(EngineeringWork).GetMethod("ReadBuildMeter",System.Reflection.BindingFlags.Static|
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public);
            return method==null?null:System.Delegate.CreateDelegate(typeof(BuildMeter),method,false) as BuildMeter;
        }
        static void KitPanel(Squad s)
        {
            var m=s.Members[VcsLink.Index];byte slot=VcsKit.Slot;
            int projectIndex=0,secondsLeft=0;
            bool onSite=false;
            float completed=0;
            bool building=readBuildMeter!=null&&SupportTeams.Engineer(s.Spec)&&s.TryGetComponent<EngineeringWork>(out var work)&&
                readBuildMeter(work,out projectIndex,out onSite,out completed,out secondsLeft)&&EngineerRecipes.Valid(projectIndex);
            EngineeringWork.Project repair=default;
            bool repairing=projectIndex==EngineeringWork.RepairIndex&&VcsRepairs.Project(s,out repair)&&repair.Recipe==EngineeringWork.RepairIndex;
            int percent=Mathf.FloorToInt(completed*100);
            var a=FieldOperators.For(m);
            if(heldStore!=slot){heldStore=slot;enteredKit=Time.unscaledTime;}
            bool kit=VcsKit.Shown&&!VcsKit.Zoomed&&(!VcsInterface.Quiet||Time.unscaledTime-enteredKit<1.6f);
            int rows=0;
            if(kit)
            {
                var issued=VcsKit.Numbers(m);
                rows=issued.Count;
                Stores(s,m,issued,slot,h-96);
            }
            if((building||repairing)&&slot!=5)
            {
                float top=h-126-(kit?(VcsInterface.Section?rows*21:17):0);
                ShadeUnder(w-279,top-16,274,40);
                Caption(w-259,top,180,repairing?(onSite?"Repairing":"Repair · within 18 m"):EngineerRecipes.Names[projectIndex],Bright,13);
                Caption(w-85,top,62,onSite?percent+"%":"To site",Mint,13,TextAnchor.MiddleRight);
                Box(w-259,top+12,236,4,GlassBlack);
                if(onSite)Box(w-259,top+13,236*completed,2,Mint);
            }
            bool reload=VcsLink.Reloading;
            bool barrelMissile=slot==1&&CannonRules.IsLauncher(m);
            string label=VcsKit.Name(m,slot);
            string state=VcsKit.DrawTime>0?"EQUIPPING":reload?"RELOADING":Vcs.Current.Sprint?"SPRINT":
                Vcs.Current.Prone?"PRONE":Vcs.Current.Crouch?"CROUCHED":Vcs.Current.Aim?"SIGHTED":"STANDING";
            string count=VcsLink.Ammo.ToString("00"),detail="/  "+VcsLink.Reserve+"   RES";
            bool warn=reload||VcsLink.Ammo<=0;
            if(VcsKit.Optical)
            {
                count=$"{VcsKit.Magnification:0}×";detail=RangeLabel();warn=false;
                state=VcsTools.Marked?"MARK SAVED":slot==3?"FIRE SUPPORT":"OBSERVING";
            }
            else if(slot>=6)
            {
                int left=VcsGrenades.Count(m,slot);
                warn=left==0;
                count=left.ToString("00");detail=slot==6?"FRAG":VcsGrenadeRules.HudTint(VcsGrenades.Tint);
                state=warn?"EMPTY":VcsGrenades.Charging?"RELEASE":"READY";
                if(VcsGrenades.Charging)
                {
                    VcsGrenades.Preview(m,w,h);
                }
            }
            else if(slot==5&&(repairing||VcsRepairs.Recent(s)&&VcsRepairs.Target))
            {
                var target=repairing?repair.Target:VcsRepairs.Target;
                string problem=repairing?null:VcsRepairs.Problem;
                string hint=repairing?(onSite?"Repairing part   /   "+percent+"%":"Move within 18 m")+
                    (VcsPad.Last?"   /   Orders to cancel":"   /   X   Cancel"):
                    problem??(VcsPad.Last?"RT   Repair":"LMB   Repair");
                float top=h*.62f;
                ShadeUnder(w*.5f-210,top-16,420,52);
                Caption(w*.5f-202,top,404,hint,problem==null?Mint:Amber,14,TextAnchor.MiddleCenter);
                Caption(w*.5f-202,top+19,404,VcsRepairs.Description(s,target),Bright,13,TextAnchor.MiddleCenter);
                label="FIELD REPAIR";count=SupportTeams.Materials(s).ToString();detail="SUPPLIES";
                state=repairing?(onSite?"REPAIR   /   "+secondsLeft+" s":"TO REPAIR SITE"):"ENGINEER KIT";
                warn=false;
            }
            else if(slot==5)
            {
                int i=building?projectIndex:VcsKit.Recipe;
                if(!building&&VcsTools.PreviewVisible)
                {
                    float top=h*.62f;
                    string hint=VcsTools.PreviewProblem??(VcsPad.Last?"RT   Build":"LMB   Build");
                    ShadeUnder(w*.5f-194,top-16,388,52);
                    Caption(w*.5f-182,top,364,hint,VcsTools.PreviewProblem==null?Mint:Danger,14,TextAnchor.MiddleCenter);
                    Caption(w*.5f-182,top+19,364,EngineerRecipes.Names[i]+(VcsPad.Last?"":"    /    Wheel   Change"),Bright,13,TextAnchor.MiddleCenter);
                }
                int materials=SupportTeams.Materials(s);
                label=EngineerRecipes.Names[i].ToUpperInvariant();count=materials.ToString();
                detail=building?"SUPPLIES":"/ "+EngineerRecipes.Costs[i]+"   REQUIRED";
                warn=materials<EngineerRecipes.Costs[i];
                state=building?onSite?percent+"%   /   "+secondsLeft+" s":"MOVING TO SITE":
                    $"{EngineerRecipes.Seconds[i]:0} s   ON SITE";
            }
            else if(slot==1&&m.Secondary is DemolitionWeapon)
            {
                bool valid=VcsKit.CanPlant&&VcsLink.Ammo>0;
                warn=!valid&&VcsCharges.Count==0;
                label=((DemolitionWeapon)m.Secondary).Special?(VcsKit.Timed?"SADM  TIMED":"SADM  REMOTE"):VcsKit.Timed?"TIMED CHARGE":"REMOTE CHARGE";
                detail=VcsCharges.Count+"   DEPLOYED";
                state=VcsKit.DrawTime>0?"EQUIPPING":VcsKit.Planting>=1?"RELEASE":
                    VcsKit.Planting>0?"PLACING":VcsLink.Ammo<=0?"EMPTY":VcsKit.Surface??"AIM";
                if(VcsKit.Shown&&VcsKit.DrawTime<=0&&VcsKit.Planting<1&&VcsLink.Ammo>0)
                {
                    float mid=w*.5f,baseY=h*.5f+47;
                    Box(mid-64,baseY-11,128,22,Ink);
                    Center(mid,baseY,VcsKit.Surface??"AIM",valid?Mint:Amber,12);
                    Box(mid-64,baseY+11,128*VcsKit.Planting,2,Mint);
                }
            }
            else if(slot==2||barrelMissile)
            {
                if(a!=null&&a.Field)
                {
                    state=a.Returning?"LEAVING":!a.Ready?"JOINING":a.Slot!=0?"ASSISTING":a.Field.CanFire?"GUNNER":"WAITING";
                    detail=$"{a.Field.ReadyCrew}/{a.Field.RequiredCrew}   CREW";
                    if(a.Ready&&!a.Returning&&VcsFortification.Is(a.Field))
                        state=s.HoldFire||a.Field.HoldFire?"HOLD FIRE":!a.Field.CanFire?"WAITING":
                            !VcsFortification.Selected(m)?"ASSISTING":reload?"RELOADING":VcsLink.Ammo==0?"EMPTY":"GUNNER";
                }
                else if(m.Role==Role.MachineGun&&(s.Spec.Key=="MG_TEAM"||VcsRecoilless.Is(s)))
                {
                    var driver=VcsMotor.Driver(m);
                    state=s.HoldFire?"HOLD FIRE":VcsTube.Preparing?"DEPLOYING":s.HasDestination?"ON THE MOVE":
                        !s.DugIn||s.WalkingSpeed>.02f||driver!=null&&(driver.Velocity.sqrMagnitude>.015f||Time.time<driver.SteadyAt)?
                        "DEPLOYING":reload?"RELOADING":VcsLink.Ammo<=0?"EMPTY":"DEPLOYED";
                }
                else state=reload?"RELOADING":s.DugIn&&!s.HasDestination?"DEPLOYED":"DEPLOYING";
                if(VcsKit.Indirect(m))
                {
                    int remaining=a==null?MortarOrders.PointRounds(s):0;
                    if(remaining>0)detail=$"{remaining}   TO FIRE";
                    else if(IndirectFire.HasOrders(a?.Field?.Vehicle??s.Vehicle))detail="MISSION";
                }
            }
            if(VcsCannon.Station(m,slot)&&VcsCannon.For(m) is VcsCannon.Cycle breech)
            {
                int stock=VcsLink.Ammo+VcsLink.Reserve;
                count=stock.ToString("00");warn=!VcsCannonLoad.Ready;
                int assistants=VcsCannonCrew.Ready(m);
                if(slot==2||breech.Spent||!breech.Matches(slot)||breech.Recovery>0)
                {
                    detail=assistants==0?"SOLO":assistants+"   ASSIST";
                    state=!breech.Deployed?"DEPLOYING":s.HoldFire?"HOLD FIRE":stock<=0?"EMPTY":
                        breech.QueuedPoint?"MISSION":!breech.Matches(slot)?"CHANGE ROUND":
                        breech.Open?"RELOAD":breech.Recovery>0?"LOADED":warn?"CYCLING":"READY";
                }
            }
            if(slot==2&&VcsDirectLoad.Station&&VcsDirect.For(m) is VcsDirect.Feed feed)
            {
                warn=!feed.Ready;
                state=feed.Exhausted?"EMPTY":feed.Open?"SERVICE":feed.Recovery>0?"LOADED":
                    feed.Waiting?"CYCLING":feed.Ready?"READY":"WAITING";
                if(feed.Kind==VcsRecoilless.FeedKind)
                {
                    count=(VcsLink.Ammo+VcsLink.Reserve).ToString("00");
                    detail=Vcs.Aim>.8f?"4×   /   HEAT":"ROUNDS";
                    if(feed.Open)state="LOAD";
                }
            }
            if(slot==2&&VcsKit.FireScreen(m))
            {
                int rounds=VcsIndirect.Available(m);
                count=rounds.ToString("00");warn=rounds==0;detail=VcsIndirect.Active(m)?
                    VcsIndirect.Remaining(m)+"   PENDING":"ROUNDS";
            }
            var weapon=slot==1&&m.Role==Role.Grenadier?m.Secondary as Gun:
                (slot==0||slot==2)?m.Weapon as Gun:null;
            if(slot==2&&a!=null&&a.Field)weapon=VcsFortification.Is(a.Field)?VcsFortification.Selected(m):a.Field.Gun;
            int capacity=weapon?F.Get<int>(weapon,"magazineCapacity"):0;
            if(slot==1&&m.Secondary is DemolitionWeapon demo)capacity=demo.GetFullAmmo();
            float fraction=capacity>0?Mathf.Clamp01((float)VcsLink.Ammo/capacity):1f;
            if(slot>=6){capacity=0;fraction=VcsGrenades.Charging?VcsGrenades.Power:warn?0:1;}
            if(slot==5&&(building||repairing))fraction=completed;
            else if(VcsKit.DrawTime>0)fraction=1-VcsKit.DrawTime;
            else if(reload&&weapon)fraction=VcsFortification.Is(a?.Field)?VcsFortification.Progress(m,weapon):Mathf.Clamp01(weapon.GetReloadProgress());
            if(slot==2&&VcsDirectLoad.Station&&VcsDirect.For(m) is VcsDirect.Feed service&&service.Open)
            {
                capacity=0;fraction=(service.Stage+service.Progress/255f)*.25f;
            }
            if(slot==2&&VcsKit.FireScreen(m))
            {
                capacity=0;
                fraction=VcsIndirect.Loading(m)?VcsIndirect.Progress(m):VcsIndirect.Loaded(m)?1f:0;
                state=VcsIndirect.Loading(m)?"LOADING":VcsIndirect.Loaded(m)?"LOADED":VcsIndirect.Active(m)?"AWAITING LOAD":state;
            }
            int airborne=slot==2&&VcsKit.FireScreen(m)?VcsIndirect.InFlight(m):0;
            ReadWeapon(m,slot,label,count,detail,state,warn,reload,fraction,capacity,airborne);
        }
        static string KitHint(Squad s,out bool specialist)
        {
            var m=s.Members[VcsLink.Index];var a=FieldOperators.For(m);
            // Crew, demolition, optics and construction use contextual controls.
            // Retain them even after the initial movement and sight tips expire.
            specialist=a!=null||VcsKit.Slot>=1&&VcsKit.Slot<=5||VcsTube.Preparing;
            if(VcsTube.Preparing)return VcsPad.Last?"Deploying    B   Cancel":"Deploying    X   Cancel";
            if(!FieldOperators.Detached(m)&&VcsDirect.CanInput(m,VcsKit.Slot)&&VcsTube.NeedsHold(s))
                return VcsPad.Last?"RT   Deploy weapon":"LMB   Deploy weapon";
            if(a!=null&&VcsFortification.Is(a.Field))return VcsFortification.Hint(m,a);
            if(a!=null&&!a.Returning&&a.Field&&a.Ready&&a.Slot==0&&!a.Field.Operating)
                return (s.HoldFire?"Squad holding fire":$"Waiting for crew  {a.Field.ReadyCrew}/{a.Field.RequiredCrew}")+
                    (VcsPad.Last?"    Hold X   Leave":"    F   Leave");
            if(VcsKit.Slot==2&&VcsDirectLoad.Station&&VcsDirect.For(m) is VcsDirect.Feed feed)
            {
                if(feed.Exhausted)return "Out of ammunition";
                if(feed.Kind==VcsRecoilless.FeedKind)
                {
                    if(feed.Open)return VcsPad.Last?"X   Load HEAT":"R   Load HEAT";
                    if(!feed.Waiting)return VcsPad.Last?"LT   4× sight    RT   Fire":"RMB   4× sight    LMB   Fire";
                }
                if(feed.Open)return VcsPad.Last?"X    Service station":"R    Service station";
                if(feed.Recovery>0)return $"Loaded    /    Next shot in {feed.Recovery:0.0} s";
                if(feed.Waiting)return "Cycling";
                if(feed.Kind==2)return VcsPad.Last?"LT   Track    RT   Launch    X hold   Leave":"RMB   Track      LMB   Launch      F   Leave";
                if(feed.Changed)return VcsPad.Last?"X   Check feed    RT   Fire":"R   Check feed      LMB   Fire";
            }
            if(VcsCannon.Station(m,VcsKit.Slot))
            {
                var b=VcsCannon.For(m);
                if(b==null||!b.Deployed||VcsTube.NeedsHold(s))return VcsPad.Last?"RT   Deploy gun":"LMB   Deploy gun";
                if(b.QueuedPoint)return "X   Cancel mission";
                if(b.Open||!b.Matches(VcsKit.Slot))return VcsPad.Last?"X   Work the breech":"R   Work the breech";
                if(b.Spent)return "Breech cycling";
                if(b.Recovery>0)return $"Loaded    /    Next shot in {b.Recovery:0.0} s";
                if(VcsPad.Last)return VcsKit.Slot==1?"LT   Track    RT   Launch":"LT   Sight    RT   Fire    Y   Plot";
                return VcsKit.Slot==1?"RMB   Track      LMB   Launch      "+VcsKit.KeyLabel(m,2)+"   Cannon":
                    VcsKit.KeyLabel(m,2)+"   Indirect fire     RMB   Sight"+
                    (VcsKit.Available(m,1)?"     "+VcsKit.KeyLabel(m,1)+"   ATGM":"");
            }
            if(VcsKit.Slot==1&&m.Secondary is DemolitionWeapon)
            {
                if(VcsKit.Planting>0&&VcsKit.Planting<1)return VcsPad.Last?
                    "Release RT   Cancel":"Release LMB or X   Cancel";
                if(VcsLink.Ammo<=0&&VcsCharges.Count>0)return VcsPad.Last?"Tap X   Trigger all":"R   Trigger all";
                return VcsPad.Last?"Hold RT   Plant     LT + RT   Timed     Tap X   Trigger":
                    "Hold LMB   Plant     Shift + LMB   Timed     R   Trigger";
            }
            if(VcsPad.Last)
            {
                if(VcsKit.Slot==3)return "RT   Fire support     LT   Zoom     D-right   Laser";
                if(VcsKit.Optical)return "RT   Mark     LT   Zoom     Y   Air support";
                if(VcsKit.Slot==2&&VcsKit.FireScreen(m))return VcsIndirect.Active(m)?
                    "X   Load round      Y   Fire control":"Y   Fire control";
                if(VcsKit.Slot>=6)return "Hold RT   Throw      LT   Short toss";
                if(VcsKit.Nearby||VcsOrders.Nearby)return VcsKit.Nearby?"Hold X   Crew emplacement":"Hold X   "+VcsOrders.BoardHint;
                return VcsSettings.Compact?"":"LB   Commands      RB   Kit      VIEW   Squad";
            }
            if(a!=null)
            {
                if(a.Returning)return "Rejoining squad";
                if(!a.Ready||a.Slot!=0)return "F   Return crew to squad";
                if(a.Field&&a.Field.Kind==3)return VcsKit.KeyLabel(m,2)+"   Gun display     R   Load     F   Leave";
                return "F   Leave station";
            }
            if(VcsKit.Slot==3)return "LMB   3 rounds     Shift + LMB   Artillery mark     RMB   Zoom";
            if(VcsKit.Optical)return "RMB   Zoom     LMB   Mark     X   Clear";
            if(VcsKit.Slot==2&&VcsKit.Indirect(m))return VcsTube.NeedsHold(s)?VcsKit.KeyLabel(m,2)+"   Deploy and open fire control":
                VcsKit.FireScreen(m)?VcsIndirect.Loading(m)?"Clear of tube     X   Cancel":
                VcsIndirect.Loaded(m)?"Round staged    /    Waiting for clearance    X   Cancel":
                VcsIndirect.Active(m)?$"R   Load and fire     {VcsIndirect.Remaining(m)} remaining     X   Cancel":
                VcsKit.KeyLabel(m,2)+"   Fire control     LMB   Open display":"LMB   Fire mission     X   Cancel";
            if(VcsKit.Slot>=6)return "Hold LMB   Throw     RMB   Short toss     X   Cancel";
            if(VcsKit.Slot==5)return "";
            if(VcsKit.Nearby)return "F   Crew emplacement";
            if(VcsOrders.Nearby)return "E   "+VcsOrders.BoardHint+"  /  "+VcsOrders.Nearby.definition.unitName;
            if(VcsKit.Secondary)return "";
            if(VcsLink.Ammo==0&&!VcsLink.Reloading)return "No rounds loaded";
            return "";
        }
    }
}
