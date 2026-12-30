using UnityEngine;

namespace NOInfantry.Squads
{
    // Equipment carried by a squad has no detachable FieldWeapon seat. Anchor
    // this folding sight to the operator's part instead of the elevating barrel.
    // The operator does not orbit with the muzzle, and nothing moves a hitbox.
    internal sealed class PortableControls
    {
        private readonly Transform stand;
        private readonly bool aa;
        private readonly PortableAAView assembly;
        private readonly Transform[] upper=new Transform[2],shin=new Transform[2],foot=new Transform[2];
        private bool seated;
        private static readonly Vector3 R=Vector3.right,U=Vector3.up,F=Vector3.forward;
        internal PortableControls(Member member,Transform view)
        {
            aa=AirDefense.HasCannon(member.Owner.Spec,member.Role);
            bool gun=SupportTeams.Cannon(member.Owner.Spec);
            var part=member.Part.transform;
            stand=ModelAssets.MeshObject("Portable sight and grips",part,Vector3.zero,
                aa ? ModelAssets.Get("23 mm seat and grips",m=>{
                    StationFurniture.TractorSeat(m);
                    StationFurniture.Yoke(m,false,false);
                    m.Beam(new Vector3(0,.35f,.48f),new Vector3(.225f,.398f,1.267f),.078f,1);
                }) : ModelAssets.Get("Folding sight and handles",Build)).transform;
            if(aa)
            {
                assembly=member.Owner.GetComponent<PortableAAView>();
                var bones=view.GetComponentsInChildren<Transform>(true);
                for(int i=0;i<2;i++)
                {
                    var suffix=i==0?"_L":"_R";
                    upper[i]=System.Array.Find(bones,b=>b.name=="Thigh"+suffix);
                    shin[i]=System.Array.Find(bones,b=>b.name=="Shin"+suffix);
                    foot[i]=System.Array.Find(bones,b=>b.name=="Foot"+suffix);
                }
            }
            // Keep the gunner out of the 120 mm breech and clear the mortar base.
            stand.localPosition=gun?new Vector3(-.394f,0,-.075f):new Vector3(-.181f,0,-.036f);
            stand.localRotation=Quaternion.Euler(0,gun?-7f:13f,0);
            if(!aa)MortarConsoleArt.Marker(stand);
        }

        private static void Build(MeshBuild b)
        {
            StationFurniture.PortableYoke(b);
            var pivot=new Vector3(0,.438f,.535f);
            b.Cylinder(pivot-U*.216f,pivot+U*.022f,.036f,10,12);
            b.Cylinder(pivot-U*.060f,pivot-U*.022f,.051f,2,12);
            for(int i=0;i<3;i++)
            {
                var foot=Quaternion.AngleAxis(i*120,Vector3.up)*F*.203f;
                var pad=pivot+foot-U*.416f;
                b.Cylinder(pivot-U*.045f,pad,.017f,1,9);
                b.Cylinder(pad,pad+U*.086f-foot*.23f,.021f,2,8);
                b.Box(pad-U*.01f,new Vector3(.068f,.022f,.065f),2);
            }
            // Power box, battery lock, folded cable loop and hood over the glass.
            var pack=pivot+U*.15f+F*.088f;
            b.Box(pack,new Vector3(.18f,.230f,.119f),1);
            b.Box(pack+U*.088f,new Vector3(.194f,.027f,.127f),2);
            b.Box(pack-R*.093f,new Vector3(.016f,.03f,.061f),10);
            var top=new Vector3(0,1.292f,.535f);
            for(int i=-1;i<=1;i+=2)
            {
                var from=pack+U*.108f+R*(.062f*i);
                for(int j=1;j<=6;j++)
                {
                    float t=j/6f;
                    var to=Vector3.Lerp(pack+U*.108f+R*(.062f*i),top-U*.18f+R*(.061f*i),t)
                        +F*(Mathf.Sin(t*Mathf.PI)*.072f);
                    b.Cylinder(from,to,.008f,2,6);from=to;
                }
            }
        }

        internal static Vector3 Contact(Transform sight,int hand)
            =>sight.TransformPoint(CrewStationView.Contact(hand,1.034f,.405f,0,0));

        internal void Hide()
        {
            seated=false;
            if(stand!=null&&stand.gameObject.activeSelf)stand.gameObject.SetActive(false);
        }

        internal void Apply(Transform view,WeaponAimPose pose,float sinceShot,Transform turret)
        {
            if(stand==null||pose==null)return;
            if(!stand.gameObject.activeSelf)stand.gameObject.SetActive(true);
            // The anti-aircraft seat follows traverse, with the elevation pitch
            // removed. Keep the boots on the steps through the entire traverse.
            if(aa&&assembly!=null&&assembly.Pivot!=null)
            {
                var up=stand.parent.up;
                var forward=Vector3.Cross(assembly.Pivot.right,up).normalized;
                if(forward.sqrMagnitude>.01f)stand.rotation=Quaternion.LookRotation(forward,up);
                var center=Vector3.ProjectOnPlane(assembly.Pivot.position-stand.parent.position,up);
                stand.position=stand.parent.position+center+stand.rotation*FieldCannonCrew.SightSeat;
            }
            view.localPosition=seated?stand.localPosition:Vector3.MoveTowards(view.localPosition,stand.localPosition,Time.deltaTime*3.1f);
            view.localRotation=seated?stand.localRotation:Quaternion.RotateTowards(view.localRotation,stand.localRotation,Time.deltaTime*320f);
            if(aa)
            {
                seated=(stand.localPosition-view.localPosition).sqrMagnitude<.00001f&&Quaternion.Angle(view.rotation,stand.rotation)<.5f;
                for(int i=0;i<2;i++)
                {
                    if(foot[i]==null||upper[i]==null||shin[i]==null)continue;
                    var at=view.TransformPoint(new Vector3(i==0?-.139f:.139f,.224f,.28f));
                    var rot=foot[i].rotation;
                    RopeGripPose.Solve(upper[i],shin[i],foot[i],at,view.forward);
                    foot[i].rotation=rot;
                }
            }
            float head=turret!=null ? Mathf.Clamp(Mathf.DeltaAngle(stand.eulerAngles.y,turret.eulerAngles.y),-27f,27f):0;
            float kick=sinceShot>=0f&&sinceShot<.4f ? Mathf.Exp(-10f*sinceShot)*(aa?1.6f:4f):0;
            pose.Sight(stand,head,kick);
        }
    }
}
