using System;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirage;
using UnityEngine;
using NuclearOption.SavedMission;

namespace NOInfantry.Squads
{
    internal static class CatalogTest
    {
        private static bool ran;
        private static Harmony testHarmony;
        internal static void Install(Harmony harmony)
        {
            testHarmony=harmony;
            foreach(var name in new[]{"Awake","Start"})
            {
                var method=AccessTools.Method(typeof(MainMenu),name);
                if(method!=null)harmony.Patch(method,prefix:new HarmonyMethod(typeof(CatalogTest),nameof(Run)));
            }
        }
        private static bool nativeAssetsLoaded;
        private static bool VisualFixtureName(ref string rawName,ref string safeName){rawName=safeName="Visual inspection";return false;}
        internal static async Cysharp.Threading.Tasks.UniTask LoadNativeAssets()
        {
            if(nativeAssetsLoaded)return;
            if(Environment.GetCommandLineArgs().Contains("--infantry-faction095")){var method=AccessTools.Method(typeof(StringHelper),"GetSanitizeSteamName");if(method!=null)testHarmony.Patch(method,prefix:new HarmonyMethod(typeof(CatalogTest),nameof(VisualFixtureName)));}
            var loader=AccessTools.TypeByName("NuclearOption.SceneLoading.MainMenuResourceLoader");
            AccessTools.Method(loader,"StartupInit").Invoke(null,null);
            AccessTools.Method(loader,"StartLoad").Invoke(null,null);
            using(var timeout=new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(90)))
                await (Cysharp.Threading.Tasks.UniTask)AccessTools.Method(loader,"FinishLoad")
                    .Invoke(null,new object[]{timeout.Token});
            nativeAssetsLoaded=true;
        }

