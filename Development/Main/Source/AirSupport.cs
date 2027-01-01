using System;
using System.IO;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsRecon
    {
        internal const byte Report=180;
        // A report goes only to the requesting soldier's controller. Use the
        // assigned squad, lease and original order ID, not the current aircraft,
        // because a multi-contact mission may hand off to another pilot.
        enum Phase:byte { Clear, Inbound, Search, Engage, Offered, Piloted }
        static Squad observer;
        static uint lease,order;
        static bool areaLock;
        static GlobalPosition location;
        static float validUntil,nextCancel;

        internal static bool SupportActive=>order!=0&&observer&&observer==VcsLink.Local&&
            VcsLink.Assignment(observer)==lease&&Time.unscaledTime<validUntil;
        internal static bool AreaMark(out GlobalPosition point)
        {
            point=location;
            return areaLock&&SupportActive;
        }
        internal static bool UnlockArea(bool contact)
        {
            if(!AreaMark(out var point))return false;
            if(!contact)return true;
            var camera=VcsView.Camera;
            if(!camera)return false;
            // A reported target can cross the centre of a terrain lock. Give
            // the lock precedence only while its square is under the reticle.
            var p=camera.WorldToScreenPoint(point.ToLocalPosition());
            return p.z>0&&Mathf.Abs(p.x-Screen.width*.5f)<19*VcsDismount.Scale&&
                Mathf.Abs(p.y-Screen.height*.5f)<19*VcsDismount.Scale;
        }
        internal static void CancelSupport()
        {
            if(!SupportActive){Vcs.Notify("No air support assigned");return;}
            if(Time.unscaledTime<nextCancel)return;
            if(VcsLink.Pending||observer.Mode!=SquadMode.Ground)
            {Vcs.Notify("Return to your squad to cancel air support");return;}
            nextCancel=Time.unscaledTime+.6f;
            VcsTactical.AbortStrike(observer,order);
        }
        static void RefreshSupport()
        {
            if(order!=0&&!SupportActive)ClearSupport();
        }
        static void ClearSupport()
        {
            if(order!=0)MissionStrip.Remove("air");
            observer=null;lease=order=0;areaLock=false;location=default;
            validUntil=nextCancel=0;
        }
        // Switching members renews the lease. A new controller never inherits
        // this request and a late cancellation cannot cancel a later request.
        static bool Owned(Request r)
        {
            if(!r.Caller||!r.Caller.Vehicle||r.Caller.Vehicle.disabled||r.Caller.Vehicle.NetworkHQ!=r.Side||
                !r.Customer||r.Customer.HQ!=r.Side||!VcsLink.Controls(r.Customer,r.Caller)||
                r.Peer!=null&&(!SquadNet.peers.Contains(r.Peer)||SquadNet.ResolvePlayer(r.Peer)!=r.Customer))return false;
            uint current=VcsLink.Assignment(r.Caller);
            if(current==0)return false;
            if(r.Lease!=current){r.Lease=current;r.NextReport=0;}
            return true;
        }
        internal static string Recall(Player p,Squad s,uint requested,out bool accepted)
        {
            accepted=false;
            var found=new System.Collections.Generic.List<Request>();
            foreach(var r in sorties.Values)
                if(r.Order==requested&&r.Caller==s&&r.Customer==p&&Owned(r))found.Add(r);
            if(found.Count==0)return "Air support order is no longer active";
            // Release every offer and assignment in this order as one group.
            // Only the caller's own mission can be withdrawn.
            foreach(var r in found)sorties.Remove(r.Aircraft);
            foreach(var r in found){r.Selections=null;HandBack(r);}
            SendSupport(found[0],true);
            accepted=true;
            return "Air support cancelled";
        }
        static void HandBack(Request task)
        {
            if(task.Human){SendPilot(task,true);return;}
            var a=task.Aircraft;
            var pilot=task.Pilot;
            if(!a||!a.IsServer||a.Player||a.disabled||a.HasEjected()||a.IsLanded()||a.NetworkHQ!=task.Side||
                !pilot||pilot.aircraft!=a||!(pilot.currentState is AIPilotCombatModes||pilot.currentState is AIHeloCombatState))return;
            // Native reassessment may be deferred mid-pass. Relinquish only
            // the requested contact. Never clear a pilot's unrelated targets.
            var state=pilot.currentState;
            if(task.Target&&F.Get<Unit>(state,"currentTarget")==task.Target)
            {
                F.Set(state,"currentTarget",null);
                if(state is AIPilotCombatModes)F.Set(state,"currentTargetTracking",null);
                if(a.weaponManager)a.weaponManager.RemoveTargetList(task.Target);
            }
            Reassess(pilot);
        }

        static void SendSupport(Request r,bool ended=false)
        {
            r.NextReport=Time.time+.85f;
            var s=r.Caller;
            if(!s||!s.Vehicle||!r.Customer||!r.Side||!Owned(r))return;
            if(r.Human&&!ended)SendPilot(r,false);
            int total=0,waiting=0;
            Request lead=null;
            if(r.Pinned)
            {
                foreach(var active in sorties.Values)
                {
                    if(active.Caller!=s||active.Order!=r.Order||active.Customer!=r.Customer)continue;
                    total++;if(active.Offered)waiting++;
                    if(lead==null||lead.Offered&&!active.Offered)lead=active;
                }
                // A late refusal cannot clear another flight's lock or its X
                // cancellation. Only one report updates the shared status line.
                if(lead!=null&&lead!=r)
                {
                    if(ended)lead.NextReport=0;
                    return;
                }
            }
            var phase=Phase.Clear;
            var point=r.Area;
            float metres=0,closing=0;
            uint aircraft=0,net=0;
            var a=r.Aircraft;
            if(!ended&&a&&!a.disabled)
            {
                if(!r.AreaCall&&r.Target&&!r.Side.TryGetKnownPosition(r.Target,out point))return;
                var delta=ParaFlight.Horizontal(point.ToLocalPosition()-a.transform.position);
                metres=delta.magnitude;
                if(a.rb&&metres>1)closing=Vector3.Dot(a.rb.linearVelocity,delta/metres);
                phase=r.Offered?Phase.Offered:r.Human?Phase.Piloted:
                    !r.Searching?Phase.Engage:metres>1500?Phase.Inbound:Phase.Search;
                aircraft=a.persistentID.Id;net=a.NetId;
            }
            if(r.Peer==null)
            {
                if(VcsLink.Local==s)ShowSupport(s,r.Lease,r.Order,phase,r.AreaCall,point,aircraft,net,metres,closing,total,waiting);
                return;
            }
            if(!SquadNet.VisibleTo(r.Peer,s.Vehicle))return;
            using var stream=new MemoryStream(48);
            using var w=new BinaryWriter(stream);
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write(r.Lease);w.Write(r.Order);w.Write((byte)phase);w.Write(r.AreaCall);
            w.Write(point.x);w.Write(point.y);w.Write(point.z);
            w.Write(aircraft);w.Write(net);w.Write(metres);w.Write(closing);
            if(r.Pinned){w.Write((byte)total);w.Write((byte)waiting);}
            SquadNet.SendAuthenticated(r.Peer,Report,stream.ToArray());
        }
        internal static void ReceiveSupport(byte[] data)
        {
            if(data==null||data.Length!=46&&data.Length!=48||!VcsTactical.Team(data,out var s)||s!=VcsLink.Local||
                VcsLink.Assignment(s)!=BitConverter.ToUInt32(data,8)||data[16]>(byte)Phase.Piloted||data[17]>1)return;
            using var stream=new MemoryStream(data,8,38,false);
            using var reader=new BinaryReader(stream);
            uint token=reader.ReadUInt32(),id=reader.ReadUInt32();
            var phase=(Phase)reader.ReadByte();
            bool area=reader.ReadBoolean();
            float x=reader.ReadSingle(),y=reader.ReadSingle(),z=reader.ReadSingle();
            uint aircraft=reader.ReadUInt32(),net=reader.ReadUInt32();
            float metres=reader.ReadSingle(),closing=reader.ReadSingle();
            if(token==0||id==0||!TacticalRules.Finite(x)||!TacticalRules.Finite(y)||!TacticalRules.Finite(z)||
                !TacticalRules.Finite(metres)||metres<0||!TacticalRules.Finite(closing))return;
            int total=data.Length==48?data[46]:0,waiting=data.Length==48?data[47]:0;
            if(total>TacticalRules.MaxFlights||waiting>total)return;
            ShowSupport(s,token,id,phase,area,new GlobalPosition(x,y,z),aircraft,net,metres,closing,total,waiting);
        }
        static void ShowSupport(Squad s,uint token,uint id,Phase phase,bool area,GlobalPosition mark,uint aircraft,uint net,float metres,float closing,int total,int waiting)
        {
            if(phase==Phase.Clear)
            {
                if(id==order&&observer==s)ClearSupport();
                return;
            }
            observer=s;lease=token;order=id;areaLock=area;location=mark;
            validUntil=Time.unscaledTime+4f;
            string name="AIR SUPPORT";
            if(new PersistentID{Id=aircraft}.TryGetUnit(out var unit)&&unit is Aircraft a&&a&&a.NetId==net&&a.definition)
                name=a.definition.unitName;
            string status=phase==Phase.Offered?"AWAITING PILOT":phase==Phase.Piloted?"ACCEPTED":
                phase==Phase.Inbound?"INBOUND":phase==Phase.Search?"SEARCHING":"ENGAGING";
            string range=Distance(metres);
            if(total>1)
            {
                name="AIR SUPPORT   × "+total;
                status=waiting==total?"AWAITING PILOTS":(total-waiting)+" ACTIVE";
                if(waiting>0)range=waiting+" pending";
            }
            if(waiting==0&&metres>350&&closing>12)
            {
                int t=Mathf.CeilToInt(metres/closing);
                if(t<3600)range+=$"    ETA {t/60:00}:{t%60:00}";
            }
            MissionStrip.Report("air",name,status,range,4f);
        }
    }

    internal static partial class VcsHud
    {
        internal static void AirSupportMark(Squad s,bool map)
        {
            if(!s||Vcs.Roster||VcsView.InMenu||VcsCommand.Busy||VcsVehicle.Active||VcsScout.Open||
                VcsTactical.Open||VcsPad.Wheel||!VcsRecon.AreaMark(out var mark))return;
            float x,y;
            if(map)
            {
                var m=DynamicMap.i;
                if(!m||!m.mapImage||m.mapDimension<=0)return;
                var image=m.mapImage.transform;
                var p=image.position+new Vector3(mark.x,mark.z,0)*(900f*image.lossyScale.x/m.mapDimension);
                x=p.x/VcsDismount.Scale;y=(Screen.height-p.y)/VcsDismount.Scale;
            }
            else
            {
                if(!VcsKit.Optical||!VcsView.Camera||!VcsTransit.OnFoot(s,VcsLink.Index))return;
                var p=VcsView.Camera.WorldToViewportPoint(mark.ToLocalPosition());
                if(p.z<=0)return;
                x=p.x*w;y=(1-p.y)*h;
            }
            if(x<40||x>w-40||y<62||y>h-77)return;
            float r=map?10:17;
            for(int i=-1;i<=1;i+=2)for(int j=-1;j<=1;j+=2)
            {
                float u=x+i*r,v=y+j*r;
                Box(u-(i>0?6:0)-1,v-1,9,3,Ink);
                Box(u-1,v-(j>0?6:0)-1,3,9,Ink);
                Box(u-(i>0?6:0),v,7,1.5f,Amber);
                Box(u,v-(j>0?6:0),1.5f,7,Amber);
            }
            Box(x-2,y-2,4,4,Ink);Box(x-1,y-1,2,2,Amber);
            string label=map?"AIR":"AIR    X   CANCEL";
            float half=map?19:52;
            ShadeUnder(x-half-7,y+r+5,half*2+14,21,.78f);
            Caption(x-half,y+r+15,2*half,label,Amber,12,TextAnchor.MiddleCenter);
        }
    }
}
