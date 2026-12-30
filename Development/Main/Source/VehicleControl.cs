using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A seat is a temporary operator, not a transfer of the Unit's Mirage owner.
    // Ground passengers keep the physical soldier (and VcsLink lease) they boarded with.
    internal static partial class VcsVehicle
    {
        sealed class Station
        {
            internal Unit Unit;
            internal Player Player;
            internal INetworkPlayer Peer;
            internal Squad Passenger;
            internal Member Soldier;
            internal VehicleSeat Role;
            internal uint Token,Assignment,Request,Sequence,Frame;
            internal float Last,Next,SafeUntil,PressUntil,NextLock,LockStart,NextMove;
            internal VehicleIntent Input;
            internal VehicleSignal Signal;
            internal bool WasStowed;
            internal bool Helm,Weapons,Hatch,Pulling,Pressed,BeforeSafety,BeforeTurret,ParkBrake,Rearm;
            internal byte Trigger,Limiter;
            internal bool RearHeld,Transferring;
            internal uint Waiting,LastCrew;
            internal byte WaitingAction;
            internal float ReplyBy,CrewAt,ServiceScanAt;
            internal int Shots,Loaded,Reserve;
            // A replicated ammunition count belongs to a particular mount.
            internal byte SupplySlot=byte.MaxValue;
            internal float CycleLength,CycleLeft,CycleSample;
            internal float Motor,Turn;
            internal Unit Target;
            internal OperatorOrder Order;
            internal OperatorDesk Desk;
            internal Radar Sensor;
            internal uint LastOrder,Rejected;
            internal float NextOrder;
            internal Mount[] Mounts=Array.Empty<Mount>();
            internal Mount Selected,Operated;
            internal bool Door=>VehicleRules.Door(Role);
            internal bool Borrowed=>Assignment!=0;
            internal GroundVehicle Ground=>Unit as GroundVehicle;
            // The operator commands an inertial line of sight. Native turret drives
            // still own slew rate, stops, recoil, and the actual muzzle direction.
            internal bool Stabilized=>Role==VehicleSeat.Gunner||Role==VehicleSeat.Commander;
            internal bool WorldPeer,GridPeer,PriorityUpdate;
            internal bool GunPhase=true;
            internal bool OngoingSlew,HoldBearing,CabCapture;
            internal Turret WaitingForRise;
            internal uint LastStop;
            internal bool ReplyStop;
            internal Vector3 RemoteBore;
            internal float RemoteAt;
            internal byte RemoteWeapon;
            internal Vector3 PhysicalBore
            {
                get
                {
                    var m=Input.Weapon<Mounts.Length?Mounts[Input.Weapon]:null;
                    if(m==null||!m.Turret)return Vector3.zero;
                    var t=m.Elevation?m.Elevation:m.Muzzle?m.Muzzle:m.Turret.transform;
                    var dir=t.forward;
                    return Mathf.Abs(dir.y)>.996f?m.Turret.transform.forward:dir;
                }
            }
            internal void FreezeBore()
            {
                // Capture physical orientation at the end of a drag, not the
                // point the operator asked the gun to reach while dragging.
                if(!Stabilized||Input.AutoGun||Order!=null)return;
                var dir=PhysicalBore;
                if(dir.sqrMagnitude<.5f)return;
                SetDirection(ref Input,dir);
                var t=Mounts[Input.Weapon].Turret;
                WaitingForRise=Host&&t&&F.Get<bool>(t,"stowed")?t:null;
                HoldBearing=true;
                Next=0;
            }
            internal Quaternion ViewRotation=>Stabilized?Quaternion.Euler(Input.Pitch,Input.Azimuth,0):
                Unit.transform.rotation*Quaternion.Euler(Input.Pitch,Input.Azimuth+90*VehicleRules.Side(Role),0);
            // The sight stays put while the gun converges at the ranged point.
            internal float GunYaw=>this==mine&&HasZero?Mathf.DeltaAngle(0f,Input.Azimuth+zeroAzimuth):Input.Azimuth;
            internal float GunPitch=>this==mine&&HasZero?Mathf.Clamp(Input.Pitch-zeroElevation,-85f,75f):Input.Pitch;
            internal Vector3 Axis=>Stabilized?Quaternion.Euler(GunPitch,GunYaw,0)*Vector3.forward:
                ViewRotation*Vector3.forward;
            internal void CenterAim(float down)
            {
                if(Stabilized)SetDirection(ref Input,Unit.transform.rotation*Quaternion.Euler(down,0,0)*Vector3.forward);
                else {Input.Pitch=down;Input.Azimuth=0;}
            }
            internal static void SetDirection(ref VehicleIntent intent,Vector3 direction)
            {
                if(direction.sqrMagnitude<.000001f)return;
                intent.Azimuth=Mathf.Atan2(direction.x,direction.z)*Mathf.Rad2Deg;
                intent.Pitch=Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(direction.normalized.y,-1,1))*Mathf.Rad2Deg,-85,75);
            }
            // A solo gunner can inherit an applied brake, never steering authority.
            internal bool Manual=>Helm&&!Input.AutoDrive||Role==VehicleSeat.Gunner&&ParkBrake;
            internal void Park()
            {
                ParkBrake=true;Input.AutoDrive=false;Input.Brake=true;
                Input.Throttle=Input.Turn=Motor=Turn=0;
            }
        }

        static readonly List<Station> active=new();
        // Server-only assignment for VCS purchases. Do not change the game's
        // Mirage owner, as that would hand the vehicle simulation to the client.
        static readonly Dictionary<GroundVehicle,Player> owners=new();
        internal static void AssignOwner(GroundVehicle v,Player p)
        {
            if(v&&v.IsServer&&p)owners[v]=p;
        }
        // A deployment is a restriction on entry for this connection, never
        // a native ownership transfer. Release all of this player's hulls,
        // including unoccupied ones, before the game destroys the Player.
        static void ForgetCrew(INetworkPlayer peer)
        {
            if(peer==null)return;
            var player=Resolve(peer);
            var station=Owned(peer);
            requests.Remove(peer);
            List<GroundVehicle> released=null;
            foreach(var pair in owners)
            {
                var p=pair.Value;
                if(!pair.Key||!p||p.Owner==peer||p==player||station!=null&&station.Player==p)
                    (released??=new List<GroundVehicle>()).Add(pair.Key);
            }
            if(released!=null)foreach(var v in released)owners.Remove(v);
            Remove(station);
        }
        static readonly Dictionary<GroundVehicle,Station> drivers=new();
        static readonly Dictionary<Turret,Station> reserved=new();
        static readonly Dictionary<Weapon,Station> armed=new();
        static readonly Dictionary<INetworkPlayer,float> requests=new();
        static Station mine;
        static uint pending,next;
        static float requestAt;
        static bool Ready=>MissionManager.IsRunning&&NetworkManagerNuclearOption.IsLoaded;
        static bool Host=>Ready&&NetworkManagerNuclearOption.i.Server.Active;
        internal static bool Active=>mine!=null&&mine.Unit;
        internal static bool Direct=>Active&&!mine.Borrowed;
        internal static bool Door=>Active&&mine.Door;
        internal static bool Aiming=>Active&&mine.Input.Aim;
        internal static Unit Local=>Active?mine.Unit:null;
        internal static VehicleSeat Seat=>Active?mine.Role:VehicleSeat.Passenger;
        internal static bool Pending=>pending!=0;
        internal static int ShotCount=>Active?mine.Shots:0;
        internal static int CurrentAmmo=>Active?mine.Loaded:0;
        internal static VehicleSignal ReticleState=>Active?mine.Signal:VehicleSignal.Waiting;
        internal static bool HasCrew(GroundVehicle v)
        {
            if(!v)return false;
            foreach(var l in active)if(l.Ground==v&&l.Helm)return true;
            return false;
        }
        internal static bool Driving(GroundVehicle v)
        {
            if(!v)return false;
            if(v.IsServer)return drivers.ContainsKey(v);
            if(mine?.Ground==v&&mine.Manual)return true;
            foreach(var l in observers.Values)
                if(l.Ground==v&&l.Manual&&Time.unscaledTime-l.Last<=.60f)return true;
            return false;
        }
        internal static Player Shooter(Weapon weapon)=>weapon&&armed.TryGetValue(weapon,out var station)&&station.Pulling?station.Player:null;
        static uint Next(){if(++next==0)++next;return next;}

        static Player Resolve(INetworkPlayer peer)=>peer!=null?SquadNet.ResolvePlayer(peer):
            GameManager.GetLocalPlayer<Player>(out var local)?local:null;

        static Station Owned(INetworkPlayer peer)
        {
            foreach(var l in active)if(l.Peer==peer)return l;
            return null;
        }
        static bool Occupied(Unit unit,VehicleSeat role,Station except)
        {
            foreach(var l in active)if(l!=except&&l.Unit==unit&&l.Role==role)return true;
            return false;
        }
        // A shared hull may already have a commander. The local seat picker can
        // offer a free crew position. The server still checks occupancy at grant.
        static bool Crewed(Unit unit,VehicleSeat role)
        {
            if(Occupied(unit,role,mine))return true;
            foreach(var l in observers.Values)
                if(l.Unit==unit&&l.Role==role&&Time.unscaledTime-l.Last<=.6f)return true;
            return false;
        }
        // An occupied purchase can accept friendly crew. Do not extend these
        // rights to platoon attachment, service orders or transport dispatch.
        static bool OwnerAboard(GroundVehicle v,Player owner)
        {
            foreach(var station in active)
                if(station.Unit==v&&station.Player==owner&&
                    (station.Peer==null||Time.unscaledTime-station.Last<=VehicleRules.Timeout))
                    return true;
            return false;
        }
        static bool GroundEligible(GroundVehicle v,Player p,bool crew=false)
        {
            if(!v||v.disabled||!v.definition||!v.rb||!v.gameObject.activeInHierarchy||
                v.IsSlung()||!Driving(v)&&ModCompatibility.PlayerDriving(v)||v.GetComponent<Squad>()||v.GetComponent<FieldWeapon>()||
                !(v.definition is VehicleDefinition)||!p||!p.HQ||v.HQ.Value!=p.HQ||
                v.Networkowner&&v.Networkowner!=p)return false;
            if(v.IsServer&&owners.TryGetValue(v,out var owner))
            {
                if(!owner||owner.HQ!=v.HQ.Value)owners.Remove(v);
                else if(owner!=p&&!(crew&&OwnerAboard(v,owner)))
                {
                    var passengers=GroundTransport.Passenger(v);
                    if(!passengers||passengers.CommandOwner==0||!SquadOwnership.CanCommand(passengers,p))return false;
                }
            }
            return F.Get<bool>(v,"mobile")&&v.GetTopSpeed()>0;
        }
        internal static bool Eligible(Unit unit)=>unit is GroundVehicle v&&GroundEligible(v,Resolve(null),true);
        internal static Unit Selected()
        {
            if(!DynamicMap.i||!DynamicMap.mapMaximized)return null;
            var icons=F.Get<List<MapIcon>>(DynamicMap.i,"selectedIcons");
            return icons!=null&&icons.Count==1&&icons[0] is UnitMapIcon icon&&icon&&Eligible(icon.unit)?icon.unit:null;
        }
        internal static bool TakeSelected()
        {
            var v=Selected();
            if(!v)return false;
            Take(v);return true;
        }

        // Always query the actual mounted squad and selected living member. A
        // carrier icon by itself is never permission to shoot out of an aircraft.
        static bool Riding(Squad s,Unit unit)=>s&&s.Mode==SquadMode.Carried&&s.CarrierId!=0&&unit&&
            !unit.disabled&&s.CarrierId==unit.persistentID.Id&&s.Vehicle&&!s.Vehicle.disabled&&
            s.Vehicle.HQ.Value==unit.HQ.Value;
        static Unit PassengerUnit()
        {
            var s=VcsLink.Local;
            return s&&s.Mode==SquadMode.Carried&&new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)&&
                Riding(s,unit)?unit:null;
        }
        static bool HasDoor(Aircraft a,int side,Member soldier=null)
        {
            if(!a||a.disabled||!a.definition||!Transport.Supported(a.definition)||
                KarTransport.Is(a.definition)||DoorRouting.RearRampOnly(a.definition)||
                PrimroseCompatibility.Is(a.definition)||(CargoBayOccupancy.Doors(a)&DoorRouting.Bit(side))==0||
                !IbisDoors.Portal(a,side,out _))return false;
            if(!CompactAirTransport.Vandal(a.definition))return true;
            // The Vandal has two separate passenger bays. Respect the same
            // physical seat order Cabin.Pose uses, even when seats are lost.
            if(soldier==null&&VcsLink.Local&&(uint)VcsLink.Index<VcsLink.Local.Members.Length)
                soldier=VcsLink.Local.Members[VcsLink.Index];
            if(soldier==null||!soldier.Owner)return false;
            var s=soldier.Owner;int occupied=s.AliveCount;
            foreach(var m in s.Members)
            {
                if(m.Model.Dead||!m.Part||m.Part.hitPoints<=0)continue;
                int slot=Motorbikes.Slot(s.Spec,s.SeatOffset,--occupied);
                if(m==soldier)return (Cabin.Seat(a,slot).x<0?-1:1)==side;
            }
            return false;
        }
        static bool EligibleDoor(Member m)=>m!=null&&m.Part&&m.Part.hitPoints>0&&!m.Model.Dead&&m.Weapon is Gun&&
            !Emplacements.CrewServed(m.Owner,m)&&!FieldOperators.Detached(m)&&!Motorbikes.Is(m.Owner.Spec);
        static bool Usable(Station l)
        {
            if(!l.Unit||l.Unit.disabled||!l.Unit.IsServer||l.Unit.NetId==0||!l.Player||l.Player!=Resolve(l.Peer)||
                !l.Player.HQ||l.Unit.HQ.Value!=l.Player.HQ||l.Peer!=null&&!SquadNet.VisibleTo(l.Peer,l.Unit))return false;
            if(l.Borrowed)
            {
                if(!Riding(l.Passenger,l.Unit)||l.Assignment!=VcsLink.Assignment(l.Passenger)||
                    !VcsLink.Controls(l.Player,l.Passenger)||l.Soldier==null||
                    !VcsLink.Active(l.Passenger,l.Soldier.RuntimeIndex)||!l.Soldier.Part||
                    l.Soldier.Model.Dead||l.Soldier.Part.hitPoints<=0)
                    return false;
            }
            else if(!VcsLink.CanEnter(l.Player))return false;
            if(l.Door)return l.Unit is Aircraft aircraft&&l.Borrowed&&EligibleDoor(l.Soldier)&&
                HasDoor(aircraft,VehicleRules.Side(l.Role),l.Soldier)&&!PhysicalRopes.Deployed(aircraft);
            if(!GroundEligible(l.Ground,l.Player,true))return false;
            var passengers=GroundTransport.Passenger(l.Ground);
            return !passengers||VcsTransport.CanOrderPassengers(passengers,l.Player)||VcsTransport.Transporting(l.Ground,passengers,l.Player);
        }

        internal static void Take(Unit unit)
        {
            if(!unit)return;
            VehicleSeat role=VehicleSeat.Commander;
            if(unit is Aircraft a)role=HasDoor(a,-1)&&!Crewed(a,VehicleSeat.Port)?VehicleSeat.Port:VehicleSeat.Starboard;
            else if(unit is GroundVehicle v)
            {
                bool armedVehicle=WeaponsOn(v).Length!=0;
                if(!armedVehicle||Crewed(v,role))role=VehicleSeat.Driver;
                if(armedVehicle&&role==VehicleSeat.Driver&&Crewed(v,role))role=VehicleSeat.Gunner;
            }
            if(Crewed(unit,role)){Vcs.Notify("All crew stations occupied.");return;}
            Take(unit,role);
        }
        internal static void Take(Unit unit,VehicleSeat role)
        {
            if(role==VehicleSeat.Passenger){Release();return;}
            if(!unit||!Ready||Pending||VcsLink.Pending||VcsManifest.Pending)return;
            if(Active&&mine.Unit==unit&&mine.Role==role)return;
            uint link=Riding(VcsLink.Local,unit)?VcsLink.Assignment(VcsLink.Local):0;
            if(unit is Aircraft&&link==0){Vcs.Notify("Board this aircraft before selecting a door.");return;}
            pending=Next();requestAt=Time.unscaledTime;
            if(Host)Acquire(null,pending,unit,link,role);
            else Request(pending,unit,link,role);
        }

        internal static void Cycle(int delta)
        {
            if(Pending)return;
            var unit=Active?mine.Unit:PassengerUnit();
            if(!unit)return;
            var roles=new List<VehicleSeat>(4);
            if(Riding(VcsLink.Local,unit))roles.Add(VehicleSeat.Passenger);
            if(unit is GroundVehicle v&&Eligible(v))
            {
                bool weapon=(Active?mine.Mounts:WeaponsOn(v)).Length!=0;
                if(weapon)roles.Add(VehicleSeat.Commander);
                roles.Add(VehicleSeat.Driver);
                if(weapon)roles.Add(VehicleSeat.Gunner);
            }
            else if(unit is Aircraft a)
            {
                if(HasDoor(a,-1))roles.Add(VehicleSeat.Port);
                if(HasDoor(a,1))roles.Add(VehicleSeat.Starboard);
            }
            if(roles.Count<2){Vcs.Notify(Active?"This vehicle has one station.":"No open crew station on this transport.");return;}
            int current=Mathf.Max(0,roles.IndexOf(Seat));
            for(int i=1;i<roles.Count;i++)
            {
                var nextRole=roles[(current+(delta<0?-i:i)+roles.Count)%roles.Count];
                if(Crewed(unit,nextRole))continue;
                Take(unit,nextRole);return;
            }
            Vcs.Notify("All other stations occupied.");
        }

        static void Acquire(INetworkPlayer peer,uint request,Unit unit,uint link,VehicleSeat seat)
        {
            var p=Resolve(peer);
            void Deny(VehicleResult code)=>Receipt(peer,request,code,null);
            if(!Host||!unit||!unit.IsServer||unit.disabled||seat<VehicleSeat.Commander||seat>VehicleSeat.Starboard||
                !p||!p.HQ||unit.HQ.Value!=p.HQ||peer!=null&&!SquadNet.VisibleTo(peer,unit))
            {Deny(VehicleResult.Permission);return;}
            var previous=Owned(peer);
            if(Occupied(unit,seat,previous)){Deny(VehicleResult.Occupied);return;}
            var s=link==0?null:VcsLink.Controlled(peer);
            Member soldier=null;
            if(link!=0)
            {
                if(!Riding(s,unit)||VcsLink.Assignment(s)!=link||!VcsLink.Controls(p,s))
                {Deny(VehicleResult.OutOfReach);return;}
                for(int i=0;i<s.Members.Length;i++)if(VcsLink.Active(s,i)){soldier=s.Members[i];break;}
            }
            var l=new Station{Role=seat,Unit=unit,Player=p,Peer=peer,Passenger=s,Soldier=soldier,Assignment=link,
                Request=request,Token=Next(),Last=Time.unscaledTime,SafeUntil=Time.time+.22f};
            if(!l.Borrowed&&!VcsLink.CanEnter(p)){Deny(VehicleResult.Airborne);return;}
            if(l.Ground&&owners.TryGetValue(l.Ground,out var buyer)&&buyer&&buyer!=p&&buyer.HQ==p.HQ&&
                !OwnerAboard(l.Ground,buyer)&&!GroundTransport.Passenger(l.Ground))
            {Deny(VehicleResult.Reserved);return;}
            if(!Usable(l)){Deny(l.Door?VehicleResult.OutOfReach:VehicleResult.Permission);return;}
            l.Mounts=l.Door?PersonalWeapon(soldier):WeaponsOn(l.Ground);
            if(seat!=VehicleSeat.Driver&&l.Mounts.Length==0){Deny(VehicleResult.Missing);return;}
            // Denial cannot displace an existing driver. Commit only after all
            // checks, including validation of the borrowed passenger assignment.
            bool park=CarryBrake(previous,l);
            if(previous!=null)Remove(previous);
            if(!l.Borrowed&&VcsLink.Controlled(peer))VcsLink.Handback(peer);
            Setup(l);active.Add(l);
            if(l.Stabilized)RefreshGunner(l.Unit);
            if(park){l.Park();StartDrive(l);}
            if(peer==null)BeginLocal(l);
            Receipt(peer,request,VehicleResult.Granted,l);
            if(l.Ground)VcsDeployment.ChangeSeat(p,peer,l.Ground,previous?.Token??0,l.Token,previous?.Ground);
        }
        // Preserve only this operator's hold on the very same vehicle. If
        // another driver takes the wheel, their inputs always take precedence.
        static bool CarryBrake(Station prior,Station next)
        {
            if(prior==null||!next.Ground||prior.Unit!=next.Unit||prior.Door)return false;
            if(!prior.ParkBrake&&!(prior.Peer!=null&&prior.Manual&&prior.Input.Brake))return false;
            if(next.Role!=VehicleSeat.Driver&&Occupied(next.Unit,VehicleSeat.Driver,prior))return false;
            return next.Role!=VehicleSeat.Gunner||!Occupied(next.Unit,VehicleSeat.Commander,prior);
        }

        static void Setup(Station l)
        {
            l.Input=new VehicleIntent{AutoDrive=l.Role!=VehicleSeat.Driver};
            l.Helm=VehicleRules.CanDrive(l.Role,Crewed(l.Unit,VehicleSeat.Driver));
            l.Weapons=VehicleRules.CanShoot(l.Role,Crewed(l.Unit,VehicleSeat.Gunner));
            l.Selected=l.Mounts.Length>0?l.Mounts[0]:null;
            if(l.Role==VehicleSeat.Commander&&l.Selected?.Weapon is Laser)l.Input.AutoGun=true;
            if(!l.Door)IdentifyDesk(l);
            l.Signal=VehicleSignal.Waiting;
            if(l.Door)l.Input.Pitch=7f;
            else if(l.Role==VehicleSeat.Driver)l.Input.Pitch=4f;
            else l.CenterAim(0);
        }
        static void BeginLocal(Station l)
        {
            mine=l;pending=0;
            Vcs.Roster=false;VcsDismount.Close();VcsFirePanel.Close();
            if(DynamicMap.mapMaximized&&DynamicMap.i)DynamicMap.i.Minimize();
            EnterControls(l);
            VcsAudio.Cue(0);
            Vcs.Notify(Title(l.Role)+"   /   "+l.Unit.definition.unitName);
        }
        static void Remove(Station l,bool publish=true)
        {
            if(l==null)return;
            if(l.Peer!=null)VcsDeath.CheckVehicle(l.Peer,l.Unit,l.Token);
            if(l==mine)
            {
                VcsDeath.VehicleLost(l.Unit);
                mine=null;
                ExitControls();
            }
            bool server=active.Remove(l);
            if(server)DropGate(l);
            // Stop the drive override even if the departing gun was destroyed
            // by the same hit that caused the station to be relinquished.
            StopDrive(l);
            Unarm(l);
            if(server&&publish)
            {
                if(l.Role==VehicleSeat.Gunner&&l.Unit&&!l.Unit.disabled)RefreshGunner(l.Unit);
                AnnounceDeparture(l);
            }
        }
        internal static void Release()
        {
            bool server=Host;
            if(!server&&Ready&&(pending!=0||mine!=null))SendLeave(mine?.Token??0,pending);
            pending=0;
            bool borrowed=mine!=null&&mine.Borrowed;
            Remove(mine);
            Vcs.Notify(borrowed?"Back on the passenger bench.":"Vehicle controls returned to the crew.");
        }
        internal static void Handback(INetworkPlayer peer)
        {
            if(!Host)return;
            var l=Owned(peer);
            if(l==null)return;
            Remove(l);
            Receipt(peer,0,VehicleResult.Leave,l);
        }
        // Update the commander immediately at assignment and release, before
        // either owner can operate a shared ring. A driver's lease and a
        // commander's route survive this weapon-only change of authority.
        static void RefreshGunner(Unit unit)
        {
            foreach(var station in active)
                if(station.Unit==unit&&station.Role==VehicleSeat.Commander)
                    WeaponAuthority(station,!Occupied(unit,VehicleSeat.Gunner,station));
        }
        static void WeaponAuthority(Station l,bool granted)
        {
            if(l.Weapons==granted)return;
            l.Weapons=granted;
            if(l.Role!=VehicleSeat.Commander)return;
            PreserveView(l);
            CancelOrder(l);Unarm(l);
            l.OngoingSlew=l.CabCapture=l.HoldBearing=l.ReplyStop=false;
            l.WaitingForRise=null;l.RemoteBore=Vector3.zero;
            l.Target=null;l.Rejected=0;l.NextOrder=0;l.LockStart=l.NextLock=0;
            l.PressUntil=0;l.Input.Fire=l.Pressed=l.Input.AutoGun=false;
            l.Rearm=l.Peer!=null;l.SafeUntil=Time.time+.22f;l.Next=0;
            if(granted)
            {
                // Invalidate any control sample still in flight from before
                // the dedicated gunner arrived. Older clients keep the
                // release-before-fire gate without the negotiated phase bit.
                if(l.Peer!=null&&l.GridPeer)l.GunPhase=!l.GunPhase;
                l.FreezeBore();
            }
            l.PriorityUpdate=l.Peer!=null;
            l.Signal=granted?VehicleSignal.Waiting:VehicleSignal.Crew;
            if(l!=mine)return;
            ClearSelection();ResetTrigger();
            candidate=null;nextCandidate=0;
            lastStopped=false;nextPaint=0;
            RecallRangefinder();
            Vcs.Notify(granted?"Turret returned   /   Manual":"Gunner has the turret   /   View only");
        }
        static void Balance(Station l)
        {
            bool driving=VehicleRules.CanDrive(l.Role,Occupied(l.Unit,VehicleSeat.Driver,l));
            bool shooting=VehicleRules.CanShoot(l.Role,Occupied(l.Unit,VehicleSeat.Gunner,l));
            if(!driving&&l.Helm)StopDrive(l);
            WeaponAuthority(l,shooting);
            if(!driving)
            {
                l.Limiter=0;
                if(l.Role!=VehicleSeat.Gunner||Occupied(l.Unit,VehicleSeat.Driver,l)||
                   Occupied(l.Unit,VehicleSeat.Commander,l))
                {
                    if(l.ParkBrake){l.Input.AutoDrive=true;l.Input.Brake=false;}
                    l.ParkBrake=false;
                }
            }
            if(!shooting){l.PressUntil=0;l.Input.Fire=false;CancelOrder(l);}
            if(l.Helm!=driving)l.SafeUntil=Time.time+.22f;
            l.Helm=driving;
        }
        static void Simulate(Station l)
        {
            float age=Time.unscaledTime-l.Last;
            if(!Usable(l)||l.Peer!=null&&age>VehicleRules.Timeout)
            {Remove(l);Receipt(l.Peer,0,VehicleResult.Leave,l);return;}
            if(l.Peer!=null&&age>VehicleRules.Grace)
            {
                l.Input.Throttle=l.Input.Turn=0;l.Input.Brake=true;l.Input.Fire=false;
                l.PressUntil=0;l.Rearm=true;
                CancelOrder(l);
            }
            Balance(l);
            if(l.Manual)StartDrive(l);else StopDrive(l);
            Operate(l);
            Publish(l);
        }
        internal static void Tick()
        {
            if(!Ready){Clear();return;}
            if(Pending&&Time.unscaledTime-requestAt>VehicleRules.Timeout)
            {Release();Vcs.Notify("No vehicle response from host.");}
            if(mine!=null)
            {
                if(!Active||mine.Unit.disabled||mine.Borrowed&&(!Riding(VcsLink.Local,mine.Unit)||
                    VcsLink.Assignment(VcsLink.Local)!=mine.Assignment)||VcsView.LostAircraftContext||
                    !Host&&Time.unscaledTime-mine.Last>VehicleRules.Timeout)
                {Release();}
                else
                {
                    if(mine.Waiting!=0&&Time.unscaledTime>=mine.ReplyBy)
                    {
                        mine.Waiting=0;mine.WaitingAction=0;CrewFeedback(false,"Crew command timed out");
                    }
                    if(!VcsDeath.Blocked)ReadControls(mine);
                    if(!Host){Transmit(mine);Presentation(mine);}
                }
            }
            if(Host)
            {
                TickGates();
                for(int i=active.Count-1;i>=0;i--)
                {
                    var station=active[i];
                    try{Simulate(station);}
                    catch(Exception ex)
                    {
                        Remove(station);
                        Receipt(station.Peer,0,VehicleResult.Leave,station);
                        Debug.LogException(ex);
                    }
                }
            }
            else TickObservers();
        }
        internal static void Clear()
        {
            pending=0;
            for(int i=active.Count-1;i>=0;i--)Remove(active[i],false);
            if(mine!=null)Remove(mine);
            ClearObservers();
            drivers.Clear();requests.Clear();reserved.Clear();armed.Clear();
            if(!Host)owners.Clear();
            gates.Clear();closed.Clear();ClearDrive();ExitControls();seatLenses.Clear();DropControls();
        }
    }
}
