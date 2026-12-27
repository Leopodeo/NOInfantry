using System;
using HarmonyLib;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    [HarmonyPatch(typeof(MountedUnit),"RemoveFromHardpoint")]
    internal static class InfantryMountShutdown
    {
        private static bool Prefix(MountedUnit __instance)
        {
            var definition=__instance.definition;
            // At scene shutdown the generated prefab can be destroyed before
            // the mounted clone. Stock definitions use their native teardown.
            return !Catalog.Is(definition) || definition.unitPrefab!=null;
        }
    }

    [HarmonyPatch(typeof(MountedUnit),"Fire")]
    internal static class StandardAirdropEnvelopeGuard
    {
        private static bool Prefix(MountedUnit __instance,Unit __0)
        {
            var carrier=__0 as Aircraft;
            if(carrier!=null&&carrier.IsServer&&Catalog.Is(__instance.definition)&&!AIAircraftPolicy.AllowsRelease(carrier))
            {Plugin.Log.LogInfo("AI aircraft infantry cargo release blocked by AllowAIInfantryAircraft=false.");return false;}
            if(carrier==null||!Catalog.Is(__instance.definition))return true;
            if(!carrier.IsServer)
            {
                // A failed host preflight must not consume the pilot's local seat.
                if(carrier.HasAuthority)
                {
                    if(__instance.ammo>0&&!F.Get<bool>(__instance,"fired"))
                        SquadNet.RequestFresh(carrier,__instance,Insertion.Auto);
                    return false;
                }
                return true;
            }
            if(FieldCabin.BlocksTroopRamp(carrier))
            {
                TransportUI.NoticeFor(carrier,FieldCabin.BlockedTroopRampMessage);
                return false;
            }
            if(carrier.Player==null&&AircraftLandingZones.Assigned(carrier)&&AIAircraftPolicy.ActiveRelease!=carrier)return false;
            if(CargoBayOccupancy.MaxInfantry(carrier,CargoBayOccupancy.ForLoadout(carrier))==0){TransportUI.NoticeFor(carrier,"Cargo is blocking the troop compartment.");return false;}
            // Reject before native Fire consumes cargo. The same decision is
            // repeated by RailLaunch in case the aircraft moved in between.
            string reason;Insertion method;
            if(InfantryManifest.RailMode(carrier,__instance,out method,out reason))return true;
            NativeCargoRetry.Block(__instance,carrier,reason);
            TransportUI.NoticeFor(carrier,reason);return false;
        }
    }
    [HarmonyPatch(typeof(WeaponStation),"LaunchMount")]
    internal static class InfantryStationEnvelopeGuard
    {
        private static bool Prefix(WeaponStation __instance,Unit __0)
        {
            var a=__0 as Aircraft;if(a==null||!a.IsServer)return true;
            int i=F.Get<int>(__instance,"weaponIndex");if(i<0||i>=__instance.Weapons.Count)return true;
            var c=__instance.Weapons[i] as MountedUnit;if(c==null||!Catalog.Is(c.definition))return true;
            if(FieldCabin.BlocksTroopRamp(a))
            {
                TransportUI.NoticeFor(a,FieldCabin.BlockedTroopRampMessage);
                return false;
            }
            string reason;Insertion method;
            if(InfantryManifest.RailMode(a,c,out method,out reason))return true;
            NativeCargoRetry.Block(c,a,reason);TransportUI.NoticeFor(a,reason);return false;
        }
    }
    // Preserve native cargo Fire/RPC/accounting, replacing the vehicle push rail for infantry only.
    [HarmonyPatch(typeof(MountedUnit),"RailLaunch")]
    internal static class SafeCargoRelease
    {
        private static bool Prefix(MountedUnit __instance,Unit __0,ref UniTask __result)
        {
            if(!Catalog.Is(__instance.definition))return true;
            __result=UniTask.CompletedTask;
            var aircraft=__0 as Aircraft;
            if(aircraft==null)return false;
            if(aircraft.IsServer)
            {
                Insertion method=Insertion.Rope;string reason;
                if(!InfantryManifest.RailMode(aircraft,__instance,out method,out reason))
                {NativeCargoRetry.RecoverFailedRail(__instance,aircraft,reason);TransportUI.NoticeFor(aircraft,reason);return false;}
                bool rope=method==Insertion.Rope;
                bool air=method!=Insertion.Ground;int slot=Transport.NextDropSlot(aircraft);
                int portal=0;Vector3 pos;int seat;
                try
                {
                    seat=Transport.RailSeat(aircraft,__instance);
                    if(seat<0||__instance.definition.unitPrefab?.GetComponent<Squad>()==null)
                        throw new InvalidOperationException("Infantry station is not ready yet.");
                    if(rope)
                    {
                        string problem;FastRope.Lane lane;
                        var portals=FastRope.Portals(aircraft);if(portals.Length==0||!FastRope.TryLane(aircraft,portals[0],out lane,out problem))throw new InvalidOperationException("No safe selected rope lane.");
                        pos=lane.Foot;
                    }
                    else if(air)pos=Transport.DropPosition(aircraft,true,slot);
                    else
                    {
                        var team=__instance.definition.unitPrefab.GetComponent<Squad>();
                        pos=PassengerExit.Position(aircraft,slot,seat,
                            team.Members.Length,Motorbikes.Is(team.Spec),null,out portal);
                    }
                }
                catch(InvalidOperationException ex){NativeCargoRetry.RecoverFailedRail(__instance,aircraft,ex.Message);TransportUI.NoticeFor(aircraft,ex.Message);return false;}
                var spawned=Spawner.i.SpawnUnit(__instance.definition,pos,Quaternion.Euler(0,aircraft.transform.eulerAngles.y,0),air?aircraft.rb.velocity*.65f:Vector3.zero,aircraft,aircraft.Player);
                var squad=spawned==null?null:spawned.GetComponent<Squad>();
                if(squad==null)
                {
                    const string problem="Infantry could not spawn. Cargo retained.";
                    NativeCargoRetry.RecoverFailedRail(__instance,aircraft,problem);
                    TransportUI.NoticeFor(aircraft,problem);return false;
                }
                squad.Initialize();SquadOwnership.RecordDeployment(squad,aircraft.Player);squad.ProtectFrom(aircraft);AIAircraftPolicy.RecordDelivery(aircraft,squad);
                TeamLandingZones.Transfer(__instance,squad);
                if(ParachuteKit.Equipped(__instance))ParachuteKit.Equip(squad);
                var cabin=__instance.GetComponent<CabinPassengers>();
                if(cabin!=null)cabin.Transfer(squad);else squad.SeatOffset=seat;
                Plugin.Log.LogInfo("Safe infantry cargo release: "+aircraft.definition.unitName+", ID="+spawned.persistentID.Id+", position="+pos);
                if(rope)
                {
                    // New cargo already has a native squad identity. After
                    // visual transfer, stage it in its authored cabin seat and
                    // begin the SAME aircraft-wide rope queue as recovered cargo.
                    Cabin.Pose(squad,aircraft);
                    AirDrop.Begin(squad,aircraft,true);
                }
                else if(air){if(AirDrop.Eligible(squad))AirDrop.Begin(squad,aircraft);else squad.SetMode(SquadMode.Airborne,0,0);}
                else
                {
                    squad.SafeDropPosition=pos.ToGlobalPosition();
                    squad.SafeDropUntil=Time.time+1f;
                    squad.ActivateGroundController();
                    Dismount.Begin(squad,aircraft,portal);
                }
                CargoReceipt.Commit(aircraft,__instance);
            }
            Retire(aircraft,__instance);return false;
        }
        internal static void Retire(Aircraft aircraft,MountedUnit __instance)
        {
            AccessTools.Method(typeof(MountedUnit),"RemoveFromHardpoint").Invoke(__instance,null);
            var part=F.Get<UnitPart>(__instance,"attachedPart");
            if(part!=null)foreach(var binding in new[]{new[]{"onApplyDamage","MountedCargo_OnPartDamage"},new[]{"OnDetach","MountedCargo_OnPartDetached"}})
            {
                var field=AccessTools.Field(typeof(UnitPart),binding[0]);var current=field?.GetValue(part) as Delegate;
                if(current!=null)field.SetValue(part,Delegate.Remove(current,Delegate.CreateDelegate(current.GetType(),__instance,AccessTools.Method(typeof(MountedUnit),binding[1]))));
            }
            __instance.gameObject.SetActive(false);CargoSelectionRefresh.Request(aircraft);
        }
    }
}
