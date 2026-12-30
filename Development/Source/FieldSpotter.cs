using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One observer component per team. The game maintains a reference count
    // of lasers for each target, so each observer owns exactly one reference.
    internal sealed class FieldSpotter : MonoBehaviour
    {
        internal const string Key="FIELD_SPOTTER";
        internal const byte Kind=54;
        private static readonly HashSet<FieldSpotter> deployed=new HashSet<FieldSpotter>();
        private readonly List<Unit> candidates=new List<Unit>(128);
        private readonly HashSet<Unit> visible=new HashSet<Unit>();
        private readonly HashSet<Unit> marked=new HashSet<Unit>();
        private readonly List<Unit> removed=new List<Unit>();
        private Squad squad;
        private FactionHQ owner;
        private float scanAt,reportAt,syncAt,lastReceived;
        private bool remote;
        private uint squadId;
        internal int Count=>marked.Count;

        private void Awake(){squad=GetComponent<Squad>();}
        private void OnDisable(){Release();}
        private void OnDestroy(){Release();}

        private static bool Valid(Squad s)
        {
            return s&&s.Initialized&&s.Vehicle&&!s.Vehicle.disabled&&s.Mode==SquadMode.Ground&&
               !s.Vehicle.IsSlung()&&s.Members!=null&&s.AliveCount>0;
        }
        private void Release()
        {
            if(owner!=null)
            {
                foreach(var target in marked)
                    if(!ReferenceEquals(target,null))owner.UpdateLasedState(target,false);
                if(!remote&&MissionManager.IsRunning&&SquadNet.HasRemotePeers)
                    Send(true);
            }
            marked.Clear();visible.Clear();removed.Clear();candidates.Clear();
            deployed.Remove(this);owner=null;scanAt=reportAt=syncAt=0;lastReceived=0;
        }

        private void Update()
        {
            if(!MissionManager.IsRunning||!Valid(squad)||!(squad.Vehicle.HQ.Value is FactionHQ faction)||!faction)
            {
                if(!ReferenceEquals(owner,null))Release();
                return;
            }
            if(!squad.Server)
            {
                if(remote&&owner!=null&&(owner!=faction||Time.time-lastReceived>4||
                   !GameManager.GetLocalPlayer<Player>(out var pilot)||pilot?.HQ!=owner))Release();
                return;
            }
            if(remote||owner!=faction)
            {
                Release();remote=false;owner=faction;squadId=squad.Vehicle.persistentID.Id;
                scanAt=Time.time+(squadId%9)*.036f;deployed.Add(this);
            }
            if(Time.time<scanAt)return;
            scanAt=Time.time+.47f;
            float radius=Plugin.FieldSpotterRange.Value;
            candidates.Clear();visible.Clear();
            BattlefieldGrid.GetUnitsInRangeNonAlloc(squad.transform.position.ToGlobalPosition(),radius+20,candidates);
            foreach(var u in candidates)
            {
                if(!Enemy(owner,u)||visible.Contains(u)||!Sees(u,default))continue;
                visible.Add(u);
            }
            bool changed=Reconcile(true,Time.time>=reportAt);
            if(Time.time>=reportAt)reportAt=Time.time+1.6f;
            if((changed||Time.time>=syncAt)&&SquadNet.HasRemotePeers)Send(false);
        }

        private static bool Enemy(FactionHQ h, Unit u)
        {
            return h&&u&&!u.disabled&&!(u is Missile)&&!(u is Scenery)&&u.HQ.Value!=null&&
                u.HQ.Value!=h&&u.persistentID.IsValid;
        }
        private bool Reconcile(bool authoritative,bool refresh)
        {
            bool changed=false;removed.Clear();
            foreach(var t in marked)if(!visible.Contains(t)||!t)removed.Add(t);
            foreach(var t in removed)
            {
                marked.Remove(t);
                if(!ReferenceEquals(t,null))owner.UpdateLasedState(t,false);
                changed=true;
            }
            foreach(var t in visible)
            {
                bool gained=marked.Add(t);
                if(gained){owner.UpdateLasedState(t,true);changed=true;}
                if(authoritative&&(gained||refresh))owner.RpcUpdateTrackingInfo(t.persistentID);
            }
            return changed;
        }

        private bool Sees(Unit target,GlobalPosition point)
        {
            float radius=Plugin.FieldSpotterRange.Value;
            Vector3 at;
            if(target)
            {
                // A zero signature includes embarked passengers. Do not let
                // the new sensor reveal them or defeat the drone visual cap.
                float signature=target.GetVisibility();
                if(signature<=0)return false;
                float magnification=2f;
                if(target is GroundVehicle&&Catalog.Is(target.definition)&&target.TryGetComponent<Squad>(out var team))
                {
                    magnification*=Plugin.InfantryOpticalMultiplier.Value;
                    if(InfantryVisibility.Matched)radius*=InfantryVisibility.RangeScale(team.Spec);
                }
                radius=Mathf.Min(radius,signature*magnification);
                if(ReconDroneAirframe.Is(target))radius=Mathf.Min(radius,DroneVisibility.VisualRange);
                at=RocketFireControl.TargetPoint(target);
            }
            else at=point.ToLocalPosition()+Vector3.up*.39f;
            foreach(var m in squad.Members)
            {
                if(m==null||!m.Part||m.Part.hitPoints<=0||m.Model.Dead||!m.Hitbox.enabled||
                    FieldOperators.Detached(m))continue;
                Vector3 eye=m.Part.transform.position+Vector3.up*1.52f;
                if((at-eye).sqrMagnitude>radius*radius)continue;
                if(ShotPath.Segment(eye,at,squad.Vehicle,target))return true;
            }
            return false;
        }

        // Recheck LOS for fire authorization, rather than trusting a
        // possibly stale tracking record or a different player's laser.
        internal static bool Observed(FactionHQ team,Unit target,GlobalPosition point)
        {
            if(!team||target!=null&&!Enemy(team,target))return false;
            foreach(var observer in deployed)
            {
                if(!observer||observer.owner!=team||!Valid(observer.squad)||observer.squad.Vehicle.HQ.Value!=team)continue;
                if(observer.remote&&target!=null){if(observer.marked.Contains(target))return true;continue;}
                if(observer.Sees(target,point))return true;
            }
            return false;
        }

        private void Send(bool clear)
        {
            syncAt=Time.time+1.2f;
            if(!owner||squadId==0)return;
            // Small, faction-private, complete snapshots. A lost contact
            // also removes its designation from an already connected client.
            int count=clear?0:Math.Min(4095,marked.Count);
            // Four bytes stand for a removed observer. An active team with
            // an empty view sends an invalid unit ID so its clients can
            // still preview ground-point coverage away from enemy contacts.
            var data=new byte[4+(clear?0:Math.Max(count,1))*4];
            Put(data,0,squadId);
            int i=0;
            if(!clear)foreach(var target in marked)
            {
                if(i==count)break;
                if(target)Put(data,4+4*i++,target.persistentID.Id);
            }
            SquadNet.BroadcastFaction(owner,Kind,data);
        }
        private static void Put(byte[] data,int index,uint value)
        {
            data[index]=(byte)value;data[index+1]=(byte)(value>>8);
            data[index+2]=(byte)(value>>16);data[index+3]=(byte)(value>>24);
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length<4||data.Length>16384||(data.Length&3)!=0||
               !GameManager.GetLocalPlayer<Player>(out var pilot)||pilot?.HQ==null||
               !new PersistentID{Id=BitConverter.ToUInt32(data,0)}.TryGetUnit(out var unit)||!unit||
               unit.IsServer||unit.HQ.Value!=pilot.HQ||!unit.TryGetComponent<FieldSpotter>(out var observer))return;
            if(!Valid(observer.squad)||data.Length==4){observer.Release();return;}
            if(observer.owner!=pilot.HQ)observer.Release();
            observer.remote=true;observer.owner=pilot.HQ;observer.lastReceived=Time.time;deployed.Add(observer);
            observer.visible.Clear();
            for(int i=4;i<data.Length;i+=4)
            {
                var id=new PersistentID{Id=BitConverter.ToUInt32(data,i)};
                if(id.Id!=0&&id.IsValid&&id.TryGetUnit(out var target)&&Enemy(pilot.HQ,target))observer.visible.Add(target);
            }
            observer.Reconcile(false,false);
        }
    }
}
