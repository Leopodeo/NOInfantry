using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The native shelters have closed exterior collision meshes. Give the
    // buildable variants a rear service hatch and transfer the crew to the
    // existing gun positions when they have entered it.
    internal sealed class FieldDefenseAccess : MonoBehaviour
    {
        private FieldWeapon field;
        private Vector3 gate;
        private bool initialized;

        internal static float Foundation(int type)=>type==0?1.48f:1.02f;

        internal static Vector3 Entrance(FieldWeapon field)
        {
            var access=field.GetComponent<FieldDefenseAccess>();
            if(!access)return field.transform.position;
            access.Initialize();
            return field.transform.TransformPoint(access.gate);
        }

        internal static Vector3 Slot(FieldWeapon field,int slot)
        {
            var t=field.transform;
            Vector3 local=field.Kind==4?new Vector3(slot==0?-.96f:.96f,-Foundation(0),1.34f):
                new Vector3(slot==0?-1.57f:.33f,-Foundation(1),4.53f);
            return t.TransformPoint(local)+Vector3.up*.04f;
        }

        private void Start(){Initialize();}

        private void Initialize()
        {
            if(initialized)return;
            initialized=true;
            field=GetComponent<FieldWeapon>();
            var mesh=GetComponentInChildren<MeshCollider>();
            var t=transform;
            float grade=t.position.y-Foundation(field.Kind-4);
            float rear=field.Kind==4?-12f:-7f;
            if(mesh!=null&&mesh.sharedMesh!=null)
            {
                var bounds=mesh.sharedMesh.bounds;
                for(int i=0;i<8;i++)
                {
                    var corner=bounds.center+Vector3.Scale(bounds.extents,
                        new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                    rear=Mathf.Min(rear,t.InverseTransformPoint(mesh.transform.TransformPoint(corner)).z);
                }
            }
            gate=new Vector3(0,grade-t.position.y+.045f,rear-.18f);
            ModelAssets.MeshObject("Crew access hatch",t,gate,ModelAssets.Get("Field defense service entrance",b=>{
                b.Box(new Vector3(0,.04f,-.48f),new Vector3(1.47f,.08f,1.05f),2);
                b.Box(new Vector3(-.64f,.69f,-.36f),new Vector3(.19f,1.36f,.74f),2);
                b.Box(new Vector3(.64f,.69f,-.36f),new Vector3(.19f,1.36f,.74f),2);
                b.Box(new Vector3(0,1.40f,-.36f),new Vector3(1.48f,.18f,.74f),2);
                b.Box(new Vector3(0,.70f,-.045f),new Vector3(1.08f,1.26f,.045f),15);
                b.Box(new Vector3(.47f,1.54f,-.43f),new Vector3(.13f,.10f,.16f),3);
            }));
        }

        internal static GlobalPosition[] Route(FieldWeapon field,Squad squad,int slot)
        {
            var access=field.GetComponent<FieldDefenseAccess>();
            if(access==null)return null;
            access.Initialize();
            var t=field.transform;
            Vector3 door=t.TransformPoint(access.gate);
            float lane=slot==0?-.30f:.30f;
            var exterior=door-t.forward*1.8f+t.right*lane;
            if(!WalkSurface.GroundNear(exterior,squad.Vehicle,field.Vehicle,.04f,.45f,1.1f,out var supported)||
               !WalkSurface.Free(supported,squad.Vehicle,null))
                return null;
            var threshold=door-t.forward*.39f+t.right*lane;
            return new[]{supported.ToGlobalPosition(),threshold.ToGlobalPosition(),Slot(field,slot).ToGlobalPosition()};
        }
    }
}
