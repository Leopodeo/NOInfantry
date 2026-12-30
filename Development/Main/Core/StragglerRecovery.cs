using UnityEngine;

namespace NOInfantry.Squads
{
    // Emergency correction for a soldier left behind on a small ledge or
    // separated from its single native squad controller. This is NOT normal
    // squad movement: all eligible members try walking and regrouping first.
    internal static class StragglerRecovery
    {
        private const float ScanInterval=.5f;
        private const float RetryInterval=12f;
        private const float MaxVerticalSeparation=4f;
        private static readonly Vector3[] CandidateOffsets={
            Vector3.zero,
            new Vector3(.9f,0,0),new Vector3(-.9f,0,0),
            new Vector3(0,0,.9f),new Vector3(0,0,-.9f),
            new Vector3(1.8f,0,0),new Vector3(-1.8f,0,0),
            new Vector3(0,0,1.8f),new Vector3(0,0,-1.8f),
            new Vector3(1.3f,0,1.3f),new Vector3(-1.3f,0,1.3f),
            new Vector3(1.3f,0,-1.3f),new Vector3(-1.3f,0,-1.3f)
        };

        internal static void Tick(Squad squad)
        {
            // Ground-member offsets are not yet in the multiplayer snapshot.
            // Keep local visual recovery until an authoritative per-member
            // relocation packet is implemented; server-only recovery would
            // strand remote clients' visuals indefinitely.
            if(squad==null||squad.Members==null||squad.Vehicle==null||squad.Vehicle.rb==null||
               Plugin.RecoverGroundStragglers==null||!Plugin.RecoverGroundStragglers.Value||
               squad.Mode!=SquadMode.Ground||UrbanShelter.IsApproaching(squad)||squad.ShelterSlots!=null||squad.Deployment!=null||
               squad.Boarding!=null||squad.Flight!=null||squad.Combat.UnderFire||
               GameManager.gameState==GameState.Editor||Time.time<squad.SafeDropUntil||
               Time.time<squad.NextStragglerScan)return;
            squad.NextStragglerScan=Time.time+ScanInterval;
            int count=squad.Members.Length;
            if(squad.StragglerExceededSince==null||squad.StragglerExceededSince.Length!=count)
            {
                squad.StragglerExceededSince=new float[count];
                squad.StragglerRetryAfter=new float[count];
            }
            float limit=Plugin.GroundStragglerDistance.Value;
            // Resolve per-member positions from origin-stable coordinates first.
            // Otherwise a local-world rebase can look exactly like a broken
            // squad root and provoke a kilometre-scale recovery teleport.
            if(MemberNavigation.ReconcileOrigin(squad))
            {squad.RootDisplacementSince=0;return;}
            // If MOST soldiers are a huge distance from the squad proxy, the
            // proxy may have snapped or rebased. Recover the controller, not
            // teleport the entire squad one-by-one across the map.
            if(squad.Server&&RealignDisplacedController(squad,limit))return;
            for(int i=0;i<count;i++)
            {
                var member=squad.Members[i];if(FieldOperators.Detached(member))continue;
                if(member==null||member.Part==null||member.Model==null||member.Model.Dead||member.Part.hitPoints<=0)
                {squad.StragglerExceededSince[i]=0;continue;}
                Vector3 current=member.Part.transform.position;
                Vector3 center=squad.transform.position;
                Vector3 diff=current-center;
                float horizontal=new Vector2(diff.x,diff.z).magnitude;
                float scale=squad.AdaptiveGroundFormation?squad.AdaptiveFormationScale:1f;
                Vector3 expected=(Catalog.Formation(i,count)+MemberNavigation.FormationOffset(squad,i))*scale;
                float allowed=Mathf.Max(limit,new Vector2(expected.x,expected.z).magnitude+6f);
                // Also check the member's assigned slot DURING transit. A member
                // can lag badly behind its marching squad while still falling
                // within the root-centered radius of a wide formation.
                Vector3 slot=squad.transform.TransformPoint(expected);
                float slotError=Vector2.Distance(new Vector2(current.x,current.z),new Vector2(slot.x,slot.z));
                float allowedSlotError=Mathf.Max(6f,limit*.60f);
                bool invalid=float.IsNaN(current.x)||float.IsNaN(current.y)||float.IsNaN(current.z)||
                    float.IsInfinity(current.x)||float.IsInfinity(current.y)||float.IsInfinity(current.z);
                // A no-order squad owns its landed footprints. Formation-slot
                // error is not a valid reason to teleport idle parachutists.
                // During transit, tolerate ordinary slot-following error and
                // only recover after genuine sustained separation/stalling.
                bool tooFar=invalid||
                    horizontal>(squad.HasDestination?allowed+4f:allowed+8f)||
                    Mathf.Abs(diff.y)>MaxVerticalSeparation||
                    (squad.HasDestination&&slotError>Mathf.Max(16f,allowedSlotError)&&
                        (MemberNavigation.Stalled(squad,i)||horizontal>allowed));
                if(!tooFar){squad.StragglerExceededSince[i]=0;continue;}
                if(squad.StragglerExceededSince[i]<=0)
                {squad.StragglerExceededSince[i]=Time.time;continue;}
                if(Time.time-squad.StragglerExceededSince[i]<Plugin.GroundStragglerDelay.Value||
                    Time.time<squad.StragglerRetryAfter[i])continue;
                // A valid walking soldier recovers by a route, not teleporting
                // to a moving ideal slot. The proxy now waits for the group.
                var pending=squad.MemberMotion!=null&&i<squad.MemberMotion.Length?squad.MemberMotion[i]:null;
                // A solid obstruction, large detour or temporary queue is not
                // corrupt position data. Only repair genuinely invalid poses.
                if(!invalid && pending!=null && pending.Ready)
                {
                    if(squad.HasDestination)GroundFormation.RequestRecovery(squad);
                    squad.StragglerRetryAfter[i]=Time.time+RetryInterval;
                    continue;
                }
                Vector3 destination;
                if(!TrySafeSlot(squad,i,expected,out destination))
                {
                    // The expensive candidate search is strictly rate limited:
                    // one member per squad scan, other stranded members can
                    // retry during subsequent scans without an FPS spike.
                    squad.StragglerRetryAfter[i]=Time.time+RetryInterval;
                    break;
                }
                member.Part.transform.position=destination;
                squad.ReseedFootSupport(i,destination);
                // In transit the root continues moving. Re-anchor to the
                // current formation slot, not a stale last-known foot point.
                squad.StragglerExceededSince[i]=0;
                squad.StragglerRetryAfter[i]=Time.time+RetryInterval;
                if(squad.Server)
                {
                    GroundFormation.RequestRecovery(squad);
                    Plugin.Log.LogInfo("Infantry straggler recovered: squad="+
                        squad.Vehicle.persistentID.Id+", member="+(i+1)+
                        ", separation="+horizontal.ToString("F1")+"m");
                }
                // One recovery per scan avoids a burst of terrain casts.
                // Infantry remain one networked native squad controller.
                break;
            }
        }
        // A coherent group suddenly >80 m from its parent is a ROOT state
        // error, not eight separate stuck infantrymen. Treat as a single event.
        private static bool RealignDisplacedController(Squad squad,float threshold)
        {
            // Count a *dominant, physically coherent* group, not the centroid of
            // every live member. Previously a single survivor near an invalid
            // root could drag the centroid kilometres from the five real feet.
            int count=squad.Members.Length,live=0,best=0;
            Vector3[] feet=new Vector3[count];bool[] valid=new bool[count];
            for(int i=0;i<count;i++)
            {
                var member=squad.Members[i];if(FieldOperators.Detached(member))continue;
                if(member==null||member.Part==null||member.Model==null||member.Model.Dead||member.Part.hitPoints<=0)continue;
                var motion=squad.MemberMotion!=null&&i<squad.MemberMotion.Length?squad.MemberMotion[i]:null;
                Vector3 pos=motion==null?member.Part.transform.position:motion.GlobalWorld.ToLocalPosition();
                if(float.IsNaN(pos.x)||float.IsNaN(pos.y)||float.IsNaN(pos.z)||
                   float.IsInfinity(pos.x)||float.IsInfinity(pos.y)||float.IsInfinity(pos.z))continue;
                feet[i]=pos;valid[i]=true;live++;
            }
            if(live<2){squad.RootDisplacementSince=0;return false;}
            Vector3 centroid=Vector3.zero;
            for(int i=0;i<count;i++)if(valid[i])
            {
                int grouped=0;Vector3 sum=Vector3.zero;
                for(int j=0;j<count;j++)if(valid[j])
                {
                    Vector3 gap=feet[j]-feet[i];
                    if(Mathf.Abs(gap.y)>8f)continue;
                    gap.y=0;
                    if(gap.sqrMagnitude>45f*45f)continue;
                    sum+=feet[j];grouped++;
                }
                if(grouped>best){best=grouped;centroid=sum/grouped;}
            }
            // Strict majority, and do not chase a widely dispersed formation.
            if(best<2||best<Mathf.CeilToInt(live*.70f))
            {squad.RootDisplacementSince=0;return false;}
            Vector3 root=squad.transform.position;
            Vector3 separation=centroid-root;
            float horizontal=new Vector2(separation.x,separation.z).magnitude;
            float vertical=Mathf.Abs(separation.y);
            float extreme=Mathf.Max(80f,threshold*4f);
            if(horizontal<extreme&&vertical<extreme)
            {squad.RootDisplacementSince=0;return false;}
            // An origin transition can cause one mismatched frame; it must
            // persist. GlobalPosition member footprints already reconciled above.
            if(squad.RootDisplacementSince<=0)
            {
                squad.RootDisplacementSince=Time.time;
                InfantryDiagnostics.Event("root_offset_suspected",squad,
                    "coherent="+best+"/"+live+" horizontal_m="+horizontal.ToString("F1")+
                    " vertical_m="+vertical.ToString("F1"));
                return false;
            }
            if(Time.time-squad.RootDisplacementSince<1.5f)return false;
            Vector3 grounded;
            if(!WalkSurface.GroundNear(centroid,squad.Vehicle,null,0,.8f,1.2f,out grounded)||
               !WalkSurface.Free(grounded,squad.Vehicle,null)||
               Mathf.Abs(grounded.y-centroid.y)>4f)return false;
            // Preserve independent global feet across the parent transform move.
            Vector3[] footprints=new Vector3[count];
            for(int i=0;i<count;i++)if(valid[i])footprints[i]=feet[i];
            squad.Vehicle.rb.position=grounded;
            squad.transform.position=grounded;GroundPose.Capture(squad);
            for(int i=0;i<count;i++)if(valid[i])
            {
                squad.Members[i].Part.transform.position=footprints[i];
                MemberNavigation.Reseed(squad,i,footprints[i]);
            }
            if(squad.LocalPath!=null){squad.LocalPath.Cancelled=true;squad.LocalPath=null;}
            if(squad.Route!=null&&squad.HasDestination)squad.Route.Rebuild(squad);
            for(int i=0;i<squad.StragglerExceededSince.Length;i++)
            {squad.StragglerExceededSince[i]=0;squad.StragglerRetryAfter[i]=Time.time+RetryInterval;}
            GroundFormation.RequestRecovery(squad);
            squad.RootDisplacementSince=0;
            InfantryDiagnostics.Event("squad_root_recovered",squad,"coherent_members="+best+"/"+live+
                " horizontal_m="+horizontal.ToString("F1")+" vertical_m="+vertical.ToString("F1"));
            Plugin.Log.LogWarning("Infantry controller realigned with coherent survivors; displacement="+
                horizontal.ToString("F1")+"m horizontal / "+vertical.ToString("F1")+"m vertical.");
            return true;
        }

