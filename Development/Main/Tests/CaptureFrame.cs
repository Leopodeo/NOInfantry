using System;
using UnityEngine;

// Local inspection only. Hide the optional F3 graphs during the isolated
// run without touching any preferences, game HUD switches or addon controls.
internal sealed class VcsCaptureFrame : MonoBehaviour
{
    GameObject graphs;
    float next;
    internal static void Attach(GameObject owner)
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-agentic")>=0&&!Application.isBatchMode)
            owner.AddComponent<VcsCaptureFrame>();
    }
    void LateUpdate()
    {
        if(graphs||Time.unscaledTime<next)return;
        next=Time.unscaledTime+.5f;
        var ui=UnityEngine.Object.FindObjectOfType<DebugUI>();
        if(!ui)return;
        var graph=HarmonyLib.AccessTools.Field(typeof(DebugUI),"graphy")?.GetValue(ui) as GameObject;
        if(!graph||!graph.activeSelf)return;
        graphs=graph;
        graph.SetActive(false);
    }
    void OnDestroy(){if(graphs)graphs.SetActive(true);}
}
