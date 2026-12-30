using System;using System.Linq;using UnityEngine;using Mirage;using HarmonyLib;
namespace NOInfantry.Squads
{
    internal static class FieldDefenses
    {
        internal static readonly BuildingDefinition[] Definitions=new BuildingDefinition[2];
        internal static void Build(Encyclopedia e)
        {
            for(int kind=0;kind<2;kind++)
            {
                if(Definitions[kind]!=null){if(!e.buildings.Contains(Definitions[kind]))e.buildings.Add(Definitions[kind]);continue;}
                var source=e.buildings.First(d=>d.jsonKey==(kind==0?"gabionBunker1":"pillbox"));
                var d=UnityEngine.Object.Instantiate(source);d.name=d.jsonKey=kind==0?"LEO_ENGINEER_BUNKER":"LEO_ENGINEER_PILLBOX";d.unitName=d.bogeyName=d.code=kind==0?"Infantry Bunker":"Infantry Pillbox";d.description="Engineer-built native defensive position. Requires two living infantry operators. Trained crew operate it more efficiently. Native weapons, protection and destruction.";
                var go=UnityEngine.Object.Instantiate(source.unitPrefab,Catalog.Templates.transform,false);d.unitPrefab=go;go.name=d.name;var unit=go.GetComponent<Unit>();unit.definition=d;go.GetComponent<NetworkIdentity>().PrefabHash=1280298260+kind;
                foreach(var p in go.GetComponentsInChildren<UnitPart>(true))p.parentUnit=unit;
                foreach(var t in go.GetComponentsInChildren<Turret>(true)){F.Set(t,"attachedUnit",unit);foreach(var w in t.GetComponentsInChildren<Weapon>(true)){w.attachedUnit=unit;w.info=UnityEngine.Object.Instantiate(w.info);w.Rearmable=true;}}
                var turrets=go.GetComponentsInChildren<Turret>(true);if(turrets.Length==0)throw new InvalidOperationException("Native defense has no turret: "+source.jsonKey);
                var state=go.AddComponent<FieldWeapon>();go.AddComponent<FieldDefenseAccess>();state.Vehicle=unit;state.Kind=4+kind;state.Turret=turrets[0];state.Gun=go.GetComponentInChildren<Gun>(true);
                foreach(var r in go.GetComponentsInChildren<Renderer>(true)){string text=(r.name+" "+(r.GetComponent<MeshFilter>()?.sharedMesh?.name??"")).ToLowerInvariant();if(text.Contains("crew")||text.Contains("soldier"))r.enabled=false;}
                Definitions[kind]=d;e.buildings.Add(d);go.SetActive(true);
            }
        }
        internal static Unit Spawn(int kind,Squad s,Vector3 at)
        {var u=Spawner.i.SpawnUnit(Definitions[kind],at+Vector3.up*FieldDefenseAccess.Foundation(kind),s.transform.rotation,Vector3.zero,s.Vehicle,null);u.HQ.Value=s.Vehicle.HQ.Value;UnitRegistry.persistentUnitLookup[u.persistentID]=new PersistentUnit(u,u.persistentID);return u;}
    }
}
