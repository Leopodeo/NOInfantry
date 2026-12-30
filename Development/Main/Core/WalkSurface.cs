using UnityEngine;

namespace NOInfantry.Squads
{
    // Shared physical queries for normal movement, landing assembly and boarding.
    // Infantry bodies are soft obstacles; vehicles/buildings remain solid.
    internal static class WalkSurface
    {
        private static readonly RaycastHit[] rayHits=new RaycastHit[48];
        private static readonly Collider[] overlaps=new Collider[48];
        // GroundNear and Step have their own casts. A nested check must not
        // overwrite the support hits we still need to check for other decks.
        private static readonly RaycastHit[] supportHits=new RaycastHit[48];
        internal static int Mask{get{return PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask|PhysicsLayers.DefaultMask;}}
        internal static Unit Owner(Collider collider)
        {
            if(collider==null)return null;
            // Many feet hit the same terrain, apron or street mesh in a
            // simulation step. Cache only hierarchy lookups, never the position,
            // collision result, destruction flags or dynamic occupancy of a tile.
            int slot=collider.GetInstanceID()&255;
            ref var entry=ref owners[slot];int frame=Time.frameCount;
            if(entry.Frame==frame&&ReferenceEquals(entry.Shape,collider)&&
               (ReferenceEquals(entry.Parent,null)||entry.Parent!=null))return entry.Parent;
            var part=collider.GetComponentInParent<UnitPart>();
            var unit=part!=null?part.parentUnit:collider.GetComponentInParent<Unit>();
            entry.Frame=frame;entry.Shape=collider;entry.Parent=unit;
            return unit;
        }
        private struct OwnerEntry {internal Collider Shape;internal Unit Parent;internal int Frame;}
        private static readonly OwnerEntry[] owners=new OwnerEntry[256];
        internal static bool Ignore(Collider collider,Unit owner,Unit carrier)
        {return IgnoredUnit(Owner(collider),owner,carrier);}
        internal static void ClearOwners()=>System.Array.Clear(owners,0,owners.Length);
        private static bool IgnoredUnit(Unit unit,Unit owner,Unit carrier)
        {return unit!=null&&(unit==owner||unit==carrier||unit.TryGetComponent<Squad>(out _)||
            unit is PilotDismounted pilot&&(CSAR.Controlled(pilot)||SFRescue.Controlled(pilot)));}
        private static float lastSlope=float.NaN,normalY,steepest;
        private static void Slope()
        {
            float grade=Plugin.InfantrySlopeLimit.Value;
            if(lastSlope==grade)return;
            lastSlope=grade;
            normalY=Mathf.Cos(grade*Mathf.Deg2Rad);steepest=Mathf.Tan(grade*Mathf.Deg2Rad);
        }
        // A stock pad has a ring of short, bevelled approach triangles. Some
        // are slightly steeper than open terrain, but no steeper than a supported
        // step. Give only a low flight-deck apron a small slope allowance. A wall,
        // upper roof, obstacle or unconnected layer still fails the capsule tests.
        private static bool SupportedGrade(RaycastHit hit, Unit owner)
        {
            Slope();float grade=lastSlope;
            if(hit.normal.y+.00001f>=normalY)return true;
            if(!(owner is Building structure)||hit.normal.y<Mathf.Cos(Mathf.Min(55f,grade+5f)*Mathf.Deg2Rad))return false;
            var hangar=structure.GetComponentInChildren<Hangar>();
            var deck=hangar==null?null:hangar.GetSpawnTransform();
            if(deck==null)return false;
            float below=deck.position.y-hit.point.y;
            return below>=-.05f&&below<=2.25f;
        }
        internal static bool Ground(Vector3 guess,Unit owner,Unit carrier,float offset,out Vector3 point)
        {
            point=guess;float closest=float.MaxValue;RaycastHit best=default(RaycastHit);
            int count=Physics.RaycastNonAlloc(guess+Vector3.up*4,Vector3.down,rayHits,12,Mask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=rayHits[i];var shape=hit.collider;if(!shape)continue;
                var unit=Owner(shape);
                if(unit is Aircraft||unit is GroundVehicle||IgnoredUnit(unit,owner,carrier)||WalkerClearance.Wreck(shape))continue;
                if(hit.distance<closest){closest=hit.distance;best=hit;}
            }
            if(closest==float.MaxValue||best.point.y<Datum.LocalSeaY-.05f||!SupportedGrade(best,Owner(best.collider)))return false;
            point=best.point+Vector3.up*offset;return true;
        }
        // Select support near the soldier's ACTUAL foot elevation, not the
        // highest platform/roof in a 4m vertical ray. This prevents jumping
        // between stacked ledges and surfaces while assembling or walking.
        internal static bool GroundNear(Vector3 guess,Unit owner,Unit carrier,float offset,float maxRise,float maxDrop,out Vector3 point,bool highest=false)
        {
            point=guess;float bestDistance=float.MaxValue;bool found=false;
            int count=Physics.RaycastNonAlloc(guess-Vector3.up*offset+Vector3.up*(maxRise+.15f),Vector3.down,rayHits,maxRise+maxDrop+.3f,Mask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=rayHits[i];var shape=hit.collider;if(!shape)continue;
                var unit=Owner(shape);
                if(unit is Aircraft||unit is GroundVehicle||IgnoredUnit(unit,owner,carrier)||WalkerClearance.Wreck(shape))continue;
                float delta=hit.point.y+offset-guess.y;
                if(delta>maxRise+.02f||delta< -maxDrop-.02f||hit.point.y<Datum.LocalSeaY-.05f||
                    !SupportedGrade(hit,unit))continue;
                float distance=highest?hit.distance:Mathf.Abs(delta);
                if(distance<bestDistance){bestDistance=distance;point=hit.point+Vector3.up*offset;found=true;}
            }
            return found;
        }
        // A streamed terrain or road mesh can refresh after placement. Identify
        // it from physical support, not object names or the current level.
        internal static bool Landscape(RaycastHit hit,float slope)
        {
            var c=hit.collider;
            if(c==null||c.attachedRigidbody!=null||Owner(c)!=null)return false;
            if(c is TerrainCollider)return true;
            if(!(c is MeshCollider mesh)||mesh.convex)return false;
            var size=mesh.bounds.size;
            // Small static props, wrecks, narrow bridge spans and building
            // roofs do not qualify as a terrain sheet. Require local continuity
            // in both axes on the same collider, with a walkable surface.
            if(size.x<256f||size.z<256f)return false;
            for(int i=0;i<4;i++)
            {
                var side=i==0?Vector3.right:i==1?Vector3.left:i==2?Vector3.forward:Vector3.back;
                var top=hit.point+side*.65f+Vector3.up*1.1f;
                if(!mesh.Raycast(new Ray(top,Vector3.down),out var edge,2.2f)||
                    edge.normal.y<slope||Mathf.Abs(edge.point.y-hit.point.y)>.82f)return false;
            }
            return true;
        }

