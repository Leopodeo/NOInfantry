using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    [DefaultExecutionOrder(600)]
    internal sealed class CSARPilotPose:MonoBehaviour
    {
        internal float WalkSpeed;
        private PilotDismounted pilot;private Animator animation;private Transform pelvis;
        private Transform[] bones;private Quaternion[] rotations;private Vector3 hipPosition;private bool seated;
        private void LateUpdate()
        {
            if(pilot==null)pilot=GetComponent<PilotDismounted>();
            var passenger=CSAR.Passengers.FirstOrDefault(p=>p.Pilot==pilot&&p.Phase==3);bool requested=passenger!=null;
            if(!requested&&!seated&&(CSAR.Controlled(pilot)||SFRescue.Controlled(pilot)))
            {
                if(animation==null)animation=GetComponentInChildren<Animator>();
                if(animation!=null){animation.enabled=true;animation.SetLayerWeight(1,Mathf.Clamp01(WalkSpeed/1.5f));animation.SetFloat("RunSpeed",WalkSpeed*.25f);}return;
            }
            if(requested&&seated){animation.enabled=false;ApplySeated(passenger);return;}
            if(requested==seated)return;
            if(animation==null)animation=GetComponentInChildren<Animator>();
            if(animation==null)return;
            if(!requested){Restore();return;}
            var nodes=GetComponentsInChildren<Transform>(true);pelvis=nodes.FirstOrDefault(t=>t.name=="pelvis");
            string[] names={"thigh_L","shin_L","foot_L","thigh_R","shin_R","foot_R"};bones=names.Select(n=>nodes.FirstOrDefault(t=>t.name==n)).ToArray();
            if(pelvis==null||bones.Any(b=>b==null))return;
            animation.SetLayerWeight(1,0);animation.Update(0);animation.enabled=false;
            hipPosition=pelvis.localPosition;rotations=bones.Select(b=>b.localRotation).ToArray();ApplySeated(passenger);
            seated=true;
        }
        private void ApplySeated(CSAR.Passenger p)
        {
            var floor=p.Carrier.transform.TransformPoint(Cabin.Seat(p.Carrier,p.Seat));pelvis.position+=transform.up*(.65f-Vector3.Dot(pelvis.position-floor,transform.up));
            for(int i=0;i<2;i++){int j=i*3;Align(bones[j],bones[j+1],transform.forward*.35f-transform.up*.07f);Align(bones[j+1],bones[j+2],-transform.up*.35f+transform.forward*.025f);}
        }
        private static void Align(Transform bone,Transform child,Vector3 desired)
        {var existing=child.position-bone.position;if(existing.sqrMagnitude>.00001f)bone.rotation=Quaternion.FromToRotation(existing,desired)*bone.rotation;}
        private void Restore(){if(seated){pelvis.localPosition=hipPosition;for(int i=0;i<bones.Length;i++)bones[i].localRotation=rotations[i];seated=false;}if(animation!=null)animation.enabled=true;}
        private void OnDestroy(){if(animation!=null)animation.enabled=true;}
    }
}
