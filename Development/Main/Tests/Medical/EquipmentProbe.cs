using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using Newtonsoft.Json;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

// Private observation only. The existing integrity fixture owns all wounds,
// aircraft, boarding, kit, rewards and replay attempts. Sample after both
// the stock soldier's LateUpdate and the equipment/pose hooks.
[BepInPlugin(Guid,"VCS casualty equipment and cabin geometry","1.0")]
[BepInDependency("leo.vcs.evacproof")]
[DefaultExecutionOrder(8900)]
public sealed class VcsEquipmentProbe:BaseUnityPlugin
{
    const string Guid="leo.vcs.equipproof";
    const int Down=1,Board=2,Flight=4,Unload=8,Healed=16;
    static VcsEquipmentProbe self;
    Squad field,lift;
    Aircraft ibis;
    int patient,leader;
    uint carrier;
    bool complete;
    Harmony hooks;
    ConfigEntry<bool> pictures;
    int stage,observed,actorStages,packStages,emptyStages;
    int emptySlots,emptyDraws,duplicates,floating,errors,drags,mixed,flyingFrames;
    int fitted,stocks,cradles,launchers,carriedTubes,aimedTubes,pendingTubes,hiddenTubes,nativeBodies,sourcePacks;
    float shoulderGap;
    float phaseTime,nextScan,packGap,stockGap,cradleGap,tubeGap;
    string first="",reason="";
    readonly List<Renderer> geometry=new();
    readonly HashSet<string> reported=new();

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        self=this;
        pictures=Config.Bind("Probe","Pictures",false,"One-frame diagnostic captures during the integrity run.");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method(typeof(VcsHud),"Draw"),prefix:new HarmonyMethod(typeof(VcsEquipmentProbe),nameof(DrawHud)));
        RenderPipelineManager.beginCameraRendering+=BeforeCamera;
        RenderPipelineManager.endCameraRendering+=AfterCamera;
    }
    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering-=BeforeCamera;
        RenderPipelineManager.endCameraRendering-=AfterCamera;
        Restore();
        hooks?.UnpatchSelf();
        if(self==this)self=null;
    }
    internal static void Observe(Squad team,Squad patients,int index,int lead,uint aircraft,bool recovered)
    {
        if(!self)return;
        self.field=team;self.lift=patients;self.patient=index;self.leader=lead;
        self.carrier=aircraft;self.complete=recovered;
    }
    public Dictionary<string,object> AgenticState()=>new(){
        {"stages",observed},{"actorStages",actorStages},{"packStages",packStages},{"emptyStages",emptyStages},
        {"emptySlots",emptySlots},{"emptyDraws",emptyDraws},{"duplicates",duplicates},{"floating",floating},
        {"flightFrames",flyingFrames},{"dragSamples",drags},{"mixed",mixed},{"stockPacks",sourcePacks},
        {"fitted",fitted},{"bodies",nativeBodies},{"rifles",stocks},{"retainers",cradles},{"launchers",launchers},
        {"carriedTubes",carriedTubes},{"aimedTubes",aimedTubes},{"pendingTubes",pendingTubes},{"hiddenTubes",hiddenTubes},
        {"maxTubeShoulder",shoulderGap},{"baked",baked},{"maxTrim",trimGap},{"maxPack",packGap},{"maxStockShoulder",stockGap},{"maxRetainer",cradleGap},{"maxTube",tubeGap},
        {"first",first},{"errors",errors},{"reason",reason},{"photos",photos},{"restored",restored},
        {"clear",emptyDraws==0&&duplicates==0&&floating==0&&errors==0}
    };

    void LateUpdate()
    {
        if(!self||!field||errors>0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            PollPhoto();
            if(!ibis&&carrier!=0&&new PersistentID{Id=carrier}.TryGetUnit(out var unit))ibis=unit as Aircraft;
            int current=!lift?(VcsMedical.Down(field.Members[patient])?Down:0):
                lift.Mode==SquadMode.Boarding?Board:
                lift.Mode==SquadMode.Carried&&lift.CarrierId==carrier&&ibis&&!ibis.IsLanded()?Flight:
                lift.Mode==SquadMode.Deploying?Unload:
                complete&&lift.Mode==SquadMode.Ground?Healed:0;
            if(current!=stage){stage=current;phaseTime=Time.time;nextScan=0;}
            // Wait one presentation turn at transitions. A briefly unassigned
            // pre-Start clone is not a valid test of the active boarding rig.
            if(stage==0||Time.time-phaseTime<.16f||Time.time<nextScan)return;
            nextScan=Time.time+.18f;
            Inspect();
            if(pictures.Value&&Time.time-phaseTime>.55f)Photograph();
        }
        catch(Exception ex){Fail(ex);}
    }
    void Fail(Exception ex)
    {
        if(errors++!=0)return;
        reason=ex.GetBaseException().Message;
        Logger.LogError(ex);
    }

    // Renderer.isVisible includes unrelated cameras and excludes off-screen
    // debris. Test whether a real surface could be drawn by an exterior eye.
    static bool Draws(Renderer r)
    {
        if(!r||!r.enabled||r.forceRenderingOff||!r.gameObject.activeInHierarchy||
            r.shadowCastingMode==ShadowCastingMode.ShadowsOnly)return false;
        if(r is SkinnedMeshRenderer skin)return skin.sharedMesh&&skin.sharedMesh.vertexCount>0;
        return r is MeshRenderer&&r.TryGetComponent<MeshFilter>(out var f)&&f.sharedMesh&&f.sharedMesh.vertexCount>0;
    }
    static Vector3 Centre(Renderer r)=>r.transform.TransformPoint(r.localBounds.center);
    void Report(string issue,Member m,Renderer r,float gap=0)
    {
        string tag=issue+" "+m.Owner.Vehicle.persistentID.Id+"/"+m.RuntimeIndex+" "+(r?r.name:"missing");
        if(!reported.Add(tag))return;
        var point=r?Centre(r):m.Part.transform.position;
        string row=$"{tag} mode={m.Owner.Mode} stage={stage} root={m.Part.transform.InverseTransformPoint(point):F3}"+
            $" gap={gap:F3}m"+(ibis?$" ibis={ibis.transform.InverseTransformPoint(point):F3}":"");
        if(first.Length==0)first=row;
        Logger.LogWarning(row);
    }
    int CheckEmpty(Squad s)
    {
        int count=0;
        foreach(var m in s.Members)
        {
            if(!m.Part||m.Part.hitPoints>0&&!m.Model.Dead)continue;
            count++;
            m.Part.GetComponentsInChildren(true,geometry);
            foreach(var r in geometry)
                if(Draws(r)){emptyDraws++;Report("Visible on empty slot",m,r);}
        }
        return count;
    }
    void Inspect()
    {
        var subject=stage==Down?field:lift;
        if(!subject||subject.Spec.Key!="PARA_SUPPLY"||!subject.Members[patient].Part)
            throw new Exception("Lost the actual supply patient");
        if(stage==Down&&VcsMedical.Patient(field.Members[patient])?.Dragger!=null)drags++;
        if(lift)
        {
            int vacancies=CheckEmpty(lift);
            int absences=CheckEmpty(field);
            if(vacancies==lift.Members.Length-1&&absences==1)emptyStages|=stage;
            if(stage==Flight)
            {
                if(!Transport.IsIbis(ibis.definition)||lift.AliveCount!=1)throw new Exception("Expected one patient on the Ibis");
                flyingFrames++;
                emptySlots=vacancies;
                foreach(var other in Transport.Carried(ibis))
                    if(other!=lift&&other.Spec.Key=="PARA_SUPPLY")
                    {
                        int active=0;
                        foreach(var m in other.Members)if(CheckActor(m,false))active++;
                        mixed=Math.Max(mixed,active);
                    }
            }
        }
        // Include the MANPADS supplier who remains with the requester.
        // Ignore the controlled member, whose renderer is hidden in first person.
        for(int i=0;i<field.Members.Length;i++)
            if(i!=patient&&i!=leader)CheckActor(field.Members[i],false);
        CheckActor(subject.Members[patient],true);
        if((observed&stage)==0)
            Logger.LogInfo($"Equipment stage {stage}, patient {subject.Vehicle.persistentID.Id}/{patient}, empty draws {emptyDraws}, pack gap {packGap:F3}m");
        observed|=stage;
    }

    bool CheckActor(Member m,bool subject)
    {
        if(!m.Part||m.Part.hitPoints<=0||m.Model.Dead)return false;
        var actor=m.Part.GetComponent<SoldierAppearance>();
        var pose=actor?actor.weaponPose:null;
        MeshRenderer original=null,pack=null,retainers=null,kit=null;
        SkinnedMeshRenderer body=null,trim=null;
        m.Part.GetComponentsInChildren(true,geometry);
        foreach(var r in geometry)
        {
            if(!r)continue;
            switch(r.name)
            {
                case "Ibis role equipment":kit=r as MeshRenderer;break;
                case "Support supply pack":original=r as MeshRenderer;break;
                case "Fitted support pack":pack=r as MeshRenderer;break;
                case "Pack launcher retainers":retainers=r as MeshRenderer;break;
                case "Ibis animated native body":body=r as SkinnedMeshRenderer;break;
                case "Ibis fitted equipment":trim=r as SkinnedMeshRenderer;break;
            }
        }
        if(original)sourcePacks++;
        if(Draws(original)&&(Draws(pack)||m.Model.DetailedRig))
        {
            duplicates++;
            Report("Ground pack persists after adoption",m,original);
        }
        if(pose==null||!pose.spine||!Draws(body))return false;
        nativeBodies++;
        if(subject)actorStages|=stage;
        bool fittedCorrectly=false;
        var spine=pose.spine;
        if(Draws(pack))
        {
            fitted++;
            float dist=Vector3.Distance(Centre(pack),spine.position);
            packGap=Mathf.Max(packGap,dist);
            if(!pack.transform.IsChildOf(spine)||!(dist<.75f))
            {floating++;Report("Unbound support pack",m,pack,dist);}
            else
            {
                fittedCorrectly=original&&!Draws(original);
                if(subject&&fittedCorrectly)packStages|=stage;
            }
        }
        if(Draws(retainers))
        {
            cradles++;
            float dist=Vector3.Distance(Centre(retainers),spine.position);
            cradleGap=Mathf.Max(cradleGap,dist);
            if(!retainers.transform.IsChildOf(spine)||!(dist<.85f)){floating++;Report("Launcher cradle detached",m,retainers,dist);}
            if(pose.launcher)
            {
                // In the readiness pose the tube has actually left the pack.
                // Measure drawn geometry at the vest mount or the shoulder,
                // excluding only the moment of travel between those anchors.
                bool raised=pose.AtLauncherRest(true)&&pose.launcherRest&&pose.shoulderPocket;
                if(!raised&&pose.LauncherRaised)pendingTubes++;
                else
                {
                    var at=raised?pose.shoulderPocket.position:Centre(retainers);
                    float nearest=float.MaxValue;
                    foreach(var r in geometry)
                        if(Draws(r)&&r.transform.IsChildOf(pose.launcher.transform))
                        {
                            var local=r.transform.InverseTransformPoint(at);
                            var surface=r.transform.TransformPoint(r.localBounds.ClosestPoint(local));
                            nearest=Mathf.Min(nearest,Vector3.Distance(at,surface));
                        }
                    if(nearest==float.MaxValue)hiddenTubes++;
                    else
                    {
                        launchers++;
                        if(raised)
                        {
                            aimedTubes++;
                            nearest=Mathf.Max(nearest,Vector3.Distance(pose.launcherRest.position,at));
                            shoulderGap=Mathf.Max(shoulderGap,nearest);
                        }
                        else{carriedTubes++;tubeGap=Mathf.Max(tubeGap,nearest);}
                        if(!pose.launcher.transform.IsChildOf(spine)||!(nearest<(raised?.35f:.45f)))
                        {floating++;Report(raised?"Tube separated from shoulder":"Tube separated from cradle",m,retainers,nearest);}
                    }
                }
            }
        }
        if(pose.stock&&pose.shoulderPocket&&Draws(pose.ibisWeaponRenderer)&&pose.weapon&&
            pose.weapon.lossyScale.sqrMagnitude>0)
        {
            stocks++;
            float dist=Vector3.Distance(pose.stock.position,pose.shoulderPocket.position);
            stockGap=Mathf.Max(stockGap,dist);
            float close=Mathf.Min(dist,Vector3.Distance(pose.stock.position,spine.position));
            if(pose.sling)close=Mathf.Min(close,Vector3.Distance(pose.stock.position,pose.sling.position));
            // Carry, slung and shoulder poses intentionally differ.
            if(!(close<1.15f)){floating++;Report("Rifle stock outside torso",m,pose.ibisWeaponRenderer,dist);}
        }
        if(subject&&Draws(trim)&&(baked&stage)==0)SampleTrim(m,body,trim,pack,kit);
        return fittedCorrectly;
    }

    int baked;
    float trimGap;
    // Skinned bounds alone can stay on the soldier while individual triangles
    // hang in space. Check the posed surface once per leg against live bones.
    void SampleTrim(Member m,SkinnedMeshRenderer body,SkinnedMeshRenderer trim,MeshRenderer pack,MeshRenderer kit)
    {
        // Match IbisBodyChecks718.Sample. BakeMesh has already converted
        // the clothing from the armature scale, so rotate/translate only.
        // Project onto the real vest to check the dorsal supply module.
        var anchors=body.bones.Where(b=>b).Select(b=>b.position).ToArray();
        var sampled=new Mesh();
        try
        {
            trim.BakeMesh(sampled);
            var vertices=sampled.vertices;
            if(vertices.Length==0||anchors.Length==0)
                throw new InvalidOperationException("The fitted uniform lacks a matching skeleton.");
            var model=Matrix4x4.TRS(trim.transform.position,trim.transform.rotation,Vector3.one);
            var torso=m.Part.GetComponent<SoldierAppearance>().weaponPose.spine;
            var frame=pack?Quaternion.Inverse(pack.transform.rotation):Quaternion.identity;
            float worst=0;
            var rear=new Bounds();
            int samples=0;
            foreach(var v in vertices)
            {
                var point=model.MultiplyPoint3x4(v);
                float best=float.MaxValue;
                foreach(var a in anchors)best=Mathf.Min(best,(point-a).sqrMagnitude);
                worst=Mathf.Max(worst,best);
                var local=frame*(point-torso.position);
                if(local.z<-.115f&&Mathf.Abs(local.x)<.165f&&local.y>-.11f&&local.y<.48f)
                {
                    if(samples++==0)rear=new Bounds(local,Vector3.zero);else rear.Encapsulate(local);
                }
            }
            worst=Mathf.Sqrt(worst);
            baked|=stage;trimGap=Mathf.Max(trimGap,worst);
            Logger.LogInfo($"Equipment stage {stage}: {vertices.Length} posed trim vertices, maximum nearest joint distance {worst:F3}m");
            if(pack)
            {
                var extra=kit?frame*(Centre(kit)-torso.position):Vector3.zero;
                string detail=$"rear samples={samples}, low={rear.min:F3}, high={rear.max:F3}, module={frame*(Centre(pack)-torso.position):F3}";
                if(kit)
                {
                    var modelKit=kit.GetComponent<MeshFilter>().sharedMesh;
                    if(modelKit.isReadable)
                    {
                        var shape=new Bounds(extra,Vector3.zero);
                        var rearProfile=new float[10];
                        var halfWidth=new float[10];
                        foreach(var p in modelKit.vertices)
                        {
                            var q=frame*(kit.transform.TransformPoint(p)-torso.position);
                            shape.Encapsulate(q);
                            int row=Mathf.FloorToInt(q.y*20f);
                            if(q.z>=-.14f||row<0||row>=rearProfile.Length)continue;
                            rearProfile[row]=Mathf.Max(-q.z,rearProfile[row]);
                            halfWidth[row]=Mathf.Max(Mathf.Abs(q.x),halfWidth[row]);
                        }
                        detail+=$" kitLow={shape.min:F3} kitHigh={shape.max:F3}";
                        if(stage==Down)Logger.LogInfo("Vest profile per 5cm from spine: "+string.Join(" ",
                            rearProfile.Select((z,i)=>$"{z:F3}/{halfWidth[i]:F3}")));

                    }
                }
                Logger.LogInfo("Pack fit "+stage+" "+detail);
            }
            if(!(worst<1.15f)){floating++;Report("Uniform attachment outside skeleton",m,trim,worst);}
        }
        finally{UnityEngine.Object.Destroy(sampled);}
    }

    // The scenario-owned camera stays on the requester. A render-only
    // matrix, restored before that frame ends, provides each review image.
    int photoFrame=-1,photos,restored,pending;
    Camera photoCamera;
    bool installed,priorCustom,applied;
    Matrix4x4 previous,review;
    string photoPath;
    static bool DrawHud()=>!self||self.photoFrame!=Time.frameCount;
    void PollPhoto()
    {
        if(photoFrame!=Time.frameCount&&photoCamera)Restore();
        if(photoPath==null)return;
        if(File.Exists(photoPath+".png")&&File.Exists(photoPath+".json"))
        {photos|=pending;photoPath=null;pending=0;}
    }
    void Photograph()
    {
        if(photoPath!=null||(photos&stage)!=0||stage==Unload)return;
        var cam=VcsView.Camera;
        if(!cam)return;
        Vector3 eye,target;
        string name;
        float tangent=Mathf.Tan(Mathf.Clamp(cam.fieldOfView,25,100)*Mathf.Deg2Rad*.5f);
        if(stage==Flight)
        {
            // Clear the ground before looking upwards beneath the airframe.
            if(ibis.radarAlt<12)return;
            var t=ibis.transform;
            target=t.TransformPoint(new Vector3(0,-1,-1.7f));
            var offset=t.TransformDirection(new Vector3(10,-6,-15).normalized);
            eye=target+offset*Mathf.Clamp(6.6f/tangent,13,22);
            name="Med-03-Ibis";
            Underbody();
        }
        else
        {
            var m=(stage==Down?field:lift).Members[patient];
            var slot=m.Part.transform;
            var actor=m.Part.GetComponent<SoldierAppearance>();
            var spine=actor?actor.weaponPose?.spine:null;
            if(!spine||!spine.gameObject.activeInHierarchy)return;
            target=spine.position;
            var forward=Vector3.ProjectOnPlane(slot.forward,Vector3.up);
            var axis=forward.sqrMagnitude>.001f?Quaternion.LookRotation(forward,Vector3.up):Quaternion.identity;
            var offset=new Vector3(-1.5f,stage==Down?1.32f:.65f,-1.1f).normalized;
            eye=target+axis*offset*Mathf.Clamp(1.34f/tangent,1.8f,4.2f);
            name=stage==Down?"Med-01-Wounded":stage==Board?"Med-02-Boarding":"Med-04-Recovered";
        }
        var facing=Quaternion.LookRotation(target-eye,Vector3.up);
        review=Matrix4x4.Scale(new Vector3(1,1,-1))*Matrix4x4.TRS(eye,facing,Vector3.one).inverse;
        photoCamera=cam;photoFrame=Time.frameCount;pending=stage;applied=false;
        photoPath=Picture(name);
    }
    // Diagnostic only. Do not equate small landing gear, antennae, or
    // underslung stores with a floating mesh on an empty infantry slot.
    void Underbody()
    {
        ibis.GetComponentsInChildren(true,geometry);
        int n=0;
        foreach(var r in geometry)
        {
            if(!Draws(r)||r.bounds.extents.magnitude>.85f)continue;
            var at=ibis.transform.InverseTransformPoint(Centre(r));
            if(at.y>-.9f||at.z>2.5f)continue;
            Logger.LogInfo($"Ibis underside {r.transform.parent?.name}/{r.name} centre={at:F3}, extent={r.bounds.extents:F3}");
            if(++n>=18)break;
        }
    }
    static bool Same(Matrix4x4 a,Matrix4x4 b)
    {
        for(int i=0;i<16;i++)if(Mathf.Abs(a[i]-b[i])>.0001f)return false;
        return true;
    }
    void BeforeCamera(ScriptableRenderContext _,Camera camera)
    {
        if(!photoCamera||camera!=photoCamera||installed||photoFrame!=Time.frameCount)return;
        previous=camera.worldToCameraMatrix;
        camera.ResetWorldToCameraMatrix();
        priorCustom=!Same(previous,camera.worldToCameraMatrix);
        installed=true;
        camera.worldToCameraMatrix=review;
        applied=Same(review,camera.worldToCameraMatrix);
    }
    void AfterCamera(ScriptableRenderContext _,Camera camera)
    {
        if(photoCamera&&camera==photoCamera)Restore();
    }
    void Restore()
    {
        if(installed&&photoCamera)
        {
            if(priorCustom)photoCamera.worldToCameraMatrix=previous;
            else photoCamera.ResetWorldToCameraMatrix();
            if(applied&&photoFrame==Time.frameCount&&Same(previous,photoCamera.worldToCameraMatrix))
                restored|=pending;
        }
        installed=false;photoCamera=null;
    }
    static string Picture(string name)
    {
        var host=Chainloader.PluginInfos["com.baanish.nuclearoption.agenticframework"].Instance;
        var type=host.GetType();
        var run=(string)AccessTools.Field(type,"runDir").GetValue(host);
        var trace=AccessTools.Field(type,"trace").GetValue(host);
        var write=(Action<JsonTextWriter,Dictionary<string,string>>)AccessTools.Field(type,"writeSample").GetValue(host);
        Action<JsonTextWriter> read=w=>write(w,null);
        var args=new Dictionary<string,string>{{"name",name},{"hide_chat","true"}};
        var reply=(Dictionary<string,object>)AccessTools.Method("NoAgenticFramework.Act:Screenshot")
            .Invoke(null,new object[]{args,host,run,trace,read});
        if(!reply.TryGetValue("accepted",out var ok)||!true.Equals(ok))
            throw new InvalidOperationException("Framework rejected medical capture "+name);
        return Path.Combine(run,"shots",name);
    }
}
