using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    // A real native Radar, not a scene-wide omniscient detection loop.
    internal sealed class ReconGSR:MonoBehaviour
    {
        private Squad squad;
        private Radar radar;
        private UnitPart lastSurvivor;
        private float nextMaintenance,nextScan,lastRange;
        private bool failed,active;
        private static Radar donor;
        private static readonly List<Unit> candidates=new List<Unit>();
        private static float refreshCandidates;
        internal static void Reset(){candidates.Clear();refreshCandidates=0f;}
        internal Radar Sensor {get{return radar;}}
        internal static bool Eligible(string key){return key=="RECON"||key=="SNIPER_TEAM"||key=="CSAR_SF";}
        internal static bool GroundTarget(Unit target)
        {
            if(target==null||target.disabled)return false;
            if(target is Building)return true;
            if(!(target is GroundVehicle))return false;
            var infantry=target.GetComponent<Squad>();
            return infantry==null||infantry.Mode==SquadMode.Ground||infantry.Mode==SquadMode.Deploying;
        }
        internal static ReconGSR For(Radar sensor)
        {var owner=sensor.GetAttachedUnit();var gsr=owner==null?null:owner.GetComponent<ReconGSR>();return gsr!=null&&gsr.Sensor==sensor?gsr:null;}
        internal void Scan()
        {
            if(squad==null||!squad.Server||!radar.IsOperational())return;
            long timing=NavigationProfiling.Begin();
            try
            {
                // Snapshot all ground candidates together, then let each radar
                // report its own contacts on a staggered clock.
                if(Time.time>=refreshCandidates)
                {
                    refreshCandidates=Time.time+1f;candidates.Clear();
                    foreach(var pair in UnitRegistry.persistentUnitLookup)
                        if(pair.Key.TryGetUnit(out var unit)&&(unit is GroundVehicle||unit is Building))candidates.Add(unit);
                }
                var scanPoint=radar.GetScanPoint().position;
                var faction=squad.Vehicle.HQ.Value;
                float range=Plugin.ReconRadarRange.Value;
                float squareRange=range*range;
                foreach(var target in candidates)
                    if(target!=null&&!target.disabled&&target.HQ.Value!=faction&&
                        (target.transform.position-scanPoint).sqrMagnitude<=squareRange)
                        radar.DetectTarget(target); // The native prefix excludes carried infantry.
            }
            finally{NavigationProfiling.End("Ground-surveillance radar scans",timing);}
        }
        private void Update()
        {
            if(squad==null)squad=GetComponent<Squad>();
            if(squad==null||!squad.Initialized||!squad.Server||squad.Vehicle.disabled||squad.Vehicle.HQ.Value==null)return;
            float now=Time.time;
            if(now>=nextMaintenance)
            {
                float phase=(squad.Vehicle.persistentID.Id%59)/59f;
                nextMaintenance=now+.55f+phase*.2f;
                Maintain(now,phase);
            }
            if(active&&now>=nextScan)
            {
                nextScan=now+2f;
                Scan();
            }
        }
        private void Maintain(float now,float phase)
        {
            if(radar==null&&!failed&&Plugin.ReconRadar.Value&&Eligible(squad.Spec.Key))
            {
                try
                {
                    if(donor==null)donor=Encyclopedia.i.vehicles.Where(d=>d!=null&&d.unitPrefab!=null&&!Catalog.Is(d))
                        .SelectMany(d=>d.unitPrefab.GetComponentsInChildren<Radar>(true)).FirstOrDefault();
                    if(donor==null)throw new InvalidOperationException("No native ground-vehicle radar template available.");
                    var go=new GameObject("Infantry native ground-surveillance radar");go.SetActive(false);go.transform.SetParent(squad.transform,false);go.transform.localPosition=Vector3.up*1.7f;
                    radar=go.AddComponent<Radar>();var parameters=F.Get<RadarParams>(donor,"RadarParameters");lastRange=parameters.maxRange=Plugin.ReconRadarRange.Value;parameters.clutterFactor=0;parameters.dopplerFactor=0;
                    F.Set(radar,"RadarParameters",parameters);F.Set(radar,"attachedUnit",squad.Vehicle);F.Set(radar,"part",squad.Members[0].Part);F.Set(radar,"scanner",go.transform);F.Set(radar,"rotators",Array.CreateInstance(AccessTools.Field(typeof(TargetDetector),"rotators").FieldType.GetElementType(),0));F.Set(radar,"shared",true);F.Set(radar,"radarCone",180f);F.Set(radar,"powerDraw",0f);F.Set(radar,"powerRatio",1f);F.Set(radar,"checkInterval",2f);F.Set(radar,"alertCheckInterval",1f);F.Set(radar,"visualRange",0f);
                    F.Set(radar,"activated",false);
                    go.SetActive(true);radar.AttachToUnit(squad.Vehicle);
                    nextScan=now+phase*2f;
                    Plugin.Log.LogInfo("Recon GSR bound to native Radar reporting, range="+radar.GetRadarRange()+"m; through-terrain ground-only reports while stationary.");
                }
                catch(Exception e){failed=true;if(radar!=null)radar.enabled=false;Plugin.Log.LogWarning("Recon GSR unavailable: "+e.Message);}
            }
            if(radar!=null)
            {
                UnitPart survivor=null;
                foreach(var member in squad.Members)
                    if(!member.Model.Dead&&member.Part.hitPoints>0){survivor=member.Part;break;}
                if(survivor!=null&&survivor!=lastSurvivor)F.Set(radar,"part",survivor);
                lastSurvivor=survivor;
                float range=Plugin.ReconRadarRange.Value;
                if(range!=lastRange)
                {
                    var parameters=F.Get<RadarParams>(radar,"RadarParameters");
                    parameters.maxRange=range;
                    F.Set(radar,"RadarParameters",parameters);
                    lastRange=range;
                }
                bool shouldScan=Plugin.ReconRadar.Value&&squad.Mode==SquadMode.Ground&&!squad.HasDestination&&squad.WalkingSpeed<.05f&&survivor!=null;
                if(shouldScan!=active)
                {
                    F.Set(radar,"activated",shouldScan);
                    if(shouldScan)nextScan=now+phase*2f;
                    active=shouldScan;
                }
            }
        }
    }
    [HarmonyPatch(typeof(Radar),"RadarCheck")]
    internal static class ReconGroundRadarScan
    {
        private static bool Prefix(Radar __instance)
        {return ReconGSR.For(__instance)==null;}
    }
    [HarmonyPatch(typeof(TargetDetector),"DetectTarget")]
    internal static class ReconGroundRadarReports
    {
        private static bool Prefix(TargetDetector __instance,Unit __0)
        {var radar=__instance as Radar;return radar==null||ReconGSR.For(radar)==null||ReconGSR.GroundTarget(__0);}
    }
    [HarmonyPatch(typeof(TargetDetector),"InVisualRange")]
    internal static class ReconGroundSurveillanceRange
    {
        private static bool Prefix(TargetDetector __instance,Unit __0,ref bool __result)
        {
            var radar=__instance as Radar;if(radar==null||ReconGSR.For(radar)==null)return true;
            __result=ReconGSR.GroundTarget(__0)&&(__0.transform.position-radar.GetScanPoint().position).sqrMagnitude<=Plugin.ReconRadarRange.Value*Plugin.ReconRadarRange.Value;
            return false;
        }
    }
}
