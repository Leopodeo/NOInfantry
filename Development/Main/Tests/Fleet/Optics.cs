using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using NOInfantry.Squads;

public sealed partial class VcsPeerTest
{
    void ProfileHull()
    {
        Transform root=hull.transform;
        string Pt(Vector3 p)=>root.InverseTransformPoint(p).ToString("F2");
        var c=hull.GetComponent<MeshCollider>();
        var deployments=Get(hull,"deployableParts") as Array;
        var ds=new List<string>();
        if(deployments!=null)foreach(var part in deployments)
        {
            if(part==null)continue;
            var turret=Get(part,"turret") as Turret;
            var tr=Get(part,"transform") as Transform;
            ds.Add((tr?tr.name:"-")+"="+(turret?turret.name:"-")+" stays"+Get(part,"staysDeployed"));
        }
        var mounts=(Array)Call("WeaponsOn",hull);
        Logger.LogInfo($"RIG {key} {mounts.Length} hull={(c&&c.sharedMesh?c.sharedMesh.bounds.ToString("F2"):"no mesh")} pivot={root.position.y:F2} parts={string.Join("|",ds)}");
        foreach(var m in mounts)
        {
            var muzzle=(Transform)Get(m,"Muzzle");
            var tu=(Turret)Get(m,"Turret");
            Logger.LogInfo($"RATES {key} {Get(m,"Label")} {tu.name} rate={Get(tu,"traverseRate")}/{Get(tu,"elevationRate")} bounds={Get(tu,"traverseRange")} {Get(tu,"minElevation")} {Get(tu,"maxElevation")} stowed={Get(tu,"stowed")} yaw={Get(tu,"traverseAngle")} pitch={Get(tu,"elevationAngle")} raw={tu.transform.localEulerAngles} muzzle={muzzle.forward}");
            var chain=new List<string>();
            for(var p=muzzle;p&&p!=root;p=p.parent)chain.Add(p.name+Pt(p.position));
            Logger.LogInfo($"RIGM {key} {Get(m,"Label")} {tu.name}{Pt(tu.transform.position)} {string.Join(" -> ",chain)}");
        }
        var seen=new HashSet<string>();
        foreach(var mesh in hull.GetComponentsInChildren<MeshRenderer>(true))
        {
            if(!mesh||!mesh.gameObject.activeInHierarchy||!mesh.TryGetComponent<MeshFilter>(out var filter)||!filter.sharedMesh)continue;
            var bounds=filter.sharedMesh.bounds;
            var b=new Bounds(root.InverseTransformPoint(mesh.transform.TransformPoint(bounds.center)),Vector3.zero);
            for(int i=0;i<8;i++)
            {
                var extent=Vector3.Scale(bounds.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));
                b.Encapsulate(root.InverseTransformPoint(mesh.transform.TransformPoint(bounds.center+extent)));
            }
            if(b.max.y<1.0f||b.size.sqrMagnitude<.36f||b.size.sqrMagnitude>900)continue;
            var text=mesh.name+" "+b.min.ToString("F2")+" "+b.max.ToString("F2");
            if(seen.Add(text))Logger.LogInfo($"RIGB {key} {text}");
        }
    }
}
