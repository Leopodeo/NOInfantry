using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.visuals","VCS shoulder camera and idle gun checks","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    // Keep the actual saved loadout and stock spawner. Only trim optional
    // weapon lists from the framework's oversized hardpoint-count reply.
    static int sets;
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        var h=new Harmony("leo.vcs.visuals");
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
        var input=new HarmonyMethod(typeof(VcsPeerTest),nameof(AllowFrameworkKeys));
        h.Patch(AccessTools.PropertyGetter(typeof(VcsView),"Blocked"),transpiler:input);
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),transpiler:input);
        // Probe-only getter override exercises both sights without touching the user's config.
        h.Patch(AccessTools.PropertyGetter(typeof(VcsSettings),"Irons"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Settings)));
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        sets=rows.Count;
        foreach(var row in rows)row.Remove("mounts");
    }
    // The minimized runner sends the ordinary key events without OS focus.
    // Leave all menu, map, pause and text-entry guards in place.
    static IEnumerable<CodeInstruction> AllowFrameworkKeys(IEnumerable<CodeInstruction> instructions)
    {
        var focus=AccessTools.PropertyGetter(typeof(Application),"isFocused");
        foreach(var op in instructions)
        {
            if(op.Calls(focus)){op.opcode=OpCodes.Ldc_I4_1;op.operand=null;}
            yield return op;
        }
    }

    static bool irons;
    static void Settings(ref bool __result)=>__result=irons;
#if STATIONS
    static readonly bool Stations=true;
    readonly string[] keys={"MANPADS","PARA_AA","CANNON120"};
#else
    static readonly bool Stations=false;
    readonly string[] keys={"RIFLE_SQUAD","SNIPER_TEAM","MG_TEAM"};
