using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    [BepInPlugin(Id, "NO Infantry", Version)]
    [BepInProcess("NuclearOption.exe")]
    [BepInProcess("NuclearOptionServer")]
    [BepInDependency("PlayableVehicles", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.nikkorap.blueprinter", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Id = "leo.no.infantry";
        public const string Version = "0.9.43";
        internal static ConfigEntry<bool> CabinDefenseEnabled;
        internal static ConfigEntry<float> CabinDefenseRadius;
        public const string VisualsVersion = "0.8.35";
        internal static Plugin Instance;
        internal static ManualLogSource Log;
        internal static ConfigEntry<bool> RecordedReports;
        internal static ConfigEntry<float> StepsGain,ReportGain,ReflectionGain,EquipmentGain,SoldierGain,ClothGain;
        internal static ConfigEntry<bool> IbisHeadModels,IbisBodyModels;
        internal static ConfigEntry<float> MoveSpeed, RifleRange, MGRange, MortarRange, GroundHeight, InfantrySlopeLimit, FormationSpread;
        internal static ConfigEntry<float> GroundCompactScale,GroundSpreadDistance,GroundRecoveryPause;
        internal static ConfigEntry<bool> OrganicFormations;
        internal static ConfigEntry<bool> F6LowUI;
        internal static ConfigEntry<int> BalanceRevision,DefaultDoorMode;
        internal static ConfigEntry<bool> RecommendedBalance,ApplyBalancePreset,ApplyFullDefaults;
        internal static ConfigEntry<float> SquadPriceMultiplier,CarbineRange,LightMGRange,MarksmanRange,LightGuidedRange;
        internal static ConfigEntry<int> GroundGrenades,GroundCharges,HeavySniperMagazines,MarksmanMagazines,AirborneMortarRounds,AirborneAT145Rounds;
        internal static ConfigEntry<float> FormationVariation,IndividualPaceVariation;
        internal static ConfigEntry<bool> RecoverGroundStragglers;
        internal static ConfigEntry<float> GroundStragglerDistance,GroundStragglerDelay;
        internal static ConfigEntry<int> TarantulaSeats, IbisSeats, ChimeraSeats, MercatorSeats, PrimroseSeats, MortarRounds;
        internal static ConfigEntry<bool> ReconRadar;
        internal static ConfigEntry<float> ReconRadarRange;
        internal static ConfigEntry<bool> AllowAIInfantryLoadouts, AllowAIReconDrones;
        internal static ConfigEntry<float> AIHelicopterHahoHeight;
        internal static ConfigEntry<float> GroundDismountVehicles, GroundDismountInfantry, GroundDismountObjective, GroundDismountLookAhead, GroundReboardQuiet;
        // 0.7.49.17: Baseline thresholds retain their old values. New actions have their own settings.
        internal static ConfigEntry<float> GroundDismountMemory, GroundDismountSector,
            GroundDismountSupportRange, GroundDismountExchangeRange, GroundDismountStageFloor,
            GroundDismountOutmatchedRatio, GroundDismountOwnWeapons,
            GroundDismountAirRange, GroundDismountDecisionLock, GroundDismountHoldTimeout,
            GroundDismountManeuverSeconds, GroundDismountManeuverDistance, GroundDismountManualGrace;
        internal static ConfigEntry<bool> MortarManualDefault,CSAREnabled,SFAutoRescueDefault,SARAutoRescueDefault,SARFieldRescueDefault;
        internal static ConfigEntry<bool> GuidedMortarShells, ExperimentalHeavyMortar, AllowAIAircraftInfantry, DoubleFileAirdrop, MortarAutoAcquire, MortarDebug;
        internal static ConfigEntry<KeyCode> TransportKey, CommandMapKey;
        internal static ConfigEntry<KeyboardShortcut> PickupShortcut,AutoDeployShortcut,MortarFireShortcut;
        internal static ConfigEntry<float> OpticalVisibility, FiringVisibility, SpecialFiringIncrease, RadarPerSoldier;
        internal static ConfigEntry<bool> MatchEmplacementRadar;
        internal static ConfigEntry<float> InfantryOpticalMultiplier, SpecialOpticalScale, BaseGuardDensity, FieldSpotterRange, CannonDirectRange;
        internal static ConfigEntry<int> BaseGuardLimit, BaseGuardTotal;
        internal static ConfigEntry<bool> BaseGuardEnabled, BaseGuardNonCapturable, MatchEmplacementVisibility;
        internal static ConfigEntry<float> PhysicalRopeLength;
        internal static ConfigEntry<float> PickupRadius, GroundSpeed, DropAltitude, DropSpeed, ChuteSpeed;
        internal static ConfigEntry<float> HaloAltitude, HaloSpeed, HahoAltitude, HahoSpeed;
        internal static ConfigEntry<KeyboardShortcut> MarkLZShortcut;
        internal static ConfigEntry<float> ATRange, AARange, AnimationDistance, CorpseSeconds;
        internal static ConfigEntry<float> ShortATRange;
        internal static ConfigEntry<int> ShortATRounds,AssaultRPGRounds;
        internal static ConfigEntry<int> ParaCarbineMagazines,ParaLMGBelts,ParaGrenades,ParaRockets,ParaMissiles,ParaCharges,ParaGuidedRounds;
        internal static ConfigEntry<int> GunTracerEveryNRounds;
        internal static ConfigEntry<float> GunTracerSize;
        internal static ConfigEntry<bool> FastRopeEnabled, ProtectInfantryCargoRearm;
        internal static ConfigEntry<bool> AircraftTargetPriority, DistributeLimitedTargets,CombatReactions,AutoUrbanShelter;
        internal static ConfigEntry<float> RopeReleaseInterval;
        internal static ConfigEntry<RotorStyle> DefaultApproach;
        internal static ConfigEntry<float> FastRopeMinHeight, FastRopeMaxHeight, FastRopeHoverSpeed, FastRopeMaxTilt, FastRopeDescentSpeed, FastRopeDoorOffset;
        internal static ConfigEntry<float> GroundExitSpread, RegroupCohesionRadius;
        internal static ConfigEntry<bool> PickupAllNearby;
        internal static ConfigEntry<int> RifleMagazineSize, RifleMagazines, MGMagazineSize, MGMagazines, ATMissiles, AAMissiles;
        internal static ConfigEntry<bool> WalkingAnimation, SeatedIKCorrection, LeaveBodies, AnimatedDismount, AnimatedIbisDismount, IndividualAirdrop, AutonomousObjectives;
        internal static ConfigEntry<float> DismountInterval, DismountSpeed, AirdropPairInterval, AirdropPairSpacing, DeploymentTempo;
        internal static ConfigEntry<float> AirdropPartnerDelay, AirdropWaveJitter, AirdropLateralVariation;
        internal static ConfigEntry<bool> NavigationDiagnostics;
        internal static ConfigEntry<bool> DiagnosticRecorder,IdleCombatBudget,AutoMissionObjectives,AutoEngageNearby,CrashPassengerEjection,InfantryTracerFallback,RocketFireDebug,CSARDiscoveryProbe;
        internal static ConfigEntry<bool> CrashPreDestructionEvacuation;
        internal static ConfigEntry<float> MortarIdlePoll,CrashDamageThreshold;
        internal static ConfigEntry<bool> IdleMaintenanceBudget,OffscreenAnimationBudget;
        internal static ConfigEntry<float> IdleMaintenanceInterval;
        internal static ConfigEntry<float> MortarBlastMultiplier,MortarRateMultiplier,MortarLeadStrength;
        internal static ConfigEntry<bool> RoadNavigation,OpportunisticVehicleEngagement;
        internal static ConfigEntry<float> RoadCorridor,RoadFinalApproach;
        private Harmony patches;
        private ConfigEntry<T> Setting<T>(string group,string key,T value,string label,string description,AcceptableValueBase range=null,bool restart=false,int order=0)
        {
            return Config.Bind(group,key,value,new ConfigDescription(description+(group=="Interface"?" Applies locally during play.":restart?" Restart the game to apply. Match on every multiplayer participant.":" Applies during play. Transport rules are enforced by the host."),range,
                new ConfigurationManagerAttributes{DispName=label+(restart?" [restart]":""),Order=order,ShowRangeAsPercent=false}));
        }

        // Match the native GameManager.PreSetupGame graphics-device check.
        // BepInEx Awake may precede the game setting GameManager.IsHeadless.
        private bool hasLocalPresentation;

        private void Awake()
        {
            Instance = this; Log = Logger;
            BundledMissionInstaller.Install(Path.GetDirectoryName(Info.Location), Application.persistentDataPath, message => Log.LogInfo(message), message => Log.LogWarning(message));
            string previousConfig=File.Exists(Config.ConfigFilePath)?File.ReadAllText(Config.ConfigFilePath):"";
            bool keepPreviousBalance=CombatBalance.PreserveExisting(previousConfig);
            bool existingSettings=CombatBalance.HasSettings(previousConfig);
            RecommendedBalance=Setting("Combat Balance","RecommendedCombatBalance",true,"Use recommended combat balance","New installs use role-based prices, exact total magazine counts, ground/airborne support budgets and limited heavy sniper magazines. Existing configurations stay on the legacy profile until you opt in. Gameplay catalogue changes require restart.",null,true,100);
            if(keepPreviousBalance){RecommendedBalance.Value=false;Log.LogInfo("Existing infantry configuration detected: preserved legacy balance and all saved settings. Opt into Combat Balance in F1.");}
            BalanceRevision=Config.Bind("Compatibility","BalanceDefaultsRevision",2,new ConfigDescription("Managed balance schema; preserve existing profile semantics.",null,new ConfigurationManagerAttributes{Browsable=false}));
            if(existingSettings&&!previousConfig.Contains("BalanceDefaultsRevision"))BalanceRevision.Value=1;
            MarksmanRange=Setting("Combat Balance","GroundMarksmanRange",2500f,"Ground marksman range (m)","Agreed profile: embedded squad DMR maximum range.",new AcceptableValueRange<float>(500,2700),true);
            LightGuidedRange=Setting("Combat Balance","LightGuidedATRange",300f,"Light guided AT range (m)","Agreed profile: L-ATGM maximum acquisition and firing range. Native minimum range and guidance still apply.",new AcceptableValueRange<float>(100,1200),true);
            CabinDefenseEnabled=Setting("Transport","AutomaticDoorGunners",true,"Automatic door gunners","With gear down, ready infantry at usable exits during nearby contact. Host controls this setting.");
            CabinDefenseRadius=Setting("Transport","DoorGunnerRadius",800f,"Door gunner alert range (m)","Nearby reported hostiles trigger readiness. Weapon ranges still apply.",new AcceptableValueRange<float>(100f,1800f));
            DefaultDoorMode=Setting("Transport","DefaultTransportDoors",4,"Default transport exits","4 all supported exits; 0 ramp; 1 left; 2 right; 3 both sides. -1 retains legacy per-operation defaults. Explicit F6/F7 door selections take priority; blocked cargo routes and fixed-wing restrictions remain.",new AcceptableValueRange<int>(-1,4));
            if(existingSettings&&!previousConfig.Contains("DefaultTransportDoors"))DefaultDoorMode.Value=-1;
            ApplyFullDefaults=Setting("Combat Balance","ApplyAllAgreedDefaults",false,"Apply ALL agreed defaults once","Explicit opt-in: back up and reset this mod's settings to the agreed new-install defaults, INCLUDING cargo capacities, UI, debug settings and keybinds. Turns itself off. Restart afterward.");
            SquadPriceMultiplier=Setting("Combat Balance","SquadPriceMultiplier",1f,"Infantry price multiplier","Scales infantry definitions and matching cargo prices only. Does not change other vehicles or aircraft.",new AcceptableValueRange<float>(.25f,4f),true,90);
            GroundGrenades=Setting("Combat Balance","GroundGrenadeRounds",24,"Ground HEDP rounds per grenadier","Recommended profile: ground Assault/Special Forces supply; airborne supply remains in Paratrooper Ammunition.",new AcceptableValueRange<int>(1,30),true,80);
            GroundCharges=Setting("Combat Balance","GroundDemolitionCharges",8,"Ground charges per specialist","Recommended profile: ground demolition supply; airborne teams retain their separate lighter inventory.",new AcceptableValueRange<int>(0,20),true,75);
            HeavySniperMagazines=Setting("Combat Balance","HeavySniperMagazines",6,"20 mm magazines (3 rounds each)","Total 20 mm magazines including the one loaded. The dedicated team retains precision optics.",new AcceptableValueRange<int>(1,20),true,70);
            MarksmanMagazines=Setting("Combat Balance","MarksmanMagazines",5,"Ground DMR magazines (20 rounds each)","Recommended profile: embedded squad marksmen; airborne DMRs use Paratrooper Ammunition instead.",new AcceptableValueRange<int>(1,20),true,65);
            AirborneMortarRounds=Setting("Combat Balance","AirborneMortarRounds",20,"Airborne mortar shell supply","Recommended profile: lighter five-person airborne support inventory. Ground mortars use MortarRounds.",new AcceptableValueRange<int>(4,60),true,60);
            AirborneAT145Rounds=Setting("Combat Balance","AirborneAT145Rounds",4,"Airborne AT-145 rounds per operator","Recommended profile: finite AT-145 supply in the six-person airborne AT team. Light guided launchers use their existing separate setting.",new AcceptableValueRange<int>(1,8),true,55);
            CarbineRange=Setting("Combat Balance","AirborneCarbineRange",750f,"Airborne carbine range (m)","Recommended profile: lightweight native 5.56 carbine. Existing range-based accuracy falloff still applies.",new AcceptableValueRange<float>(300,1200),true,50);
            LightMGRange=Setting("Combat Balance","AirborneLightMGRange",1100f,"Airborne light MG range (m)","Recommended profile: light support gun range, with native bullet travel and range-dependent spread.",new AcceptableValueRange<float>(400,1400),true,45);
            ApplyBalancePreset=Setting("Combat Balance","ApplyRecommendedDefaults",false,"Apply recommended weapon defaults once","Enable once to adopt the recommended combat profile and its weapon settings; this switches itself off after saving. Restart afterward. Preserves transport capacity, navigation, interface, rescue and keybind settings.",null,false,40);
            F6LowUI=Setting("Interface","F6LowUIMode",false,"F6 low UI mode","Local interface preference: show common transport controls in a shorter panel. SHOW ADVANCED reveals manual doors, readiness, tempo, full manifest and diagnostics; LOW UI MODE returns to the compact controls.");
            Log.LogInfo("NO Infantry "+Version+": initializing. Native map orders and automatic dig-in enabled.");
            gameObject.AddComponent<InfantryTracerVisuals>();
            SFAutoRescueDefault=Setting("CSAR","SpecialForcesAutoRescueDefault",false,"Special Forces automatic rescue default","New Special Forces act as normal troops unless enabled. F7 toggles individual teams to seek the nearest grounded friendly pilot, escort and board through real cargo. Explicit map orders take priority.");
            SARAutoRescueDefault=Setting("CSAR","SARAutoRescueDefault",true,"SAR team automatic rescue default","New three-person SAR teams search for friendly grounded pilots. F7 can switch each rescue-capable team between rescue and normal troop behavior; explicit map orders and HOLD take priority.");
            SARFieldRescueDefault=Setting("CSAR","SARFieldRescueDefault",true,"SAR team field rescue default","For newly spawned three-person SAR teams, complete rescue when the team reaches the pilot instead of escorting aboard and returning to base. F7 changes this per SAR or Special Forces team. Existing Special Forces keep transport-to-base mode by default.");
            CSAREnabled=Setting("CSAR","EnablePilotRescue",true,"Pilot rescue and safe return","Enable Special Forces escort of grounded friendly pilots. In F7 switch a Special Forces squad to active rescue; it reaches the pilot and escorts them into a landed friendly transport with free seats. Return to a friendly base for native rescue credit. Enemy capture remains unchanged.");
            CSARDiscoveryProbe = Setting("CSAR","NativePilotDiscoveryOnExport",true,"Inspect native pilot rescue API during F6 export","Read-only discovery: when you export F6 diagnostics in a mission, list native pilot prefab components and rescue/capture method signatures. No pilot movement, capture, rescue, or scoring changes. Disabling removes the additional diagnostic section.");
            DiagnosticRecorder = Setting("Diagnostics","EventRecorder",true,"Record bounded infantry debug events","Keep a short in-memory timeline of critical mode changes, blocked members, objectives and crash events. No per-frame disk writes. Export from F6.");
            IdleCombatBudget = Setting("Performance","IdleCombatBudget",true,"Idle squad combat sensor budget","Disable expensive native infantry turret AI scans while stationary and no hostile units are within weapon range; wake automatically when a threat approaches.");
            IdleMaintenanceBudget=Setting("Performance","IdleMaintenanceBudget",true,"Settled squad maintenance budget","Reduce grounded, settled, threat-free squad maintenance and suspend loaded idle guns. Orders and damage wake immediately; native reloads and sensors remain active.");
            IdleMaintenanceInterval=Setting("Performance","IdleMaintenanceInterval",.5f,"Idle maintenance interval (s)","Low-frequency maintenance for settled threat-free squads; staggered to avoid one-frame bursts.",new AcceptableValueRange<float>(.15f,1f));
            OffscreenAnimationBudget=Setting("Performance","OffscreenAnimationBudget",true,"Skip offscreen infantry pose work","Cull explicit bone sampling outside the main camera view; also reduce pose updates for settled idle troops. Damage, transforms and hitboxes remain active.");
            MortarBlastMultiplier = Setting("Weapons","MortarBlastMultiplier",2f,"Mortar explosive damage multiplier","Multiplies mortar blast and armor-piercing damage for fresh infantry mortar weapons. Does not alter existing loaded shells. Applies after restart.",new AcceptableValueRange<float>(1f,4f),true);
            MortarRateMultiplier = Setting("Weapons","MortarRateMultiplier",2f,"Mortar fire rate multiplier","Reduces mortar firing/reload intervals for newly spawned squads. Native gun reload and station logic remain authoritative. Restart required.",new AcceptableValueRange<float>(1f,4f),true);
            MortarLeadStrength = Setting("Weapons","MortarLeadStrength",1f,"Mortar moving-target lead","0 disables predictive lead, 1 applies full calculated lead. Uses observed or Rigidbody velocity and a ballistic time-of-flight estimate; not guided shells.",new AcceptableValueRange<float>(0f,1.5f));
            MortarIdlePoll = Setting("Performance","MortarIdlePollSeconds",3f,"Idle mortar poll interval (s)","Bound CPU work for assault/mortar squads without a target.",new AcceptableValueRange<float>(1f,8f));
            AutoMissionObjectives = Setting("Navigation","AcquireActiveMissionObjectives",true,"Acquire active mission objectives","Autonomous infantry seeks active mission-authored ground capture/reach objectives via safe reflection. Unknown mission formats fail closed; no phantom destinations.");
            AutoEngageNearby = Setting("Navigation","AdvanceTowardNearbyGroundThreats",true,"Autonomous assault toward nearby ground enemies","Idle mobile infantry may walk toward the nearest reported enemy ground unit within 5 km with a checked approach. This setting is independent of objective navigation and does not override waypoints, manual orders or Hold.");
            OpportunisticVehicleEngagement = Setting("Navigation","OpportunisticVehicleEngagement",true,"Pause to engage vehicles",
                "Autonomous infantry with a loaded anti-vehicle launcher may pause or take a short detour to engage a reported hostile vehicle, then resume the route. HOLD and explicit map orders take priority.");
            InfantryTracerFallback = Setting("Weapons","VisibleInfantryTracerFallback",false,"Legacy tracer fallback (unused)","Retained configuration compatibility key. Only native ballistic tracers are used.");
            RocketFireDebug = Setting("Weapons","RocketFireDebugLogs",true,"Rocket and AT fire diagnostics","Periodically log target and ammunition states for native guided AT and short-range unguided AT when they refuse to fire.");
            CrashPassengerEjection = Setting("Aircraft","EjectPassengersOnSevereDamage",true,"Individual passenger crash physics","Legacy compatibility key: carried infantry retain the individual native ejection/survival path when their aircraft is destroyed. Pre-destruction evacuation is separately opt-in.");
            CrashPreDestructionEvacuation = Setting("Aircraft","EvacuateBeforeAircraftDestroyed",false,"Evacuate passengers before destruction","Optional legacy emergency evacuation at the severe damage threshold. Off by default; ordinary damage never triggers the new crash ragdoll effect.");
            CrashDamageThreshold = Setting("Aircraft","SevereDamageHealthFraction",.23f,"Severe damage trigger fraction","Total aircraft part health threshold for emergency passenger ejection when native maximum health data is available.",new AcceptableValueRange<float>(.10f,.45f));
            NavigationDiagnostics = Setting("Diagnostics","NavigationProfiling",true,"Navigation performance profiling","Log aggregated 10-second timing summaries for deployment, terrain/formation updates, path planning and ground navigation. Enabled by the agreed diagnostic defaults; disable for lower logging overhead.");
            AutonomousObjectives = Setting("Navigation","AutonomousObjectivesDefault",true,"Default autonomous objective navigation","Mobile infantry and assault squads follow objectives by default. Specialist and support teams hold. Authored waypoints and explicit orders take priority. F6 changes the current faction policy.");
            ReconRadar = Setting("Recon","GroundSurveillanceRadar",true,"Recon ground-surveillance radar","Use native shared ground radar while recon is stationary. Radar emissions are separate from passive stealth.");
            ReconRadarRange = Setting("Recon","GroundSurveillanceRangeMeters",6000f,"Recon GSR range (m)","Maximum clear range for ground vehicles and buildings. Intervening terrain progressively reduces detection range. Recon, sniper and Special Forces teams only.",new AcceptableValueRange<float>(500,6000));
            AllowAIReconDrones = Setting("AI","AllowAIReconDrones",true,"AI reconnaissance drones","Allow AI pilots to carry single-release drone stores and scout lost ground and naval contacts. Player aircraft and bulk pallets stay manual.");
            AllowAIInfantryLoadouts = Setting("AI","AllowAIInfantryLoadouts",true,"Allow AI to equip infantry","Allow supported AI aircraft to assemble role-based infantry loads for faction missions. Mission-authored infantry uses the separate AI aircraft release setting. Player loadouts are unaffected.");
            AIHelicopterHahoHeight = Setting("AI","HelicopterHAHOHeight",3000f,"AI HAHO planning ceiling (m above LZ)","Maximum height the airborne planner may request for HAHO. Required altitude is calculated for each sortie.",new AcceptableValueRange<float>(1000f,6000f));
            GroundDismountVehicles = Setting("Ground transport","VehicleContactDismountMeters",325f,"Dismount near hostile vehicles or buildings (m)","Reported hostile vehicle or building range for automatic dismount. Zero disables this proximity trigger.",new AcceptableValueRange<float>(0f,1200f));
            GroundDismountInfantry = Setting("Ground transport","InfantryContactDismountMeters",180f,"Dismount near hostile infantry (m)","Reported infantry range for automatic dismount. Zero disables this proximity trigger.",new AcceptableValueRange<float>(0f,750f));
            GroundDismountObjective = Setting("Ground transport","ObjectiveDismountMeters",1000f,"Dismount near assigned objective (m)","Staging distance for an assigned assault objective. Zero disables early objective staging.",new AcceptableValueRange<float>(0f,1800f));
            GroundDismountLookAhead = Setting("Ground transport","DismountLookAheadSeconds",3f,"Dismount approach allowance (s)","Add a short stopping allowance when the vehicle is closing on a reported ground contact.",new AcceptableValueRange<float>(0f,8f));
            GroundReboardQuiet = Setting("Ground transport","RecoveryQuietSeconds",16f,"Quiet time before reboarding (s)","Ground carriers wait this long after combat before trying to recover their infantry.",new AcceptableValueRange<float>(5f,90f));
            GroundDismountMemory = Setting("Ground transport","CombatMemorySeconds",22f,"Combat memory (s)","How long a carrier remembers verified ground fire or incoming air attack.",new AcceptableValueRange<float>(5f,90f));
            GroundDismountSector = Setting("Ground transport","ConvoyCoordinationMeters",145f,"Convoy coordination range (m)","Nearby carriers coordinate dismounts within this distance.",new AcceptableValueRange<float>(25f,500f));
            GroundDismountSupportRange = Setting("Ground transport","FriendlySupportMeters",240f,"Friendly combat support range (m)","How far carriers look for friendly ground support when a hostile is present.",new AcceptableValueRange<float>(30f,600f));
            GroundDismountExchangeRange = Setting("Ground transport","ConfirmedExchangeMeters",580f,"Confirmed combat contact range (m)","Distance used to weight recent ground combat. The carrier’s own fire at hostile ground units has no distance cutoff.",new AcceptableValueRange<float>(0f,1500f));
            GroundDismountStageFloor = Setting("Ground transport","MinimumStagingFraction",.32f,"Minimum assault staging fraction","Quiet assault staging distance as a fraction of ObjectiveDismountMeters.",new AcceptableValueRange<float>(.1f,1f));
            GroundDismountOutmatchedRatio = Setting("Ground transport","OutmatchedPressureRatio",1.45f,"Outmatched pressure ratio","Enemy pressure above this multiple of friendly strength makes the carrier hold.",new AcceptableValueRange<float>(1f,3f));
            GroundDismountOwnWeapons = Setting("Ground transport","CarrierWeaponStrength",1.35f,"Carrier weapon strength","Contribution from the best suitable native weapon with ammunition. Zero disables it.",new AcceptableValueRange<float>(0f,4f));
            GroundDismountAirRange = Setting("Ground transport","ReportedAirThreatMeters",1100f,"Reported air threat range (m)","Nearby reported armed aircraft influence exit cover. Zero disables air-threat handling.",new AcceptableValueRange<float>(0f,3000f));
            GroundDismountDecisionLock = Setting("Ground transport","DecisionLockSeconds",2.5f,"Minimum decision lock (s)","Minimum outmatched hold and settling time after an aborted automatic exit.",new AcceptableValueRange<float>(.5f,12f));
            GroundDismountHoldTimeout = Setting("Ground transport","OutmatchedHoldSeconds",12f,"Outmatched hold before repositioning (s)","After this delay, look for a short path away from the contact. Unsafe exits stay blocked.",new AcceptableValueRange<float>(3f,45f));
            GroundDismountManeuverSeconds = Setting("Ground transport","RepositionTimeoutSeconds",9f,"Local reposition timeout (s)","Maximum duration of a native local clearance move and minimum delay between tries.",new AcceptableValueRange<float>(4f,30f));
            GroundDismountManeuverDistance = Setting("Ground transport","RepositionDistanceMeters",15f,"Local reposition distance (m)","Distance to look for an improved local carrier position.",new AcceptableValueRange<float>(8f,23f));
            GroundDismountManualGrace = Setting("Ground transport","ManualOrderGraceSeconds",18f,"Minimum manual order priority window (s)","Suspend decisions during an explicit movement route and for at least this long after a player move or unload order.",new AcceptableValueRange<float>(3f,120f));
            AllowAIAircraftInfantry = Setting("AI","AllowAIInfantryAircraft",true,"Allow AI aircraft infantry releases","When disabled, AI-piloted aircraft cannot release infantry cargo. This does NOT change ordinary infantry objective navigation, AI ground orders or existing squads. Applies on the server.");
            ProtectInfantryCargoRearm = Setting("Transport","ProtectInfantryCargoFromRearm",true,"Protect infantry cargo during rearm","Exclude ONLY infantry cargo items from logistics rearming. Existing squads, casualties and cargo slot identity must not be replenished or reset. Normal aircraft weapons still rearm.",null,true,94);
            AircraftTargetPriority = Setting("Combat","AircraftTargetPriority",true,"AA prefers aircraft","A crew-served AA cannon and MANPADS operators prefer an inbound hostile aircraft over ground targets while one is reported. Ground targets remain valid when no aircraft is known.");
            DistributeLimitedTargets = Setting("Combat","DistributeLimitedTargets",true,"Spread limited launcher and AA fire","Two squads do not both dump an AT-145, RPG, MANPADS or the 23 mm cannon into the same target while another valid target exists. The first squad holds the target and others re-aim. The hold releases when the target is lost or the holder stops firing.");
            AutoUrbanShelter = Setting("Navigation","AutoUrbanShelter",true,"Automatic city shelter","Stationary infantry enter nearby supported city buildings. Move or pickup orders take priority.");
            CombatReactions = Setting("Combat","InfantryCombatReactions",true,"Infantry combat reactions","React to hostile damage and nearby bullet impacts. Stationary soldiers can go prone; autonomous squads can use cover, occupy eligible buildings or split around a reported threat. Hold and tactical map orders retain priority.");
            RoadNavigation = Setting("Navigation","RoadBiasedNavigation",true,"Prefer native road routes","Use Nuclear Option's real road graph and vehicle routing agent. Local terrain probes remain active.");
            RoadCorridor = Setting("Navigation","RoadCorridorMeters",10f,"Road corridor (m)","Maximum distance from native roads for road-route connectors and local deviation.",new AcceptableValueRange<float>(5,500));
            RoadFinalApproach = Setting("Navigation","RoadFinalApproachMeters",30f,"Direct final approach (m)","Leave the road route near the destination; obstacle and ground checks remain active.",new AcceptableValueRange<float>(5,150));
            MoveSpeed = Setting("Infantry","MoveSpeed",3.4f,"Movement speed (m/s)","Squad movement speed.",new AcceptableValueRange<float>(1,6),true,100);
            RifleRange = Setting("Infantry","RifleRange",1100f,"Rifle range (m)","Maximum rifle engagement range.",new AcceptableValueRange<float>(100,1500),true,90);
            MGRange = Setting("Infantry","MachineGunRange",1600f,"Machine gun range (m)","Maximum machine gun engagement range.",new AcceptableValueRange<float>(300,1600),true,80);
            FormationSpread = Setting("Infantry","FormationSpreadMultiplier",2.5f,"Formation spread multiplier","Increase spacing between each soldier in all squad types (ground spawn, after disembark, and airborne regroup). Default 2.5x keeps the closest standard-squad soldiers about 4 m apart on open terrain. This is NOT a guarantee against large blast radii. Match values in multiplayer; changes require a restart.",new AcceptableValueRange<float>(1f,3f),true,110);
            OrganicFormations = Setting("Infantry","OrganicFormations",true,"Organic moving formations","Give each squad a deterministic, distinct arrangement with gentle slow changes while marching. Idle squads keep their actual footprints. Applies during play.");
            FormationVariation = Setting("Infantry","FormationVariationMeters",1.0f,"Moving formation variation (m)","Maximum per-soldier formation drift before compact scaling. Uses slow continuous motion, not random position jumps.",new AcceptableValueRange<float>(0f,2f));
            IndividualPaceVariation = Setting("Infantry","IndividualPaceVariation",.12f,"Individual walking pace variation","Fractional pace differences while marching, with catch-up when behind. Zero disables pace differences.",new AcceptableValueRange<float>(0f,.25f));
            GroundCompactScale = Setting("Infantry","GroundDeploymentCompactScale",.5f,"Compact ground-deployment formation","Only ground dismount starts compact. Also used temporarily after a blocked ground route; parachute regroup is unchanged.",new AcceptableValueRange<float>(.35f,.8f));
            GroundSpreadDistance = Setting("Infantry","GroundDeploymentSpreadDistance",20f,"Gradual ground-formation spread distance (m)","Travel distance after clearing a grounded aircraft to recover full FormationSpreadMultiplier spacing.",new AcceptableValueRange<float>(8f,45f));
            GroundRecoveryPause = Setting("Infantry","GroundFormationRecoveryPause",5f,"Compact retry hold (s)","Hold a tight formation while rerouting after a ground-navigation stall, then expand again once moving.",new AcceptableValueRange<float>(2f,12f));
            RecoverGroundStragglers = Setting("Infantry","RecoverStragglers",true,"Recover stranded ground soldiers","If a living squad member is far outside the ground formation for a sustained period, find a walkable, unoccupied slot near the squad and relocate that member only. Only acts on supported ground and on fully landed but stranded post-airdrop members; never during active boarding, descent or unloading.");
            GroundStragglerDistance = Setting("Infantry","StragglerDistanceMeters",20f,"Straggler recovery threshold (m)","During ground travel and after landing, also detect a soldier far from the expected moving formation slot. Safe relocation requires a delay and a verified nearby walkable position.",new AcceptableValueRange<float>(12f,60f));
            GroundStragglerDelay = Setting("Infantry","StragglerRecoveryDelaySeconds",2.5f,"Straggler recovery delay (s)","How long a ground soldier must remain beyond the distance or vertical separation threshold before a safe relocation is attempted. Does not affect parachuting or boarding.",new AcceptableValueRange<float>(.5f,15f));
            GroundHeight = Setting("Movement","GroundHeight",0.15f,"Squad ground offset (m)","Root height above the terrain used by the infantry mover.",new AcceptableValueRange<float>(0.05f,0.65f));
            InfantrySlopeLimit = Setting("Movement","MaxSlopeDegrees",50f,"Maximum slope (degrees)","Maximum continuous supported terrain incline from horizontal. Walls, gaps and steeper cliffs remain blocked.",new AcceptableValueRange<float>(15f,60f));
            var migratedDefaults=Setting("Compatibility","DefaultsMigration015",false,"0.6.15 defaults migrated","One-time migration marker. Preserve later deliberate slope/range overrides.",null,true);
            MortarRange = Setting("Weapons","MortarRange",6000f,"Mortar range (m)","Maximum mortar engagement range (default 6 km; slider up to 12 km). GuidedMortarShells selects native guided shells; otherwise ballistic rounds are used. Applies to existing and newly spawned mortar crews during play.",new AcceptableValueRange<float>(200f,12000f),false);
            var range018=Config.Bind("Compatibility","MortarRangeMigration018",false,"One-time 5km default to 6km migration; other chosen ranges retained.");
            if(!range018.Value)range018.Value=true;

            // Saved values are retained, including values matching former defaults.
            if(!migratedDefaults.Value){migratedDefaults.Value=true;Config.Save();}
            GunTracerEveryNRounds = Setting("Weapons","GunTracerEveryNRounds",1,"Small-arms tracer frequency","Native rifle, sniper and machine-gun tracer frequency: 1 = every shot, 2 = every second shot, etc. Tracer visibility depends on the game projectile renderer. Higher values improve performance for large infantry battles.",new AcceptableValueRange<int>(1,10),true,108);
            GunTracerSize = Setting("Weapons","GunTracerSize",1.2f,"Small-arms tracer size","Native tracer size for rifle, sniper and machine-gun rounds. Unlike a cosmetic line, these use the game's native ballistic tracers.",new AcceptableValueRange<float>(.08f,1.2f),true,107);
            var effects019=Config.Bind("Compatibility","VisibleTracers019",false,"Migrate previous default tracer settings once.");if(!effects019.Value)effects019.Value=true;

            ExperimentalHeavyMortar = Setting("Weapons","Experimental120mmMortar",false,"Experimental 120 mm long-range mortar","Opt-in 120 mm ballistic support with longer shell lifetime, 230 m/s muzzle velocity and larger blast. Uses native guided shells when GuidedMortarShells is enabled. Applies to mortar operators in all team types.",null,true);
            MortarManualDefault=Setting("Weapons","MortarManualFireByDefault",false,"Manual mortar missions by default","New mortar teams automatically engage reported targets by default. Enable this setting for manual fire missions. Each team can be switched in F7.");
            MortarAutoAcquire = Setting("Weapons","MortarAutoAcquire",true,"Mortar independent target acquisition","Stationary mortar operators use fresh hostile contacts from their native faction tracking database if their turret has no target. Requires dig-in. Unreported and expired scene units are excluded.");
            MortarDebug = Setting("Weapons","MortarDebugLogs",true,"Mortar diagnostic logging","Log mortar acquisition/firing status periodically to BepInEx LogOutput.log. Useful when an emplacement refuses to fire.");
            ATRange = Setting("Weapons","ATRange",4000f,"AT range cap (m)","Upper acquisition cap. Unguided RPGs are additionally limited by ShortATRange.",new AcceptableValueRange<float>(500,6000),true,100);
            ShortATRange = Setting("Weapons","ShortATRange",800f,"Short-range AT launcher range (m)","Maximum unguided RPG range. Designated operators carry finite visible native rocket projectiles; AT-145 and light guided launchers are separate weapons.",new AcceptableValueRange<float>(150,900),true,105);
            ShortATRounds = Setting("Weapons","ShortATRounds",2,"RPG rockets per specialist","Finite secondary anti-tank rockets. Primary role weapons remain intact.",new AcceptableValueRange<int>(1,6),true,104);
            AssaultRPGRounds = Setting("Weapons","AssaultRPGRoundsPerSpecialist",8,"Assault RPG rockets per specialist","The Assault Squad has one RPG operator. This is that specialist's total rockets; the AT-145 operator has a separate inventory.",new AcceptableValueRange<int>(2,30),true,103);
            AARange = Setting("Weapons","MANPADSRange",3400f,"MANPADS range cap (m)","Native missile constraints still apply.",new AcceptableValueRange<float>(500,8000),true,90);
            RifleMagazineSize = Setting("Weapons","RifleMagazineSize",30,"Rifle magazine capacity","Rounds per magazine.",new AcceptableValueRange<int>(5,100),true,80);
            RifleMagazines = Setting("Weapons","RifleMagazines",8,"Rifle magazine supply","Recommended balance: total magazines including loaded. Legacy balance: reserve magazines plus loaded.",new AcceptableValueRange<int>(1,30),true,70);
            MGMagazineSize = Setting("Weapons","MGMagazineSize",100,"MG magazine capacity","Rounds per magazine.",new AcceptableValueRange<int>(20,200),true,60);
            MGMagazines = Setting("Weapons","MGMagazines",5,"MG magazine supply","Recommended balance: total belts including loaded. Legacy balance: reserve belts plus loaded.",new AcceptableValueRange<int>(1,30),true,50);
            MortarRounds = Setting("Weapons","MortarRounds",18,"Ground mortar round supply","Shells per ground mortar team. Airborne teams have a separate supply.",new AcceptableValueRange<int>(4,100),true);
            ATMissiles = Setting("Weapons","ATMissiles",4,"AT-145 missile supply","Finite guided AT-145 missiles per ground operator. RPG rockets use ShortATRounds; MANPADS and airborne AT have separate settings.",new AcceptableValueRange<int>(1,20),true,40);
            AAMissiles = Setting("Weapons","MANPADSMissiles",4,"MANPADS missile supply","Missiles for a fresh launcher.",new AcceptableValueRange<int>(1,20),true,30);
            const string paraAmmo="Paratrooper Ammunition";
            ParaCarbineMagazines = Setting(paraAmmo,"CarbineMagazines",4,"Carbine / DMR magazines per soldier",
                "Total magazines including loaded: 30 rounds for carbines, 20 for DMRs. Applies to airborne support carbines too.",new AcceptableValueRange<int>(1,30),true,60);
            ParaLMGBelts = Setting(paraAmmo,"LightMachineGunBelts",2,"LMG belts per gunner (60 rounds each)",
                "Total belts including the one loaded.",new AcceptableValueRange<int>(1,30),true,50);
            ParaGrenades = Setting(paraAmmo,"GrenadeRounds",12,"40 mm grenades per grenadier",
                "Total native launcher rounds for a fresh paratrooper grenadier.",new AcceptableValueRange<int>(1,20),true,40);
            ParaRockets = Setting(paraAmmo,"LightRPGRounds",ShortATRounds.Value,"Light RPG rockets per operator",
                "Total rockets for a fresh paratrooper RPG operator.",new AcceptableValueRange<int>(1,20),true,30);
            ParaGuidedRounds=Setting(paraAmmo,"LightGuidedATRounds",1,"Light guided AT rounds per operator","Two existing riflemen in the ten-person paratrooper squad each carry this many native guided light anti-vehicle rounds alongside their carbine.",new AcceptableValueRange<int>(1,4),true,25);
            ParaMissiles = Setting(paraAmmo,"MANPADSRounds",Mathf.Min(AAMissiles.Value,2),"MANPADS missiles per operator",
                "Total missiles for a fresh paratrooper MANPADS operator.",new AcceptableValueRange<int>(1,20),true,20);
            ParaCharges = Setting(paraAmmo,"DemolitionCharges",5,"Demolition charges per specialist",
                "Total charges for a fresh demolition specialist. Set to zero to disable charges.",new AcceptableValueRange<int>(0,20),true,10);
            TarantulaSeats = Setting("Transport","TarantulaSeats",50,"Tarantula seats","Includes fresh infantry cargo. Lowering the limit does not eject existing passengers.",new AcceptableValueRange<int>(6,CargoSlotLayout.TarantulaMaximum),false,100);
            PrimroseSeats = Setting("Transport","PrimrosePayloadCapacity",40,"P220 airborne payload capacity","Optional P220 Primrose internal-bay airborne infantry payloads only. No ground unload, pickup or fast-rope. Native bay weapons conflict with payloads.",new AcceptableValueRange<int>(2,CargoSlotLayout.PrimroseMaximum),false,88);
            MercatorSeats = Setting("Transport","MercatorSeats",120,"C-75 Mercator seats","Passenger limit for the C-75 main hold. Four seats per row when the hold is wide enough. Restart after changing.",new AcceptableValueRange<int>(8,CargoSlotLayout.MercatorMaximum),false,89);
            ChimeraSeats = Setting("Transport","ChimeraSeats",60,"MC-260 Chimera seats","Optional Aryx aircraft: fresh and returning infantry share native cargo selections and the rear ramp.",new AcceptableValueRange<int>(8,CargoSlotLayout.ChimeraMaximum),false,89);
            GuidedMortarShells = Setting("Weapons","GuidedMortarShells",true,"Native guided mortar shells","Use the current game's native guided artillery-shell system, scaled for infantry mortars. Visible projectile units use native targeting, interception and damage. Disable to retain legacy ballistic BulletSim shells. Restart required.",null,true);
            IbisSeats = Setting("Transport","IbisSeats",20,"Ibis seats","Includes loaded and recovered soldiers.",new AcceptableValueRange<int>(6,CargoSlotLayout.IbisMaximum),false,90);
            var cargoDefaults = Config.Bind("Compatibility","TransportDefaults0828",false,"One-time upgrade of the 56-seat Mercator default.");
            if(!cargoDefaults.Value)
            {
                if(MercatorSeats.Value==56)MercatorSeats.Value=96;
                cargoDefaults.Value=true;
            }
            var mercatorCapacityUpgrade=Config.Bind("Compatibility","MercatorCapacity0838",false,
                "One-time upgrade of the previous standard Mercator capacity.");
            if(!mercatorCapacityUpgrade.Value)
            {
                if(MercatorSeats.Value==96)MercatorSeats.Value=120;
                mercatorCapacityUpgrade.Value=true;
            }
            FieldSpotterRange=Setting("Visibility","FieldSpotterRange",6000f,"Field Spotter range (m)","Maximum view and laser designation range. Terrain, structures, target visibility and the observer’s condition still apply.",new AcceptableValueRange<float>(500f,12000f));
            CannonDirectRange=Setting("Combat Balance","CannonDirectRange",4000f,"120 mm direct range (m)","Direct fire at visible ground vehicles. A Field Spotter enables artillery missions to the gun’s full range.",new AcceptableValueRange<float>(500f,8000f));
            InfantryOpticalMultiplier=Setting("Visibility","InfantryOpticalMultiplier",2f,"Infantry spotting infantry (×)","Optical range only between exposed infantry units. Does not change radar, stealth signatures or firing range.",new AcceptableValueRange<float>(1f,4f));
            BaseGuardEnabled=Setting("Airbase infantry","Enabled",true,"Defend airbases","Host places defenders once at mission start. Does not repopulate captured airfields. Changes take effect next mission.");
            BaseGuardDensity=Setting("Airbase infantry","Density",1f,"Defender density (×)","Scale squad count with the base's capture radius. The host checks complete formations and skips unsafe sites.",new AcceptableValueRange<float>(.25f,3f));
            BaseGuardLimit=Setting("Airbase infantry","MaxSquadsPerBase",8,"Squads per airbase (limit)","Host limit per field. Large fields receive more squads up to this cap.",new AcceptableValueRange<int>(1,16));
            BaseGuardTotal=Setting("Airbase infantry","MissionBudget",48,"Maximum added squads","Host limit across the mission, distributed among eligible bases. No reinforcements on capture.",new AcceptableValueRange<int>(1,128));
            BaseGuardNonCapturable=Setting("Airbase infantry","IncludeNonCapturable",false,"Also protect non-capturable bases","Include faction-owned airfields that cannot change hands. Attached and disabled bases are always excluded.");
            MatchEmplacementVisibility=Setting("Visibility","UseEmplacementVisibility",false,"Use legacy field-gun profile","Override infantry visibility settings with the field gun's optical and radar profile. Restart required.",null,true);
            MatchEmplacementRadar=Setting("Visibility","UseFieldRadar",true,"Match field-gun radar size","Keep the field gun's radar size independently of optical ranges. Restart required.",null,true);
            SpecialOpticalScale=Setting("Visibility","SpecialOpticalScale",1f/3f,"SOF and Field Spotter visibility (×)","Fraction of the regular baseline before firing. Restart required.",new AcceptableValueRange<float>(.1f,1f),true);
            OpticalVisibility = Setting("Visibility","RegularOpticalRange",1200f,"Infantry baseline visibility (m)","Base optical signature before observer magnification. Restart required.",new AcceptableValueRange<float>(0,5000),true);
            FiringVisibility = Setting("Visibility","RegularFiringRange",800f,"Regular firing increase (m)","Added once while firing, regardless of how many weapons fire. Default total 2,000 m. Restart required.",new AcceptableValueRange<float>(0,10000),true);
            SpecialFiringIncrease = Setting("Visibility","SpecialFiringIncrease",500f,"SOF and Field Spotter firing increase (m)","Added once to the reduced baseline. Default total 900 m. Restart required.",new AcceptableValueRange<float>(0,10000),true);
            RadarPerSoldier = Setting("Visibility","RegularRadarPerSoldier",.12f,"Regular infantry radar size per soldier","Custom radar cross-section per soldier when both field-gun options are off. Restart required.",new AcceptableValueRange<float>(0,1),true);
            // Migrate old stock settings once. Preserve intentionally customised profiles.
            if(existingSettings&&!previousConfig.Contains("SpecialFiringIncrease"))
            {
                if(!MatchEmplacementVisibility.Value&&previousConfig.Contains("UseEmplacementVisibility"))
                    MatchEmplacementRadar.Value=false;
                if(MatchEmplacementVisibility.Value&&OpticalVisibility.Value==1600f&&FiringVisibility.Value==2600f&&SpecialOpticalScale.Value==.75f)
                {
                    MatchEmplacementVisibility.Value=false;
                    OpticalVisibility.Value=1200f;FiringVisibility.Value=800f;SpecialOpticalScale.Value=1f/3f;
                }
                if(MortarRounds.Value==40)MortarRounds.Value=18;
            }
            FastRopeEnabled = Setting("Transport","ExperimentalFastRope",true,"Enable fast rope","Low-hover insertion for recovered and fresh infantry in the Ibis, Tarantula, Wild Vepr or Vandal. Existing ExperimentalFastRope config key is preserved for upgrades. Requires safe ground, a clear rope corridor and a stable hover. Ibis uses full upper/lower door opening and two 25m physical cables; Ropes release automatically after the final soldier; F6 RELEASE ROPES cuts an empty setup early. Tarantula retains the rear-ramp prototype.");
            PhysicalRopeLength=Setting("Transport","PhysicalRopeLength",35f,"Fast-rope cable length (m)","Physical cable length, configurable up to 40 m. Set hover height below cable length and the configured hover limit. Change with no deployed ropes.",new AcceptableValueRange<float>(10f,40f));
            DefaultApproach=Setting("Transport","DefaultApproach",RotorStyle.Auto,"AI helicopter approach","Preferred approach for AI helicopters. A crew selection overrides this preference. Terrain, landing gear and airframe limits always take priority.");
            FastRopeMinHeight = Setting("Transport","FastRopeMinHeight",4f,"Fast-rope minimum height (m)","Minimum verified rope length from side attachment to walkable ground.",new AcceptableValueRange<float>(3f,8f));
            FastRopeMaxHeight = Setting("Transport","FastRopeMaxHeight",30f,"Fast-rope maximum height (m)","Maximum attachment-to-ground length. Prototype only; check airframe clearance.",new AcceptableValueRange<float>(7f,40f));
            FastRopeHoverSpeed = Setting("Transport","FastRopeHoverMaxSpeed",3f,"Fast-rope maximum hover drift (m/s)","Hover must remain stable for rope start and subsequent releases.",new AcceptableValueRange<float>(.3f,3f));
            FastRopeMaxTilt = Setting("Transport","FastRopeMaxTiltDegrees",6f,"Fast-rope maximum tilt","Require nearly level rotorcraft.",new AcceptableValueRange<float>(2f,12f));
            FastRopeDescentSpeed = Setting("Transport","FastRopeDescentSpeed",2.5f,"Fast-rope descent speed (m/s)","Controlled descent while attached to the rope; no parachutes.",new AcceptableValueRange<float>(1.2f,4f));
            FastRopeDoorOffset = Setting("Transport","FastRopeOutboardOffset",.65f,"Fast-rope outboard attachment offset (m)","Experimental offset from native sliding-door reference. Adjust only after visually checking door and aircraft clearance.",new AcceptableValueRange<float>(.35f,1.3f));
            RopeReleaseInterval=Setting("Transport","FastRopeReleaseInterval",.9f,"Fast-rope release interval (s)","Base interval per rope. Physical headway still prevents entry onto an occupied rope portal. Deployment tempo scales this delay.",new AcceptableValueRange<float>(.65f,3f));
            PickupRadius = Setting("Transport","PickupRadius",300f,"Pickup distance (m)","Maximum distance to begin physical boarding. Keep the aircraft stopped until the squad is aboard.",new AcceptableValueRange<float>(10,300),false,80);
            PickupAllNearby = Setting("Transport","PickupAllNearby",true,"Pick up all nearby squads","The pickup shortcut starts all nearby friendly squads that fit, together. Disable to retain nearest-squad-only pickup.",null,false,79);
            GroundSpeed = Setting("Transport","GroundSpeed",4f,"Ground loading speed limit (m/s)","Aircraft must also be landed.",new AcceptableValueRange<float>(0.1f,10),false,60);
            DropAltitude = Setting("Transport","DropAltitude",50f,"Legacy standard height reference (m)","Retained for existing configs. Straight parachutes require at least 50 m above ground regardless of this value.",new AcceptableValueRange<float>(20,500),false,50);
            DropSpeed = Setting("Transport","DropSpeed",150f,"Legacy airdrop speed (unused)","Compatibility entry retained for existing configurations. Parachute release has no maximum speed.",new AcceptableValueRange<float>(10,300),false,40);
            MarkLZShortcut=Setting("Transport","MarkLandingZoneShortcut",new KeyboardShortcut(KeyCode.Mouse2),"Mark or remove native tactical-map LZ","With the native tactical map open, mark the cursor position as the next HAHO landing zone, replacing the previous native-map mark. Press over its marker to delete it. Released flights keep their copied plan; HAHO remains selectable.");
            HaloAltitude = Setting("Transport","HaloMinAltitude",300f,"HALO minimum height (m AGL)","The host checks this minimum before each HALO exit.",new AcceptableValueRange<float>(200,1500));
            HaloSpeed = Setting("Transport","HaloMaxSpeed",250f,"Legacy HALO speed (unused)","Compatibility entry retained; HALO release has no maximum speed.",new AcceptableValueRange<float>(10,300));
            HahoAltitude = Setting("Transport","HahoMinAltitude",120f,"HAHO minimum height (m AGL)","The host checks this minimum before each HAHO exit.",new AcceptableValueRange<float>(60,1500));
            HahoSpeed = Setting("Transport","HahoMaxSpeed",250f,"Legacy HAHO speed (unused)","Compatibility entry retained; HAHO release has no maximum speed.",new AcceptableValueRange<float>(10,300));
            ChuteSpeed = Setting("Transport","ChuteDescentSpeed",5.5f,"Parachute descent limit (m/s)","Maximum downward speed while infantry parachutes are deployed.",new AcceptableValueRange<float>(2,9),false,30);
            WalkingAnimation = Setting("Visuals","WalkingAnimation",true,"Walking animations","Animate nearby soldiers' legs.",null,false,100);
            var gainRange=new AcceptableValueRange<float>(0,1.5f);
            RecordedReports=Setting("Audio","RecordedReports",true,"Recorded weapon reports","Use the recorded infantry and field gun pack. Switch off to hear the native donor guns.");
            ReportGain=Setting("Audio","ReportGain",InfantryAudioDefaults0915.Gain,"Gunfire volume","Local recorded gun and launcher gain.",gainRange);
            ReflectionGain=Setting("Audio","ReflectionGain",1f,"Gunfire reflections","Outdoor and sheltered reflection layer. Zero leaves only the direct reports.",gainRange);
            StepsGain=Setting("Audio","StepsGain",InfantryAudioDefaults0915.Gain,"Boot volume","Footsteps by contact surface and movement speed.",gainRange);
            EquipmentGain=Setting("Audio","EquipmentGain",InfantryAudioDefaults0915.Gain,"Equipment volume","Handling, doors, airborne equipment and supply impacts.",gainRange);
            SoldierGain=Setting("Audio","SoldierGain",1f,"Soldier voices","Nearby calls and physical reactions. Set to zero to mute the cast.",gainRange);
            ClothGain=Setting("Audio","ClothGain",1f,"Uniform movement","Close-up fabric and gear movement while walking, turning and changing posture.",gainRange);
            InfantryAudioDefaults0915.Migrate(Config, ReportGain, StepsGain, EquipmentGain);
            IbisBodyModels = Setting("Visuals","IbisBodyModels",true,"Detailed Ibis infantry body","Fit the actual Ibis cargo soldier body to the animated rig on newly spawned units. Requires visual bundle 0.8.35.");
            IbisHeadModels = Setting("Visuals","IbisHeadModels",true,"Native Ibis heads","New infantry wear the Ibis cargo soldier head and helmet. Disable to use the alternate field helmet on the detailed body. Requires visual bundle 0.8.35.");
            SeatedIKCorrection = Setting("Visuals","ProceduralSeatedLegs",true,"Correct seated legs and torso","Compatibility correction for the older visual bundle. The 0.5.36 bundle uses corrected authored leg poses and automatically bypasses this override.");
            AnimationDistance = Setting("Visuals","AnimationDistance",VisualAnimationDefaults0916.Distance,"Animation distance (m)","Animate distant walking to this camera distance using a lightweight low-detail gait; close or optically zoomed models keep their detailed animation.",new AcceptableValueRange<float>(25,VisualAnimationDefaults0916.Distance),false,90);
            VisualAnimationDefaults0916.Migrate(Config,AnimationDistance);
            LeaveBodies = Setting("Visuals","LeaveBodies",true,"Leave fallen soldier models","Visual bodies only; casualties remain dead with this disabled.",null,false,80);
            CorpseSeconds = Setting("Visuals","CorpseSeconds",45f,"Fallen model lifetime (s)","Lifetime for newly created bodies; existing bodies keep their expiry.",new AcceptableValueRange<float>(5,180),false,70);
            AnimatedDismount = Setting("Transport","AnimatedTarantulaDismount",true,"Animated Tarantula dismount","Experimental sequential ground dismount from the native ramp. Uses the actual Tarantula ramp.");
            AnimatedIbisDismount = Setting("Transport","AnimatedIbisDismount",true,"Animated Ibis dismount","Sequential ground dismount from the native Ibis ramp. Disable to retain safe placement.");
            IndividualAirdrop = Setting("Transport","IndividualAirdrop",true,"Individual soldier airdrops","All infantry types use independent soldier parachutes under their original squad controller.");
            DoubleFileAirdrop = Setting("Transport","DoubleFileAirdropDefault",true,"Default parallel airdrop","Uses four files on a wide twin-aisle rear ramp and two on smaller ramps. F6 also offers single file and alternating exits. Changes take effect with the next queue.");
            AirdropPairInterval = Setting("Transport","AirdropPairInterval",.55f,"Airdrop wave interval (s)","Base time between waves. Wide ramps support faster parallel departures. Timing still depends on each passenger reaching the open ramp.",new AcceptableValueRange<float>(.25f,2));
            AirdropPairSpacing = Setting("Transport","AirdropPairSpacing",1.2f,"Airdrop file separation (m)","Lateral separation at the ramp edge, limited by the physical width of the exit.",new AcceptableValueRange<float>(.8f,1.6f));
            AirdropPartnerDelay = Setting("Transport","AirdropSecondJumpDelay",.16f,"Double-file second jumper delay (s)","The second soldier in each double-file wave jumps a short moment after the first; deterministic per-wave variation is added. Single-file has no partner delay. Host authoritative.",new AcceptableValueRange<float>(.08f,.25f));
            AirdropWaveJitter = Setting("Transport","AirdropWaveTimingVariation",.055f,"Airdrop wave timing variation (s)","Small one-time changes to the start time of each wave so the drop is not a mechanically perfect grid. Never changes per frame. Host authoritative.",new AcceptableValueRange<float>(0f,.08f));
            AirdropLateralVariation = Setting("Transport","AirdropLateralVariation",.10f,"Airdrop lateral variation (m)","One-time left/right offset inside an exit lane. Clamped to the ramp's usable width; 0 disables variation. Host authoritative.",new AcceptableValueRange<float>(0f,.20f));
            DismountInterval = Setting("Transport","DismountInterval",.55f,"Exit interval (s)","One continuous aircraft-wide cadence between individual soldiers, regardless of squad; all committed squads share the same guards.",new AcceptableValueRange<float>(.25f,2));
            RegroupCohesionRadius = Setting("Transport","AirdropMaxRegroupRadius",15f,"Airdrop join distance (m)","After landing, soldiers farther than this distance from the landing center walk back toward their squad. The squad can move and fight during their approach.",new AcceptableValueRange<float>(10f,25f));
            GroundExitSpread = Setting("Transport","GroundExitSpreadMeters",.35f,"Ground exit left/right variation (m)","Maximum sideways offset along the ramp for individual soldiers, scaled from half to full value, alternating left/right and deterministically varied. Zero disables it. Automatically limited by actual ramp clearance; offsets widen after step-off and fade toward the regroup position. Multiplayer participants should use matching values.",new AcceptableValueRange<float>(0f,.8f),true,57);
            DeploymentTempo = Setting("Transport","DeploymentSpeedMultiplier",1f,"Deployment and boarding tempo (x)","One multiplier for aircraft boarding, cabin walking, ground disembark cadence, airborne jump cadence and safe post-drop regroup walking. 1x is unchanged; physics-based parachute fall speed and fast-rope safety limits are not increased.",new AcceptableValueRange<float>(.5f,2f),true,59);
            DismountSpeed = Setting("Transport","DismountSpeed",2.5f,"Dismount walking speed","Speed in metres per second.",new AcceptableValueRange<float>(1,4));
            TransportKey = Setting("Controls","InfantryTransportMenu",KeyCode.F6,"Transport menu key","Toggle infantry transport controls.");
            CommandMapKey = Setting("Controls","InfantryCommandMap",KeyCode.F7,"Infantry command map key","Toggle the NOInfantry command map."); PickupShortcut = Setting("Controls","InfantryPickupShortcut",new KeyboardShortcut(KeyCode.Alpha7),"Pick up nearby infantry","Default: 7. Land near a friendly squad for cabin pickup, or hover over an eligible team in a compatible transport for STABO.");
            MortarFireShortcut = Setting("Controls","MortarFireAtSelectedTarget",new KeyboardShortcut(KeyCode.M,KeyCode.LeftAlt),"Mortar fire at selected target","Default Left Alt + M. Fire at the last designated ground target or your aircraft's ground-target lock. Without a target, mark a fire mission on the tactical map through INF. With no units selected, uses your available mortar teams.");
            AutoDeployShortcut=Setting("Controls","InfantryAutoDeployShortcut",new KeyboardShortcut(KeyCode.Alpha7,KeyCode.LeftAlt),
                "Deploy boarded squads","Default Left Alt + 7. Deploy squads from your aircraft using the automatic insertion method.");
            if(TransportKey.Value==KeyCode.F7){TransportKey.Value=KeyCode.F6;Log.LogInfo("Migrated legacy infantry transport key from F7 to F6 to avoid the editor-tools shortcut.");}
            patches = new Harmony(Id);
            patches.PatchAll(typeof(Plugin).Assembly);
            TransportLoadoutBounds.Install(patches);
            OwnVisualPack.Load(Path.GetDirectoryName(Info.Location));
            ModCompatibility.Install(patches);
            InfantryAimPointInstall.Install(patches);
            Rhib.Install(patches);
            // The game may call Rearm directly even when a cargo slot is marked
            // non-rearmable. Intercept the available native overload defensively;
            // this never blocks normal aircraft weapons or unrelated cargo.
            if(ProtectInfantryCargoRearm.Value)
            {
                try
                {
                    var cargoRearm=AccessTools.Method(typeof(MountedUnit),"Rearm",new[]{typeof(int),typeof(WeaponStation)});
                    if(cargoRearm!=null)patches.Patch(cargoRearm,prefix:new HarmonyMethod(typeof(InfantryCargoRearmGuard),"Prefix"));
                    else Log.LogWarning("MountedUnit.Rearm hook unavailable; native infantry cargo is marked non-rearmable.");
                }
                catch(Exception ex){Log.LogWarning("Cargo rearm interception unavailable; native cargo is still marked non-rearmable: "+ex.Message);}
            }
            SquadNet.InstallSerializers();
            RecommendedBalance.SettingChanged+=(sender,args)=>{if(RecommendedBalance.Value)BalanceRevision.Value=2;};
            ApplyBalancePreset.SettingChanged+=(sender,args)=>{if(ApplyBalancePreset.Value)CombatBalance.ApplyPreset();};
            if(ApplyBalancePreset.Value)CombatBalance.ApplyPreset();
            ApplyFullDefaults.SettingChanged+=(sender,args)=>{if(ApplyFullDefaults.Value)CombatBalance.ApplyPreset(true);};
            if(ApplyFullDefaults.Value)CombatBalance.ApplyPreset(true);
            hasLocalPresentation=SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
            if(hasLocalPresentation)
            {
                gameObject.AddComponent<TransportUI>();
                gameObject.AddComponent<SquadCommandUI>();
                gameObject.AddComponent<FrameHitchCapture>();
                gameObject.AddComponent<FootContactShade>();
                NOInfantry.MapCrewOrders.CrewOrders.Install(Logger);
            }
            else Log.LogInfo("NO Infantry headless mode: local menus and input disabled; simulation and networking enabled.");
            Log.LogInfo("NO Infantry "+Version+": native map movement, automatic emplacements and transport initialized.");
            if (Environment.GetEnvironmentVariable("NO_INFANTRY_SELFTEST") == "1" || File.Exists(Path.Combine(Path.GetDirectoryName(Info.Location), "selftest.flag")))
            {
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--infantry-para-ammo027")>=0)
                    ParatrooperKitChecks025.UseTestAmmo();
                if(Array.IndexOf(Environment.GetCommandLineArgs(),"--infantry-balance051")>=0||Array.IndexOf(Environment.GetCommandLineArgs(),"--infantry-balance051-legacy")>=0)
                    BalanceChecks051.Configure(Array.IndexOf(Environment.GetCommandLineArgs(),"--infantry-balance051-legacy")>=0);
                PresentationChecks031.SilenceMusic(patches);
                CatalogTest.Install(patches);
            }
        }
        private void Start()
        {
            if(hasLocalPresentation)
            {
                RecordingBank.Preload();
                try{BattleSpaceOffer.Attach(this);}
                catch(Exception error){Log.LogWarning("BattleSpace offer unavailable: "+error.Message);}
            }
        }
        private void Update()
        {
            if(hasLocalPresentation){FieldAudio.Tick();SpawnManifest.Tick();AirfieldCrew.Discover();}
            ModCompatibility.Tick();
            long frameCapture=FrameHitchCapture.EnterUpdate();
            long timing=NavigationProfiling.Begin();
            NavigationProfiling.RecordFrame();
            FieldOperators.ReturningTick();ChimeraCompatibility.Tick();PrimroseCompatibility.Tick();KarTransport.Tick();CompactAirTransport.Tick();HelicopterTransport.Tick();MortarSettings.Tick();if(hasLocalPresentation)CargoSelectionRefresh.Tick();
            TargetReservations.Tick();MapRoutes.Maintenance();if(hasLocalPresentation)CommandLandingZones.Tick();
            NavigationProfiling.End("Plugin maintenance",timing);
            timing=NavigationProfiling.Begin();
            LocalPaths.Tick();NavigationProfiling.End("Local path planning",timing);
            timing=NavigationProfiling.Begin();
            ParachutePlan.Tick();SquadNet.Tick();if(hasLocalPresentation)SupportBrief.Tick();ReconDroneRack.RefreshCarriers();DroneRackRelease.Tick();ReconDrones.Tick();DroneDispatch.Tick();SupplyGlideDelivery.Tick();AICargoLogistics0912.Tick();
            NavigationProfiling.End("Infantry network and drop planning",timing);
            timing=NavigationProfiling.Begin();
            Transport.Tick();GroundTransportEditor.Tick();GroundTransport.Tick();AirfieldGuards.Tick();
            NavigationProfiling.End("Transport maintenance",timing);
            timing=NavigationProfiling.Begin();
            SFRescue.Tick();CSAR.Tick();
            NavigationProfiling.End("CSAR maintenance",timing);
            FrameHitchCapture.LeaveUpdate(frameCapture);
        }
        private void OnGUI()
        {
            if(!hasLocalPresentation||!MissionManager.IsRunning)return;
            SquadHandoff.Draw();
            SupportBrief.Draw();
        }
        private void OnDestroy()
        {
            SquadHandoff.Reset();
            SupportBrief.Clear();
            if(!hasLocalPresentation)return;
            FieldAudio.Shutdown();
            NOInfantry.MapCrewOrders.CrewOrders.Uninstall();
            TransportUI.CloseCursor();
        }
    }

    // Configuration Manager reads these optional metadata fields by class/field name.
    internal sealed class ConfigurationManagerAttributes
    {
        public string DispName;
        public int? Order;
        public bool? ShowRangeAsPercent;
        public bool? Browsable;
    }

    public enum Role : byte { Rifle, MachineGun, AntiTank, Manpads, Recon, Mortar, Sniper, GuidedAntiTank, LightMachineGun, Grenadier, Demolition }
    internal sealed class TeamSpec
    {
        internal readonly string Key, Name;
        internal readonly Role[] Members;
        internal readonly string Description;
        internal bool HasMortar => Array.IndexOf(Members,Role.Mortar)>=0;
        internal TeamSpec(string key, string name, string description, params Role[] members)
        { Key = key; Name = name; Description = description; Members = members; }
    }
}
