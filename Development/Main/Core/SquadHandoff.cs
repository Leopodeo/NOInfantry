using System;
using System.Collections.Generic;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One commander per squad. Approval hands over orders, never a camera,
    // a network object, or an active soldier. Both ends are rechecked on commit.
    internal static partial class SquadHandoff
    {
        internal const byte Kind=61;
        enum Op:byte { Ask,Accept,Decline,Withdraw,Offer,Sent,EndOwner,EndApplicant,Restored }
        const float Window=30f;
        sealed class TicketState
        {
            internal Player From,To;
            internal Squad Team;
            internal uint Nonce,Ticket,RecipientId;
            internal float Until;
        }
        static readonly List<TicketState> pending=new List<TicketState>();
        // If a guest disconnects, try to return the deployed team to the
        // consenting commander. Releasing just the camera keeps the grant.
        static readonly List<TicketState> granted=new List<TicketState>();
        static readonly Dictionary<uint,float> delays=new Dictionary<uint,float>();
        static uint outgoing,serial;
        static Squad selectedTeam;
        static float askUntil,replyUntil,nextCheck;
        internal static uint Incoming {get;private set;}
        internal static string Applicant,TeamName;
        internal static float SecondsLeft=>Mathf.Max(0,replyUntil-Time.unscaledTime);
        internal static bool Waiting(Squad s)=>outgoing!=0&&selectedTeam==s;
        internal static Func<Squad,string> Busy;
        internal static Action<Squad,Player> Transferred;

        static bool Ground(Squad s)=>s&&s.Initialized&&s.Vehicle&&!s.Vehicle.disabled&&
            s.Mode==SquadMode.Ground&&s.AliveCount>0&&SquadOwnership.HasOwner(s);
        internal static bool CanAsk(Squad s)=>Ground(s)&&GameManager.GetLocalPlayer<Player>(out var p)&&
            p&&p.HQ&&p.HQ==s.Vehicle.NetworkHQ&&!SquadOwnership.CanCommand(s,p);
        static bool LocalPlayer(Player p)=>p&&GameManager.GetLocalPlayer<Player>(out var here)&&here==p;
        static bool Present(Player p)=>p&&p.HQ&&(LocalPlayer(p)||p.Owner!=null&&SquadNet.Authenticated(p.Owner,p));
        static bool Sees(Player p,Squad s)=>LocalPlayer(p)||SquadNet.VisibleTo(p.Owner,s.Vehicle);

        internal static void Request(Squad s)
        {
            if(!CanAsk(s))return;
            if(outgoing!=0){ShowNotice("A squad request is already open");return;}
            selectedTeam=s;
            outgoing=MapOrderReceipt.NextId();
            askUntil=Time.unscaledTime+Window+4;
            Send(Op.Ask,outgoing,s);
        }
        internal static void Cancel()
        {
            if(outgoing!=0)Send(Op.Withdraw,outgoing);
        }
        internal static void Respond(bool accept)
        {
            if(Incoming!=0&&SecondsLeft>0)Send(accept?Op.Accept:Op.Decline,Incoming);
        }
        static void Send(Op op,uint id,Squad team=null)
        {
            var net=NetworkManagerNuclearOption.i;
            if(!net||!NetworkManagerNuclearOption.IsLoaded||!GameManager.GetLocalPlayer<Player>(out var p)||!p)return;
            var data=new byte[team?13:5];
            data[0]=(byte)op;BitConverter.GetBytes(id).CopyTo(data,1);
            if(team)
            {
                BitConverter.GetBytes(team.Vehicle.persistentID.Id).CopyTo(data,5);
                BitConverter.GetBytes(team.Vehicle.NetId).CopyTo(data,9);
            }
            if(net.Server.Active)Handle(null,p,data);
            else if(net.Client.Active)net.Client.Send(new InfantryPacket{Kind=Kind,Data=data},Channel.Reliable);
        }
        static string TextOnly(string value,int limit)
        {
            value=(value??"").Replace('<','(').Replace('>',')').Replace('\n',' ').Replace('\r',' ').Trim();
            if(value.Length>limit)value=value.Substring(0,char.IsHighSurrogate(value[limit-1])?limit-1:limit);
            return value.Length==0?"Player":value;
        }
        static string NameOf(Player p)=>TextOnly(p.GetDisplayName(PlayerNameContext.Other),28);
        static void Tell(Player p,Op op,uint id,string message,string team="")
        {
            if(!Present(p))return;
            using(var output=new MemoryStream())
            using(var writer=new BinaryWriter(output))
            {
                writer.Write((byte)op);writer.Write(id);writer.Write(message);writer.Write(team);
                var b=output.ToArray();
                if(LocalPlayer(p))Receive(b);
                else SquadNet.SendAuthenticated(p.Owner,Kind,b);
            }
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length<7||data.Length>512)return;
            using(var r=new BinaryReader(new MemoryStream(data,false)))
            {
                var op=(Op)r.ReadByte();uint id=r.ReadUInt32();
                if(id==0)return;
                string message=r.ReadString(),team=r.ReadString();
                if(op==Op.Offer)
                {
                    Applicant=message;TeamName=team;Incoming=id;replyUntil=Time.unscaledTime+Window;
                    return;
                }
                if(op==Op.EndOwner&&Incoming==id)Incoming=0;
                else if(op==Op.EndApplicant&&outgoing==id){outgoing=0;selectedTeam=null;}
                else if(op!=Op.Restored&&(op!=Op.Sent||outgoing!=id))return;
                ShowNotice(message);
            }
        }
        static Player Owner(Squad s)
        {
            if(GameManager.GetLocalPlayer<Player>(out var here)&&here&&SquadOwnership.CanCommand(s,here))return here;
            Player result=null;
            SquadNet.ForConnected((peer,p)=>{if(SquadOwnership.CanCommand(s,p))result=p;});
            return result;
        }
        static string Check(TicketState o)
        {
            if(Time.unscaledTime>=o.Until)return "Squad request expired";
            if(!Present(o.From)||!Present(o.To))return "Player unavailable";
            var s=o.Team;
            if(!Ground(s)||!s.Server||o.From.HQ!=s.Vehicle.NetworkHQ||!Sees(o.From,s)||!Sees(o.To,s)||
                !SquadOwnership.CanCommand(s,o.To)||SquadOwnership.CanCommand(s,o.From))return "Squad assignment changed";
            if(s.GroundPickupCarrier||s.F7PickupAircraft||s.AfterShelterPickup||s.Vehicle.IsSlung())return "Squad is in transit";
            return Busy?.Invoke(s);
        }
        internal static void Handle(INetworkPlayer peer,Player p,byte[] b)
        {
            if(!p||!p.HQ||!p.IsServer||b==null||b.Length<5||!MissionManager.IsRunning||
               (peer==null?!LocalPlayer(p):!SquadNet.Authenticated(peer,p)))return;
            var op=(Op)b[0];uint id=BitConverter.ToUInt32(b,1);
            if(id==0)return;
            if(op==Op.Ask&&b.Length==13)
            {
                float now=Time.unscaledTime;
                if(delays.TryGetValue(p.NetId,out float delay)&&now<delay)
                {Tell(p,Op.EndApplicant,id,"Wait a moment before requesting again");return;}
                delays[p.NetId]=now+2f;
                uint pid=BitConverter.ToUInt32(b,5),net=BitConverter.ToUInt32(b,9);
                if(pid==0||net==0||!new PersistentID{Id=pid}.TryGetUnit(out var unit)||!unit||unit.NetId!=net||
                   !unit.IsServer||unit.NetworkHQ!=p.HQ||!unit.TryGetComponent<Squad>(out var s)||
                   !Ground(s)||!Sees(p,s)||SquadOwnership.CanCommand(s,p))
                {Tell(p,Op.EndApplicant,id,"Squad unavailable");return;}
                var owner=Owner(s);
                if(!owner){Tell(p,Op.EndApplicant,id,"Squad commander is offline");return;}
                foreach(var active in pending)
                    if(active.Team==s||active.From==p||active.To==owner)
                    {Tell(p,Op.EndApplicant,id,"A squad request is already pending");return;}
                if(++serial==0)serial++;
                var o=new TicketState{From=p,To=owner,Team=s,Nonce=id,Ticket=serial,RecipientId=p.NetId,Until=now+Window};
                string problem=Check(o);
                if(problem!=null){Tell(p,Op.EndApplicant,id,problem);return;}
                pending.Add(o);
                Tell(owner,Op.Offer,o.Ticket,NameOf(p),TextOnly(s.Spec.Name,48));
                Tell(p,Op.Sent,id,"Request sent to "+NameOf(owner));
                return;
            }
            if(b.Length!=5)return;
            for(int i=pending.Count-1;i>=0;i--)
            {
                var o=pending[i];
                if(op==Op.Withdraw&&o.From==p&&o.Nonce==id)
                {Finish(i,"Squad request cancelled");return;}
                if((op!=Op.Accept&&op!=Op.Decline)||o.To!=p||o.Ticket!=id)continue;
                string reason=Check(o);
                if(reason!=null){Finish(i,reason);return;}
                if(op==Op.Decline){Finish(i,"Squad request declined");return;}
                for(int j=granted.Count-1;j>=0;j--)
                    if(granted[j].Team==o.Team)granted.RemoveAt(j);
                granted.Add(o);
                SquadOwnership.SetOwner(o.Team,o.From);
                Transferred?.Invoke(o.Team,o.From);
                Finish(i,"Command transferred to "+NameOf(o.From),"Approved  /  Select the squad to command it");
                return;
            }
        }
        static void Finish(int i,string message,string applicant=null)
        {
            var o=pending[i];pending.RemoveAt(i);
            Tell(o.To,Op.EndOwner,o.Ticket,message);
            Tell(o.From,Op.EndApplicant,o.Nonce,applicant??message);
        }
        internal static void Tick(bool server)
        {
            if(!MissionManager.IsRunning){Reset();return;}
            var now=Time.unscaledTime;
            if(server&&(pending.Count!=0||granted.Count!=0)&&now>=nextCheck)
            {
                nextCheck=now+.35f;
                for(int i=granted.Count-1;i>=0;i--)
                {
                    var grant=granted[i];
                    var s=grant.Team;
                    if(!s||!s.Vehicle||s.Vehicle.disabled||s.AliveCount<1||
                       s.CommandPlayerId!=grant.RecipientId||!s.Server)
                    {granted.RemoveAt(i);continue;}
                    if(Present(grant.From)&&grant.From.HQ==s.Vehicle.NetworkHQ)continue;
                    // Boarding and evacuation have separate crew handoffs.
                    if(s.Mode==SquadMode.Ground)
                    {
                        // A second disconnect or faction change can leave both
                        // commanders unavailable. Release the AI to its faction.
                        var receiver=Present(grant.To)&&grant.To.HQ==s.Vehicle.NetworkHQ?grant.To:null;
                        SquadOwnership.SetOwner(s,receiver);
                        Transferred?.Invoke(s,receiver);
                        if(receiver)Tell(receiver,Op.Restored,grant.Ticket,"Command returned  /  "+TextOnly(s.Spec.Name,48));
                    }
                    granted.RemoveAt(i);
                }
                for(int i=pending.Count-1;i>=0;i--)
                {
                    string reason=Check(pending[i]);
                    if(reason!=null)Finish(i,reason);
                }
            }
            if(Incoming!=0&&now>=replyUntil)Incoming=0;
            if(outgoing!=0&&now>=askUntil){outgoing=0;selectedTeam=null;ShowNotice("Squad request expired");}
        }
        internal static void Reset()
        {
            pending.Clear();granted.Clear();delays.Clear();Incoming=outgoing=0;selectedTeam=null;
            Applicant=TeamName="";nextCheck=askUntil=replyUntil=0;ClearUI();
        }
    }
}
