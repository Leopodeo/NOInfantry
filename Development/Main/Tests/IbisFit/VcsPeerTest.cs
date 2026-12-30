using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Local visual fixture. Move the observer and preview both faction palettes.
// No lighting overrides, posing,
// forced LOD, input replacement, possession or changes to the actors' meshes.
[BepInPlugin("leo.vcs.uniform","NOInfantry field uniform inspection","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    BepInEx.Configuration.ConfigEntry<int> step;
    sealed class Observer:CameraBaseState
    {
        internal VcsPeerTest scene;
        float oldNear,oldFov;
        public override void EnterState(CameraStateManager m)
        {
            oldNear=m.mainCamera.nearClipPlane;oldFov=m.desiredFOV;
            m.mainCamera.nearClipPlane=.028f;m.cameraVelocity=Vector3.zero;
        }
        public override void LeaveState(CameraStateManager m)
        {
            if(m.mainCamera)m.mainCamera.nearClipPlane=oldNear;
            m.SetDesiredFoV(oldFov,oldFov);
        }
        public override void ChangeState(CameraStateManager m){}
        public override void FixedUpdateState(CameraStateManager m){}
        public override void UpdateState(CameraStateManager m){if(scene)scene.Frame(m);}
    }

    Squad team;
    Aircraft parked;
    Transform soldier,head;
    MeshFilter helmet;
    MeshRenderer cap;
    Material initialMaterial;
    InfantryFactionLook initialLook;
    Observer observer;
    GlobalPosition from;
    int index,frame,settled,errors,headVerts,clothVerts;
    float mark,distance,speed;
    bool timed,detail,native,active,walking,restored,moved,variant,pala,bdf,original;
    string reason="",weaponPair="",uniformPair="";
    void Awake()
    {
        if(Environment.GetCommandLineArgs().Contains("-agentic"))
            step=Config.Bind("Probe","View",0,"Local perspective in the clean test profile.");
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"view",frame},{"settled",settled>6&&Time.unscaledTime-mark>.36f},
        {"ready",active&&detail&&settled>6&&Time.unscaledTime-mark>.5f},{"detail",detail},
        {"head",headVerts},{"kit",clothVerts},{"native",native},{"errors",errors},{"reason",reason},
        {"pala",pala},{"bdf",bdf},{"original",original},{"weaponPair",weaponPair},{"uniformPair",uniformPair},
        {"distance",distance},{"speed",speed},{"moving",walking},{"moved",moved},
        {"restored",restored},{"unpossessed",team&&!VcsLink.Local&&!VcsLink.Active(team,index)&&
            team.Members.All(m=>VcsMotor.Driver(m)==null)}
    };
    // Passive inspection of the live actor. A missing optional weapon pair
    // is reported without forcing a mesh swap or replacing the loadout.
    static string Pair(Mesh m,string owner)
    {
        if(!m)return "No equipped mesh";
        var type=typeof(Squad).Assembly.GetType("NOInfantry.Squads."+owner);
        var pair=type?.GetMethod("Pair",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        object[] args={m,null,null};
        if(pair==null||!(bool)pair.Invoke(null,args))return "No pair for "+m.name;
        var close=(Mesh)args[1];var small=(Mesh)args[2];
        args[0]=small;
        bool matches=(bool)pair.Invoke(null,args)&&(Mesh)args[1]==close&&(Mesh)args[2]==small&&
            close.bindposes.SequenceEqual(small.bindposes)&&close.bounds.Equals(small.bounds)&&
            close.subMeshCount==small.subMeshCount&&close.vertexCount>small.vertexCount;
        return (matches?"Matched":"MISMATCH")+" "+close.name+" "+close.GetIndexCount(0)/3+" / "+small.GetIndexCount(0)/3;
    }
    static bool Native(Mesh mesh,MeshRenderer renderer)
    {
        return mesh&&mesh==IbisHeadAssets.headMesh&&mesh.subMeshCount==1&&
            renderer.sharedMaterials.Length==1&&renderer.sharedMaterial&&renderer.enabled&&
            renderer.transform.parent.name=="Head"&&renderer.gameObject.activeInHierarchy;
    }
    void RestoreLook()
    {
        if(variant&&soldier)FactionUniform.Apply(soldier.gameObject,initialLook);
        variant=false;
    }
    GameObject profiler;
    void OnDestroy(){if(profiler)profiler.SetActive(true);RestoreLook();}
    void FrameOnly()
    {
        var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
        if(!ui)return;
        var graph=HarmonyLib.AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject;
        if(!graph||!graph.activeSelf)return;
        profiler=graph;profiler.SetActive(false);
    }
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception ex){errors++;RestoreLook();reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    }
    void Observe()
    {
        var cm=CameraStateManager.i;
        if(!cm||!cm.mainCamera)return;
        if(!team)
        {
            if(!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ||!p.Aircraft||
                !p.Aircraft.IsLanded()||p.Aircraft.rb.linearVelocity.sqrMagnitude>4||cm.currentState!=cm.cockpitState)return;
            var squad=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Server&&x.Mode==SquadMode.Ground&&
                x.Spec.Key=="RIFLE_SQUAD"&&x.AliveCount==6&&SquadOwnership.CanCommand(x,p));
            if(!squad||(index=VcsRules.Leader(squad))<0)return;
            parked=p.Aircraft;team=squad;
            FrameOnly();NavigationPolicy.Hold(team);
            observer=new Observer{scene=this};cm.SetFollowingUnit(null);cm.SwitchState(observer);
            active=true;mark=Time.unscaledTime;return;
        }
        if(frame==4)
        {
            restored=cm.currentState==cm.cockpitState&&cm.followingUnit==parked;
            return;
        }
        if(cm.currentState!=observer)cm.SwitchState(observer);
        var m=team.Members[index];
        if(!soldier)soldier=m.Part.transform.Find("Blueprinter soldier visual");
        if(!soldier){reason="Waiting for normal high-detail visual";return;}
        if(!detail)
        {
            var mesh=soldier.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f=>f.name=="Ibis soldier head");
            var jacket=soldier.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.name=="Ibis fitted equipment");
            if(!mesh||!jacket){reason="Missing expected helmet or clothing";return;}
            if(soldier.GetComponentsInChildren<MeshFilter>(true).Count(f=>f.name=="Ibis soldier head")!=1)throw new Exception("Duplicate helmet");
            head=mesh.transform;helmet=mesh;cap=mesh.GetComponent<MeshRenderer>();
            headVerts=mesh.sharedMesh.vertexCount;clothVerts=jacket.sharedMesh.vertexCount;
            detail=mesh.sharedMesh.name.Contains("Ibis native soldier head")&&jacket.sharedMesh.name.Contains("articulated field dress");
            reason=detail?"":mesh.sharedMesh.name+" / "+jacket.sharedMesh.name;
            if(!detail)return;
            Logger.LogInfo("IBIS FIT head bounds "+mesh.sharedMesh.bounds.ToString("F4")+" scale "+head.lossyScale.ToString("F4")+" material "+cap.sharedMaterial.name+" head-pivot "+soldier.InverseTransformPoint(head.position).ToString("F4")+" joint "+soldier.InverseTransformPoint(head.parent.position).ToString("F4"));
            var joints=jacket.bones;
            var trim=Array.FindIndex(joints,x=>x&&x.name=="RigTrim_Head");
            var neck=Array.FindIndex(joints,x=>x&&x.name=="Head");
            var spine=Array.FindIndex(joints,x=>x&&x.name=="Spine");
            if(trim<0||neck<0||spine<0||!FieldUniform.Pair(jacket.sharedMesh,out var full,out var medium))
                throw new Exception("Missing clothing joints or intermediate mesh");
            foreach(var lod in new[]{full,medium})
            {
                var weights=lod.boneWeights;
                if(weights.Any(w=>w.boneIndex0==trim))throw new Exception("Legacy headset present");
                if(!weights.Any(w=>w.weight1>0&&((w.boneIndex0==neck&&w.boneIndex1==spine)||(w.boneIndex0==spine&&w.boneIndex1==neck))))
                    throw new Exception("Missing flexible collar");
            }
            var uniform=soldier.GetComponent<FactionUniform>();
            if(!uniform||uniform.Current==InfantryFactionLook.Unknown){detail=false;return;}
            initialLook=uniform.Current;initialMaterial=cap.sharedMaterial;
            var gun=soldier.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.sharedMesh&&
                r.sharedMesh.name.StartsWith("Field_")&&r.sharedMesh.name.Contains("_IbisWeapons"));
            weaponPair=Pair(gun?gun.sharedMesh:null,"FieldWeapons");
            uniformPair=Pair(jacket.sharedMesh,"FieldUniform");
            settled=0;mark=Time.unscaledTime;
        }
        if(frame!=step.Value)
        {
            RestoreLook();
            frame=step.Value;mark=Time.unscaledTime;settled=0;
            if(frame==3)
            {
                from=team.MemberMotion[index].GlobalWorld;
                var goal=(team.transform.position+Vector3.right*38).ToGlobalPosition();
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(),new[]{team},goal,false));
                timed=true;
            }
            if(frame==4)
            {
                active=false;cm.SetFollowingUnit(parked);cm.SwitchState(cm.cockpitState);
                return;
            }
        }
        if(frame==5)
        {
            // Same actor, animation, lights and framing. Only the normal
            // material selection changes. Restore before the next view.
            variant=true;
            FactionUniform.Apply(soldier.gameObject,InfantryFactionLook.BDF);
        }
        if(settled==5)
        {
            if(frame==1)
            {
                native=Native(helmet.sharedMesh,cap);
                pala=initialLook==InfantryFactionLook.PALA&&cap.sharedMaterial.name.Contains("PALA")&&native;
            }
            if(frame==5)bdf=cap.sharedMaterial!=initialMaterial&&cap.sharedMaterial.name.Contains("BDF")&&Native(helmet.sharedMesh,cap);
            if(frame==6)original=cap.sharedMaterial==initialMaterial;
        }
        if(timed)
        {
            var motion=team.MemberMotion[index];
            var d=motion.GlobalWorld-from;
            distance=new Vector2(d.x,d.z).magnitude;speed=motion.Speed;
            walking=distance>.95f&&speed>.25f&&team.ManualDestination&&team.HasDestination;
            moved|=walking;
        }
        settled++;
        Frame(cm);
    }
    void Frame(CameraStateManager cm)
    {
        if(!team||!active||!team.Members[index].Part)return;
        Transform actor=soldier?soldier:team.Members[index].Part.transform;
        var forward=Vector3.ProjectOnPlane(actor.forward,Vector3.up).normalized;
        if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
        bool close=frame==1||frame==5||frame==9||frame==10;
        float tilt=frame==9?81:frame==10?-42:frame==7?47:frame==8?105:close?11:frame==2?-51:frame==3?55:frame==6?90:19;
        float distance=frame==10?.89f:frame==7||frame==8?.81f:close?.635f:frame==2?1.12f:frame==3?3.46f:3.26f;
        Vector3 focus=actor.position+Vector3.up*(frame==7||frame==8?.149f:frame==2?1.33f:.88f);
        if(close&&head)
        {
            focus=head.TransformPoint(Vector3.up*.149f);
            forward=Vector3.ProjectOnPlane(head.forward,Vector3.up).normalized;
        }
        Vector3 direction=Quaternion.AngleAxis(tilt,Vector3.up)*forward;
        Vector3 eye=focus+direction*distance+Vector3.up*(frame==8?-.055f:frame==7?.185f:close?.016f:frame==2?.115f:frame==6?0:.19f);
        cm.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(focus-eye,Vector3.up));
        cm.SetDesiredFoV(37f,37f);
    }
}
