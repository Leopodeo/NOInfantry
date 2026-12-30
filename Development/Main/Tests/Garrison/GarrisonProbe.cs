using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using Object=UnityEngine.Object;

// Isolated fixture. Never included in either player's release DLL.
[BepInPlugin(Id,"BattleSpace Garrison Regression","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class GarrisonProbe:BaseUnityPlugin
{
    const string Id="leo.vcs.garrison";
    const int Barricade=5;
    static GarrisonProbe active;
    ConfigEntry<int> step;
    Harmony monitor;
    Squad team,engineers;
    EngineeringWork work;
    FactionHQ own;
    Unit target;
    GameObject wall;
    int phase,missiles,rockets,stock;
    float since,seen,first=-1,highest;
    bool constraints,cancelled,shots,mirrored,armed,completed,inspected;
    string error="",siteError="";
    delegate bool Meter(EngineeringWork work,out int index,out bool building,out float fraction,out int seconds);
    Meter meter;

    public Dictionary<string,object> AgenticState()=>new()
    {
        ["phase"]=phase,["constraints"]=constraints,["cancelled"]=cancelled,
        ["shots"]=shots,["guided"]=missiles,["rpg"]=rockets,["mirrored"]=mirrored,
        ["progress"]=highest,["completed"]=completed,["error"]=error,["site_error"]=siteError
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic")){enabled=false;return;}
        active=this;
        step=Config.Bind("Probe","Step",0,"1 starts the host fixture after both players arrive.");
        monitor=new Harmony(Id);
        monitor.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(GarrisonProbe),nameof(CountOnly)));
        monitor.Patch(AccessTools.Method(typeof(Spawner),"SpawnMissile",new[]{
            typeof(MissileDefinition),typeof(Vector3),typeof(Quaternion),typeof(Vector3),typeof(Unit),typeof(Unit)}),
            postfix:new HarmonyMethod(typeof(GarrisonProbe),nameof(Flight)));
        monitor.Patch(AccessTools.Method(typeof(Gun),"Fire"),
            postfix:new HarmonyMethod(typeof(GarrisonProbe),nameof(LateHold)));
    }
    // Keep only hardpoint set summaries for the two fixture aircraft.
    // The scenario samples no individual mounts. Gameplay is untouched.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result!=null&&__result.TryGetValue("sets",out var sets)&&
            sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    void OnDestroy()
    {
        if(wall)Destroy(wall);
        monitor?.UnpatchSelf();
        if(active==this)active=null;
    }
    void Fail(string message)
    {
        if(error.Length>0)return;
        error=message;Logger.LogError(message);
        if(wall)Destroy(wall);
        if(team&&team.Server)team.HoldFire=true;
    }
    static void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    void Next(){phase++;since=Time.time;Logger.LogInfo($"Garrison phase {phase}");}
    bool Has(int rounds)=>ShortAT.Remaining(team.Members[0].Secondary)==rounds&&
        ShortAT.Remaining(team.Members[2].Secondary)==rounds;

    // A real trigger pull has already been accepted. Change the squad order
    // before native physics has had a chance to spend the queued rocket.
    static void LateHold(Gun __instance)
    {
        var p=active;
        if(!p||p.phase!=3||!p.team||__instance!=p.team.Members[2].Secondary||
            F.Get<int>(__instance,"ticksSinceTriggerPull")>=2)return;
        p.team.HoldFire=true;p.Next();
    }
    static void Flight(MissileDefinition __0,Vector3 __1,Quaternion __2,Unit __4,Unit __5,Missile __result)
    {
        var p=active;
        if(!p||!p.team||!p.team.Server||__5!=p.team.Vehicle)return;
        bool guided=__0==((MissileLauncher)p.team.Members[0].Secondary).missile;
        int i=guided?0:2;
        var windows=p.team.ShelterWindows;
        if(!__result||p.phase!=5||p.team.HoldFire||windows==null||!UrbanShelter.Inside(p.team,i)||
            (guided?__4!=p.target:__4||__0!=F.Get<MissileDefinition>(p.team.Members[2].Secondary,"guidedProjectile")))
        {p.Fail($"Invalid launch, phase {p.phase}, role {i}");return;}
        var outward=p.team.transform.TransformDirection(windows.Line.Outward);
        var expected=windows.Muzzle(p.team,i)+outward*.45f;
        if(Vector3.Distance(__1,expected)>.12f||Vector3.Dot(__2*Vector3.forward,outward)<.5f)
        {p.Fail("Wrong room, inward shot or interior muzzle");return;}
        if(guided)p.missiles++;else p.rockets++;
    }

    void Update()
    {
        if(error.Length!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||!Spawner.i||
            !GameManager.GetLocalPlayer<Player>(out var player)||!player||!player.HQ)return;
        try
        {
            own=player.HQ;
            engineers??=Find("ENGINEER");
            if(!engineers)return;
            work??=engineers.GetComponent<EngineeringWork>();
            if(!work)return;
            if(meter==null)
            {
                var getter=AccessTools.Field(AccessTools.TypeByName("NOInfantry.Squads.VcsHud"),"readBuildMeter")?.GetValue(null) as Delegate;
                Check(getter!=null,"Expansion did not discover the optional build meter");
                meter=(Meter)Delegate.CreateDelegate(typeof(Meter),getter.Method);
            }
            if(engineers.Server)
            {
                if(step.Value!=1)return;
                Host(player);
            }
            else
            {
                team??=Find("AT_SQUAD");
                if(team&&team.ShelterWindows!=null&&UrbanShelter.Inside(team,0)&&UrbanShelter.Inside(team,2))
                {
                    armed|=Has(1);
                    mirrored|=armed&&Has(0);
                }
            }
            ObserveBuild();
        }
        catch(Exception ex){Fail(ex.ToString());}
    }
    Squad Find(string key)=>Squad.Live.FirstOrDefault(s=>s&&s.Initialized&&s.Vehicle&&
        s.Vehicle.HQ.Value==own&&s.Spec.Key==key);

    void ObserveBuild()
    {
        if(completed)return;
        if(meter(work,out int recipe,out bool building,out float fraction,out int seconds))
        {
            Check(recipe==Barricade&&fraction>=0&&fraction<=1&&seconds>=0&&seconds<=10,"Bad project state");
            if(!building)return;
            if(first<0)first=fraction;
            Check(fraction+.12f>=highest,"Project restarted without a new order");
            highest=Mathf.Max(highest,fraction);
        }
        else if(first>=0)
        {
            Check(first<.5f&&highest>.78f,"Meter did not advance to completion");
            if(engineers.Server)Check(work.LastStructure&&stock-SupportTeams.Materials(engineers)==
                EngineerRecipes.Costs[Barricade],"Wrong structure or cost");
            completed=true;
        }
    }

    void Host(Player player)
    {
        if(phase==0)
        {
            var enemy=Object.FindObjectsOfType<FactionHQ>().First(h=>h.IsServer&&h!=own);
            SetupStreet(enemy);
            stock=SupportTeams.Materials(engineers);
            if(!OrderBarricade(player))Logger.LogError(siteError);
            Next();return;
        }
        if(phase>=6)return;
        Check(team&&team.ShelterWindows!=null&&UrbanShelter.Inside(team,0)&&UrbanShelter.Inside(team,2),"Left the facade");
        if(Time.time>=seen&&target&&!target.disabled){IndirectChecks068.Observe(own,target);seen=Time.time+.35f;}
        if(phase<5)Check(Has(1)&&missiles+rockets==0,"A held, blocked or cancelled shot spent ammunition");
        var windows=team.ShelterWindows;
        float age=Time.time-since;
        if(phase==1&&age>2)
        {
            Logger.LogInfo("Held guided baseline "+LaunchReport(0));
            Check(windows.CanTarget(team,team.Members[0],target),"No clear guided launch before hold test "+LaunchReport(0));
            wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.layer=PhysicsLayers.Statics;
            var from=windows.Muzzle(team,0);
            var delta=RocketFireControl.TargetPoint(target)-from;
            wall.transform.SetPositionAndRotation(from+delta*.35f,Quaternion.LookRotation(delta));
            wall.transform.localScale=new Vector3(12,10,.5f);
            Physics.SyncTransforms();
            team.HoldFire=false;Next();
        }
        else if(phase==2&&age>2.2f)
        {
            Check(!windows.CanTarget(team,team.Members[0],target),"Blocker did not occlude the facade");
            // Stage the RPG alone first, even on a host that samples both
            // launchers on the same scan. The guided round remains in store.
            F.Set(team.Members[0].Secondary,"lastFired",Time.timeSinceLevelLoad);
            wall.SetActive(false);Destroy(wall);Physics.SyncTransforms();
            constraints=true;Next();
        }
        else if(phase==3&&age>6)
            Fail("RPG did not queue before the guided station recovered. "+LaunchReport(2));
        else if(phase==3&&age>1.8f&&!inspected)
        {
            inspected=true;
            Logger.LogInfo("RPG queue baseline "+LaunchReport(2));
        }
        else if(phase==4&&age>.65f)
        {
            F.Set(team.Members[0].Secondary,"lastFired",-100f);
            cancelled=true;team.HoldFire=false;Next();
        }
        else if(phase==5&&missiles+rockets>=2)
        {
            Check(missiles==1&&rockets==1&&Has(0),"Expected one round from each weapon");
            team.HoldFire=true;shots=true;Next();
        }
        else if(age>10)Fail($"Stalled in phase {phase}, guided {missiles}, rockets {rockets}, "+
            $"guided {LaunchReport(0)}, RPG {LaunchReport(2)}");
    }

    string LaunchReport(int i)
    {
        if(!team||!target||team.ShelterWindows==null)return "Missing team, facade or target";
        var m=team.Members[i];
        var w=m.Secondary;
        var windows=team.ShelterWindows;
        Vector3 point=RocketFireControl.TargetPoint(target);
        bool surface=windows.SurfacePose(team,i,point-team.transform.TransformPoint(windows.Line.Center),out var window,out var facing);
        var origin=window+facing*.45f;
        var delta=point-origin;
        var limits=w.info.targetRequirements;
        var path=ShotPath.Segment(origin,point,team.Vehicle,target);
        var nozzle=ShotPath.Segment(window,origin,team.Vehicle,null);
        var report=$"slot={i}/{m.RuntimeIndex} weapon={w.info.shortName} alive={m.Part.hitPoints>0&&!m.Model.Dead} "+
            $"eligible={UrbanWindowFire.Portable(m)} window={windows.HasWindow(i)} inside={UrbanShelter.Inside(team,i)} "+
            $"known={NativeContacts.KnownEnemy(own,target)} suitable={LauncherLoadout.Appropriate(m,target)} "+
            $"range={delta.magnitude:F1} limits={limits.minRange:F1}..{limits.maxRange:F1} surface={surface} "+
            $"outward={Vector3.Dot(delta.normalized,facing):F2} line={path} muzzle={nozzle} "+
            $"impact={CombatSafety.FriendlyImpactClear(team,point.ToGlobalPosition())} ammo={w.GetAmmoLoaded()}/{ShortAT.Remaining(w)}";
        if(w is Gun gun)
        {
            bool solved=RocketFireControl.DirectLead(delta,MortarFireControl.EstimatedTargetVelocity(target),
                gun.info.muzzleVelocity,out var aim);
            var stations=F.Get<WeaponStation[]>(m.SecondaryTurret,"weaponStations");
            float recovery=F.Get<float>(gun,"fireInterval")-Time.timeSinceLevelLoad+F.Get<float>(gun,"lastFired");
            return report+$" motion={MortarFireControl.MotionReady(target)} solved={solved} "+
                $"owner={gun.attachedUnit==team.Vehicle} targetable={windows.CanTarget(team,m,target)} "+
                $"station={stations?[0]?.Ammo} trigger={F.Get<int>(gun,"ticksSinceTriggerPull")} "+
                $"recovery={recovery:F2} reload={gun.GetReloadProgress():F2} axis={Vector3.Dot(aim,facing):F2} "+
                $"arc={solved&&ShotPath.Ballistic(origin,aim,gun.info.muzzleVelocity,9.81f*gun.info.gravMult,team.Vehicle,target)} "+
                $"motor={solved&&MotorPath(origin,aim,gun.info.muzzleVelocity,delta.magnitude)}";
        }
        var kick=F.Get<Vector3>(w,"ejectionVelocity");
        var axis=kick.sqrMagnitude>.01f?Quaternion.LookRotation(delta)*kick.normalized:delta.normalized;
        return report+$" axis={Vector3.Dot(axis,facing):F2} ejection={ShotPath.Segment(origin,origin+axis*18f,team.Vehicle,target)}";
    }

    // Diagnostic only. Sample the stationary fixture's path with the same
    // motor as the lead solver, without authorizing or spawning a shot.
    bool MotorPath(Vector3 start,Vector3 axis,float speed,float distance)
    {
        float low=0,high=distance/speed*1.25f;
        var point=RocketFireControl.TargetPoint(target)-start;
        float reach=new Vector2(point.x,point.z).magnitude;
        float horizontal=new Vector2(axis.x,axis.z).magnitude;
        for(int i=0;i<20;i++)
        {
            float t=(low+high)*.5f;
            if(RocketFireControl.AxialDistance(t,speed)*horizontal<reach)low=t;
            else high=t;
        }
        var previous=start;
        int n=Mathf.Max(12,Mathf.CeilToInt(distance/25f));
        for(int i=1;i<=n;i++)
        {
            float t=high*i/n;
            var next=start+axis*RocketFireControl.AxialDistance(t,speed)+Vector3.down*(4.905f*t*t);
            if(!ShotPath.Segment(previous,next,team.Vehicle,target))return false;
            previous=next;
        }
        return true;
    }

    // Search near the actual mission spawn first. Airfield scenery can
    // cover the entire initial ring. Use the same support, footprint and
    // route checks as the command map, then submit the real build order.
    bool OrderBarricade(Player player)
    {
        var start=engineers.transform.position;
        int tested=0;
        string reason="No dry supported ground";
        foreach(float radius in new[]{6f,8f,10f,11.5f,4f,14f,18f,23f,30f,40f,52f,68f,88f,110f})
        {
            int samples=radius<12?24:48;
            for(int i=0;i<samples;i++)
            {
                tested++;
                var p=start+Quaternion.Euler(0,360f*i/samples,0)*Vector3.forward*radius;
                if(!SquadCommandUI.TryMapGround(p.ToGlobalPosition(),out var supported))continue;
                var guess=supported.ToLocalPosition()-Vector3.up*NOInfantry.Squads.Plugin.GroundHeight.Value;
                if(!EngineeringWork.ValidGunSite(engineers,guess,out var ground,out reason,Barricade))continue;
                var site=ground.ToGlobalPosition();
                if((ground-start).sqrMagnitude>144&&!RoadRoute.DirectClear(engineers,start.ToGlobalPosition(),site))
                {reason="No clear approach";continue;}
                reason=EngineeringWork.OrderBuild(engineers,Barricade,site,player);
                if(!work.TryProgress(out _))continue;
                Logger.LogInfo($"Barricade accepted on probe {tested}, distance {Vector3.Distance(start,ground):F1} m");
                return true;
            }
        }
        siteError=$"No valid barricade site after {tested} native checks, last result {reason}";
        return false;
    }

    // One bounded setup pass on real city shells. Keep the two firing rooms
    // on the same frontage so the native spawn positions can be checked.
    void SetupStreet(FactionHQ enemy)
    {
        var near=engineers.transform.position;
        // The shoulder AT-145 inherits its minimum from the game's ATGM
        // emplacement. Use the same margin as the moving-launcher fixture.
        var stock=Encyclopedia.i.buildings.First(x=>x.name=="Emplacement1_ATGM").unitPrefab
            .GetComponentInChildren<MissileLauncher>(true).info.targetRequirements;
        float min=Mathf.Max(30f,stock.minRange)+25f;
        float max=Mathf.Min(NOInfantry.Squads.Plugin.ShortATRange.Value,NOInfantry.Squads.Plugin.ATRange.Value)-25;
        Check(min<max,$"Launcher envelopes do not overlap at the tested limits {min:F0}..{max:F0}");
        float best=Mathf.Clamp(Mathf.Max(450f,stock.minRange+125f),min,max);
        var ranges=new[]{best,Mathf.Lerp(min,best,.7f),Mathf.Lerp(min,best,.4f),Mathf.Lerp(min,best,.2f),min};
        Logger.LogInfo($"Native AT minimum {stock.minRange:F1}, preferred range {best:F1}, common range {min:F1}..{max:F1}");
        foreach(var house in Object.FindObjectsByType<MapBuilding>(FindObjectsSortMode.None)
            .Where(UrbanShelter.IsCityBuilding).OrderBy(h=>(h.transform.position-near).sqrMagnitude).Take(120))
        {
            var shell=house.GetComponentInChildren<Collider>();
            if(!shell)continue;
            var bounds=shell.bounds;
            for(int side=0;side<4;side++)
            {
                var axis=Quaternion.Euler(0,90*side,0)*Vector3.forward;
                var probe=bounds.center+axis*((side%2==0?bounds.extents.z:bounds.extents.x)+5);
                probe.y=bounds.max.y+8;
                if(!Floor(probe,out var street)||!UrbanShelter.TryFind(street,4,out var building,
                    out var rooms,out var line)||(line.Mask&5)!=5)continue;
                foreach(float distance in ranges)
                foreach(float offset in new[]{0f,15f,-15f,30f,-30f,40f,-40f})
                {
                    var far=line.Center+Quaternion.Euler(0,offset,0)*line.Outward*distance+Vector3.up*35;
                    if(!Floor(far,out var destination)||Mathf.Abs(destination.y-street.y)>distance*.10f)continue;
                    // A ray to a guessed 1.25 m point can clear a low ridge
                    // while the actual centre of mass remains hidden behind it.
                    var low=destination+Vector3.up*.25f;
                    var high=destination+Vector3.up*2f;
                    var guide=line.Window(0,4)+line.Outward*.67f;
                    var rocket=line.Window(2,4)+line.Outward*.67f;
                    if(!ShotPath.Segment(guide,low,null,null)||!ShotPath.Segment(rocket,low,null,null)||
                       !ShotPath.Segment(guide,high,null,null)||!ShotPath.Segment(rocket,high,null,null)||
                       !ShotPath.Segment(guide,guide+Quaternion.LookRotation(high-guide)*new Vector3(0,2.2f,18f),null,null))
                        continue;
                    int index=Array.FindIndex(Catalog.Specs,s=>s.Key=="AT_SQUAD");
                    team=IndirectChecks068.Spawn(index,street,own);
                    team.SafeDropUntil=0;
                    foreach(int i in new[]{0,2})
                    {
                        var w=team.Members[i].Secondary;
                        ShortAT.Restore(w,1);
                        F.Set(w,"lastFired",-100f);
                    }
                    UrbanShelter.Enter(team,building,rooms,line,false);
                    team.PushWeaponState=true;SquadNet.Dirty=true;
                    target=IndirectChecks068.Target(destination+Vector3.up*.25f,enemy);
                    foreach(var part in target.GetAllParts())if(part)part.hitPoints=100000;
                    Physics.SyncTransforms();
                    IndirectChecks068.Observe(own,target);
                    return;
                }
            }
        }
        throw new InvalidOperationException("No city facade with two clear front windows");
    }
    static bool Floor(Vector3 probe,out Vector3 street)
    {
        street=default;
        if(!Physics.Raycast(probe,Vector3.down,out var hit,350,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
            hit.collider.GetComponentInParent<MapBuilding>()||hit.normal.y<.85f||hit.point.y<Datum.LocalSeaY+1)return false;
        street=hit.point+Vector3.up*.09f;return true;
    }
}
