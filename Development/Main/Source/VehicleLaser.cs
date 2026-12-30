using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Only the standalone MSV point-defence truck has a manually assignable
        // beam. The Spearhead's protection head and all other lasers stay native.
        sealed class LaserChannel
        {
            internal Laser Source;
            internal Transform Direction;
            internal Renderer Display;
            internal float Near;
            internal bool AwaitRelease;
            internal static LaserChannel Describe(Laser source,WeaponStation rack)
            {
                if(!(source.attachedUnit is GroundVehicle vehicle)||!vehicle||
                    !(vehicle.definition is VehicleDefinition hull)||hull.jsonKey!="Truck2-LADS"||
                    hull.vehicleType!=VehicleType.AAA||source.info.fireInterval!=0||
                    source.info.effectiveness.antiMissile<=0||source.info.targetRequirements.maxRange<=0||
                    !F.Get<bool>(source,"vehicularPowerSupply")||!ValidRack(vehicle,rack,source))return null;
                var direction=F.Get<Transform>(source,"directionTransform");
                var display=F.Get<Renderer>(source,"beamRenderer");
                if(!direction||!display)return null;
                return new LaserChannel{Source=source,Direction=direction,Display=display,Near=F.Get<float>(source,"nearClip")};
            }
            internal static bool ValidRack(Unit owner,WeaponStation rack,Laser laser)=>
                owner&&rack!=null&&rack.OwnerUnit==owner&&rack.Weapons?.Count==1&&rack.Weapons[0]==laser&&
                owner.weaponStations!=null&&rack.Number<owner.weaponStations.Count&&owner.weaponStations[rack.Number]==rack;
        }

        static bool LaserStation(Station l)=>l?.Selected?.Beam!=null;
        static string LaserState(Station l)
        {
            var beam=l?.Selected?.Beam;
            if(beam==null||!beam.Source||!beam.Display)return "OFF LINE";
            if(beam.Display.enabled&&F.Get<bool>(beam.Source,"fireCommanded"))return "BEAM ON";
            if(!l.Weapons&&Crewed(l.Unit,VehicleSeat.Gunner))return "GUNNER";
            if(l.Signal==VehicleSignal.Deploying)return "DEPLOYING";
            if(l.Signal==VehicleSignal.Halt)return "STOP";
            if(!l.Weapons||l.Input.AutoGun)return "AI DEFENCE";
            if(l.Signal==VehicleSignal.Blocked||l.Signal==VehicleSignal.Friendly)return "BLOCKED";
            if(l.Signal==VehicleSignal.Aligning||l.Signal==VehicleSignal.Limit)return "ALIGNING";
            return "STANDBY";
        }

        static void AcquireBeam(Station l)
        {
            var m=l.Operated;
            m.Beam.AwaitRelease=l.Input.Fire;
            // Do not carry a previous AI trigger or tracking target through a
            // manual lease. Observers still get the native automatic-fire mask.
            if(!m.Remote)StopBeam(l);
            m.Beam.Source.SetTarget(null);
        }
        static void StopBeam(Station l)
        {
            var m=l.Operated;
            var laser=m.Beam.Source;
            if(!laser)return;
            // Safety and CombatSafety.ReleaseTrigger only affect guns. This
            // latch otherwise remains live for the native 0.2 s timeout.
            F.Set(laser,"fireCommanded",false);
            if(!ReferenceEquals(laser.GetTarget(),null))laser.SetTarget(null);
            if(!m.Remote&&Ready&&l.Unit&&l.Unit.IsServer&&l.Unit.NetId!=0&&
                LaserChannel.ValidRack(l.Unit,m.Rack,laser))
                l.Unit.SetFiringState(m.Rack.Number,false);
        }
        static void ReturnBeam(Station l,Mount m)
        {
            var laser=m.Beam.Source;
            F.Set(laser,"fireCommanded",false);
            if(!l.Unit||l.Unit.disabled||!m.Turret||F.Get<bool>(m.Turret,"disabled"))return;
            var target=m.Turret.GetTarget();
            laser.SetTarget(target&&!target.disabled?target:null);
        }

        static VehicleSignal BeamPermit(Station l,Mount m)
        {
            var beam=m.Beam;
            var owner=l.Unit;
            if(!beam.Source||!beam.Direction||!beam.Display||beam.Source.attachedUnit!=owner||
                !LaserChannel.ValidRack(owner,m.Rack,beam.Source)||!l.Weapons||l.Input.AutoGun)return VehicleSignal.Waiting;
            if(l.Rearm||beam.AwaitRelease)return VehicleSignal.Release;
            var mark=l.Order;
            if(mark!=null)
            {
                if(mark.Lost||l.Desk!=OperatorDesk.Air||mark.Weapon!=l.Input.Weapon||
                    mark.Track!=l.Target||!Report(l,mark.Track,out var observed,m))return VehicleSignal.Lost;
                var d=observed-beam.Direction.position;
                var limits=beam.Source.info.targetRequirements;
                if(d.sqrMagnitude>limits.maxRange*limits.maxRange)return VehicleSignal.TooFar;
                if(d.magnitude<Mathf.Max(10f,limits.minRange))return VehicleSignal.TooNear;
                if(Vector3.Dot(d.normalized,m.Muzzle.forward)<.9996f)return VehicleSignal.Aligning;
                if(!ShotPath.Segment(beam.Direction.position,observed,owner,mark.Track))return VehicleSignal.Blocked;
            }
            if(!l.Input.Fire)return VehicleSignal.Ready;
            // Use the physical emitter for the clearance test. No coordinates,
            // hit object or damage are taken from the requesting player.
            var origin=beam.Direction.position;
            var axis=m.Muzzle.forward;
            if(!ShotPath.Segment(origin,origin+axis*8,owner,null))return VehicleSignal.Blocked;
            float limit=beam.Source.info.targetRequirements.maxRange;
            var end=mark!=null?mark.Mark.ToLocalPosition():m.Muzzle.position+axis*20000f;
            var start=origin+(end-origin).normalized*beam.Near;
            var sight=mark!=null?end:origin+axis*limit;
            if(Physics.Linecast(start,end,out var hit,~(int)PhysicsLayers.ExclusionZonesMask))
            {
                var other=WalkSurface.Owner(hit.collider);
                if(other&&(other==owner||other.HQ.Value==owner.HQ.Value))return VehicleSignal.Friendly;
                if(other&&hit.distance>limit)return VehicleSignal.TooFar;
                if(hit.distance<limit)sight=hit.point;
            }
            return VcsGrenades.Blocked(origin,sight)?VehicleSignal.Blocked:VehicleSignal.Ready;
        }
        static void OperateBeam(Station l)
        {
            var m=l.Operated;
            var beam=m.Beam;
            l.PressUntil=0;
            l.Pressed=l.Input.Fire;
            if(!l.Input.Fire)beam.AwaitRelease=false;
            if(!l.Input.Fire||l.Signal!=VehicleSignal.Ready||beam.AwaitRelease||
                !l.Unit||!l.Unit.IsServer||l.Unit.disabled||l.Rearm)
            {
                if(l.Signal==VehicleSignal.Friendly||l.Signal==VehicleSignal.Blocked)beam.AwaitRelease=true;
                StopFire(l);
                return;
            }
            // Native WeaponStation.Fire owns the station firing bit. The game
            // replays its remote beam, audio and hit effects. Only the server
            // applies native laser damage. There is no projectile or hit RPC.
            l.Pulling=true;
            beam.Source.Safety=false;
            var target=l.Order?.Track;
            if(beam.Source.GetTarget()!=target)beam.Source.SetTarget(target);
            m.Rack.Fire(l.Unit,target);
        }

        [HarmonyPatch(typeof(Laser),"FixedUpdate")]
        static class ManualLaser
        {
            static void Prefix(Laser __instance)
            {
                if(armed.Count==0||!armed.TryGetValue(__instance,out var l)||
                    l.Operated?.Beam==null||l.Operated.Beam.Source!=__instance)return;
                // Recheck the player's selected report at the physics step.
                // Neither a stale host card nor the AI may redirect a held beam.
                if(l.Operated.Remote||!F.Get<bool>(__instance,"fireCommanded"))
                {
                    if(!ReferenceEquals(__instance.GetTarget(),null))__instance.SetTarget(null);
                    return;
                }
                if(l.Pulling&&l.Input.Fire&&l.Unit&&!l.Unit.disabled&&l.Unit.IsServer&&
                    l.Signal==VehicleSignal.Ready&&BeamPermit(l,l.Operated)==VehicleSignal.Ready)
                {
                    var target=l.Order?.Track;
                    if(!ReferenceEquals(__instance.GetTarget(),target))__instance.SetTarget(target);
                    return;
                }
                StopBeam(l);
                l.Pulling=false;
            }
        }
    }
}
