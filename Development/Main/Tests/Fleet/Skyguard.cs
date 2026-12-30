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
    // The scenario uses the actual training file. All unit spawning,
    // target reports and damage come from the game and mission outcomes.
    Aircraft[] Enemies()=>FindObjectsOfType<Aircraft>().Where(a=>a&&!a.disabled&&a.HQ.Value&&a.HQ.Value!=pilot.HQ).ToArray();
    static string finishOutcome;
    static void CheckFinish(object __instance)
    {
        var saved=AccessTools.Field(__instance.GetType(),"SavedOutcome").GetValue(__instance);
        finishOutcome=(string)AccessTools.Field(saved.GetType(),"UniqueName").GetValue(saved);
        Debug.Log($"SKY mission end {finishOutcome}");
    }
    static string salvoState;
    static void NoteStep(bool fired)
    {
        Debug.Log($"SKY {Time.time:F2} process target={Primary} fired={fired} status={GetSignal()}");
    }
    static void NoteEnd(string note)
    {
        Debug.Log($"SKY {Time.time:F2} finish {note} on {Primary} status={GetSignal()}");
    }
    static string GetSignal()=>AccessTools.Field(typeof(VcsVehicle),"mine").GetValue(null) is object l?
        (AccessTools.Field(l.GetType(),"Signal").GetValue(l)?.ToString()??""):"";
    static void NoteSignal()
    {
        if(!(bool)AccessTools.Field(typeof(VcsVehicle),"volleyActive").GetValue(null))return;
        var s=GetSignal();
        if(s==salvoState)return;
        salvoState=s;
        Debug.Log($"SKY {Time.time:F2} current={Primary} gate={s}");
    }
    IEnumerator Skyguard()
    {
        key="Skyguard";stage="Check apron";
        synthetic=true;pixel=new Vector3(-50,-50);
        var ending=AccessTools.TypeByName("NuclearOption.SavedMission.Outcomes.EndGameOutcome");
        probes.Patch(AccessTools.Method(ending,"Complete"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckFinish)));
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"AdvanceVolley"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(NoteStep)));
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"HaltVolley"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(NoteEnd)));
        probes.Patch(AccessTools.Method(typeof(VcsVehicle),"VolleyPulse"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(NoteSignal)));
        var mission=MissionManager.CurrentMission;
        Logger.LogInfo($"SKY mission objectives={mission.objectives.Count} outcomes={mission.outcomes.Count} aircraft={mission.aircraft.Count} live={Enemies().Length}");
        Require(mission.objectives.Count==6&&mission.aircraft.Count==6&&Enemies().Length==0,"Check the delayed wave definitions");
        hull=FindObjectsOfType<GroundVehicle>().First(h=>h&&h.definition&&h.definition.jsonKey=="Linebreaker_SAM"&&h.HQ.Value==pilot.HQ);
        original=hull.Networkowner;
        VcsVehicle.Take(hull,VehicleSeat.Commander);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Commander&&VcsView.Camera,"commander");
        yield return Pause(.5f);
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"focus");
        yield return Pause(.2f);Key(6);yield return Pause(.35f);
        Require(Operator&&TriggerIdle,"Fire panel opened with a live trigger");
        rangeVehicle=hull;launches.Clear();recentRounds.Clear();
        Aircraft[] firstGroup=Array.Empty<Aircraft>();
        List<Aircraft> total=new();
        for(int wave=1;wave<=2;wave++)
        {
            stage="Wave "+wave;
            float until=Time.time+(wave==1?65:45);
            Aircraft[] enemy=Array.Empty<Aircraft>();float scan=0;
            while(Time.time<until)
            {
                if(Time.time>=scan)
                {
                    scan=Time.time+1;
                    enemy=Enemies().Where(a=>!firstGroup.Contains(a)).ToArray();
                    if(enemy.Length==wave+1)break;
                }
                yield return null;
            }
            Logger.LogInfo($"SKY {stage} t={Time.time} expected={wave+1} live={enemy.Length}");
            Require(enemy.Length==wave+1,"Missing aircraft");
            if(wave==1)firstGroup=enemy;
            total.AddRange(enemy);
            yield return Until(()=>enemy.All(a=>a&&NativeContacts.KnownEnemy(pilot.HQ,a)),"native radar reports",25);
            // The stock AI can defeat an IR missile. Wait to assess damage
            // and make a fresh, deliberate press on the surviving contacts.
            var group=enemy;
            for(int attempt=0;attempt<(wave==1?2:4)&&finishOutcome==null;attempt++)
            {
                if(Selection.Count>0||Card!=null)yield return Pulse(KeyCode.X);
                foreach(var u in group)
                {
                    Require(pilot.HQ.TryGetKnownPosition(u,out var point),"Faded report");
                    var v=(Vector2)Call("ToChart",point.ToLocalPosition());
                    var p=MapPixel(v);
                    Logger.LogInfo($"SKY contact {u.persistentID.Id} plot={v} pixel={p}");
                    yield return Gesture(p,p);
                    Logger.LogInfo($"SKY selected={Selection.Count} current={Primary} msg={Vcs.Notice}");
                }
                Require(Selection.Count==group.Length,"Wrong selection count "+Selection.Count);
                Require(TriggerIdle,"A fresh selection fired without a release order");
                yield return WaitReady();
                if(attempt==0)yield return Capture(null,'C',"Wave"+wave);
                liveWindow=true;
                int first=VcsVehicle.ShotCount,prior=launches.Count;
                pressSpace=true;yield return null;pressSpace=false;
                yield return Until(()=>!Field<bool>("volleyActive")&&VcsVehicle.ShotCount>first,"automatic ripple",22);
                Logger.LogInfo($"SKY {stage} pass={attempt+1} fired={VcsVehicle.ShotCount-first} active={Selection.Count} native={launches.Count-prior} state={Vcs.Notice}");
                // Initial groups must receive a native missile per selection.
                // During a later press a survivor can die to the first
                // missile while the launcher cycles. Do not expect another
                // missile on a confirmed wreck. A live missed target fails.
                int expected=group.Length;
                foreach(var u in group)
                {
                    int received=launches.Skip(prior).Count(t=>ReferenceEquals(t,u));
                    if(attempt>0&&received==0&&(!u||u.disabled))
                    {
                        Logger.LogInfo("SKY target disabled before its turn on a subsequent press");
                        expected--;continue;
                    }
                    Require(received==1,"Missile assignment against a live aircraft");
                }
                Require(VcsVehicle.ShotCount-first==expected&&launches.Count-prior==expected,"Incorrect salvo");
                float review=Time.time+11f;
                // Wait for this press's missiles, including any deflected by
                // countermeasures. Recheck survivors as the launcher recovers.
                do {
                    yield return Pause(.3f);
                    if(review-Time.time<3f&&!recentRounds.Skip(prior).Any(m=>m&&!m.disabled))break;
                }while(Time.time<review&&group.Any(a=>a&&!a.disabled)&&finishOutcome==null);
                group=enemy.Where(a=>a&&!a.disabled&&Vector3.Distance(hull.transform.position,a.transform.position)<4650f&&NativeContacts.KnownEnemy(pilot.HQ,a)).ToArray();
                if(group.Length==0||finishOutcome!=null||total.Count(a=>!a||a.disabled)>=3)break;
                foreach(var u in group)Logger.LogInfo($"SKY survivor {u.persistentID.Id} range={Vector3.Distance(hull.transform.position,u.transform.position):F0} speed={u.speed:F0} alt={u.radarAlt:F0}");
            }
            verified++;
            Logger.LogInfo($"SKY {stage} kills={total.Count(a=>!a||a.disabled)}, shots={VcsVehicle.ShotCount} missiles={launches.Count}");
        }
        Require(launches.Count>=5,"Native launches");
        yield return Until(()=>finishOutcome!=null,"native debrief",65);
        Require(finishOutcome=="Finish"&&total.Count(a=>!a||a.disabled)>=3,"Training outcome "+finishOutcome);
        Logger.LogInfo($"SKY qualified, {total.Count(a=>!a||a.disabled)} of {total.Count} for {launches.Count} native launches");
        rangeVehicle=null;
        ReleaseSeat();liveWindow=false;
        hull=null;original=null;synthetic=false;
        yield return Pause(.4f);
    }
}
