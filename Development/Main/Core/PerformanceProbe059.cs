using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Owned self-test entry only. A reproducible, rendered no-infantry control;
    // not a claim to reproduce the player's exact cockpit/free-flight mission.
    internal static class PerformanceProbe059
    {
        internal static async UniTask Run(FactionHQ own)
        {
            if(Squad.Live.Count!=0)throw new Exception("Performance control must have zero infantry.");
            RaycastHit floor;Vector3 location=Vector3.zero;bool found=false;
            foreach(var candidate in new[]{new Vector3(240,3000,0),new Vector3(1500,3000,0),new Vector3(0,3000,1500)})
                if(Physics.Raycast(candidate,Vector3.down,out floor,6000,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)&&floor.point.y>Datum.LocalSeaY)
                {location=floor.point+Vector3.up*250;found=true;break;}
            if(!found)location=new Vector3(0,500,0);
            var d=Encyclopedia.i.aircraft.First(a=>a.unitName.Contains("Ibis"));var loadout=new Loadout();
            foreach(var set in d.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)loadout.WeaponSlots().Add(null);
            var aircraft=Spawner.i.SpawnAircraft(null,d.unitPrefab,loadout,1,default(LiveryKey),location.ToGlobalPosition(),Quaternion.identity,Vector3.zero,null,null,"Empty performance control",1,1);
            aircraft.HQ.Value=own;UnitRegistry.persistentUnitLookup[aircraft.persistentID]=new PersistentUnit(aircraft,aircraft.persistentID);await UniTask.Delay(300);
            foreach(var body in aircraft.GetAllParts().Where(p=>p?.rb!=null).Select(p=>p.rb).Distinct()){body.isKinematic=true;body.useGravity=false;}
            foreach(var camera in Camera.allCameras){if(camera.CompareTag("MainCamera"))camera.tag="Untagged";camera.enabled=false;}
            var view=new GameObject("Performance control camera").AddComponent<Camera>();view.tag="MainCamera";view.fieldOfView=65;
            view.transform.position=aircraft.transform.position-aircraft.transform.forward*14+Vector3.up*4;
            view.transform.LookAt(aircraft.transform.position);
            await UniTask.Delay(TimeSpan.FromSeconds(8),ignoreTimeScale:true);
            if(Transport.Fresh(aircraft).Length!=0||Squad.Live.Count!=0)throw new Exception("Control acquired infantry cargo/units.");
            FrameHitchCapture.LastPath=null;FrameHitchCapture.Start(35f);
            float until=Time.realtimeSinceStartup+45;
            while(FrameHitchCapture.Active&&Time.realtimeSinceStartup<until)await UniTask.Yield();
            if(FrameHitchCapture.Active||FrameHitchCapture.LastPath==null)throw new Exception("Frame trace did not finish.");
            var plugins=string.Join("\n",BepInEx.Bootstrap.Chainloader.PluginInfos.Values.Select(p=>p.Metadata.GUID+" "+p.Metadata.Version));
            File.WriteAllText(Path.Combine(BepInEx.Paths.GameRootPath,"performance059.txt"),
                "CONTROL: rendered native world, one fixed Ibis, no infantry or infantry cargo; not normal player cockpit flight.\n"+
                "Version="+Plugin.Version+"\nSquads="+Squad.Live.Count+"\nRegistryUnits="+UnitRegistry.allUnits.Count+"\nTrace="+FrameHitchCapture.LastPath+"\nPlugins:\n"+plugins+"\n");
            Plugin.Log.LogInfo("PERFORMANCE059 completed rendered zero-infantry trace: "+FrameHitchCapture.LastPath);
        }
    }
}
