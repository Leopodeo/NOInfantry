using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDatalink
    {
        internal readonly struct Contact
        {
            internal readonly Unit Unit;
            internal readonly Vector3 Point;
            internal readonly float Metres;
            internal readonly bool Friendly,Air,Missile,Threat,Closing;
            internal bool LastKnown=>Source.LastKnown;
            internal bool Urgent=>Threat||Closing;
            internal readonly Track Source;
            internal readonly GlobalPosition Known;

            internal Contact(Track source,GlobalPosition known,Vector3 point,float metres,uint ownId)
            {
                Source=source;Known=known;Point=point;Metres=metres;
                Unit=source.Unit;Friendly=source.Friendly;
                Missile=Unit is global::Missile;
                Air=Missile||Unit is Aircraft;
                Threat=!source.LastKnown&&!Friendly&&ownId!=0&&Unit is global::Missile m&&m.targetID.Id==ownId;
                Closing=!source.LastKnown&&!Friendly&&!Threat&&Unit is global::Missile other&&Approaching(other,receiver,point);
            }
        }

        // Cache membership, never independent hostile positions. Fast weapons can appear and
        // cross the view before the general map's half-second snapshot refreshes.
        static readonly List<Track> friends=new(128),hostiles=new(96);
        static readonly List<Contact> picture=new(224);
        // Keep only first-observed times from consecutive live faction sweeps.
        // Seed the initial picture quietly when entering a seat. Otherwise every
        // existing target flashes as a new contact at once.
        static Dictionary<uint,float> currentTimes=new(96),priorTimes=new(96);
        static float acquisitionTime;
        static bool seeded;
        static Unit receiver;
        internal static Unit ClosestThreat{get;private set;}
        internal static Vector3 ThreatPosition{get;private set;}
        internal static bool EstimatedThreat{get;private set;}
        // Some rounds switch to inertial flight immediately after spawning.
        // On a live faction report, flag a nearby pass separately from a
        // positive target ID. This is display priority, never a fire order.
        internal static bool Approaching(Missile m,Unit own,Vector3 position)
        {
            if(!own||!m||m.targetID.Id!=0||!m.rb)return false;
            return NearCourse(position-own.transform.position,
                m.rb.linearVelocity-(own.rb?own.rb.linearVelocity:Vector3.zero));
        }
        internal static bool NearCourse(Vector3 delta,Vector3 velocity)
        {
            float speed2=velocity.sqrMagnitude;
            if(!(speed2>900f))return false;
            float time=-Vector3.Dot(delta,velocity)/speed2;
            if(!(time>0&&time<=12f))return false;
            var near=delta+velocity*time;
            float band=Mathf.Clamp(14f+time*4.5f,14f,55f);
            if(near.x*near.x+near.z*near.z<=band*band&&Mathf.Abs(near.y)<=band*1.6f)return true;
            // The game's surface weapons can loft before their terminal turn.
            // A shallow climb on a close ground bearing is also a caution,
            // never a positive lock. Reject high overflights and crossing tracks.
            if(!(delta.y>=-40f&&delta.y<150f&&velocity.y>2f&&velocity.y<42f))return false;
            float groundSpeed=velocity.x*velocity.x+velocity.z*velocity.z;
            if(groundSpeed<6400f||velocity.y*velocity.y>groundSpeed*.035f)return false;
            float t=-(delta.x*velocity.x+delta.z*velocity.z)/groundSpeed;
            if(!(t>.35f&&t<=12f))return false;
            float x=delta.x+t*velocity.x,z=delta.z+t*velocity.z;
            return x*x+z*z<3600f;
        }
        static float threatRange;
        static void ResetThreat()
        {
            ClosestThreat=null;EstimatedThreat=false;threatRange=float.PositiveInfinity;ThreatPosition=default;
        }
        static FactionHQ side;
        static float nextFriends,nextHostiles;
        static int pictureFrame=-1,reportCount,sampledCount;
        static Vector3 pictureEye;

        static void ClearPicture()
        {
            friends.Clear();hostiles.Clear();picture.Clear();ResetThreat();
            currentTimes.Clear();priorTimes.Clear();seeded=false;
            receiver=null;side=null;
            nextFriends=nextHostiles=0;pictureFrame=-1;reportCount=0;
        }

        static void Register(Unit unit,bool friendly)
        {
            if(!unit||unit==receiver||unit.disabled)return;
            Squad team=null;
            if(unit is GroundVehicle)unit.TryGetComponent(out team);
            else if(unit is Building building)
            {
                // Static objectives need neither a radar nor an attached weapon.
                if(F.Get<bool>(building,"hideOnMap"))return;
            }
            else if(unit is PilotDismounted p)
            {
                if(p.IsOnEjectionRail||p.IsSlung()||CSAR.Controlled(p)||SFRescue.Controlled(p)||
                    F.Get<bool>(p,"captured")||F.Get<float>(p,"hitPoints")<=0)return;
            }
            else if(!(unit is Aircraft||unit is Ship||unit is Missile))return;
            float firstSeen=-10f;
            if(!friendly)
            {
                uint id=unit.persistentID.Id;
                if(!priorTimes.TryGetValue(id,out firstSeen))firstSeen=acquisitionTime;
                currentTimes[id]=firstSeen;
            }
            (friendly?friends:hostiles).Add(new Track{Unit=unit,Friendly=friendly,Infantry=team,FirstSeen=firstSeen});
        }

        static bool ReadTrack(FactionHQ hq,Track track,Vector3 eye,out GlobalPosition known,out float metres,out Vector3 position)
        {
            // Callers of this overload are optical pickers, not renderers.
            return ReadPicture(hq,ref track,eye,out known,out metres,out position)&&!track.LastKnown&&
                (!VcsGrenades.HasSmoke||!VcsGrenades.Blocked(eye,position));
        }

        static bool ReadPicture(FactionHQ hq,ref Track track,Vector3 eye,out GlobalPosition known,out float metres,out Vector3 position)
        {
            track.LastKnown=false;
            known=default;metres=0;position=default;
            var u=track.Unit;
            // The caller already checks the receiving HQ. Keep the report
            // and affiliation live, even on a frame with no membership update.
            if(!u||u.disabled||!u.gameObject.activeInHierarchy||
                track.Infantry is not null&&track.Infantry&&track.Infantry.Mode==SquadMode.Carried)return false;
            var affiliation=u.NetworkHQ;
            if(track.Friendly!=(affiliation==hq))return false;
            // A client's weapon report can precede that missile's HQ reference.
            if(!affiliation&&!(u is Missile))return false;
            if(track.Friendly)
            {
                if(!hq.TryGetKnownPosition(u,out known))return false;
            }
            else
            {
                // Match UnitMapIcon.UpdateIcon. After observation lapses, GetPosition
                // returns the report's stored fix, never the moving unit transform.
                // Recheck identity every draw so deregistration takes effect at once.
                if(hq.trackingDatabase==null||!hq.trackingDatabase.TryGetValue(u.persistentID,out var report)||
                    report==null||!report.TryGetUnit(out var current)||current!=u)return false;
                track.LastKnown=!(u is Building)&&!report.Observed();
                known=report.GetPosition();
            }
            position=known.ToLocalPosition();
            float square=(position-eye).sqrMagnitude;
            if(!(square>.1f)||float.IsInfinity(square))return false;
            metres=Mathf.Sqrt(square);
            return true;
        }

        static void Sample(List<Track> candidates,Vector3 eye,uint ownId)
        {
            for(int i=0;i<candidates.Count;i++)
            {
                var track=candidates[i];
                if(!ReadPicture(side,ref track,eye,out var known,out var metres,out var point))continue;
                var c=new Contact(track,known,point,metres,ownId);
                if(c.Urgent&&(!ClosestThreat||EstimatedThreat&&c.Threat||
                    EstimatedThreat==c.Closing&&c.Metres<threatRange))
                {
                    ClosestThreat=c.Unit;EstimatedThreat=c.Closing;
                    ThreatPosition=point;threatRange=c.Metres;
                }
                picture.Add(c);
            }
        }

        // Uncapped borrowed list. Consume immediately, without sorting or retaining
        // it. Another eye in the same frame needs its own ranges.
        internal static List<Contact> MonitorContacts(Unit own,Vector3 eye)
        {
            var hq=own?own.NetworkHQ:null;
            if(!hq){ClearPicture();return picture;}
            if(receiver!=own||side!=hq)
            {
                ClearPicture();receiver=own;side=hq;
            }
            int frame=Time.frameCount;
            int reports=hq.trackingDatabase?.Count??0;
            if(pictureFrame==frame&&pictureEye.Equals(eye)&&reports==sampledCount)return picture;
            pictureFrame=frame;pictureEye=eye;sampledCount=reports;
            float now=Time.unscaledTime;
            if(now>=nextFriends)
            {
                nextFriends=now+.125f;
                friends.Clear();
                foreach(var id in hq.factionUnits)
                    if(id.TryGetUnit(out var friend))Register(friend,true);
            }
            if(now>=nextHostiles||reports!=reportCount&&now>=nextHostiles-.075f)
            {
                nextHostiles=now+.10f;
                reportCount=reports;
                hostiles.Clear();
                (priorTimes,currentTimes)=(currentTimes,priorTimes);
                currentTimes.Clear();
                acquisitionTime=seeded?Time.timeSinceLevelLoad:-10f;
                if(hq.trackingDatabase!=null)
                {
                    foreach(var report in hq.trackingDatabase.Values)
                        if(report!=null&&report.TryGetUnit(out var enemy))Register(enemy,false);
                    seeded=true;
                }
            }
            picture.Clear();ResetThreat();
            uint ownId=own.persistentID.Id;
            Sample(hostiles,eye,ownId);
            Sample(friends,eye,ownId);
            return picture;
        }
    }
}
