using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using static NOInfantry.Squads.AIAircraftPolicy;

namespace NOInfantry.Squads
{
    // The operator sees type, base and price. All spawn references, eligibility
    // and the price actually debited stay in the host's short-lived offer.
    internal sealed class MedicalOffer
    {
        internal uint Id;
        internal AircraftDefinition Type;
        internal SavedAirbase Origin;
        internal string Name,Field;
        internal float Distance,Price;
        internal int Seats;
    }

    internal static partial class VcsTransport
    {
        // Use the ordinary transport pool, with an empty cabin. A medical
        // detachment needs seats for the patients, not the healthy squad.
        static bool MedicalFit(Player p,Squad s,AircraftDefinition type,int patients,out int seats,out Loadout fit)
        {
            seats=0;fit=null;
            if(patients<1||!FleetAircraft(p.HQ,type)||!(type.value>0&&type.value<1e6f))return false;
            var a=type.unitPrefab.GetComponent<Aircraft>();
            // Autopilot.Awake populates a.autopilot only on live airframes.
            if(!a.GetComponentInChildren<AutopilotHelo>(true)||!CompactAirTransport.Usable(a,s.Spec)||
               Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(a))return false;
            var sets=a.weaponManager.hardpointSets;
            var slots=new List<Loadout.Mount>(sets.Length);
            foreach(var set in sets)slots.Add(Loadout.Mount.Empty);
            fit=new Loadout(slots);
            seats=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.NativeLoadout(a,fit))/
                Mathf.Max(1,Motorbikes.Stride(s.Spec));
            return seats>=patients&&fit.AllowedByHQ(a.weaponManager,p.HQ);
        }
        static string MedicalLabel(string text,string fallback)
        {
            if(string.IsNullOrWhiteSpace(text))return fallback;
            text=text.Replace('\n',' ').Replace('\r',' ').Trim();
            return text.Length<=32?text:text.Substring(0,char.IsHighSurrogate(text[30])?30:31)+"…";
        }
        internal static void MedicalOptions(Player p,Squad s,int patients,float range,List<MedicalOffer> offers)
        {
            if(!Server||!Encyclopedia.i||!Spawner.i||!LevelInfo.i||MissionManager.CurrentMission?.airbases==null)return;
            foreach(var type in Encyclopedia.i.aircraft)
            {
                if(!MedicalFit(p,s,type,patients,out int seats,out _))continue;
                var site=Closest(p,s,type,false);
                if(site==null)continue;
                float distance=Vector3.Distance(site.Center.ToLocalPosition(),s.transform.position);
                if(!(distance<=range))continue;
                var name=string.IsNullOrWhiteSpace(site.DisplayName)?site.UniqueName:site.DisplayName;
                offers.Add(new MedicalOffer{Id=Serial(),Type=type,Origin=site,Seats=seats,Price=type.value,
                    Name=MedicalLabel(type.unitName,"Helicopter"),Field=MedicalLabel(name,"Friendly base"),Distance=distance});
            }
            offers.Sort((x,y)=>x.Price!=y.Price?x.Price.CompareTo(y.Price):x.Distance.CompareTo(y.Distance));
        }

