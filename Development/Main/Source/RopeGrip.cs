using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One world-space visual for the current rider. Cable, fingers and
    // forearms share a frame of reference independent of head tracking.
    internal sealed class VcsRopeGrip
    {
        static readonly Mesh[] shapes=new Mesh[2];
        GameObject model;
        Vector3 lean;
        internal bool Shown=>model&&model.activeInHierarchy;

        static GameObject Build(Squad s)
        {
            bool tan=FactionUniform.For(s.Vehicle)==InfantryFactionLook.PALA;
            int look=tan?1:0;
            if(!shapes[look])
            {
                var gloves=VcsFieldWeapons.CableGloves(tan);
                gloves.UploadMeshData(true);
                shapes[look]=gloves;
            }
            var rig=new GameObject("VCS / grip"){hideFlags=HideFlags.DontSave};
            rig.AddComponent<MeshFilter>().sharedMesh=shapes[look];
            var r=rig.AddComponent<MeshRenderer>();
            r.sharedMaterial=VcsFieldWeapons.GloveMaterial;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            return rig;
        }

        internal Vector3 Offset(Squad s,int index,Transform body,Vector3 feet,float height)
        {
            // MemberGrip tests this rider's actual flight phase. Other
            // passengers may still be descending after our boots touch down.
            if(s&&body&&!DynamicMap.mapMaximized&&s.Mode==SquadMode.Paradropping&&s.Flight?.RopeMode==true&&
                s.Flight.Members!=null&&PhysicalRopes.MemberGrip(s,index,out var grip,out var tangent)&&
                (grip-feet).sqrMagnitude<8f&&tangent.sqrMagnitude>.0001f)
            {
                // Keep the eye on the rider's heading when the cable bends.
                // Rotating the hands independently also avoids eye jitter at
                // the boundaries of adjacent simulated cable links.
                var up=tangent.y>0?tangent.normalized:-tangent.normalized;
                var forward=Vector3.ProjectOnPlane(body.forward,Vector3.up);
                if(forward.sqrMagnitude<.001f)forward=Vector3.forward;
                var heading=Quaternion.LookRotation(forward,Vector3.up);
                var orientation=Quaternion.FromToRotation(Vector3.up,up)*heading;
                if(!model)model=Build(s);
                // Only rotate about the cable itself. Wrist motion never
                // shifts the centre of either grip away from the live line.
                float age=s.Flight.Members[index].Age;
                float roll=Mathf.SmoothStep(0,1,age*3.4f)*Mathf.Sin(age*5.7f)*3.2f;
                model.transform.SetPositionAndRotation(grip,orientation*Quaternion.AngleAxis(roll,Vector3.up));
                if(!model.activeSelf)model.SetActive(true);

                // Keep the horizon and landing in view. Follow the actual
                // descent independently of the subtle twist at the wrists.
                var head=grip+heading*new Vector3(-.205f,.155f,-.375f);
                lean=Vector3.ClampMagnitude(head-(feet+Vector3.up*height),.42f);
            }
            else
            {
                // Remove the hands immediately. Only the camera eases back.
                if(model&&model.activeSelf)model.SetActive(false);
                lean=Vector3.MoveTowards(lean,Vector3.zero,Time.deltaTime*2.7f);
            }
            return lean;
        }
        internal void Hide()
        {
            if(model&&model.activeSelf)model.SetActive(false);
            lean=Vector3.zero;
        }
        internal void Release()
        {
            Hide();
            if(model)Object.Destroy(model);
            model=null;
        }
    }
}
