using System;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class DemolitionBlastEffects
    {
        internal static void Build(Missile charge,Missile auger)
        {
            var target=F.Get<object>(charge,"warhead");var donor=F.Get<object>(auger,"warhead");
            string[] fields={"airEffect","armorEffect","terrainEffect","waterSurfaceEffect","underwaterEffect"};
            var damageSeed=fields.Select(f=>F.Get<GameObject>(donor,f)).FirstOrDefault(g=>g!=null&&g.GetComponentInChildren<Shockwave>(true)!=null);
            if(damageSeed==null)throw new InvalidOperationException("Native Auger shockwave damage effect is missing.");
            foreach(var field in fields)
            {
                var small=F.Get<GameObject>(target,field);if(small==null)continue;
                var effect=new GameObject("Infantry compact demolition "+field);effect.transform.SetParent(Catalog.Templates.transform,false);
                var damage=UnityEngine.Object.Instantiate(damageSeed,effect.transform,false);damage.name="Native blast damage (invisible)";
                Suppress(damage);
                foreach(var wave in damage.GetComponentsInChildren<Shockwave>(true))
                {
                    foreach(string decal in new[]{"groundDecal","waterDecal"})
                    {
                        var original=F.Get<GameObject>(wave,decal);if(original==null)continue;
                        var hidden=UnityEngine.Object.Instantiate(original,Catalog.Templates.transform,false);Suppress(hidden);F.Set(wave,decal,hidden);
                    }
                }
                var visual=UnityEngine.Object.Instantiate(small,effect.transform,false);visual.name="Compact artillery visual";
                foreach(var wave in visual.GetComponentsInChildren<Shockwave>(true))UnityEngine.Object.DestroyImmediate(wave);
                effect.AddComponent<CompactDemolitionBlast>();F.Set(target,field,effect);
            }
        }
        private static void Suppress(GameObject value)
        {
            foreach(var renderer in value.GetComponentsInChildren<Renderer>(true))renderer.forceRenderingOff=true;
            foreach(var particle in value.GetComponentsInChildren<ParticleSystem>(true)){var main=particle.main;main.playOnAwake=false;particle.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}
            foreach(var light in value.GetComponentsInChildren<Light>(true))light.enabled=false;
            foreach(var audio in value.GetComponentsInChildren<AudioSource>(true)){audio.Stop();audio.enabled=false;}
            foreach(var behaviour in value.GetComponentsInChildren<Behaviour>(true))
                if(!(behaviour is Shockwave))behaviour.enabled=false;
        }
    }
    // The native Shockwave owns blast physics/damage; this bounds the lifetime
    // of its invisible parent and leaves only the small artillery effect visible.
    public sealed class CompactDemolitionBlast:MonoBehaviour
    {
        private void Start(){Destroy(gameObject,14f);}
    }
}
