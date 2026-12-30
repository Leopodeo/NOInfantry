using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One hierarchy walk per adopted visual. Reading Transform.name crosses
    // into Unity and allocates a string, so only read each name once.
    internal sealed class SoldierRigIndex : IDisposable
    {
        // Rig construction runs on the main thread. Take the scratch object
        // out of circulation until the caller finishes, including nested binds.
        static SoldierRigIndex spare;
        readonly List<Transform> hierarchy=new List<Transform>(128);
        readonly Dictionary<string,Transform> first=new Dictionary<string,Transform>(128,StringComparer.Ordinal);
        SoldierRigIndex(){}

        internal static SoldierRigIndex Open(GameObject model)
        {
            var index=spare??new SoldierRigIndex();
            spare=null;
            model.GetComponentsInChildren(true,index.hierarchy);
            foreach(var joint in index.hierarchy)
            {
                if(!joint)continue;
                string name=joint.name;
                // Preserve the original hierarchy order for duplicate names.
                if(name!=null&&!index.first.ContainsKey(name))index.first.Add(name,joint);
            }
            return index;
        }

        internal Transform this[string name]=>first.TryGetValue(name,out var joint)?joint:null;
        public void Dispose()
        {
            hierarchy.Clear();
            first.Clear();
            spare=this;
        }
    }
}
