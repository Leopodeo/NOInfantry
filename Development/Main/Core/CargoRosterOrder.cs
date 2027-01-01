using System;
using System.Linq;

namespace NOInfantry.Squads
{
    // UI order only. Catalogue indices, hashes, cargo arrays and callbacks
    // retain the original indices, including the distinct mortar and AA mounts.
    internal static class CargoRosterOrder
    {
        // The preferred display order is not an eligibility list. Include
        // every multi-person team, including extensions registered at startup.
        // Capacity, available mounts and insertion limits are checked per bay.
        private static readonly string[][] order={
            new[]{"STANDARD_SQUAD","RIFLE_SQUAD","ASSAULT_SQUAD","MOTORBIKE","MOTORBIKE_4","MOTORBIKE_2",
                GroundTransportEditor.MechanizedSquad,GroundTransportEditor.MechanizedTeam},
            new[]{"AT_SQUAD","MG_TEAM","MANPADS","GROUND_MORTAR","CANNON120","RCL_TEAM",Crockett.Key,"CREWMEN"},
            new[]{"SUPPLY_TEAM","ENGINEER"},
            new[]{"RECON",GroundDroneLauncher.TeamKey,FpvSquad.Key,FpvSquad.WingKey,"SNIPER_TEAM","FIELD_SPOTTER","CSAR_SF","SAR_TEAM"},
            new[]{"PARATROOPER","PARA_AT","PARA_CANNON120","PARA_SUPPLY","MORTAR","PARA_AA","GREEN_LIGHT"}
        };
        private static int[] categories;
        private static TeamSpec[] source;
        internal static int[] Indices;
        static CargoRosterOrder(){Refresh();}
        internal static int Category(int index)=>categories[index];
        internal static void Refresh()
        {
            var specs=Catalog.Specs;
            if(ReferenceEquals(specs,source))return;
            categories=new int[specs.Length];
            var rank=new int[specs.Length];
            for(int i=0;i<specs.Length;i++)
            {
                var spec=specs[i];
                if(spec.Members.Length<=1)continue;
                // New teams default to the end of Ground or Airborne.
                categories[i]=ParachutePlan.Capable(spec)?5:1;
                rank[i]=int.MaxValue;
                for(int g=0;g<order.Length;g++)
                {
                    int at=Array.IndexOf(order[g],spec.Key);
                    if(at<0)continue;
                    categories[i]=g+1;rank[i]=at;
                    break;
                }
            }
            Indices=Enumerable.Range(0,specs.Length).Where(i=>categories[i]>0)
                .OrderBy(i=>categories[i]).ThenBy(i=>rank[i]).ToArray();
            source=specs;
        }
    }
}
