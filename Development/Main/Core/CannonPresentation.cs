using System.Linq;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class CannonPresentation
    {
        internal static Gun Donor;
        internal static void FindNative(Encyclopedia encyclopedia)
        {
            foreach(var d in encyclopedia.buildings)
            {
                if(d.unitPrefab==null||d.name.StartsWith(Catalog.Prefix))continue;
                foreach(var gun in d.unitPrefab.GetComponentsInChildren<Gun>(true))
                {
                    var text=(d.name+" "+gun.info?.weaponName+" "+gun.info?.shortName).ToLowerInvariant();
                    if(text.Contains("23")&&((F.Get<AudioClip[]>(gun,"fireSounds")?.Length??0)>0||F.Get<AudioClip>(gun,"fireSustained")!=null||F.Get<AudioClip>(gun,"fireStart")!=null))
                    {Donor=gun;Plugin.Log.LogInfo("Native 23mm effects donor: "+text);return;}

                }
            }
            Plugin.Log.LogWarning("No native 23mm audio donor resolved; retaining the working gun audio.");
        }
        internal static void Configure(Gun gun,Transform muzzle)
        {
            F.Set(gun,"tracerRatio",1);F.Set(gun,"tracerSize",Mathf.Max(.5f,Plugin.GunTracerSize.Value));F.Set(gun,"tracerColor",new Color(1f,.53f,.16f,1f));
            if(Donor!=null)
            {
                F.Set(gun,"fireSounds",(F.Get<AudioClip[]>(Donor,"fireSounds")??new AudioClip[0]).ToArray());
                foreach(var field in new[]{"fireStart","fireSustained","fireEnd"})F.Set(gun,field,F.Get<AudioClip>(Donor,field));
                F.Set(gun,"pitch",1f);F.Set(gun,"modifyPitch",false);F.Set(gun,"volume",Mathf.Max(.65f,F.Get<float>(Donor,"volume")));
                var particles=F.Get<ParticleSystem[]>(Donor,"muzzleParticles");
                if(particles!=null&&particles.Any(p=>p!=null)){var originals=F.Get<ParticleSystem[]>(gun,"muzzleParticles");if(originals!=null)foreach(var p in originals)if(p!=null)p.gameObject.SetActive(false);F.Set(gun,"muzzleParticles",particles.Where(p=>p!=null).Select(p=>{var clone=Object.Instantiate(p.gameObject,muzzle,false);clone.transform.localPosition=Vector3.zero;clone.transform.localRotation=Quaternion.identity;clone.transform.localScale=p.transform.localScale*.7f;clone.SetActive(true);return clone.GetComponent<ParticleSystem>();}).ToArray());}
            }
            if(gun.GetComponent<CannonShotSmoke>()==null)gun.gameObject.AddComponent<CannonShotSmoke>();
        }
    }
    internal sealed class CannonShotSmoke:MonoBehaviour
    {
        private GameObject puff;private ParticleSystem[] particles;
        internal int Shots;
        internal void Shot()
        {
            Shots++;
            if(puff==null)
            {
                var muzzle=F.Get<Transform[]>(GetComponent<Gun>(),"muzzles")[0];
                if(GameAssets.i?.contactSmoke==null)return;
                puff=Instantiate(GameAssets.i.contactSmoke,muzzle,false);puff.name="23mm native muzzle gas";
                particles=puff.GetComponentsInChildren<ParticleSystem>(true);
                foreach(var p in particles){p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);var main=p.main;main.loop=false;main.duration=1;main.startLifetime=.65f;main.startSize=.28f;main.startSpeed=.8f;main.startColor=new Color(.63f,.61f,.55f,.35f);main.maxParticles=32;main.simulationSpace=ParticleSystemSimulationSpace.World;main.stopAction=ParticleSystemStopAction.None;var e=p.emission;e.enabled=false;}
            }
            foreach(var p in particles)if(p!=null){if(!p.isPlaying)p.Play(false);p.Emit(2);}
        }
        private void OnDestroy(){if(puff!=null)Destroy(puff);}
    }
    [HarmonyPatch(typeof(Gun),"ShotSound")]
    internal static class CannonConfirmedShot
    {
        private static void Postfix(Gun __instance)
        {
            var effect=__instance.GetComponent<CannonShotSmoke>();
            if(effect!=null)effect.Shot();
            var unit=__instance.attachedUnit;
            if(unit!=null && unit.TryGetComponent<FieldWeapon>(out var mount)&&mount.StationView!=null)
                mount.StationView.Fired(__instance);
        }
    }
}