        internal static bool TrySafeSlot(Squad squad,int index,Vector3 expected,out Vector3 result)
        {
            result=Vector3.zero;
            Vector3 center=squad.transform.position;
            for(int j=0;j<CandidateOffsets.Length;j++)
            {
                Vector3 candidate=center+squad.transform.rotation*(expected+CandidateOffsets[j]);
                // Probe from the squad controller's walkable elevation rather
                // than from the straggler (which may be on another ledge).
                candidate.y=center.y;
                Vector3 ground;
                if(!WalkSurface.GroundNear(candidate,squad.Vehicle,null,0,.8f,1.0f,out ground)||
                   !WalkSurface.Free(ground,squad.Vehicle,null)||
                   !WalkSurface.ConnectedGround(center,ground,squad.Vehicle,null,0))continue;
                // Recovery is a tiny connected correction, never transport
                // through a wall from a distant or disconnected straggler.
                var actual=squad.MemberMotion!=null&&squad.MemberMotion[index]!=null?squad.MemberMotion[index].GlobalWorld.ToLocalPosition():squad.Members[index].Part.transform.position;
                if(Vector3.Distance(actual,ground)>3f||!WalkSurface.ConnectedGround(actual,ground,squad.Vehicle,null,0))continue;
                bool occupied=false;
                for(int k=0;k<squad.Members.Length;k++)
                {
                    if(k==index)continue;
                    var other=squad.Members[k];
                    if(other==null||other.Model==null||other.Model.Dead||other.Part==null||other.Part.hitPoints<=0)continue;
                    Vector3 gap=other.Part.transform.position-ground;
                    if(Mathf.Abs(gap.y)<1.3f&&gap.x*gap.x+gap.z*gap.z<.75f*.75f)
                    {occupied=true;break;}
                }
                if(occupied)continue;
                result=ground;return true;
            }
            return false;
        }
    }
}
