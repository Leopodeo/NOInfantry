using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;
namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        static Transform shell,palm,arm,upper;
        static bool breech;
        internal static Rect Display
        {
            get
            {
                var camera=VcsView.Camera;
                if(!camera||!root||!root.activeSelf||slot!=2||breech)return default;
                Vector3 p=camera.WorldToScreenPoint(root.transform.TransformPoint(P(-.167f,.032f,.425f)));
                if(p.z<.1f)return default;
                float scale=VcsDismount.Scale;
                float width=Mathf.Clamp(Screen.height*.078f/(p.z*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f)*scale),144,239);
                return new Rect(p.x/scale-width*.5f,(Screen.height-p.y)/scale-width*.34f,width,width*.68f);
            }
        }
        static Transform Part(string name,MeshBuild b)=>Part(name,b.Finish(name));
        static Transform Part(string name,Mesh mesh)
        {
            var obj=new GameObject(name);
            obj.transform.SetParent(root.transform,false);
            obj.AddComponent<MeshFilter>().sharedMesh=mesh;
            var view=obj.AddComponent<MeshRenderer>();
            view.sharedMaterial=VcsFieldWeapons.HandMaterial;
            view.shadowCastingMode=ShadowCastingMode.Off;
            view.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            return obj.transform;
        }
        static void BuildRound(Member operatorAt)
        {
            var b=new MeshBuild();
            if(!breech)SupportEquipmentModels.MortarBomb(b);
            else
            {
                b.Cylinder(P(0,0,-.256f),P(0,0,.03f),.055f,8,28);
                b.Cylinder(P(0,0,-.26f),P(0,0,-.248f),.061f,5,28);
                b.Cylinder(P(0,0,-.262f),P(0,0,-.26f),.017f,2,20);
                b.Frustum(P(0,0,.028f),P(0,0,.16f),.053f,.046f,3,28);
                b.Frustum(P(0,0,.16f),P(0,0,.27f),.046f,.008f,1,28);
                b.Cylinder(P(0,0,.119f),P(0,0,.132f),.05f,14,24);
            }
            shell=Part("VCS / loading round",b);
            bool tan=FactionUniform.For(operatorAt.Owner.Vehicle)==InfantryFactionLook.PALA;
            palm=Part("VCS / loader glove",VcsFieldWeapons.BuildLoaderGlove(breech,tan));
            arm=Part("VCS / loader sleeve",VcsFieldWeapons.BuildArm(tan));
            upper=Part("VCS / sleeve above elbow",VcsFieldWeapons.BuildUpperArm(tan));
            foreach(var part in new[]{palm,arm,upper})
                part.GetComponent<MeshRenderer>().sharedMaterial=VcsFieldWeapons.GloveMaterial;
        }
        static void LoadPose(Member m,ref Vector3 angles,ref Vector3 position)
        {
            bool heavy=FieldOperators.Detached(m)||CannonRules.IsGun(m.Weapon);
            if(heavy!=breech){ClearRound();breech=heavy;}
            bool loading=VcsIndirect.Loading(m);
            if(!loading)
            {
                if(shell){shell.gameObject.SetActive(false);palm.gameObject.SetActive(false);arm.gameObject.SetActive(false);upper.gameObject.SetActive(false);}
                return;
            }
            if(!shell)BuildRound(m);
            float t=Mathf.Clamp01(VcsIndirect.Progress(m));
            float Ease(float a,float b)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
            float lift=Ease(.02f,.47f),drop=Ease(.5f,.82f),back=Ease(.65f,.97f);
            float tilt=Ease(0,.23f)*(1-Ease(.84f,1));
            var rest=breech?P(.16f,-.116f,.64f):P(.12f,-.48f,.05f);
            position=Vector3.Lerp(position,rest,tilt);angles=Vector3.Lerp(angles,Vector3.zero,tilt);
            var axis=breech?Vector3.forward:P(0,.58f,.43f).normalized;
            var port=breech?P(0,.014f,.102f):P(.038f,.38f,.75f);
            if(!breech&&VcsVisualMotion.Tube(m) is Transform tube&&tube&&VcsView.Camera)
            {
                var eye=VcsView.Camera.transform;
                angles=position=Vector3.zero;
                axis=eye.InverseTransformDirection(tube.forward);
                port=eye.InverseTransformPoint(tube.position+tube.forward*1.015f);
            }
            var entry=port+axis*(breech?-.29f:.30f);
            var start=breech?P(-.55f,-.54f,-.24f):P(-.48f,-.29f,.42f);
            var raised=Vector3.Lerp(start,entry,lift)+Vector3.up*(Mathf.Sin(lift*Mathf.PI)*.21f);
            var align=Quaternion.LookRotation(axis);
            var rotation=Quaternion.Slerp(Quaternion.Euler(-31,-22,27),align,lift);
            shell.gameObject.SetActive(drop<.995f);
            shell.localPosition=raised+axis*(breech?.59f:-.59f)*drop;
            shell.localRotation=rotation;
            palm.gameObject.SetActive(true);arm.gameObject.SetActive(true);upper.gameObject.SetActive(true);
            var hand=raised+axis*(breech?-.11f:.06f)+axis*(breech?.32f:-.3f)*Mathf.Min(drop,.78f);
            palm.localPosition=Vector3.Lerp(hand,start,back)+Vector3.left*Mathf.Sin(back*Mathf.PI)*.18f;
            palm.localRotation=rotation;
            ArticulateLoader(palm,Ease(.548f,.715f)*(1-Ease(.89f,.995f)));
            var wrist=palm.localPosition+rotation*VcsFieldWeapons.LoaderWrist(breech);
            // Bend at the elbow with an outward pole. As the gunner leans,
            // the shoulder translates before the forearm starts to extend.
            Vector3 shoulder=breech?P(-.245f,-.25f,-.48f):P(-.208f,-.19f,-.037f);
            var toward=wrist-shoulder;
            float distance=Mathf.Max(.01f,toward.magnitude);
            var line=toward/distance;
            // Keep the sleeve attached behind the near plane while the hidden
            // shoulder joint advances to solve the elbow on a long reach.
            var sleeveStart=shoulder;
            shoulder+=line*Mathf.Min(.4f,Mathf.Max(0,distance-.71f)*.92f);
            distance=Vector3.Distance(wrist,shoulder);
            float along=Mathf.Clamp((.34f*.34f-.38f*.38f+distance*distance)/Mathf.Max(.03f,2*distance),.05f,.33f);
            float outward=Mathf.Sqrt(Mathf.Max(.008f,.34f*.34f-along*along));
            var pole=Vector3.ProjectOnPlane(P(-.9f,-.68f,.08f),line).normalized;
            var elbow=shoulder+line*along+pole*outward;
            var toWrist=wrist-elbow;
            if(toWrist.magnitude>.43f)elbow=wrist-toWrist.normalized*.43f;
            arm.SetLocalPositionAndRotation(elbow,Quaternion.LookRotation(wrist-elbow));
            arm.localScale=P(1,1,Vector3.Distance(wrist,elbow)/.38f);
            upper.SetLocalPositionAndRotation(sleeveStart,Quaternion.LookRotation(elbow-sleeveStart));
            upper.localScale=P(1,1,Vector3.Distance(sleeveStart,elbow)/.32f);
        }
        static void ClearRound()
        {
            void Free(Transform part)
            {
                if(!part)return;
                Object.Destroy(part.GetComponent<MeshFilter>().sharedMesh);
                Object.Destroy(part.gameObject);
            }
            Free(shell);Free(palm);Free(arm);Free(upper);shell=palm=arm=upper=null;
        }
    }
}
