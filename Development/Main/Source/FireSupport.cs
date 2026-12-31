using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;
namespace NOInfantry.Squads
{
    internal static partial class VcsTools
    {
        internal static void RequestSupport(Squad s)
        {
            var cam=VcsView.Camera;
            if(!cam)return;
            if(!VcsDatalink.Hover(out var target,out var point))
            {
                bool surface=Physics.Raycast(cam.transform.position,cam.transform.forward,out var hit,30000,
                    ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
                if(surface)
                {
                    point=hit.point.ToGlobalPosition();
                    target=WalkSurface.Owner(hit.collider);
                    if(target is Scenery||target==s.Vehicle)target=null;
                }
                if(!target&&VcsDatalink.TryFocus(out var focused,out var location,out _))
                {target=focused;point=location;}
                if(!target&&!surface){Vcs.Notify("Aim at a reported ground contact or terrain");return;}
            }
            if(VcsGrenades.Blocked(cam.transform.position,point.ToLocalPosition()))
            {Vcs.Notify("Smoke obscures the sight line");return;}
            if(target&&!IndirectFire.IsTarget(s.Vehicle.NetworkHQ,target))
            {Vcs.Notify("Fire withheld   /   Select a hostile ground contact");VcsAudio.Cue(3);return;}
            Send(s,Kind.Support,target?target.persistentID.Id:0,point);
        }

        static Result CallSupport(Player player,Squad caller,Vector3 eye,Vector3 sight,uint id,GlobalPosition point,Result r)
        {
            r.Text="No valid strike point";
            Unit target=null;
            if(id!=0)
            {
                if(!new PersistentID{Id=id}.TryGetUnit(out target)||!IndirectFire.IsTarget(player.HQ,target)||
                    !player.HQ.TryGetKnownPosition(target,out point))return r;
                // The core shares a single queue entry per hostile. Never add
                // another gun to a partially spent mission or toggle it off.
                foreach(var mission in IndirectFire.Visible(player.HQ))
                    if(mission.TargetId==id){r.Text="Target already assigned";return r;}
            }
            var delta=point.ToLocalPosition()-eye;
            if(!(delta.sqrMagnitude<=30100f*30100f)||Vector3.Angle(delta,sight)>10)return r;
            // Only the initial visual designation needs a clear view. Existing
            // missions and coordinates selected on the mortar map are independent.
            if(VcsGrenades.Blocked(eye,point.ToLocalPosition()))
            {r.Text="Smoke obscures the sight line";return r;}
            if(!target)
            {
                if(!SquadCommandUI.TryMapGround(point,out var ground))return r;
                point=ground;
            }
            if(!CombatSafety.FriendlyImpactClear(caller,point))
            {r.Text="Fire withheld   /   Friendlies near target";return r;}

            Unit choice=null;
            float best=float.PositiveInfinity;
            void Consider(Unit gun,int ammo)
            {
                if(!gun||gun.disabled||!gun.IsServer||gun.NetworkHQ!=player.HQ||ammo<3||
                   IndirectFire.HasOrders(gun))return;
                float distance=(gun.transform.position-eye).sqrMagnitude;
                if(distance>=best||IndirectFire.Problem(gun,point,target)!=null)return;
                best=distance;choice=gun;
            }
            foreach(var team in Squad.Live)
            {
                if(!team||!team.Server||!IndirectFire.Eligible(team)||!SquadOwnership.CanCommand(team,player)||
                   team.HasDestination||team.HoldFire||!team.DugIn||team.GroundPickupCarrier||team.F7PickupAircraft||
                   Crockett.Is(team)||VcsFollow.Active(team)||MortarOrders.HasMission(team)||team!=caller&&VcsMotor.Driven(team))continue;
                foreach(var m in team.Members)
                    if(m.Role==Role.Mortar&&m.Weapon is Gun gun&&!CannonRules.IsGun(gun)&&
                       VcsMotor.Driver(m)==null&&!FieldOperators.Detached(m)&&Emplacements.Deployed(team,m,team.WalkingSpeed))
                        Consider(team.Vehicle,SquadSupply.GunAmmo(gun));
            }
            foreach(var field in FieldEmplacements.Live)
            {
                if(!field||field.Kind!=3||!field.Gun||!field.CanFire||field.Mobility?.Moving==true||
                    !field.Vehicle||field.Vehicle.NetworkHQ!=player.HQ)continue;
                bool free=true;
                foreach(var a in FieldOperators.Operators(field))
                    if(!SquadOwnership.CanCommand(a.Squad,player)||a.Squad.HoldFire||VcsMotor.Driver(a.Member)!=null)
                    {free=false;break;}
                if(free)Consider(field.Vehicle,field.Gun.GetAmmoTotal());
            }
            if(!choice){r.Text="No available mortar or artillery crew in range";return r;}
            r.Text=IndirectFire.Apply(player,IndirectFire.EncodeUnits(new[]{choice},point,id),out int accepted);
            r.Accepted=accepted;
            if(accepted>0)r.Text=$"{choice.definition.unitName}   /   3 rounds   /   "+(target?target.unitName:"Terrain");
            return r;
        }
    }
}
