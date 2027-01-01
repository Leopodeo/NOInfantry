using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class SquadCommands
    {
        internal const string Unavailable="That squad is unavailable or belongs to another player.";
        internal static string Execute(Player player,uint id,byte action,uint targetId)
        {
            var s=Squad.Live.FirstOrDefault(x=>x!=null&&x.Vehicle.persistentID.Id==id);
            if(player==null||s==null||!s.Server||s.Vehicle.disabled||!SquadOwnership.CanCommand(s,player))return Unavailable;
            if(action==15||action==16)
            {
                // Rules of engagement belong to the squad. A change of operator,
                // mobility state, transport or orders never acts as Weapons Free.
                bool hold=action==15;
                if(hold||s.HoldFire)
                {
                    s.HoldFire=hold;
                    CombatSafety.ReleaseTriggers(s);
                    if(hold&&s.DroneTeam)s.DroneTeam.CancelPreparation();
                    CombatIdleBudget.WakeNow(s);
                    SquadNet.Dirty=true;
                }
                return s.Spec.Name+(s.HoldFire?": HOLD FIRE.":": weapons free.");
            }
            if(action==9){if(!SFRescue.Capable(s))return "Select a SAR or Special Forces team for rescue mode.";SFRescue.RecordController(s,player);SFRescue.Set(s,targetId==1?true:targetId==2?false:!s.AutoRescue);return s.Spec.Name+(s.AutoRescue?": active pilot rescue.":": normal troop behaviour.");}
            if(action==18||action==19)return SFRescue.SetFieldMode(s,action==18,player);
            if(action==0||action==1){if(action==1){if(s.ChargeOrder!=null)NavigationPolicy.Hold(s);MortarOrders.Clear(s);}if(action==0)NavigationPolicy.Hold(s);else NavigationPolicy.SetSquad(s,true);return s.Spec.Name+(action==1?": follow objectives.":": stopped; new map orders remain available.");}
            if(action==6||action==7){s.MortarAutomatic=action==7;if(s.MortarAutomatic)MortarOrders.Clear(s);CombatSafety.ReleaseTriggers(s);CombatIdleBudget.WakeNow(s);SquadNet.Dirty=true;return s.Spec.Name+(s.MortarAutomatic?": automatic mortar fire.":": manual mortar fire missions.");}
            if(action==8){Unit target;new PersistentID{Id=targetId}.TryGetUnit(out target);return MortarOrders.Designate(s,target);}
            if(action==10){Unit target;new PersistentID{Id=targetId}.TryGetUnit(out target);return Demolition.Designate(s,target);}
            if(action>=3&&action<=5||action==20)
            {
                var a=player.Aircraft;
                if(!SquadNet.Controls(player,a)||s.Mode!=SquadMode.Carried||s.CarrierId!=a.persistentID.Id)return "The selected squad must be aboard your transport.";
                Insertion mode=action==20?Insertion.Auto:(Insertion)(action-3);string reason;
                if(mode==Insertion.Auto&&!AutomaticInsertion.Choose(a,s,out mode,out reason))return reason;
                MenuFlightSafety.ArmFor(a);
                try{if(mode==Insertion.Rope)s.BeginFastRope(a);else s.Deploy(a,mode==Insertion.Parachute,Transport.NextDropSlot(a));CargoSelectionRefresh.Request(a);return s.Spec.Name+": insertion started.";}
                catch(InvalidOperationException ex){return ex.Message;}
            }
            return "Unknown squad command.";
        }
    }
}
