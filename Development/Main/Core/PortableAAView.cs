using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Visual hierarchy only: no duplicate native gun, targeting or network unit.
    internal sealed class PortableAAView:MonoBehaviour
    {
        private Squad squad;private Member member;private Transform root,elevation,tip;
        private Transform carriage;
        internal Transform Pivot=>elevation!=null?elevation:root;
        private Transform Copy(Transform source,Transform parent,Dictionary<Transform,Transform> map)
        {
            var go=new GameObject(source.name);var t=go.transform;t.SetParent(parent,false);t.localPosition=source.localPosition;t.localRotation=source.localRotation;t.localScale=source.localScale;map[source]=t;
            var filter=source.GetComponent<MeshFilter>();var render=source.GetComponent<MeshRenderer>();
            if(filter!=null&&render!=null&&source.name!="crew"){go.AddComponent<MeshFilter>().sharedMesh=filter.sharedMesh;go.AddComponent<MeshRenderer>().sharedMaterials=render.sharedMaterials;}
            foreach(Transform child in source)Copy(child,t,map);return t;
        }
        private void Start(){squad=GetComponent<Squad>();member=squad.Members.First(m=>AirDefense.HasCannon(squad.Spec,m.Role));}
        private void LateUpdate()
        {
            if(member==null||FieldEmplacements.Definition==null)return;
            if(root==null)
            {
                var native=FieldEmplacements.Definition.unitPrefab.GetComponent<FieldWeapon>();var map=new Dictionary<Transform,Transform>();root=Copy(native.Turret.transform,member.Part.transform,map);root.name="Shared native23mm model";
                map.TryGetValue(F.Get<Transform>(native.Turret,"elevationTransform"),out elevation);map.TryGetValue(F.Get<Transform[]>(native.Gun,"muzzles")[0],out tip);
            }
            bool active=Emplacements.Deployed(squad,member,squad.WalkingSpeed);root.gameObject.SetActive(active);
            // The copied upper assembly has no building plinth. Give it the same
            // collisionless wheel and split-trail assembly as the field variant.
            if(active&&carriage==null)
            {
                carriage=ModelAssets.MeshObject("Airborne field carriage",member.Part.transform,Vector3.zero,
                    ModelAssets.Get("Detailed light field carriage",FieldEquipmentModels.LightCarriage)).transform;
                // The field version puts the wheels on separate rolling pivots.
                // A portable crew disassembles its gun before moving.
                var wheel=ModelAssets.Get("Detailed field wheel",b=>EquipmentGeometry.Wheel(b,Vector3.zero,.34f,.09f,false));
                ModelAssets.MeshObject("Left transport wheel",carriage,new Vector3(-.9f,.36f,0),wheel);
                ModelAssets.MeshObject("Right transport wheel",carriage,new Vector3(.9f,.36f,0),wheel);
            }
            if(carriage!=null&&carriage.gameObject.activeSelf!=active)carriage.gameObject.SetActive(active);
            if(!active){if(member.Model.Gun!=null)member.Model.Gun.gameObject.SetActive(true);return;}
            if(member.Model.Tripod!=null)member.Model.Tripod.SetActive(false);if(member.Model.Gun!=null)member.Model.Gun.gameObject.SetActive(false);
            var muzzle=F.Get<Transform[]>(member.Weapon,"muzzles")[0];var direction=muzzle.forward;var flat=direction;flat.y=0;
            if(flat.sqrMagnitude>.01f)root.rotation=Quaternion.LookRotation(flat);
            if(elevation!=null)elevation.rotation=Quaternion.LookRotation(direction);
            if(tip!=null){muzzle.position=tip.position;muzzle.rotation=tip.rotation;}
        }
    }
}
