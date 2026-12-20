using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // End-to-end rope-anchor acceptance on a real solid building roof (R238).
    // Spawns an Ibis over FactoryTall's roof and drives FastRope.Validate/TryLane.
    // Controlled offline host; not a player or remote claim.
    internal static class RoofRopeChecks
    {
        private static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
        private static void Record(string text)
        {File.AppendAllText(Path.Combine(BepInEx.Paths.GameRootPath,"roofrope.txt"),text+"\n");Plugin.Log.LogInfo("ROOFROPE "+text);}

        internal static async UniTask Run()
        {
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"roofrope.txt"),
                "Real Ibis rope-anchor acceptance on a solid building roof (R238); controlled offline host.\n");
            if(MissionManager.i==null)
            {
                var clock=new GameObject("ROOFROPE clock");clock.SetActive(false);clock.AddComponent<Mirage.NetworkIdentity>();
                clock.AddComponent<MissionManager>().enabled=false;clock.SetActive(true);
            }
            float baseY=Mathf.Max(0,Datum.LocalSeaY)+40f;
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="roofrope floor";floor.layer=PhysicsLayers.Statics;
            floor.transform.position=new Vector3(0,baseY-.5f,0);floor.transform.localScale=new Vector3(600,1,600);Physics.SyncTransforms();

            var buildingDef=Encyclopedia.i.buildings.First(d=>d.name=="FactoryTall");
            var building=Spawner.i.SpawnUnit(buildingDef,new Vector3(0,baseY,200),Quaternion.identity,Vector3.zero,null,null);
            await UniTask.Delay(400);
            Check(building!=null,"FactoryTall did not spawn.");
            RaycastHit roof;
            Check(Physics.Raycast(new Vector3(0,baseY+200,200),Vector3.down,out roof,400,WalkSurface.Mask,QueryTriggerInteraction.Ignore),
                "No solid FactoryTall roof in the walkable mask.");
            float roofY=roof.point.y;
            Record("FactoryTall roof y="+roofY.ToString("F1")+" normalY="+roof.normal.y.ToString("F2"));

            var ibisDef=Encyclopedia.i.aircraft.First(d=>d.unitName.Contains("Ibis"));
            var loadout=new Loadout();
            foreach(var set in ibisDef.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var aircraft=Spawner.i.SpawnAircraft(null,ibisDef.unitPrefab,loadout,1,default(LiveryKey),
                new Vector3(0,roofY+8f,200).ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Roof rope Ibis",1,1);
            await UniTask.Delay(300);
            foreach(var body in aircraft.GetAllParts().Where(p=>p!=null&&p.rb!=null).Select(p=>p.rb).Distinct())body.isKinematic=true;
            F.Set(aircraft,"radarAlt",8f);
            Record("Ibis y="+aircraft.transform.position.y.ToString("F1")+" supported="+Transport.Supported(aircraft.definition)+
                " chimera="+ChimeraCompatibility.Is(aircraft.definition)+" landed="+aircraft.IsLanded()+" overWater="+Transport.OverWater(aircraft));

            string error;
            bool valid=FastRope.Validate(aircraft,out error);
            Record("Validate="+valid+(valid?"":" err="+error));
            Check(valid,"Fast rope refused a solid building roof: "+error);
            int accepted=0;
            foreach(int portal in FastRope.Portals(aircraft))
            {
                FastRope.Lane lane;string reason;
                if(!FastRope.TryLane(aircraft,portal,out lane,out reason)){Record("  portal "+portal+" REFUSED: "+reason);continue;}
                Record("  portal "+portal+" foot.y="+lane.Foot.y.ToString("F1")+" height="+(lane.Top.y-lane.Foot.y).ToString("F1"));
                Check(Mathf.Abs(lane.Foot.y-roofY)<2.5f,"Rope foot missed the roof: foot="+lane.Foot.y.ToString("F1")+" roof="+roofY.ToString("F1"));
                accepted++;
            }
            Check(accepted>0,"No rope lane anchored onto the solid roof.");
            Record("PASS: solid FactoryTall roof accepted as a rope anchor on all "+accepted+" selected lane(s).");
            UnityEngine.Object.Destroy(floor);
            Application.Quit(0);
        }
    }
}
