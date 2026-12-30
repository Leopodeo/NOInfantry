using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic probe. The user build never references this assembly.
[BepInPlugin(Guid,"VCS recoilless rifle regression","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    const string Guid="leo.vcs.rifles";
    static VcsPeerTest probe;
    Harmony hooks;
    ConfigEntry<int> step;
    Squad team,crew;
    FieldWeapon placed,field;
    GroundVehicle contact;
    float start,nextReport,dragTime;
    bool host,ready,registered,spawned,fieldAuto,teamAuto,inject,held,down,up;
    int seen,errors,rounds,hits,cycle,stageMask,partialMask,fieldStage,fieldPartial,drag,finished;
    Vector3 pointer;
    Vector2 from,to;
    HashSet<uint> identities=new();
    string reason="";
    const string LateMission="VCS QA / Late VR-96. A round fired and an open breech before the remote player joins.";
    bool late,earlyMount,earlyStroke,initialStroke,refused;
    bool NoPeer=>!SquadNet.HasRemotePeers&&GameManager.GetLocalPlayer<Player>(out var player)&&
        !FindObjectsByType<Player>(FindObjectsSortMode.None).Any(p=>p&&p!=player);
    bool HeldStroke
    {
        get
        {
            if(!team||!VcsLink.Active(team,0))return false;
            var m=team.Members[0];var b=VcsDirect.For(m);
            return b!=null&&b.Kind==VcsRecoilless.FeedKind&&b.Deployed&&b.Open&&b.Stage==0&&
                b.Progress==117&&VcsLink.ShotsFor(m)==1;
        }
    }
    void EarlyStart()
    {
        if(seen==0)
        {
            Place();
            earlyMount=NoPeer;
            VcsLink.Take(team,0);
            Assert(VcsLink.Local==team,"Early portable lease not granted");
            seen=40;
        }
        if(!initialStroke&&HeldStroke){initialStroke=true;earlyStroke=NoPeer;}
    }
    int sightFrames,sweptFrames;
    float sightOffset,sightSlip,elevation=-99;
    float AimYaw=>seen switch{32=>111,33=>307,_=>14};
    float AimPitch=>seen switch{30 or 32=>-80,31 or 33=>80,_=>1.6f};
    bool SightTest=>seen>=30&&seen<=34;
    bool AtStop=>SightTest&&sightFrames>=5&&Mathf.Abs(elevation-(AimPitch<0?38:AimPitch>14?-14:-AimPitch))<.2f;
    static readonly System.Reflection.FieldInfo Rig=AccessTools.Field(typeof(VcsDirectLoad),"rig");
    static readonly System.Reflection.FieldInfo Tube=AccessTools.Field(typeof(DirectModel),"tube");
    static void CheckGlass(Transform __0,Member __1)
    {
        var q=probe;
        if(!q||!q.SightTest||!q.AtGun||q.Gunner!=__1||Vcs.Aim<.99999f)return;
        var model=(DirectModel)Rig.GetValue(null);
        var tube=(Transform)Tube.GetValue(model);
        q.sightOffset=Mathf.Max(q.sightOffset,Vector3.Distance(model.AimEye,__0.position));
        q.sightSlip=Mathf.Max(q.sightSlip,Vector3.Angle(tube.forward,__0.forward));
        q.elevation=Mathf.Asin(Mathf.Clamp(Vector3.Dot(tube.forward,model.Root.up),-1f,1f))*Mathf.Rad2Deg;
        if(VcsLink.Local==q.crew&&Mathf.Abs(Mathf.DeltaAngle(tube.eulerAngles.y,q.AimYaw))>12)++q.sweptFrames;
        ++q.sightFrames;
    }
    bool Parked=>GameManager.GetLocalPlayer<Player>(out var p)&&p&&p.Aircraft&&
        p.Aircraft.IsLanded()&&!p.Aircraft.disabled&&p.Aircraft.rb.linearVelocity.sqrMagnitude<=4;
    Member Gunner=>VcsLink.Local&&VcsLink.Index==0?VcsLink.Local.Members[0]:null;
    VcsDirect.Feed Feed=>VcsDirect.For(Gunner);
    bool Headless=>Application.isBatchMode||SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null;
    bool AtGun=>Gunner!=null&&Feed?.Kind==VcsRecoilless.FeedKind&&Feed.Deployed&&
        (Headless||VcsDirectLoad.Station&&VcsDirectLoad.Kind==VcsRecoilless.FeedKind);
    // Headless VCS intentionally omits the camera/kit drawing update.
    // Its authoritative feed and inventory arrive via the host's pose.
    bool Loaded=>AtGun&&Feed.Ready&&VcsLink.Ammo>0&&
        (Headless||VcsKit.Slot==2&&VcsKit.DrawTime<=0&&!VcsDirectLoad.Active);
    bool Free=>!VcsLink.Local&&!VcsLink.Pending;
    static readonly System.Collections.IDictionary Overrides=(System.Collections.IDictionary)
        AccessTools.Field(typeof(VcsStation),"manual").GetValue(null);
    // Turret.SetTarget(null) and Turret.FixedUpdate turn off an idle
    // Unity behaviour. Check the actual VCS owner and native fire gates,
    // then verify the unassisted post-release shots in the next step.
    bool Released=>Free&&team&&crew&&this.field&&this.field.Turret&&
        !VcsLink.Active(team,0)&&!VcsLink.Active(crew,0)&&VcsMotor.Driver(team.Members[0])==null&&
        VcsMotor.Driver(crew.Members[0])==null&&!Overrides.Contains(this.field.Turret)&&this.field.CanFire;
    bool replenished;
    const int Partial=VcsRecoilless.FieldRounds-1;
    bool AiLoaded=>host&&Released&&this.field.Gun&&this.field.Gun.GetAmmoLoaded()==1&&
        this.field.Gun.GetReloadProgress()<=0;
    bool Reclaimed=>replenished&&Loaded&&VcsLink.Local==crew&&this.field&&
        Feed.FieldId==this.field.Vehicle.persistentID.Id&&VcsLink.Ammo==1&&VcsLink.Reserve==Partial-1&&
        VcsLink.Shots==0&&!Feed.Open&&!Feed.Changed&&SquadSupply.GunAmmo(this.field.Gun)==Partial;

    static void ObservedSupply(byte[] __0)
    {
        var q=probe;
        if(!q||q.host||q.seen!=11||!q.field||!q.field.Gun||__0==null||__0.Length<8)return;
        var unit=q.field.Vehicle;
        if(!unit||BitConverter.ToUInt32(__0,0)!=unit.persistentID.Id||BitConverter.ToUInt32(__0,4)!=unit.NetId)return;
        // Observe the actual host correction before the client asks to return.
        // Its own pose must not be the only source of the ammunition count.
        var gun=q.field.Gun;
        q.replenished=gun.GetAmmoLoaded()==1&&gun.GetAmmoTotal()==Partial&&
            SquadSupply.GunAmmo(gun)==Partial&&gun.GetReloadProgress()<=0;
    }

    // Two actual shots preceded the handover. Let the independent field
    // crew finish the native reload, then deliver just one of the two missing
    // rounds through the same station callback invoked by Unit.RpcRearm.
    void SupplyBetweenLeases()
    {
        Assert(AiLoaded&&!VcsLink.AnyLease&&!replenished,"Expected the AI to hold a loaded rifle");
        var gun=field.Gun;
        var station=F.Get<WeaponStation>(gun,"weaponStation")??field.Turret.GetWeaponStation();
        Assert(station!=null&&station.Weapons.Contains(gun)&&gun.GetFullAmmo()==VcsRecoilless.FieldRounds&&
            gun.GetAmmoTotal()==Partial-1&&SquadSupply.GunAmmo(gun)==Partial-1,"Expected two spent rounds before supply");
        float timer=F.Get<float>(gun,"timeUntilReload");
        station.Rearm(1);
        Assert(AiLoaded&&F.Get<float>(gun,"timeUntilReload")==timer&&F.Get<int>(gun,"magazines")==Partial-1&&
            gun.GetAmmoTotal()==Partial&&SquadSupply.GunAmmo(gun)==Partial&&station.Ammo==Partial&&
            gun.GetFullAmmo()==VcsRecoilless.FieldRounds,"AI supply counted the chamber twice or changed the cycle");
        replenished=true;
    }
    static void Assert(bool condition,string text)
    {if(!condition)throw new InvalidOperationException(text);}
    void Failure(string text)
    {
        if(errors++==0){reason=text;Logger.LogError(text);}
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        probe=this;step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var focus=new HarmonyMethod(typeof(VcsPeerTest),nameof(Focus));
        hooks.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:focus);
        hooks.Patch(AccessTools.Method(typeof(VcsSupply),"Receive"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ObservedSupply)));
        hooks.Patch(AccessTools.Method(typeof(VcsDirectLoad),"Camera"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckGlass)));
        hooks.Patch(AccessTools.Method(typeof(VcsDirectLoad),"PollPointer"),
            transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(DragControls)));
        hooks.Patch(AccessTools.Method(typeof(VcsLink),"Tick"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Device)));
        hooks.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{typeof(MissileDefinition),
            typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Emit)));
        hooks.Patch(AccessTools.Method(typeof(Missile),"Detonate"),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Detonate)));
        hooks.Patch(AccessTools.Method(typeof(Missile),"OnStartNetwork"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Registered)));
    }
    void OnDestroy()
    {
        hooks?.UnpatchSelf();probe=null;
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        foreach(var row in rows)row.Remove("mounts");
    }
    static IEnumerable<CodeInstruction> Focus(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }
    static bool Send=>probe&&probe.inject;
    static Vector3 Pixel()=>Send?probe.pointer:Input.mousePosition;
    static bool Press(int k)=>k==0&&Send?probe.down:Input.GetMouseButtonDown(k);
    static bool Hold(int k)=>k==0&&Send?probe.held:Input.GetMouseButton(k);
    static bool Lift(int k)=>k==0&&Send?probe.up:Input.GetMouseButtonUp(k);
    static IEnumerable<CodeInstruction> DragControls(IEnumerable<CodeInstruction> instructions)
    {
        var pos=AccessTools.PropertyGetter(typeof(Input),"mousePosition");
        var press=AccessTools.Method(typeof(Input),"GetMouseButtonDown");
        var held=AccessTools.Method(typeof(Input),"GetMouseButton");
        var lift=AccessTools.Method(typeof(Input),"GetMouseButtonUp");
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            else if(op.Calls(pos))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Pixel));
            else if(op.Calls(press))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Press));
            else if(op.Calls(held))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Hold));
            else if(op.Calls(lift))op.operand=AccessTools.Method(typeof(VcsPeerTest),nameof(Lift));
            yield return op;
        }
    }


    static void Registered(Missile __instance)
    {
        if(!probe||!__instance||__instance.definition!=VcsRecoilless.Round)return;
        probe.identities.Add(__instance.GetComponent<Mirage.NetworkIdentity>().NetId);
    }
    static void Emit(MissileDefinition __0,Vector3 __1,Vector3 __3,Unit __5,Missile __result)
    {
        var q=probe;
        if(!q||__0!=VcsRecoilless.Round||!__result||!__result.IsServer)return;
        ++q.rounds;
        if(!__result.GetComponent<RPGFlight>()||Mathf.Abs(__3.magnitude-VcsRecoilless.Velocity)>6)
            q.Failure("Incorrect ballistic body or velocity "+__3);
        if(!q.team||!q.crew)return;
        var s=__5==q.team.Vehicle?q.team:q.crew;
        var m=s.Members[0];
        if(VcsLink.Active(s,0))
        {
            if(!VcsBore.Solution(m,VcsLink.ShotsFor(m),out var tip,out _)||(__1-tip).sqrMagnitude>.0004f)
                q.Failure("Release did not use active VR-96 muzzle");
        }
        else if(q.seen==12)
        {
            if(s==q.team)q.teamAuto=true;
            else if(q.field&&__5==q.field.Vehicle)q.fieldAuto=true;
        }
    }
    static void Detonate(Missile __instance)
    {
        if(probe&&__instance&&__instance.IsServer&&__instance.definition==VcsRecoilless.Round)++probe.hits;
    }

    // Only the test device is synthetic. The host still validates the lease,
    // breech serial, motion, shot cooldowns and available native ammunition.
    static void Device(ref VcsInput __0)
    {
        var q=probe;
        if(!q||!q.ready||!VcsLink.Local||q.Gunner==null)return;
        if(VcsLink.Local!=q.team&&VcsLink.Local!=q.crew)return;
        __0.Yaw=q.AimYaw;__0.Pitch=q.AimPitch;
        if(VcsLink.Local==q.crew&&FieldOperators.For(q.Gunner)==null)return;
        __0.Slot=2;
        if(!q.AtGun)return;
        if(q.seen==2||q.seen==8)__0.Fire=VcsLink.Shots<1;
        if(q.seen==4||q.seen==10)__0.Fire=VcsLink.Shots<2;
        var b=q.Feed;
        if(q.seen==40&&q.host&&q.late)
        {
            __0.Fire=VcsLink.Shots==0;
            if(b.Open){__0.Handle=1;__0.Breech=b.Serial;__0.Stroke=117;__0.Fire=false;}
        }
        if((q.Headless&&(q.seen==3||q.seen==9)||q.late&&q.host&&q.seen==42)&&b.Open&&b.Stage<4)
        {
            __0.Handle=(byte)(b.Stage+1);__0.Breech=b.Serial;
            if(q.cycle!=b.Stage){q.cycle=b.Stage;q.dragTime=0;}
            q.dragTime+=Mathf.Min(.04f,Time.unscaledDeltaTime);
            __0.Stroke=(byte)Mathf.Min(255,Mathf.RoundToInt(q.dragTime*365));
        }
    }

    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"host",host},{"step",seen},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},
        {"parked",Parked},{"registered",registered},{"atGun",AtGun},{"loaded",Loaded},
        {"feedReady",Feed?.Ready??false},{"waiting",Feed?.Waiting??false},{"empty",Feed?.Exhausted??false},
        {"slot",VcsKit.Slot},{"loadedCount",VcsLink.Ammo},{"draw",VcsKit.DrawTime},
        {"free",Free},{"shots",VcsLink.Shots},{"aimed",Vcs.Aim>.93f},{"headless",Headless},
        {"ammo",VcsLink.Ammo+VcsLink.Reserve},{"rounds",rounds},{"spawnIds",identities.Count},{"hits",hits},
        {"field",field&&placed&&field!=placed&&field.Vehicle.HQ.Value==team.Vehicle.HQ.Value},
        {"onFoot",VcsLink.Local==crew&&VcsKit.Slot==0&&VcsKit.DrawTime<=0},
        {"members",team?team.AliveCount:0},{"operators",field?field.ReadyCrew:0},
        {"crewAtGun",AtGun&&VcsLink.Local==crew&&Feed.FieldId==field.Vehicle.persistentID.Id},
        {"open",Feed?.Open??false},{"stage",Feed==null?0:(int)Feed.Stage},{"motion",Feed==null?0:(int)Feed.Progress},
        {"mask",stageMask},{"partial",partialMask},{"fieldMask",fieldStage},{"fieldPartial",fieldPartial},
        {"steps",finished},{"camera",VcsDirectLoad.Focused},{"spareFieldIdle",placed&&!placed.CanFire&&placed.ReadyCrew==0},
        {"released",Released},{"fireGate",field&&field.CanFire},{"held",field&&field.HoldFire},
        {"aiLoaded",AiLoaded},{"replenished",replenished},{"reclaimed",Reclaimed},
        {"manual",field&&field.Turret&&Overrides.Contains(field.Turret)},{"awake",field&&field.Turret&&field.Turret.enabled},
        {"teamDriver",team&&VcsLink.Active(team,0)},{"fieldDriver",crew&&VcsLink.Active(crew,0)},
        {"fieldSafe",field&&field.Gun&&field.Gun.Safety},{"target",contact&&!contact.disabled},
        {"fieldTracks",field&&field.Turret&&F.Get<Unit>(field.Turret,"target")},
        {"teamTracks",team&&team.Initialized&&team.Members[0].Turret&&F.Get<Unit>(team.Members[0].Turret,"target")},
        {"teamAuto",teamAuto},{"fieldAuto",fieldAuto},
        {"sightFrames",sightFrames},{"sweptFrames",sweptFrames},{"sweep",sweptFrames>=4},
        {"atStop",AtStop},{"sightSlip",sightSlip},{"sightOffset",sightOffset},{"elevation",elevation},
        {"late",late},{"earlyMount",earlyMount},{"earlyStroke",earlyStroke},{"heldStroke",HeldStroke},
        {"refused",refused},{"newId",field?field.Vehicle.persistentID.Id:0},
        {"lease",team?VcsLink.Assignment(team):0},{"remoteShots",team?VcsLink.ShotsFor(team.Members[0]):0},
        {"foldedLod",foldedLod},{"seatedLod",seatedLod},{"unpacked",Unpacked},{"tripodBack",changedPose},
        {"observerPacked",packingVisible},{"crewSeen",crewSeen},{"distant",distant},{"walked",walked},
        {"gripError",gripError},{"tipError",tipError},{"worn",worn&&worn.enabled},
        {"detailed",team&&team.Initialized&&team.Members[0].Model.DetailedRig}
    };
    void ValidateCatalog()
    {
        var e=Encyclopedia.i;
        var idx=VcsRecoilless.TeamIndex;
        var d=Catalog.Definitions[idx];
        var mount=VcsRecoilless.Emplacement;var shell=VcsRecoilless.Round;
        Assert(Catalog.Specs[idx].Key==VcsRecoilless.TeamKey&&Catalog.Specs.Length==Catalog.Definitions.Count&&
            d.jsonKey==Catalog.Prefix+VcsRecoilless.TeamKey,"Missing squad spec");
        Assert(Catalog.MountFor(idx,false).prefab.GetComponent<MountedUnit>().definition==d&&
            Catalog.MountFor(idx,true).prefab.GetComponent<MountedUnit>().definition==d,"Invalid squad transport");
        Assert(Mathf.Abs(Economy.SquadPrice(idx)-d.value)<.00001f&&d.value>0&&mount.value>0,"Invalid price");
        Assert(Encyclopedia.Lookup[d.jsonKey]==d&&Encyclopedia.Lookup[mount.jsonKey]==mount&&
            Encyclopedia.Lookup[shell.jsonKey]==shell,"Lookup lost a definition");
        Assert(FieldVariants.Get(VcsRecoilless.FieldKind)==mount&&FieldWeapon.CrewRequirement(VcsRecoilless.FieldKind)==2,
            "Missing field kind");
        int vehicleCount=e.vehicles.Count,roundCount=e.missiles.Count,mountCount=e.weaponMounts.Count;
        var names=new[]{d.jsonKey,mount.jsonKey,shell.jsonKey};
        var hashes=new[]{VcsRecoilless.TeamHash,VcsRecoilless.FieldHash,VcsRecoilless.RoundHash};
        var defs=e.vehicles.Cast<UnitDefinition>().Concat(e.missiles).Where(u=>u&&u.unitPrefab).ToArray();
        for(int i=0;i<hashes.Length;i++)
        {
            var entries=defs.Where(u=>u.unitPrefab.GetComponent<Mirage.NetworkIdentity>()?.PrefabHash==hashes[i]).ToArray();
            Assert(entries.Length==1&&entries[0].jsonKey==names[i],"Network registration mismatch "+names[i]);
        }
        // Exercise the existing encyclopedia re-entry path without starting
        // a second match or mutating any live fighter, unit or player's state.
        Catalog.Build(e);
        Assert(Catalog.Definitions[idx]==d&&VcsRecoilless.Emplacement==mount&&VcsRecoilless.Round==shell&&
            vehicleCount==e.vehicles.Count&&roundCount==e.missiles.Count&&mountCount==e.weaponMounts.Count&&
            Catalog.Specs.Length==Catalog.Definitions.Count,"Reregistered or reordered an existing asset");
        registered=true;
    }
    void Find()
    {
        if(!Parked||!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ||!Catalog.Ready)return;
        host=NetworkManagerNuclearOption.i.Server.Active;
        late=MissionManager.CurrentMission?.missionSettings.description==LateMission;
        if(!registered)ValidateCatalog();
        bool Eligible(Squad s)=>s&&s.Initialized&&s.Vehicle&&s.Mode==SquadMode.Ground&&SquadOwnership.CanCommand(s,player);
        if(!team)team=Squad.Live.FirstOrDefault(s=>Eligible(s)&&VcsRecoilless.Is(s));
        if(!crew)crew=Squad.Live.FirstOrDefault(s=>Eligible(s)&&s.Spec.Key=="CREWMEN");
        if(!placed)placed=FieldEmplacements.Live.FirstOrDefault(f=>VcsRecoilless.Is(f)&&f.Vehicle.NetworkHQ==player.HQ&&
            (!late||(f.transform.position.ToGlobalPosition()-new GlobalPosition(28117,139,-19320)).sqrMagnitude<225));
        if(!team||!crew||!placed){reason="Waiting for team, crew and field mount";return;}
        if(start==0)
        {
            start=Time.unscaledTime;
            if(host){NavigationPolicy.Hold(team);NavigationPolicy.Hold(crew);team.HoldFire=crew.HoldFire=false;}
        }
        if(Time.unscaledTime-start<(late&&host?.12f:2f))return;
        Assert(team.AliveCount==3&&Emplacements.CrewServed(team,team.Members[0])&&
            !Emplacements.CrewServed(team,team.Members[1]),"Incorrect gunner role");
        var gun=(Gun)team.Members[0].Weapon;
        Assert(gun.GetFullAmmo()==VcsRecoilless.TeamRounds&&placed.Gun.GetFullAmmo()==VcsRecoilless.FieldRounds&&
            F.Get<MissileDefinition>(gun,"guidedProjectile")==VcsRecoilless.Round&&
            F.Get<MissileDefinition>(placed.Gun,"guidedProjectile")==VcsRecoilless.Round,"Incorrect rounds");
        Assert(!placed.CanFire&&placed.AssignedCrew==0,"Uncrewed field piece fired");
        if(!Headless)Assert(team.GetComponentInChildren<VcsRiflePresentation>(true)&&
            placed.GetComponentInChildren<VcsRiflePresentation>(true),"Missing world presentation");
        ready=true;reason="";
    }

    void Place()
    {
        Assert(host&&!spawned&&!field,"Duplicate dispatch");
        var site=crew.Members[0].Part.transform.position+Vector3.forward*5.25f;
        Assert(WalkSurface.GroundNear(site,crew.Vehicle,null,.04f,4f,4f,out var floor),"Missing field ground");
        Assert(GameManager.GetLocalPlayer<Player>(out var player)&&player.HQ,"No local HQ");
        field=FieldEmplacements.Spawn(VcsRecoilless.FieldKind,player.HQ,floor+Vector3.up*.09f,Quaternion.identity,player);
        Assert(VcsRecoilless.Is(field)&&field!=placed&&!field.CanFire&&field.AssignedCrew==0,"Bad spawned field piece");
        spawned=true;
    }
    void Record(Squad s,ref int mask,ref int partial)
    {
        if(!s||!VcsLink.Active(s,0))return;
        var b=VcsDirect.For(s.Members[0]);
        if(b==null||!b.Open)return;
        if(b.Stage>0)mask|=(1<<b.Stage)-1;
        if(b.Progress>0&&b.Progress<255)partial|=1<<b.Stage;
    }
    static bool Visible(Vector2 point)=>point.x>=1&&point.y>=1&&point.x<Screen.width-1&&point.y<Screen.height-1;
    void Gesture()
    {
        down=up=false;
        if(finished>=4||!AtGun)return;
        if(drag==0)
        {
            if(!VcsDirectLoad.Focused||VcsDirectLoad.Step!=finished||Feed.Stage!=finished){dragTime=0;return;}
            if((dragTime+=Time.unscaledDeltaTime)<.35f)return;
            from=VcsDirectLoad.From;to=VcsDirectLoad.To;
            Assert(Visible(from)&&Visible(to)&&(to-from).sqrMagnitude>16,"Unreachable stroke "+finished+" "+from+" to "+to);
            Logger.LogInfo("VR-96 drag "+finished+" from "+from+" to "+to+" in "+Screen.width+" x "+Screen.height);
            inject=true;held=false;pointer=from;drag=1;return;
        }
        if(drag==1){down=held=true;drag=2;dragTime=0;return;}
        if(drag==2){Assert(VcsDirectLoad.Dragging,"Cannot begin stroke "+finished);drag=3;}
        if(drag==3)
        {
            if(VcsDirectLoad.Dragging&&dragTime<1.6f)
            {
                dragTime+=Mathf.Min(.04f,Time.unscaledDeltaTime);
                pointer=Vector2.Lerp(from,to,Mathf.SmoothStep(0,1,dragTime/.95f));return;
            }
            held=false;up=true;drag=4;return;
        }
        if(drag==4){inject=false;drag=5;dragTime=0;return;}
        if(Feed.Stage==finished+1||finished==3&&!Feed.Open)
        {finished++;drag=0;dragTime=0;return;}
        Assert((dragTime+=Time.unscaledDeltaTime)<3,"Stroke not accepted "+finished);
    }
    void Enemy()
    {
        var own=team.Vehicle.HQ.Value as FactionHQ;
        if(!contact||contact.disabled)
        {
            if(teamAuto&&fieldAuto)return;
            var hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
                .Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
            Assert(hostile,"Missing hostile HQ");
            var weapon=teamAuto?field.Gun:(Gun)team.Members[0].Weapon;
            var eye=F.Get<Transform[]>(weapon,"muzzles")[0].position;
            var prefab=Encyclopedia.i.vehicles.First(x=>x&&x.jsonKey=="MBT1").unitPrefab;
            foreach(float bearing in new[]{28f,55f,85f,-33f,-50f,-75f,117f,-124f})
            {
                var at=eye+Quaternion.Euler(0,bearing,0)*Vector3.forward*172;
                if(!WalkSurface.GroundNear(at,team.Vehicle,null,.03f,18,18,out var floor)||
                    !WalkSurface.Free(floor,team.Vehicle,field.Vehicle)||
                    !ShotPath.Segment(eye,floor+Vector3.up*1.35f,weapon.attachedUnit,null)||
                    !CombatSafety.FriendlyImpactClear(team,floor.ToGlobalPosition()))continue;
                contact=Spawner.i.SpawnVehicle(prefab,(floor+Vector3.up*.12f).ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,hostile,"VR-96 target",1,true,null);
                Assert(contact,"Target not spawned");
                contact.HQ.Value=hostile;
                if(!contact.persistentID.TryGetUnit(out var unit)||unit!=contact)
                    UnitRegistry.persistentUnitLookup[contact.persistentID]=new PersistentUnit(contact,contact.persistentID);
                foreach(var t in contact.GetComponentsInChildren<Turret>(true))t.enabled=false;
                foreach(var rb in contact.GetComponentsInChildren<Rigidbody>(true))rb.constraints=RigidbodyConstraints.FreezeAll;
                Physics.SyncTransforms();break;
            }
            Assert(contact&&!contact.disabled,"No unobstructed target location");
        }
        if(Time.time<nextReport)return;
        var report=new TrackingInfo(contact);
        report.UpdateInfo(contact.transform.position.ToGlobalPosition());report.lastSpottedTime=Time.timeSinceLevelLoad;
        own.trackingDatabase[contact.persistentID]=report;NativeContacts.Reset();nextReport=Time.time+.68f;
    }
    // Private observer camera only. It samples the same meshes, crew and
    // stock movement order as a second player looking at the weapon.
    VcsRiflePresentation portableArt,fieldArt;
    MeshRenderer worn;
    MeshRenderer silhouette;
    GlobalPosition departure;
    bool foldedLod,seatedLod,packingVisible,changedPose,crewSeen,distant;
    float walked,tipError=-1,gripError=-1;
    bool Unpacked=>portableArt&&portableArt.Tube&&portableArt.Tube.gameObject.activeInHierarchy&&
        portableArt.Tube.enabled&&!portableArt.Tube.forceRenderingOff&&(!worn||!worn.enabled);
    void Showcase(int n)
    {
        Assert(!Headless&&host&&Free,"Use the offline graphical fixture");
        Assert(GameManager.GetLocalPlayer<Player>(out var player)&&player.HQ,"No local HQ");
        if(n==20)
        {
            Place();
            field.Assign(crew,player);
            portableArt=team.GetComponentInChildren<VcsRiflePresentation>(true);
            fieldArt=field.GetComponentInChildren<VcsRiflePresentation>(true);
            Assert(portableArt&&fieldArt&&field.AssignedCrew==2,"Operator assignment");
            silhouette=fieldArt.GetComponentsInChildren<MeshRenderer>(true).Single(r=>r.name=="VR-96 distant");
            var levels=fieldArt.GetComponent<LODGroup>().GetLODs();
            Assert(levels.Length==2&&levels[0].renderers.Contains(fieldArt.Tube)&&levels[1].renderers.Contains(silhouette),
                "Incorrect field silhouette grouping");
        }
        if(n==22)
        {
            departure=team.Members[0].Part.transform.position.ToGlobalPosition();
            var point=team.transform.position+Vector3.forward*28;
            Assert(SquadCommandUI.TryMapGround(point.ToGlobalPosition(),out var floor),"No march route");
            var result=MapOrderReceipt.Apply(player,MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},floor,false));
            Assert(result.Accepted==1,"March rejected "+result.Text);
        }
        if(n==24)NavigationPolicy.Hold(team);
    }
    void Observer()
    {
        if(!CameraStateManager.i||!CameraStateManager.i.mainCamera)return;
        var eye=CameraStateManager.i.mainCamera;
        bool fieldShot=seen>=25;
        bool march=seen==22||seen==23;
        var member=team.Members[0];
        var body=member.Part.transform;
        var center=fieldShot?field.transform.position+Vector3.up*.83f:
            march?body.position+Vector3.up*1.04f+body.forward*.26f:portableArt.transform.position-Vector3.up*.35f;
        var basis=fieldShot?field.Turret.transform.rotation:march?body.rotation:portableArt.transform.rotation;
        var offset=seen switch {
            20=>new Vector3(-2.44f,.56f,1.58f),21=>new Vector3(1.82f,.47f,-1.89f),
            22=>new Vector3(-2.47f,.36f,.81f),23=>new Vector3(1.91f,.52f,1.86f),
            24=>new Vector3(-1.6f,.63f,-1.98f),25=>new Vector3(2.93f,.77f,1.79f),
            26=>new Vector3(-2.53f,.94f,-2.14f),27=>new Vector3(-130,44,-112),_=>new Vector3(-2.36f,.46f,1.76f)};
        var eyeAt=center+basis*offset;
        eye.transform.SetPositionAndRotation(eyeAt,Quaternion.LookRotation(center-eyeAt));
        eye.fieldOfView=seen==27?62f:42f;
        if(!worn&&member.Model.DetailedRig)
        {
            worn=body.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r=>r.name=="VR-96 folded tripod");
            if(worn)
            {
                var levels=member.Model.LOD.GetLODs();
                foldedLod=levels.Length==2&&levels[0].renderers.Contains(worn)&&!levels[1].renderers.Contains(worn);
                seatedLod=levels[0].renderers.Contains(portableArt.Tube)&&!levels[1].renderers.Contains(portableArt.Tube);
            }
        }
        if(Unpacked&&member.Model.DetailedRig&&portableArt.Tube.isVisible)
        {
            changedPose=seen==24;
            var g=F.Get<Transform[]>(member.Weapon,"muzzles")[0];
            tipError=Vector3.Distance(portableArt.Tube.transform.TransformPoint(Vector3.forward*VcsRecoilless.Length),g.position);
            var pose=body.GetComponent<SoldierAppearance>()?.weaponPose;
            if(pose!=null&&pose.hands[0]&&pose.hands[1])
                gripError=Mathf.Max(Vector3.Distance(pose.hands[0].position,portableArt.transform.TransformPoint(VcsRecoilless.Handles-Vector3.right*VcsRecoilless.GripWidth)),
                    Vector3.Distance(pose.hands[1].position,portableArt.transform.TransformPoint(VcsRecoilless.Handles+Vector3.right*VcsRecoilless.GripWidth)));
        }
        if(march)
        {
            walked=Vector3.Distance(body.position,departure.ToLocalPosition());
            if(!Unpacked&&worn&&worn.enabled&&worn.gameObject.activeInHierarchy&&worn.isVisible&&walked>1.3f)
                packingVisible=true;
        }
        if(fieldShot&&field.ReadyCrew==2&&fieldArt.Tube.isVisible)crewSeen=true;
        if(seen==27&&silhouette.isVisible&&!fieldArt.Tube.isVisible)distant=true;
    }
    void Action(int n)
    {
        seen=n;
        if(n>=20&&n<29){Showcase(n);return;}
        if(SightTest){sightFrames=0;elevation=-99;return;}
        switch(n)
        {
            case 1:VcsLink.Take(team,0);break;
            case 41:
                Assert(late&&!host&&Free&&HeldStroke,"Unexpected early client ownership");
                VcsLink.Take(team,0);break;
            case 42:
                Assert(late&&host&&HeldStroke&&VcsLink.Local==team,"Host interlock displaced");
                cycle=-1;dragTime=0;break;
            case 3:case 9:
                Assert(AtGun&&Feed.Open&&VcsLink.Shots==1,"Unexpected first shot state");
                cycle=-1;drag=finished=0;dragTime=0;break;
            case 4:case 10:
                Assert(Loaded&&VcsLink.Shots==1,"Interlock did not reset");
                break;
            case 5:case 11:VcsLink.Release();break;
            case 6:Place();break;
            case 14:SupplyBetweenLeases();break;
            case 7:VcsLink.Take(crew,0);break;
            case 13:
                Assert(Headless&&!host&&VcsLink.Local==crew&&field&&Gunner!=null,"Missing client assignment");
                VcsTools.Station(crew,Gunner,field);break;
            case 12:Assert(host&&Free,"AI handback needs an unoccupied gun");break;
        }
    }
    void LateUpdate()
    {
        if(!probe||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!ready){Find();return;}
            if(!field&&!host)field=FieldEmplacements.Live.FirstOrDefault(f=>f!=placed&&VcsRecoilless.Is(f));
            if(late&&host&&step.Value==0)EarlyStart();
            else if(step.Value!=seen)Action(step.Value);
            if(late&&!host&&seen==41&&Free&&HeldStroke&&
               Vcs.Notice?.Contains("Another player")==true)refused=true;
            Record(team,ref stageMask,ref partialMask);
            Record(crew,ref fieldStage,ref fieldPartial);
            if(Gunner!=null){Vcs.Yaw=AimYaw;Vcs.Pitch=AimPitch;}
            if((seen==3||seen==9)&&!Headless)Gesture();
            if(seen==12&&host)Enemy();
            if(seen>=20&&seen<29)Observer();
        }
        catch(Exception ex){Failure(ex.ToString());}
    }
}
