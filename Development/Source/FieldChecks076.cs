using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
using HarmonyLib;

namespace NOInfantry.Squads
{
    internal static class FieldChecks076
    {
        private static string Report => Path.Combine(BepInEx.Paths.GameRootPath,"field076.txt");

        private static void Check(bool pass,string message)
        {
            if(!pass)throw new InvalidOperationException("Field076: "+message);
        }

        private static void Note(string line)
        {
            File.AppendAllText(Report,line+"\n");
            Plugin.Log.LogInfo("FIELD076 "+line);
        }

        internal static async UniTask Run(Player player,FactionHQ own,FactionHQ enemy,float y)
        {
            File.WriteAllText(Report,"Physical field cargo and operating positions\n");
            if(Environment.GetCommandLineArgs().Contains("--infantry-field076-defenses")){await Defenses(own,enemy,y);return;}
            if(Environment.GetCommandLineArgs().Contains("--infantry-field076-mobility")){await Mobility(own,y);return;}
            if(Environment.GetCommandLineArgs().Contains("--infantry-field076-artillery")){await FieldChecks075.Run(player,own,enemy,y,12000);return;}
            var def=Encyclopedia.i.aircraft.First(x=>x.unitName.Contains("Tarantula"));
            var prefab=def.unitPrefab.GetComponent<Aircraft>();
            Check(FieldCargoFit.Plan(prefab,CargoBayOccupancy.Bays.None,4,new[]{1,0,0,0},1,
                out _,out _,out var previewReason),"Loadout preview refused the Tarantula selection: "+previewReason);
            var native=LoadoutWeaponSlots.Create(prefab.weaponManager.hardpointSets.Select(_=>(WeaponMount)null).ToList());
            var carrier=Spawner.i.SpawnAircraft(null,def.unitPrefab,native,1,default(LiveryKey),
                new Vector3(0,y+4.35f,-90).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Field cargo Tarantula",1,1);
            carrier.HQ.Value=own;
            TransportOverhaulChecks.Register(carrier);
            await UniTask.Delay(400);
            var layout=Cabin.For(carrier);
            var ibis=Encyclopedia.i.aircraft.First(a=>a.unitName.Contains("Ibis")).unitPrefab.GetComponent<Aircraft>();
            var requestedGun=new[]{1,0,0,0};
            Check(!FieldCargoFit.Plan(ibis,CargoBayOccupancy.Bays.None,0,requestedGun,1,out _,out _,out _),
                "The wider field carriage was offered in the Ibis.");
            Check(!FieldCargoFit.Plan(carrier,CargoBayOccupancy.Bays.Rear,0,requestedGun,1,out _,out _,out _),
                "A gun was allowed to overlap native rear cargo.");
            Note("Cabin rear "+layout.Rear+" front "+layout.Front+" boundary "+CargoBayOccupancy.Boundary(carrier)+
                " half-width "+layout.HalfWidth+" ramp safe lane "+Dismount.SafeRampLane(carrier));
            for(int i=0;i<4;i++)
            {
                var shape=FieldCargoFit.Shape(i);
                var single=new int[4];single[i]=1;
                string full=FieldCargoFit.Plan(carrier,CargoBayOccupancy.Bays.None,0,single,15,out _,out _,out var whyFull)?"fits":whyFull;
                string mixed=FieldCargoFit.Plan(carrier,CargoBayOccupancy.Bays.None,4,single,15,out _,out _,out var whyMixed)?"fits":whyMixed;
                Note(FieldVariants.Names[i]+" half-width "+shape.HalfWidth+" range "+shape.Back+" / "+shape.Front+
                    " height "+shape.Height+" | empty "+full+" | mixed "+mixed);
            }
            bool mixedSeatsCheck=Environment.GetCommandLineArgs().Contains("--infantry-field077");
            if(mixedSeatsCheck)await FieldChecks077.Run(carrier,own,enemy,y);
            int testedKind=mixedSeatsCheck?3:0;
            var counts=new int[4];
            counts[testedKind]=1;
            Check(FieldCargoFit.Plan(carrier,CargoBayOccupancy.Bays.None,4,counts,1<<testedKind,out var slots,out var reserve,out var reason),reason);
            var team=IndirectChecks068.Spawn(2,new Vector3(-16,y+.1f,-70),own);
            team.SetMode(SquadMode.Carried,carrier.persistentID.Id,0);

            if(own.factionFunds<10)own.AddFunds(10-own.factionFunds);
            var funds=own.factionFunds;
            Check(FieldCabin.Embark(carrier,own,slots,reserve)==1,"Gun failed to load.");
            var gun=FieldCabin.Guns(carrier).Single();
            await UniTask.Delay(250);
            Check(Mathf.Abs(funds-own.factionFunds)<.001f,"Loading an emplacement used faction funds.");
            Check(gun.Vehicle.rb.isKinematic&&!gun.Vehicle.rb.detectCollisions&&!gun.CanFire,
                "Onboard gun could collide with aircraft or fire.");
            Check((CargoBayOccupancy.Doors(carrier)&1)==0,"Infantry could use blocked ramp.");
            var saved=carrier.transform.InverseTransformPoint(gun.transform.position);
            Check(Mathf.Abs(saved.z-slots[0].Z)<.1f,"Gun position disagrees with planned footprint.");
            TransportOverhaulChecks.Capture(carrier,"field076-cabin");
            float height=carrier.radarAlt;
            F.Set(carrier,"radarAlt",20f);
            Check(FieldCabin.Request(carrier).StartsWith("Land")&&!FieldCabin.RampBusy(carrier),"Unsafe rollout was queued.");
            F.Set(carrier,"radarAlt",height);
            var f6=NativeTransportView.Build(carrier.transform,()=>{},action=>{var result=Transport.Execute(carrier,(byte)action);Note($"CARGO RETRY: {result}; server={carrier.IsServer} mission={MissionManager.IsRunning} landed={carrier.IsLanded()} radarAlt={carrier.radarAlt} rbSpeed={carrier.rb.velocity.magnitude} tilt={Vector3.Angle(carrier.transform.up,Vector3.up)} anchors={Dismount.TryAnchors(carrier,out _,out _)}");},()=>{});
            f6.SetPassengerContext(false,false,FieldCabin.HasLoad(carrier));
            f6.Root.SetActive(true);
            Check(f6.FieldUnload.gameObject.activeInHierarchy,"F6 unload button not shown.");
            if(Environment.GetCommandLineArgs().Contains("--infantry-cargo-only0827"))
            {
                // In the quiet fixture the body can still be settling when the
                // readiness check runs. Prove the same F6 button rejects motion
                // and accepts a stopped airframe without changing its safety rule.
                if(carrier.rb.isKinematic)throw new InvalidOperationException("The stationary/moving probe needs a dynamic Tarantula body.");
                carrier.rb.velocity=Vector3.right*.8f;
                f6.FieldUnload.onClick.Invoke();
                Check(!FieldCabin.RampBusy(carrier),"A moving carrier incorrectly accepted an unload.");
                carrier.rb.velocity=Vector3.zero;
            }
            f6.FieldUnload.onClick.Invoke();
            Check(FieldCabin.RampBusy(carrier),"Landed unload retry refused through F6.");
            f6.Destroy();
            if(Environment.GetCommandLineArgs().Contains("--infantry-cargo-only0827"))return;
            float until=Time.time+30f, next=0;
            bool travelled=false, inRamp=false;
            var previous=saved;
            while(FieldCabin.HasLoad(carrier)&&Time.time<until)
            {
                var local=carrier.transform.InverseTransformPoint(gun.transform.position);
                if(Time.time>=next)
                {
                    Dismount.TryAnchors(carrier,out var entry,out var exit);
                    Note("Rollout "+FieldCabin.Status(gun)+" at "+local+" entry "+entry+" exit "+exit);
                    next=Time.time+3f;
                }
                Check(Vector3.Distance(local,previous)<1.2f,"Gun teleported while rolling.");
                travelled|=local.z<saved.z-1f;
                if(travelled&&!inRamp&&local.z<layout.Rear-.5f)
                {
                    TransportOverhaulChecks.Capture(carrier,"field076-ramp");
                    inRamp=true;
                }
                previous=local;
                await UniTask.Delay(40);
            }
            Check(travelled&&inRamp&&!FieldCabin.HasLoad(carrier),"The gun did not completely roll out.");
            Check(gun.Vehicle.rb.detectCollisions&&!gun.Vehicle.rb.isKinematic,"Gun was not returned to normal field physics.");
            Check(FieldCabin.Reserved(carrier)==reserve,"Passenger seat reservation changed while aboard.");
            Check(CargoBayOccupancy.Doors(carrier)==7,"Ramp was still reserved after the gun cleared.");
            Note("PASS mixed internal load, native cargo clearance, Ibis fit rejection, capacity, free internal carry, safe retry and physical ramp rollout.");

            var secondCarrier=Spawner.i.SpawnAircraft(null,def.unitPrefab,native,1,default(LiveryKey),
                new Vector3(92,y+4.35f,-120).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Two-gun Tarantula",1,1);
            secondCarrier.HQ.Value=own;
            TransportOverhaulChecks.Register(secondCarrier);
            await UniTask.Delay(250);
            var tandem=new[]{1,0,1,0};
            Check(FieldCargoFit.Plan(secondCarrier,CargoBayOccupancy.Bays.None,0,tandem,5,out slots,out reserve,out reason),reason);
            int tandemSeats=FieldCargoFit.PassengerCapacity(secondCarrier,CargoBayOccupancy.Bays.None,slots);
            Check(!FieldCargoFit.Plan(secondCarrier,CargoBayOccupancy.Bays.None,tandemSeats+1,tandem,5,out _,out _,out _),
                "Two guns overlapped a mixed squad manifest.");
            Check(reserve==(CargoBayOccupancy.Bays.Front|CargoBayOccupancy.Bays.Rear),"Two guns did not reserve both bays.");
            Check(FieldCabin.Embark(secondCarrier,own,slots,reserve)==2,"Two guns did not fit the empty Tarantula.");
            var guns=FieldCabin.Guns(secondCarrier).ToArray();
            // Give the second rollout a gently angled surface beyond the ramp.
            var slope=GameObject.CreatePrimitive(PrimitiveType.Cube);
            slope.layer=PhysicsLayers.Statics;
            slope.transform.SetPositionAndRotation(new Vector3(92,y-.13f,-136),Quaternion.Euler(3,0,2));
            slope.transform.localScale=new Vector3(30,.55f,24);
            Physics.SyncTransforms();
            FieldCargoWeapon.Sync(secondCarrier);
            var slot=secondCarrier.GetComponentInChildren<FieldCargoWeapon>();
            var station=secondCarrier.weaponStations.Single(ws=>ws.Weapons.Contains(slot));
            Check(station.GetAmmoTotal()==2&&MenuFlightSafety.CargoStation(station),"Native selector did not show both guns.");
            secondCarrier.weaponManager.SetActiveStation(station.Number);
            MenuFlightSafety.AllowFire(false,false);
            secondCarrier.weaponManager.Fire();
            Check(FieldCabin.RampBusy(secondCarrier),"Native weapon fire did not start the emplacement rollout.");
            until=Time.time+38f;
            while(FieldCabin.RampBusy(secondCarrier)&&Time.time<until)await UniTask.Delay(100);
            Check(station.GetAmmoTotal()==1&&FieldCabin.Count(secondCarrier)==1&&!guns[0].Vehicle.rb.isKinematic,
                $"First rollout did not leave one gun aboard. Remaining={FieldCabin.Count(secondCarrier)} HUD={station.GetAmmoTotal()} "+
                $"kinematic={guns[0].Vehicle.rb.isKinematic} ramp={DoorRouting.Ready(secondCarrier,0)}.");
            MenuFlightSafety.AllowFire(false,false);
            secondCarrier.weaponManager.Fire();
            Check(FieldCabin.RampBusy(secondCarrier),"Native selector could not release the second gun.");
            until=Time.time+40f;
            while(FieldCabin.HasLoad(secondCarrier)&&Time.time<until)await UniTask.Delay(100);
            Check(!FieldCabin.HasLoad(secondCarrier)&&guns.All(f=>f!=null&&!f.Vehicle.rb.isKinematic),
                "Two guns did not clear in a single sequential rollout.");
            Check(Mathf.Abs(secondCarrier.transform.InverseTransformPoint(guns[0].transform.position).x)>3.5f&&
                Mathf.Abs(secondCarrier.transform.InverseTransformPoint(guns[1].transform.position).x)<.6f,
                "First gun did not park out of the second gun's path.");
            Note("PASS native cargo selection and two ordinary Fire presses unload two guns individually onto a modest slope. They park clear of one another.");

        }

        private static async UniTask Mobility(FactionHQ own,float y)
        {
            var at=new Vector3(-85,y+.08f,-100);
            var field=FieldEmplacements.Spawn(1,own,at,Quaternion.identity);
            await UniTask.Delay(500);
            Vector3 start=field.transform.position;
            var destination=(start+Vector3.right*4f+Vector3.forward*7f).ToGlobalPosition();
            Check(field.Mobility.Order(destination),"Uncrewed map move rejected.");
            float until=Time.time+21;
            float nextSample=0;
            while(field.Repositioning&&Time.time<until)
            {
                if(Time.time>=nextSample)
                {
                    nextSample=Time.time+3;
                    var body=field.Vehicle.rb;
                    Note("Push "+body.position+" speed "+body.velocity.magnitude+" yaw "+body.rotation.eulerAngles.y+
                        " kinematic "+body.isKinematic+" blocked "+F.Get<float>(field.Mobility,"blocked")+
                        " requested speed "+F.Get<float>(field.Mobility,"speed"));
                }
                await UniTask.Delay(100);
            }
            float walked=Vector3.Distance(start,field.transform.position);
            Note("Push start "+start+" stop "+field.transform.position+" travelled "+walked);
            Check(walked>5f&&Vector3.Distance(field.transform.position,destination.ToLocalPosition())<1.5f,
                "Native carriage did not actually reposition.");
            Check(field.Vehicle.rb.velocity.magnitude<1.45f,"Carriage ground speed too high.");

            var definition=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));
            var profile=new Loadout();
            bool hasHook=false;
            foreach(var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {
                var mount=!hasHook?set.weaponOptions.FirstOrDefault(m=>m!=null&&m.slingloadHook):null;
                profile.WeaponSlots().Add(mount);
                hasHook |= mount!=null;
            }
            Check(hasHook,"Missing native Ibis hook.");
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,profile,1,default(LiveryKey),
                (field.transform.position+Vector3.up*9).ToGlobalPosition(),Quaternion.identity,Vector3.zero,
                null,null,"Field076 sling Ibis",1,1);
            carrier.HQ.Value=own;
            await UniTask.Delay(250);
            carrier.enabled=false;
            foreach(var part in carrier.GetAllParts())if(part.rb!=null){part.rb.isKinematic=true;part.rb.useGravity=false;}
            carrier.rb.isKinematic=true;
            try{carrier.weaponManager.InitializeWeaponManager();}
            catch(NullReferenceException error){if(!error.StackTrace.Contains("OrganizeWeaponStations"))throw;}
            var hook=carrier.weaponStations.SelectMany(station=>station.Weapons).OfType<SlingloadHook>().FirstOrDefault() ??
                carrier.GetComponentInChildren<SlingloadHook>(true);
            Check(hook!=null,"Ibis hook did not load.");
            carrier.SetSlingLoadAttachment(field.Vehicle,(SlingloadHook.DeployState)2);
            await UniTask.Delay(180);
            var joint=F.Get<ConfigurableJoint>(hook,"joint");
            Check(joint!=null&&joint.connectedBody==field.Vehicle.rb&&field.Vehicle.IsSlung(),"Native hook joint missing.");
            Check(Mathf.Abs(joint.connectedAnchor.z-field.Vehicle.rb.centerOfMass.z)<.03f,"Bridle misses centre of mass.");
            var bodies=carrier.GetAllParts().Where(part=>part.rb!=null).Select(part=>part.rb).Distinct().ToArray();
            float startingY=field.transform.position.y;
            for(int i=0;i<80;i++)
            {
                foreach(var body in bodies)body.position+=Vector3.up*.035f+Vector3.right*.01f;
                await UniTask.WaitForFixedUpdate();
            }
            await UniTask.Delay(1000);
            Check(field.transform.position.y>startingY+.45f&&field.Vehicle.IsSlung(),"Native lift did not raise the gun.");
            Check(Vector3.Angle(field.transform.up,Vector3.up)<35f,"Gentle sling transport overturned the gun.");
            carrier.SetSlingLoadAttachment(field.Vehicle,(SlingloadHook.DeployState)3);
            await UniTask.Delay(3300);
            Check(!field.Vehicle.IsSlung()&&!field.Vehicle.rb.isKinematic&&field.Vehicle.rb.constraints==RigidbodyConstraints.None,
                "Released gun did not restore unrestricted dynamic physics.");
            Check(Vector3.Angle(field.transform.up,Vector3.up)<20f&&Mathf.Abs(field.transform.position.y-y)<.5f,
                "Gentle sling release did not settle upright on the floor.");
            Note("PASS actual uncrewed yaw and movement, native sling joint, physical lift and stable release.");

            carrier.SetSlingLoadAttachment(field.Vehicle,(SlingloadHook.DeployState)2);
            for(int step=0;step<68;step++)
            {
                foreach(var body in bodies)body.position+=Vector3.up*.042f;
                await UniTask.WaitForFixedUpdate();
            }
            await UniTask.Delay(450);
            var landing=field.transform.position;
            Check(landing.y>y+1.4f,"Sloped-release fixture did not lift off the ground.");
            var slope=GameObject.CreatePrimitive(PrimitiveType.Cube);
            slope.layer=PhysicsLayers.Statics;
            slope.transform.SetPositionAndRotation(new Vector3(landing.x,y+.25f,landing.z),Quaternion.Euler(8,0,0));
            slope.transform.localScale=new Vector3(7,.8f,7);
            Physics.SyncTransforms();
            carrier.SetSlingLoadAttachment(field.Vehicle,(SlingloadHook.DeployState)3);
            await UniTask.Delay(3900);
            float tilt=Vector3.Angle(field.transform.up,Vector3.up);
            Note("Sling release on an 8 degree slope: tilt "+tilt.ToString("F1")+
                " velocity "+field.Vehicle.rb.velocity.magnitude.ToString("F2"));
            Check(!field.Vehicle.IsSlung()&&tilt<22f&&field.Vehicle.rb.velocity.magnitude<.7f&&
                field.transform.position.y>y+.3f,"Unstable sloped-ground landing.");
            Note("PASS physical sling release on a sloped surface.");

        }

