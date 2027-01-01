using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Bays=NOInfantry.Squads.CargoBayOccupancy.Bays;
using Seats=NOInfantry.Squads.Transport;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        static readonly string[] sectionNames={"Auto","Front","Rear"};
        static byte bench;
        static int wholeBay=-1,noseBay=-1,rampBay=-1;
        static bool splitSeating;

        // A whole hold and two half holds can all point at the same UnitCargo
        // mount. The physical anchor belongs to the station, not the mount.
        static void NativeCompartments(AircraftDefinition def)
        {
            bench=0;wholeBay=noseBay=rampBay=-1;splitSeating=false;
            var a=def.unitPrefab.GetComponent<Aircraft>();
            var sets=a.weaponManager.hardpointSets;
            for(int i=0;i<sets.Length;i++)
            {
                var set=sets[i];
                if(set?.weaponOptions==null||set.hardpoints==null||set.hardpoints.Count==0||CargoConfiguration.Extra(set))continue;
                bool physical=false;
                foreach(var option in set.weaponOptions)
                    if(option&&(option.Cargo||option.Troops)&&CargoBayOccupancy.Native(set,option)){physical=true;break;}
                if(!physical)continue;
                switch(CargoBayOccupancy.Bay(set))
                {
                    case Bays.Front|Bays.Rear:wholeBay=i;break;
                    case Bays.Front:noseBay=i;break;
                    case Bays.Rear:rampBay=i;break;
                }
            }
            splitSeating=supportsTroops&&noseBay>=0&&rampBay>=0&&SupportsSections(a)&&Cabin.TryLayout(a,out _);
        }
        static bool SupportsSections(Aircraft a)=>a&&a.definition&&!HelicopterTransport.Super(a.definition)&&
            (Seats.IsIbis(a.definition)||a.definition.jsonKey=="QuadVTOL1");
        static int Spaces(Item e)=>Catalog.Specs[e.Index].Members.Length*Motorbikes.Stride(Catalog.Specs[e.Index]);
        static bool LegalSection(Item e)
        {
            if(e.Section==0)return true;
            if(!e.Air||e.Section>2||!e.Type||!e.Type.unitPrefab||Motorbikes.Is(Catalog.Specs[e.Index]))return false;
            var a=e.Type.unitPrefab.GetComponent<Aircraft>();
            if(!SupportsSections(a)||!Cabin.TryLayout(a,out _))return false;
            bool fore=false,aft=false;
            foreach(var set in a.weaponManager.hardpointSets)
            {
                if(set?.hardpoints==null||set.hardpoints.Count==0||CargoConfiguration.Extra(set))continue;
                var side=CargoBayOccupancy.Bay(set);
                fore|=side==Bays.Front;aft|=side==Bays.Rear;
            }
            return fore&&aft&&ReserveBlock(e,null,0,0)>=0;
        }
        // Keep each squad contiguous because the native replicated manifest
        // encodes one start seat. Standing seats can run in the opposite order
        // to the benches, so inspect the cabin mesh layout instead of halving N.
        static int ReserveBlock(Item entry,List<Item> items,int count,int flight)
        {
            int need=Spaces(entry);
            Cabin.Layout layout=null;float divider=0;
            if(entry.Section!=0)
            {
                var a=entry.Type.unitPrefab.GetComponent<Aircraft>();
                if(!SupportsSections(a)||!Cabin.TryLayout(a,out layout))return -1;
                divider=CargoBayOccupancy.Boundary(a);
            }
            int run=0;
            for(int seat=0;seat<entry.Seats;seat++)
            {
                if(layout!=null)
                {
                    if(seat>=layout.PackedSeats)return -1;
                    float z=layout.Seat(seat).z-divider;
                    if(entry.Section==1?z<=.15f:z>=-.15f){run=0;continue;}
                }
                bool free=true;
                for(int i=0;i<count;i++)
                {
                    var other=items[i];
                    if(!other.Air||other.Flight!=flight||seat<other.Block)continue;
                    if(seat<other.Block+Spaces(other)){free=false;break;}
                }
                run=free?run+1:0;
                if(run==need)return seat+1-need;
            }
            return -1;
        }
        static int QuantityAt(int slot)
        {
            int n=0;
            foreach(var line in bayManifest)if(line.Slot==slot)n+=line.Quantity;
            return n;
        }
        static bool BayBlocked(int slot)
        {
            if(slot<0)return false;
            if(slot==wholeBay)return QuantityAt(noseBay)>0||QuantityAt(rampBay)>0;
            return (slot==noseBay||slot==rampBay)&&QuantityAt(wholeBay)>0;
        }
        static void ChooseCompartment(int slot)
        {
            int index=baySlots.IndexOf(slot);
            if(index<0)return;
            baySlot=index;bayOffset=0;status=null;
        }
        static void ChooseBench(byte section)
        {
            if(!splitSeating||section>2)return;
            bench=section;bayOffset=0;status=null;
            for(int i=0;i<bayTeams.Count;i++)
            {
                var entry=bayTeams[i];entry.Section=bench;bayTeams[i]=entry;
            }
        }
        static string StationTitle(int slot)
        {
            string name=slot==wholeBay?"Full":slot==noseBay?"Front":"Rear";
            int n=QuantityAt(slot);
            return name+(n==0?"":" · "+n);
        }
    }

    internal static partial class VcsTransport
    {
        // This only runs during the existing authoritative AI boarding call.
        // Leave the native free-seat allocator untouched for every other flight,
        // including later pickups by the exact same aircraft.
        static int CheckedBlock(Aircraft a,Squad s,int seat)
        {
            int end=seat+s.AliveCount*Motorbikes.Stride(s.Spec);
            if(seat<0||end>LiftSeats(a.definition)||CargoBayOccupancy.ForLoadout(a)!=Bays.None||
               Transport.Fresh(a).Length>0||CSAR.Count(a)>0)return -1;
            foreach(var other in Squad.Live)
            {
                if(!other||s==other||!other.Vehicle||other.Vehicle.disabled||other.AliveCount<=0||
                   other.CarrierId!=a.persistentID.Id)continue;
                if(other.SeatOffset<end&&seat<other.SeatOffset+other.AliveCount*Motorbikes.Stride(other.Spec))return -1;
            }
            return Motorbikes.Is(s.Spec)&&!Motorbikes.Fits(a,seat,s.AliveCount)?-1:seat;
        }
        [HarmonyPatch(typeof(Transport),nameof(Transport.FindFreeSeats))]
        static class LiftSeatAssignment
        {
            static void Postfix(Aircraft __0,Squad __2,ref int __result)
            {
                if(__result<0||!__2||startingLifts.Count==0)return;
                foreach(var f in startingLifts)
                {
                    if(f.Blocks==null||f.Airframe!=__0||f.Admitting!=__2)continue;
                    int i=f.Teams.IndexOf(__2);
                    if(i>=0)__result=CheckedBlock(__0,__2,f.Blocks[i]);
                    return;
                }
            }
        }
    }
}
