using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

public sealed partial class VcsPeerTest
{
    // Actual training mission. No injected sighting, shot, hit or damage.
    GroundVehicle[] Cargo(string type)=>FindObjectsOfType<GroundVehicle>().Where(v=>v&&!v.disabled&&v.definition&&
        v.definition.jsonKey==type&&v.HQ.Value&&v.HQ.Value!=pilot.HQ).OrderBy(v=>v.persistentID.Id).ToArray();
    IEnumerator Overwatch()
    {
        key="Overwatch";stage="Spearhead";synthetic=true;pixel=new Vector3(-50,-50);
        var ending=AccessTools.TypeByName("NuclearOption.SavedMission.Outcomes.EndGameOutcome");
        probes.Patch(AccessTools.Method(ending,"Complete"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckFinish)));
        hull=FindObjectsOfType<GroundVehicle>().First(h=>h&&h.definition&&h.definition.jsonKey=="MBT1"&&h.HQ.Value==pilot.HQ);
        original=hull.Networkowner;
        Require(Cargo("Truck2-M").Length==0&&Cargo("LightTruck1_AT").Length==0,"Early opposition");
        VcsVehicle.Take(hull,VehicleSeat.Commander);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Commander&&VcsView.Camera,"commander");
        yield return Pause(.65f);
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"panel");
        if(!Operator){Key(6);yield return Pause(.4f);}
        Require(Operator&&Intent.Weapon==0&&TriggerIdle&&!Intent.AutoGun,"Spearhead desk");
        rangeVehicle=hull;launches.Clear();int expected=0;
        for(int wave=0;wave<=1;wave++)
        {
            stage=wave==0?"Cargo":"Ambush";
            string type=wave==0?"Truck2-M":"LightTruck1_AT";
            float scan=0,limit=Time.time+(wave==0?64:34);
            GroundVehicle[] trucks=Array.Empty<GroundVehicle>();
            while(Time.time<limit)
            {
                if(Time.time>=scan)
                {
                    scan=Time.time+.5f;
                    trucks=Cargo(type);
                    if(trucks.Length==2-wave)break;
                }
                yield return null;
            }
            Require(trucks.Length==2-wave,"Missing group "+stage);
            yield return Pause(.6f);
            foreach(var u in trucks)
                Logger.LogInfo($"WATCH t={Time.time} {type} id={u.persistentID.Id} pos={u.transform.position.ToGlobalPosition()} known={NativeContacts.KnownEnemy(pilot.HQ,u)} reachable={ShotPath.Segment(hull.transform.position+Vector3.up*1.65f,u.transform.position,hull,u)}");
            yield return Until(()=>trucks.All(v=>v&&NativeContacts.KnownEnemy(pilot.HQ,v)),"vehicle contacts",18);
            if(wave==1)
            {
                yield return Pulse(KeyCode.Alpha2);yield return Pause(.4f);
                Require(Intent.Weapon==1&&TriggerIdle,"Store selection fired without a trigger");
            }
            foreach(var u in trucks)
            {
                Require(pilot.HQ.TryGetKnownPosition(u,out var point),"Faded ground report");
                var p=MapPixel((Vector2)Call("ToChart",point.ToLocalPosition()));
                yield return Gesture(p,p);
                Logger.LogInfo($"WATCH {type} {p} selection={Selection.Count} primary={Primary} fire={Intent.Fire} shots={VcsVehicle.ShotCount} notice={Vcs.Notice}");
            }
            Require(Selection.Count==trucks.Length&&Primary==trucks[0],"Correct marks");
            Require(TriggerIdle,"Selecting a target fired the weapon");
            yield return WaitReady(18);
            if(wave==1)
            {
                yield return TapOpticFromPanel();
                yield return Pause(.3f);
                Require(Primary==trucks[0]&&TriggerIdle&&VcsVehicle.OpticActive,"Sight handoff");
            }
            yield return Capture(null,'C',stage);
            liveWindow=true;
            int first=VcsVehicle.ShotCount;
            pressSpace=true;float end=Time.time+44f;float next=0;
            uint last=0;
            while(Time.time<end&&trucks.Any(v=>v&&!v.disabled)&&finishOutcome==null)
            {
                if(Primary&&Primary.persistentID.Id!=last)
                {
                    last=Primary.persistentID.Id;
                    Require(expected<wave+2&&Primary==trucks[expected-(wave==1?2:0)],"Unexpected target handoff");
                    expected++;
                }
                if(Time.time>=next)
                {
                    Logger.LogInfo($"WATCH t={Time.time:F1} stage={stage} primary={last} hits={trucks.Count(v=>!v||v.disabled)} ammo={VcsVehicle.ShotCount} signal={Signal}");
                    next=Time.time+2;
                }
                if(wave==1&&VcsVehicle.ShotCount>first)pressSpace=false;
                yield return null;
            }
            pressSpace=false;yield return Pause(.6f);
            Logger.LogInfo($"WATCH {stage} hits={trucks.Count(v=>!v||v.disabled)} shots={VcsVehicle.ShotCount-first} handoff={expected} fire={Intent.Fire}");
            Require(trucks.All(v=>!v||v.disabled)&&VcsVehicle.ShotCount-first>=trucks.Length,"Live engagement failed "+stage);
            if(wave==1)Require(VcsVehicle.ShotCount-first==1&&launches.Count>=1&&ReferenceEquals(launches.Last(),trucks[0]),"Missile shot");
            verified++;
        }
        yield return Until(()=>finishOutcome!=null,"native debrief",18);
        Require(finishOutcome=="Finish"&&expected==3,"Missing victory");
        Logger.LogInfo($"WATCH victory {finishOutcome} confirmed targets={expected} shots={VcsVehicle.ShotCount}");
        rangeVehicle=null;ReleaseSeat();liveWindow=false;
        hull=null;original=null;synthetic=false;
        yield return Pause(.4f);
    }
}