        // Re-seed at the exact same X/Z only if normal stepping cannot bridge
        // the height error. Never climb a vehicle, ceiling or intervening deck.
        internal static bool RecoverTerrainHeight(Vector3 foot,Unit owner,Unit carrier,float offset,out Vector3 corrected)
        {
            corrected=foot;
            if(GroundNear(foot,owner,carrier,offset,.53f,.53f,out _))return false;
            int n=Physics.RaycastNonAlloc(foot+Vector3.up*4.5f,Vector3.down,supportHits,9f,Mask,QueryTriggerInteraction.Ignore);
            if(n>=supportHits.Length)return false;
            float best=float.PositiveInfinity;
            float slope=Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad);
            for(int i=0;i<n;i++)
            {
                var hit=supportHits[i];
                float rise=hit.point.y+offset-foot.y;
                if(Mathf.Abs(rise)<=.55f||rise< -4.25f||rise>4.25f||Mathf.Abs(rise)>=Mathf.Abs(best)||
                    hit.point.y<Datum.LocalSeaY-.05f||hit.normal.y<slope||!Landscape(hit,slope))continue;
                best=rise;
            }
            if(float.IsPositiveInfinity(best))return false;
            for(int i=0;i<n;i++)
            {
                var hit=supportHits[i];
                if(hit.collider==null||Ignore(hit.collider,owner,carrier))continue;
                float height=hit.point.y+offset-foot.y;
                if(height>Mathf.Min(best,0f)+.02f&&height<Mathf.Max(best,0f)-.02f)return false;
                if(best>0f&&height<=0f&&height>=-2f&&hit.normal.y>=slope)return false;
            }
            var surface=foot+Vector3.up*best;
            // Restoring the terrain under a walker caught inside a newly
            // created wreck must not be vetoed by the very same overlapping
            // hull. Horizontal separation still checks each physical step.
            if(!Free(surface,owner,carrier)&&
               !(best>0f&&WalkerClearance.OnlyExistingHulls(foot,surface,owner,carrier)))return false;
            corrected=surface;
            return true;
        }

