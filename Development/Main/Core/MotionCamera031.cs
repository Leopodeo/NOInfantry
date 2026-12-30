using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Called only by the isolated native host fixtures on an explicit opt-in.
    // The camera observes a real unit. Never pose a bone or move a transport here.
    internal sealed class MotionCamera031 : IDisposable
    {
        private readonly Camera camera;
        private readonly RenderTexture buffer;
        private readonly Texture2D texture;
        private readonly Transform carrier;
        private readonly Vector3 lookAt,offset;
        private readonly string prefix;
        private int frame;
        private float time,lastTrace=-1;
        private readonly bool video;
        private readonly int originalRate;
        private readonly float oldScale;
        private readonly StreamWriter log;
        private MotionCamera031(Transform transform,Vector3 centre,Vector3 eye,string label,bool animate)
        {
            carrier=transform;lookAt=centre;offset=eye;video=animate;
            prefix=Path.Combine(BepInEx.Paths.GameRootPath,"presentation031-live-"+label+"-");
            log=new StreamWriter(prefix+"steps.txt",false);
            foreach(var c in Camera.allCameras.Where(c=>c.CompareTag("MainCamera")))c.tag="Untagged";
            camera=new GameObject("Local movement observer").AddComponent<Camera>();
            camera.tag="MainCamera";camera.fieldOfView=44;
            camera.nearClipPlane=.046f;camera.farClipPlane=84;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.37f,.47f,.54f);
            camera.depth=80;
            buffer=new RenderTexture(960,600,24);
            texture=new Texture2D(buffer.width,buffer.height,TextureFormat.RGB24,false);
            camera.targetTexture=buffer;
            Position();
            time=Time.time;oldScale=Time.timeScale;originalRate=Time.captureFramerate;
            if(animate){Time.captureFramerate=24;Time.timeScale=1f;}
        }
        internal static MotionCamera031 Open(Transform t,Vector3 centre,Vector3 eye,string label)
        {
            var flags=Environment.GetCommandLineArgs();
            bool animate=flags.Contains("--infantry-motion031");
            return animate||flags.Contains("--infantry-stills031")?
                new MotionCamera031(t,centre,eye,label,animate):null;
        }
        private void Position()
        {
            var p=carrier.TransformPoint(lookAt);
            camera.transform.position=p+carrier.TransformDirection(offset);
            camera.transform.LookAt(p);
        }
        // Only when recording the test flight. Sample the boot vertices
        // themselves, independent of the joints the runtime uses for reach.
        private readonly System.Collections.Generic.Dictionary<Mesh,Vector3[][]> soles=
            new System.Collections.Generic.Dictionary<Mesh,Vector3[][]>();
        private float Below(Member member,GroundTransportHatch hatch)
        {
            if(!hatch.Tread(out var frame,out _,out float scale))return -10;
            var layers=member.Part.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            var trim=System.Array.Find(layers,x=>x.name=="Ibis fitted equipment");
            if(trim==null||trim.sharedMesh==null)return -10;
            var mesh=trim.sharedMesh;var bones=trim.bones;
            int left=System.Array.FindIndex(bones,t=>t!=null&&t.name=="RigTrim_Foot_L");
            int right=System.Array.FindIndex(bones,t=>t!=null&&t.name=="RigTrim_Foot_R");
            if(left<0||right<0)return -10;
            if(!soles.TryGetValue(mesh,out var verts))
            {
                var bind=mesh.bindposes;var weights=mesh.boneWeights;var points=mesh.vertices;
                verts=new Vector3[2][];
                for(int i=0;i<2;i++)
                {
                    int bone=i==0?left:right;
                    var dest=new System.Collections.Generic.List<Vector3>();
                    for(int j=0;j<points.Length;j++)
                        if(weights[j].boneIndex0==bone&&weights[j].weight0>.99f)
                            dest.Add(bind[bone].MultiplyPoint3x4(points[j]));
                    verts[i]=dest.ToArray();
                }
                soles.Add(mesh,verts);
            }
            float deepest=-10;
            for(int i=0;i<2;i++)
            {
                Matrix4x4 world=bones[i==0?left:right].localToWorldMatrix;
                foreach(var local in verts[i])
                    deepest=Mathf.Max(deepest,GroundTransportHatch.BelowTread(frame,scale,world.MultiplyPoint3x4(local)));
            }
            return deepest;
        }
        internal void Tick(Squad team)
        {
            if(carrier==null||team==null||Time.time-time>58f)return;
            Position();
            float t=Time.time-time;
            bool sample=video&&carrier.GetComponent<GroundTransportHatch>()!=null||t>lastTrace+.225f;
            if(!video&&!sample)return;
            if(sample)
            {
                lastTrace=t;
                log.Write($"{frame:D4} {t:F3} {team.Mode}");
                foreach(var m in team.Members)
                {
                    if(m?.Part==null)continue;
                    var appearance=m.Part.GetComponent<SoldierAppearance>();
                    string clip=appearance!=null?F.Get<string>(appearance,"current"):null;
                    log.Write(" "+(clip??"-"));
                    if((clip=="ClimbIn"||clip=="StepOut")&&team.Mode!=SquadMode.Carried&&m.Model.LOD.enabled)
                    {
                        var door=carrier.GetComponent<GroundTransportHatch>();
                        var head=F.Get<Transform>(appearance,"headBone");
                        if(door!=null&&head!=null&&door.Passage(out var sill,out var lintel))
                        {
                            float outwards=Vector3.Dot(head.position-lintel,-carrier.forward);
                            float top=head.position.y+.26f-lintel.y;
                            var bend=F.Get<float>(appearance,"doorBend");
                            log.Write($"(depth{outwards:F2},top{top:F2},duck{bend:F2},boot{Below(m,door):F4})");
                        }
                    }
                }
                log.WriteLine();
                log.Flush();
            }
            var prev=RenderTexture.active;
            try
            {
                camera.Render();
                RenderTexture.active=buffer;
                texture.ReadPixels(new Rect(0,0,buffer.width,buffer.height),0,0,false);
                texture.Apply(false);
                var index=frame++;
                File.WriteAllBytes(prefix+index.ToString("D4")+".jpg",texture.EncodeToJPG(video?91:96));
            }
            finally{RenderTexture.active=prev;}
        }
        public void Dispose()
        {
            log.Dispose();
            Time.captureFramerate=originalRate;
            Time.timeScale=oldScale;
            camera.targetTexture=null;buffer.Release();
            UnityEngine.Object.Destroy(buffer);UnityEngine.Object.Destroy(texture);UnityEngine.Object.Destroy(camera.gameObject);
        }
    }
}