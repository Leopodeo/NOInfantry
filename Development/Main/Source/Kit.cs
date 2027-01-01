using UnityEngine;
namespace NOInfantry.Squads
{
    // Raw equipment IDs stay stable across operators and multiplayer peers.
    // KitNumbers maps them to the keys shown for the current soldier.
    internal static partial class VcsKit
    {
        internal const byte Count=8;
        internal static byte Slot {get;private set;}
        internal static bool Primary=>Slot==0;
        internal static bool Optical=>Slot==3||Slot==4;
        internal static bool Shown=>!Vcs.Roster&&!VcsView.Blocked;
        internal static bool Zoomed=>member!=null&&!Vcs.Roster&&!VcsView.InMenu&&!DynamicMap.mapMaximized&&
            VcsTransit.OnFoot(VcsLink.Local,VcsLink.Index)&&
            (Optical||Vcs.Aim>.82f&&(Tube&&!TopDot||Slot==2&&Indirect(member)));
        // Keep the weapon and its network slot unchanged. Swapping the
        // two windows moves the receiver relative to the shooter's eye.
        static bool upper,swapHeld;
        internal static bool CombatScope(Member m,byte use,bool iron)=>
            use==0&&m!=null&&!iron&&VcsSettings.Prism&&!VcsVehicle.Active&&
            m.Role!=Role.Sniper&&m.Role!=Role.LightMachineGun&&m.Role!=Role.MachineGun;
        internal static bool Dual=>CombatScope(member,Slot,VcsSettings.Irons);
        internal static bool Tube=>Primary&&!VcsVehicle.Active&&member!=null&&(member.Role==Role.Sniper||Dual);
        internal static bool TopDot=>upper&&Dual;
        internal static bool Picture=>Tube&&!TopDot&&Zoomed&&Vcs.Aim>.93f&&DrawTime<.02f&&
            !VcsHands.Reloading&&!VcsCommand.Busy&&!VcsTransport.Menu&&!VcsDeployment.Open&&
            !VcsMotorcycle.Active&&!VcsScout.Open&&!VcsTactical.Open&&!VcsPad.Wheel;
        internal static bool SightKeyHeld=>swapHeld&&Input.GetKey(VcsInterface.SightKey);
        internal static void ChangeSight()
        {
            if(!Dual)return;
            upper=!upper;readAt=0;
            if(!VcsSoundPack.Play("Switch",Recording.RigShift,.33f))VcsAudio.Cue(2);
        }
        static void ReadSightKey()
        {
            KeyCode key=VcsInterface.SightKey;
            if(!Input.GetKey(key))swapHeld=false;
            if(!Dual||!Input.GetKeyDown(key)||!(Input.GetMouseButton(1)||VcsPad.Aim))return;
            swapHeld=true;
            ChangeSight();
        }
        internal static bool Secondary=>Slot==1&&member?.Secondary is not DemolitionWeapon;
        internal static float DrawTime=>Mathf.Clamp01((ready-Time.time)/.22f);
        internal static int Recipe{get;private set;}=1;
        internal static float Planting{get;private set;}
        internal static bool Timed,CanPlant;
        internal static string Surface;
        static uint plantTarget;
        internal static float Range{get;private set;}
        internal static bool Measured{get;private set;}
        internal static FieldWeapon Nearby;
        static Member member;
        static byte prior,grenadeReturn;
        static bool quickGrenade;
        internal static bool QuickGrenade()
        {
            if(VcsGrenades.Charging)return true;
            if(!Available(member,6))return false;
            byte next=Slot==6?(byte)7:(byte)6;
            if(VcsGrenades.Count(member,next)<=0)next=(byte)(13-next);
            if(VcsGrenades.Count(member,next)<=0){Vcs.Notify("No grenades remaining");return true;}
            if(Slot<6)grenadeReturn=Slot;
            else if(!quickGrenade)grenadeReturn=Default(member);
            if(Slot!=next)Equip(next);
            quickGrenade=true;
            return true;
        }
        static float ready,scan,readAt;
        static RaycastHit[] surfaces=new RaycastHit[64];
        static int sniper=6,binocular=4,prismPower=4;
        internal static int PrismPower=>prismPower;
        static bool lastDetached,wasCarried;
        internal static bool Indirect(Member m)=>m!=null&&(m.Role==Role.Mortar||FieldOperators.For(m)?.Field?.Kind==3);
        internal static bool PanelCapable(Member m)=>FireScreen(m)||VcsCannon.Station(m,2);
        internal static bool FireScreen(Member m)=>Indirect(m)&&!CannonRules.IsGun(m.Weapon);
        internal static bool Crew(Member m)=>m!=null&&(Emplacements.CrewServed(m.Owner,m)||FieldOperators.Detached(m));
        internal static byte Default(Member m)=>(byte)(Crew(m)?2:0);
        internal static bool Available(Member m,byte slot)
        {
            if(m==null)return false;
            if(FieldOperators.Detached(m))return slot==2;
            return slot switch
            {
                0=>!Emplacements.CrewServed(m.Owner,m),
                1=>VcsLauncher.Available(m)||m.Secondary is DemolitionWeapon,
                2=>Emplacements.CrewServed(m.Owner,m),
                3=>true,
                4=>m.Role==Role.Recon||m.Role==Role.Sniper||m.Role==Role.Mortar||m.Owner.Spec.Key=="FIELD_SPOTTER",
                5=>SupportTeams.Engineer(m.Owner.Spec),
                6 or 7=>true,
                _=>false
            };
        }
        internal static string Name(Member m,byte slot)
        {
            if(m==null)return "";
            switch(slot)
            {
                case 1:return m.Secondary is DemolitionWeapon charge?charge.Special?"SADM":"CHARGES":VcsLauncher.Name(m);
                case 2:
                    var f=FieldOperators.For(m)?.Field;
                    if(f)return f.Kind switch {0=>"23 MM AA",1=>"20 MM PIVADS",2=>"AT-145",3=>"155 MM",4=>VcsFortification.Name(m),5=>VcsFortification.Name(m),VcsRecoilless.FieldKind=>"VR-96  HEAT",_=>"GUN STATION"};
                    if(m.Role==Role.Mortar&&Crockett.Is(m.Owner))return "DAVY CROCKETT";
                    if(m.Role==Role.Mortar)return CannonRules.IsGun(m.Weapon)?"120 MM AT":"MORTAR";
                    if(VcsRecoilless.Gunner(m))return "VR-96  HEAT";
                    return AirDefense.HasCannon(m.Owner.Spec,m.Role)?"23 MM AA":"TRIPOD MG";
                case 3:return "BINOCULARS";
                case 4:return "SPOTTING SCOPE";
                case 5:return "ENGINEER KIT";
                case 6:return "FRAG GRENADE";
                case 7:return "SMOKE GRENADE";
                default:return m.Role switch
                {
                    Role.MachineGun=>"MACHINE GUN",Role.LightMachineGun=>"LIGHT MG",
                    Role.Sniper=>(m.Owner.Spec.Key=="SNIPER_TEAM"||m.Owner.Spec.Key=="SOLO_SNIPER")?"20 MM AMR":"PRECISION RIFLE",Role.Recon=>m.Owner.Spec.Key=="GREEN_LIGHT"?"7.62 DMR":"RECON RIFLE",
                    _=>m.Owner.Spec.Key=="GREEN_LIGHT"?"CARBINE":m.Owner.Spec.Key=="PARATROOPER"&&m.Role==Role.Rifle?"DMR":"RIFLE"
                };
            }
        }
        internal static void SelectMember(Squad s,int i)
        {
            member=s&&i>=0&&(uint)i<s.Members.Length?s.Members[i]:null;
            lookupFrame=-1;lookupMember=null;
            upper=swapHeld=false;
            quickGrenade=false;Slot=prior=Default(member);ready=0;sniper=6;binocular=4;prismPower=4;scan=readAt=0;Planting=0;Measured=false;Nearby=null;
            lastDetached=member!=null&&FieldOperators.Detached(member);
            wasCarried=s&&!VcsTransit.OnFoot(s,i);
            VcsGrenades.ResetInput();VcsTools.Change(s);
        }
        internal static bool Equip(byte slot)
        {
            if(!Available(member,slot)){Vcs.Notify("Not issued to this soldier");VcsAudio.Cue(3);return false;}
            if(slot==Slot)return false;
            if(!Optical)prior=Slot;
            quickGrenade=false;
            VcsGrenades.ResetInput();Slot=slot;Planting=0;readAt=0;ready=Time.time+.22f;
            Vcs.Aim=Vcs.Kick=Vcs.Restore=0;
            if(!VcsSoundPack.Play("Switch",Recording.RigShift,.66f))VcsAudio.Cue(2);
            return true;
        }
        // The occupied cabin uses the soldier's own optic. The native
        // vehicle controls own the input there, so sample the wheel in
        // only one place per frame and preserve the selected magnification.
        internal static bool DoorScope=>VcsVehicle.Door&&Primary&&member?.Role==Role.Sniper&&
            Vcs.Aim>.82f&&!VcsView.Blocked&&!Vcs.Roster;
        internal static int ZoomStep(bool aiming)
        {
            int step=VcsPad.Zoom!=0?VcsPad.Zoom:Input.mouseScrollDelta.y>0?-1:Input.mouseScrollDelta.y<0?1:0;
            if(step!=0&&Primary&&member?.Role==Role.Sniper&&aiming)
                sniper=Mathf.Clamp(sniper-step*2,4,20);
            else if(step!=0&&aiming&&Dual&&!TopDot&&!DynamicMap.mapMaximized&&!Vcs.Roster&&!VcsCommand.Busy)
                prismPower=Mathf.Clamp(prismPower-step*2,4,8);
            return step;
        }
        static void DemolitionInput(Squad s)
        {
            if(Planting<=0)Timed=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)||VcsPad.Aim;
            CanPlant=VcsCharges.Preview(s,Timed,out uint id,out Surface);
            bool locked=s.Spec.Key=="GREEN_LIGHT"&&!Crockett.Allowed;
            if(locked){CanPlant=false;Surface=Crockett.Available?"ESCALATION LOCK":"NUCLEAR PAYLOAD OFFLINE";Planting=0;}
            bool held=Input.GetMouseButton(0)||VcsPad.Fire;
            bool start=Input.GetMouseButtonDown(0)||VcsPad.FireDown;
            if(Time.time<ready||Input.GetKeyDown(KeyCode.X)||!Application.isFocused||Time.timeScale<=0)
            {Planting=0;return;}
            if(Input.GetKeyDown(KeyCode.R)||VcsPad.ReloadDown)
            {
                if(Planting>0&&Planting<1||held)
                {Vcs.Notify("Release placement before triggering");return;}
                VcsTools.Trigger(s);return;
            }
            if(locked){if(start)Vcs.Notify(Crockett.Locked);return;}
            if(!held){Planting=0;return;}
            if(start)
            {
                if(VcsLink.Ammo<=0||!CanPlant)
                {
                    Vcs.Notify(VcsLink.Ammo<=0?"No charges remaining":Timed?
                        "Aim at an enemy wall within 3 m":"Aim at a clear surface within 3 m");
                    VcsAudio.Cue(3);return;
                }
                plantTarget=id;
                VcsSoundPack.Play("Switch",Recording.RigShift,.49f);
            }
            if(!start&&(Planting<=0||Planting>=1))return;
            if(!CanPlant||id!=plantTarget){Planting=0;Vcs.Notify("Contact lost   /   Placement cancelled");return;}
            Planting=Mathf.Clamp01(Planting+Time.deltaTime/1.65f);
            if(Planting>=1)
            {
                if(Timed)VcsTools.Plant(s);
                else VcsTools.PlantRemote(s,id);
            }
        }
        internal static bool Commands(Squad s)
        {
            if(member==null||VcsLink.Index<0||s.Members[VcsLink.Index]!=member)return true;
            bool detached=FieldOperators.Detached(member);
            if(wasCarried||detached!=lastDetached||!Available(member,Slot))
            {
                lastDetached=detached;wasCarried=false;prior=Default(member);return Equip(prior);
            }
            if(VcsCannon.Station(member,Slot)&&VcsCannonLoad.Commands(member))return true;
            if(VcsDirectLoad.Commands(member))return true;
            if(detached&&VcsFortification.Commands(member))return true;
            if(TacticalInput.GrenadePressed&&QuickGrenade())return true;
            if(quickGrenade&&Slot>=6&&(Input.GetKeyDown(KeyCode.X)||VcsGrenades.ReturnAfterThrow))
            {
                Equip(Available(member,grenadeReturn)?grenadeReturn:Default(member));return true;
            }
            ReadSightKey();
            VcsSettings.MapKeys();
            byte numbered=Numbers(member).Selection();
            if(numbered==2&&(FireScreen(member)||Slot==2&&VcsCannon.Station(member,2)))
            {
                if(Slot!=2)Equip(2);
                if(Slot==2)VcsTube.Open(s,member);
                return true;
            }
            if(Slot==2&&FireScreen(member)&&(Input.GetKeyDown(KeyCode.R)||VcsPad.ReloadDown||
                Input.GetMouseButtonDown(0)||VcsPad.FireDown))
            {
                if(VcsIndirect.Active(member))VcsTools.Load(s);
                else VcsTube.Open(s,member);
                return true;
            }
            if(Input.GetKeyDown(KeyCode.F)||VcsPad.InteractDown&&Nearby){VcsTools.Station(s,member,Nearby);return true;}
            if(Input.GetKeyDown(KeyCode.B))return Equip(Slot==3?prior:(byte)3);
            if(Input.GetKeyDown(KeyCode.V))return Equip(Slot==4?prior:(byte)4);
            if(numbered<Count)return Equip(numbered);
            int step=ZoomStep(Input.GetMouseButton(1)||VcsPad.Aim);
            if(VcsThermal.Equipped)VcsThermal.Controls(step);
            if(Slot==3)
            {
                if(step!=0)binocular=Mathf.Clamp(step<0?binocular*2:binocular/2,4,16);
                else if(Input.GetMouseButtonDown(1)||VcsPad.AimDown)binocular=binocular==16?4:binocular*2;
            }
            if(Slot==5)
            {
                if(Input.GetKeyDown(KeyCode.LeftBracket))step=-1;
                if(Input.GetKeyDown(KeyCode.RightBracket))step=1;
                if(step!=0){Recipe=(Recipe+step+EngineerRecipes.Names.Length)%EngineerRecipes.Names.Length;VcsAudio.Cue(2);}
            }
            if(Slot>=6){VcsGrenades.Inputs(s,member,Time.time>=ready);return true;}
            if(Slot==1&&member.Secondary is DemolitionWeapon){DemolitionInput(s);return true;}
            if(Input.GetKeyDown(KeyCode.X))
            {
                if(Slot==2&&Indirect(member))VcsTools.Cancel(s);
                else if(Slot==5&&EngineeringWork.Repairing(s))EngineeringWork.CancelRepair(s);
                else VcsTools.ClearMark();
                return true;
            }
            if(Time.time<ready||Input.GetKey(KeyCode.LeftShift)&&Input.GetKey(KeyCode.W))return true;
            bool click=Input.GetMouseButtonDown(0)||VcsPad.FireDown;
            if(click)
            {
                if(Slot==3&&!Input.GetKey(KeyCode.LeftShift)&&!Input.GetKey(KeyCode.RightShift))VcsTools.RequestSupport(s);
                else if(Optical)VcsTools.Spot(s);
                else if(Slot==2&&Indirect(member)&&(!VcsCannon.Is(member)||Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)))VcsTools.Fire(s,Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift));
                else if(Slot==5)VcsTools.Build(s,Recipe);
            }
            return false;
        }
        internal static void Filter(ref VcsInput input)
        {
            if(!VcsTransit.OnFoot(VcsLink.Local,VcsLink.Index)||member==null)return;
            input.Slot=Slot;
            if(Slot==2&&VcsDirectLoad.Station&&VcsDirectLoad.Kind==VcsRecoilless.FeedKind)
                Vcs.Pitch=input.Pitch=VcsDirectLoad.RiflePitch(input.Pitch,input.Yaw);
            if(Slot>=6||Optical||Slot==5||Slot==2&&Indirect(member)&&(!VcsCannon.Is(member)||Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift))||Slot==1&&member.Secondary is DemolitionWeapon)
                input.Fire=input.Reload=false;
            if(Time.time<ready)input.Fire=input.Reload=false;
            if(VcsMedical.Assisting(member))input.Aim=input.Fire=input.Reload=false;
            if(FieldOperators.Detached(member))
            {
                input.X=input.Y=0;input.Prone=input.Crouch=input.Sprint=false;
                VcsFortification.Filter(member,ref input);
            }
            if(Planting>0&&Planting<1){input.X=input.Y=0;input.Sprint=false;}
        }
        internal static float Magnification=>Slot==3?binocular:Slot==4?Mathf.Lerp(8,16,Vcs.Aim):
            Slot==2?4f:member?.Role==Role.Sniper?sniper:Dual&&!TopDot?prismPower:1f;
        internal static float Fov(float aim)
        {
            if(Vcs.Roster||member==null||Slot>=6)return 67;
            if(Tube)
            {
                if(!VcsRifleGlass.Unavailable||TopDot)return 67;
                return Mathf.Lerp(67f,2*Mathf.Atan(.6619f/Magnification)*Mathf.Rad2Deg,aim);
            }
            if(VcsThermal.Equipped)return Mathf.Lerp(67f,2*Mathf.Atan(.6619f/VcsThermal.Zoom)*Mathf.Rad2Deg,aim);
            if(Optical)return Mathf.Lerp(2*Mathf.Atan(.6619f/Magnification)*Mathf.Rad2Deg,67,DrawTime);
            float target=member.Role==Role.Sniper&&Slot==0||Slot==2&&(Indirect(member)||VcsDirectLoad.Station&&VcsDirectLoad.Kind==VcsRecoilless.FeedKind)?
                2*Mathf.Atan(.6619f/Magnification)*Mathf.Rad2Deg:Slot==1?29:Slot==2?33:41;
            return Mathf.Lerp(67,target,aim);
        }
        internal static float Sensitivity(float aim)=>Tube?Mathf.Lerp(1,1f/Magnification,Mathf.SmoothStep(0,1,aim)):Mathf.Clamp(Fov(aim)/67f,.045f,1);
        // A report near the crosshair remains selectable with the existing
        // mark command. The lens measures the first surface on its own ray.
        internal static void ReadLens()
        {
            float now=Time.unscaledTime;
            if(now<readAt&&readAt-now<.11f)return;
            readAt=now+.10f;Measured=false;Range=0;
            var camera=VcsView.Camera;
            if(!camera||member?.Part==null)return;
            var eye=camera.transform;
            var station=FieldOperators.For(member)?.Field;
            float limit=Mathf.Min(camera.farClipPlane,30000f);
            int count;
            while(true)
            {
                count=Physics.RaycastNonAlloc(eye.position,eye.forward,surfaces,limit,
                    ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
                if(count<surfaces.Length)break;
                if(surfaces.Length>=1024)return;
                surfaces=new RaycastHit[surfaces.Length*2];
            }
            int first=-1;
            for(int i=0;i<count;i++)
            {
                var hit=surfaces[i];
                if(hit.distance<.05f||first>=0&&hit.distance>=surfaces[first].distance||!hit.collider)continue;
                var t=hit.collider.transform;
                if(t.IsChildOf(member.Part.transform)||station&&station.Vehicle&&t.IsChildOf(station.Vehicle.transform))continue;
                first=i;
            }
            if(first<0||VcsGrenades.Blocked(eye.position,surfaces[first].point))return;
            Measured=true;Range=surfaces[first].distance;
        }
        internal static void Tick(Squad s,int index)
        {
            if(!VcsTransit.OnFoot(s,index)){wasCarried=true;Slot=0;Nearby=null;Planting=0;return;}
            if(VcsView.Blocked||Vcs.Roster||VcsTactical.Blocked||VcsPad.Wheel){Planting=0;return;}
            if(Time.unscaledTime<scan)return;
            scan=Time.unscaledTime+.12f;
            Nearby=s.Mode==SquadMode.Ground?VcsStation.Nearest(s,member):null;
            if(Zoomed||Vcs.Aim>.5f&&(Secondary||Slot==2&&VcsDirectLoad.Station))ReadLens();
            else {readAt=0;Measured=VcsTools.RangeAtSight(out float distance);Range=distance;}
        }
        internal static void Clear(){SelectMember(null,-1);VcsTools.Clear();VcsHud.ClearScope();}
    }
}