        internal static Vector3 SupportedFeet(Vector3 foot,Unit owner)
        {
            Vector3 support;
            // Continuous layer-local correction. A roof >85 cm above the feet
            // is not a new walk surface; large failures use regroup recovery.
            return GroundNear(foot,owner,null,.04f,.85f,.65f,out support,true)&&
                Free(support,owner,null)?support:foot;
        }
        internal static bool Free(Vector3 point,Unit owner,Unit carrier)
        {
            int count=Physics.OverlapCapsuleNonAlloc(point+Vector3.up*.5f,point+Vector3.up*1.4f,.29f,overlaps,Mask,QueryTriggerInteraction.Ignore);
            if(count==overlaps.Length)return false;
            for(int i=0;i<count;i++)if(!Ignore(overlaps[i],owner,carrier))return false;
            return true;
        }
        // The raised step probe alone clears low bumpers and wheels even
        // when they cut into the standing capsule. A walker could step straight
        // back into the hull immediately after escaping. Test the union once
        // and retain the original curb allowance for terrain and low scenery.
        private static bool ClearStride(Vector3 from,Vector3 to,Unit owner,Unit carrier,float run)
        {
            // Conservative broad phase for a short ordinary step. The larger
            // capsule encloses BOTH the .29 m horizontal sweep at chest height
            // and the destination body. Even a single potential obstacle falls
            // back to the exact checks below (including curbs and wrecks).
            Vector3 bottom=(from+to)*.5f;
            Vector3 top=bottom;
            bottom.y=Mathf.Min(to.y+.50f,from.y+.90f);
            top.y=Mathf.Max(to.y+1.75f,from.y+.90f);
            int n=Physics.OverlapCapsuleNonAlloc(bottom,top,.292f+run*.5f,overlaps,Mask,QueryTriggerInteraction.Ignore);
            if(n>=overlaps.Length)return false;
            for(int i=0;i<n;++i)
                if(!Ignore(overlaps[i],owner,carrier))return false;
            return true;
        }

        private static bool StepClear(Vector3 point,Unit owner,Unit carrier)
        {
            int n=Physics.OverlapCapsuleNonAlloc(point+Vector3.up*.5f,point+Vector3.up*1.75f,.29f,overlaps,Mask,QueryTriggerInteraction.Ignore);
            if(n>=overlaps.Length)return false;
            bool checkLip=false;
            for(int i=0;i<n;i++)
            {
                var c=overlaps[i];
                if(c==null||Ignore(c,owner,carrier))continue;
                if(WalkerClearance.VehicleBody(c))return false;
                checkLip=true;
            }
            return !checkLip||Free(point+Vector3.up*.35f,owner,carrier);
        }

