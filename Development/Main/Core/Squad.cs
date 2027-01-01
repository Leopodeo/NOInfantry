using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal enum SquadMode : byte { Ground, Carried, Airborne, Deploying, Paradropping, Boarding, Ejected, ExternalLift }
    [Serializable]
    public sealed class Member
    {
        public UnitPart Part;
        public Squad Owner;
        [NonSerialized] internal int RuntimeIndex;
        [NonSerialized] internal ReplicaFire.Display RemoteEffects;
        [NonSerialized] internal int ReportFrame=-4;
        public CapsuleCollider Hitbox;
        internal bool CombatProne;
        internal IndividualCoverPose CoverPose;
        [NonSerialized] internal StreetReaction Street;
        internal Vector3 UprightTurret,UprightCenter;
        internal float UprightHeight,UprightRadius;
        internal int UprightDirection;
        public Turret Turret;
        public Weapon Weapon;
        public Weapon Secondary;
        public Turret SecondaryTurret;
        internal float BreechReadyAt;
        public bool CabinStanding;
        public ModelRig Model;
        public Role Role;
    }
    public sealed class Squad : MonoBehaviour
    {
        public GroundVehicle Vehicle;
        public Member[] Members;
        // Faction changes propagate on the next visual frame. Resolve names once
        // per squad, including when a mission changes its faction during play.
        private int factionFrame=-1;
        private InfantryFactionLook appearance;
        internal InfantryFactionLook VisualFaction()
        {
            if(factionFrame!=Time.frameCount){factionFrame=Time.frameCount;appearance=FactionUniform.For(Vehicle);}
            return appearance;
        }
        public int SpecIndex;
        internal GroundDroneLauncher DroneTeam;
        [NonSerialized] internal FpvSquad Fpv;
        [NonSerialized] internal byte[] LastReliableRecord;
        [NonSerialized] internal byte[] PublishedLayout;
        [NonSerialized] internal uint EmissionBits,LastEmission;
        [NonSerialized] internal bool PushWeaponState;
        internal static readonly HashSet<Squad> Live = new HashSet<Squad>();
        internal SquadMode Mode;
        internal readonly InfantryCombat Combat=new InfantryCombat();
        internal readonly EngagementMovementPause EngagementPause=new EngagementMovementPause();
        internal bool StationaryForPose=>!HasDestination||EngagementPause.Active;
        internal Dismount Deployment;
        internal AirDrop Flight;
        internal Embark Boarding;
        internal MapBuilding ShelterBuilding;
        internal uint GroundOrderRevision;
        internal Aircraft F7PickupAircraft;
        internal AircraftBoardingOrder.PassengerApproach F7Passenger;
        internal uint F7PickupRevision;
        internal GlobalPosition F7PickupAnchor;
        internal float F7PickupRetry;
        internal GroundVehicle GroundPickupCarrier;
        internal UrbanWindowFire ShelterWindows;
        internal bool CombatShelter;
        internal float CombatShelterUntil;
        internal float CombatShelterRetryAt;
        internal GlobalPosition[] ShelterApproachFeet;
        internal UrbanShelter.Crossing Passage;
        internal bool ExitBlocked;
        internal float NextExitProbe,ExitBlockedSince;
        internal Aircraft AfterShelterPickup;
        internal UrbanWindowLine Facade;
        internal readonly ThreatDetour ThreatDetour=new ThreatDetour();
        internal Vector3[] ShelterSlots, ShelterOutside;
        internal ushort ShelterInsideMask;
        internal byte[] ShelterCoverPoses;
        internal bool ActiveCoverStances;
        internal float NextShelterSearch;
        internal StaboFlight External;
        internal uint CarrierId;
        internal ulong CommandOwner;
        internal uint CommandPlayerId;
        internal bool GroundAutoDismount;
        internal int SeatOffset;
        // Presentation-only backoff for unreachable local slots. Reset on every
        // ground deployment; these values do not change the network protocol.
        internal float[] FormationRetryAfter;
        internal bool Initialized;
        internal bool DugIn,HasDestination;
        internal bool RemoteHasDestination;
        internal bool MortarAutomatic;
        internal Demolition ChargeOrder;
        internal bool AutoRescue;
        internal bool FieldRescueCredit;
        // Server-owned credit attribution survives dismount and player map orders.
        internal NuclearOption.Networking.Player RescueController;
        internal bool AutonomousObjectives,ManualDestination,OptionalParachutes,HoldFire;
        internal bool BikeRiding;internal float BikeCombatUntil,BikeLastMoved;
        internal VehicleEngagement Engagement;
        internal float NextVehicleEngagement;
        // The host retains the last native objective while player orders own movement.
        internal bool HasPendingObjective;
        internal bool HasPendingManualOrder;
        internal GlobalPosition PendingManualDestination;
        internal RoadRoute Route;
        internal int RouteRecoveries;internal int BlockedGeometry;
        internal float BlockedRetryAt;
        internal float NextOpeningProbe;
        internal LocalPaths.Query LocalPath;
        internal int LocalPathIndex,LocalPathAttempts;
        internal GlobalPosition LocalPathGoal;
        internal GlobalPosition PendingObjective;
        internal GlobalPosition Destination;
        internal float LastProgressDistance,NoProgressSeconds;
        internal float WalkingSpeed;
        internal float StalledSeconds;
        // Retain a chosen obstacle-bypass side briefly to prevent left/right
        // oscillation at prop corners; zero means no preferred turn.
        internal int AvoidanceSide;
        internal float AvoidanceLockUntil;
        internal bool AdaptiveGroundFormation;
        internal bool CompactAfterGroundPickup;
        internal float AdaptiveFormationScale=1f,AdaptiveRecoveryUntil,AdaptiveTravel,AdaptiveStableTime,AdaptiveAccumulator;
        internal int AdaptiveBlockedSamples;
        internal GlobalPosition AdaptivePreviousCenter,AdaptiveFormationOrigin;
        internal float NextStragglerScan,RootDisplacementSince;
        internal float[] StragglerExceededSince,StragglerRetryAfter;
        internal MemberNavigation.State[] MemberMotion;
        // A visual exchange belongs to this formation, never to a net command.
        [NonSerialized] internal IdleExchange.Pair Exchange;
        internal MemberNavigation.Trail WalkTrail;
        internal WalkerClearance RootEscape;
        internal float NextBlockedSurfaceDiagnostic;
        internal float NextRootSupportCheck;
        internal float NextMemberPathRequest;
        internal bool EditorHold,EditorRoutePaused;internal bool HasGroundPose;internal GlobalPosition GroundRoot;internal Quaternion GroundRootRotation;internal float NextPoseDiagnostic;
        private Unit collisionProtectedCarrier;
        private float collisionProtectUntil;
        private readonly List<Collider[]> ignoredPairs=new List<Collider[]>();
        private readonly HashSet<long> ignoredPairKeys=new HashSet<long>();
        private GameObject passengers;
        private bool destructionReported;
        private float nextStatus, airborneSince;
        // Stable-idle budgets are presentation/maintenance only. They do not
        // change commands, collision ownership, squad IDs, or network packets.
        private float idleGroundSince, nextIdleFormation, nextIdleStragglers;
        internal float NextQuietPhysics,NextQuietView;
        private bool CatchingUp()
        {
            if(MemberMotion!=null)foreach(var m in MemberMotion)if(m!=null&&m.CatchingUp)return true;
            return false;
        }
        internal bool SettledIdle {get{return idleGroundSince>0&&Time.time-idleGroundSince>=3f&&Time.time>=SafeDropUntil&&!CatchingUp();}}
        // Shelter search has its own longer idle gate, without delaying other maintenance.
        internal bool ShelterIdleReady => SettledIdle && Time.time-idleGroundSince>=5f;
        internal GlobalPosition SafeDropPosition;
        internal float SafeDropUntil;
        private GlobalPosition lastClientPosition;
        private bool hasLastClientPosition;
        internal float NextObjectiveDiagnostic;
        private BoxCollider railCollider;
        private float originalRCS;
        private bool pendingInitialAirborne;
        private void Awake(){Bind();}
        internal void Bind()
        {
            // Unity cannot reliably serialize newly loaded mod component layouts when cloning
            // runtime-created prefabs. Bind from the native component hierarchy on EVERY clone.
            Vehicle=GetComponent<GroundVehicle>();
            railCollider=GetComponent<BoxCollider>();
            SpecIndex=Array.FindIndex(Catalog.Specs,s=>Catalog.Prefix+s.Key==Vehicle.definition.jsonKey);
            if(SpecIndex<0)throw new InvalidOperationException("Unknown infantry definition "+Vehicle.definition.jsonKey);
            var parts=GetComponentsInChildren<UnitPart>(true);
            Members=new Member[Spec.Members.Length];
            for(int i=0;i<Members.Length;i++)
            {
                string prefix="Soldier "+(i+1)+" - ";
                var part=Array.Find(parts,p=>p.name.StartsWith(prefix,StringComparison.Ordinal));
                if(part==null)throw new InvalidOperationException("Missing infantry member "+prefix);
                var turret=part.GetComponentInChildren<Turret>(true);
                var allWeapons=part.GetComponentsInChildren<Weapon>(true);
                // Match catalogue's mortar Gun choice on every runtime clone.
                var weapon=Spec.Members[i]==Role.Mortar
                    ? (Weapon)Array.Find(allWeapons,w=>w is Gun)
                    : Array.Find(allWeapons,w=>w is Gun||w is MissileLauncher);
                if(weapon==null)throw new InvalidOperationException("Infantry member missing primary weapon: "+prefix);
                var secondary=part.transform.Find("Secondary launcher")??part.transform.Find("Secondary short-range AT");
                Members[i]=new Member{Owner=this,RuntimeIndex=i,Part=part,Hitbox=part.GetComponent<CapsuleCollider>(),Turret=turret,Weapon=weapon,Secondary=secondary==null?null:Array.Find(secondary.GetComponentsInChildren<Weapon>(true),w=>w is Gun||w is MissileLauncher||w is DemolitionWeapon),SecondaryTurret=secondary==null?null:secondary.GetComponent<Turret>(),Role=Spec.Members[i],Model=SoldierModel.Bind(part.transform,turret,Spec.Members[i])};
                if(SupportTeams.Engineer(Spec))Members[i].Secondary=part.GetComponent<ConstructionSupplies>();
                InfantryTurretIndex.Register(Members[i]);
            }
        }
        internal int AliveCount
        {
            get { int n=0; if(Members!=null)foreach(var m in Members)if(m.Part!=null&&m.Part.hitPoints>0&&!m.Model.Dead)n++;return n; }
        }
        internal bool Server { get { return Vehicle != null && Vehicle.IsServer; } }
        internal TeamSpec Spec { get { return Catalog.Specs[SpecIndex]; } }
        internal float FiringSignatureLimit {get; private set;}=float.PositiveInfinity;
        internal void Initialize()
        {
            if(Vehicle==null||Members==null)Bind();
            if(Initialized||!Vehicle.persistentID.IsValid)return;
            Initialized=true;
            FiringSignatureLimit=Vehicle.definition.visibleRange+InfantryVisibility.Firing(Spec);
            var authored=Vehicle.SavedUnit as NuclearOption.SavedMission.SavedVehicle;
            EditorHold=EditorHold||(authored!=null&&authored.holdPosition&&Vehicle.GetHoldPosition());
            AutoRescue=!EditorHold&&(Spec.Key=="SAR_TEAM"?Plugin.SARAutoRescueDefault.Value:Spec.Key=="CSAR_SF"&&Plugin.SFAutoRescueDefault.Value);
            FieldRescueCredit=Spec.Key=="SAR_TEAM"&&Plugin.SARFieldRescueDefault.Value;
            MortarAutomatic=!Crockett.Is(this)&&!Plugin.MortarManualDefault.Value;
            AutonomousObjectives=NavigationPolicy.InitiallyAutonomous(this,authored?.waypoints?.Count>0);
            originalRCS=Vehicle.RCS;
            if(FpvSquad.Supports(Spec.Key))Fpv=new FpvSquad(this);
            Live.Add(this);Motorbikes.Initialize(this);SupportTeams.Initialize(this);
            CombatSafety.ReleaseTriggers(this);
            // DugIn now means DIGGED-IN (not a manual hold order). Every grounded squad
            // starts deployed if it has no active destination, regardless of squad type.
            DugIn=Mode==SquadMode.Ground;
            HasDestination=false;WalkingSpeed=0;StalledSeconds=0;
            if(Server&&Mode==SquadMode.Ground)Vehicle.SetHoldPosition(true);
            if(Mode==SquadMode.Ground)
            {
                ActivateGroundController();
                bool freshRoster=MemberMotion==null;
                StreetFooting.Seed(this);
                MemberNavigation.Reset(this);
                if(freshRoster&&Server)StreetSpacing.Seeded(this);
            }
            if(Server&&Plugin.MortarDebug.Value)
                foreach(var member in Members)
                    if(member!=null&&member.Role==Role.Mortar)
                        Plugin.Log.LogInfo("Mortar binding ["+Vehicle.persistentID.Id+"] primary="+
                            (member.Weapon==null?"NULL":member.Weapon.GetType().Name)+
                            ", enabled="+(member.Weapon!=null&&member.Weapon.enabled)+
                            ", dugIn="+DugIn);
            if (Vehicle.GetComponent<BoxCollider>() != null) Vehicle.GetComponent<BoxCollider>().enabled=false;
            foreach(var m in Members)
            {
                var appearance=m.Part.GetComponent<SoldierAppearance>()??m.Part.gameObject.AddComponent<SoldierAppearance>();
                appearance.Bind(this,m);
            }
            nextStatus=Time.time+.25f;
            RefreshCasualties();SquadNet.ApplyPending(this);
            if(Server&&authored!=null)EditorWaypoints.SpawnAirborne(this,authored);
            else if(Server&&Mode==SquadMode.Ground&&EditorWaypoints.IsAirSpawn(this))
                // Native cargo creates squads before its real aircraft release
                // procedure takes ownership. Recheck unauthored air spawns on
                // the next Update, so that procedure can take precedence.
                pendingInitialAirborne=true;
        }
        internal void RememberHold()
        {
            // Boarding interrupts movement and leaves the squad in a stable dig-in state
            // if pickup is cancelled. A new map order always wakes it again.
            HasDestination=false;ManualDestination=false;StalledSeconds=0;WalkingSpeed=0;BlockedRetryAt=0;
            SetDugIn(true);
        }
        internal void SetDugIn(bool dugIn)
        {
            if(!Server||Vehicle.disabled||Mode!=SquadMode.Ground)return;
            // The previous early return left crew-served guns disabled after
            // carried/deploying state handoffs even though DugIn was already
            // true. Restore the weapon as well as the boolean state.
            bool changed=DugIn!=dugIn;
            if(!changed)
            {
                if(!dugIn)return;
                bool needsRepair=false;
                foreach(var member in Members)
                    if(member!=null&&!member.Model.Dead&&Emplacements.CrewServed(this,member)&&
                        member.Weapon!=null&&!member.Weapon.enabled&&!CombatIdleBudget.Suspended(member.Weapon)) {needsRepair=true;break;}
                if(!needsRepair)return;
            }
            DugIn=dugIn;
            if(!dugIn)foreach(var m in Members)
                if(Emplacements.CrewServed(this,m)&&m.Weapon!=null)
                {
                    m.Weapon.enabled=false;m.Turret.SetStowed(true);var gun=m.Weapon as Gun;if(gun!=null)F.Set(gun,"queuedBullets",0f);
                }
            if(dugIn)foreach(var m in Members)if(!FieldOperators.Detached(m)&&!m.Model.Dead&&m.Turret!=null)
            {
                m.Turret.SetStowed(false);
                if(Emplacements.CrewServed(this,m)&&m.Weapon!=null)m.Weapon.enabled=true;
            }
            Vehicle.SetHoldPosition(dugIn);
            SquadNet.Dirty=true;
        }
        internal void ActivateGroundController()
        {
            // An invisible UGV without wheels cannot be trusted to drive infantry.
            Vehicle.enabled=false;
            if(Vehicle.rb!=null){if(!Vehicle.rb.isKinematic){Vehicle.rb.velocity=Vector3.zero;Vehicle.rb.angularVelocity=Vector3.zero;}Vehicle.rb.isKinematic=true;Vehicle.rb.useGravity=false;}
            if(Server)GroundMovement.Snap(this);
        }
        internal Quaternion[] GroundFacing;
        internal Aircraft LastTransport;
        internal void ProtectFrom(Unit carrier)
        {
            if(carrier==null)return;
            if(carrier is Aircraft plane)LastTransport=plane;
            RestoreCollisions();collisionProtectedCarrier=carrier;collisionProtectUntil=Time.time+7f;
            IgnoreCarrierCollision();
        }
        private void IgnoreCarrierCollision()
        {
            if(collisionProtectedCarrier==null)return;
            foreach(var part in collisionProtectedCarrier.GetAllParts())
            {
                if(part==null)continue;
                foreach(var c in part.GetComponentsInChildren<Collider>(true))
                    foreach(var member in Members)
                    {
                        if(member.Model.Dead||member.Hitbox==null||c==null||!c.enabled||c==member.Hitbox)continue;
                        long key=((long)(uint)member.Hitbox.GetInstanceID()<<32)|(uint)c.GetInstanceID();
                        if(!ignoredPairKeys.Add(key))continue;
                        // Preserve collision exclusions established by the game or another mod.
                        if(Physics.GetIgnoreCollision(member.Hitbox,c))continue;
                        Physics.IgnoreCollision(member.Hitbox,c,true);ignoredPairs.Add(new[]{member.Hitbox,c});
                    }
            }
        }
        private void RestoreCollisions()
        {
            foreach(var pair in ignoredPairs)if(pair[0]!=null&&pair[1]!=null)Physics.IgnoreCollision(pair[0],pair[1],false);
            ignoredPairs.Clear();ignoredPairKeys.Clear();collisionProtectedCarrier=null;
        }
        internal void RestoreHold(){HasDestination=false;ManualDestination=false;StalledSeconds=0;SetDugIn(true);}
        private void OnDestroy() { Fpv?.Dispose();GroundReplicaPose.Forget(this);UrbanShelter.Release(this);FieldOperators.Cleanup(this); SFRescue.Cancel(this);RocketFireControl.Clear(this);CombatIdleBudget.Clear(this);CrashEjection.Clean(this);MemberNavigation.Clear(this);AssemblyAreas.Remove(this);if(LocalPath!=null)LocalPath.Cancelled=true;if(Flight!=null)Flight.Clean();if(Boarding!=null)Boarding.Clean();if(External!=null)External.Clean();RestoreCollisions();Live.Remove(this); }
        internal Member Find(UnitPart part)
        { if(Members!=null)foreach(var m in Members)if(m.Part==part)return m;return null; }
        internal bool CanFire(Weapon w)
        {
            if(Vehicle.disabled||HoldFire||Motorbikes.Riding(this)||DroneTeam!=null&&DroneTeam.SettingUp)return false;

            foreach(var m in Members)if(m.Weapon==w||m.Secondary==w)
            {
                if(FieldOperators.Detached(m))return false;
                if(Passage!=null&&(Passage.Mask&(1<<Array.IndexOf(Members,m)))!=0)return false;
                if(m.Model.Dead||m.Part.hitPoints<=0||Demolition.Planting(this,m))return false;
                if(ShelterSlots!=null&&UrbanShelter.Inside(this,Array.IndexOf(Members,m)))
                    return Server&&Mode==SquadMode.Ground&&w&&ShelterWindows?.CommandedWeapon==w;
                var actualTarget=m.Secondary==w?m.SecondaryTurret?.GetTarget():m.Turret?.GetTarget();
                if(actualTarget!=null&&(actualTarget.disabled||
                    Vehicle.HQ.Value!=null&&actualTarget.HQ.Value==Vehicle.HQ.Value))return false;
                if(!BuildingDamage.CanDamage(w,actualTarget))return false;
                if(w==m.Weapon&&m.CoverPose!=null&&!m.CoverPose.AllowsShot(this,m,actualTarget))return false;
                if(m.Secondary==w)
                {
                    var secondaryTarget=m.SecondaryTurret==null?null:m.SecondaryTurret.GetTarget();
                    if(CannonRules.IsLauncher(m))return CannonRules.AuthorizeMissile(this,m,w,secondaryTarget);
                    return Mode==SquadMode.Ground&&!LauncherLoadout.PreferMortar(m)&&ShortAT.Remaining(m.Secondary)>0&&
                        secondaryTarget!=null&&secondaryTarget.HQ.Value!=null&&secondaryTarget.HQ.Value!=Vehicle.HQ.Value&&
                        LauncherLoadout.Appropriate(m,secondaryTarget,true)&&LauncherLoadout.InRange(m,secondaryTarget)&&
                        LauncherLoadout.Clear(this,m,secondaryTarget)&&TargetReservations.Authorize(this,m,secondaryTarget);
                }
                if(LauncherLoadout.SecondaryActive(m))return false;
                int index=Array.IndexOf(Members,m);
                bool landed=Mode==SquadMode.Paradropping&&Flight!=null&&Flight.CombatReady(index);
                bool guard=Mode==SquadMode.Deploying&&Deployment!=null&&Deployment.CombatReady(index);
                if(Mode!=SquadMode.Ground&&!landed&&!guard)return false;
                
                if(m.Role==Role.Sniper)
                {
                    var target=m.Turret.GetTarget();
                    if(target==null||!(target is Aircraft)&&target.GetComponent<Squad>()==null||!PrecisionWeapons.ClearShot(m))return false;
                }
                if(AirDefense.HasCannon(Spec,m.Role)&&!Emplacements.Deployed(this,m,WalkingSpeed))return false;
                if(m.Role==Role.Mortar)
                {
                    if(!IndirectFire.Authorize(this))return false;
                    if(SupportTeams.Cannon(Spec)&&!CannonRules.AllowedNow(this,m))return false;
                    var target=m.Turret.GetTarget();Vector3 aim;float charge;
                    var muzzles=F.Get<Transform[]>(m.Weapon,"muzzles");
                    GlobalPosition point;
                    if(MortarOrders.TryPoint(this,out point))
                    {if(!CombatSafety.MortarPointClear(this,m,point))return false;}
                    else if(!MortarOrders.MayFire(this,target)||!MortarSalvos.Allowed(this,target)||!CombatSafety.MortarClear(this,m,target)||target==null||muzzles==null||muzzles.Length==0||!MortarTrajectory.Try((Gun)m.Weapon,target,out charge,out aim))return false;
                }
                // Emplaced weapons may fire only after the squad has stopped moving.
                // A new native map order packs them up before locomotion begins.
                if(Emplacements.CrewServed(this,m))
                {
                    if(guard)return false;
                    if(landed){if(Flight.Members[index].Phase!=FlightPhase.Ready)return false;}
                    else if(!DugIn||WalkingSpeed>.02f)return false;
                }
                if(AirDefense.HasCannon(Spec,m.Role)&&!TargetReservations.Authorize(this,m,actualTarget))return false;
                return true;
            }
            return false;
        }
        internal bool Exposed
        {get{foreach(var m in Members)if(!m.Model.Dead&&m.Part.hitPoints>0&&m.Hitbox.enabled)return true;return false;}}
        internal void UpdateExposure()
        {
            int visible=0,grounded=0;
            for(int i=0;i<Members.Length;i++)
            {
                var m=Members[i];if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                if((m.Hitbox.enabled||Mode==SquadMode.ExternalLift)&&Mode!=SquadMode.Carried)visible++;
                if(Dismount.OnFoot(this,i))grounded++;
            }
            Vehicle.RCS=originalRCS*visible/Mathf.Max(1,Members.Length);
            if(Server)
            {
                var change=grounded-Vehicle.CaptureStrength;
                if(change!=0)Vehicle.ModifyCaptureStrength(change);
            }
        }
        internal void RefreshCasualties(bool bodies=true)
        {
            int alive=0;
            foreach(var m in Members)
            {
                if(m.Part==null)continue;
                if(m.Part.hitPoints<=0||m.Model.Dead)
                {
                    m.Part.hitPoints=0;m.Hitbox.enabled=false;
                    if(!m.Model.Dead)
                    {
                        SupplyCare.Suspend(m);SoldierModel.Dead(m.Model,bodies&&Mode==SquadMode.Ground);
                    }
                }
                else alive++;
            }
            if(Server)
            {
                // Capture strength follows actual surviving soldiers.
                UpdateExposure();
                if(alive==0&&!Vehicle.disabled){if(!destructionReported){destructionReported=true;AccessTools.Method(typeof(Unit),"ReportKilled",Type.EmptyTypes).Invoke(Vehicle,null);}Vehicle.DisableUnit();}
            }
        }
        private void Update()
        {
            if (GameManager.gameState == GameState.Editor) return;
            if(!Initialized)return;
            if(pendingInitialAirborne)
            {
                pendingInitialAirborne=false;
                if(Server&&Mode==SquadMode.Ground&&!Vehicle.disabled)
                    EditorWaypoints.SpawnAirborne(this,Vehicle.SavedUnit as NuclearOption.SavedMission.SavedVehicle);
            }
            if(Vehicle.disabled)
            {
                UrbanShelter.Release(this);
                if(Flight!=null)Flight.Clean();
                if(External!=null){External.Clean();External=null;}
                foreach(var m in Members){m.Part.hitPoints=0;if(!m.Model.Dead)SoldierModel.Dead(m.Model);}
                if(passengers!=null)passengers.SetActive(false);
                return;
            }
            if(Server&&Mode==SquadMode.Ground&&Time.time<SafeDropUntil&&Vehicle.rb!=null)
            {
                Vector3 protectedPoint=SafeDropPosition.ToLocalPosition();
                Vehicle.rb.position=protectedPoint;
                transform.position=protectedPoint;
                GroundMovement.Snap(this);
            }
            if(Time.time>=nextStatus)
            {
                nextStatus=Time.time+(Mode==SquadMode.Ground&&!HasDestination&&idleGroundSince>0&&Time.time-idleGroundSince>=3f ? .65f : .3f);
                RefreshCasualties();
                if(Server&&Mode==SquadMode.Ground&&Vehicle.rb!=null&&!Vehicle.rb.isKinematic&&Time.timeSinceLevelLoad>1f)
                {
                    RaycastHit hit;
                    if(Vehicle.rb.velocity.y < -3f && Physics.Raycast(transform.position+Vector3.up,Vector3.down,out hit,20000f,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask)
                        && hit.distance>14f) SetMode(SquadMode.Airborne,0,0);
                }
            }
            if(collisionProtectedCarrier!=null)
            {
                if(Mode==SquadMode.Deploying||Mode==SquadMode.Paradropping||Mode==SquadMode.Boarding)collisionProtectUntil=Time.time+2;
                if(Time.time<collisionProtectUntil&&Time.frameCount%20==0)IgnoreCarrierCollision();
                else if(Time.time>=collisionProtectUntil)RestoreCollisions();
            }
            if(Mode==SquadMode.ExternalLift){Stabo.Tick(this);return;}
            if(Mode==SquadMode.Ejected){CrashEjection.Tick(this);return;}
            if(Mode==SquadMode.Paradropping){if(Flight!=null)Flight.Render(this);return;}
            if(Mode==SquadMode.Boarding)
            {
                if(Boarding==null)return;
                if(Boarding.GroundCarrier)GroundTransportHatch.Hold(CarrierId,boarding:this);
                if(Server)
                {
                    if(Boarding.GroundCarrier)GroundTransport.TickBoarding(this,Time.deltaTime);
                    else Boarding.Tick(this,Time.deltaTime);
                }
                Boarding?.Render(this);
                return;
            }
            if(Mode==SquadMode.Deploying)
            {
                long timing=NavigationProfiling.Begin();
                if(Deployment!=null)Deployment.Tick(this);
                NavigationProfiling.End("Ground unloading + guard phase",timing);
                return;
            }
            if(Mode==SquadMode.Carried) FollowCarrier();
            // Ground systems must not remain in combat-rate route/terrain
            // maintenance when a fully assembled squad is standing at HOLD.
            // Still run occasional checks for stragglers and terrain changes.
            bool stableIdle=false;
            if(Mode==SquadMode.Ground)
            {
                AIDeliveredInfantry.GroundReady(this);
                // Authoritative multiplayer avatar presentation must not compete with local foot simulation.
                if(!Server&&GroundReplicaPose.Apply(this))
                {
                    // Host feet replace local navigation, but the replicated
                    // crouch/lean must still be applied and released locally.
                    IndividualCoverPose.Update(this);
                    return;
                }
                bool idle=(DroneTeam==null||!DroneTeam.SettingUp)&&!HasDestination&&WalkingSpeed<=.1f&&!CatchingUp()&&
                    Time.time>=SafeDropUntil;
                if(!idle)
                {
                    idleGroundSince=0;
                    nextIdleFormation=0;
                    nextIdleStragglers=0;
                    // A new map order calls MemberNavigation.Wake immediately.
                }
                else if(idleGroundSince<=0)idleGroundSince=Time.time;
                stableIdle=idleGroundSince>0&&Time.time-idleGroundSince>=3f;
                if(!Server)IndividualCoverPose.Update(this);
                if(Passage!=null)
                {
                    if(!Server)UrbanShelter.MoveThrough(this);
                    return;
                }
                if(ShelterSlots!=null)return;
                if(!stableIdle||Time.time>=nextIdleFormation)
                {
                    long formation=NavigationProfiling.Begin();
                    // The formation integrator has its own .35-second cadence.
                    // A sparse settled-idle check uses one bounded update rather
                    // than simulating every missed frame in a burst.
                    GroundFormation.Tick(this,stableIdle ? .35f : Time.deltaTime);
                    NavigationProfiling.End("Ground formation",formation);
                    if(stableIdle)nextIdleFormation=Time.time+2.2f;
                }
                // One authoritative per-member position owner; the old
                // foot probe and formation loop must not also write transforms.
                if(!Server)
                {
                    long memberTiming=NavigationProfiling.Begin();
                    MemberNavigation.Tick(this);
                    NavigationProfiling.End("Individual ground members (client)",memberTiming);
                }
                if(!stableIdle||Time.time>=nextIdleStragglers)
                {
                    long stragglers=NavigationProfiling.Begin();
                    StragglerRecovery.Tick(this);
                    NavigationProfiling.End("Straggler recovery",stragglers);
                    if(stableIdle)nextIdleStragglers=Time.time+1.5f;
                }
            }
            // MemberNavigation owns grounded member transforms and ground probes.
            // A second foot-position correction here caused world/local transform
            // oscillation, repeated raycasts, and phantom stuck recovery.
        }
        // Refresh foot-support history after a rare emergency relocation. Old
        // cached ledge coordinates must never pull a recovered soldier away.
        internal void ReseedFootSupport(int index,Vector3 point)
        {
            if(index<0||Members==null||index>=Members.Length)return;
            MemberNavigation.Reseed(this,index,point);
        }
        private void FixedUpdate()
        {
            if (GameManager.gameState == GameState.Editor) return;
            if(!Initialized||!Server||Vehicle.disabled||Vehicle.rb==null)return;
            if(Mode==SquadMode.Ejected)return;
            if(Mode==SquadMode.Paradropping){if(Flight!=null)Flight.Tick(this,Time.fixedDeltaTime);return;}
            if(Mode==SquadMode.Ground)
            {
                long cpu=IdleMaintenance.Begin();try{
                long upkeep=NavigationProfiling.Begin();
                bool takingCover=Combat.Tick(this);
                IndividualCoverPose.Update(this);
                CombatIdleBudget.Tick(this);
                bool fullStep=DroneTeam!=null&&DroneTeam.SettingUp||IdleMaintenance.ShouldRun(this);
                // Settled squads still enforce the authoritative pose for
                // rendering and on maintenance/wake steps.
                if(fullStep)GroundPose.Apply(this,"fixed-step entry");
                NavigationProfiling.End("Ground pose and idle combat budget",upkeep);
                if(!fullStep)return;
                AircraftBoardingOrder.Tick(this);
                if(Mode!=SquadMode.Ground)return;
                NavigationPolicy.ResumePending(this);
                if(UrbanShelter.Tick(this))return;
                if(UrbanShelter.IsApproaching(this))takingCover=true;
                if(!takingCover&&!Combat.WalkingToCover)VehicleEngagement.Tick(this);
                long movement=NavigationProfiling.Begin();
                Motorbikes.Tick(this);
                var previousCenter=transform.position;
                bool engagementHold=EngagementLocomotion.Tick(this);
                if(takingCover||engagementHold)WalkingSpeed=Vehicle.speed=0f;
                else
                {
                    GroundMovement.Tick(this,Time.fixedDeltaTime);
                    MapRoutes.Tick(this);
                }
                NavigationProfiling.End("Ground movement",movement);
                // Apply independent foot positions directly after root movement
                // in the SAME physics step to avoid transform-writer races.
                long members=NavigationProfiling.Begin();
                MemberNavigation.Tick(this,transform.position-previousCenter);
                NavigationProfiling.End("Individual ground members",members);
                long mortar=NavigationProfiling.Begin();
                SquadSupply.Tick(this);MortarSupply.Tick(this);RegroupRecovery.Tick(this);
                MortarFireControl.Tick(this);
                NavigationProfiling.End("Mortar fire-control",mortar);
                RocketFireControl.Tick(this);
                Demolition.Tick(this);
                return;
                }finally{IdleMaintenance.End(cpu);}
            }
            if(Mode!=SquadMode.Airborne)return;
            var rb=Vehicle.rb;
            var velocity=rb.velocity;
            float damping=Mathf.Exp(-Time.fixedDeltaTime*.65f);
            rb.velocity=new Vector3(velocity.x*damping,Mathf.Max(velocity.y,-Plugin.ChuteSpeed.Value),velocity.z*damping);
            if(Time.time-airborneSince<.8f)return;
            // The uphill member may brace the collective parachute formation above the short ray.
            // Keep the normal descent check until vertical motion has nearly stopped.
            RaycastHit hit;
            var landingStart=transform.position+Vector3.up*.5f;
            int landingLayers=PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask;
            if(Physics.Raycast(landingStart,Vector3.down,out hit,1.3f,landingLayers,QueryTriggerInteraction.Ignore)
                || (Mathf.Abs(velocity.y)<=.35f && Physics.Raycast(landingStart+Vector3.up*1.5f,Vector3.down,out hit,4f,landingLayers,QueryTriggerInteraction.Ignore)))
            {
                if(hit.normal.y<.45f)return;
                rb.position=new Vector3(rb.position.x,hit.point.y+.09f,rb.position.z);rb.velocity=Vector3.zero;
                SetMode(SquadMode.Ground,0,0);
            }
            else if(transform.position.y<Datum.LocalSeaY+.2f)
            {
                foreach(var m in Members)if(!FieldOperators.Detached(m))m.Part.hitPoints=0;
                RefreshCasualties();SquadNet.Dirty=true;
            }
        }
        private void LateUpdate()
        {
            if(!Initialized||Vehicle.disabled||Mode==SquadMode.Carried||Mode==SquadMode.Deploying||Mode==SquadMode.Paradropping||Mode==SquadMode.Boarding||Mode==SquadMode.Ejected||Mode==SquadMode.ExternalLift)return;
            if(!Server&&Mode==SquadMode.Ground)GroundReplicaPose.Apply(this);
            if(!Server&&Mode==SquadMode.Ground&&hasLastClientPosition)
            {
                var displacement=transform.position-lastClientPosition.ToLocalPosition();displacement.y=0;
                WalkingSpeed=Mathf.Lerp(WalkingSpeed,Mathf.Clamp(displacement.magnitude/Mathf.Max(Time.deltaTime,.01f),0,6),.35f);
            }
            lastClientPosition=transform.position.ToGlobalPosition();
            hasLastClientPosition=true;
            if(Server&&Mode==SquadMode.Ground){GroundPose.Apply(this,"render entry");MemberNavigation.Present(this);}
            if(IdleMaintenance.Quiet(this)){if(Time.time<NextQuietView)return;NextQuietView=Time.time+.3f+(Vehicle.persistentID.Id%7)*.01f;}
            // Equipment visibility is gameplay state, not a limb-animation budget.
            // Apply it for every crew-served member, including Assault's mortar.
            for(int i=0;i<Members.Length;i++)
            {
                if(FieldOperators.Detached(Members[i]))continue;
                bool deployed=Emplacements.Deployed(this,Members[i],MemberNavigation.Speed(this,i));
                if(Members[i].Model.Tripod.activeSelf!=deployed)Members[i].Model.Tripod.SetActive(deployed);
            }
            InfantryGaitPass.Schedule(this);
        }
        internal void RenderGait()
        {
            if(!Initialized||Vehicle.disabled||(Mode!=SquadMode.Ground&&Mode!=SquadMode.Airborne))return;
            float animationRange=Plugin.AnimationDistance.Value;
            bool cull=Plugin.OffscreenAnimationBudget.Value;
            bool walking=Plugin.WalkingAnimation.Value&&Mode==SquadMode.Ground&&GameManager.gameState!=GameState.Editor;
            float speed=Mode==SquadMode.Ground?WalkingSpeed:Vehicle.rb==null?0:new Vector2(Vehicle.rb.velocity.x,Vehicle.rb.velocity.z).magnitude;
            for(int i=0;i<Members.Length;i++)
            {
                var member=Members[i];
                if(member.Model.Dead||FieldOperators.Detached(member))continue;
                // A formation can straddle the range limit or the edge of a
                // narrow optic. Test the rendered feet, never the squad root.
                var at=member.Part.transform.position;
                if(!InfantryViewCache.Near(at,animationRange))
                {
                    if(member.Model.DistantPose>=0)SoldierModel.AnimateDistant(member.Model,0f,0f);
                    continue;
                }
                bool detailed=InfantryViewCache.DetailedPose(at,animationRange,2.8f);
                if(!detailed&&cull&&!InfantryViewCache.Visible(at,animationRange))continue;
                float individualSpeed=Mode==SquadMode.Ground?MemberNavigation.Speed(this,i):speed;
                float individualWalk=walking?Mathf.Clamp01(individualSpeed/1.5f):0;
                // Phase stays member-specific, and the legs only swing when
                // that actual soldier moved, rather than every soldier sharing
                // the native root's one animation speed.
                float phase=Mode==SquadMode.Ground?MemberNavigation.AnimationPhase(this,i):
                    Time.time*Mathf.Clamp(individualSpeed,1.2f,7f)*3.8f+i*.65f;
                if(detailed)SoldierModel.Animate(member.Model,phase,individualWalk,
                    Emplacements.Deployed(this,member,individualSpeed),Mode==SquadMode.Airborne);
                else SoldierModel.AnimateDistant(member.Model,phase,individualWalk);
            }
        }
        internal void SetMode(SquadMode mode,uint carrier,int seatOffset)
        {
            bool changed=Mode!=mode||CarrierId!=carrier;
            if(!changed)
            {
                // Compacting passengers after a prior dismount can change
                // the seat without changing this squad's identity or mode.
                if(!Server&&carrier!=0&&seatOffset!=SeatOffset)SeatOffset=seatOffset;
                return;
            }
            EngagementPause.Clear();
            if(Server&&(mode==SquadMode.Deploying||mode==SquadMode.Paradropping))FieldOperators.RecallForDeployment(this);
            var previousMode=Mode;
            if(previousMode==SquadMode.Ground&&mode!=SquadMode.Ground)
            {
                if(Server)Combat.PreserveCoverObjective(this);
                UrbanShelter.Exit(this,forced:true);
                foreach(var member in Members)IndividualCoverPose.Release(member);
            }
            if(previousMode==SquadMode.ExternalLift&&mode!=SquadMode.ExternalLift&&External!=null)
            {External.Clean();External=null;}
            if(cabinFrame)cabinFrame.enabled=false;
            if(mode!=SquadMode.Carried)CabinPhysics.Release(this);
            if(mode==SquadMode.Ground&&previousMode!=SquadMode.Ground)TeamLandingZones.Complete(this);
            if(Server&&previousMode==SquadMode.Ground)VehicleEngagement.Cancel(this);
            if(mode!=SquadMode.Ground){ChargeOrder=null;MortarOrders.Clear(this);MapRoutes.Clear(this);}
            if(previousMode!=mode)
            {
                CombatProne.Apply(this,0);
                Combat.Reset();
                ThreatDetour.Clear();
                // Never reuse a stranded-member timeout from a prior flight,
                // boarding attempt or ground deployment.
                StragglerExceededSince=null;
                StragglerRetryAfter=null;
                NextStragglerScan=0;RootDisplacementSince=0;
            }
            if(mode!=SquadMode.Ground&&HasDestination&&!ManualDestination)NavigationPolicy.RememberObjective(this,Destination);
            CombatSafety.ReleaseTriggers(this);
            if(LocalPath!=null)LocalPath.Cancelled=true;LocalPath=null;
            if(Mode==SquadMode.Paradropping&&mode!=SquadMode.Paradropping&&Flight!=null){Flight.Clean();Flight=null;}
            if(Mode==SquadMode.Boarding&&mode!=SquadMode.Boarding&&Boarding!=null){Boarding.Clean();Boarding=null;}
            RecentDeployments.Record(this,mode,carrier);
            Mode=mode;CarrierId=carrier;SeatOffset=seatOffset;
            if(mode!=SquadMode.Ground)GroundReplicaPose.Forget(this);
            hasLastClientPosition=false;
            if(mode!=SquadMode.Ground){MemberNavigation.Clear(this);HasGroundPose=false;}
            CombatIdleBudget.Clear(this);
            InfantryDiagnostics.Event("mode_transition",this,previousMode+" -> "+mode+" carrier="+carrier);
            idleGroundSince=0;nextIdleFormation=0;nextIdleStragglers=0;
            // Construction supplies are a native rearmable inventory item,
            // not a turret. Preserve its mode gating without stowing a missing gun.
            foreach(var member in Members)
            {
                if(member.Model.Dead||member.Part.hitPoints<=0||FieldOperators.Detached(member)||member.Secondary==null)continue;
                member.Secondary.enabled=mode==SquadMode.Ground;
                if(member.SecondaryTurret!=null)member.SecondaryTurret.SetStowed(mode!=SquadMode.Ground);
            }
            // Deployment already placed each member. Preserve its actual foot
            // position and facing; a mode switch is not a formation teleport/turn.

            HasDestination=false;ManualDestination=false;StalledSeconds=0;WalkingSpeed=0;BlockedRetryAt=0;
            if(mode==SquadMode.Deploying||mode==SquadMode.Paradropping||mode==SquadMode.Boarding)
            {
                CabinPhysics.Transition(this);
                Vehicle.StopImmediately();Vehicle.SetHoldPosition(true);Vehicle.enabled=false;
                if(Vehicle.rb!=null){Vehicle.rb.isKinematic=true;Vehicle.rb.useGravity=false;}
                if(passengers!=null)passengers.SetActive(false);
                foreach(var m in Members){if(FieldOperators.Detached(m))continue;Dismount.Visibility(m,true);if(mode==SquadMode.Deploying)m.Hitbox.enabled=false;if(m.Model.Dead)continue;m.Weapon.enabled=false;m.Turret.SetStowed(true);}
            }
            else if(mode==SquadMode.ExternalLift)
            {
                if(passengers!=null)passengers.SetActive(false);
                Vehicle.StopImmediately();Vehicle.SetHoldPosition(true);Vehicle.enabled=false;Vehicle.RCS=originalRCS;
                foreach(var m in Members)
                {
                    if(m.Model.Dead)continue;
                    Dismount.Visibility(m,true);m.Weapon.enabled=false;m.Turret.SetStowed(true);
                    m.Model.Tripod.SetActive(false);m.Model.Chute.SetActive(false);
                }
                CabinPhysics.Enter(this);
            }
            else if(mode==SquadMode.Carried)
            {
                HasDestination=false;WalkingSpeed=0;
                Vehicle.StopImmediately();Vehicle.SetHoldPosition(true);Vehicle.enabled=false;Vehicle.RCS=0;
                if(Vehicle.rb!=null){if(!Vehicle.rb.isKinematic){Vehicle.rb.velocity=Vector3.zero;Vehicle.rb.angularVelocity=Vector3.zero;}Vehicle.rb.isKinematic=true;Vehicle.rb.useGravity=false;}
                foreach(var m in Members)
                {
                    if(FieldOperators.Detached(m))continue;
                    m.Hitbox.enabled=false;
                    if(m.Model.Dead)continue;
                    m.Turret.SetStowed(true);m.Weapon.enabled=false;
                    m.Model.LOD.enabled=true;
                    foreach(var go in m.Model.Details)if(go!=null)go.SetActive(true);
                    m.Model.Corpse.SetActive(false);m.Model.Chute.SetActive(false);
                }
                CabinPhysics.Enter(this);FollowCarrier();
            }
            else
            {
                if(passengers!=null)passengers.SetActive(false);
                Vehicle.RCS=originalRCS;
                for(int i=0;i<Members.Length;i++)
                {
                    var m=Members[i];
                    if(FieldOperators.Detached(m))continue;
                    if(m.Model.Dead)continue;
                    m.Hitbox.enabled=true;m.Model.LOD.enabled=true;m.Weapon.enabled=true;
                    foreach(var go in m.Model.Details)if(go!=null)go.SetActive(true);
                    m.Model.Tripod.SetActive(false);
                    // Collective release skips the cabin walk. Return each collider to its own canopy.
                    if(mode==SquadMode.Airborne)
                    {
                        m.Part.transform.localPosition=Catalog.Formation(i,Members.Length);
                        m.Part.transform.localRotation=Quaternion.identity;
                    }
                    m.Model.Chute.SetActive(mode==SquadMode.Airborne);
                    m.Turret.SetStowed(mode==SquadMode.Airborne);
                }
                if(Server)
                {
                    Vehicle.rb.isKinematic=mode==SquadMode.Ground;Vehicle.rb.useGravity=mode!=SquadMode.Ground;
                    F.Set(Vehicle,"commandedDestination",false);
                    // Automatic dig-in on dismount / parachute landing. Map movement
                    // commands will switch this off via GroundMovement.SetDestination.
                    DugIn=mode==SquadMode.Ground;
                    Vehicle.SetHoldPosition(true);
                }
                Vehicle.enabled=false;
                if(mode==SquadMode.Ground)
                {
                    if(previousMode==SquadMode.Deploying||CompactAfterGroundPickup)
                    {GroundFormation.Begin(this);CompactAfterGroundPickup=false;}
                    else if(previousMode!=SquadMode.Ground)AdaptiveGroundFormation=false;
                    ActivateGroundController();
                    MemberNavigation.Reset(this);
                    if(Server)NavigationPolicy.ResumePending(this);
                }
                if(mode==SquadMode.Airborne)airborneSince=Time.time;
            }
            if(Server)SquadNet.Dirty=true;
            UpdateExposure();
            if(Server)Transport.UpdateMasses();else SquadNet.PendingMassRefresh();
        }
        private void BuildPassengers()
        {
            if(passengers!=null)UnityEngine.Object.Destroy(passengers);
            passengers=new GameObject("Embarked survivors");passengers.transform.SetParent(transform,false);
            int n=0;
            foreach(var m in Members)
            {
                if(m.Model.Dead||m.Part.hitPoints<=0)continue;
                int seat=SeatOffset+n++;
                SoldierModel.BuildPacked(passengers.transform,new Vector3(seat%2==0?-.43f:.43f,0,(seat/2)*.7f),m.Role);
            }
        }
        private CabinFrame cabinFrame;
        private void FollowCarrier()
        {
            // Native delayed collision setup can run after a late join. Keep passengers non-colliding.
            if(railCollider!=null&&railCollider.enabled)railCollider.enabled=false;
            foreach(var member in Members)if(!FieldOperators.Detached(member)&&member.Hitbox.enabled)member.Hitbox.enabled=false;
            Unit carrier;
            if(!new PersistentID{Id=CarrierId}.TryGetUnit(out carrier)||carrier==null)
            {if(Server){foreach(var m in Members)if(!FieldOperators.Detached(m))m.Part.hitPoints=0;RefreshCasualties();}return;}
            if(carrier.disabled||carrier is GroundVehicle&&carrier.HQ.Value!=Vehicle.HQ.Value)
            {if(Server){foreach(var m in Members)if(!FieldOperators.Detached(m))m.Part.hitPoints=0;RefreshCasualties();}return;}
            var aircraft=carrier as Aircraft;
            Vector3 point=aircraft!=null?Transport.BayPosition(aircraft):carrier.transform.position;
            if(Vehicle.rb!=null){Vehicle.rb.position=point;Vehicle.rb.rotation=carrier.transform.rotation;}
            transform.SetPositionAndRotation(point,carrier.transform.rotation);
            if(aircraft!=null&&!KarTransport.Is(aircraft.definition))
            {
                Cabin.Pose(this,aircraft);
                if(!GameManager.IsHeadless&&!aircraft.LocalSim)
                {
                    if(!cabinFrame)cabinFrame=gameObject.AddComponent<CabinFrame>();
                    cabinFrame.Capture(this,aircraft,point);
                }
            }
            else foreach(var member in Members) Dismount.Visibility(member,false);
        }
        internal void BeginFastRope(Aircraft carrier)
        {
            if(Motorbikes.Is(Spec))throw new InvalidOperationException("Motorbike squads require ground ramp deployment.");
            SFRescue.RecordController(this,carrier.Player);
            string reason;if(!FastRope.Validate(carrier,out reason))throw new InvalidOperationException(reason);
            var portals=FastRope.Portals(carrier);if(portals.Length==0)throw new InvalidOperationException("No permitted rope exit.");
            Vector3 origin=Vector3.zero;foreach(int portal in portals){FastRope.Lane lane;if(!FastRope.TryLane(carrier,portal,out lane,out reason))throw new InvalidOperationException(reason);origin+=lane.Foot;}origin/=portals.Length;
            var positions=Array.ConvertAll(Members,m=>m.Part.transform.position);
            var rotations=Array.ConvertAll(Members,m=>m.Part.transform.rotation);
            if(Vehicle.rb!=null){Vehicle.rb.position=origin;Vehicle.rb.rotation=Quaternion.Euler(0,carrier.transform.eulerAngles.y,0);}
            transform.SetPositionAndRotation(origin,Quaternion.Euler(0,carrier.transform.eulerAngles.y,0));
            Cabin.PreserveWorldPoses(this,positions,rotations);
            AirDrop.Begin(this,carrier,true);
        }
        // One passenger order may differ from the pilot's mode. Keep the
        // override on this squad only, and still run normal Deploy hooks.
        internal byte? PendingJumpMode { get; private set; }
        internal void DeployJump(Aircraft carrier,int slot,byte mode)
        {
            var previous=PendingJumpMode;
            try { PendingJumpMode=mode;Deploy(carrier,true,slot); }
            finally { PendingJumpMode=previous; }
        }
        internal void Deploy(Aircraft carrier,bool airborne,int slot)
        {
            SFRescue.RecordController(this,carrier.Player);
            if(airborne&&!ParachuteKit.Available(this))throw new InvalidOperationException(ParachuteKit.Missing);
            if(airborne)
            {
                var mode=PendingJumpMode??Transport.DropMode(carrier,Spec);
                if(!Transport.JumpHeightSafe(carrier,mode,out var reason)||
                   AirDrop.Eligible(this)&&!AirDrop.Validate(carrier,out reason,Spec,mode))throw new InvalidOperationException(reason);
            }
            int portal=0;var pos=airborne?Transport.DropPosition(carrier,true,slot):PassengerExit.Position(carrier,slot,SeatOffset,Members.Length,Motorbikes.Is(Spec),this,out portal);
            var positions=Array.ConvertAll(Members,m=>m.Part.transform.position);
            var rotations=Array.ConvertAll(Members,m=>m.Part.transform.rotation);
            Vehicle.rb.position=pos;Vehicle.rb.rotation=Quaternion.Euler(0,carrier.transform.eulerAngles.y,0);
            transform.SetPositionAndRotation(pos,Vehicle.rb.rotation);
            Cabin.PreserveWorldPoses(this,positions,rotations);
            if(airborne&&AirDrop.Eligible(this)){AirDrop.Begin(this,carrier);return;}
            if(!airborne&&Dismount.Enabled(carrier)&&Dismount.Begin(this,carrier,portal)){return;}
            SetMode(airborne?SquadMode.Airborne:SquadMode.Ground,0,0);
            if(!airborne){ActivateGroundController();Dismount.Begin(this,carrier,portal);}
            if(airborne)Vehicle.rb.velocity=carrier.rb.velocity*.65f;
            if(airborne)Vehicle.rb.velocity+=Vector3.down*2;
            ProtectFrom(carrier);
        }
    }

    [HarmonyPatch(typeof(GroundVehicle),"InitializeUnit")]
    internal static class InitializeSquadPatch
    {private static void Postfix(GroundVehicle __instance){var s=__instance.GetComponent<Squad>();if(s!=null)s.Initialize();}}
    [HarmonyPatch(typeof(UnitPart),"ApplyDamage")]
    internal static class DamagePatch
    {
        private static void Postfix(UnitPart __instance)
        {
            if(__instance.parentUnit==null)return;
            var damagedCarrier=__instance.parentUnit as Aircraft;
            if(damagedCarrier!=null)CrashEjection.Check(damagedCarrier);
            var s=__instance.parentUnit.GetComponent<Squad>();
            if(s==null||!s.Initialized||s.Find(__instance)==null)return;
            s.RefreshCasualties();if(s.Server)SquadNet.Dirty=true;
        }
    }
    [HarmonyPatch(typeof(UnitPart),"Repair")]
    internal static class DeadRepairPatch
    {private static bool Prefix(UnitPart __instance){var s=__instance.parentUnit==null?null:__instance.parentUnit.GetComponent<Squad>();var m=s==null?null:s.Find(__instance);return m==null||!m.Model.Dead;}}
    [HarmonyPatch(typeof(GroundVehicle),"ContactDustParticles")]
    internal static class DustPatch{private static bool Prefix(GroundVehicle __instance){return __instance.GetComponent<Squad>()==null;}}
    [HarmonyPatch(typeof(GroundVehicle),"SpawnWreckage")]
    internal static class WreckPatch{private static bool Prefix(GroundVehicle __instance){return __instance.GetComponent<Squad>()==null;}}
    [HarmonyPatch(typeof(Unit),"GetPrefabMass")]
    internal static class SquadPrefabMassPatch
    {private static bool Prefix(Unit __instance,ref float __result){if(__instance.GetComponent<Squad>()==null)return true;__result=__instance.definition.mass;return false;}}
    [HarmonyPatch(typeof(GroundVehicle),"AirdropSequence")]
    internal static class SquadAirdropPatch
    {private static bool Prefix(GroundVehicle __instance,ref Cysharp.Threading.Tasks.UniTask __result){if(__instance.GetComponent<Squad>()==null)return true;__result=Cysharp.Threading.Tasks.UniTask.CompletedTask;return false;}}
    [HarmonyPatch(typeof(Gun),"Fire")]
    internal static class RifleFirePatch
    {private static bool Prefix(Gun __instance){var s=__instance.attachedUnit==null?null:__instance.attachedUnit.GetComponent<Squad>();return s==null||s.CanFire(__instance);}}
    [HarmonyPatch(typeof(MissileLauncher),"Fire")]
    internal static class MissileFirePatch
    {private static bool Prefix(MissileLauncher __instance){var s=__instance.attachedUnit==null?null:__instance.attachedUnit.GetComponent<Squad>();return s==null||s.CanFire(__instance);}}
    [HarmonyPatch(typeof(MissileLauncher),"Reload")]
    internal static class FiniteMissilePatch
    {
        private static bool Prefix(MissileLauncher __instance,ref Cysharp.Threading.Tasks.UniTask __result)
        {if(__instance.attachedUnit==null||__instance.attachedUnit.GetComponent<Squad>()==null&&__instance.attachedUnit.GetComponent<FieldWeapon>()==null)return true;__result=Cysharp.Threading.Tasks.UniTask.CompletedTask;return false;}
    }
    [HarmonyPatch(typeof(MissileLauncher),"Rearm")]
    internal static class FiniteMissileRearm
    {
        private static readonly System.Reflection.MethodInfo reportReloading=
            AccessTools.Method(typeof(Weapon),"ReportReloading");

        private static bool Prefix(MissileLauncher __instance,int __0,WeaponStation __1)
        {
            var squad=__instance.attachedUnit==null?null:__instance.attachedUnit.GetComponent<Squad>();
            if(squad==null&&__instance.attachedUnit?.GetComponent<FieldWeapon>()==null)return true;
            __instance.ammo=Mathf.Clamp(__instance.ammo+Mathf.Max(0,__0),0,__instance.GetFullAmmo());
            __instance.SetWeaponStation(__1);
            reportReloading?.Invoke(__instance,new object[]{false});
            __1?.AccountAmmo();
            __1?.Updated();
            if(squad!=null)CombatIdleBudget.WakeNow(squad);
            SquadNet.Dirty=true;
            return false;
        }
    }
    [HarmonyPatch(typeof(Unit),"GetVisibility")]
    internal static class CarriedVisibilityPatch
    {
        // Native firing windows accumulate per weapon. Only cap the observed
        // signature, leaving every native expiry and subtraction intact.
        private static void Prefix(Unit __instance,out float __state)
        {
            var s=__instance.GetComponent<Squad>();
            __state=s==null?float.PositiveInfinity:s.Mode==SquadMode.Carried||!s.Exposed?0f:s.FiringSignatureLimit;
        }
        private static void Postfix(float __state,ref float __result)
        {
            if(__state==0f)__result=0f;
            else if(__result>__state)__result=__state;
        }
    }
    [HarmonyPatch(typeof(Turret),"AssessTargetPriority")]
    internal static class CarriedTargetPatch
    {private static bool Prefix(Turret __instance,Unit __0,ref float __1)
        {
            var targetSquad=__0==null?null:__0.GetComponent<Squad>();
            if(targetSquad!=null&&(targetSquad.Mode==SquadMode.Carried||!targetSquad.Exposed)){__1=0;return false;}
            // The former three member scans captured a new delegate for each
            // candidate. Bind weapon ownership once, then read the live state.
            var member=InfantryTurretIndex.Find(__instance);
            if(member==null)return true;
            var owner=member.Owner;
            bool primary=member.Turret==__instance;
            if(targetSquad==null&&(__0 is Building||__0 is GroundVehicle)&&
                !BuildingDamage.CanDamage(primary?member.Weapon:member.Secondary,__0)){__1=0;return false;}
            if(!primary)return true;
            if(member.Role==Role.Sniper)
            {
                if(targetSquad==null&&!(__0 is Aircraft)){__1=0;return false;}
                if(targetSquad!=null&&!NativeContacts.KnownEnemy(owner.Vehicle.HQ.Value,__0))return false;
            }
            if(Plugin.AircraftTargetPriority?.Value==true&&!(__0 is Aircraft)&&!(__0 is Missile)&&
               AirDefense.HasCannon(owner.Spec,member.Role)&&owner.Vehicle!=null&&owner.Vehicle.HQ.Value!=null&&
               AirDefense.NearbyAircraft(owner,member.Weapon.info.targetRequirements.maxRange)){__1=0;return false;}
            return true;
        }}
}
