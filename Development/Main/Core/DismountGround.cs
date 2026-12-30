using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class Dismount
    {
        // The root stays with its carrier until the manifest is clear. A
        // soldier's own movement, hitbox and gun are released at their feet.
        private int grounded,manual,expired;
        private float[] manualUntil;
        internal bool Grounded(int index)=>(uint)index<Catalog.MaxMembers&&(grounded&(1<<index))!=0;
        internal bool Manual(int index)=>(uint)index<Catalog.MaxMembers&&(manual&(1<<index))!=0;

        internal static bool OnFoot(Squad s,int index)
        {
            if(s==null||s.Members==null||(uint)index>=s.Members.Length)return false;
            if(s.Mode==SquadMode.Ground)return true;
            if(s.Mode==SquadMode.Deploying)return s.Deployment!=null&&s.Deployment.Grounded(index);
            return s.Mode==SquadMode.Paradropping&&s.Flight!=null&&s.Flight.Members!=null&&
                index<s.Flight.Members.Length&&s.Flight.Members[index]!=null&&s.Flight.CombatReady(index);
        }

        // Optional ground-control extensions can take this particular member
        // out of the exit walker without changing the rest of the manifest.
        internal static bool OwnsFeet(Squad s,int index)=>FieldOperators.Detached(s.Members[index]);

        // Preserve the saved manual order, then any authorized objective.
        // The controller itself is still fixed until the last physical exit.
        internal static bool WalkingOrder(Squad s,int index,ref Vector3 target)
        {
            if(s.HasPendingManualOrder)target=s.PendingManualDestination.ToLocalPosition();
            else if(s.Deployment!=null&&s.Deployment.GroundCarrier&&GroundTransport.ExitOrder(s,ref target))return true;
            else if(s.AutonomousObjectives&&!s.EditorHold&&s.HasPendingObjective)
                target=s.PendingObjective.ToLocalPosition();
            else return false;
            return true;
        }

        internal bool SetManual(Squad s,int index,bool held)
        {
            if(s==null||s.Deployment!=this||s.Mode!=SquadMode.Deploying||s.Members==null||
                (uint)index>=s.Members.Length||Grounded(index))return false;
            int bit=1<<index;
            if(!held)
            {
                if(Manual(index))ResumeExit(s,index);
                return false;
            }
            var m=s.Members[index];
            if((expired&bit)!=0||AirframeClear||m==null||m.Part==null||m.Part.hitPoints<=0||
                m.Model==null||m.Model.Dead||s.Vehicle==null||s.Vehicle.disabled)return false;
            if(manualUntil==null)manualUntil=new float[s.Members.Length];
            manual|=bit;
            manualUntil[index]=Time.time+.75f;
            return true;
        }

        private void UpdateManual(Squad s)
        {
            if(manual==0)return;
            for(int i=0;i<s.Members.Length;i++)
            {
                if(!Manual(i))continue;
                // Give a player the full scheduled trip and time to walk the
                // last metres, even if they started at the far end of a queue.
                bool overdue=Ready&&ReleaseTimes!=null&&ReleaseTimes[i]>=0&&
                    Time.time>ReleaseTimes[i]+RampDistance/Mathf.Max(.1f,Speed)+12f;
                if(overdue||s.Members[i].Part.hitPoints<=0||manualUntil==null||Time.time>manualUntil[i])
                    ResumeExit(s,i);
            }
        }

        private void ResumeExit(Squad s,int i)
        {
            manual&=~(1<<i);
            if(!s.Server||s.Members[i].Part.hitPoints<=0)return;
            // Do not reclaim an abandoned player at their old seat, or let
            // an elapsed schedule put them half way down the ramp instantly.
            expired|=1<<i;
            if(CabinStarts!=null)CabinStarts[i]=s.transform.InverseTransformPoint(s.Members[i].Part.transform.position);
            if(Standing!=null)Standing[i]=true;
            if(TurnSeconds!=null)TurnSeconds[i]=.15f;
            if(Ready&&ReleaseTimes!=null)
                ReleaseTimes[i]=Mathf.Max(ReleaseTimes[i],Time.time+CabinReadyDuration(i));
            SquadNet.Dirty=true;
        }

        // Called only by the authoritative cabin controller. Never take a
        // remote input vector as a world position or permit a skipped hatch.
        internal bool TryGroundMember(Squad s,int index,Vector3 worldFoot)
        {
            if(s==null||!s.Server||s.Deployment!=this||s.Mode!=SquadMode.Deploying||!Ready||
               !Manual(index)||AirframeClear||s.Members==null||(uint)index>=s.Members.Length||
               manualUntil==null||Time.time>manualUntil[index]||
               s.Vehicle==null||s.Vehicle.disabled||ReleaseTimes==null||ReleaseTimes[index]<0||
               !new PersistentID{Id=s.CarrierId}.TryGetUnit(out var carrier)||carrier==null||carrier.disabled||
               carrier.HQ.Value!=s.Vehicle.HQ.Value)return false;
            if(GroundCarrier)
            {
                if(!(carrier is GroundVehicle truck)||Time.time<Started+GroundTransportHatch.OpeningSeconds||
                    !GroundTransport.CanWalkOut(s,truck))return false;
            }
            else if(!(carrier is Aircraft aircraft)||!Transport.GroundSafe(aircraft)||
                !DoorRouting.Ready(aircraft,PortalFor(index)))return false;
            var m=s.Members[index];
            if(m==null||m.Part==null||m.Part.hitPoints<=0||m.Model==null||m.Model.Dead||
                !((worldFoot-m.Part.transform.position).sqrMagnitude<=1.5f*1.5f)||
                !((worldFoot-s.transform.TransformPoint(FootFor(index))).sqrMagnitude<=1.5f*1.5f))return false;
            var lip=s.transform.TransformPoint(ExitFor(index));
            var delta=ParaFlight.Horizontal(worldFoot-lip);
            var axis=ParaFlight.Horizontal(s.transform.TransformDirection(FootFor(index)-ExitFor(index)));
            if(axis.sqrMagnitude<.01f)axis=ParaFlight.Horizontal(s.transform.TransformDirection(ExitFor(index)-EntryFor(index)));
            if(axis.sqrMagnitude<.01f||Vector3.Dot(delta,axis.normalized)<-.05f||
                delta.sqrMagnitude>64f||Mathf.Abs(worldFoot.y-lip.y)>3f||
                !WalkSurface.GroundNear(worldFoot,s.Vehicle,carrier,.04f,.42f,.65f,out var floor,true)||
                !WalkSurface.Free(floor,s.Vehicle,null))return false;
            Place(s,index,floor);
            return true;
        }

        private void Place(Squad s,int i,Vector3 floor)
        {
            manual&=~(1<<i);grounded|=1<<i;
            var m=s.Members[i];
            m.Part.transform.position=floor;
            Visibility(m,true);
            m.Weapon.enabled=true;m.Turret.SetStowed(false);
            if(s.Server)m.Turret.enabled=true;
            if(s.Server)
            {
                if(s.MemberMotion==null)MemberNavigation.Reset(s);
                MemberNavigation.Reseed(s,i,floor);
                if(walks==null)walks=new ExitWalk[s.Members.Length];
                walks[i].Seed(floor);
                SquadNet.Dirty=true;
            }
        }
    }

    internal static partial class GroundTransport
    {
        internal static bool CanWalkOut(Squad s,GroundVehicle truck)=>
            active.TryGetValue(s.CarrierId,out var transfer)&&transfer.Squad==s&&transfer.Vehicle==truck&&
            transfer.Unloading&&!truck.IsSlung()&&transfer.Speed<=StopSpeed*2f;

        // Read the same continuation Dismounted will apply, without consuming
        // a transport waypoint or sending a command from inside the carrier.
        internal static bool ExitOrder(Squad s,ref Vector3 target)
        {
            if(!active.TryGetValue(s.CarrierId,out var transfer)||transfer.Squad!=s||!transfer.Unloading)return false;
            if(transfer.PreviousManual)
                target=(transfer.PreviousRoute?.Length>0?transfer.PreviousRoute[0]:transfer.PreviousDestination).ToLocalPosition();
            else if(transfer.Assault&&!transfer.PreviousEditorHold)target=transfer.AssaultGoal.ToLocalPosition();
            else return false;
            return true;
        }
    }
}
