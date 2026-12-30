using UnityEngine;
namespace NOInfantry.Squads
{
    internal sealed class SpottingScopePose
    {
        private readonly GameObject view;private readonly Member member;private readonly Transform root;
        private readonly Transform[] arms=new Transform[2],forearms=new Transform[2],palms=new Transform[2];
        private float stationarySince;private bool usingScope;
        internal SpottingScopePose(GameObject visual,Member m) : this(visual,m,null) { }
        internal SpottingScopePose(GameObject visual,Member m, SoldierRigIndex shared)
        {
            member=m;root=visual.transform;if(m.Role!=Role.Recon||m.Owner.Spec.Key!="SNIPER_TEAM"&&m.Owner.Spec.Key!=FieldSpotter.Key)return;
            using var owned=shared==null?SoldierRigIndex.Open(visual):null;
            var bones=shared??owned;
            for(int i=0;i<2;i++)
            {
                arms[i]=bones[i==0?"Arm_L":"Arm_R"];
                forearms[i]=bones[i==0?"Forearm_L":"Forearm_R"];
                palms[i]=bones[i==0?"Palm_L":"Palm_R"];
            }
            view=new GameObject("Spotter field telescope");view.transform.SetParent(root,false);
            ModelAssets.MeshObject("Optical tube",view.transform,new Vector3(.06f,1.57f,.40f),ModelAssets.Get("spotter telescope",b=>{
                b.Cylinder(new Vector3(0,0,-.18f),new Vector3(0,0,.17f),.035f,0,16);
                b.Frustum(new Vector3(0,0,.17f),new Vector3(0,0,.24f),.035f,.061f,0);
                b.Cylinder(new Vector3(0,0,.24f),new Vector3(0,0,.25f),.056f,4,16);
                b.Cylinder(new Vector3(0,0,-.22f),new Vector3(0,0,-.18f),.021f,2,12);
                b.Box(new Vector3(.04f,.005f,.03f),new Vector3(.018f,.035f,.045f),2);
                b.Box(new Vector3(0,-.048f,.035f),new Vector3(.075f,.045f,.06f),2);
            }));
            ModelAssets.MeshObject("Folding tripod",view.transform,Vector3.zero,ModelAssets.Get("spotter tripod",b=>{
                var top=new Vector3(.06f,1.49f,.43f);b.Cylinder(top,new Vector3(.06f,.96f,.43f),.015f,2,10);
                foreach(var foot in new[]{new Vector3(-.25f,.04f,.17f),new Vector3(.34f,.04f,.17f),new Vector3(.06f,.04f,.76f)})
                    b.Cylinder(new Vector3(.06f,1.03f,.43f),foot,.012f,2,8);
            }));view.SetActive(false);
        }
        internal bool Active=>usingScope;
        internal void Lower(Animation animation)
        {
            if(view==null)return;
            stationarySince=0;
            if(!usingScope)return;
            usingScope=false;
            view.SetActive(false);
            if(animation!=null)animation.enabled=true;
        }
        internal void Apply(WeaponAimPose weapon,Animation animation)
        {
            if(view==null)return;
            bool idle=member.Owner.Mode==SquadMode.Ground&&member.Owner.ShelterSlots==null&&!member.Owner.Combat.UnderFire&&!member.Owner.HasDestination&&member.Owner.WalkingSpeed<.08f&&
                !member.Model.Dead&&member.Part.hitPoints>0&&(member.Owner.HoldFire||member.Turret.GetTarget()==null)&&
                !(member.Weapon is Gun gun&&gun.GetAmmoLoaded()==0&&gun.GetReloadProgress()>0);
            if(!idle)stationarySince=0;else if(stationarySince<=0)stationarySince=Time.time;
            usingScope=idle&&Time.time-stationarySince>.8f;view.SetActive(usingScope);
            // Legacy animation can resample its rest tracks during render
            // culling after LateUpdate. Hold this static scoped pose explicitly,
            // then restore gait animation immediately when the scope packs.
            if(animation!=null)animation.enabled=!usingScope;if(!usingScope)return;
            weapon?.SlingPrimary();
            for(int i=0;i<2;i++)if(arms[i]!=null&&forearms[i]!=null&&palms[i]!=null)
                RopeGripPose.Solve(arms[i],forearms[i],palms[i],root.TransformPoint(new Vector3(i==0?-.005f:.12f,1.52f,i==0?.45f:.37f)),root.right*(i==0?-1:1)-root.up*.6f);
        }
    }
}
