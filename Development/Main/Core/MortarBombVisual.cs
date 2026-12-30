using UnityEngine;
using UnityEngine.Rendering;
namespace NOInfantry.Squads
{
    // Original mortar-bomb geometry; no extracted artillery/third-party mesh.
    // Native Missile remains responsible for guidance, collision and damage.
    internal static class MortarBombVisual
    {
        private static Mesh retiredMesh;
        internal static void Attach(MissileDefinition definition,bool heavy,float prefabScale)
        {
            var root=definition.unitPrefab;
            if(retiredMesh==null)retiredMesh=new Mesh{name="NOInfantry retired artillery body"};
            foreach(var r in root.GetComponentsInChildren<Renderer>(true))
            {
                // forceRenderingOff is a runtime property and is not preserved
                // by native prefab cloning. Empty the old visual mesh reference
                // as well, while retaining components referenced by game code.
                if(r is MeshRenderer){var filter=r.GetComponent<MeshFilter>();if(filter!=null)filter.sharedMesh=retiredMesh;r.enabled=false;r.forceRenderingOff=true;}
                var skin=r as SkinnedMeshRenderer;if(skin!=null){skin.sharedMesh=retiredMesh;skin.enabled=false;skin.forceRenderingOff=true;}
            }
            foreach(var lod in root.GetComponentsInChildren<LODGroup>(true))Object.DestroyImmediate(lod);
            var mesh=ModelAssets.Get("custom mortar bomb",SupportEquipmentModels.MortarBomb);
            var model=ModelAssets.MeshObject(heavy?"Custom 120 mm mortar bomb":"Custom 81 mm mortar bomb",root.transform,Vector3.zero,mesh);
            float size=heavy?120f/81f:1f;model.transform.localScale=Vector3.one*(size/prefabScale);
            model.shadowCastingMode=ShadowCastingMode.Off;
            var group=root.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.00002f,new Renderer[]{model})});group.RecalculateBounds();
            // Native tangible/collision activation is preserved. Match a native
            // capsule/sphere envelope to the custom calibre when available.
            foreach(var collider in root.GetComponentsInChildren<Collider>(true))
            {
                var capsule=collider as CapsuleCollider;
                if(capsule!=null){capsule.direction=2;capsule.radius=.041f*size/prefabScale;capsule.height=.54f*size/prefabScale;capsule.center=Vector3.zero;}
                var sphere=collider as SphereCollider;if(sphere!=null)sphere.radius=.041f*size/prefabScale;
            }
        }
    }
}
