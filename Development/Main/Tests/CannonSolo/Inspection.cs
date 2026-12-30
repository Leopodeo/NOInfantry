using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using UnityEngine;
using UnityEngine.Rendering;

// Only this isolated build contains the second observer. The linked Atlas
// probe still supplies all pointer input, validates the gun and counts shells.
[BepInPlugin("leo.vcs.solo","Atlas solo model inspection","1.0.0")]
[BepInDependency("leo.vcs.cannon")]
[DefaultExecutionOrder(8401)]
public sealed class SoloInspection:BaseUnityPlugin
{
    static SoloInspection instance;
    ConfigEntry<int> angle,release;
    Harmony hooks;
    readonly System.Reflection.FieldInfo armField=AccessTools.Field(typeof(VcsCannonLoad),"arms");
    readonly HashSet<int> materials=new();
    Transform carriage,round,rig;
    Transform[] limbs;
    int seen=-1,view=-1,frames,lastFrame,errors,prevented,poses,observed,views;
    int peakHelpers,triangles,vertices,armTriangles,armSamples,renderers;
    Renderer stockTube,stockBase;
    bool tubeOff,baseOff,baseline,stockRestored;
    int stableDetail,detailMask,highDrawn,midDrawn,highOff,midOff,highTotal,midTotal;
    float effective;
    float since,parked,upper,lower,ground=-1,highest=-1;
    bool stop,stats,armStats,scaleOk=true;
    string reason="";
    bool External=>angle.Value>0&&angle.Value<=9&&VcsCannonLoad.Station&&!VcsCannonLoad.Active;

    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        instance=this;
        angle=Config.Bind("Probe","Angle",0,"1 to 6 inspect the carriage. 7 to 9 inspect the three detail levels. 0 returns to the player.");
        release=Config.Bind("Probe","Continue",0,"1 lets the input fixture finish the pickup stroke.");
        VcsCaptureFrame.Attach(gameObject);
        hooks=new Harmony("leo.vcs.solo");
        hooks.Patch(AccessTools.Method(typeof(VcsCannonCrew),"Available"),
            prefix:new HarmonyMethod(typeof(SoloInspection),nameof(OffDuty)));
        hooks.Patch(AccessTools.Method(typeof(VcsPeerTest),"Gesture"),
            prefix:new HarmonyMethod(typeof(SoloInspection),nameof(PauseInput)));
        hooks.Patch(AccessTools.Method(typeof(VcsCannonLoad),"Camera"),
            postfix:new HarmonyMethod(typeof(SoloInspection),nameof(Lens)));
        hooks.Patch(AccessTools.Method(typeof(VcsHud),"Draw"),
            prefix:new HarmonyMethod(typeof(SoloInspection),nameof(ShowHud)));
    }
    void OnDestroy(){instance=null;hooks?.UnpatchSelf();}
    static bool OffDuty(Squad __0,Member __1,ref bool __result)
    {
        var q=instance;
        if(!q||!__0||__0.Spec.Key!="CANNON120"||__1==null)return true;
        if(__1.Role==Role.Rifle)q.prevented++;
        __result=false;return false;
    }
    // Hold the probe's already-pressed input still. Never hold the game clock,
    // modify a transform, or supply a reload phase to the player code.
    static bool PauseInput()
    {
        var q=instance;if(!q)return true;
        q.stop=q.release.Value==0&&VcsCannonLoad.Step==2&&VcsCannonLoad.Dragging&&
            VcsCannonLoad.Progress>=.43f&&VcsCannonLoad.Progress<.84f;
        return !q.stop;
    }
    static bool ShowHud()=>!instance||!instance.External;
    static void Lens(Transform __0,Member __1,ref float __2)
    {
        var q=instance;
        if(!q||q.errors!=0||!q.External||__1==null||__1.Owner!=VcsLink.Local)return;
        try{q.SetLens(__0,__1,ref __2);}
        catch(Exception ex){q.Fault(ex);}
    }
    static bool Drawable(Renderer r)=>r&&r.enabled&&r.gameObject.activeInHierarchy&&!r.forceRenderingOff&&
        r.shadowCastingMode!=ShadowCastingMode.ShadowsOnly;
    void SetLens(Transform eye,Member member,ref float fov)
    {
        if(!carriage)carriage=member.Part.transform.Find("120mm field gun");
        if(!carriage)return;
        int n=angle.Value;
        bool full=n<=3;
        var axis=n switch{
            1=>new Vector3(-1,.35f,-.21f),
            2=>new Vector3(1,.32f,-.29f),
            3=>new Vector3(-.72f,.24f,1),
            4=>new Vector3(-.79f,.54f,-1),
            5=>new Vector3(.84f,.72f,-1),
            7 or 8 or 9=>new Vector3(-1,.26f,-.21f),
            _=>new Vector3(.12f,1.18f,-1)};
        var forward=-carriage.TransformDirection(axis.normalized);
        var orientation=Quaternion.LookRotation(forward,Vector3.up);
        var target=carriage.TransformPoint(n==4?new Vector3(-.17f,.78f,-.55f):
            n==5?new Vector3(.33f,.54f,-.65f):new Vector3(0,.69f,-.59f));
        float distance=n==4?1.44f:n==5?1.74f:2.08f;
        fov=full?34:42;
        if(full)
        {
            // Frame the bounds of every active physical mesh in the chosen
            // viewing direction. Preserve enough margin for both trail ends.
            var inverse=Quaternion.Inverse(orientation);
            Vector3 lo=Vector3.one*1000f,hi=-lo;
            foreach(var r in carriage.GetComponentsInChildren<Renderer>(false))
            {
                if(!Drawable(r))continue;
                var b=r.bounds;
                for(int k=0;k<8;k++)
                {
                    var p=inverse*(b.center-carriage.position+Vector3.Scale(b.extents,
                        new Vector3((k&1)==0?-1:1,(k&2)==0?-1:1,(k&4)==0?-1:1)));
                    lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
                }
            }
            if(hi.x<=lo.x)return;
            var span=(hi-lo)*.5f;
            float aspect=(float)Screen.width/Mathf.Max(1,Screen.height);
            distance=span.z+Mathf.Max(span.x/(aspect*.89f),span.y/.83f)/Mathf.Tan(fov*Mathf.Deg2Rad*.5f);
            target=carriage.position+orientation*((hi+lo)*.5f);
        }
        if(n>=7)
        {
            // Match the native 64-degree reference exactly after the camera settles.
            target=carriage.position+carriage.up*1.1f;
            fov=64f;distance=Distance(n);
        }
        eye.SetPositionAndRotation(target-forward*distance,orientation);
        lastFrame=Time.frameCount;
    }
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"view",view},{"angles",views},{"hold",stop},{"poses",poses},{"peakCrew",peakHelpers},{"blocked",prevented},
        {"upper",upper},{"forearm",lower},{"scales",scaleOk&&armSamples>0},{"armFrames",armSamples},
        {"triangles",triangles},{"vertices",vertices},{"armTriangles",armTriangles},{"meshes",renderers},
        {"materials",materials.Count},{"ground",ground},{"peakHeight",highest},{"lift",ground>=0?highest-ground:0},
        {"detail",StationDetail.Level},{"effective",effective},{"lodMask",detailMask},
        {"highTris",StationDetail.HighTriangles},{"midTris",StationDetail.MidTriangles},
        {"stockVisible",StationDetail.StockVisible},{"stockRestored",stockRestored},
        {"highDrawn",highDrawn},{"midDrawn",midDrawn},{"highOff",highOff},{"midOff",midOff},
        {"survey",stats&&armStats},{"errors",errors},{"reason",reason}
    };
    void Fault(Exception ex){errors++;reason=ex.GetBaseException().Message;Logger.LogError(ex);}
    void LateUpdate()
    {
        if(!instance||errors!=0)return;
        try
        {
            if(!VcsLink.Local)
            {
                if(!baseline&&DynamicMap.mapMaximized)
                {
                    var squad=Squad.Live.FirstOrDefault(s=>s&&s.Initialized&&s.Spec.Key=="CANNON120");
                    if(squad&&squad.Members[0].Part)
                    {
                        carriage=squad.Members[0].Part.transform.Find("120mm field gun");
                        if(carriage)
                        {
                            stockTube=carriage.Find("Elevating120mm barrel/120mm cannon")?.GetComponent<Renderer>();
                            stockBase=carriage.Find("Split trail carriage")?.GetComponent<Renderer>();
                            if(stockTube&&stockBase)
                            {tubeOff=stockTube.forceRenderingOff;baseOff=stockBase.forceRenderingOff;baseline=true;}
                        }
                    }
                }
                if(detailMask==7&&baseline&&!VcsCannonLoad.Station&&StationDetail.Level==-1&&stockTube&&stockBase)
                    stockRestored=stockTube.forceRenderingOff==tubeOff&&stockBase.forceRenderingOff==baseOff;
                return;
            }
            if(VcsCannonLoad.Station&&VcsLink.Index>=0)Observe(VcsLink.Local.Members[VcsLink.Index]);
        }
        catch(Exception ex){Fault(ex);}
    }
    static float Distance(int n)=>n==7?16f:n==8?60f:4.5f;
    bool CheckDetail(int n)
    {
        int level=n==7?1:n==8?2:0;
        var cam=VcsView.Camera;
        if(!cam||!baseline||!stockTube||!stockBase)return false;
        effective=Vector3.Distance(cam.transform.position,carriage.position+carriage.up*1.1f)*
            Mathf.Tan(cam.fieldOfView*.5f*Mathf.Deg2Rad)/Mathf.Tan(32f*Mathf.Deg2Rad);
        if(Mathf.Abs(effective-Distance(n))>Distance(n)*.12f||StationDetail.Level!=level)return false;
        highDrawn=midDrawn=highOff=midOff=highTotal=midTotal=0;
        foreach(var r in carriage.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(r.name.StartsWith("VCS / LOD1 / ",StringComparison.Ordinal))
            {midTotal++;if(r.forceRenderingOff)midOff++;if(Drawable(r))midDrawn++;}
            else if(r.name.StartsWith("VCS / 120 / ",StringComparison.Ordinal))
            {highTotal++;if(r.forceRenderingOff)highOff++;if(Drawable(r))highDrawn++;}
        }
        bool stock=level==2;
        bool actual=stock?Drawable(stockTube)&&Drawable(stockBase):stockTube.forceRenderingOff&&stockBase.forceRenderingOff;
        return actual&&StationDetail.StockVisible==stock&&StationDetail.HighTriangles>StationDetail.MidTriangles&&
            StationDetail.MidTriangles>0&&highTotal>0&&midTotal>0&&
            (level==0?highDrawn>0:highDrawn==0&&highOff==highTotal)&&
            (level==1?midDrawn>0:midDrawn==0&&midOff==midTotal);
    }
    void Observe(Member gunner)
    {
        if(!carriage)carriage=gunner.Part.transform.Find("120mm field gun");
        if(!carriage)return;
        peakHelpers=Mathf.Max(peakHelpers,VcsCannonLoad.Helpers);
        if(seen!=angle.Value){seen=angle.Value;view=-1;frames=stableDetail=0;since=Time.unscaledTime;}
        if(seen==0||External&&Time.frameCount-lastFrame<=1)
        {
            if(++frames>4&&Time.unscaledTime-since>.53f&&view!=seen)
            {
                if(seen>=7)
                {
                    // LateUpdate observes the flags left by the last main-camera
                    // render. Require two complete frames with a coherent result.
                    if(!CheckDetail(seen)){stableDetail=0;return;}
                    if(++stableDetail<2)return;
                    detailMask|=1<<(seen-7);
                    Logger.LogInfo($"Atlas LOD {StationDetail.Level} effective {effective:0.00} m, full {highDrawn}/{highTotal} off {highOff} tris {StationDetail.HighTriangles}, mid {midDrawn}/{midTotal} off {midOff} tris {StationDetail.MidTriangles}, native {StationDetail.StockVisible}");
                }
                view=seen;
                if(view!=0)
                {
                    if(seen<=6)views|=1<<(seen-1);
                    Logger.LogInfo($"Atlas view {seen} / eye {carriage.InverseTransformPoint(VcsView.Camera.transform.position)} / FOV {VcsView.Camera.fieldOfView:0.0}");
                    if(!stats)Inventory(carriage,false);
                }
            }
        }
        if(!VcsCannonLoad.Active)return;
        var arms=armField.GetValue(null) as Transform;
        if(arms&&arms.gameObject.activeInHierarchy)
        {
            if(rig!=arms)
            {
                rig=arms;
                limbs=rig.GetComponentsInChildren<Transform>(false)
                    .Where(t=>t.name=="VCS / loader forearm"||t.name=="VCS / loader upper arm").ToArray();
            }
            if(limbs.Length==4)
            {
                foreach(var limb in limbs)
                {
                    var l=limb.localScale;
                    float length=Mathf.Abs(l.z);
                    if(limb.name.EndsWith("forearm"))lower=Mathf.Max(lower,length);
                    else upper=Mathf.Max(upper,length);
                    if(!(length>0&&length<=1.02001f&&Mathf.Abs(l.x)<=1.02001f&&Mathf.Abs(l.y)<=1.02001f))
                    {
                        if(scaleOk)Logger.LogInfo($"Atlas arm out of range / {limb.name} / {l.z:0.0000} / step {VcsCannonLoad.Step}");
                        scaleOk=false;
                    }
                }
                armSamples++;
            }
        }
        if(!VcsCannonLoad.Focused)return;
        int step=VcsCannonLoad.Step;
        if(step<2||step>4)return;
        if(!round)round=carriage.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="VCS / 120 / Unitary round");
        if(!round||!round.gameObject.activeInHierarchy)return;
        var position=carriage.InverseTransformPoint(round.position);
        if(step==2&&!VcsCannonLoad.Dragging&&VcsCannonLoad.Progress<.05f)
        {
            if(ground<0)Logger.LogInfo($"Atlas pickup start / cartridge {position}");
            ground=position.y;
        }
        highest=Mathf.Max(highest,position.y);
        if(!VcsCannonLoad.Dragging||VcsCannonLoad.Progress<.36f||VcsCannonLoad.Progress>.84f)
        {parked=0;return;}
        if(observed!=step){observed=step;parked=0;}
        parked+=Mathf.Min(.05f,Time.unscaledDeltaTime);
        int bit=1<<(step-2);
        if(parked<.28f||(poses&bit)!=0)return;
        poses|=bit;
        Logger.LogInfo($"Atlas solo / step {step} / hand {VcsCannonLoad.Progress:0.000} / cartridge {position} / forearm {lower:0.0000} / upper {upper:0.0000}");
        if(!armStats&&rig)Inventory(rig,true);
    }
    static string Num(float n)=>n.ToString("0.####",CultureInfo.InvariantCulture);
    void Describe(Material m,Renderer r)
    {
        if(!m||!materials.Add(m.GetInstanceID()))return;
        var s=new StringBuilder($"Atlas material / {r.name} / {m.name} / shader {m.shader.name} / queue {m.renderQueue} / instancing {m.enableInstancing} / keywords {string.Join(",",m.shaderKeywords)}");
        foreach(var k in new[]{"_Metallic","_Glossiness","_GlossMapScale","_Smoothness","_SmoothnessTextureChannel",
            "_WorkflowMode","_SpecularHighlights","_EnvironmentReflections","_GlossyReflections","_OcclusionStrength",
            "_BumpScale","_Cutoff","_Surface","_Mode","_Cull"})
            if(m.HasProperty(k))s.Append(" "+k+"="+Num(m.GetFloat(k)));
        foreach(var k in new[]{"_Color","_BaseColor","_SpecColor","_EmissionColor"})
            if(m.HasProperty(k)){var c=m.GetColor(k);s.Append($" {k}=({Num(c.r)},{Num(c.g)},{Num(c.b)},{Num(c.a)})");}
        foreach(var k in new[]{"_MainTex","_BaseMap","_BumpMap","_MetallicGlossMap","_OcclusionMap","_SpecGlossMap"})
            if(m.HasProperty(k)){var t=m.GetTexture(k);s.Append(" "+k+"="+(t?$"{t.name} {t.width}x{t.height}":"none"));}
        Logger.LogInfo(s.ToString());
    }
    void Inventory(Transform root,bool arms)
    {
        int count=0,verts=0,tris=0;
        foreach(var r in root.GetComponentsInChildren<Renderer>(false))
        {
            if(!Drawable(r))continue;
            var mesh=r is SkinnedMeshRenderer skin?skin.sharedMesh:r.GetComponent<MeshFilter>()?.sharedMesh;
            if(!mesh)continue;
            var slots=r.sharedMaterials;
            int faces=0;
            for(int i=0;i<mesh.subMeshCount;i++)
                if(mesh.GetTopology(i)==MeshTopology.Triangles)faces+=(int)mesh.GetIndexCount(i)/3;
            count++;verts+=mesh.vertexCount;tris+=faces;
            Logger.LogInfo($"Atlas mesh / {r.name} / {mesh.name} / vertices {mesh.vertexCount} / triangles {faces} / submeshes {mesh.subMeshCount} / bounds {mesh.bounds.size} / visible {r.isVisible} / material slots {slots.Length} / MPB {r.HasPropertyBlock()}");
            foreach(var m in slots)Describe(m,r);
        }
        Logger.LogInfo($"Atlas inventory / {root.name} / active meshes {count} / vertices {verts} / triangles {tris}");
        if(arms){armTriangles=tris;armStats=tris>0;}
        else {renderers=count;triangles=tris;vertices=verts;stats=tris>0;}
    }
}
