using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class MercatorFieldCargoChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath,"mercator.txt");

        private static void Check(bool condition,string message)
        {
            if(!condition)throw new InvalidOperationException(message);
        }

        internal static async UniTask Run(Aircraft aircraft,FactionHQ faction,Loadout occupiedMainBay)
        {
            File.WriteAllText(Report,"Mercator internal emplacement rollout\n");
            var native=CargoBayOccupancy.NativeLoadout(aircraft,aircraft.loadout);
            var team=Transport.Fresh(aircraft).Single();
            var counts=new[]{1,0,0,1};
            const int internalMask=9;
            int seats=Transport.SeatsUsed(aircraft);
            Check(seats>0,"The mixed load is missing infantry.");
            Check(native==CargoBayOccupancy.Bays.None,"Underfloor cargo reserved the main hold.");
            Check(!FieldCargoFit.Plan(aircraft,CargoBayOccupancy.NativeLoadout(aircraft,occupiedMainBay),
                0,counts,internalMask,out _,out _,out _),"Occupied main hold accepted internal emplacements.");
            for(int kind=0;kind<4;kind++)
            {
                var one=new int[4];
                one[kind]=1;
                Check(FieldCargoFit.Plan(aircraft,native,seats,one,1<<kind,out _,out _,out var blocked),
                    FieldVariants.Names[kind]+": "+blocked);
            }
            Check(FieldCargoFit.Plan(aircraft,native,seats,counts,internalMask,out var slots,out _,out var reason),reason);
            int capacity=FieldCargoFit.PassengerCapacity(aircraft,native,slots);
            Check(capacity>=seats&&capacity<CargoConfiguration.Limit(aircraft),"Internal guns did not reserve passenger space.");
            Check(!FieldCargoFit.Plan(aircraft,native,capacity+1,counts,internalMask,out _,out _,out _),
                "Overloaded mixed cabin was accepted.");

            var placement=aircraft.gameObject.AddComponent<FieldDeparturePlacement>();
            placement.Aircraft=aircraft;
            placement.HQ=faction;
            placement.Counts=counts;
            placement.InternalMask=internalMask;
            await UniTask.Delay(900);
            var guns=FieldCabin.Guns(aircraft).ToArray();
            Check(guns.Length==2&&guns[0].Kind==0&&guns[1].Kind==3,"Departure did not secure both guns.");
            var passengers=FieldCabin.Passengers(aircraft);
            var forward=slots.Max(slot=>slot.Z+FieldCargoFit.Shape(slot.Kind).Front);
            Check(Enumerable.Range(0,passengers.Count).All(i=>passengers.Seat(i).z>forward+.5f),
                "Passenger seat overlaps a gun.");
            Check(guns.All(gun=>gun.Vehicle.rb.isKinematic&&!gun.Vehicle.rb.detectCollisions),
                "A stowed gun could collide with the plane.");
            Check(DoorRouting.Mask(aircraft,DoorOperation.Ground)==0&&
                DoorRouting.Mask(aircraft,DoorOperation.Pickup)==0,"Mercator troops could enter the blocked ramp.");
            TransportOverhaulChecks.Landed(aircraft);
            var originalAmmo=team.ammo;
            var troopStation=F.Get<WeaponStation>(team,"weaponStation");
            F.Set(aircraft.weaponManager,"currentWeaponStation",troopStation);
            aircraft.weaponManager.Fire();
            Check(team.ammo==originalAmmo&&Transport.Fresh(aircraft).Contains(team),
                "Firing infantry cargo against a blocked ramp consumed a squad.");
            File.AppendAllText(Report,$"PASS: gun and howitzer stowed with {seats} troops and {capacity} seats available. Native main hold conflicts and blocked exits enforced.\n");

            FieldCargoWeapon.Sync(aircraft);
            var selector=aircraft.GetComponentInChildren<FieldCargoWeapon>();
            Check(selector!=null&&selector.GetAmmoLoaded()==2,"Native emplacement selector did not show both guns.");
            var station=F.Get<WeaponStation>(selector,"station");
            F.Set(aircraft.weaponManager,"currentWeaponStation",station);
            F.Set(aircraft,"radarAlt",30f);
            aircraft.weaponManager.Fire();
            Check(!FieldCabin.RampBusy(aircraft)&&selector.GetAmmoLoaded()==2,"Release in flight queued a gun.");
            await UniTask.Delay(1100);
            TransportOverhaulChecks.Landed(aircraft);
            TransportOverhaulChecks.Capture(aircraft,"mercator-gun-stowed");
            for(int i=0;i<guns.Length;i++)
            {
                F.Set(aircraft.weaponManager,"currentWeaponStation",station);
                aircraft.weaponManager.Fire();
                Check(FieldCabin.RampBusy(aircraft),"Retry from native selector did not open the ramp.");
                var gun=guns[i];
                float previous=aircraft.transform.InverseTransformPoint(gun.transform.position).z;
                float start=Time.time,next=0;
                bool moving=false;
                while(FieldCabin.Guns(aircraft).Contains(gun)&&Time.time-start<75f)
                {
                    TransportOverhaulChecks.Landed(aircraft);
                    Check(FieldCabin.RampBusy(aircraft),"The rollout was rejected: "+TransportUI.RecentNotice);
                    float position=aircraft.transform.InverseTransformPoint(gun.transform.position).z;
                    Check(Mathf.Abs(position-previous)<1.25f,"A gun jumped during rollout.");
                    moving|=position<slots[i].Z-.85f;
                    previous=position;
                    if(Time.time>=next)
                    {
                        File.AppendAllText(Report,$"{FieldVariants.Names[gun.Kind]} z={position:F2} {FieldCabin.Status(gun)}\n");
                        next=Time.time+5f;
                    }
                    await UniTask.Delay(40);
                }
                Check(moving&&!FieldCabin.Guns(aircraft).Contains(gun)&&gun.Vehicle.rb.detectCollisions,
                    "The gun did not clear the ramp and return to ground physics.");
                Check(selector.GetAmmoLoaded()==1-i,"The native cargo count did not decrease.");
            }
            Check(!FieldCabin.RampBusy(aircraft)&&!FieldCabin.BlocksTroopRamp(aircraft)&&
                DoorRouting.Mask(aircraft,DoorOperation.Ground)==1&&Transport.Fresh(aircraft).Contains(team),
                "The ramp did not reopen to the original infantry team.");
            File.AppendAllText(Report,"PASS: native selector rejected airborne release, then rolled out the 23mm gun and 155mm howitzer one at a time. Original infantry retained and troop ramp reopened.\n");
        }
    }
}
