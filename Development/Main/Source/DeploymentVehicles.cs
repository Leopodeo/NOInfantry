using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        // Vehicle-only entries keep the original team 255 on the wire. Slots
        // 0 and 1 retain their original meaning. Entries are append-only.
        // Missing definitions are skipped locally and checked again by the host.
        internal sealed class VehicleGroup
        {
            internal readonly string Name,Code,Station,Task,Guide;
            internal readonly int Price;
            internal Sprite Icon;
            internal VehicleGroup(string name,string code,string station,int cost,string task,string guide)
            {
                Name=name;Code=code;Station=station;Price=cost;Task=task;Guide=guide;
            }
        }
        internal readonly struct VehicleChoice
        {
            internal readonly VehicleGroup Group;
            internal readonly string Key,Title;
            internal VehicleChoice(VehicleGroup group,string key,string title)
            {Group=group;Key=key;Title=title;}
        }
        static readonly VehicleGroup
            tanks=new("Main battle tank","MBT","Commander",3,"Drive, aim or delegate to the crew.","Use the turret lever to hand the gun to AI."),
            tubes=new("Mobile artillery","ART","Commander",3,"Park before using fire control.","HLT supports terrain. MLRS needs a report."),
            guns=new("Air defense","AA","Commander",3,"Protect a position from aircraft.","Check the fitted gun or emitter in Stores."),
            missiles=new("Missile defense","SAM","Commander",3,"Engage reported aircraft.","Some launchers need an active radar link."),
            sensors=new("Radar","RDR","Driver",2,"Move a sensor to a useful position.","Review reported contacts in Systems."),
            logistics=new("Logistics","SVC","Driver",2,"Bring support to friendly units.","Check service range on the Mission page."),
            fighting=new("Infantry fighting vehicle","IFV","Commander",3,"Support infantry with a mounted weapon.","Select an infantry team for a mounted start."),
            carriersOnly=new("Troop carrier","APC","Crew",2,"Pick up a squad at the rear ramp.","Stop near a team and use Systems, then Pickup."),
            scouts=new("Patrol and anti-tank","LCV","Crew",2,"Screen the route ahead of a formation.","Use the seat key to cycle available stations.");
        static readonly VehicleChoice[] pool={
            new(tanks,"MBT1","Spearhead MBT"),
            new(tanks,"MBT","Type-12 MBT"),
            new(tubes,"HLT-MART","HLT Mobile Artillery"),
            new(tubes,"Truck2-MLRS","MSV MLRS"),
            new(guns,"SPAAG1","AeroSentry SPAAG"),
            new(guns,"SPAAG2","FGA-57 Anvil"),
            new(guns,"Truck2-LADS","MSV LADS"),
            new(guns,"Truck2-CRAM","MSV CRAM"),
            new(missiles,"RadarSAM1","T9K41 Boltstrike"),
            new(missiles,"Linebreaker_SAM","Linebreaker SAM"),
            new(missiles,"AFV8_SAM","AFV8 Mobile Air Defense"),
            new(missiles,"6x6_1_AA","AFV6 AA"),
            new(missiles,"Truck2-RSAM","MSV Stratolance"),
            new(sensors,"HLT-R","HLT Radar Truck"),
            new(sensors,"Truck2-R","MSV Radar"),
            new(logistics,"HLT-M","HLT Munitions Truck"),
            new(logistics,"Truck2-M","MSV Munitions"),
            new(logistics,"HLT-FT","HLT Fuel Tanker"),
            new(logistics,"Truck2-FT","MSV Fuel Tanker"),
            new(logistics,"HLT-E","HLT CEV"),
            new(fighting,"Linebreaker_IFV","Linebreaker IFV"),
            new(fighting,"AFV8_IFV","AFV8 IFV"),
            new(fighting,"6x6_1_IFV","AFV6 IFV"),
            new(carriersOnly,"Linebreaker_APC","Linebreaker APC"),
            new(carriersOnly,"AFV8_APC","AFV8 APC"),
            new(carriersOnly,"6x6_1_APC","AFV6 APC"),
            new(carriersOnly,"Truck2-MRAP","MSV MRAP"),
            new(scouts,"LCV45","LCV45 Recon Truck"),
            new(scouts,"LightTruck1_AT","LCV25 AT"),
            new(scouts,"6x6_1_AT","AFV6 AT"),
            new(scouts,"LightTruck1_AA","LCV25 AA")
        };

        static byte PoolKind(int slot)=>slot==0?(byte)4:(byte)(slot+8);
        static string PoolKey(int kind)
        {
            int slot=kind==4?0:kind>=9?kind-8:-1;
            return slot<0||slot>=pool.Length?null:pool[slot].Key;
        }
        static void ListVehicles()
        {
            VehicleGroup listed=null;
            for(int i=0;i<pool.Length;i++)
            {
                var group=pool[i].Group;
                if(group==listed||!Chassis(PoolKind(i)))continue;
                types.Add(new Item{Team=255,Seat=(byte)i});
                listed=group;
            }
        }
        static void CycleChassis(int delta)
        {
            var group=pool[seat].Group;
            for(int i=1;i<pool.Length;i++)
            {
                int slot=(seat+delta*i+pool.Length)%pool.Length;
                if(pool[slot].Group!=group||!Chassis(PoolKind(slot)))continue;
                seat=slot;status=null;return;
            }
            status="Only one chassis available";
        }
    }
}
