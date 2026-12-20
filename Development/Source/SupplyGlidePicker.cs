using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class SupplyGlidePicker
    {
        private static Aircraft aircraft;
        private static byte station;
        private static uint waiting;
        private static bool contactRequest;
        private static float responseDeadline;
        internal static bool Active=>!contactRequest&&DynamicMap.mapMaximized&&aircraft!=null&&!aircraft.disabled;

        internal static void Open(Aircraft carrier,byte number,string reason=null)
        {
            if (waiting!=0) return;
            var map=DynamicMap.i;
            if(map==null||!DynamicMap.AllowedToOpen)
            {
                TransportUI.Notice(reason??"The tactical map is unavailable.");
                return;
            }
            if(carrier==null||carrier.disabled||carrier.IsLanded())
            {
                TransportUI.Notice("Climb clear before releasing the Grasshopper.");
                return;
            }
            aircraft=carrier;
            station=number;
            contactRequest=false;
            map.onMapMinimized-=Cancel;
            map.onMapMinimized+=Cancel;
            map.Maximize();
            TransportUI.Notice(reason==null?"Grasshopper: left-click clear land to release. Right-click to cancel.":
                reason+" Left-click an alternate LZ or right-click to cancel.");
        }

        internal static bool Select(GlobalPosition point)
        {
            if(!Active)return false;
            if(waiting!=0)return true;
            waiting=MapOrderReceipt.NextId();
            responseDeadline=Time.unscaledTime+5f;
            MapOrderReceipt.Send(MapOrderReceipt.SupplyRelease(waiting,aircraft.persistentID.Id,station,point));
            return true;
        }

        internal static void ReleaseAtContact(Aircraft carrier,byte number,GlobalPosition point)
        {
            if(carrier==null||carrier.disabled||carrier.IsLanded())
            {
                TransportUI.Notice("Climb clear before releasing the Grasshopper.");
                return;
            }
            if(waiting!=0)return;
            aircraft=carrier;
            station=number;
            contactRequest=true;
            waiting=MapOrderReceipt.NextId();
            responseDeadline=Time.unscaledTime+5f;
            MapOrderReceipt.Send(MapOrderReceipt.SupplyRelease(waiting,carrier.persistentID.Id,number,point,true));
        }

        internal static void Accept(MapOrderReceipt.Result result)
        {
            if(waiting==0||waiting!=result.Id)return;
            waiting=0;
            if(contactRequest)
            {
                var carrier=aircraft;
                var number=station;
                Cancel();
                if (!MenuFlightSafety.Local(carrier) || carrier.disabled) return;
                // Only a confirmed rejection can open the fallback. A lost receipt may have queued the drop.
                if (result.Accepted==0 && result.Text==SupplyGlideDelivery.NoReachableContact && CanRetry(carrier,number))
                    Open(carrier,number,result.Text);
                else TransportUI.Notice(result.Text);
                return;
            }
            TransportUI.Notice(result.Text);
            if(result.Accepted>0)
            {
                Cancel();
                DynamicMap.i?.Minimize();
            }
        }

        internal static void Cancel()
        {
            aircraft=null;
            waiting=0;
            contactRequest=false;
            if(DynamicMap.i!=null)DynamicMap.i.onMapMinimized-=Cancel;
        }

        internal static void Tick()
        {
            if (aircraft==null || aircraft.disabled || !MissionManager.IsRunning || !MenuFlightSafety.Local(aircraft))
            {
                if (waiting!=0 || !ReferenceEquals(aircraft,null)) Cancel();
                return;
            }
            if (waiting==0 || Time.unscaledTime<responseDeadline) return;
            if (contactRequest) Cancel();
            else waiting=0;
            TransportUI.Notice("No Grasshopper release confirmation. Check the cargo before retrying.");
        }

        private static bool CanRetry(Aircraft carrier,byte number)
        {
            if (carrier.IsLanded()) return false;
            var selected=F.Get<WeaponStation>(carrier.weaponManager,"currentWeaponStation");
            return selected!=null && selected.Number==number && SupplyGlideStore.IsStore(selected.WeaponInfo) &&
                selected.Weapons.Exists(w=>w is SupplyGlideStore&&w.GetAmmoTotal()>0&&w.IsAttached());
        }

        internal static bool Spectate(Unit unit)
        {
            if(!DynamicMap.mapMaximized||!SupplyGlideMunition.Is(unit)||unit.disabled||
                !GameManager.GetLocalPlayer<Player>(out var player)||player?.HQ!=unit.HQ.Value||
                CameraStateManager.i==null)return false;
            DynamicMap.i.Minimize();
            CameraStateManager.i.SetFollowingUnit(unit);
            return true;
        }
    }
}
