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
        private static readonly List<Unit> candidates=new List<Unit>(256);
        private static readonly RaycastHit[] barriers=new RaycastHit[16];
        internal static void Reset(){candidates.Clear();}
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
        // Two-way loss: a clear path retains the configured ceiling. Each
        // additional 30 m of solid material costs another unit on both legs.
        internal static float EffectiveRange(float ceiling,float thickness)
        {
            float loss=1f+thickness/30f;
            return ceiling/(loss*loss);
        }
        private static float Thickness(RaycastHit hit,Ray reverse,float length)
        {
            Collider shape=hit.collider;
            float remaining=length-hit.distance;
            // Match both faces of the same obstacle. Open terrain meshes may
            // end at a tile boundary before the beam emerges on the far side.
            if(shape.Raycast(reverse,out var back,length))
                remaining-=back.distance;
            else if(shape.bounds.IntersectRay(reverse,out float edge))
                remaining-=edge;
            if(remaining<=0f)return .5f;
            if(remaining<32f||!(shape is TerrainCollider||shape is MeshCollider mesh&&!mesh.convex))
                return remaining;

            // A single terrain mesh may contain several ridges. Count earth,
            // not the open valley between the first and last intersections.
            // Only long, obstructed spans need these bounded local probes.
            float top=shape.bounds.max.y+1f;
            const int probes=8;
            float stride=remaining/probes;
            int buried=0;
            for(int i=0;i<probes;i++)
            {
                var p=hit.point-reverse.direction*((i+.5f)*stride);
                if(top>p.y&&shape.Raycast(new Ray(new Vector3(p.x,top,p.z),Vector3.down),out _,top-p.y))
                    buried++;
            }
            return Mathf.Max(.5f,buried*stride);
        }
        internal bool Covers(Unit target)
        {
            if(!GroundTarget(target))return false;
            var origin=radar.GetScanPoint().position;
            var point=target.transform.position;
            float range=Plugin.ReconRadarRange.Value;
            float square=(point-origin).sqrMagnitude;
            if(square>range*range)return false;
            // Aim above the vehicle's ground pivot, not into the road itself.
            point.y+=target is Building?2.5f:1.4f;
            var delta=point-origin;
            float length=delta.magnitude;
            if(length<.1f)return true;
            var direction=delta/length;
            int hits=Physics.RaycastNonAlloc(origin,direction,barriers,length,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            if(hits==0)return true;
            if(hits==barriers.Length)return false;
            Ray reverse=new Ray(point,-direction);
            float depth=0;
            for(int i=0;i<hits;i++)
            {
                var hit=barriers[i];
                var owner=WalkSurface.Owner(hit.collider);
                if(owner!=null&&(owner==target||owner==squad.Vehicle))continue;
                depth+=Thickness(hit,reverse,length);
                float reach=EffectiveRange(range,depth);
                if(square>reach*reach)return false;
            }
            return true;
        }
        internal void Scan()
        {
            if(squad==null||!squad.Server||!radar.IsOperational()||BattlefieldGrid.gridLookup==null)return;
            long timing=NavigationProfiling.Begin();
            try
            {
                var scanPoint=radar.GetScanPoint().position;
                var faction=squad.Vehicle.HQ.Value;
                float range=Plugin.ReconRadarRange.Value;
                float squareRange=range*range;
                // Include both boundary cells. The native radius helper omits
                // the positive edge when range is an exact grid-size multiple.
                var span=new Vector3(range,0,range);
                if(!BattlefieldGrid.TryGetGridXY((scanPoint-span).ToGlobalPosition(),out int x0,out int y0)||
                   !BattlefieldGrid.TryGetGridXY((scanPoint+span).ToGlobalPosition(),out int x1,out int y1))return;
                candidates.Clear();
                for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
                    foreach(var target in BattlefieldGrid.GetSquare(x,y).units)
                        if((target is GroundVehicle||target is Building)&&target!=null&&!target.disabled&&target.HQ.Value!=faction&&
                            (target.transform.position-scanPoint).sqrMagnitude<=squareRange)candidates.Add(target);
                foreach(var target in candidates)
                    radar.DetectTarget(target); // The report prefix applies terrain once, before native sharing.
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
                    Plugin.Log.LogInfo("Recon GSR bound to native Radar reporting, clear range="+radar.GetRadarRange()+"m with terrain attenuation.");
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
        {
            if(!(__instance is Radar radar))return true;
            var gsr=ReconGSR.For(radar);
            return gsr==null||gsr.Covers(__0);
        }
    }
    [HarmonyPatch(typeof(TargetDetector),"InVisualRange")]
    internal static class ReconGroundSurveillanceRange
    {
        private static bool Prefix(TargetDetector __instance,Unit __0,ref bool __result)
        {
            var radar=__instance as Radar;if(radar==null)return true;
            var gsr=ReconGSR.For(radar);if(gsr==null)return true;
            __result=gsr.Covers(__0);
            return false;
        }
    }
}
