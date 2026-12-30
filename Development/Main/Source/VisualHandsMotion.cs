using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        static float unclasp,takeFeed,triggerPull;
        static bool takingBox;
        static Transform firingSleeve,leftUpper,rightUpper;
        static SkinnedMeshRenderer supportSkin,triggerSkin,loaderSkin;
        static readonly Mesh[] upperShapes=new Mesh[2];

        // Palm is the physical contact, so reorientation never moves the feed.
        // A belt box is supported at its lower lip. Upright magazines are
        // pinched along their sides, with the index above the little finger.
        internal static Quaternion FeedRotation(bool belt)=>
            belt?Quaternion.Euler(3,-6,-10):Quaternion.Euler(-77,5,-7);
        internal static void FlexSupport(float t,bool belt)
        {
            float release=Ease(.005f,.065f,t)*(1-Ease(.13f,.19f,t));
            float reset=Ease(.77f,.822f,t)*(1-Ease(.918f,.994f,t));
            unclasp=Mathf.Max(release,reset);
            takeFeed=Ease(.07f,.174f,t)*(1-Ease(.816f,.94f,t));
            takingBox=belt;
        }
        internal static void ForgetHands()
        {
            // These transforms all belong to root. Its destruction also drops
            // the rig. The only cached data are shared, immutable shape meshes.
            leftUpper=rightUpper=firingSleeve=null;supportSkin=triggerSkin=loaderSkin=null;
            unclasp=takeFeed=triggerPull=0;takingBox=false;
        }
        static void SetFinish(Renderer view)
        {
            view.sharedMaterial=VcsFieldWeapons.GloveMaterial;
            view.shadowCastingMode=ShadowCastingMode.Off;
            view.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        }
        static Transform ArmPart(string name,Mesh mesh,Transform parent=null)
        {
            if(!parent)parent=root.transform;
            var obj=new GameObject(name){layer=parent.gameObject.layer};
            obj.transform.SetParent(parent,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            SetFinish(obj.AddComponent<MeshRenderer>());
            return obj.transform;
        }
        static SkinnedMeshRenderer GloveSkin(Transform joint)
        {
            var surface=joint.GetComponent<MeshRenderer>();
            var mesh=joint.GetComponent<MeshFilter>().sharedMesh;
            SetFinish(surface);
            if(!mesh||mesh.blendShapeCount==0)return null;
            var obj=new GameObject("VCS / finger articulation"){layer=joint.gameObject.layer};
            obj.transform.SetParent(joint,false);
            var view=obj.AddComponent<SkinnedMeshRenderer>();
            view.rootBone=joint;view.bones=new[]{joint};view.sharedMesh=mesh;
            view.quality=SkinQuality.Bone1;view.skinnedMotionVectors=false;
            var bounds=mesh.bounds;bounds.Expand(.18f);view.localBounds=bounds;
            SetFinish(view);
            surface.enabled=false;
            return view;
        }
        internal static void ArticulateLoader(Transform glove,float release)
        {
            if(!loaderSkin||loaderSkin.rootBone!=glove)loaderSkin=GloveSkin(glove);
            if(loaderSkin)loaderSkin.SetBlendShapeWeight(0,Mathf.Clamp01(release)*100);
        }
        static Mesh UpperShape(bool tan)
        {
            int look=tan?1:0;
            if(!upperShapes[look])
            {
                upperShapes[look]=VcsFieldWeapons.BuildUpperArm(tan);
                upperShapes[look].UploadMeshData(true);
            }
            return upperShapes[look];
        }
        static void BindArms()
        {
            var sleeve=UpperShape(FactionUniform.For(operatorMember.Owner.Vehicle)==InfantryFactionLook.PALA);
            SetFinish(parts[5].GetComponent<MeshRenderer>());
            firingSleeve=ArmPart("VCS / firing sleeve",parts[5].GetComponent<MeshFilter>().sharedMesh);
            leftUpper=ArmPart("VCS / support elbow",sleeve);
            rightUpper=ArmPart("VCS / firing elbow",sleeve);
            supportSkin=GloveSkin(parts[3]);
            triggerSkin=GloveSkin(parts[4]);
        }
        static void Bend(bool left,Transform upperArm,Transform forearm,Transform glove,bool mirroredPalm=false)
        {
            var pivot=glove.parent;
            var view=pivot.parent;
            var wrist=pivot.InverseTransformPoint(glove.TransformPoint(left||mirroredPalm?VcsFieldWeapons.Wrist:VcsFieldWeapons.TriggerWrist));
            float sign=left?-1:1;
            var shoulder=pivot.InverseTransformPoint(view.TransformPoint(P(sign*.184f,-.193f,-.120f)));
            var target=pivot.InverseTransformDirection(view.TransformDirection(P(sign*(left?.52f:.77f),-.89f,.22f)));
            var line=wrist-shoulder;
            float distance=line.magnitude;
            if(distance<.001f)return;
            var axis=line/distance;
            var pole=Vector3.ProjectOnPlane(target,axis).normalized;
            if(pole.sqrMagnitude<.001f)pole=Vector3.Cross(axis,Vector3.right).normalized;
            // Keep the sleeve attached behind the near plane while the
            // shoulder joint advances. Never expose a cap on an extended arm.
            var start=shoulder;
            if(distance>.625f){shoulder+=axis*(distance-.625f);distance=.625f;}
            float along=Mathf.Clamp((distance*distance+.320f*.320f-.309f*.309f)/(2f*distance),0,.317f);
            float bulge=Mathf.Sqrt(Mathf.Max(.0025f,.320f*.320f-along*along));
            var elbow=shoulder+axis*along+pole*bulge;
            var to=wrist-elbow;
            if(to.sqrMagnitude<.0001f)return;
            var dorsal=glove.localRotation*P(sign,.50f,-.15f);
            var fabric=Vector3.ProjectOnPlane(pivot.InverseTransformDirection(view.up)+dorsal*.48f,to);
            if(fabric.sqrMagnitude<.0001f)fabric=-pole;
            forearm.SetLocalPositionAndRotation(elbow,Quaternion.LookRotation(to,fabric));
            forearm.localScale=P(1,1,to.magnitude/.38f);
            upperArm.SetLocalPositionAndRotation(start,Quaternion.LookRotation(elbow-start,axis));
            upperArm.localScale=P(1,1,Vector3.Distance(elbow,start)/.32f);
        }
        internal static void LinkSleeve()
        {
            if(!root||!parts[5])return;
            if(!firingSleeve)BindArms();
            bool left=parts[3].gameObject.activeSelf&&parts[5].gameObject.activeSelf;
            bool right=parts[4].gameObject.activeSelf;
            if(leftUpper.gameObject.activeSelf!=left)leftUpper.gameObject.SetActive(left);
            if(rightUpper.gameObject.activeSelf!=right)
            {rightUpper.gameObject.SetActive(right);firingSleeve.gameObject.SetActive(right);}
            bool thrown=slot>=6;
            if(left)
            {
                if(supportSkin)
                {
                    bool heavy=VcsVisualMotion.Heavy(operatorMember);
                    bool equipment=slot==5||slot==1&&equipped is DemolitionWeapon;
                    float open=thrown?.58f:unclasp;
                    float contact=takeFeed*(1-open);
                    supportSkin.SetBlendShapeWeight(0,open*100);
                    supportSkin.SetBlendShapeWeight(1,!takingBox&&!heavy?contact*100:0);
                    supportSkin.SetBlendShapeWeight(2,!takingBox&&heavy?contact*100:0);
                    supportSkin.SetBlendShapeWeight(3,equipment?100:takingBox?contact*100:0);
                }
                Bend(true,leftUpper,parts[5],parts[3]);
            }
            if(right)
            {
                if(triggerSkin)
                {
                    bool firing=!thrown&&(Vcs.Current.Fire||VcsVisualMotion.Pulse>.32f)&&!VcsLink.Reloading;
                    triggerPull=Mathf.MoveTowards(triggerPull,firing?1:0,Time.deltaTime*(firing?22:14));
                    float flight=thrown?VcsGrenades.Thrown:1;
                    float loose=thrown?1-Ease(.35f,.545f,flight):0;
                    triggerSkin.SetBlendShapeWeight(0,triggerPull*100);
                    triggerSkin.SetBlendShapeWeight(1,thrown?(1-loose)*100:0);
                    triggerSkin.SetBlendShapeWeight(2,loose*100);
                }
                Bend(false,rightUpper,firingSleeve,parts[4]);
            }
        }
    }
}