        private static async UniTask Defenses(FactionHQ own,FactionHQ enemy,float y)
        {
            var engineer=IndirectChecks068.Spawn(21,new Vector3(156,y+.1f,-45),own);
            for(int i=0;i<2;i++)
            {
                var building=FieldDefenses.Spawn(i,engineer,new Vector3(176+i*38,y,-32));
                var defense=building.GetComponent<FieldWeapon>();
                await UniTask.Delay(350);
                var crew=IndirectChecks068.Spawn(22,building.transform.position+new Vector3(-3,-FieldDefenseAccess.Foundation(i),-15),own);
                crew.HoldFire=false;
                await UniTask.Delay(220);
                var outcome=defense.Assign(crew);
                Note(building.unitName+" assignment: "+outcome);
                foreach(var member in FieldOperators.Operators(defense))
                    Note("Slot "+member.Slot+" approach nodes "+member.Access.Length);
                Check(defense.AssignedCrew==2,outcome);
                float until=Time.time+35;
                while(!defense.CanFire&&Time.time<until)await UniTask.Delay(90);
                Note(building.unitName+" crew after approach: "+defense.Status);
                foreach(var member in FieldOperators.Operators(defense))
                    Note("At slot "+member.Slot+" node "+member.AccessIndex+" / "+member.Access.Length+
                        " point "+building.transform.InverseTransformPoint(member.Member.Part.transform.position));
                CaptureDefense(defense,i==0?"field076-bunker.png":"field076-pillbox.png");
                Check(defense.CanFire,"Crew could not enter "+building.unitName+".");
                await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
                var operatorSlot=FieldOperators.Operators(defense).First();
                var visual=operatorSlot.Member.Part.transform.Find("Blueprinter soldier visual");
                if(visual!=null)
                {
                    var weapon=visual.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Weapon");
                    Note("Operator rifle bone "+(weapon==null?"missing":weapon.localScale.ToString()));
                    Check(weapon!=null&&weapon.localScale.sqrMagnitude<.001f,"Operator's rifle is still visible.");
                }
                var targetDefinition=Encyclopedia.i.vehicles.First(d=>d.name=="UGV1_grenade");
                var position=building.transform.position+building.transform.forward*145-Vector3.up*(FieldDefenseAccess.Foundation(i)-.30f);
                var target=Spawner.i.SpawnVehicle(targetDefinition.unitPrefab,position.ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,enemy,"Defense target",1,true,null);
                target.HQ.Value=enemy;
                target.enabled=false;
                UnitRegistry.persistentUnitLookup[target.persistentID]=new PersistentUnit(target,target.persistentID);
                foreach(var part in target.GetAllParts())if(part.rb!=null)part.rb.isKinematic=true;
                foreach(var turret in target.GetComponentsInChildren<Turret>())turret.enabled=false;
                target.radarAlt=0;
                var weapons=defense.GetComponentsInChildren<Weapon>();
                int startingAmmo=weapons.Sum(w=>w.GetAmmoTotal());
                until=Time.time+13;
                while(weapons.Sum(w=>w.GetAmmoTotal())==startingAmmo&&Time.time<until)
                {
                    IndirectChecks068.Observe(own,target);
                    await UniTask.Delay(60);
                }
                int ammo=weapons.Sum(w=>w.GetAmmoTotal());
                Note(building.unitName+" spent "+(startingAmmo-ammo)+" native rounds.");
                Check(ammo<startingAmmo||target.disabled,"Crewed native defense failed to fire.");
                defense.ReleaseCrew();
                until=Time.time+22;
                while(FieldOperators.Count(crew)>0&&Time.time<until)await UniTask.Delay(100);
                Check(FieldOperators.Count(crew)==0,"Released crew did not rejoin its own squad.");
                Note("PASS physical hatch approach, occupation, native firing, operator rifle stow and recall for "+building.unitName+".");
            }
        }

        private static void CaptureDefense(FieldWeapon field,string name)
        {
            var go=new GameObject("Emplacement inspection camera");
            var camera=go.AddComponent<Camera>();
            camera.enabled=false;camera.fieldOfView=56;camera.nearClipPlane=.1f;
            var point=field.transform.position;
            go.transform.position=point+new Vector3(3,14,-16);
            go.transform.LookAt(point+Vector3.forward*.4f);
            var render=new RenderTexture(1000,740,24);
            var image=new Texture2D(1000,740,TextureFormat.RGB24,false);
            camera.targetTexture=render;
            var previous=RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active=render;
                image.ReadPixels(new Rect(0,0,1000,740),0,0);
                image.Apply();
                File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,name),image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active=previous;
                UnityEngine.Object.Destroy(render);
                UnityEngine.Object.Destroy(image);
                UnityEngine.Object.Destroy(go);
            }
        }
    }
}