        internal static string SpawnMedical(Player p,Squad s,MedicalOffer offer,int patients,float range,out Aircraft a)
        {
            a=null;
            var type=offer.Type;var site=offer.Origin;
            if(!Server||!Spawner.i||!LevelInfo.i||!Airfield(site,p)||
               !MedicalFit(p,s,type,patients,out int seats,out var load)||seats!=offer.Seats||
               type.value!=offer.Price||!(Vector3.Distance(site.Center.ToLocalPosition(),s.transform.position)<=range))
                return "MEDEVAC base, capacity or cost changed. Request again.";
            if(!(p.Allocation>=offer.Price))return "MEDEVAC   /   Insufficient personal funds";
            var bay=Bay(site.Airbase,type);
            if(!bay)return "MEDEVAC   /   Hangar unavailable. Request again.";
            var previous=F.Get<GameObject>(bay,"spawnedObject");
            int before=p.HQ.GetUnitSupply(type);
            var result=bay.TrySpawnAircraft(null,type,default(LiveryKey),load,null,1f);
            if(!result.Allowed)return "MEDEVAC   /   Hangar unavailable. No charge.";
            // Hangar.TrySpawnAircraft debits one AI reserve. This airframe
            // is purchased out of the operator's personal allocation.
            if(p.HQ.GetUnitSupply(type)==before-1)p.HQ.ModifyUnitSupply(type,1);
            var go=F.Get<GameObject>(bay,"spawnedObject");
            if(!go||go==previous||!go.TryGetComponent<Aircraft>(out var spawn)||spawn.definition!=type||
               !spawn.IsServer||spawn.disabled||spawn.NetworkHQ!=p.HQ||spawn.Player||Assigned(spawn))
                return "MEDEVAC   /   No available airframe. No charge.";
            a=spawn;
            return null;
        }
    }

    internal static partial class VcsMedicalEvac
    {
        const int OfferLimit=24;
        const float QuoteLife=45f;
        const string NoLift="No available helicopter with room for the wounded";
        const string NoPickup="No safe pickup site   /   Move to open ground";
        const string NoBase="No friendly base with a clear landing area";
        sealed class Options
        {
            internal Squad Team;
            internal FactionHQ Side;
            internal uint Token,Net;
            internal float Until;
            internal int Selected;
            internal readonly List<MedicalOffer> Choices=new();
            internal bool Valid(Squad s)=>Team==s&&s&&s.Vehicle&&s.Mode==SquadMode.Ground&&
                s.Vehicle.NetworkHQ==Side&&s.Vehicle.NetId==Net&&VcsLink.Assignment(s)==Token&&Time.unscaledTime<Until;
        }
        static ConditionalWeakTable<Player,Options> quotes=new();
        static Options local;
        static void ClearOffers(){quotes=new();local=null;}
        static void Revoke(Player p)
        {
            quotes.Remove(p);
            if(GameManager.GetLocalPlayer<Player>(out var me)&&p==me)local=null;
        }
        static string OfferFallback(Flight t,string reason)
        {
            var s=t.Squad;var p=t.Requester;
            if(!VcsLink.Controls(p,s)||!Online(p,t.Side)||!Plugin.AllowAIAircraftInfantry.Value)return reason;
            var q=new Options{Team=s,Side=t.Side,Token=VcsLink.Assignment(s),Net=s.Vehicle.NetId,Until=Time.unscaledTime+QuoteLife};
            VcsTransport.MedicalOptions(p,s,VcsMedical.CountForEvac(s),MaximumRange,q.Choices);
            if(q.Choices.Count==0)return reason==NoLift?"No helicopter or eligible hangar within 18 km":reason;
            if(q.Choices.Count>OfferLimit)q.Choices.RemoveRange(OfferLimit,q.Choices.Count-OfferLimit);
            Revoke(p);quotes.Add(p,q);
            if(GameManager.GetLocalPlayer<Player>(out var me)&&p==me)local=q;
            else
            {
                using var stream=new MemoryStream();
                using var w=new BinaryWriter(stream);
                w.Write(s.Vehicle.persistentID.Id);w.Write(q.Net);w.Write(q.Token);
                w.Write((byte)q.Choices.Count);
                foreach(var c in q.Choices)
                {
                    w.Write(c.Id);w.Write(c.Price);w.Write(c.Distance);w.Write(c.Seats);w.Write(c.Name);w.Write(c.Field);
                }
                SquadNet.SendAuthenticated(p.Owner,Report,stream.ToArray());
            }
            // Smaller aircraft can use a tighter pad. Preserve the refusal
            // reason even when another model is available for purchase.
            if(reason==NoPickup)return "Pickup blocked   /   Other aircraft in Q > Medical";
            if(reason==NoBase)return "Return pad blocked   /   More in Q > Medical";
            return "No free helicopter   /   Buy in Q > Medical";
        }
        internal static void ReceiveOffer(byte[] data)
        {
            if(data.Length<33||data.Length>6144||!VcsTactical.Team(data,out var s)||s!=VcsLink.Local||
               data[12]==0||data[12]>OfferLimit||VcsLink.Assignment(s)!=BitConverter.ToUInt32(data,8))return;
            var q=new Options{Team=s,Side=s.Vehicle.NetworkHQ,Token=VcsLink.Assignment(s),Net=s.Vehicle.NetId,
                Until=Time.unscaledTime+QuoteLife};
            try
            {
                using var stream=new MemoryStream(data);
                using var r=new BinaryReader(stream);
                stream.Position=13;
                for(int i=0;i<data[12];i++)
                {
                    var c=new MedicalOffer{Id=r.ReadUInt32(),Price=r.ReadSingle(),Distance=r.ReadSingle(),
                        Seats=r.ReadInt32(),Name=r.ReadString(),Field=r.ReadString()};
                    if(c.Id==0||!(c.Price>0&&c.Price<1e6f)||!(c.Distance>=0&&c.Distance<=MaximumRange)||
                       c.Seats<1||c.Seats>256||c.Name.Length>32||c.Field.Length>32)return;
                    q.Choices.Add(c);
                }
                if(stream.Position==stream.Length)local=q;
            }
            catch(IOException){}
            catch(FormatException){}
        }
        internal static MedicalOffer SelectedOffer(Squad s,out int index,out int count)
        {
            index=count=0;
            if(local==null||!local.Valid(s)||CanCancel(s))return null;
            index=local.Selected;count=local.Choices.Count;
            return local.Choices[index];
        }
        internal static void NextOffer(Squad s)
        {
            if(SelectedOffer(s,out int index,out int count)!=null)local.Selected=(index+1)%count;
        }
        internal static bool ConsumeOffer(Squad s,uint id)
        {
            if(id==0||SelectedOffer(s,out _,out _)?.Id!=id)return false;
            local=null;return true;
        }
        internal static void DismissOffer()=>local=null;

        internal static string Purchase(Player p,Squad s,uint id,out bool ok)
        {
            ok=false;
            if(!s||!s.Server||!p||!VcsLink.Controls(p,s)||!quotes.TryGetValue(p,out var q)||
               !q.Valid(s)||!Online(p,q.Side))return "MEDEVAC quote expired. Request a new pickup.";
            MedicalOffer offer=null;
            foreach(var c in q.Choices)if(c.Id==id){offer=c;break;}
            if(offer==null)return "MEDEVAC offer no longer available";
            // Consume before performing any operation that can spawn or debit.
            // Duplicate packets cannot buy a second aircraft.
            Revoke(p);
            int patients=VcsMedical.CountForEvac(s);
            if(patients==0)return "No serious casualties remain";
            if(!Available(s)||Assigned(s)||VcsTransport.Assigned(s)||Time.timeScale<=0)
                return "Squad unavailable for MEDEVAC";
            foreach(var flight in flights.Values)
                if(flight.Requester==p||flight.Squad==s)return "Medical flight already assigned";
            if(byTeam.TryGetValue(s,out var prior))
            {
                if(Active(prior))return "Medical flight already assigned";
                byTeam.Remove(s);
            }
            var t=new Flight{Requester=p,Side=p.HQ,Owner=s.CommandOwner,Squad=s,Count=patients,Starting=offer};
            try
            {
                string issue=VcsTransport.SpawnMedical(p,s,offer,patients,MaximumRange,out var a);
                if(issue!=null)return issue;
                t.Aircraft=a;t.StartupNet=a.NetId;
                var at=s.transform.position;
                if(t.StartupNet==0)return "MEDEVAC   /   Aircraft unavailable. No charge.";
                if(!FindSite(a,at,19f,34f,out t.Pickup))return NoPickup+". No charge.";
                if(!ChooseHome(a,at,offer.Origin.Airbase,t.Pickup,out t.Base,out t.Home))
                    return "MEDEVAC   /   No friendly receiving pad. No charge.";
                t.Phase=Stage.Inbound;t.Deadline=Time.time+52f;t.NextCheck=Time.time+.45f;
                flights.Add(a,t);SetOffer(s,false,t.Pickup,starting:true);
                HoldForPickup(t);
                p.AddAllocation(-offer.Price);
                ok=true;
                return "MEDEVAC   /   "+offer.Name+" starting";
            }
            catch(Exception e)
            {
                Plugin.Log.LogWarning("MEDEVAC dispatch failed: "+e.Message);
                return "MEDEVAC   /   Dispatch failed. No charge.";
            }
            finally
            {
                if(!ok&&t.Aircraft)
                {
                    flights.Remove(t.Aircraft);byTeam.Remove(s);
                    SetOffer(s,false);ReleaseStart(t);ResumeFieldTeam(t);
                }
            }
        }

        static void StartMedical(Flight t)
        {
            if(Time.time<t.NextCheck)return;
            t.NextCheck=Time.time+.5f;
            var a=t.Aircraft;var s=t.Squad;
            if(!a||!a.IsServer||a.disabled||a.NetId!=t.StartupNet||a.NetworkHQ!=t.Side||a.Player||
               !Receiving(t.Starting.Origin.Airbase,t.Side)||!VcsLink.Controls(t.Requester,s))
            {End(t,false,false,"Dispatch interrupted");return;}
            int count=VcsMedical.CountForEvac(s);
            if(count>t.Starting.Seats){End(t,false,false,"More seats needed");return;}
            if(!ReadyFor(a,s,count,t))return;
            if(!GroundFootprint(a,t.Pickup.ToLocalPosition())||OccupiedPad(a,t.Pickup.ToLocalPosition()))
            {End(t,false,false,"Pickup obstructed");return;}
            string issue=VcsAirPolicy.DispatchPassenger(a,t.Pickup.ToLocalPosition(),out bool accepted);
            if(!accepted||!VcsAirPolicy.Trip(a,out t.Plan,out _,out _))
            {
                string reason=accepted||string.IsNullOrEmpty(issue)?"Dispatch failed":issue;
                // Leave room for the refund confirmation in the 64-byte
                // radio message, even when the native reply is verbose.
                End(t,false,false,reason.Length<=34?reason:"Unable to depart");return;
            }
            t.Count=count;t.Starting=null;t.NextCheck=0;SetOffer(s,false,t.Pickup);
            t.Deadline=Time.time+Mathf.Clamp(135f+Vector3.Distance(s.transform.position,a.transform.position)/34f,
                155f,TacticalRules.MaxEvacPause);
            VcsSquadTactics.Report(s,"MEDEVAC   /   "+count+" wounded   /   Inbound");
        }
        static void ReleaseStart(Flight t)
        {
            // Never remove an occupied airframe or a different incarnation.
            var a=t.Aircraft;
            if(!a||!a.IsServer||!Spawner.i||a.disabled||a.NetId!=t.StartupNet||a.NetworkHQ!=t.Side||
               a.Player||VcsTransport.Assigned(a)||Transport.SeatsUsed(a)>0||Transport.Fresh(a).Length>0||
               VcsAirPolicy.Trip(a,out _,out _,out _))return;
            Spawner.i.ServerObjectManager.Destroy(a.gameObject);
        }
        static string RollbackStart(Flight t)
        {
            float cost=t.Starting.Price;t.Starting=null;
            bool refund=t.Requester&&t.Requester.IsServer&&t.Requester.HQ==t.Side;
            if(refund)t.Requester.AddAllocation(cost);
            ReleaseStart(t);
            return refund?"   /   Refunded":"";
        }
    }

    internal static partial class VcsCommand
    {
        static void MedicalFlight()
        {
            if(VcsMedicalEvac.CanCancel(team))
            {
                Task("Cancel MEDEVAC",TacticalTask.Evacuate,"Recall this helicopter before boarding. Only a pending start is refundable.");
                return;
            }
            var offer=VcsMedicalEvac.SelectedOffer(team,out int i,out int n);
            Add(offer==null?"Request MEDEVAC":"Retry free pickup","","Request a free pickup for casualties. If unavailable, choose a paid helicopter.",
                ()=>VcsTactical.FromMenu(team,TacticalTask.Evacuate),keep:true);
            if(offer==null)return;
            string label=offer.Name.Length<=21?offer.Name:offer.Name.Substring(0,char.IsHighSurrogate(offer.Name[19])?19:20)+"…";
            string detail=offer.Name+" from "+offer.Field+"   /   "+(offer.Distance*.001f).ToString("0.0")+" km   /   "+offer.Seats+" seats";
            if(n>1)Add("Next helicopter",(i+1)+" / "+n,detail+". Cycle available aircraft.",()=>VcsMedicalEvac.NextOffer(team),keep:true);
            bool funds=user&&user.Allocation>=offer.Price;
            Add("Buy "+label,"$"+offer.Price.ToString("0.###")+"m",detail+(funds?". Fee applies once dispatched.":". Insufficient personal funds."),
                funds?()=>VcsTactical.BuyEvac(team,offer.Id):null);
        }
    }
}