        internal static bool Segment(Vector3 from,Vector3 to,Unit owner,Unit carrier)
        {
            var delta=to-from;float length=delta.magnitude;if(length<.001f)return true;
            int count=Physics.SphereCastNonAlloc(from+Vector3.up*.9f,.29f,delta/length,rayHits,length,Mask,QueryTriggerInteraction.Ignore);
            if(count==rayHits.Length)return false;
            for(int i=0;i<count;i++)
            {
                var hit=rayHits[i];
                if(Ignore(hit.collider,owner,carrier))continue;
                // A cast which starts tangent to a collider can report a
                // distance-zero hit even when we step away. Never discard an
                // entry hit on the far side of the step or an inward step.
                if(hit.distance<=.001f && length<=.36f &&
                   Separating(hit.collider,from+Vector3.up*.9f,to+Vector3.up*.9f))continue;
                return false;
            }
            return true;
        }
        private static bool Separating(Collider solid,Vector3 start,Vector3 end)
        {
            if(solid==null||solid is TerrainCollider)return false;
            Vector3 outward;
            if(solid is MeshCollider mesh&&!mesh.convex)
            {
                var travel=(end-start).normalized;
                if(!solid.Raycast(new Ray(start+travel*.6f,-travel),out var contact,1.05f))return false;
                outward=contact.normal;
            }
            else
            {
                outward=start-solid.ClosestPoint(start);
                if(outward.sqrMagnitude<.001f || outward.sqrMagnitude>.31f*.31f)return false;
            }
            return Vector3.Dot(end-start,outward.normalized)>.0001f;
        }
        // Geometric continuity check for assigning widely-spread airborne
        // regroup slots. Height proximity alone cannot tell whether a cliff,
        // crevasse or unsupported ledge lies between the landing and destination.
        internal static bool ConnectedGround(Vector3 from,Vector3 to,Unit owner,Unit carrier,float offset)
        {
            var delta=to-from;float horizontal=new Vector2(delta.x,delta.z).magnitude;
            if(horizontal<.15f)return true;
            // Only apply to local formation travel; cross-map navigation uses
            // LocalPaths/RoadRoute instead of a long sequence of physics rays.
            if(horizontal>24f)return false;
            Vector3 supported;
            return Step(from,to,owner,carrier,offset,out supported)&&Mathf.Abs(supported.y-to.y)<.4f;
        }
        // Read-only snapshot of a stranded character's immediate physical support.
        // Called only on blocked-route diagnostics, not used by path planning.
        internal static string DescribeBlockedSurface(Vector3 foot,Unit owner,float offset)
        {
            int count=Physics.RaycastNonAlloc(foot+Vector3.up*4.5f,Vector3.down,supportHits,9f,Mask,QueryTriggerInteraction.Ignore);
            int nearbySurfaces=0,terrainHits=0;
            float closestDelta=float.PositiveInfinity,closestNormal=0f;
            for(int i=0;i<count;i++)
            {
                var hit=supportHits[i];
                if(hit.collider==null||Ignore(hit.collider,owner,null))continue;
                nearbySurfaces++;
                if(hit.collider is TerrainCollider)terrainHits++;
                float delta=hit.point.y+offset-foot.y;
                if(Mathf.Abs(delta)<Mathf.Abs(closestDelta)){closestDelta=delta;closestNormal=hit.normal.y;}
            }
            bool supported=GroundNear(foot,owner,null,offset,.7f,.6f,out var floor,true);
            bool clear=Free(foot,owner,null);
            int open=0;
            for(int i=0;i<8;i++)
            {
                var probe=foot+Quaternion.Euler(0,i*45f,0)*Vector3.forward*.3f;
                if(Step(foot,probe,owner,null,offset,out _))open++;
            }
            return "local="+foot.ToString("F2")+" global="+foot.ToGlobalPosition()+
                " nearby_surface_hits="+nearbySurfaces+" terrain_hits="+terrainHits+
                " cast_saturated="+(count>=supportHits.Length)+" nearest_support_delta_m="+closestDelta.ToString("F2")+
                " nearest_normal_y="+closestNormal.ToString("F3")+" local_sea_y="+Datum.LocalSeaY.ToString("F2")+
                " close_support="+supported+" close_support_delta_m="+(supported?(floor.y-foot.y).ToString("F2"):"n/a")+
                " standing_clear="+clear+" clear_short_steps="+open+"/8";
        }
        internal static bool Step(Vector3 from,Vector3 guess,Unit owner,Unit carrier,float offset,out Vector3 point)
        {
            point=from;
            var horizontal=guess-from;horizontal.y=0;float distance=horizontal.magnitude;
            // Small continuous probes keep every elevation layer connected.
            // At 50 degrees, .30m horizontally rises only .36m. Never broaden
            // a long ray enough to jump onto an unrelated roof or lower bridge.
            if(distance>24f)return false;
            int samples=Mathf.Max(1,Mathf.CeilToInt(distance/.30f));
            Slope();float grade=steepest;
            Vector3 last=from;
            for(int i=1;i<=samples;i++){
                var at=from+horizontal*((float)i/samples);at.y=last.y;Vector3 support;
                if(!GroundNear(at,owner,carrier,offset,.7f,.6f,out support,true))return false;
                // Validate the same rounded coordinate the walker will store.
                // A tangent pose rounded into a wall cannot start another step.
                if(i==samples)support=support.ToGlobalPosition().ToLocalPosition();
                float run=new Vector2(support.x-last.x,support.z-last.z).magnitude;
                float rise=support.y-last.y;bool lip=Mathf.Abs(rise)>run*grade+.025f;
                if(!lip&&ClearStride(last,support,owner,carrier,run)){last=support;continue;}
                if(!StepClear(support,owner,carrier))return false;
                if(lip){
                    // A real, low upward curb is permitted with body clearance.
                    // Both directions need nearby physical support; gaps and tall ledges fail.
                    if(Mathf.Abs(rise)>.55f||run>.35f||!Segment(last+Vector3.up*.60f,support+Vector3.up*.60f,owner,carrier))return false;
                }else if(!Segment(last,support,owner,carrier))return false;
                last=support;
            }
            // Check the position actually stored by the ground mover after its
            // terrain correction and floating-origin coordinate round trip.
            if(GroundAircraftClearance.Applies(owner,carrier)&&
               GroundAircraftClearance.Blocks(from,last.ToGlobalPosition().ToLocalPosition()))return false;
            point=last;return true;
        }
    }
}
