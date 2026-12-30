using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class SpectatorChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        internal static async UniTask Run()
        {
            var file=Path.Combine(BepInEx.Paths.GameRootPath,"spectator063.txt");
            File.WriteAllText(file,"Actual native UnitDebug and orbit-follow callback test; player input/map/spectator session acceptance separate.\n");
            RaycastHit ground;Check(Physics.Raycast(new Vector3(160,5000,0),Vector3.down,out ground,10000,PhysicsLayers.StaticsMask),"No spectator terrain");
            var s=Spawner.i.SpawnVehicle(Catalog.Definitions[6].unitPrefab,(ground.point+Vector3.up*.2f).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,"Spectator infantry",1,true,null).GetComponent<Squad>();
            await UniTask.Delay(200);s.AutonomousObjectives=false;
            await UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("GameWorld",UnityEngine.SceneManagement.LoadSceneMode.Additive);
            await UniTask.Delay(300);
            var debug=UnityEngine.Object.FindObjectsOfType<UnitDebug>(true).FirstOrDefault();Check(debug!=null,"Native UnitDebug UI missing");
            debug.gameObject.SetActive(true);
            var rows=F.Get<Array>(debug,"weaponStationDisplays");
            File.AppendAllText(file,"Native rows="+rows.Length+", infantry separate infos="+s.Vehicle.weaponStations.Select(w=>w.WeaponInfo).Distinct().Count()+"\n");
            int originalCount=s.Vehicle.weaponStations.Count;
            // Recreate the old every-soldier launcher metadata count without
            // changing the production specialist roster.
            while(s.Vehicle.weaponStations.Select(w=>w.WeaponInfo).Distinct().Count()<=rows.Length)
            {
                var legacy=new WeaponStation(s.Vehicle,true,false,false,false);
                legacy.WeaponInfo=UnityEngine.Object.Instantiate(s.Members[0].Weapon.info);
                legacy.Weapons.Add(s.Members[0].Weapon);s.Vehicle.weaponStations.Add(legacy);
            }
            bool oldFailed=false;InfantrySpectatorWeapons.Enabled=false;
            try{AccessTools.Method(typeof(UnitDebug),"UpdateWeaponDisplay").Invoke(debug,new object[]{s.Vehicle});}
            catch(System.Reflection.TargetInvocationException e){oldFailed=e.InnerException is IndexOutOfRangeException;File.AppendAllText(file,"Original callback exception="+e.InnerException+"\n");}
            finally{InfantrySpectatorWeapons.Enabled=true;}
            Check(oldFailed,"Old over-capacity native callback did not reproduce its row overflow");
            AccessTools.Method(typeof(UnitDebug),"UpdateWeaponDisplay").Invoke(debug,new object[]{s.Vehicle});
            Check(F.Get<System.Collections.Generic.List<WeaponInfo>>(debug,"weaponInfoToShow").Count<=rows.Length,"Infantry display still overflows native rows");
            s.Vehicle.weaponStations.RemoveRange(originalCount,s.Vehicle.weaponStations.Count-originalCount);
            var camera=CameraStateManager.i;Check(camera!=null,"Missing native camera manager");
            // Encyclopedia OnEnable deliberately skips the normal mission
            // pivot creation. Supply that scene fixture prerequisite only.
            if(F.Get<Transform>(camera,"cameraPivot")==null)F.Set(camera,"cameraPivot",new GameObject("Native mission pivot fixture").transform);
            // Native UnitDebug.Awake skips event subscription in Encyclopedia.
            // Connect the unmodified native callback as a normal mission does.
            CameraStateManager.onFollowingUnitSet.AddListener(debug,(Action<Unit>)Delegate.CreateDelegate(typeof(Action<Unit>),debug,AccessTools.Method(typeof(UnitDebug),"UnitDebug_OnFollowingUnitSet")));
            camera.SetFollowingUnit(s.Vehicle);
            Check(camera.followingUnit==s.Vehicle&&F.Get<Rigidbody>(camera,"followingRB")==s.Vehicle.rb,"Native follow selection failed to bind squad Rigidbody");
            Check(camera.currentState is CameraOrbitState,"Native orbit state not selected");
            Check(F.Get<Unit>(debug,"followingUnit")==s.Vehicle&&debug.enabled,"Native unit information panel failed to attach");
            File.AppendAllText(file,"PASS native orbit/Rigidbody and information panel attach; bounded grouped weapon rows. Old overflow reproduced="+oldFailed+"\n");
            CheckAirborne(s,camera,file);
        }

        private static void CheckAirborne(Squad squad,CameraStateManager camera,string file)
        {
            var mapRoot=new GameObject("Airborne native map icon fixture");
            mapRoot.SetActive(false);
            var icon=mapRoot.AddComponent<UnitMapIcon>();
            var image=new GameObject("Native icon image",typeof(RectTransform),typeof(UnityEngine.UI.Image))
                .GetComponent<UnityEngine.UI.Image>();
            image.transform.SetParent(mapRoot.transform,false);
            F.Set(icon,"<unit>k__BackingField",squad.Vehicle);
            F.Set(icon,"iconImage",image);
            F.Set(icon,"scale",true);
            F.Set(icon,"unitTrueSize",Vector3.one);
            const float mapScale=.03f;
            var origin=squad.transform.position.ToGlobalPosition();
            squad.SetMode(SquadMode.Paradropping,0,0);
            for(byte mode=0;mode<3;mode++)
            {
                float advance=mode*40f;
                var a=new Vector3(31f+advance,115f,47f);
                var b=new Vector3(44f+advance,111f,58f);
                squad.Flight=new AirDrop{Origin=origin,Interval=.55f,Started=Time.time,JumpMode=mode,
                    Members=Enumerable.Range(0,squad.Members.Length).Select(i=>new FlightMember{
                        Phase=i<2?(mode==0?FlightPhase.Falling:FlightPhase.Chute):i==2?FlightPhase.Dead:FlightPhase.Waiting,
                        Position=i==0?a:i==1?b:new Vector3(-350,400,-270),Velocity=new Vector3(12,-5,18)}).ToArray()};
                // A peer receives these same positions and phases through the codec.
                using(var stream=new MemoryStream())
                using(var writer=new BinaryWriter(stream))
                {
                    SquadNet.WriteState(writer,SquadState.Capture(squad));stream.Position=0;
                    squad.Flight.Clean();
                    squad.Flight=SquadNet.ReadState(new BinaryReader(stream)).Flight;
                }
                squad.Flight.Render(squad);
                var expected=origin.ToLocalPosition()+(a+b)*.5f+Vector3.up;
                void Verify(Vector3 point)
                {
                    Check(AirborneTracking.Position(squad.Vehicle,out var center,out _)&&Vector3.Distance(center,point)<.03f,
                        "Airborne follow included waiting/dead soldiers or the distant root.");
                    icon.UpdateIcon(mapScale,1f,mapRoot.transform,false);
                    var map=point.ToGlobalPosition().AsVector3()*mapScale;
                    Check(Vector3.Distance(image.transform.localPosition,new Vector3(map.x,map.z,0))<.03f,
                        "Native tactical-map icon stayed at the root instead of the living airborne members.");
                    var pivot=F.Get<Transform>(camera,"cameraPivot");
                    pivot.SetParent(squad.Vehicle.rb.transform,false);
                    var orbit=camera.currentState;
                    F.Set(orbit,"follow1",squad.Vehicle.rb);
                    F.Set(orbit,"follow2",null);
                    AccessTools.Method(typeof(CameraOrbitState),"CameraMotion").Invoke(orbit,new object[]{camera});
                    Check(Vector3.Distance(pivot.position,point)<.03f&&camera.followingUnit==squad.Vehicle,
                        "Native orbit camera did not follow the airborne group with its original unit selected.");
                }
                Verify(expected);
                if(mode==2)
                {
                    var before=Datum.originPosition;
                    var rebasing=FloatingOrigin.Instance;
                    var activeScene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                    var datum=Datum.origin;
                    // The additive camera fixture can place the native datum
                    // outside the active Encyclopedia scene. Native shifts
                    // enumerate only roots in the active scene.
                    if(datum.gameObject.scene!=activeScene)
                    {
                        var localDatum=new GameObject("Airborne fixture datum");
                        localDatum.transform.position=before;
                        Datum.SetOrigin(localDatum.transform);
                    }
                    float step=F.Get<float>(rebasing,"originShiftStep");
                    float shift=Mathf.Max(F.Get<float>(rebasing,"threshold")+512f,step*2f);
                    rebasing.OriginShift(new Vector3(shift,step,step));
                    Check((Datum.originPosition-before).sqrMagnitude>100f,
                        "Fixture did not shift the world origin. Step="+step+" offset="+shift+
                        " datum="+Datum.origin.position+" active scene="+activeScene.name+".");
                    squad.Flight.Render(squad);
                    Verify(origin.ToLocalPosition()+(a+b)*.5f+Vector3.up);
                }
            }
            squad.Flight.Clean();
            squad.Flight=null;
            squad.SetMode(SquadMode.Ground,0,0);
            AccessTools.Method(typeof(CameraOrbitState),"CameraMotion").Invoke(camera.currentState,new object[]{camera});
            Check(!AirborneTracking.Position(squad.Vehicle,out _,out _)&&
                F.Get<Transform>(camera,"cameraPivot").localPosition==Vector3.zero,
                "Ground spectator did not return to the normal follow position.");
            File.AppendAllText(file,"PASS native tactical map and orbit tracked the live standard, HALO and HAHO snapshots across a real rebase. Waiting/dead ignored and ground follow restored.\n");
            UnityEngine.Object.Destroy(mapRoot);
        }
    }
}