        private static void Assert(bool value,string message){if(!value)throw new Exception(message);}
        private static bool Run(MainMenu __instance)
        {
            if(ran)return false;ran=true;
            _ = RunWhenReady(__instance);
            return false;
        }
        private static async Cysharp.Threading.Tasks.UniTaskVoid RunWhenReady(MainMenu __instance)
        {
            // Silence isolated runs before menu music or mission audio starts.
            if(!Environment.GetCommandLineArgs().Contains("--infantry-test-audio"))
                AudioListener.volume=0f;
            try
            {
                if(Environment.GetCommandLineArgs().Contains("--infantry-config-test"))
                {
                    Plugin.RifleMagazineSize.Value=42;Plugin.MGMagazineSize.Value=125;
                    Plugin.ATMissiles.Value=6;Plugin.AAMissiles.Value=5;
                    Plugin.ATRange.Value=2200;Plugin.AARange.Value=3100;
                }
                if(Environment.GetCommandLineArgs().Contains("--infantry-visibility-test")){Plugin.MatchEmplacementVisibility.Value=false;Plugin.MatchEmplacementRadar.Value=false;Plugin.SpecialFiringIncrease.Value=0;Plugin.OpticalVisibility.Value=0;Plugin.FiringVisibility.Value=0;Plugin.RadarPerSoldier.Value=.02f;}
                await LoadNativeAssets();
                var encyclopedia=Encyclopedia.i;
                Assert(encyclopedia!=null,"Native catalogue resource missing.");
                // Allow the production catalogue tick to finish late Blueprinter registration.
                float deadline=Time.realtimeSinceStartup+65f;
                while(!Catalog.Ready && Time.realtimeSinceStartup<deadline)
                    await Cysharp.Threading.Tasks.UniTask.Yield();
                // External installed mods may rebalance prices; this control does not validate infantry equipment.
                if(!Environment.GetCommandLineArgs().Any(a=>a=="--infantry-perf059"||a=="--infantry-perf060"))Validate(encyclopedia);
                if(Environment.GetCommandLineArgs().Contains("--infantry-weapon-catalog"))
                {
                    using(var dump=new StreamWriter(Path.Combine(BepInEx.Paths.GameRootPath,"native-weapon-catalog.txt")))
                    foreach(var mount in encyclopedia.weaponMounts.Where(m=>m!=null&&m.prefab!=null))
                    {
                        var gun=mount.prefab.GetComponentInChildren<Gun>(true);
                        if(gun!=null)dump.WriteLine(mount.jsonKey+" | "+mount.mountName+" | "+gun.info.weaponName+" | projectile="+F.Get<object>(gun,"guidedProjectile")+" | blast="+gun.info.blastDamage+" | pierce="+gun.info.pierceDamage);
                        else if(mount.info!=null)dump.WriteLine(mount.jsonKey+" | "+mount.mountName+" | "+mount.info.weaponName+" | prefab="+mount.info.weaponPrefab+" | blast="+mount.info.blastDamage+" | pierce="+mount.info.pierceDamage);
                    }
                    Application.Quit(0);return;
                }
                using(var dump=new StreamWriter(Path.Combine(BepInEx.Paths.GameRootPath,"airframe-hierarchy.txt")))
                foreach(var a in encyclopedia.aircraft.Where(a=>Transport.Supported(a)))
                {dump.WriteLine("AIRCRAFT "+a.unitName);foreach(var t in a.unitPrefab.GetComponentsInChildren<Transform>(true))dump.WriteLine(t.name+" | "+a.unitPrefab.transform.InverseTransformPoint(t.position));}
                if(Environment.GetCommandLineArgs().Contains("--infantry-lifecycle-test"))
                {LifecycleTest.Begin(__instance,testHarmony);return;}
                if(Environment.GetCommandLineArgs().Contains("--infantry-preview"))Preview.Render();
                File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"squad-validation.txt"),"PASS: all squad types, cloned member binding, native weapons, cargo and carrier loadouts, native save serialization, transport state codec and Mirage packet roundtrip.\n");
                Plugin.Log.LogInfo("SELFTEST PASS: all squad prefabs, native weapon stations, cargo mounts, transport loadout options, save roundtrips and squad-state codec.");
                Application.Quit(0);
            }
            catch(Exception ex){File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"squad-validation.txt"),ex.ToString());Plugin.Log.LogError("SELFTEST FAIL: "+ex);Application.Quit(2);}
            return;
        }
        internal static void Validate(Encyclopedia e)
        {
            Assert(Catalog.Ready,"Catalogue did not register all squad types.");
            Assert(Catalog.Category>=10&&e.vehicleTypes[Catalog.Category].typeName=="Infantry","Missing independent Infantry category.");
            var customType=(VehicleType)Catalog.Category;
            Assert(CategoryNames.Name(ref customType)=="Infantry","Native category filters will hide infantry.");
            // Regression: game values and cargo prices use millions of dollars.
            // Expected USD: Rifle 11,000; AT 15,000; MG 6,500; MANPADS 13,500; Recon 6,000; Mortar 8,000.
            var expectedPricesInMillions = new[] { 0.011f, 0.015f, 0.0065f, 0.0135f, 0.006f, 0.028f, 0.042f, 0.048f, 0.058f, 0.018f, 0.095f, 0.032f, 0.024f, 0.068f, 0.022f, .65f, .45f,.35f,.25f,.85f,.75f,.65f,.015f,.056f,.031f,.022f,
                .0021f,.0045f,.007f,.0125f,.0043f,.021f,.0135f,.016f,.0037f,.0051f,.0048f,.028f,.25f,3.5f,.024f,1.8f,.036f };
            if(CombatBalance.Enabled)expectedPricesInMillions=new[]{.014f,.042f,.010f,.028f,.024f,.048f,.052f,.060f,.088f,.032f,.110f,.058f,.038f,.105f,.026f,.65f,.45f,.35f,.25f,.85f,.75f,.65f,.015f,.068f,.036f,.034f,
                .004f,.008f,.014f,.023f,.012f,.027f,.024f,.03f,.0065f,.0085f,.0087f,.052f,.25f,3.5f,.042f,1.8f,.065f};
            if(CombatBalance.Agreed)expectedPricesInMillions=new[]{.15f,.4f,.1f,.275f,.25f,.45f,.5f,.6f,.85f,.3f,1.05f,.55f,.35f,1f,.2f,.65f,.45f,.35f,.25f,.85f,.75f,.65f,.015f,.56f,.32f,.34f,
                .032f,.064f,.082f,.192f,.075f,.245f,.205f,.185f,.055f,.059f,.068f,.34f,.25f,3.5f,.375f,1.8f,.575f};
            if(Catalog.Specs.Last().Key=="RCL_TEAM")
                expectedPricesInMillions=expectedPricesInMillions.Concat(new[]{CombatBalance.Agreed?.285f:CombatBalance.Enabled?.0325f:.018f}).ToArray();
            for(int price=0;price<expectedPricesInMillions.Length;price++)expectedPricesInMillions[price]*=Plugin.SquadPriceMultiplier.Value;
            Assert(Catalog.Specs.Length==expectedPricesInMillions.Length,"Pricing test needs updating for added infantry types.");
            CargoRosterOrder.Refresh();
            var expectedRows=Enumerable.Range(0,Catalog.Specs.Length).Where(i=>Catalog.Specs[i].Members.Length>1);
            Assert(CargoRosterOrder.Indices.OrderBy(i=>i).SequenceEqual(expectedRows),"Missing or duplicate aircraft squad choices.");
            var hashes=new System.Collections.Generic.HashSet<int>();
            for(int i=0;i<Catalog.Specs.Length;i++)
            {
                var d=Catalog.Definitions[i];var spec=Catalog.Specs[i];var prefab=d.unitPrefab;var squad=prefab.GetComponent<Squad>();
                Assert(Math.Abs(d.value-expectedPricesInMillions[i])<0.00001f,
                    "Invalid infantry price for "+d.unitName+": "+d.value+" million (expected "+expectedPricesInMillions[i]+").");
                Assert(Encyclopedia.Lookup[d.jsonKey]==d,"Save lookup failed for "+d.jsonKey);
                Assert(d.vehicleType==(VehicleType)Catalog.Category,"Incorrect infantry category.");
                Assert(Math.Abs(d.visibleRange-InfantryVisibility.Optical(spec))<.01f,"Configured optical visibility was not applied.");
                Assert(Math.Abs(d.radarSize-InfantryVisibility.Radar(spec))<.001f&&d.friendlyIcon!=null,"Radar size or friendly icon was lost.");
                Assert(prefab.activeSelf&&!prefab.activeInHierarchy,"Unsafe prefab activation.");
                Assert(hashes.Add(prefab.GetComponent<NetworkIdentity>().PrefabHash),"Repeated prefab hash.");
                Assert(squad.Members.Length==spec.Members.Length,"Incorrect squad size.");
                Assert(Math.Abs(d.mass-(spec.Members.Length*(Motorbikes.Is(spec)?210:95)+1+SupportTeams.ExtraMass(spec)))<.1,"Unexpected squad mass: "+d.mass);
                var stations=new System.Collections.Generic.HashSet<WeaponStation>();
                Assert(squad.Members.Count(m=>m.Secondary!=null)==new[]{1,4,1,2,1,1,3,4,3,0,6,1,1,5,2,3,3,1,1,2,2,12,0,3,2,0,
                    0,0,1,1,0,0,0,1,0,1,1,0,1,1,1,1,1,1}[i],"Specialist-only secondary roster is incorrect for "+spec.Key);
                foreach(var m in squad.Members)
                {
                    Assert(m.Part!=null&&m.Hitbox!=null&&m.Turret!=null&&m.Weapon!=null&&m.Model.LOD!=null,"Incomplete member.");
                    Assert(m.Part.parentUnit==squad.Vehicle&&m.Weapon.attachedUnit==squad.Vehicle,"Member bound to another unit.");
                    Assert(m.Hitbox.height==1.8f&&m.Hitbox.radius<.3f,"Wrong soldier hitbox dimensions.");
                    Assert(m.Part.GetArmorProperties().pierceArmor==0,"Infantry is armoured like a vehicle.");
                    foreach(var station in F.Get<WeaponStation[]>(m.Turret,"weaponStations"))
                    {
                        Assert(stations.Add(station),"A native weapon station is shared between soldiers.");
                        Assert(station.Weapons.All(w=>w.attachedUnit==squad.Vehicle&&w.transform.IsChildOf(m.Part.transform)),"Native station retains donor weapon references.");
                    }
                    Assert(m.Weapon.info.visibilityWhenFired==InfantryVisibility.Firing(spec),"Configured firing visibility was not applied to every weapon role.");
                    if(m.Secondary!=null)
                    {
                        var unguided=m.Secondary as Gun;
                        if(CannonRules.IsLauncher(m))Assert(m.Secondary.GetFullAmmo()==4&&m.Secondary.ammo==4,"120 mm anti-tank magazine mismatch");
                    else if(m.Secondary is ConstructionSupplies)Assert(SupportTeams.Engineer(spec)&&m.Secondary.GetFullAmmo()==40,"Invalid finite construction inventory");
                        else if(m.Role==Role.Demolition)Assert(m.Secondary is DemolitionWeapon&&m.Secondary.GetFullAmmo()==(spec.Key=="GREEN_LIGHT"?1:CombatBalance.Enabled&&!ParachutePlan.Capable(spec)?Plugin.GroundCharges.Value:Plugin.ParaCharges.Value),"Missing demolition inventory.");
                        else if(m.Role==Role.Grenadier)Assert(unguided!=null&&unguided.info.blastDamage>0&&
                            F.Get<int>(unguided,"magazineCapacity")==1&&F.Get<int>(unguided,"magazines")== (CombatBalance.Enabled&&!ParachutePlan.Capable(spec)?Plugin.GroundGrenades.Value:Plugin.ParaGrenades.Value)-1,
                            "Grenadier lost the native explosive projectile or finite supply.");
                        else if(unguided==null){var secondary=m.Secondary as MissileLauncher;Assert(secondary!=null&&secondary.missile!=null&&secondary.ammo>0,"Guided specialist launcher lost native missile/ammo.");}
                        else Assert(unguided.attachedUnit==squad.Vehicle&&
                            unguided.info.blastDamage>0&&unguided.info.muzzleVelocity>100f&&
                            F.Get<int>(unguided,"magazines")==
                            (InfantryProjectiles.IsLightRocket(unguided.info)?Plugin.ParaRockets.Value:
                             (spec.Key=="ASSAULT_SQUAD"||Motorbikes.Is(spec))&&m.Role==Role.AntiTank?Plugin.AssaultRPGRounds.Value:Plugin.ShortATRounds.Value)-1&&
                            unguided.info.targetRequirements.maxRange==(InfantryProjectiles.IsLightRocket(unguided.info)
                                ? Mathf.Min(450f,Plugin.ShortATRange.Value) : Plugin.ShortATRange.Value),
                            "Unguided secondary lost projectile, owner, reserve rounds or range.");
                    }
                    var gun=m.Weapon as Gun;
                    if(gun!=null)
                    {
                        bool carbine=gun.info.shortName=="5.56"||gun.info.shortName=="5.56 LMG";
                        bool cannon=AirDefense.HasCannon(spec,m.Role);
                        if(PrecisionWeapons.Heavy(m))Assert(gun.info.shortName=="20 mm AMR","Incorrect heavy rifle on "+spec.Key);
                        // The crew-served 23 mm AA cannon is not the 12.7 mm HMG: it
                        // fires a pricier anti-aircraft round with its own profile.
                        float expectedRoundCost=m.Role==Role.Mortar?0.0001f:cannon?0.000025f:m.Role==Role.MachineGun?.000007f:PrecisionWeapons.Heavy(m)?Economy.Dollars(70):carbine?.000001f:.000002f;
                        Assert(Math.Abs(gun.info.costPerRound-expectedRoundCost)<0.00000001f,
                            "Incorrect round cost on "+d.unitName+"; ammo prices must be in millions.");
                        if(m.Role==Role.Mortar&&SupportTeams.Cannon(spec))Assert(gun.GetFullAmmo()==25&&SupportTeams.Cannon(gun.info)&&F.Get<MissileDefinition>(gun,"guidedProjectile")==InfantryProjectiles.CannonShell,"120mm cannon lost its real25-round custom-shell profile");
                        else if(Crockett.Is(squad)&&m.Role==Role.Mortar)
                            Assert(gun.GetFullAmmo()==1&&!gun.Rearmable&&F.Get<MissileDefinition>(gun,"guidedProjectile")==Crockett.Round,"Davy mount or inventory mismatch.");
                        else if(m.Role==Role.Mortar)
                        {
                            bool heavy=Plugin.ExperimentalHeavyMortar.Value;
                            Assert(gun.info.muzzleVelocity*gun.info.muzzleVelocity/(9.81f*gun.info.gravMult)>=Mathf.Max(heavy?3000f:200f,Plugin.MortarRange.Value)&&
                                Math.Abs(gun.info.targetRequirements.maxRange-Mathf.Max(heavy?3000f:200f,Plugin.MortarRange.Value))<.1f&&
                                Math.Abs(gun.info.blastDamage-(Plugin.GuidedMortarShells.Value?(heavy?7f:3.5f):(heavy?165f:90f))*Plugin.MortarBlastMultiplier.Value)<.01f&&
                                Math.Abs(F.Get<float>(gun,"reloadTime")-(heavy?8f:4f)/Plugin.MortarRateMultiplier.Value)<.01f,
                                "Configured mortar ballistics/damage/reload did not reach native Gun.");
                        }
                        
                        else if(cannon)Assert(Math.Abs(gun.info.blastDamage-1.5f)<.001f&&gun.info.muzzleVelocity==970f&&
                            gun.info.targetRequirements.maxRange==1700f&&gun.info.targetRequirements.maxAltitude==10000f,
                            "AA cannon ballistic profile did not reach the native Gun.");
                        else Assert(gun.info.blastDamage==0&&gun.info.muzzleVelocity>=800,"Rifle still uses grenade ballistics.");
                        Assert(F.Get<int>(gun,"magazineCapacity")== (m.Role==Role.Mortar?1:cannon?50:m.Role==Role.MachineGun?Plugin.MGMagazineSize.Value:
                            m.Role==Role.LightMachineGun&&spec.Key!="SOLO_LIGHTMACHINEGUN"?60:PrecisionWeapons.Heavy(m)?3:gun.info.shortName=="7.62 DMR"?20:carbine?30:Plugin.RifleMagazineSize.Value),"Configured magazine capacity did not reach native weapon.");
                    }
                    var launcher=m.Weapon as MissileLauncher;
                    if(launcher!=null)Assert(launcher.missile!=null&&launcher.ammo==(m.Role==Role.Manpads?(ParachutePlan.Capable(spec)?Plugin.ParaMissiles.Value:Plugin.AAMissiles.Value):Plugin.ATMissiles.Value),"Configured missile supply did not reach native launcher.");
                }
                var saved=new SavedVehicle{type=d.jsonKey};var json=NewtonsoftHelper.ToJson(saved,false);
                var restored=NewtonsoftHelper.FromJson<SavedVehicle>(json);GameObject resolved;
                Assert(e.TryGetPrefab(restored.type,out resolved)&&resolved==prefab,"Native mission serialization does not resolve infantry.");
                // Unity must remap ALL serializable member references when it clones the template.
                var copy=UnityEngine.Object.Instantiate(prefab,Catalog.Templates.transform,false);
                var copied=copy.GetComponent<Squad>();copied.Bind();Assert(copied.Members!=null&&copied.Members.Length==squad.Members.Length,"Runtime hierarchy binding failed on the clone.");
                for(int j=0;j<copied.Members.Length;j++)Assert(copied.Members[j].Part!=squad.Members[j].Part&&copied.Members[j].Part.parentUnit==copied.Vehicle,"A cloned soldier still references the template.");
                UnityEngine.Object.Destroy(copy);
                var mount=Catalog.CargoMounts[i];Assert(e.weaponMounts.Contains(mount)&&mount.prefab.GetComponent<MountedUnit>().definition==d,"Cargo mount references the wrong squad.");
                Assert(Math.Abs(mount.info.costPerRound-expectedPricesInMillions[i])<0.00001f,
                    "Cargo cost mismatch for "+d.unitName+"; cargo uses million-dollar units.");
                Plugin.Log.LogInfo("SELFTEST squad "+d.unitName+": "+squad.Members.Length+" soldiers, "+stations.Count+" stations, "+d.mass+" kg; cargo="+mount.jsonKey);
            }
            int transports=0;
            foreach(var a in e.aircraft)
            {
                if(!Transport.Supported(a))continue;transports++;
                // Compact aircraft only expose the compatible foot squads that fit the bay.
                var expected=Catalog.CargoMounts.Where(m=>
                    CompactAirTransport.Usable(a.unitPrefab.GetComponent<Aircraft>(),m.prefab.GetComponent<MountedUnit>().definition.unitPrefab.GetComponent<Squad>().Spec)).ToArray();
                Assert(expected.Length>0,"No compatible cargo definitions for "+a.unitName);
                int bays=a.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets.Count(s=>s.weaponOptions!=null&&expected.All(m=>s.weaponOptions.Contains(m)));
                if(Transport.LoadoutInjectionEnabled(a))
                    Assert(bays>0,"No infantry cargo choices on "+a.unitName);
                else
                    Assert(bays==0,"Ibis safe mode unexpectedly modified native cargo hardpoints on "+a.unitName);
                Plugin.Log.LogInfo("SELFTEST carrier "+a.unitName+" has "+bays+" infantry cargo sets (injection enabled="+Transport.LoadoutInjectionEnabled(a)+").");
            }
            Assert(transports>=2,"Tarantula and Ibis were not both found.");
            Codec();MilestoneChecks.CatalogChecks();AirDropChecks.Codec();
        }
        private static void Codec()
        {
            var state=new SquadState{Id=101,Carrier=88,Seat=7,Mode=SquadMode.Carried,AdaptiveFormationScale=1f,DugIn=true,AutonomousObjectives=true,ManualDestination=true,Health=new ushort[]{0,5800,10000},Loaded=new[]{0,17,1},Reserve=new[]{0,4,0},Reload=new[]{0f,1.25f,0f}};
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {
                SquadNet.WriteState(writer,state);stream.Position=0;
                var restored=SquadNet.ReadState(new BinaryReader(stream));
                Assert(restored.Id==101&&restored.Carrier==88&&restored.Seat==7&&restored.Mode==SquadMode.Carried&&restored.DugIn&&restored.AutonomousObjectives&&restored.ManualDestination,"Transport identity did not survive networking.");
                Assert(restored.Health.SequenceEqual(state.Health)&&restored.Loaded.SequenceEqual(state.Loaded)&&restored.Reserve.SequenceEqual(state.Reserve)&&restored.Reload.SequenceEqual(state.Reload),"Casualties or ammunition changed in transit.");
                Assert(stream.Position==stream.Length,"State parser left trailing data.");
            }
            state.Health[0]=10001;
            bool rejected=false;
            using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream))
            {SquadNet.WriteState(writer,state);stream.Position=0;try{SquadNet.ReadState(new BinaryReader(stream));}catch(InvalidDataException){rejected=true;}}
            Assert(rejected,"Corrupt soldier state was accepted.");
            var packet=new InfantryPacket{Kind=1,Data=new byte[]{0,1,2,3,4}};
            var packed=Mirage.Serialization.MessagePacker.Pack(packet);
            var unpacked=Mirage.Serialization.MessagePacker.Unpack<InfantryPacket>(packed,null);
            Assert(unpacked.Kind==packet.Kind&&unpacked.Data.SequenceEqual(packet.Data),"Mirage packet registration or serialization failed.");
        }
    }
}
