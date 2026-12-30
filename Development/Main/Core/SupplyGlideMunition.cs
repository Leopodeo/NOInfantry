using System;
using System.Linq;
using HarmonyLib;
using Mirage;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static class SupplyGlideMunition
    {
        internal static MissileDefinition Definition;

        internal static void Install(Encyclopedia encyclopedia)
        {
            if(Definition==null)
            {
                GrasshopperAudio.FindCruiseLoop(encyclopedia);
                var donor=encyclopedia.missiles.First(d=>d.jsonKey=="bomb_penetrator1"&&d.unitPrefab!=null);
                var vortex=encyclopedia.aircraft.First(d=>(d.unitName??"").IndexOf("Vortex",StringComparison.OrdinalIgnoreCase)>=0);
                var definition=Object.Instantiate(donor);
                definition.name=definition.jsonKey="LEO_GRASSHOPPER_MUNITION";
                definition.unitName=definition.bogeyName=SupplyGlideStore.Title;
                definition.code="Grasshopper";
                definition.description="Powered supply aircraft store carrying a recoverable ammunition cache.";
                definition.radarSize=vortex.radarSize*.5f;
                definition.visibleRange=850f;
                definition.iconRange=850f;
                definition.friendlyIcon=definition.hostileIcon=definition.mapIcon=SupplyGlideView.Icon();
                definition.mapOrient=true;
                definition.mass=FieldStructures.Definitions[0].mass;
                definition.length=1.65f;
                definition.width=3.0f;
                definition.height=.50f;
                var prefab=Object.Instantiate(donor.unitPrefab,Catalog.Templates.transform,false);
                prefab.name=definition.jsonKey;
                definition.unitPrefab=prefab;
                var round=prefab.GetComponent<Missile>();
                round.definition=definition;
                prefab.GetComponent<NetworkIdentity>().PrefabHash=1280198348;
                F.Set(round,"blastYield",0f);
                F.Set(round,"pierceDamage",0f);
                F.Set(round,"impactFuse",false);
                F.Set(round,"mass",definition.mass);
                var motors=AccessTools.Field(typeof(Missile),"motors");
                motors.SetValue(round,Array.CreateInstance(motors.FieldType.GetElementType(),0));
                foreach(var seeker in prefab.GetComponentsInChildren<MissileSeeker>(true))Object.DestroyImmediate(seeker);
                // Missile.Awake gets this component off the root. LocalStart
                // invokes Initialize unconditionally on a network spawn. The
                // stock base implementation is a no-op. It leaves motion and
                // delivery entirely in SupplyGlideFlight and has no target code.
                prefab.AddComponent<MissileSeeker>().enabled=false;
                foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
                foreach(var audio in prefab.GetComponentsInChildren<AudioSource>(true))audio.mute=true;
                foreach(var collider in prefab.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(collider);
                var body=prefab.AddComponent<BoxCollider>();
                body.size=new Vector3(.52f,.45f,1.58f);
                body.excludeLayers=PhysicsLayers.Everything;
                body.layerOverridePriority=int.MaxValue;
                var info=Object.Instantiate(round.GetWeaponInfo());
                info.name=info.weaponName=definition.unitName;
                info.shortName=definition.code;
                info.blastDamage=info.pierceDamage=0f;
                F.Set(round,"info",info);
                prefab.AddComponent<SupplyGlideFlight>();
                Definition=definition;
            }
            if(!encyclopedia.missiles.Contains(Definition))encyclopedia.missiles.Add(Definition);
        }

        internal static bool Is(Unit unit)=>unit!=null&&Definition!=null&&unit.definition==Definition;

        [HarmonyPatch(typeof(Missile),"FixedUpdate")]
        private static class ScriptedFlight
        {
            private static bool Prefix(Missile __instance)=>!Is(__instance);
        }
    }
}
