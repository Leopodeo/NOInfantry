using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class WaterDropChecks022
    {
        private static string Report=>Path.Combine(BepInEx.Paths.GameRootPath,"water022.txt");
        private static void Check(bool value,string reason){if(!value)throw new InvalidOperationException(reason);}
        private static void Record(string value)
        {
            File.AppendAllText(Report,value+Environment.NewLine);
            Plugin.Log.LogInfo("WATER "+value);
        }
        private static bool SuppressHQSceneSetup()=>false;
        private static bool ActiveMission(ref bool __result)
        {
            __result=true;
            return false;
        }

        private static Vector3 OpenWater()
        {
            float sea=Datum.LocalSeaY;
            foreach (int distance in new[]{5800,10000,18000,26000})
            {
                foreach (var direction in new[]{Vector3.forward,Vector3.left,Vector3.right,Vector3.back})
                {
                    Vector3 point=direction*distance+Vector3.up*(sea+82f);
                    bool dry=false;
                    for(int x=-1;x<=1&&!dry;x++)for(int z=-1;z<=1&&!dry;z++)
                    {
                        var probe=point+new Vector3(x*1200,4000,z*1200);
                        dry=Physics.Raycast(probe,Vector3.down,out var hit,4200,
                            PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore)&&hit.point.y>=sea-.1f;
                    }
                    if(!dry)return point;
                }
            }
            throw new InvalidOperationException("No open water in the test corridor.");
        }

        private static Squad Aboard(Aircraft carrier,FactionHQ faction,int offset)
        {
            var vehicle=Spawner.i.SpawnVehicle(Catalog.Definitions[5].unitPrefab,carrier.transform.position.ToGlobalPosition(),
                Quaternion.identity,Vector3.zero,null,"Water insertion survivors",1,true,null);
            vehicle.HQ.Value=faction;
            UnitRegistry.persistentUnitLookup[vehicle.persistentID]=new PersistentUnit(vehicle,vehicle.persistentID);
            var squad=vehicle.GetComponent<Squad>();
            squad.Initialize();
            squad.SetMode(SquadMode.Carried,carrier.persistentID.Id,offset);
            return squad;
        }

        internal static async UniTask Run()
        {
            File.WriteAllText(Report,"Over-water native release and LZ mode selection."+Environment.NewLine);
            var position=OpenWater();
            var definition=Encyclopedia.i.aircraft.First(a=>a.unitName.Contains("Ibis"));
            var loadout=new Loadout();
            bool mounted=false;
            foreach (var set in definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
            {
                var mount=!mounted && set.weaponOptions.Contains(Catalog.CargoMounts[5]) ? Catalog.CargoMounts[5] : null;
                loadout.WeaponSlots().Add(mount);
                mounted|=mount!=null;
            }
            Check(mounted,"Missing native Ibis cargo mount.");
            var carrier=Spawner.i.SpawnAircraft(null,definition.unitPrefab,loadout,1,default(LiveryKey),
                position.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Sea insertion fixture",1,1);
            await UniTask.Delay(180);
            try { carrier.weaponManager.InitializeWeaponManager(); }
            catch (NullReferenceException ex)
            {
                if (CombatHUD.i!=null || !ex.StackTrace.Contains("OrganizeWeaponStations") || Transport.Fresh(carrier).Length!=1) throw;
            }
            UnitRegistry.persistentUnitLookup[carrier.persistentID]=new PersistentUnit(carrier,carrier.persistentID);
            var rampBodies=Dismount.RampDoors(carrier).OfType<CargoRamp>().Select(r=>F.Get<AeroPart>(r,"rampPart").rb).ToArray();
            foreach (var part in carrier.GetAllParts().Where(p=>p!=null && p.rb!=null))
                part.rb.isKinematic=!rampBodies.Contains(part.rb);
            F.Set(carrier,"radarAlt",82f);
            Check(Transport.OverWater(carrier) && AirDrop.Validate(carrier,out _),
                "The shared parachute envelope refused the safe open-water flight.");
            Check(!FastRope.Validate(carrier,out _),"An airborne water drop made unsafe roping eligible.");

            var pad=GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.layer=PhysicsLayers.Statics;
            pad.transform.position=new Vector3(position.x+160f,Datum.LocalSeaY+3f,position.z);
            pad.transform.localScale=new Vector3(35f,.5f,35f);
            Physics.SyncTransforms();
            var mark=pad.transform.position.ToGlobalPosition();
            ParachutePlan.Set(carrier,ParachutePlan.MarkLandingZone,true,mark);
            Check(ParachutePlan.For(carrier).Mode==1 && ParachutePlan.For(carrier).HasLZ,"A valid LZ did not select HALO.");
            ParachutePlan.Set(carrier,1,true,mark);
            Check(ParachutePlan.For(carrier).Mode==1,"The pilot could not override the automatic mode.");
            ParachutePlan.Set(carrier,ParachutePlan.MarkLandingZone,true,position.ToGlobalPosition());
            Check(ParachutePlan.For(carrier).Mode==1,"An invalid wet LZ displaced the accepted plan.");
            UnityEngine.Object.Destroy(pad);
            var support=Catalog.Specs[5];
            Check(!AirDrop.Validate(carrier,out _,support) && AirDrop.Validate(carrier,out _,Catalog.Specs[3]),
                "At 82 m above water only standard parachutes should be eligible.");
            Transport.DropLimits(carrier,support,out var haloHeight,out var haloSpeed);
            Check(haloHeight==Plugin.HaloAltitude.Value && float.IsPositiveInfinity(haloSpeed),"Wrong HALO envelope.");
            ParachutePlan.Set(carrier,2,false,default(GlobalPosition));
            Transport.DropLimits(carrier,support,out var hahoHeight,out var hahoSpeed);
            Check(hahoHeight==Plugin.HahoAltitude.Value && float.IsPositiveInfinity(hahoSpeed),"Wrong HAHO envelope.");
            var high=position+Vector3.up*Mathf.Max(Plugin.HaloAltitude.Value,Plugin.HahoAltitude.Value);
            // Translate the whole physical airframe. Moving only the cockpit
            // left the unpinned ramp Rigidbody at the previous low altitude.
            RepairChecks.MoveAircraft(carrier,high-carrier.transform.position);
            carrier.transform.position=high;
            carrier.rb.position=high;
            Physics.SyncTransforms();
            F.Set(carrier,"radarAlt",high.y-Datum.LocalSeaY);
            await UniTask.Delay(220);
            Check(AirDrop.Validate(carrier,out var highReason,support),
                "HAHO rejected open water inside its own envelope: "+highReason+
                " carrier="+carrier.transform.position+" expected="+high+" speed="+carrier.rb.velocity);
            Record("PASS: dry map mark selects HALO, manual mode selection works, wet mark rejected.");

            var saved=Squad.Live.ToArray();
            var cargo=Transport.Fresh(carrier).Single();
            cargo.Fire(carrier,null,Vector3.zero,F.Get<WeaponStation>(cargo,"weaponStation"),default(GlobalPosition));
            await UniTask.Delay(170);
            var fresh=Squad.Live.FirstOrDefault(s=>s!=null && !saved.Contains(s) && s.CarrierId==carrier.persistentID.Id);
            Check(cargo.ammo==0 && fresh!=null && fresh.Mode==SquadMode.Paradropping && fresh.Flight.JumpMode==2,
                "Native fresh cargo selector did not start the over-water HAHO insertion.");

            var hqObject=new GameObject("Water insertion HQ");
            hqObject.SetActive(false);
            hqObject.AddComponent<Mirage.NetworkIdentity>();
            var own=hqObject.AddComponent<FactionHQ>();
            own.enabled=false;
            hqObject.SetActive(true);
            Check(GameManager.GetLocalPlayer<Player>(out var player) && player!=null,"No fixture player.");
            var hqPatch=new Harmony("NOInfantry.WaterFixture");
            hqPatch.Patch(AccessTools.Method(typeof(Player),"HQChanged"),prefix:
                new HarmonyMethod(typeof(WaterDropChecks022),nameof(SuppressHQSceneSetup)));
            var oldHQ=player.HQ;
            var oldAircraft=player.Aircraft;
            try
            {
                AccessTools.Property(typeof(Player),"HQ").SetValue(player,own,null);
                F.Set(player,"<Aircraft>k__BackingField",carrier);
                carrier.HQ.Value=own;
                ParachutePlan.Set(carrier,1,false,default(GlobalPosition));
                var selected=Aboard(carrier,own,5);
                var other=Aboard(carrier,own,10);
                string f7=SquadCommands.Execute(player,selected.Vehicle.persistentID.Id,4,0);
                Check(selected.Mode==SquadMode.Paradropping && selected.Flight.JumpMode==1 &&
                    other.Mode==SquadMode.Carried,"F7 selected release failed: "+f7);
                var missionGetter=AccessTools.PropertyGetter(typeof(MissionManager),"IsRunning");
                hqPatch.Patch(missionGetter,prefix:new HarmonyMethod(typeof(WaterDropChecks022),nameof(ActiveMission)));
                string f6;
                try { f6=Transport.Execute(carrier,15); }
                finally { hqPatch.Unpatch(missionGetter,HarmonyPatchType.Prefix,hqPatch.Id); }
                Check(other.Mode==SquadMode.Paradropping && other.Flight.JumpMode==1,"F6 remaining cargo release failed: "+f6);
                Record("PASS: native HAHO selector and F7/F6 HALO both released over open water.");
                float previous=Time.timeScale;
                try
                {
                    Time.timeScale=3;
                    float started=Time.time;
                    float end=started+110,diagnostic=started+12;
                    while (Time.time<end && (fresh.AliveCount>0 || selected.AliveCount>0 || other.AliveCount>0))
                    {
                        if(Time.time>=diagnostic)
                        {
                            diagnostic+=30;
                            AirDrop.Validate(carrier,out var reason);
                            Record("Water staging ramp="+DoorRouting.Ready(carrier,0)+" carrier="+carrier.transform.position+
                                " radar altitude="+carrier.radarAlt+" envelope="+reason+" phases="+
                                string.Join(" | ",new[]{fresh,selected,other}.Select(s=>s.Flight==null?s.Mode.ToString():
                                    string.Join(",",s.Flight.Members.Select(m=>m.Phase.ToString())))));
                        }
                        await UniTask.Yield();
                    }
                }
                finally { Time.timeScale=previous; }
                var released=new[]{fresh,selected,other};
                Check(released.All(s=>s.AliveCount==0),"Unreachable open-water drops did not resolve splashdown casualties: "+
                    string.Join(", ",released.Select(s=>s.Mode+"/"+s.AliveCount)));
                Record("PASS: all released parachutists resolved splashdown casualties.");
            }
            finally
            {
                F.Set(player,"<Aircraft>k__BackingField",oldAircraft);
                AccessTools.Property(typeof(Player),"HQ").SetValue(player,oldHQ,null);
                hqPatch.UnpatchSelf();
            }
        }
    }
}
