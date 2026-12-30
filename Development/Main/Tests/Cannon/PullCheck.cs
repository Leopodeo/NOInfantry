using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using Newtonsoft.Json;
using NOInfantry.Squads;
using UnityEngine;

// Standalone private test witness shared by the rendered 120 and 155 probes.
// This never sends a trigger or manipulates animation time. A normal runner
// screenshot request, scheduled at the live pull peak, includes its sidecar.
internal sealed class PullCheck
{
    internal int Count,PeakMask,MotionMask,ReturnMask,Images;
    internal float Peak,Turn,FramePull;
    internal bool Cleared=>Count>0&&VcsLanyard.Count==0&&!VcsLanyard.Rig;
    Transform grip;
    Quaternion start;
    bool haveStart;
    int requested;
    string file;

    internal void Observe(string station)
    {
        if(file!=null&&File.Exists(file+".png")&&File.Exists(file+".json"))
        {Images|=requested;file=null;}
        var n=VcsLanyard.Count;
        if(n==0)return;
        if(n<Count||n>Count+1||n>31)throw new InvalidOperationException("Unexpected lanyard count "+n);
        if(n>Count){Count=n;haveStart=false;}
        int bit=1<<(n-1);
        var t=VcsLanyard.Pull;
        if(!(t>=0&&t<=1))throw new InvalidOperationException("Pull outside 0..1");
        if(t<=.02f&&(PeakMask&bit)!=0)ReturnMask|=bit;
        if((ReturnMask&bit)!=0)return;
        var rig=VcsLanyard.Rig;
        if(!rig||!rig.gameObject.activeInHierarchy)return;
        if(!grip||!grip.IsChildOf(rig))grip=rig.GetComponentsInChildren<Transform>(false)
            .FirstOrDefault(p=>p.name.EndsWith("Braided pull handle",StringComparison.Ordinal));
        var cord=rig.GetComponent<MeshRenderer>();
        var handle=grip?grip.GetComponent<MeshRenderer>():null;
        if(!cord||!handle||!cord.enabled||!handle.enabled||cord.forceRenderingOff||handle.forceRenderingOff||
            !handle.gameObject.activeInHierarchy)return;
        if(!haveStart){start=grip.rotation;haveStart=true;}
        float turn=Quaternion.Angle(start,grip.rotation);
        Turn=Mathf.Max(Turn,turn);
        if(turn>5f&&t>.3f)MotionMask|=bit;
        Peak=Mathf.Max(Peak,t);
        if(t<.90f||(PeakMask&bit)!=0)return;
        PeakMask|=bit;FramePull=t;
        if(file!=null)throw new InvalidOperationException("Earlier lanyard photo unfinished");
        requested=bit;
        Capture(station+"-Pull-"+n);
    }

    void Capture(string name)
    {
        // Match NoAgenticFramework.Plugin's normal screenshot dispatch. Driving
        // it in LateUpdate avoids losing the 0.1 s crest to a control roundtrip.
        var host=Chainloader.PluginInfos["com.baanish.nuclearoption.agenticframework"].Instance;
        var type=host.GetType();
        var run=(string)AccessTools.Field(type,"runDir").GetValue(host);
        var trace=AccessTools.Field(type,"trace").GetValue(host);
        var sample=(Action<JsonTextWriter,Dictionary<string,string>>)AccessTools.Field(type,"writeSample").GetValue(host);
        Action<JsonTextWriter> read=w=>sample(w,null);
        var args=new Dictionary<string,string>{{"name",name},{"hide_chat","true"}};
        var shot=AccessTools.Method("NoAgenticFramework.Act:Screenshot");
        var result=(Dictionary<string,object>)shot.Invoke(null,new object[]{args,host,run,trace,read});
        if(!result.TryGetValue("accepted",out var ok)||!true.Equals(ok))
            throw new InvalidOperationException("Framework rejected lanyard capture");
        file=Path.Combine(run,"shots",name);
    }
}
