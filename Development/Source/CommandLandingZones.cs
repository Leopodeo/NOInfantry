using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Local reusable map presets. Only selecting/applying a validated point
    // changes the host aircraft plan; released flights keep their own copy.
    internal static class CommandLandingZones
    {
        internal sealed class Zone{internal int Id;internal bool Native;internal readonly HashSet<uint> Flights=new HashSet<uint>();internal GlobalPosition Point;internal string Name=>"LZ "+Id;}
        private sealed class Book{internal readonly List<Zone> Zones=new List<Zone>();internal int Next=1,Active;internal uint LastAircraft;internal readonly HashSet<uint> Flights=new HashSet<uint>();}
        private static readonly Dictionary<FactionHQ,Book> books=new Dictionary<FactionHQ,Book>();
        private static readonly Zone[] empty=new Zone[0];
        private static Book Current(bool create=false)
        {
            Player player;if(!GameManager.GetLocalPlayer<Player>(out player)||player?.HQ==null)return null;
            Book book;if(!books.TryGetValue(player.HQ,out book)&&create)books[player.HQ]=book=new Book();return book;
        }
        internal static void Reset(){books.Clear();nextPoll=0;}
        internal static bool HasZones=>Current()?.Zones.Count>0;
        internal static IEnumerable<Zone> All{get{var book=Current();return book==null?(IEnumerable<Zone>)empty:book.Zones;}}
        internal static Zone Active{get{var book=Current();return book?.Zones.Find(z=>z.Id==book.Active);}}
        internal static bool SamePoint(GlobalPosition a,GlobalPosition b)=>(a-b).sqrMagnitude<25f;
        internal static bool Contains(GlobalPosition point){foreach(var z in All)if(SamePoint(z.Point,point))return true;return false;}
        internal static string NameFor(GlobalPosition point){foreach(var z in All)if(SamePoint(z.Point,point))return z.Name;return "CUSTOM LZ";}
        internal static string Add(GlobalPosition point)=>Save(point,false);
        internal static string MarkNative(GlobalPosition point)=>Save(point,true);
        private static string Save(GlobalPosition point,bool native)
        {
            var book=Current(true);if(book==null)return "Choose a faction before marking landing zones.";
            GlobalPosition supported;if(!ParachutePlan.LandingZone(point,out supported))return "Choose clear, walkable land for an LZ.";
            // Validate before replacing: an invalid click must retain the old plan.
            // F7's reusable presets are separate from the single native-map mark.
            if(book.Zones.Count(z=>!native||!z.Native)>=16)return "16 saved LZs: remove an unused active LZ in Advanced first.";
            if(native)book.Zones.RemoveAll(z=>z.Native);
            var zone=new Zone{Id=book.Next++,Point=supported,Native=native};book.Zones.Add(zone);Select(zone.Id);
            if(native)return zone.Name+" ACTIVE. Previous native-map mark replaced. Press the LZ shortcut over its marker to delete it.";
            return zone.Name+" saved and ACTIVE. Select squads afterward, then airdrop. Click another LZ marker to change destination.";
        }
        internal static void Select(int id)
        {
            var book=Current();var zone=book?.Zones.Find(z=>z.Id==id);if(zone==null)return;
            book.Active=id;book.LastAircraft=0;book.Flights.Clear();EnsureAircraft();SquadCommandUI.InvalidateMap();
            TransportUI.Notice(zone.Name+" ACTIVE for the next airborne release; already falling troops keep their destination.");
        }
        internal static void EnsureAircraft()
        {
            var book=Current();var zone=Active;if(book==null||zone==null)return;
            Aircraft a;if(!GameManager.GetLocalAircraft(out a)||a==null||a.disabled||!a.persistentID.IsValid||!Transport.Supported(a.definition)||book.LastAircraft==a.persistentID.Id)return;
            if(ParachutePlan.Request(a,zone.Native?(byte)2:ParachutePlan.MarkLandingZone,true,zone.Point))book.LastAircraft=a.persistentID.Id;
        }
        internal static void ForRelease(Aircraft a)
        {
            var zone=Active;if(zone==null||a==null)return;
            var plan=ParachutePlan.For(a);
            bool same=plan.HasLZ&&Vector3.Distance(plan.LZ.ToLocalPosition(),zone.Point.ToLocalPosition())<1f;
            // An explicit HAHO override after LZ selection remains valid.
            ParachutePlan.Request(a,same?plan.Mode:zone.Native?(byte)2:ParachutePlan.MarkLandingZone,true,zone.Point);
        }
        private static float nextPoll;
        internal static void Tick()
        {
            if(Time.unscaledTime<nextPoll)return;nextPoll=Time.unscaledTime+.35f;
            var book=Current();if(book==null||book.Zones.Count==0)return;
            Player player;if(!GameManager.GetLocalPlayer<Player>(out player)||player?.HQ==null)return;
            if(book.LastAircraft==0)EnsureAircraft();
            bool changed=false;
            foreach(var zone in book.Zones.ToArray())
            {
                foreach(var squad in Squad.Live)
                    if(squad!=null&&squad.Vehicle!=null&&squad.Vehicle.HQ.Value==player.HQ&&!squad.Vehicle.disabled&&squad.Mode==SquadMode.Paradropping&&squad.Flight!=null&&squad.Flight.HasLZ&&
                       Vector3.Distance(squad.Flight.LZ.ToLocalPosition(),zone.Point.ToLocalPosition())<1f)
                        zone.Flights.Add(squad.Vehicle.persistentID.Id);
                if(zone.Flights.Count==0)continue; // untouched future plans stay visible
                bool airborne=false;
                foreach(var id in zone.Flights)
                {
                    var squad=Squad.Live.FirstOrDefault(s=>s!=null&&s.Vehicle!=null&&s.Vehicle.persistentID.Id==id);
                    if(squad==null||squad.Vehicle.disabled||squad.Mode!=SquadMode.Paradropping||squad.Flight==null)continue;
                    if(squad.Flight.Members!=null&&squad.Flight.Members.Any(m=>m!=null&&m.Phase!=FlightPhase.Landing&&m.Phase!=FlightPhase.Assembling&&m.Phase!=FlightPhase.Ready&&m.Phase!=FlightPhase.Dead))
                    {airborne=true;break;}
                }
                if(airborne)continue;
                book.Zones.Remove(zone);changed=true;
                if(book.Active==zone.Id){book.Active=0;book.LastAircraft=0;}
                foreach(var id in zone.Flights)
                {var squad=Squad.Live.FirstOrDefault(s=>s!=null&&s.Vehicle!=null&&s.Vehicle.persistentID.Id==id);if(squad!=null)TeamLandingZones.Complete(squad);}
                Aircraft a;if(GameManager.GetLocalAircraft(out a)&&a!=null)
                {var plan=ParachutePlan.For(a);if(plan.HasLZ&&Vector3.Distance(plan.LZ.ToLocalPosition(),zone.Point.ToLocalPosition())<1f)ParachutePlan.Request(a,plan.Mode,false,default(GlobalPosition));}
            }
            if(changed)SquadCommandUI.InvalidateMap();
        }
        internal static void RemoveActive()
        {
            var zone=Active;if(zone!=null)Remove(zone.Id);
        }
        internal static void Remove(int id)
        {
            var book=Current();var zone=book?.Zones.Find(z=>z.Id==id);if(zone==null)return;
            book.Zones.Remove(zone);
            if(book.Active==id){book.Active=0;book.LastAircraft=0;}
            Aircraft a;if(GameManager.GetLocalAircraft(out a)&&a!=null)
            {
                var plan=ParachutePlan.For(a);
                if(plan.HasLZ&&Vector3.Distance(plan.LZ.ToLocalPosition(),zone.Point.ToLocalPosition())<1f)
                    ParachutePlan.Request(a,plan.Mode,false,default(GlobalPosition));
            }
            SquadCommandUI.InvalidateMap();
        }
    }
}



