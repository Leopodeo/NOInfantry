using System;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Optional asset-name adapter. No Aryx assembly dependency or copied assets.
    internal static class ChimeraCompatibility
    {
        internal static bool Is(AircraftDefinition d){return d!=null&&d.jsonKey=="Aryx_CargoPlane1";}
        internal static bool RampMesh(MeshFilter m){return m!=null&&m.sharedMesh!=null&&(m.name=="ramp"||m.name=="Aryx_Cargo1_Ramp");}
        internal static bool FloorMesh(Aircraft a,MeshFilter m)
        {return Is(a.definition)?m.name=="CargoBay_Floor":m.name=="floor"||m.name=="floor_F"||m.name=="floor_R";}
        private static float next;
        private static AircraftDefinition registered;
        internal static void Tick()
        {
            if(!Catalog.Ready||registered!=null||Time.realtimeSinceStartup<next||Encyclopedia.i==null)return;
            next=Time.realtimeSinceStartup+2f;
            var d=Encyclopedia.i.aircraft.FirstOrDefault(Is);if(d==null)return;
            var a=d.unitPrefab==null?null:d.unitPrefab.GetComponent<Aircraft>();if(a==null)return;
            if(!a.GetComponentsInChildren<MeshFilter>(true).Any(m=>FloorMesh(a,m))||!a.GetComponentsInChildren<MeshFilter>(true).Any(RampMesh)||!a.weaponManager.hardpointSets.Any(h=>h.weaponOptions.Any(m=>m!=null&&m.Cargo)))return;
            Catalog.InjectTransport(d);registered=d;
            Plugin.Log.LogInfo("Optional MC-260 Chimera infantry cargo enabled: native rear ramp, cabin and cargo selectors; fixed-wing fast-rope excluded.");
        }
    }
}
