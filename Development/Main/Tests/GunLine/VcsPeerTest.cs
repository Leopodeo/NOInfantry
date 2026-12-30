using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;
using System.Reflection.Emit;
[BepInPlugin("leo.vcs.gunline","Range scene checks","1.0.0")]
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
        var h=hooks=new Harmony("leo.vcs.gunline");
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type!="UtilityHelo1"||!__result.TryGetValue("sets",out var value)||
            !(value is List<Dictionary<string,object>> rows))return;
        sets=rows.Count;
        foreach(var row in rows)row.Remove("mounts");
    }

    Harmony hooks;
    bool ready,inventory,foundGun;
    int near,far,errors;
    float parked;
    void OnDestroy(){hooks?.UnpatchSelf();}
    public Dictionary<string,object> AgenticState()=>new(){
        {"ready",ready},{"inventory",inventory},{"gun",foundGun},
        {"near",near},{"far",far},{"errors",errors}
    };
    void LateUpdate()
    {
        if(hooks==null||errors!=0||ready||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player.HQ||!player.Aircraft||!player.Aircraft.IsLanded())return;
        if(parked==0)parked=Time.time;
        if(Time.time-parked<4.5f)return;
        try
        {
            var tube=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="GROUND_MORTAR"&&SquadOwnership.CanCommand(x,player));
            var team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Spec.Key=="CREWMEN"&&SquadOwnership.CanCommand(x,player));
            var field=FindObjectsOfType<FieldWeapon>().FirstOrDefault(f=>f&&f.Kind==3&&f.Vehicle&&f.Vehicle.NetworkHQ==player.HQ);
            inventory=tube&&team;
            foundGun=field&&field.Gun&&field.AssignedCrew==0;
            if(team&&field)
            {
                var place=field.transform.position.ToGlobalPosition();
                Logger.LogInfo($"RANGE gun {place.x:F1}/{place.y:F1}/{place.z:F1} crew gap={Vector3.Distance(field.transform.position,team.Members[0].Part.transform.position):F2} hp={field.Vehicle.disabled} ammo={SquadSupply.GunAmmo(field.Gun)}");
            }
            if(tube)
            {
                var p0=tube.transform.position.ToGlobalPosition();
                Logger.LogInfo($"RANGE tube {p0.x:F1}/{p0.y:F1}/{p0.z:F1} auto={tube.MortarAutomatic} dug={tube.DugIn} fire={tube.HoldFire}");
                near=Survey(tube.Members[0].Weapon as Gun,tube,new[]{4700,5100,4350,3820,5410,4000,4790});
                if(foundGun)far=Survey(field.Gun,team,new[]{16500,21700,23900,18600,11300,13700,15300});
            }
            // The eastern overlook can appear clear on the map even where
            // there is a small masking ridge. Survey both weapon heights.
            var start=new GlobalPosition(27914,139,-19320);
            if(SquadCommandUI.TryMapGround(start,out var basePoint))
            {
                var origin=basePoint.ToLocalPosition();
                Logger.LogInfo($"WATCH ground {origin} {basePoint}");
                int accepted=0;
                foreach(int bearing in new[]{90,78,69,62,107,112,119,124,145,151,154,168})
                    foreach(int distance in new[]{2450,2020,1640,1380,1080,860,730})
                    {
                        var dir=Quaternion.Euler(0,bearing,0)*Vector3.forward;
                        var cross=Vector3.Cross(dir,Vector3.up)*5;
                        if(!SquadCommandUI.TryMapGround((origin+dir*distance).ToGlobalPosition(),out var p))continue;
                        var target=p.ToLocalPosition();
                        bool valid=true;
                        foreach(var off in new[]{Vector3.zero,cross,-cross,dir*5,-dir*5})
                        {
                            if(!SquadCommandUI.TryMapGround((target+off).ToGlobalPosition(),out var u)||
                                Mathf.Abs(p.y-u.y)>1.65f||!ShotPath.Segment(origin+Vector3.up*1.65f,u.ToLocalPosition()+Vector3.up*.65f,null,null)){valid=false;break;}
                        }
                        if(!valid)continue;
                        Logger.LogInfo($"WATCH candidate {bearing} {distance} {p}");
                        accepted++;break;
                    }
                Logger.LogInfo("WATCH valid "+accepted);
            }
            ready=true;
        }
        catch(Exception e){Logger.LogError(e);errors++;}
    }

    int Survey(Gun gun,Squad team,int[] ranges)
    {
        int count=0;
        foreach(int distance in ranges)
        foreach(int az in new[]{0,10,-10,-20,20,-30,-40,30})
        {
            var target=team.transform.position+Quaternion.Euler(0,az,0)*Vector3.forward*distance;
            if(!SquadCommandUI.TryMapGround(target.ToGlobalPosition(),out var p)||!CombatSafety.FriendlyImpactClear(team,p)||
                !MortarTrajectory.Try(gun,p,Vector3.zero,null,out _,out _))continue;
            if(!SquadCommandUI.TryMapGround(new GlobalPosition(p.x+155,0,p.z+70),out var spare))continue;
            foreach(var post in new[]{new Vector3(-750,0,410),new Vector3(700,0,-410),new Vector3(250,0,-680),
                new Vector3(840,0,230),new Vector3(-660,0,-150),new Vector3(0,0,680)})
            {
                if(!SquadCommandUI.TryMapGround((target+post).ToGlobalPosition(),out var at))continue;
                if(!ShotPath.Segment(at.ToLocalPosition()+Vector3.up*1.35f,p.ToLocalPosition()+Vector3.up*1.85f,null,null)||
                    !ShotPath.Segment(at.ToLocalPosition()+Vector3.up*1.35f,spare.ToLocalPosition()+Vector3.up*1.85f,null,null))continue;
                Logger.LogInfo($"RANGE d={distance} b={az} target={p.x:F1},{p.y:F1},{p.z:F1} other={spare.x:F1},{spare.y:F1},{spare.z:F1} spot={at.x:F1},{at.y:F1},{at.z:F1}");
                if(++count>=12)return count;
                break;
            }
        }
        return count;
    }
}
