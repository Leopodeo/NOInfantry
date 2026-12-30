using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Close view of the existing gun. No colliders, aim transforms or weapon
    // inputs live here. The carriage and elevation follow the game's pivots.
    internal sealed partial class DirectModel
    {
        static readonly Vector3 X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        static readonly Dictionary<string,Mesh> meshes=new();
        readonly List<(Renderer renderer,bool prior)> stock=new();
        internal List<(Renderer renderer,bool prior)> Stock=>stock;
        Member owner;
        FieldWeapon field;
        Transform axis,muzzle,baseFrame,tube,primary,second;
        static DirectModel closeUp;
        Rig rig;
        int previous=-1,shotIndex;
        float phase,lastKick,cycle;
        Vector3 offset;
        internal Transform Root {get;private set;}
        internal int Kind {get;private set;}=-1;
        internal int Steps=>4;
        // Both the view and host aim reference the same spade-grip firing
        // frame. Keep the rear sight below the reticle even in high traverse.
        internal static readonly Vector3 HeavyEye=P(.006f,.189f,-.702f);
        internal static readonly Vector3 HeavyAperture=P(0,.129f,-.596f);
        internal Vector3 Eye=>ControlMount.TransformPoint(rig.Eye);
        internal Vector3 AimEye=>tube.TransformPoint(rig.Sight);
        internal Vector3 Objective=>tube.TransformPoint(P(-.245f,.093f,.137f));
        internal Vector3 Focus=>Root.TransformPoint(rig.Look);
        internal Vector3 Muzzle=>tube.TransformPoint(rig.End+Lateral(shotIndex)+Travel(shotIndex));
        Vector3 Lateral(int shot)=>X*(Kind==0?((shot&1)==0?-.095f:.095f):Kind==1?.079f:0f);
        // Cosmetic travel only. During a render hitch the native gun can
        // step more than once, so use the queried barrel, not the last one.
        Vector3 Travel(int shot)
        {
            var part=Kind==0&&(shot&1)!=0?second:primary;
            if(!part)return Vector3.zero;
            var delta=Z*part.localPosition.z;
            if(Kind==1)
            {
                // Every sixth of a turn a different tube reaches the firing
                // index. Pick the actual nearest tube between physics ticks.
                float phase=Mathf.DeltaAngle(0,part.localEulerAngles.z);
                var radial=Quaternion.AngleAxis(phase-Mathf.Round(phase/60f)*60f,Z)*X;
                delta+=(radial-X)*.079f;
            }
            return delta;
        }
        internal static bool Motion(Member m,int shot,out Vector3 delta)
        {
            delta=default;
            if(closeUp==null||closeUp.owner!=m||!closeUp.Root)return false;
            delta=closeUp.Travel(shot);return true;
        }
        // Only the heavy MG has spades bolted to the backplate itself. The
        // other three grips sit on the level traverse yoke throughout pitch.
        Transform ControlMount=>Kind==4?tube:Root;
        internal Quaternion ControlFrame=>ControlMount.rotation;
        internal Vector3 Left=>ControlMount.TransformPoint(rig.Grips-X*rig.Width);
        internal Vector3 Right=>ControlMount.TransformPoint(rig.Grips+X*rig.Width);
        internal bool Owns(Renderer r)=>Root&&r&&r.transform.IsChildOf(Root);
        internal string Label(int step)=>rig!=null&&(uint)step<Steps?rig.Stages[step]:"READY";
        internal bool UseLeft(int step)=>rig!=null&&rig.UseLeft(Mathf.Clamp(step,0,3));
        internal Vector3 WorkEye(int step)=>Root.TransformPoint(rig.Eyes[Mathf.Clamp(step,0,3)]);
        internal Vector3 WorkFocus(int step)=>Root.TransformPoint(rig.Focus(Mathf.Clamp(step,0,3)));
        internal Vector3 From(int step)=>Point(step,0);
        internal Vector3 To(int step)=>Point(step,1);
        internal Vector3 Contact(int step)=>Point(step,Mathf.Clamp01(phase-step));
        Vector3 Point(int step,float t)=>tube.TransformPoint(rig.Point(Mathf.Clamp(step,0,3),t));

        abstract class Rig
        {
            internal Vector3 Eye,Sight,Look,Grips,End;
            internal float Width;
            internal Vector3[] Eyes;
            internal string[] Stages;
            internal abstract bool UseLeft(int step);
            internal abstract Vector3 Point(int step,float t);
            internal virtual Vector3 Focus(int step)=>Vector3.Lerp(Point(step,0),Point(step,1),.5f);
            internal abstract void Move(float phase,float recoil,int loaded,int reserve,float advance,int shot);
            internal virtual Vector3 Port(int shot)=>P(.08f,-.015f,-.15f);
            internal virtual float Throw(int shot)=>1;
        }

        static Transform Frame(Transform parent,string name,Vector3 position=default)
        {
            var go=new GameObject("VCS / Station / "+name){hideFlags=HideFlags.DontSave};
            var t=go.transform;
            t.SetParent(parent,false);t.localPosition=position;
            return t;
        }
        static Mesh Shape(string key,Action<MeshBuild> geometry)
        {
            if(meshes.TryGetValue(key,out var existing)&&existing)return existing;
            var b=new MeshBuild();
            geometry(b);
            var mesh=CannonFinish.Create(b,key);
            mesh.name="VCS / Station / "+key;
            return meshes[key]=mesh;
        }
        static Transform Part(Transform parent,string name,Action<MeshBuild> geometry,Vector3 position=default)
        {
            var mesh=Shape(name,geometry);
            var t=Frame(parent,name,position);
            t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=t.gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterials=CannonFinish.For(mesh);
            r.shadowCastingMode=ShadowCastingMode.On;
            r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            return t;
        }
        static float Ease(float a,float b,float value)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,value));
        static float Stroke(float phase,int step)=>Mathf.Clamp01(phase-step);
        static void Show(Transform t,bool visible)
        {
            if(t&&t.gameObject.activeSelf!=visible)t.gameObject.SetActive(visible);
        }
        // Hide only the solid art being replaced. The donor's muzzle flash,
        // smoke, other crew, trailer, sightline and network state are untouched.
        void Mask(Transform t)
        {
            if(!t)return;
            foreach(var r in t.GetComponentsInChildren<Renderer>(true))
            {
                if(!(r is MeshRenderer||r is SkinnedMeshRenderer)||!r.enabled||r.forceRenderingOff)continue;
                stock.Add((r,r.forceRenderingOff));r.forceRenderingOff=true;
            }
        }
        internal bool Bind(Member m,FieldWeapon mount)
        {
            if(m==null||!m.Part||!m.Owner){Clear();return false;}
            int kind=mount?(VcsRecoilless.Is(mount)?VcsRecoilless.FeedKind:mount.Kind):
                VcsRecoilless.Gunner(m)?VcsRecoilless.FeedKind:AirDefense.HasCannon(m.Owner.Spec,m.Role)?0:
                m.Owner.Spec.Key=="MG_TEAM"&&m.Role==Role.MachineGun?4:-1;
            var turret=mount?mount.Turret:m.Turret;
            if(kind<0||kind==3||kind>VcsRecoilless.FeedKind||mount&&(mount.Kind==4||mount.Kind==5||mount.Vehicle is Building)||!turret)
            {Clear();return false;}
            var parent=mount?mount.transform:m.Part.transform;
            if(owner==m&&ReferenceEquals(field,mount)&&Kind==kind&&Root&&Root.parent==parent&&axis&&tube)return true;
            Clear();
            var weapon=mount?mount.Armament:m.Weapon;
            if(!weapon)return false;
            axis=F.Get<Transform>(turret,"elevationTransform");
            if(!axis)axis=turret.transform;
            var ports=F.Get<Transform[]>(weapon,kind==2?"launchTransforms":"muzzles");
            muzzle=ports!=null&&ports.Length>0?ports[0]:null;
            if(!muzzle&&kind==2)muzzle=F.Get<Transform>(weapon,"launchTransform");
            owner=m;field=mount;Kind=kind;baseFrame=parent;
            // The MG's native gun is offset from the infantry yaw axis.
            offset=kind==4?X*.12f:kind==VcsRecoilless.FeedKind&&!mount&&axis==turret.transform?VcsRecoilless.Offset:Vector3.zero;
            try
            {
                if(mount)
                {
                    Mask(turret.transform);
                    var seat=mount.StationView?.Station(0);
                    if(seat)Mask(seat.Find("Sight and control yoke"));
                }
                else if(m.Model!=null&&m.Model.Tripod)Mask(m.Model.Tripod.transform);
                Root=Frame(parent,"Direct fire "+kind);
                tube=Frame(Root,"Trunnions");
                Align(1);
                var port=muzzle?axis.InverseTransformPoint(muzzle.position)-offset:Vector3.zero;
                rig=kind switch
                {
                    0=>new Twin(Root,tube,port,!mount),
                    1=>new Rotary(Root,tube),
                    2=>new Guided(Root,tube,port),
                    VcsRecoilless.FeedKind=>new Recoilless(Root,tube,mount),
                    _=>new Heavy(Root,tube)
                };
                // Bind once. Never search the model hierarchy in a firing tick.
                for(int i=0;i<tube.childCount;i++)
                {
                    var part=tube.GetChild(i);
                    switch(part.name)
                    {
                        case "VCS / Station / 23 fluted recoil group":
                            if(part.localPosition.x<0)primary=part;else second=part;
                            break;
                        case "VCS / Station / 20 six barrel rotor":
                        case "VCS / Station / HMG recoil tube and charging handle":primary=part;break;
                    }
                }
                closeUp=this;
                shotIndex=VcsLink.Shots;
                if(kind!=2&&kind!=VcsRecoilless.FeedKind)Cases();
                StationDetail.Attach(Root,Root,0,stock);
                return true;
            }
            catch { Clear();throw; }
        }
        internal void Clear()
        {
            if(closeUp==this)closeUp=null;
            primary=second=null;
            StationDetail.Drop(Root);
            if(Root)
            {
                Root.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(Root.gameObject);
            }
            foreach(var entry in stock)if(entry.renderer)entry.renderer.forceRenderingOff=entry.prior;
            stock.Clear();owner=null;field=null;rig=null;
            Root=baseFrame=tube=axis=muzzle=null;
            Kind=previous=-1;shotIndex=0;phase=lastKick=cycle=0;
            cases=null;
        }

        internal static Quaternion Level(Transform baseFrame,Transform axis)
        {
            // Cross from elevation.right remains stable at near vertical aim.
            var up=baseFrame.up;
            var forward=Vector3.Cross(axis.right,up);
            if(forward.sqrMagnitude<.0001f)forward=baseFrame.forward;
            return Quaternion.LookRotation(forward,up);
        }
        void Align(float follow)
        {
            var level=Level(baseFrame,axis);
            Root.SetPositionAndRotation(axis.position+level*offset,level);
            tube.rotation=Quaternion.Slerp(level,axis.rotation,follow);
        }

        internal void Pose(float phase,float recoil,int loaded,int reserve,float follow=0)
        {
            if(!Root||!tube||!axis||!baseFrame||rig==null)return;
            Align(follow);
            int rounds=Mathf.Max(0,loaded);
            float kick=Mathf.Clamp01(recoil);
            bool firing=this.phase<=0&&phase<=0&&previous>=0;
            // Ammo can switch from the carried rifle to a three-round test
            // belt (or arrive before the first shot update on a peer). Only
            // confirmed fire advances the case pool, never that inventory swap.
            int fired=firing?Mathf.Clamp(VcsLink.Shots-shotIndex,0,8):0;
            if(fired>0)
            {
                cycle=1;
                shotIndex=VcsLink.Shots-fired;
                for(int i=0;i<fired;i++)Eject(++shotIndex,i);
            }
            else if(firing&&kick>lastKick+.12f)cycle=1;
            else cycle=Mathf.Max(0,cycle-Time.deltaTime*(Kind==0?9:Kind==1?18:13));
            lastKick=kick;previous=rounds;
            shotIndex=VcsLink.Shots;
            this.phase=Mathf.Clamp(phase,0,Steps);
            rig.Move(this.phase,kick,rounds,Mathf.Max(0,reserve),cycle,shotIndex);
            TickCases();
        }

        // A short-lived visual pool. Only the confirmed shot counter launches
        // brass, including bursts represented by one remote update.
        struct Case
        {
            internal Transform Body;
            internal Vector3 Start,Velocity,Spin;
            internal float Age;
        }
        Case[] cases;
        void Cases()
        {
            cases=new Case[Kind==1?12:6];
            string key="Discarded casing "+Kind;
            float scale=Kind==0?1:Kind==1?.86f:.54f;
            for(int i=0;i<cases.Length;i++)
            {
                var shell=Part(Root,key,b=>Cartridge(b,scale,false));
                Show(shell,false);cases[i].Body=shell;
            }
        }
        void Eject(int round,int batch)
        {
            if(cases==null)return;
            ref var c=ref cases[(int)((uint)round%(uint)cases.Length)];
            float side=rig.Throw(round);
            float variance=(round*17%11)*.047f;
            c.Start=tube.localRotation*rig.Port(round);
            c.Velocity=P(side*(1.72f+variance),.64f+variance,-.42f-variance*.44f);
            c.Spin=P(481f+variance*303f,side*322f,side*651f);
            c.Age=.017f*batch;
            Show(c.Body,true);
        }
        void TickCases()
        {
            if(cases==null)return;
            for(int i=0;i<cases.Length;i++)
            {
                ref var c=ref cases[i];
                if(!c.Body.gameObject.activeSelf)continue;
                float t=c.Age;
                var p=c.Start+c.Velocity*t-Y*(4.905f*t*t);
                if(t>.46f||p.y<-.78f){Show(c.Body,false);continue;}
                c.Body.SetLocalPositionAndRotation(p,Quaternion.Euler(c.Spin*t));
                c.Age+=Time.deltaTime;
            }
        }
    }
}
