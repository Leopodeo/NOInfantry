using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class SupplyGlideChecks
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath, "grasshopper043.txt");
        private static void Check(bool success, string message)
        {
            if (!success) throw new InvalidOperationException("Grasshopper: " + message);
        }

        private static async UniTask WaitFor(Func<bool> done, Func<string> error, float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done() && Time.realtimeSinceStartup < until) await UniTask.Yield();
            Check(done(), error());
        }

        private static void Note(string line) => File.AppendAllText(Report, line + "\n");

        internal static async UniTask Run(Player player, FactionHQ own, FactionHQ hostile,float floor)
        {
            File.WriteAllText(Report, "Grasshopper native offline host fixture.\n");
            var carriers = Encyclopedia.i.aircraft.Where(d => d.jsonKey == "UtilityHelo1" || d.jsonKey == "QuadVTOL1").ToArray();
            Check(carriers.Length == 2 && SupplyGlideStore.Mount != null &&
                Encyclopedia.WeaponLookup.TryGetValue(SupplyGlideStore.Key, out var registered) && registered == SupplyGlideStore.Mount, "store or stock transports absent");
            foreach (var def in carriers)
            {
                var mounts = def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets
                    .Where(s => s.weaponOptions.Contains(SupplyGlideStore.Mount)).ToArray();
                Check(mounts.Length == 1 && CargoBayOccupancy.Bay(mounts[0]) == CargoBayOccupancy.Bays.Rear,
                    "Grasshopper must only equip in the native rear cargo bay");
            }
            Note("PASS: Grasshopper is a selectable native rear cargo store on the Ibis and Tarantula.");
            var carrierDef = carriers.Single(d => d.jsonKey == "QuadVTOL1");
            var sets = carrierDef.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var loadout = LoadoutWeaponSlots.Create(sets.Select(s => s.weaponOptions.Contains(SupplyGlideStore.Mount) ? SupplyGlideStore.Mount : null).ToList() );
            var aircraft = Spawner.i.SpawnAircraft(null, carrierDef.unitPrefab, loadout, 1, default(LiveryKey),
                new Vector3(50, floor + 150f, -250).ToGlobalPosition(), Quaternion.identity, Vector3.zero,
                null, own, "Grasshopper test Tarantula", 1, 1);
            await UniTask.Delay(300);
            aircraft.enabled = false;
            TransportOverhaulChecks.Register(aircraft);
            aircraft.radarAlt = 150;
            AccessTools.Property(typeof(Player), "Aircraft").SetValue(player, aircraft, null);
            try { aircraft.weaponManager.InitializeWeaponManager(); }
            catch (NullReferenceException error) when (error.StackTrace.Contains("OrganizeWeaponStations")) {}
            var station = aircraft.weaponStations.Single(s => s.Weapons.Any(w => w is SupplyGlideStore));
            var store = station.Weapons.OfType<SupplyGlideStore>().Single();
            Check(store.ammo == 1 && store.IsAttached() && aircraft.IsServer &&
                CargoBayOccupancy.NativeLoadout(aircraft, loadout) == CargoBayOccupancy.Bays.Rear,
                "store had no native attachment, ammunition or cargo-bay accounting");
            string unmarked = SupplyGlideStore.Launch(aircraft, station.Number);
            Check(unmarked.Contains("Mark a supply") && store.ammo == 1,
                $"an unmarked drop was handled incorrectly. {unmarked} Ammo {store.ammo}.");

            var at = new Vector3(49f, floor, 130f).ToGlobalPosition();
            var blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.layer = PhysicsLayers.Statics;
            blocker.transform.position = at.ToLocalPosition() + Vector3.up;
            blocker.transform.localScale = new Vector3(.75f, 4f, .75f);
            Physics.SyncTransforms();
            Check(MapOrderReceipt.Apply(player, MapOrderReceipt.Supply(100u, at)).Accepted == 0,
                "a blocked cargo footprint was accepted");
            Check(MapOrderReceipt.Apply(player, MapOrderReceipt.Supply(101u, new GlobalPosition(float.NaN, 0, 0))).Accepted == 0,
                "an invalid point was accepted");
            UnityEngine.Object.Destroy(blocker);
            await UniTask.Yield();

            var map = DynamicMap.i;
            map.Maximize();
            map.UnselectAll();
            var mfd = Resources.FindObjectsOfTypeAll<VirtualMFD>()
                .First(m => m.gameObject.scene.IsValid() && m.gameObject.activeInHierarchy &&
                    m.GetComponentInChildren<NativeInfantryPage>(true) != null);
            var page = mfd.GetComponentInChildren<NativeInfantryPage>(true);
            page.gameObject.SetActive(true);
            var control = page.GetComponentsInChildren<Button>(true).Single(button =>
                button.GetComponentInChildren<TMP_Text>(true)?.text == "MARK SUPPLY DROP");
            Check(control.gameObject.activeInHierarchy, "INF supply button hidden with the store aboard");
            control.onClick.Invoke();
            Check(page.Commit(at, Vector2.zero) &&
                SupplyGlideDelivery.TryGetPoint(aircraft, out _), "native INF button did not set a host point");
            Check(MapOrderReceipt.Apply(player, MapOrderReceipt.Supply(102u, null)).Accepted == 1 &&
                !SupplyGlideDelivery.TryGetPoint(aircraft, out _), "clearing the mark left an active point");
            control.onClick.Invoke();
            Check(page.Commit(at, Vector2.zero) && SupplyGlideDelivery.TryGetPoint(aircraft, out _),
                "mark could not be replaced");
            Note("PASS: native INF marking, clearing and host validation work. A blocked or invalid point retains the loaded glider.");
            map.Minimize();
            var extended=GameObject.CreatePrimitive(PrimitiveType.Cube);
            extended.layer=PhysicsLayers.Statics;
            extended.transform.position=new Vector3(50,floor-.2f,2830);
            extended.transform.localScale=new Vector3(20,.4f,20);
            Physics.SyncTransforms();
            var takeoff=(aircraft.transform.position-aircraft.transform.forward*9f);
            Check(SupplyGlideDelivery.TryPlan(aircraft,takeoff,(extended.transform.position+Vector3.up*.2f).ToGlobalPosition(),
                out var powered,out string planningError)&&powered.JetTime>10f,
                "The jet did not extend low-altitude glide reach to 3 km: "+planningError);
            UnityEngine.Object.Destroy(extended);
            Note("PASS: jet-assisted planning reaches a clear LZ over 3 km away from 150 m above the site.");
            F.Set(aircraft.weaponManager, "currentWeaponStation", station);
            var nearEdge=(takeoff+new Vector3(329f,-150f,190f)).ToGlobalPosition();
            Check(SupplyGlideDelivery.FindSite(nearEdge,out _)&&
                !SupplyGlideDelivery.TryPlan(aircraft,takeoff,nearEdge,out _,out _),
                "Contact fixture did not place a clear footprint just outside the release heading.");
            Check(SupplyGlideDelivery.TryReleasePlan(aircraft,takeoff,nearEdge,true,out var alternate,out var denied)&&
                Vector3.Distance(alternate.Land.ToLocalPosition(),nearEdge.ToLocalPosition())>.5f,
                "Contact selection failed to choose a nearby flyable footprint: "+denied);
            SupplyGlidePicker.ReleaseAtContact(aircraft,station.Number,(takeoff+Vector3.back*300f).ToGlobalPosition());
            Check(SupplyGlidePicker.Active&&store.ammo==1&&SupplyGlideDelivery.TryGetPoint(aircraft,out _),
                "The rejected contact did not open the native manual picker or lost the existing store/mark.");
            SupplyGlidePicker.Cancel();
            map.Minimize();
            Note("PASS: contact drops search for a clear flyable alternate, and a denied contact opens the manual picker without spending cargo.");
            aircraft.weaponManager.Fire();
            aircraft.weaponManager.Fire();
            Check(DynamicMap.mapMaximized&&SupplyGlidePicker.Active&&store.ammo==1,
                "The normal Fire button did not open a native LZ picker before spending the store.");
            Check(SupplyGlidePicker.Select(new GlobalPosition(float.NaN,0,0))&&SupplyGlidePicker.Active&&store.ammo==1,
                "The picker did not remain open after an invalid spot.");
            Check(SupplyGlidePicker.Select(at)&&!SupplyGlidePicker.Active&&!DynamicMap.mapMaximized,
                "A valid tactical-map LZ did not commit release.");
            AccessTools.Property(typeof(Player), "Aircraft").SetValue(player, null, null);
            var cargo=F.Get<GameObject>(store,"loadedModel").transform;
            var roller=cargo.Find("Retracting launch wheels/Launch roller");
            Check(roller!=null&&cargo.Find("Intake rotor")!=null,"The stowed Grasshopper did not load the new hull and roller model.");
            var mountPosition=cargo.localPosition;
            var lastAboard=cargo.position.ToGlobalPosition();
            bool rotated=false,captured=false;
            await WaitFor(() =>
            {
                if(store.ammo==0)return true;
                lastAboard=cargo.position.ToGlobalPosition();
                rotated|=Quaternion.Angle(Quaternion.identity,roller.localRotation)>8f;
                if(!captured&&Vector3.Distance(mountPosition,cargo.localPosition)>1.65f)
                {
                    captured=true;
                    EquipmentChecks088.Capture("grasshopper046-ramp.png",cargo.position,
                        new Vector3(1.75f,.6f,-2.8f),43f);
                }
                return false;
            }, () => "the native selector did not release its glider. " +
                $"landed={aircraft.IsLanded()} attached={store.IsAttached()} station={station.Number} gun={station.WeaponInfo?.weaponName}" +
                " message=" + TransportUI.RecentNotice + " ramp=" + string.Join(",", Dismount.RampDoors(aircraft).Select(d => d is CargoRamp r ? r.IsOpen().ToString() : F.Get<float>(d, "openAmount").ToString())),
                26f);
            Check(Dismount.RampDoors(aircraft).Length > 0 && UnityEngine.Object.FindObjectsOfType<SupplyGlideFlight>().Length == 1,
                "the rear-ramp release consumed cargo without a unique glider");
            aircraft.weaponManager.Fire();
            Check(UnityEngine.Object.FindObjectsOfType<SupplyGlideFlight>().Length == 1, "held fire duplicated the flight");
            Note("PASS: normal Fire opens the native tactical map. An invalid LZ keeps the picker open. A valid LZ opens the ramp, and one store rolls out.");

            var delivery = UnityEngine.Object.FindObjectsOfType<SupplyGlideFlight>().Single();
            Check(rotated&&captured&&!cargo.gameObject.activeSelf&&
                Vector3.Distance(lastAboard.ToLocalPosition(),delivery.Path.Start.ToLocalPosition())<1.05f,
                "The moving rollers did not remain visible through a continuous ramp-to-flight handoff.");
            Note("PASS: the ramp rollout spun the launch rollers and handed off to one native flight at the visible cargo position.");
            var vortex=Encyclopedia.i.aircraft.Single(d=>d.unitName.IndexOf("Vortex",StringComparison.OrdinalIgnoreCase)>=0);
            var round=delivery.Round;
            Check(round.IsServer&&round.persistentID.TryGetUnit(out var native)&&native==round&&
                round.GetWeaponInfo().blastDamage==0f&&round.IsTangible()&&!round.HasIRSignature()&&
                Mathf.Abs(round.RCS-vortex.radarSize*.5f)<.000001f,
                "The in-flight unit lacked native targeting, expected radar rating or zero IR signature.");
            map.Maximize();
            await WaitFor(()=>DynamicMap.TryGetMapIcon(round,out _),()=>"No native friendly Grasshopper map icon appeared.",4f);
            Check(SupplyGlidePicker.Spectate(round)&&F.Get<Unit>(CameraStateManager.i,"followingUnit")==round&&
                F.Get<Rigidbody>(CameraStateManager.i,"followingRB")==round.rb,
                "Native map spectate did not attach the orbit camera to the munition.");
            Note($"PASS: native map and orbit camera follow a real damageable munition. RCS {round.RCS:G4} is 50% of clean Vortex, with no IR source.");
            await WaitFor(()=>delivery!=null&&delivery.Age>=2f,()=>"The glider did not unfold and enter powered flight.",7f);
            var hull=delivery.transform.Find("Grasshopper cargo glider");
            var engine=hull.Find("Grasshopper cruise motor audio")?.GetComponent<AudioSource>();
            Check(!hull.Find("Retracting launch wheels").gameObject.activeSelf&&
                hull.Find("Grasshopper jet exhaust")==null&&
                engine!=null&&engine.clip==GrasshopperAudio.EngineClip&&engine.loop&&engine.isPlaying&&
                Quaternion.Angle(hull.Find("Left folding wing").localRotation,Quaternion.identity)<2f,
                "The airframe did not retract the rollers, extend the wings, and spool the native cruise loop.");
            EquipmentChecks088.Capture("grasshopper046-powered.png",hull.position,hull.TransformDirection(new Vector3(2.55f,1.14f,3.3f)),43f);
            await WaitFor(()=>hull.Find("Extractor parachute").gameObject.activeSelf,
                ()=>"The extractor chute did not pull before main canopy inflation.",30f);
            await WaitFor(()=>hull.Find("Supply cargo parachute").gameObject.activeSelf&&
                hull.Find("Supply cargo parachute").localScale.x>.93f,
                ()=>"The cargo canopy did not inflate.",4f);
            Check(hull.Find("Parachute suspension line").gameObject.activeSelf&&!hull.Find("Extractor parachute").gameObject.activeSelf,
                "The inflated cargo canopy retained its extractor or lacked its suspension lines.");
            float opening=delivery.Path.Terminal;
            float stabilized=opening+delivery.Path.OpeningSeconds;
            float total=delivery.Path.Seconds;
            var open=delivery.Path.Position(opening/total);
            var settled=delivery.Path.Position(stabilized/total);
            var down=delivery.Path.Position((stabilized+1f)/total);
            var site=delivery.Path.Land.ToLocalPosition();
            var prior=delivery.Path.Position((opening-.10f)/total);
            var after=delivery.Path.Position((opening+.10f)/total);
            Check(Mathf.Abs(Vector3.Distance(prior,open)-Vector3.Distance(open,after))<.65f,
                "The glider jumped in speed at canopy deployment.");
            await WaitFor(()=>delivery!=null&&delivery.Age>=stabilized+.1f,()=>"Chute did not settle into vertical descent.",6f);
            Check(Vector2.Distance(new Vector2(settled.x,settled.z),new Vector2(site.x,site.z))<.035f&&
                Vector2.Distance(new Vector2(settled.x,settled.z),new Vector2(down.x,down.z))<.035f&&settled.y-down.y>3f&&
                Vector2.Distance(new Vector2(open.x,open.z),new Vector2(site.x,site.z))>3f&&
                !engine.isPlaying&&Vector3.Dot(hull.forward,Vector3.down)>.97f,
                "The main chute failed to switch to the vertical engine-off descent above the LZ.");
            EquipmentChecks088.Capture("grasshopper046-canopy.png",hull.position+Vector3.up*1.7f,new Vector3(5.2f,2.4f,-4f),48f);
            Note("PASS: the rollers retracted and swept wings opened. A stock cruise loop played during powered flight with no flame. The rear extractor pulled out a canopy and the engine-off descent was vertical over the LZ.");
            await WaitFor(() => delivery == null, () => "the glider failed to finish", 14f);
            var cache = UnityEngine.Object.FindObjectsOfType<FieldStructure>().Single(s =>
                s.Station != null && Vector3.Distance(s.transform.position, at.ToLocalPosition()) < 2);
            Check(cache.Vehicle.HQ.Value == own && cache.Station.Capacity == 100 &&
                GameObject.Find("Crushed supply glider shell") != null, "expected one friendly cache and broken shell");
            Check(F.Get<Unit>(CameraStateManager.i,"followingUnit")==cache.Vehicle,
                "The spectating camera left the delivery at touchdown instead of following the landed cache.");
            var shroud=GameObject.Find("Crushed supply glider shell").transform;
            var fabric=shroud.Find("Detached cargo canopy");
            Check(fabric!=null&&fabric.localPosition.y>1.0f,"The canopy vanished instead of detaching from the cargo.");
            Check(GrasshopperAudio.ImpactReady&&shroud.GetComponent<AudioSource>()!=null,
                "The surface impact and plywood sounds did not load at touchdown.");
            await UniTask.Delay(1450);
            Check(fabric.localPosition.y<.5f&&fabric.localScale.y<.2f&&shroud.childCount==9,
                "The parachute or breakaway fragments did not settle on the ground.");
            EquipmentChecks088.Capture("grasshopper046-touchdown.png",shroud.position+Vector3.back*.7f+Vector3.up*.29f,
                new Vector3(4.3f,2.6f,3.8f),42f);
            Note("PASS: the powered flight opened its chute and left a breakaway shell plus one native 100 kg cache at the mark.");
            Note("PASS: Unity decoded the soil, stone and plywood recordings, touchdown created a positional sound source, and the orbit camera stayed with the cache.");

            var infantry = IndirectChecks068.Spawn(0, at.ToLocalPosition() + new Vector3(7, .07f, 2), own);
            var rifle = (Gun)infantry.Members[0].Weapon;
            await WaitFor(() => rifle.GetAmmoTotal() > 0 && cache.Station.Capacity < 100,
                () => $"the cache did not rearm the squad (gun={rifle.GetAmmoTotal()}, cache={cache.Station.Capacity})", 8f);
            Note("PASS: the deployed cache replenishes a nearby friendly infantry weapon through native rearm and spends its supplies.");

            var secondMark=(at.ToLocalPosition()+Vector3.right*150f).ToGlobalPosition();
            var ibisDef=carriers.Single(d=>d.jsonKey=="UtilityHelo1");
            var ibisSlots=ibisDef.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
            var ibisLoadout=LoadoutWeaponSlots.Create(ibisSlots.Select(s=>s.weaponOptions.Contains(SupplyGlideStore.Mount)?
                SupplyGlideStore.Mount:null).ToList());
            var ibis=Spawner.i.SpawnAircraft(null,ibisDef.unitPrefab,ibisLoadout,1,default(LiveryKey),
                (secondMark.ToLocalPosition()+new Vector3(0,150,-380)).ToGlobalPosition(),Quaternion.identity,
                Vector3.zero,null,own,"Grasshopper test Ibis",1,1);
            await UniTask.Delay(300);
            ibis.enabled=false;
            TransportOverhaulChecks.Register(ibis);
            ibis.radarAlt=150f;
            try{ibis.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error) when(error.StackTrace.Contains("OrganizeWeaponStations")){}
            var ibisStation=ibis.weaponStations.Single(s=>s.Weapons.Any(w=>w is SupplyGlideStore));
            var ibisStore=ibisStation.Weapons.OfType<SupplyGlideStore>().Single();
            AccessTools.Property(typeof(Player), "Aircraft").SetValue(player, ibis, null);
            Check(MapOrderReceipt.Apply(player,MapOrderReceipt.Supply(103u,secondMark)).Accepted==1,
                "Ibis manual marker could not be saved.");
            F.Set(ibis.weaponManager,"currentWeaponStation",ibisStation);
            var contactOrder=MapOrderReceipt.SupplyRelease(104u,ibis.persistentID.Id,ibisStation.Number,secondMark,true);
            var result=MapOrderReceipt.Apply(player,contactOrder);
            Check(result.Accepted==1,"Ibis could not start a contact release. "+result.Text);
            ibis.HQ.Value=hostile;
            SupplyGlideStore.Tick();
            Check(ibisStore.ammo==1&&MapOrderReceipt.Apply(player,contactOrder).Accepted==0,
                "Faction change did not invalidate the pending or subsequent contact release.");
            ibis.HQ.Value=own;
            result=MapOrderReceipt.Apply(player,MapOrderReceipt.SupplyRelease(105u,ibis.persistentID.Id,ibisStation.Number,secondMark,true));
            Check(result.Accepted==1,"Ibis could not requeue after the invalidated job. "+result.Text);
            // The fixture only borrows Player.Aircraft for host receipt validation. There is no native seated pilot.
            AccessTools.Property(typeof(Player), "Aircraft").SetValue(player, null, null);
            await WaitFor(()=>ibisStore.ammo==0,()=>"Ibis Grasshopper did not roll clear of its own native ramp.",26f);
            var second=UnityEngine.Object.FindObjectsOfType<SupplyGlideFlight>().Single();
            Check(second.Carrier==ibis&&Dismount.RampDoors(ibis).Length>0,"The Ibis release did not preserve the carrier and native ramp.");
            Note("PASS: the Ibis used its own native ramp geometry and released exactly one Grasshopper.");
            var attacker=IndirectChecks068.Target(ibis.transform.position+Vector3.right*150f,hostile);
            var projectile=second.Round;
            var flightEnd=projectile.transform.position;
            Check(Physics.Raycast(flightEnd+Vector3.right*3f,Vector3.left,out var hit,4f,PhysicsLayers.DefaultMask)&&
                WalkSurface.Owner(hit.collider)==projectile,"Native weapon rays cannot hit the flying Grasshopper.");
            projectile.TakeDamage(0f,0f,10000f,1000f,0f,attacker.persistentID);
            Check(projectile.disabled,"A native weapon hit did not destroy the Grasshopper.");
            await UniTask.Delay(300);
            Check(!UnityEngine.Object.FindObjectsOfType<FieldStructure>().Any(s=>
                s.Station!=null&&Vector3.Distance(s.transform.position,secondMark.ToLocalPosition())<2f),
                "Intercepting the glider delivered its ammunition cache.");
            Check(!second.ClearMarker&&SupplyGlideDelivery.TryGetPoint(ibis,out var retained)&&
                Vector3.Distance(retained.ToLocalPosition(),secondMark.ToLocalPosition())<.2f,
                "Finishing a contact flight removed the independently marked manual supply point.");
            Note("PASS: native contact-order receipts preserve the manual marker, and a faction change invalidates a queued rollout.");
            Note("PASS: a native projectile damage ray reaches the flight body, and a hostile hit destroys the munition without delivering its cache.");
        }
    }
}
