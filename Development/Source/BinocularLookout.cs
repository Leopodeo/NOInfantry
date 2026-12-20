using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed class BinocularLookout
    {
        private readonly Transform root,head;
        private readonly Transform[] arms=new Transform[2], forearms=new Transform[2], hands=new Transform[2];
        private GameObject binoculars;
        private float raised;
        internal bool Raised=>binoculars!=null&&binoculars.activeSelf;

        internal BinocularLookout(Transform root)
        {
            this.root=root;
            foreach(var bone in root.GetComponentsInChildren<Transform>(true))
            {
                switch(bone.name)
                {
                    case "Head":head=bone;break;
                    case "Arm_L":arms[0]=bone;break;
                    case "Arm_R":arms[1]=bone;break;
                    case "Forearm_L":forearms[0]=bone;break;
                    case "Forearm_R":forearms[1]=bone;break;
                    case "Palm_L":hands[0]=bone;break;
                    case "Palm_R":hands[1]=bone;break;
                }
            }
        }

        internal static bool Scan(Squad squad,Member member,int index)
        {
            if(squad.Spec.Key=="SNIPER_TEAM"&&member.Role==Role.Recon)return false;
            if(member.Role!=Role.Recon&&(member.Role!=Role.Rifle||index%3!=0))return false;
            float phase=Mathf.Repeat(Time.time+squad.Vehicle.persistentID.Id%13+index*2.7f,15f);
            return phase>9f&&phase<12.6f;
        }

        internal void Apply(bool scan,WeaponAimPose weapon,Animation animation)
        {
            if(head==null||arms[0]==null||arms[1]==null||hands[0]==null||hands[1]==null||
                forearms[0]==null||forearms[1]==null)return;
            if(!scan)
            {
                raised=0f;
                if(Raised)
                {
                    binoculars.SetActive(false);
                    animation.enabled=true;
                }
                return;
            }

            if(binoculars==null)
            {
                binoculars=ModelAssets.MeshObject("Lookout binoculars",root,Vector3.zero,
                    ModelAssets.Get("Lookout binoculars",b=>
                    {
                        for(int side=-1;side<=1;side+=2)
                        {
                            float x=side*.041f;
                            b.Cylinder(new Vector3(x,0,-.055f),new Vector3(x,0,.065f),.034f,0,14);
                            b.Cylinder(new Vector3(x,0,.06f),new Vector3(x,0,.082f),.039f,2,14);
                            b.Cylinder(new Vector3(x,0,.083f),new Vector3(x,0,.086f),.027f,4,14);
                        }
                        b.Box(Vector3.zero,new Vector3(.045f,.055f,.084f),0);
                    })).gameObject;
            }
            if(!binoculars.activeSelf)binoculars.SetActive(true);
            raised=Mathf.MoveTowards(raised,1f,Time.deltaTime*3.1f);
            var eye=head.position+root.up*.12f+root.forward*.195f;
            var lowered=(hands[0].position+hands[1].position)*.5f+root.forward*.035f;
            var position=Vector3.Lerp(lowered,eye,Mathf.SmoothStep(0f,1f,raised));
            binoculars.transform.SetPositionAndRotation(position,root.rotation);
            weapon?.SlingPrimary();
            animation.enabled=false;
            for(int i=0;i<2;i++)
            {
                int sign=i==0?-1:1;
                RopeGripPose.Solve(arms[i],forearms[i],hands[i],position+root.right*sign*.068f,
                    root.right*sign-root.up*.65f);
            }
        }
    }
}
