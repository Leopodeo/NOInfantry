using UnityEngine;
using System;
using System.Linq;
namespace NOInfantry.Squads
{
    // Infantry belongs on the main structural body, not its700kg
    // detachable cockpit or a jointed floor panel. Fall back to the native
    // cargo floor when no separate main-body part is available.
    internal static class PayloadStructure
    {
        internal static bool Tarantula(Aircraft a)=>a!=null&&a.definition!=null&&(a.definition.unitName??" ").IndexOf("Tarantula",StringComparison.OrdinalIgnoreCase)>=0;
        internal static UnitPart For(Aircraft a)
        {
            if(a==null)return null;
            if(MercatorCompatibility.Is(a.definition))return a.GetComponent<AeroPart>();
            if(Tarantula(a)&&a.weaponManager!=null)
            {
                var main=a.GetComponent<UnitPart>();
                if(main==null)main=a.GetAllParts().FirstOrDefault(p=>p!=null&&p.rb==a.rb);
                if(main==null)main=a.GetComponentsInChildren<UnitPart>(true).FirstOrDefault(p=>p.GetComponent<Rigidbody>()==a.GetComponent<Rigidbody>());
                if(main!=null&&main!=a.cockpit)return main;
                var part=a.weaponManager.hardpointSets.Where(s=>!CargoConfiguration.Extra(s)&&s.weaponOptions.Any(w=>w!=null&&w.Cargo)).SelectMany(s=>s.hardpoints).Select(h=>h.part).FirstOrDefault(p=>p!=null&&p!=a.cockpit&&p.name.IndexOf("floor",StringComparison.OrdinalIgnoreCase)>=0);
                if(part!=null)return part;
            }
            return a.cockpit;
        }
    }
}
