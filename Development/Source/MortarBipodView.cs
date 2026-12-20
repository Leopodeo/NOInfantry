using UnityEngine;
namespace NOInfantry.Squads
{
    [DefaultExecutionOrder(500)]
    internal sealed class MortarBipodView:MonoBehaviour
    {
        internal Transform Tube;
        private Transform[] legs;
        private void LateUpdate()
        {
            if(Tube==null)Tube=transform.Find("Mortar elevating tube");
            if(Tube==null)return;
            if(legs==null)
            {
                legs=new Transform[3];
                for(int i=0;i<3;i++)legs[i]=ModelAssets.MeshObject("Articulated mortar support "+i,transform,Vector3.zero,
                    ModelAssets.Get("mortar support rod",SupportEquipmentModels.MortarSupport)).transform;
            }
            var forward=Vector3.ProjectOnPlane(Tube.forward,Vector3.up).normalized;
            if(forward.sqrMagnitude<.1f)forward=transform.forward;
            var right=Vector3.Cross(Vector3.up,forward);
            var attachment=Tube.position+Tube.forward*.56f;
            var leftFoot=transform.position+forward*.61f-right*.36f+Vector3.up*.07f;
            var rightFoot=transform.position+forward*.61f+right*.36f+Vector3.up*.07f;
            Rod(legs[0],leftFoot,attachment-right*.10f);Rod(legs[1],rightFoot,attachment+right*.10f);
            Rod(legs[2],Vector3.Lerp(leftFoot,attachment,.5f),Vector3.Lerp(rightFoot,attachment,.5f));
        }
        static void Rod(Transform rod,Vector3 a,Vector3 b)
        {rod.position=a;rod.rotation=Quaternion.LookRotation(b-a);rod.localScale=new Vector3(1,1,Vector3.Distance(a,b));}
    }
}
