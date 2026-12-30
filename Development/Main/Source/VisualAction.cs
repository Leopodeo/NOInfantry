using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsHands
    {
        // Cosmetic only. Each mesh comes out of the side opening, on the same
        // confirmed shot that animates the action. Never spawn a second bullet.
        struct SpentCase
        {
            internal Transform Body;
            internal Vector3 Start,Velocity,Axis;
            internal Quaternion Rotation;
            internal float Time,Spin;
        }
        static readonly SpentCase[] brass=new SpentCase[9];
        static readonly Mesh[] hulls=new Mesh[3];
        static int index,counter;
        static Vector3 lastEye,eyeVelocity;
        static bool haveEye;
        static Mesh BrassShape(int type)
        {
            if(hulls[type])return hulls[type];
            var b=new MeshBuild();
            float r=type==2?.014f:type==1?.0094f:.0061f;
            float d=type==2?.049f:type==1?.041f:.024f;
            b.Cylinder(P(0,0,-d),P(0,0,.54f*d),r,8,12);
            b.Cylinder(P(0,0,-d-.001f),P(0,0,-d+.0012f),r*1.04f,12,12);
            b.Cylinder(P(0,0,-d-.0015f),P(0,0,-d-.001f),r*.39f,10,8);
            b.Cylinder(P(0,0,-d+.0015f),P(0,0,-d+.0026f),r*1.01f,5,12);
            b.Frustum(P(0,0,d*.54f),P(0,0,d*.76f),r,r*.71f,8,12);
            EquipmentGeometry.Ring(b,P(0,0,d*.76f),P(0,0,d),r*.71f,r*.55f,8,15,12);
            b.Cylinder(P(0,0,d*.75f),P(0,0,d*.79f),r*.56f,15,10);
            var mesh=VcsFieldWeapons.CloseMesh(b,"Spent case");
            mesh.UploadMeshData(true);
            return hulls[type]=mesh;
        }
        static void ForgetAction()
        {
            haveEye=false;eyeVelocity=Vector3.zero;index=counter=0;
            System.Array.Clear(brass,0,brass.Length);
        }
        static void Action(Member m,int fired)
        {
            var view=root.transform.parent;
            var at=view.position;
            if(haveEye&&Time.deltaTime>.0001f)
            {
                var velocity=(at-lastEye)/Time.deltaTime;
                eyeVelocity=velocity.sqrMagnitude>3600f?Vector3.zero:
                    Vector3.Lerp(eyeVelocity,velocity,1-Mathf.Exp(-16*Time.deltaTime));
            }
            lastEye=at;haveEye=true;
            for(int i=0;i<Mathf.Min(fired,3);i++)
            {
                int type=VcsVisualMotion.Heavy(m)?2:role==Role.MachineGun?1:0;
                ref var current=ref brass[index];
                if(!current.Body)
                {
                    var go=new GameObject("VCS / spent case");
                    go.layer=root.layer;go.transform.SetParent(root.transform,false);
                    current.Body=go.transform;
                    go.AddComponent<MeshFilter>().sharedMesh=BrassShape(type);
                    var renderer=go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial=VcsFieldWeapons.HandMaterial;
                    renderer.shadowCastingMode=ShadowCastingMode.Off;
                    renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
                }
                else current.Body.gameObject.SetActive(true);
                float vary=Mathf.Sin(++counter*2.193f);
                current.Time=Time.time-.018f*i;
                current.Start=root.transform.TransformPoint(P(.041f,.009f,.256f));
                current.Rotation=root.transform.rotation;
                current.Velocity=eyeVelocity+current.Rotation*P(1.63f+.24f*vary,1.52f-.26f*vary,-.51f+.12f*vary);
                current.Axis=(current.Rotation*P(.5f+vary,.81f,.23f-vary)).normalized;
                current.Spin=1285+520*vary;
                if(++index==brass.Length)index=0;
            }
            for(int i=0;i<brass.Length;i++)
            {
                ref var c=ref brass[i];
                if(!c.Body||!c.Body.gameObject.activeSelf)continue;
                float age=Time.time-c.Time;
                var point=c.Start+age*c.Velocity+Vector3.down*(4.905f*age*age);
                if(age<0||age>.42f||(point-at).sqrMagnitude>3)
                {c.Body.gameObject.SetActive(false);continue;}
                c.Body.SetPositionAndRotation(point,Quaternion.AngleAxis(c.Spin*age,c.Axis)*c.Rotation);
            }
        }
    }

    internal static partial class VcsVisualMotion
    {
        static int shotFrame=-1,burst;
        internal static int Pending(Member m)=>subject==m&&shotFrame==Time.frameCount?burst:0;
        internal static float BoltTravel(Member m)
        {
            if(m==null||subject!=m)return 0;
            float cycle=Heavy(m)?.235f:m.Role==Role.Sniper?.16f:.109f;
            float t=(Time.time-lastShot)/cycle;
            if(t<0||t>=1)return 0;
            float rise=Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,.27f,t));
            float back=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.36f,.91f,t));
            return rise*(1-back);
        }
    }
}
