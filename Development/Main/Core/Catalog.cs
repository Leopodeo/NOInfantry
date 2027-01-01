using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mirage;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class Catalog
    {
        internal const string Prefix = "LEO_INF_";
        internal const int MaxMembers=12;
        internal static readonly TeamSpec[] Specs = {
            new TeamSpec("RIFLE_SQUAD", "Infantry Rifle Squad", "Six soldiers: squad leader, four riflemen and a light machine gunner. Captures ground and follows normal vehicle orders.", Role.Rifle, Role.Rifle, Role.MachineGun, Role.Rifle, Role.Rifle, Role.Rifle),
            new TeamSpec("AT_SQUAD", "Infantry AT Squad", "Four soldiers with primary rifles: two AT-145 operators and two RPG operators. Finite launcher ammunition.", Role.GuidedAntiTank, Role.GuidedAntiTank, Role.AntiTank, Role.AntiTank),
            new TeamSpec("MG_TEAM", "Infantry Machine Gun Position", "Three-person machine gun team. Deploys a tripod and ammunition box when stationary; packs up to move.", Role.MachineGun, Role.Rifle, Role.Rifle),
            new TeamSpec("MANPADS", "Infantry MANPADS Team", "Two-person short-range air-defence team. Both soldiers carry a primary rifle and a MANPADS launcher; missile targeting is coordinated.", Role.Manpads, Role.Manpads),
            new TeamSpec("RECON", "Infantry Recon Team", "Four light scouts with optical spotting and rifle armament. Uses normal faction target reporting.", Role.Recon, Role.Recon, Role.Recon, Role.Recon),
            new TeamSpec("MORTAR", "Paratrooper Mortar Team", "Five-person airborne mortar support: mortar, two rifle crew, a two-missile MANPADS operator and spotter. Select this or the AA team before deployment.", Role.Mortar,Role.Rifle,Role.Rifle,Role.Manpads,Role.Recon),
            new TeamSpec("STANDARD_SQUAD", "Infantry Squad", "Eight soldiers: two riflemen, two machine gunners, an AT-145 operator, RPG specialist, MANPADS operator and marksman.", Role.Rifle, Role.Rifle, Role.GuidedAntiTank, Role.MachineGun, Role.MachineGun, Role.AntiTank, Role.Manpads, Role.Sniper),
            new TeamSpec("ASSAULT_SQUAD", "Assault Squad", "Eight soldiers with rifles, two heavy machine guns, an AT-145, RPG, HEDP grenade launcher, demolition charges and marksman.", Role.Rifle, Role.Grenadier, Role.MachineGun, Role.MachineGun, Role.GuidedAntiTank, Role.AntiTank, Role.Demolition, Role.Sniper),
            // Append only: preserving indices 0-7 keeps existing saved mission unit identifiers stable.
            // Rescue uses the shared native pilot escort/cargo workflow.
            new TeamSpec("CSAR_SF", "Special Forces Squad", "Eight-person search-and-rescue team with reconnaissance, rifles, HEDP grenades, demolition charges, heavy machine gun, AT-145 and marksman. Use the pickup command to rescue friendly ejected pilots and return them to a friendly base.", Role.Recon, Role.Recon, Role.Grenadier, Role.Rifle, Role.Demolition, Role.MachineGun, Role.GuidedAntiTank, Role.Sniper),
            new TeamSpec("SNIPER_TEAM", "Heavy Sniper Team", "A 20 mm anti-materiel rifle with three-round magazines and a rifle-equipped spotter. Primary precision rifle and spotting equipment.",Role.Sniper,Role.Recon),
            new TeamSpec("PARATROOPER", "Paratrooper Infantry Squad", "Ten HALO/HAHO paratroopers with four 7.62 DMRs and specialist primary carbines, two compact guided AT launchers, two light machine guns, MANPADS, HEDP grenades, a light RPG and demolition charges.",Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.LightMachineGun,Role.LightMachineGun,Role.Manpads,Role.Grenadier,Role.AntiTank,Role.Demolition),
            new TeamSpec("PARA_AA", "Paratrooper AA Team", "Five-person airborne AA support preset with a deployable 23 mm cannon and a MANPADS operator. Select before deployment instead of the mortar team.",Role.MachineGun,Role.Manpads,Role.Rifle,Role.Rifle,Role.Recon),
            new TeamSpec("GROUND_MORTAR", "Mortar Team", "Four soldiers: mortar gunner, spotter, rifleman and MANPADS operator. Sets up when stationary and holds position by default.",Role.Mortar,Role.Recon,Role.Rifle,Role.Manpads),
            new TeamSpec("PARA_AT", "Airborne AT Team", "Six HALO/HAHO ambush specialists: two AT-145 operators, two lightweight guided AT operators, MANPADS and a scout/marksman. Every soldier retains a 7.62 DMR primary and finite airborne ammunition.",Role.GuidedAntiTank,Role.GuidedAntiTank,Role.AntiTank,Role.AntiTank,Role.Manpads,Role.Recon),
            // Append only: existing mission keys, indices and prefab hashes stay stable.
            new TeamSpec("SAR_TEAM", "Search and Rescue Team", "Three rescuers with primary rifles: RPG specialist, MANPADS operator and rifleman. Automatically searches for grounded friendly pilots when rescue is enabled. F7 selects escort-to-base or immediate field rescue; HOLD and explicit map orders take priority.",Role.AntiTank,Role.Manpads,Role.Rifle),
            new TeamSpec("MOTORBIKE", "Motorbike Assault Squad", "Six assault riders: two riflemen, machine gunner, RPG specialist, HEDP grenadier and demolition specialist. Primary guns for everyone; assault ammunition. Up to 100 km/h on journeys over 500 m; instant dismount for combat/stopping. Ramp-only transport,24 troop spaces.",Role.Rifle,Role.Rifle,Role.MachineGun,Role.AntiTank,Role.Grenadier,Role.Demolition),
            new TeamSpec("MOTORBIKE_4", "Motorbike Assault Team (4)", "Four assault riders for the Ibis: rifleman, RPG specialist, HEDP grenadier and demolition specialist. Primary rifles for all. Same 100 km/h riding and instant dismount behavior; ramp-only transport,16 troop spaces.",Role.Rifle,Role.AntiTank,Role.Grenadier,Role.Demolition),
            new TeamSpec("PARA_SUPPLY", "Paratrooper Supply Team", "Six airborne logisticians with carbines, MANPADS and600kg of finite native ammunition supply. HALO/HAHO capable; ground-only rearming within45m.",Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Manpads,Role.Recon),
            new TeamSpec("SUPPLY_TEAM", "Supply Team", "Four soldiers with rifles and400kg finite native ammunition supply. Ground transport only; not parachute-equipped.",Role.Rifle,Role.Rifle,Role.Rifle,Role.Manpads),
            new TeamSpec("PARA_CANNON120", "Paratrooper 120mm Gun Team", "Six airborne soldiers, one 120 mm AT gun, 25 shells and four AT missiles. Indirect fire requires a Field Spotter.",Role.Mortar,Role.Rifle,Role.Rifle,Role.Rifle,Role.Manpads,Role.Recon),
            new TeamSpec("CANNON120", "120mm Gun Team", "Eight-person 120 mm AT team with 25 shells, four AT missiles and MANPADS. Indirect fire requires a Field Spotter. Ground transport only.",Role.Mortar,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.MachineGun,Role.Manpads,Role.Recon),
            new TeamSpec("ENGINEER", "Engineer Squad", "Twelve rifle-equipped engineers carrying 480 construction supplies. Select Build in the native map INF tab to place a project.",Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle,Role.Rifle),
            new TeamSpec("CREWMEN", "Crewman Team", "Three inexpensive trained operators. Each can independently operate a friendly emplacement with faster traverse, acquisition and reload than ordinary infantry.",Role.Rifle,Role.Rifle,Role.Rifle),
            new TeamSpec(GroundTransportEditor.MechanizedSquad, "Mechanized Infantry Squad", "Nine soldiers for APCs: four riflemen, two machine gunners, HEDP grenadier, RPG specialist and AT-145 operator.", Role.Rifle,Role.MachineGun,Role.Rifle,Role.Rifle,Role.MachineGun,Role.Rifle,Role.Grenadier,Role.AntiTank,Role.GuidedAntiTank),
            new TeamSpec(GroundTransportEditor.MechanizedTeam, "Mechanized Infantry Team", "Six soldiers for IFVs: three riflemen, machine gunner, HEDP grenadier and RPG specialist.", Role.Rifle,Role.MachineGun,Role.Rifle,Role.Rifle,Role.Grenadier,Role.AntiTank),
            new TeamSpec("FIELD_SPOTTER", "Field Spotter Team", "Two low-profile observers. Automatically designates visible enemy units for the faction. Enables indirect 120 mm fire on observed targets and points.",Role.Recon,Role.Rifle),
            // Single operators have their own native prefabs on all peers. No hidden or killed squad members.
            new TeamSpec("SOLO_RIFLE","Solo Rifleman","One rifleman.",Role.Rifle),
            new TeamSpec("SOLO_MACHINEGUN","Solo Gunner","One machine gunner.",Role.MachineGun),
            new TeamSpec("SOLO_ANTITANK","Solo RPG","One anti-tank operator.",Role.AntiTank),
            new TeamSpec("SOLO_MANPADS","Solo Air Defence","One MANPADS operator.",Role.Manpads),
            new TeamSpec("SOLO_RECON","Solo Scout","One reconnaissance soldier.",Role.Recon),
            new TeamSpec("SOLO_MORTAR","Solo Mortar","One mortar operator.",Role.Mortar),
            new TeamSpec("SOLO_SNIPER","Solo Sniper","One 20 mm precision rifle operator.",Role.Sniper),
            new TeamSpec("SOLO_GUIDEDANTITANK","Solo Guided AT","One missile operator.",Role.GuidedAntiTank),
            new TeamSpec("SOLO_LIGHTMACHINEGUN","Solo Automatic Rifle","One automatic rifleman.",Role.LightMachineGun),
            new TeamSpec("SOLO_GRENADIER","Solo Grenadier","One grenadier.",Role.Grenadier),
            new TeamSpec("SOLO_DEMOLITION","Solo Demolition","One demolition specialist.",Role.Demolition),
            new TeamSpec(GroundDroneLauncher.TeamKey,"Recon Drone Team","Six scouts carry one drone and a folding rail. Stop on open ground to investigate lost contacts within 15 km. Hold fire prevents launch.",Role.Recon,Role.Recon,Role.Recon,Role.Recon,Role.Recon,Role.Recon),
            new TeamSpec("MOTORBIKE_2","Motorbike Patrol (2)","Two riders with rifles and an RPG. Uses all eight Super Ibis spaces. Select the rear ramp for ground pickup and unloading.",Role.Rifle,Role.AntiTank),
            new TeamSpec("DAVY_CROCKETT","Davy Crockett Launcher Team","Three-person special fire support team. One nuclear round. Requires escalation and an explicit fire mission.",Role.Mortar,Role.Recon,Role.Rifle),
            new TeamSpec("FPV_TEAM","FPV Drone Team","Three operators share four drones and one MANPADS. FPVs scout for the faction. AI can dispatch within 7 km. Hold fire prevents dispatch. BattleSpace adds manual piloting.",Role.Recon,Role.Rifle,Role.Manpads),
            new TeamSpec("GREEN_LIGHT","Green Light Team","Four HAHO / HALO specialists with one nuclear demolition pack (SADM). Requires strategic escalation. Use Demolish on hostile structures.",Role.Demolition,Role.Recon,Role.Recon,Role.Rifle),
            new TeamSpec(FpvSquad.WingKey,"Kestrel Team","Three operators share two fixed-wing drones and one MANPADS. Hold fire prevents dispatch. BattleSpace adds manual piloting.",Role.Recon,Role.Rifle,Role.Manpads)
        };
        internal static readonly List<VehicleDefinition> Definitions = new List<VehicleDefinition>();
        internal static readonly List<WeaponMount> CargoMounts = new List<WeaponMount>();
        private static readonly WeaponMount[] chuteMounts=new WeaponMount[Specs.Length];
        internal static IEnumerable<WeaponMount> InfantryMounts => CargoMounts.Concat(chuteMounts.Where(m=>m!=null));
        internal static WeaponMount MountFor(int index,bool chutes) => chutes&&chuteMounts[index]!=null?chuteMounts[index]:CargoMounts[index];
        internal static int MountIndex(WeaponMount mount,out bool chutes)
        {
            chutes=false;
            if(mount==null)return -1;
            int index=CargoMounts.IndexOf(mount);
            if(index>=0)return index;
            index=Array.IndexOf(chuteMounts,mount);
            chutes=index>=0;
            return index;
        }
        internal static bool InfantryMount(WeaponMount mount) => MountIndex(mount,out _)>=0;
        internal static GameObject Templates;
        internal static int Category = -1;
        internal static bool Ready;
        private static bool constructing;
        internal static bool Is(UnitDefinition d) { return d != null && d.jsonKey != null && d.jsonKey.StartsWith(Prefix, StringComparison.Ordinal); }

        internal static void Build(Encyclopedia e)
        {
            if (constructing) return;
            if (Definitions.Count != 0)
            {
                foreach (var d in Definitions) if (!e.vehicles.Contains(d)) e.vehicles.Add(d);
                foreach (var m in InfantryMounts) if (!e.weaponMounts.Contains(m)) e.weaponMounts.Add(m);
                FieldEmplacements.Build(e,e.vehicles.First(x=>x.name=="UGV1_grenade"));
                InfantryProjectiles.Build(e);
                LightGuidedLauncher.Build(e,null);
                return;
            }
            constructing = true;
            var created = new List<VehicleDefinition>();
            try
            {
                ModelAssets.Init();CannonPresentation.FindNative(e);HmgPresentation.FindNative(e);
                var chassis = e.vehicles.First(x => x.name == "UGV1_grenade");
                var rifleTurret = chassis.unitPrefab.GetComponentInChildren<Turret>(true);
                var atDefinition = e.buildings.First(x => x.name == "Emplacement1_ATGM");
                var aaDefinition = e.buildings.First(x => x.name == "Emplacement1_MANPADS");
                var atTurret = atDefinition.unitPrefab.GetComponentInChildren<Turret>(true);
                var aaTurret = aaDefinition.unitPrefab.GetComponentInChildren<Turret>(true);
                if (rifleTurret == null || atTurret == null || aaTurret == null) throw new Exception("Required native weapon turrets were not found.");
                Templates = new GameObject("NO Infantry templates"); Templates.SetActive(false); Object.DontDestroyOnLoad(Templates);
                InfantryProjectiles.Build(e);
                LightGuidedLauncher.Build(e,atTurret.GetComponentInChildren<MissileLauncher>(true));
                Category = e.vehicleTypes.FindIndex(x => x.typeName == "Infantry");
                if (Category < 0) { Category = e.vehicleTypes.Count; e.vehicleTypes.Add(new Encyclopedia.UnitType { typeName = "Infantry", typeSprite = ModelAssets.Icon }); }
                for (int i = 0; i < Specs.Length; i++)
                    created.Add(BuildTeam(chassis, rifleTurret, atTurret, aaTurret, Specs[i], i));
                // Select an ordinary cargo donor even when a mod registers an
                // event or disabled vehicle mount before the stock aircraft.
                var cargoSeed = e.weaponMounts.First(x => x && x.IsAllowed(false) && x.info &&
                    !x.info.nuclear && !x.info.strategic && x.prefab && x.prefab.GetComponentInChildren<MountedUnit>(true));
                for (int i = 0; i < created.Count; i++)
                {
                    CargoMounts.Add(BuildCargo(cargoSeed,created[i],Specs[i]));
                    if(!ParachutePlan.Capable(Specs[i])&&!Motorbikes.Is(Specs[i])&&!SupportTeams.GroundOnly(Specs[i]))chuteMounts[i]=BuildCargo(cargoSeed,created[i],Specs[i],true);
                }
                Definitions.AddRange(created); e.vehicles.AddRange(created); e.weaponMounts.AddRange(InfantryMounts);
                try{FieldEmplacements.Build(e,chassis);}catch(Exception fieldError){Plugin.Log.LogError("Field gun unavailable; existing infantry retained: "+fieldError);}
                foreach (var a in e.aircraft)if(HelicopterTransport.Seats(a)==0&&Transport.Supported(a)&&!KarTransport.Is(a)&&!CompactAirTransport.Is(a))InjectTransport(a);
                Plugin.Log.LogInfo("Registered "+Specs.Length+" infantry types in dedicated Infantry category " + Category + ".");
            }
            catch (Exception ex)
            {
                foreach (var d in created) e.vehicles.Remove(d);
                foreach (var m in InfantryMounts) e.weaponMounts.Remove(m);
                Definitions.Clear(); CargoMounts.Clear(); Array.Clear(chuteMounts,0,chuteMounts.Length);
                Plugin.Log.LogError("Infantry catalogue construction failed: " + ex);
            }
            finally { constructing = false; }
        }

        internal static void InjectTransport(AircraftDefinition a)
        {
            var manager=a.unitPrefab.GetComponent<Aircraft>().weaponManager;int bays=0;
            if(MercatorCompatibility.Is(a)&&!manager.hardpointSets.Any(MercatorCompatibility.MainBay))
            {
                Plugin.Log.LogWarning("Mercator infantry registration skipped because its native cargo ramp was unavailable.");
                return;
            }
            foreach(var set in manager.hardpointSets)
            {
                if(!set.weaponOptions.Any(m=>m!=null&&(m.Cargo||m.Troops)))continue;
                foreach(var mount in InfantryMounts)if(!set.weaponOptions.Contains(mount))set.weaponOptions.Add(mount);
                bays++;
            }
            if(bays==0)throw new Exception("No cargo-compatible hardpoint set on "+a.unitName);
            CargoConfiguration.Extend(a);
            Plugin.Log.LogInfo("Transport loadout: "+a.unitName+", infantry enabled in "+bays+" cargo hardpoint sets.");
        }

        private static VehicleDefinition BuildTeam(VehicleDefinition chassis, Turret rifle, Turret at, Turret aa, TeamSpec spec, int index)
        {
            var d = Object.Instantiate(chassis);
            d.name = d.jsonKey = Prefix + spec.Key;
            d.unitName = d.bogeyName = d.code = spec.Name; d.description = spec.Description;
            d.WorkshopTag = "Infantry";
            d.vehicleType = (VehicleType)Category;
            d.length = spec.Members.Length > 6 ? 7.0f : spec.Members.Length > 4 ? 5.2f : 3.6f; d.width = 4.2f; d.height = 1.82f;
            d.spawnOffset = new Vector3(0, 0.09f, 0); d.mass = spec.Members.Length * (Motorbikes.Is(spec)?210f:95f) + 1f + SupportTeams.ExtraMass(spec);
            // Nuclear Option stores unit value in MILLIONS of dollars, not dollars.
            // $12,000 = 0.012f, $3,500 = 0.0035f, $1,500 = 0.0015f.
            d.manpower = spec.Members.Length;
            d.value = Economy.SquadPrice(index);
            d.armorTier = 0; d.damageTolerance = spec.Members.Length; d.captureCapacity = 0;
            d.captureStrength = spec.Members.Length; d.captureDefense = spec.Members.Length;
            d.CanSlingLoad = false;
            d.radarSize = InfantryVisibility.Radar(spec);
            d.visibleRange = InfantryVisibility.Optical(spec);
            d.iconRange = 3500f;
            d.friendlyIcon = d.hostileIcon = d.mapIcon = ModelAssets.IconFor(index);
            d.iconSize = 0.9f; d.mapIconSize = 0.85f; d.IsObstacle = true;
            d.typeIdentity = new TypeIdentity(1f, 0, 0, 0, 0);
            d.roleIdentity = new RoleIdentity { antiSurface = spec.Key == "STANDARD_SQUAD" || spec.Key == "ASSAULT_SQUAD" || spec.Key == "AT_SQUAD" || spec.Key == "PARA_AT" || GroundTransportEditor.Mechanized(spec) || spec.HasMortar ? 1f : 0.15f, antiAir = spec.Key == "PARA_AA" ? 1f : spec.Key == "STANDARD_SQUAD" || spec.Key == "MANPADS" || spec.Key == "GROUND_MORTAR" ? 0.8f : 0 };
            var prefab = Object.Instantiate(chassis.unitPrefab, Templates.transform, false);
            prefab.name = d.name; prefab.SetActive(true); d.unitPrefab = prefab;
            var v = prefab.GetComponent<GroundVehicle>(); v.definition = d; v.MapUniqueName = ""; v.MapHQ = null; v.MapAirbase = null;
            // Drone teams have independent, stable identities on both peers.
            // Keep the index-based IDs of the original squad catalogue intact.
            prefab.GetComponent<NetworkIdentity>().PrefabHash = SquadHash(spec.Key,index);
            foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            foreach (var lod in prefab.GetComponentsInChildren<LODGroup>(true)) Object.DestroyImmediate(lod);
            foreach (var collider in prefab.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(collider);
            foreach (var ps in prefab.GetComponentsInChildren<ParticleSystem>(true)) { var em = ps.emission; em.enabled = false; }
            foreach (var sourceName in new[] { "engineIdleSound", "engineDriveSound" })
            { var source = F.Get<AudioSource>(v, sourceName); if (source != null) { source.mute = true; source.playOnAwake = false; } F.Set(v, sourceName, null); }
            F.Set(v, "wheels", new GameObject[0]); F.Set(v, "tracks", null); F.Set(v, "wreckage", null);
            // Deployment is controlled per squad; the stock UGV parachute would carry a vehicle frame.
            F.Set(v, "parachuteSystem", null);
            F.Set(v, "topSpeedOnroad", Plugin.MoveSpeed.Value); F.Set(v, "topSpeedOffroad", Plugin.MoveSpeed.Value);
            F.Set(v, "acceleration", 2.3f); F.Set(v, "suspensionTravel", 0.14f);
            F.Set(v, "springRate", d.mass * 150f); F.Set(v, "dampingRate", d.mass * 18f);
            F.Set(v, "frictionCoef", 0.8f); F.Set(v, "obstacleTopTransform", null);
            var originalTurrets = prefab.GetComponentsInChildren<Turret>(true);
            foreach (var old in originalTurrets) old.gameObject.SetActive(false);
            foreach (var p in prefab.GetComponentsInChildren<UnitPart>(true))
            {
                p.parentUnit = v; p.mass = 1f;
                CleanPart(p, 1000000f); F.Set(p, "criticalPart", false);
            }
            var railCollider = prefab.AddComponent<BoxCollider>();
            railCollider.center = new Vector3(0, -0.2f, 0); railCollider.size = new Vector3(0.2f, 0.08f, 0.2f); railCollider.isTrigger = true;
            var rb = prefab.GetComponentInChildren<Rigidbody>(true);
            rb.mass = d.mass; rb.centerOfMass = new Vector3(0, 0.75f, 0);
            rb.constraints |= RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var squad = prefab.AddComponent<Squad>(); squad.Vehicle = v; squad.SpecIndex = index;
            if(spec.Key==GroundDroneLauncher.TeamKey || spec.Key=="RECON" || spec.Key=="CSAR_SF" || spec.Key=="FIELD_SPOTTER")foreach(var detector in prefab.GetComponentsInChildren<TargetDetector>(true))
            {F.Set(detector,"visualRange",Mathf.Max(F.Get<float>(detector,"visualRange"),3500f));F.Set(detector,"magnification",2f);}
            foreach(var inheritedRadar in prefab.GetComponentsInChildren<Radar>(true)) Object.DestroyImmediate(inheritedRadar);
            if(ReconGSR.Eligible(spec.Key))prefab.AddComponent<ReconGSR>();
            squad.Members = new Member[spec.Members.Length];
            for (int i = 0; i < spec.Members.Length; i++)
            {
                Role role = spec.Members[i];
                var bodyObject = new GameObject("Soldier " + (i + 1) + " - " + role);
                bodyObject.transform.SetParent(prefab.transform, false);
                bodyObject.transform.localPosition = spec.Key==GroundDroneLauncher.TeamKey?DroneRailArt.CarrySlot(i):Formation(i,spec.Members.Length);
                var part = bodyObject.AddComponent<UnitPart>(); part.parentUnit = v; part.mass = (Motorbikes.Is(spec)?210f:95f)+SupportTeams.ExtraMass(spec)/spec.Members.Length; CleanPart(part, 1f);
                // Only the soldier's piercing resistance changes. At full impact a
                // 62-point HMG round can incapacitate an exposed 100 HP soldier,
                // while 18-point rifle hits still need several connections.
                part.GetArmorProperties().pierceTolerance = .4f;
                // UnitPart.ApplyDamage iterates this list before raising its
                // damage event, even when the member has no damage renderer.
                F.Set(part, "damageMaterial", new DamageMaterial());
                F.Set(part, "criticalPart", false); F.Set(part, "structuralThreshold", -100000f); F.Set(part, "integrityThreshold", 0f);
                var hitbox = bodyObject.AddComponent<CapsuleCollider>(); hitbox.height = 1.8f; hitbox.radius = 0.24f; hitbox.center = new Vector3(0, 0.9f, 0);
                bool autocannon=AirDefense.HasCannon(spec,role);
                var seed = rifle;
                var turretObject = Object.Instantiate(seed.gameObject, bodyObject.transform, false);
                turretObject.name = "Infantry weapon"; turretObject.SetActive(true);
                foreach (var c in turretObject.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                foreach (var r in turretObject.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                var turret = turretObject.GetComponent<Turret>();
                turret.transform.localPosition = role==Role.Mortar?new Vector3(0,.15f,.75f):new Vector3(0,autocannon?.99f:1.3f,0); turret.transform.localRotation = Quaternion.identity; turret.transform.localScale = Vector3.one;
                F.Set(turret, "attachedUnit", v); F.Set(turret, "criticalParts", new[] { part });
                F.Set(turret, "targetDetectors", new List<TargetDetector>());
                F.Set(turret, "targetAcquisitionMode", Enum.ToObject(AccessTools.Field(typeof(Turret), "targetAcquisitionMode").FieldType, 3));
                F.Set(turret, "traverseRange", 360f); F.Set(turret, "traverseRate", 120f);
                F.Set(turret, "elevationRate", 90f); F.Set(turret, "minElevation", role == Role.Mortar ? 25f : -25f); F.Set(turret, "maxElevation", role == Role.Mortar ? 89f : 65f);
                F.Set(turret, "onlyDefensive", false); F.Set(turret, "targetAssessmentInterval", 0.8f + i * 0.11f);
                var elevation = F.Get<Transform>(turret, "elevationTransform");
                if (elevation == null) elevation = turret.transform;
                if (elevation != turret.transform) { elevation.position = turret.transform.position; elevation.localRotation = Quaternion.identity; elevation.localScale = Vector3.one; }
                var weapons = turretObject.GetComponentsInChildren<Weapon>(true);
                foreach (var w in weapons) w.attachedUnit = v;
                // The original native grenade turret can expose more than one
                // Weapon component. Mortar operators MUST own a Gun: selecting a
                // MissileLauncher here makes their mortar silently never fire.
                Weapon weapon = role==Role.Mortar
                    ? (Weapon)weapons.OfType<Gun>().FirstOrDefault()
                    : weapons.FirstOrDefault(w => w is Gun || w is MissileLauncher);
                if(weapon==null)throw new InvalidOperationException("No native Gun available for infantry "+role+" member "+i);
                ConfigureWeapon(weapon, role==Role.AntiTank||role==Role.GuidedAntiTank||role==Role.Manpads?Role.Rifle:role, elevation,spec);
                if(weapon is Gun gun)
                {
                    ParatrooperKits.ConfigurePrimary(spec,role,gun);
                    PrecisionWeapons.Configure(spec,role,gun);
                    if(autocannon)AirDefense.ConfigureCannon(gun,turret,elevation);
                    else if(role!=Role.Mortar)HmgPresentation.ConfigureSmallArms(gun,role==Role.MachineGun);
                }
                foreach (var station in F.Get<WeaponStation[]>(turret, "weaponStations"))
                { station.WeaponInfo = station.Weapons[0].info; station.Turrets = new List<Turret>(); }
                var model = SoldierModel.Build(bodyObject.transform, turret.transform, elevation, role, autocannon || role == Role.Mortar || spec.Key == "MG_TEAM" && role == Role.MachineGun,autocannon);
                squad.Members[i] = new Member { Owner=squad,Part = part, Hitbox = hitbox, Turret = turret, Weapon = weapon, Model = model, Role = role };
            }
            if(spec.Key!=GroundDroneLauncher.TeamKey)ShortAT.Add(squad,rifle,at,aa);
            CombatBalance.Apply(squad);SupportTeams.Apply(squad);
            if(spec.Key==Crockett.Key)Crockett.Fit(squad);
            foreach(var member in squad.Members)
            {
                member.Weapon.info.visibilityWhenFired=InfantryVisibility.Firing(spec);
                if(member.Secondary!=null)member.Secondary.info.visibilityWhenFired=InfantryVisibility.Firing(spec);
            }
            return d;
        }

        private static readonly Vector3[] staggeredFormation={new Vector3(.1f,0,3),new Vector3(-1.6f,0,1.5f),new Vector3(1.5f,0,.75f),new Vector3(-.4f,0,.2f),new Vector3(1.85f,0,-.9f),new Vector3(-1.75f,0,-1.25f),new Vector3(.7f,0,-2.2f),new Vector3(-.55f,0,-3.2f)};
        // One ground-formation policy for every squad role and transport release.
        // Compact cabin positions are calculated separately by Cabin.Seat().
        // A restart is required because native prefab soldier/hitbox positions are
        // constructed once when the game's catalogue initializes.
        internal static float FormationScale
        {get{return Plugin.FormationSpread==null?2.5f:Mathf.Clamp(Plugin.FormationSpread.Value,1f,3f);}}
        internal static float MinimumAssemblySeparation
        {get{return Mathf.Max(1.2f,FormationScale*1.25f);}}
        private static Vector3 FormationBase(int i){return i<staggeredFormation.Length?staggeredFormation[i]:i==8?new Vector3(-1.85f,0,-4.3f):i==9?new Vector3(1.5f,0,-4.8f):i==10?new Vector3(-.7f,0,-5.7f):new Vector3(1.8f,0,-6.3f);}
        internal static Vector3 Formation(int i,int count=8)
        {
            count=Mathf.Clamp(count,1,MaxMembers);Vector3 center=Vector3.zero;
            for(int j=0;j<count;j++)center+=FormationBase(j);
            return (FormationBase(Mathf.Clamp(i,0,count-1))-center/count)*FormationScale;
        }
        internal static void CleanPart(UnitPart part, float tolerance)
        {
            F.Set(part, "baseMass", part.mass);
            F.Set(part, "armorProperties", new ArmorProperties { pierceTolerance = tolerance, blastTolerance = tolerance, fireTolerance = tolerance, overpressureLimit = 1800f });
            F.Set(part, "damageEffects", new List<DamageEffect>()); F.Set(part, "disintegrationEffects", new GameObject[0]);
            F.Set(part, "disintegrateObjects", new GameObject[0]); F.Set(part, "damageMaterial", null);
        }
        internal static void AttachNativeMuzzleParticles(Gun gun,Transform muzzle,float scale)
        {
            var flashes=F.Get<ParticleSystem[]>(gun,"muzzleParticles");
            if(flashes==null)return;
            foreach(var flash in flashes)
            {
                if(flash==null)continue;
                flash.transform.SetParent(muzzle,false);
                flash.transform.localPosition=Vector3.zero;
                flash.transform.localScale=Vector3.one*scale;
                foreach(var renderer in flash.GetComponentsInChildren<Renderer>(true))
                    renderer.enabled=true;
            }
        }

        private static void ConfigureWeapon(Weapon weapon, Role role, Transform elevation,TeamSpec spec)
        {
            var info = Object.Instantiate(weapon.info); weapon.info = info;info.visibilityWhenFired=Plugin.FiringVisibility.Value;
            var muzzle = new GameObject("Infantry muzzle").transform; muzzle.SetParent(elevation, false); muzzle.localPosition = role==Role.Mortar?new Vector3(0,0,1f):new Vector3(0.12f,0,.85f);
            var gun = weapon as Gun;
            if (gun != null)
            {
                bool mg = role == Role.MachineGun;
                bool mortar = role == Role.Mortar;
                bool heavyMortar=mortar&&Plugin.ExperimentalHeavyMortar.Value;
                bool sniper = role == Role.Sniper;
                info.name = info.weaponName = heavyMortar ? (Plugin.GuidedMortarShells.Value?"Infantry 120 mm mortar":"Infantry 120 mm mortar (ballistic)") : mortar ? "Infantry 81 mm mortar" : mg ? "Infantry 12.7 mm HMG" : sniper ? "Infantry 20 mm precision rifle" : "Infantry 7.62 mm rifle"; info.shortName = heavyMortar ? "120mm" : mortar ? "81mm" : mg ? "12.7" : sniper ? "20 mm" : "7.62";
                info.gun = true; info.blastDamage = (heavyMortar ? 165f : mortar ? 90f : 0)* (mortar?Plugin.MortarBlastMultiplier.Value:1f); info.pierceDamage = (heavyMortar ? 45f : mortar ? 25f : sniper ? 72f : mg ? 62f : 18f)*(mortar?Plugin.MortarBlastMultiplier.Value:1f); info.muzzleVelocity = mortar ? MortarBallistics.MaximumSpeed(heavyMortar) : mg ? 890f : sniper ? 880f : 830f;
                if(mortar){info.dragCoef=0;if(Plugin.GuidedMortarShells.Value){info.blastDamage=(heavyMortar?7f:3.5f)*Plugin.MortarBlastMultiplier.Value;info.pierceDamage=(heavyMortar?800f:400f)*Plugin.MortarBlastMultiplier.Value;}}
                info.gravMult = 1; info.armorTierEffectiveness = mg || sniper ? 1 : 0; info.massPerRound = heavyMortar ? 14f : mortar ? 3.5f : mg || sniper ? 0.115f : 0.024f;
                // Native currency is millions of USD; keep unit/cargo prices independent.
                info.costPerRound = Economy.Dollars(heavyMortar ? 450 : mortar ? 100 : mg ? 7 : 2); info.visibilityWhenFired = Plugin.FiringVisibility.Value; info.fireInterval = heavyMortar ? 9f/Plugin.MortarRateMultiplier.Value : mortar ? 5f/Plugin.MortarRateMultiplier.Value : sniper ? 3f : mg ? .1333333f : 0.16f;
                info.effectiveness = new RoleIdentity { antiSurface = 1, antiAir = mortar ? 0 : mg ? .8f : sniper ? .30f : .24f };
                info.targetRequirements = new TargetRequirements { lineOfSight = !mortar, minAltitude = -10000, maxAltitude = 10000, maxSpeed = 1000, maxRange = heavyMortar ? Mathf.Max(3000f,Plugin.MortarRange.Value) : mortar ? Plugin.MortarRange.Value : sniper ? 2700f : mg ? Plugin.MGRange.Value : Plugin.RifleRange.Value };
                F.Set(gun, "guidedProjectile", mortar&&Plugin.GuidedMortarShells.Value?(heavyMortar?InfantryProjectiles.HeavyMortar:InfantryProjectiles.Mortar):null); F.Set(gun, "proximityTimer", false); F.Set(gun, "startLoaded", true);
                F.Set(gun, "magazineCapacity", mortar ? 1 : mg ? Plugin.MGMagazineSize.Value : Plugin.RifleMagazineSize.Value);
                F.Set(gun, "magazines", mortar ? CombatBalance.SupportRounds(spec)-1 : mg ? Plugin.MGMagazines.Value : Plugin.RifleMagazines.Value);
                // A native ammo truck can only replenish a weapon the game flags as rearmable.
                // This is the live mortar Gun, not the protected aircraft infantry cargo item.
                gun.Rearmable=true;
                // Infantry guns are simulated by the host. Use the native
                // authority mode so observer peers only render their bullets.
                gun.ForceServerAuthority=true;
                F.Set(gun, "fireRate", heavyMortar ? 6.7f*Plugin.MortarRateMultiplier.Value : mortar ? 12f*Plugin.MortarRateMultiplier.Value : sniper ? 20f : mg ? 450f : 380f); F.Set(gun, "reloadTime", heavyMortar ? 8f/Plugin.MortarRateMultiplier.Value : mortar ? 4f/Plugin.MortarRateMultiplier.Value : mg ? 6f : 3f);
                F.Set(gun, "bulletSpread", heavyMortar ? 0.003f : mortar ? 0.004f : sniper ? 0.0006f : mg ? 0.0035f : 0.002f); F.Set(gun, "bulletSelfDestruct", heavyMortar ? 75f : mortar ? 55f : 7f);
                // Use the native projectile tracer renderer. Earlier builds had
                // every-third-round 0.12-size tracers that were difficult to see.
                // Mortar shell visuals remain unchanged; small arms are configurable.
                F.Set(gun, "tracerRatio", mortar ? 1 : Plugin.GunTracerEveryNRounds.Value);
                F.Set(gun,"tracerColor",new Color(1f,.72f,.32f,1f));
                F.Set(gun, "tracerSize", mortar ? .55f : Plugin.GunTracerSize.Value); F.Set(gun, "recoilImpulse", mortar ? 2f : 1f); F.Set(gun, "recoilTravel", 0f);
                F.Set(gun, "muzzles", new[] { muzzle });
                AttachNativeMuzzleParticles(gun,muzzle,mortar?.35f:.2f);
                F.Set(gun, "heatEnabled", false);
                F.Set(gun, "ejectionPrefab", null);
                if(!mortar)F.Set(gun, "selfDestructEffect", null);
                F.Set(gun, "volume", 0.32f); F.Set(gun, "pitch", 1.5f);
                gun.velocityInherit=weapon.attachedUnit.GetComponentInChildren<Rigidbody>(true);
            }
            if(gun!=null&&role==Role.AntiTank)ShortAT.Configure(gun,elevation,Plugin.ATMissiles.Value);
            var launcher = weapon as MissileLauncher;
            if (launcher != null)
            {
                launcher.ammo = role == Role.Manpads ? Plugin.AAMissiles.Value : Plugin.ATMissiles.Value;
                F.Set(launcher, "maxAmmo", launcher.ammo); F.Set(launcher, "fireInterval", role == Role.Manpads ? 8f : 10f);
                // FiniteMissilePatch blocks automatic magazine replenishment for infantry.
                F.Set(launcher, "reloadTime", 0f);
                F.Set(launcher, "launchTransforms", new[] { muzzle }); F.Set(launcher, "launchTransform", muzzle);
                F.Set(launcher, "cellColumns", 0); F.Set(launcher, "cellRows", 0); F.Set(launcher, "launchParticles", null);
                var requirements = info.targetRequirements;
                float range=role == Role.Manpads ? Plugin.AARange.Value : Plugin.ATRange.Value;
                requirements.maxRange = requirements.maxRange<=0?range:Mathf.Min(requirements.maxRange,range);
                info.targetRequirements = requirements;
            }
        }

        internal static int SquadHash(string key,int index)
        {
            if(key==FpvSquad.Key)return 1280399604;
            if(key==FpvSquad.WingKey)return 1280399605;
            return 1280198240+index;
        }

        private static WeaponMount BuildCargo(WeaponMount seed, VehicleDefinition definition, TeamSpec spec,bool chutes=false)
        {
            var mount = Object.Instantiate(seed);
            mount.name = mount.jsonKey = definition.jsonKey + (chutes?"_CARGO_CHUTES":"_CARGO");
            mount.mountName = spec.Name+(chutes?" + Chutes":""); mount.Cargo = false; mount.Troops = false; mount.ammo = 1;
            // The infantry envelope guard owns landing and airdrop safety.
            // Fixed mounts may inherit combat-vehicle gear/ground interlocks.
            mount.GearSafety=false; mount.GroundSafety=false;
            mount.emptyCost = 0; mount.emptyMass = 0; mount.mass = definition.mass; mount.emptyDrag = 0; mount.drag = 0;
            var go = new GameObject(mount.name); go.transform.SetParent(Templates.transform, false);
            go.transform.localRotation=seed.prefab.transform.localRotation;
            mount.prefab = go;
            var component = go.AddComponent<MountedUnit>(); component.definition = definition; component.ammo = 1;
            if(chutes)go.AddComponent<ParachuteKitCargo>();
            // Native logistics must not replenish/recreate a living infantry cargo
            // selection. Its squad identity and ammo belong to the existing Unit.
            // Ordinary aircraft guns, missiles and non-infantry cargo are unaffected.
            component.Rearmable = false;
            component.info = Object.Instantiate(seed.info); mount.info = component.info;
            component.info.name = component.info.weaponName = component.info.shortName = mount.mountName;
            component.info.description=spec.Description+" Equipment: "+CombatBalance.Equipment(definition.unitPrefab.GetComponent<Squad>())+". Additional quantities/types are selectable through Infantry Cargo Configuration.";
            if(chutes)component.info.description+=" Equipped with standard parachutes and half the usual ammunition.";
            mount.description=component.info.description;
            component.info.weaponIcon = ModelAssets.CargoFor(Array.IndexOf(Specs,spec));
            // Cargo price must use the SAME millions-based value as the squad definition.
            component.info.fireInterval = Mathf.Max(.1f,component.info.fireInterval);
            component.info.rearmGround = false; component.info.rearmShip = false;
            component.info.cargo = false; component.info.mountedUnit = true; component.info.troops = false; component.info.massPerRound = definition.mass; component.info.costPerRound = definition.value;
            // In native WeaponMount.Initialize a non-null weaponPrefab denotes a Missile.
            component.info.weaponPrefab = null;
            var native = seed.prefab.GetComponentInChildren<MountedUnit>(true);
            foreach (string field in new[] { "railDirection", "railSpeed", "railDelay", "deploySound", "deployVolume", "armorProperties" })
            {
                var f = AccessTools.Field(typeof(MountedUnit), field); f.SetValue(component, f.GetValue(native));
            }
            F.Set(component, "damageEffects", new List<DamageEffect>()); F.Set(component, "hitPoints", 100f);
            F.Set(component, "railSpeed", 3f); F.Set(component, "railLength", 5f);
            // Current authored passengers transfer into the real squad at native release.
            go.AddComponent<CabinPassengers>();
            return mount;
        }
    }

    [HarmonyPatch(typeof(Encyclopedia), "AfterLoad", new Type[] { })]
    internal static class CatalogPatch
    {
        private static void Prefix(Encyclopedia __instance)
        {
            Catalog.Build(__instance);
            Rhib.Register(__instance);
            if(Catalog.Templates==null)return;
            try { GroundDroneLauncher.Install(__instance); }
            catch(Exception error) { Plugin.Log.LogError("MSV drone launchers unavailable: "+error); }
            try { DroneImpact.Install(__instance);ReconDroneAirframe.Install(__instance);ReconDroneRack.Install(__instance); }
            catch(Exception error) { Plugin.Log.LogError("Recon drone pod unavailable: "+error); }
            try { ReconDroneAirframe.InstallFpv(__instance); }
            catch(Exception error) { Plugin.Log.LogError("FPV drone airframe unavailable: "+error); }
            try
            {
                if(FieldStructures.Definitions[0]!=null)
                {
                    SupplyGlideMunition.Install(__instance);
                    SupplyGlideStore.Install(__instance);
                }
            }
            catch(Exception error) { Plugin.Log.LogError("Supply Glide Bomb unavailable: "+error); }
        }
        private static void Postfix(Encyclopedia __instance)
        {
            foreach (var d in Catalog.Definitions) d.mass = d.unitPrefab.GetComponentsInChildren<UnitPart>(true).Sum(p => p.mass);
            Catalog.Ready = Catalog.Definitions.Count == Catalog.Specs.Length && Catalog.Definitions.All(d => Encyclopedia.Lookup.ContainsKey(d.jsonKey));
            ModCompatibility.CatalogueLoaded(__instance);
        }
    }
}