#endif
    // Allow the seated camera to hide the 120 mm model for its full-screen
    // sight, while requiring the physical handwheel in both direct views.
    Transform Mount
    {
        get
        {
            if(!Stations||!Control||!VcsView.Camera||VcsKit.DrawTime>.001f||VcsKit.Zoomed)return null;
            var cam=VcsView.Camera.transform;
            for(int i=0;i<cam.childCount;i++)
            {
                var shoulder=cam.GetChild(i);
                if(shoulder.name=="VCS / shoulder"&&shoulder.gameObject.activeInHierarchy)return shoulder;
            }
            return null;
        }
    }
    bool Wheel
    {
        get
        {
            var mount=Mount;if(!mount)return false;
            var feed=mount.Find("Feed");
            var part=feed&&feed.gameObject.activeInHierarchy?feed.GetComponent<MeshFilter>():null;
            return part&&part.sharedMesh&&part.sharedMesh.name.EndsWith("Breech handwheel");
        }
    }
    bool StationModel=>Stations&&Control&&VcsKit.DrawTime<=.001f&&
        (which==0?VcsKit.Slot==1&&gunner.Role==Role.Manpads&&Mount:
         which==1?VcsKit.Slot==2&&AirDefense.HasCannon(team.Spec,gunner.Role)&&Mount&&Deployed:
         CannonRules.IsGun(gunner.Weapon)&&Deployed&&
         (VcsKit.Slot==2?(VcsKit.Zoomed&&ADS||Wheel):
         VcsKit.Slot==1&&CannonRules.IsLauncher(gunner)&&Wheel));
    bool Glass
    {
        get
        {
            var mount=Mount;if(!mount)return false;
            var receiver=mount.Find("Receiver");
            if(!receiver)return false;
            for(int j=0;j<receiver.childCount;j++)if(receiver.GetChild(j).name=="VCS / lens")return true;
            return false;
        }
    }
    int which,stage,errors,restores,ammo,initial,shots,rifleShots,sniperShots,mgShots;
    bool sawReflex,sawIron,scope,ready,sleeping,restored,reloaded;
    float start;
    string reason="",weapon="";
    Squad team;
    Member gunner;
    Gun gun;
    ulong owner;
    bool Control=>team&&VcsLink.Local==team&&VcsView.Active&&VcsLink.Index==0&&
        team.Mode==SquadMode.Ground&&team.Members[0]==gunner&&VcsMotor.Driver(gunner)!=null;
    bool ADS=>Control&&Vcs.Aim>.985f;
    bool Deployed=>team&&gunner!=null&&Emplacements.Deployed(team,gunner,team.WalkingSpeed)&&
        !team.HasDestination&&!team.HoldFire;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>
    {
        {"selected",stage==3?keys[which]:""},{"control",stage==4&&Control?keys[which]:""},
        {"hip",Control&&Vcs.Aim<.01f&&!VcsKit.Zoomed},{"ads",ADS},{"reflex",sawReflex},{"iron",sawIron},
        {"rifle",rifleShots},{"scope",scope},{"heavy",sniperShots},{"mg",mgShots},{"ready",ready},
        {"reload",VcsLink.Reloading},{"reloaded",reloaded},{"sleeping",sleeping},{"weapon",weapon},
        {"ammo",ammo},{"initial",initial},{"shots",shots},{"slot",(int)VcsKit.Slot},{"restored",restored},
        {"restores",restores},{"errors",errors},{"reason",reason},{"notice",Vcs.Notice??""},
        {"station",StationModel},{"stationAds",StationModel&&ADS},{"wheel",Wheel},{"glass",Glass},
        {"surface",Stations&&Control?VcsKit.Name(gunner,VcsKit.Slot):""},{"zoomed",VcsKit.Zoomed}
    };
    void LateUpdate()
    {
        if(errors!=0||restored||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(!GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ==null||!player.Aircraft)return;
            if(!team)team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key==keys[which]&&SquadOwnership.CanCommand(x,player));
            if(!team)return;
            if(stage==0)
            {
                if(!player.Aircraft.IsLanded()||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)return;
                if(VcsRules.Leader(team)!=0)return;
                gunner=team.Members[0];gun=gunner.Weapon as Gun;owner=team.CommandOwner;
                if(!gun)throw new InvalidOperationException("Missing native primary");
                NavigationPolicy.Hold(team);
                start=Time.time;stage=1;
            }
            if(stage==1&&Time.time-start>1.5f&&((Stations?which==0:which!=2)||Deployed))
            {DynamicMap.i.Maximize();stage=2;start=Time.time;}
            if(stage==2&&Time.time-start>.55f)
            {
                DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(team.Vehicle);
                if(NativeInfantryPage.Selection(DynamicMap.i).Contains(team))stage=3;
            }
            if(stage==3&&Control)
            {
                stage=4;start=Time.time;shots=0;weapon=gun.info.shortName;initial=ammo=SquadSupply.GunAmmo(gun);
                if(!Stations&&which==1&&(!VcsVisualMotion.Heavy(gunner)||weapon!="20 mm AMR"||gun.GetAmmoLoaded()!=3))
                    throw new InvalidOperationException("Wrong heavy profile "+weapon+" "+gun.GetAmmoLoaded());
            }
            if(stage!=4)return;
            if(Control)
            {
                ammo=SquadSupply.GunAmmo(gun);
                shots=Math.Max(shots,VcsLink.Shots);
                if(Stations)return;
                bool spent=ammo<initial&&shots>0;
                if(which==0)
                {
                    if(ADS&&!irons&&!VcsKit.Zoomed)sawReflex=true;
                    if(sawReflex&&Vcs.Aim<.01f&&!Vcs.Current.Aim)irons=true;
                    if(ADS&&VcsVisualMotion.Iron(gunner))sawIron=true;
                    if(spent)rifleShots=shots;
                    if(rifleShots>0&&VcsLink.Reloading)reloaded=true;
                }
                if(which==1)
                {
                    if(ADS&&VcsKit.Zoomed&&!VcsVisualMotion.Iron(gunner))scope=true;
                    if(scope&&spent)sniperShots=shots;
                }
                if(which==2)
                {
                    if(!Vcs.Current.Fire&&!gun.enabled)sleeping=true;
                    if(Deployed&&VcsKit.Slot==2&&Time.time-start>2.3f&&!Vcs.Current.Fire)ready=true;
                    if(ready&&spent&&Deployed)mgShots=shots;
                }
                return;
            }
            if(VcsLink.Local||VcsView.Active)return;
            var camera=CameraStateManager.i;
            if(team.CommandOwner!=owner||team.Members.Any(m=>VcsMotor.Driver(m)!=null)||
               camera.followingUnit!=player.Aircraft||(camera.currentState!=camera.cockpitState&&camera.currentState!=camera.chaseState))return;
            restores++;irons=false;
            if(which==2){restored=restores==3;return;}
            team=null;gunner=null;gun=null;which++;stage=0;
        }
        catch(Exception ex){errors++;reason=ex.Message;Logger.LogError(ex);}
    }
}
