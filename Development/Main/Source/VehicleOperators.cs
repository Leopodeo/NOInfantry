using System;
using System.Collections.Generic;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        enum OperatorDesk : byte { None, Air, Artillery, Surface }

        // This card exists for one seat lease and one native store. The host resolves
        // every mark again. No selection owns the crew, the unit or a new weapon.
        sealed class OperatorOrder
        {
            internal uint Serial,Contact;
            internal Vector2 Offset,Grid;
            internal bool FixedGrid;
            internal GlobalPosition Mark;
            internal Unit Track;
            internal byte Weapon;
            internal bool Lost,HasVector;
            internal float Acquired,Refresh,Spread,ClearAt,ReportUntil;
            internal bool Blocked;
            internal Vector3 Axis;
            internal AimSolver Solver;
            internal SalvoProgram Salvo;
        }
        static uint orderSerial;
        static bool operatorPage,filterTracks,triggerKey;
        static float crewSpan=15000;
        static bool FireDesk(Station l)=>l!=null&&l.Desk!=OperatorDesk.None&&
            l.Role!=VehicleSeat.Driver&&l.Mounts.Length!=0;
        static bool Suitable(Station l,Mount m)
        {
            if(m==null||!m.Muzzle||!m.Weapon||!m.Weapon.info||!m.Turret)return false;
            var w=m.Weapon.info;
            if(w.strategic||w.nuclear||w.cargo||w.troops||w.sling||w.targetRequirements.maxRange<=0)return false;
            return l.Desk==OperatorDesk.Air?w.effectiveness.antiAir>.001f||CanIntercept(m):
                (l.Desk==OperatorDesk.Artillery||l.Desk==OperatorDesk.Surface)&&w.effectiveness.antiSurface>.001f;
        }
        static void IdentifyDesk(Station l)
        {
            if(!l.Ground||!(l.Unit.definition is VehicleDefinition hull)||l.Mounts.Length==0)return;
            switch(hull.vehicleType)
            {
                case VehicleType.ART:l.Desk=OperatorDesk.Artillery;break;
                case VehicleType.AAA:case VehicleType.IR_SAM:case VehicleType.R_SAM:l.Desk=OperatorDesk.Air;break;
                default:
                    if(l.Ground.GetComponent<MobileArtilleryAI>())l.Desk=OperatorDesk.Artillery;
                    else if(hull.vehicleType==VehicleType.UGV&&hull.jsonKey!=null&&
                        hull.jsonKey.EndsWith("_SAM",StringComparison.OrdinalIgnoreCase))l.Desk=OperatorDesk.Air;
                    else if(hull.vehicleType==VehicleType.MBT||hull.vehicleType==VehicleType.AFV||
                        hull.vehicleType==VehicleType.LCV||hull.vehicleType==VehicleType.UGV)l.Desk=OperatorDesk.Surface;
                    else return;
                    break;
            }
            foreach(var m in l.Mounts)
            {
                if(!Suitable(l,m))continue;
                if(l.Desk==OperatorDesk.Air)l.Sensor=l.Ground.GetComponentInChildren<Radar>(true);
                return;
            }
            l.Desk=OperatorDesk.None;
        }
        static bool Report(Station l,Unit u,out Vector3 p,Mount store=null)
        {
            p=default;
            var hq=l.Unit.NetworkHQ;
            if(!hq||hq.trackingDatabase==null||!u||u.disabled||!u.gameObject.activeInHierarchy||
                !u.definition&&!(u is Missile)&&!(u is Building)||u==l.Unit||!NativeContacts.KnownEnemy(hq,u)||
                !CompatibleTrack(l,store??(l.Input.Weapon<l.Mounts.Length?l.Mounts[l.Input.Weapon]:null),u)||
                u.TryGetComponent<Squad>(out var s)&&s.Mode==SquadMode.Carried)return false;
            if(u is Building building)
            {
                if(F.Get<bool>(building,"hideOnMap"))return false;
                p=building.transform.position;
            }
            else
            {
                if(!hq.TryGetKnownPosition(u,out var point))return false;
                p=point.ToLocalPosition();
            }
            return l.Desk==OperatorDesk.Artillery||!VcsGrenades.Blocked(l.Unit.transform.position+Vector3.up*2,p);
        }
        static Radar LinkedRadar(Station l,Mount m)
        {
            if(m==null||!m.Turret)return null;
            var control=F.Get<FireControl>(m.Turret,"fireControl");
            if(control&&control.TryGetRadar(out var linked)&&linked)return linked;
            var channels=F.Get<List<TargetDetector>>(m.Turret,"targetDetectors");
            if(channels!=null)foreach(var d in channels)if(d is Radar sensor&&sensor)return sensor;
            return l.Sensor;
        }
        static bool LiveRadar(Radar sensor)=>sensor&&sensor.isActiveAndEnabled&&
            !F.Get<bool>(sensor,"disabled")&&!sensor.IsJammed();
        static bool Detected(Station l,Mount m,Unit u)
        {
            if(m==null||!m.Turret||!u)return false;
            var channels=F.Get<List<TargetDetector>>(m.Turret,"targetDetectors");
            if(channels!=null)foreach(var d in channels)
                if(d&&d.isActiveAndEnabled&&!F.Get<bool>(d,"disabled")&&d.detectedTargets!=null&&
                    d.detectedTargets.Contains(u)&&(!(d is Radar active)||!active.IsJammed()))return true;
            var radar=LinkedRadar(l,m);
            return LiveRadar(radar)&&radar.detectedTargets!=null&&radar.detectedTargets.Contains(u);
        }
        static VehicleSignal RadarGate(Station l,Mount m,Unit u)
        {
            if(l.Desk!=OperatorDesk.Air||!m.Missile)return VehicleSignal.Ready;
            bool needsRadar=l.Unit.definition is VehicleDefinition hull&&hull.vehicleType==VehicleType.R_SAM;
            if(!needsRadar&&m.Weapon.info.targetRequirements.minRadar<=0)return VehicleSignal.Ready;
            var radar=LinkedRadar(l,m);
            if(!radar||!radar.isActiveAndEnabled||F.Get<bool>(radar,"disabled"))return VehicleSignal.RadarOff;
            if(radar.IsJammed())return VehicleSignal.RadarJam;
            if(needsRadar&&(radar.detectedTargets==null||!radar.detectedTargets.Contains(u)))return VehicleSignal.RadarLost;
            return VehicleSignal.Ready;
        }
        static void CancelOrder(Station l)
        {
            if(l?.Order==null)return;
            if(l.Order.Salvo?.Running==true)EndSalvo(l,"CEASED");
            StopFire(l);
            if(l.Operated?.Remote==false&&l.Operated.Weapon is Gun g&&g)g.SetTarget(null);
            l.Order=null;l.Target=null;l.LockStart=l.NextLock=l.PressUntil=0;
            l.Input.Fire=false;l.Pressed=false;
            if(l==mine)
            {
                if(!changingTrack)ClearSelection();
                heldFireCard=0;triggerKey=false;safe=true;
            }
        }

        // A terrain pick is a bounded relative chart position. Only the server's
        // static scene supplies its height. Once accepted it remains fixed through
        // world-origin shifts and turret slews. Launchers require a real Unit.
        static bool AcceptOrder(Station l,byte weapon,uint serial,uint id,Vector2 offset)
        {
            if(!FireDesk(l)||!l.Weapons||weapon>=l.Mounts.Length||!Suitable(l,l.Mounts[weapon])||
                !VehicleRules.CanShoot(l.Role,Occupied(l.Unit,VehicleSeat.Gunner,l))||
                serial==0||!(offset.sqrMagnitude<=64000f*64000f))return false;
            var old=l.Order;
            if(old!=null&&old.Serial==serial)
            {
                if(old.Weapon!=weapon||old.Contact!=id||old.Offset.x!=offset.x||old.Offset.y!=offset.y)return false;
                return true;
            }
            if(!VehicleRules.Newer(serial,l.LastOrder)||l.Peer!=null&&Time.unscaledTime<l.NextOrder)return false;
            l.NextOrder=Time.unscaledTime+.07f;
            var m=l.Mounts[weapon];
            var op=new OperatorOrder{Serial=serial,Contact=id,Offset=offset,Weapon=weapon,Acquired=Time.time};
            if(id==0)
            {
                if(!PointStore(l,m)||
                    offset.sqrMagnitude>m.Weapon.info.targetRequirements.maxRange*m.Weapon.info.targetRequirements.maxRange||
                    !Physics.Raycast(l.Unit.transform.position+new Vector3(offset.x,5000,offset.y),Vector3.down,
                        out var hit,10000f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))return false;
                op.Mark=hit.point.ToGlobalPosition();
                // Pin X/Z at selection, even if the hull is moving before a
                // client click reaches the host. Height stays host-resolved.
                if(l==mine&&l.GridPeer)
                {
                    op.FixedGrid=true;
                    op.Grid=new Vector2(op.Mark.x,op.Mark.z);
                }
            }
            else
            {
                if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!Report(l,unit,out var point,m))return false;
                op.Track=unit;op.Mark=point.ToGlobalPosition();
                // Use a private native predictor. Do not disturb the AI's saved
                // aim corrections, target assignment or ongoing missile guidance.
                if(m.Beam==null&&!(l.Desk==OperatorDesk.Surface&&m.Missile))
                {
                    op.Solver=new AimSolver();
                    var template=F.Get<AimSolver>(m.Turret,"aimSolver");
                    if(template!=null)
                    {
                        F.Set(op.Solver,"artillery",F.Get<bool>(template,"artillery"));
                        F.Set(op.Solver,"allowHighTrajectory",l.Desk!=OperatorDesk.Artillery&&F.Get<bool>(template,"allowHighTrajectory"));
                        F.Set(op.Solver,"artilleryDragCoef",F.Get<float>(template,"artilleryDragCoef"));
                        F.Set(op.Solver,"simulationInterval",F.Get<float>(template,"simulationInterval"));
                    }
                    op.Solver.SetTarget(l.Unit,unit,m.Muzzle,m.Weapon.info);
                }
            }
            CancelOrder(l);
            StopFire(l);
            l.Order=op;l.LastOrder=serial;l.PressUntil=0;l.HoldBearing=false;
            l.Target=op.Track;l.Signal=VehicleSignal.Tracking;
            return true;
        }

        // A selected point uses the very same game simulator used by AimSolver
        // for its corrections. Never change muzzle velocity, gravity, spread or
        // barrel orientation, and do not accept a non-converging map solution.
        static bool PointVector(Station l,OperatorOrder op,Mount m,out Vector3 aim)
            =>SolvePoint(l,op.Mark,m,l.Desk!=OperatorDesk.Artillery,out aim);
        static bool SolvePoint(Station l,GlobalPosition mark,Mount m,bool direct,out Vector3 aim)
        {
            var info=m.Weapon.info;
            var start=m.Muzzle.position.ToGlobalPosition();
            var d=mark-start;
            aim=d;
            if(!(info.muzzleVelocity>1))return false;
            float step=direct?Mathf.Clamp(d.magnitude/(info.muzzleVelocity*96),.005f,.06f):
                Mathf.Clamp(d.magnitude/(info.muzzleVelocity*48),.06f,2);
            // Manual zeroing uses the projectile lifetime, independent of AI engagement range.
            float life=direct?F.Get<float>(m.Weapon,"bulletSelfDestruct"):0;
            if(direct&&life>0&&d.magnitude>life*(info.muzzleVelocity+Mathf.Abs(l.Unit.speed)+50f))return false;
            var drift=l.Unit.rb?l.Unit.rb.GetPointVelocity(m.Muzzle.position):Vector3.zero;
            for(int i=0;i<7;i++)
            {
                Kinematics.TrajectorySim(false,info,aim.normalized*info.muzzleVelocity+drift,
                    start,mark,Vector3.zero,Vector3.zero,step,out var miss,out var flight);
                if(!(flight>0&&miss.sqrMagnitude<=d.sqrMagnitude))return false;
                if(miss.sqrMagnitude<(direct?.01f:9f))return !direct||life<=0||flight<life;
                aim-=miss;
            }
            return false;
        }
        static bool ClearMark(Station l,Vector3 mark,float spread)
        {
            var hq=l.Unit.NetworkHQ;
            if(!hq)return false;
            float margin=Mathf.Clamp(spread+15,24,155);
            foreach(var id in hq.factionUnits)
            {
                if(!id.TryGetUnit(out var u)||!u||u.disabled||u.HQ.Value!=hq)continue;
                float radius=margin+Mathf.Max(0,u.maxRadius);
                if((u.transform.position-mark).sqrMagnitude<radius*radius)return false;
            }
            return true;
        }
        // Check the report before reload, safety and stow gates. Spending
        // that time out of contact must not automatically rearm a lost track.
        // A report may age out between native radar sweeps. Retain the
        // designation for one short gap, with no tracking or fire privilege
        // until our faction has a current observation again.
        const float ReportGrace=1.5f;
        static bool MayReacquire(Station l,Unit target)=>target&&!target.disabled&&
            target.NetworkHQ&&target.NetworkHQ!=l.Unit.NetworkHQ;
        static bool RefreshMark(Station l)
        {
            var op=l.Order;
            if(op.Lost)return false;
            if(op.Contact!=0)
            {
                if(!Report(l,op.Track,out var p))
                {
                    l.Target=null;l.PressUntil=0;
                    if(l.Operated?.Weapon is Gun g&&g)g.SetTarget(null);
                    if(MayReacquire(l,op.Track))
                    {
                        if(op.ReportUntil==0)op.ReportUntil=Time.time+ReportGrace;
                        if(Time.time<op.ReportUntil)return false;
                    }
                    op.Lost=true;
                    return false;
                }
                if(op.ReportUntil>0)
                {
                    op.Refresh=op.ReportUntil=0;
                    op.Acquired=Time.time;
                }
                op.Mark=p.ToGlobalPosition();
            }
            l.Target=op.Track;
            return true;
        }
        static VehicleSignal AssessOrder(Station l,Mount m)
        {
            var op=l.Order;
            if(!Suitable(l,m)||op.Weapon!=l.Input.Weapon||op.Lost)return VehicleSignal.Lost;
            var info=m.Weapon.info;
            var target=op.Track;
            var limits=TrackLimits(l,m,target);
            var port=FiringPort(m);
            if(!port)return VehicleSignal.Waiting;
            var from=FiringOrigin(m,port);
            var point=op.Mark.ToLocalPosition();
            float range=(point-from).magnitude;
            if(Time.time>=op.Refresh)
            {
                op.Refresh=Time.time+(l.Desk==OperatorDesk.Artillery?.19f:target?.035f:l.Desk!=OperatorDesk.Artillery&&
                    l.Unit.rb&&l.Unit.rb.linearVelocity.sqrMagnitude>.25f?.055f:.18f);
                if(target&&(m.Beam!=null||l.Desk==OperatorDesk.Surface&&m.Missile))
                {
                    op.Axis=point-from;op.HasVector=true;
                }
                else if(target)
                {
                    op.Axis=op.Solver.GetAimVector(out var observed);
                    op.HasVector=observed>0;
                }
                else op.HasVector=PointVector(l,op,m,out op.Axis);
                op.HasVector=op.HasVector&&op.Axis.sqrMagnitude>1&&op.Axis.sqrMagnitude<1e11f;
                if(l.Desk==OperatorDesk.Artillery&&range<=limits.maxRange&&range>=limits.minRange)
                    ResolveArtilleryArc(l,m,op,from,point);
                op.Spread=m.Weapon is Gun g?Mathf.Abs(F.Get<float>(g,"bulletSpread"))*1.2f*range/Mathf.Max(1,info.muzzleVelocity):0;
            }
            if(!op.HasVector)
            {
                if(!target||!((point-from).sqrMagnitude>1))return VehicleSignal.NoSolution;
                // Keep the sight on the report when a ballistic solution is
                // unavailable, without granting the weapon permission to fire.
                op.Axis=point-from;
            }
            Vector3 local=l.Stabilized?op.Axis.normalized:l.Unit.transform.InverseTransformDirection(op.Axis.normalized);
            float pitch=-Mathf.Asin(Mathf.Clamp(local.y,-1,1))*Mathf.Rad2Deg;
            float yaw=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
            if(CanLoft(m))pitch=Mathf.Clamp(pitch,-85f,75f);
            if(!VehicleRules.ValidAim(l.Role,yaw,pitch))return VehicleSignal.Outside;
            l.Input.Azimuth=yaw;l.Input.Pitch=pitch;
            if(!op.HasVector)return VehicleSignal.NoSolution;
            if(!(range>=Mathf.Max(10,limits.minRange)))return VehicleSignal.TooNear;
            if(range>limits.maxRange)return VehicleSignal.TooFar;
            if(l.Desk==OperatorDesk.Artillery&&l.Unit.rb&&l.Unit.rb.linearVelocity.sqrMagnitude>1.5f)return VehicleSignal.Halt;
            if(target)
            {
                var gate=TrackEnvelope(limits,target,range);
                if(gate!=VehicleSignal.Ready)return gate;
                gate=RadarGate(l,m,target);
                if(gate!=VehicleSignal.Ready)return gate;
            }
            // The clearance sphere must not count the intended terrain
            // impact as an intervening hill. Keep the actual ballistic mark
            // on the surface, and keep both the muzzle and LOS interlocks.
            var clearance=target?point:point+Vector3.up*.25f;
            if((l.Desk!=OperatorDesk.Artillery||m.Missile&&!CanLoft(m)&&limits.lineOfSight)&&
                (!ShotPath.Segment(from,clearance,l.Unit,target)||!target&&VcsGrenades.Blocked(from,clearance))||
                !ShotPath.Segment(from,from+(m.Missile?port.forward:l.Axis)*10,l.Unit,target))return VehicleSignal.Blocked;
            var alignment=Alignment(m,l.Axis,m.Missile?.975f:l.Desk==OperatorDesk.Air?.9996f:l.Desk==OperatorDesk.Surface?.999984f:.999996f);
            if(alignment!=VehicleSignal.Ready)return alignment;
            if(Time.time-op.Acquired<Mathf.Max(.22f,m.Missile?.72f:0))return VehicleSignal.Tracking;
            if(m.Beam!=null)return BeamPermit(l,m);
            if(l.Desk==OperatorDesk.Artillery)
            {
                if(Time.time>=op.ClearAt||l.Input.Fire||Time.time<l.PressUntil)
                {
                    op.ClearAt=Time.time+.2f;
                    op.Blocked=!ClearMark(l,point,op.Spread);
                }
                if(op.Blocked)return VehicleSignal.Friendly;
            }
            return VehicleSignal.Ready;
        }
    }
}
