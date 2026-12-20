using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class DMRVisual
    {
        internal static void Add(Transform weapon,Transform muzzle,Transform stock,Vector3 up)
        {
            if(weapon.Find("DMR optic")!=null||stock==null)return;
            var optic=ModelAssets.MeshObject("DMR optic",weapon,Vector3.zero,ModelAssets.Get("airborne DMR optic",b=>{
                b.Cylinder(new Vector3(0,0,-.09f),new Vector3(0,0,.09f),.024f,2,12);
                b.Cylinder(new Vector3(0,0,.09f),new Vector3(0,0,.125f),.033f,4,12);
                b.Box(new Vector3(0,-.036f,-.035f),new Vector3(.036f,.036f,.025f),2);
                b.Box(new Vector3(0,-.036f,.035f),new Vector3(.036f,.036f,.025f),2);
            })).transform;
            // Mesh dimensions are metres, while imported bones may use cm.
            var scale=weapon.lossyScale;
            optic.localScale=new Vector3(1f/Mathf.Max(.0001f,Mathf.Abs(scale.x)),1f/Mathf.Max(.0001f,Mathf.Abs(scale.y)),1f/Mathf.Max(.0001f,Mathf.Abs(scale.z)));
            optic.SetPositionAndRotation(Vector3.Lerp(stock.position,muzzle.position,.48f)+up*.067f,
                Quaternion.LookRotation(muzzle.position-stock.position,up));
        }
    }
}
