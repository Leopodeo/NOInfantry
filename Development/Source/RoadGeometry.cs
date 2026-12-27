using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using RoadPathfinding;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Spatial acceleration only. All segments still come from the native road graph.
    internal sealed class RoadGeometry
    {
        private struct Segment{internal GlobalPosition A,B;}
        private readonly List<Segment> segments=new List<Segment>();
        private readonly Dictionary<long,List<int>> cells=new Dictionary<long,List<int>>();
        private const float CellSize=128;
        private static readonly ConditionalWeakTable<RoadNetwork,RoadGeometry> cache=new ConditionalWeakTable<RoadNetwork,RoadGeometry>();
        private static long Key(int x,int z){return ((long)x<<32)|(uint)z;}
        private RoadGeometry(RoadNetwork network)
        {
            foreach(var road in network.roads)for(int i=1;i<road.points.Count;i++)
            {
                var a=road.points[i-1];var b=road.points[i];int index=segments.Count;segments.Add(new Segment{A=a,B=b});
                int minX=Mathf.FloorToInt(Mathf.Min(a.x,b.x)/CellSize),maxX=Mathf.FloorToInt(Mathf.Max(a.x,b.x)/CellSize),minZ=Mathf.FloorToInt(Mathf.Min(a.z,b.z)/CellSize),maxZ=Mathf.FloorToInt(Mathf.Max(a.z,b.z)/CellSize);
                for(int x=minX;x<=maxX;x++)for(int z=minZ;z<=maxZ;z++)
                {List<int> list;long key=Key(x,z);if(!cells.TryGetValue(key,out list))cells[key]=list=new List<int>();list.Add(index);}
            }
        }
        private void Check(int index,GlobalPosition point,ref GlobalPosition nearest,ref float best)
        {
            var s=segments[index];float dx=s.B.x-s.A.x,dz=s.B.z-s.A.z,length=dx*dx+dz*dz;if(length<.0001f)return;
            float t=Mathf.Clamp01(((point.x-s.A.x)*dx+(point.z-s.A.z)*dz)/length);
            var p=new GlobalPosition(s.A.x+dx*t,s.A.y+(s.B.y-s.A.y)*t,s.A.z+dz*t);float x=point.x-p.x,z=point.z-p.z,distance=x*x+z*z;
            if(distance<best){best=distance;nearest=p;}
        }
        private bool Find(GlobalPosition point,out GlobalPosition nearest)
        {
            nearest=point;float best=float.MaxValue;int cx=Mathf.FloorToInt(point.x/CellSize),cz=Mathf.FloorToInt(point.z/CellSize);
            for(int radius=0;radius<=8;radius++)
            {
                for(int x=cx-radius;x<=cx+radius;x++)for(int z=cz-radius;z<=cz+radius;z++)
                {
                    if(radius>0&&Math.Abs(x-cx)!=radius&&Math.Abs(z-cz)!=radius)continue;
                    List<int> list;if(cells.TryGetValue(Key(x,z),out list))foreach(int index in list)Check(index,point,ref nearest,ref best);
                }
                float edge=Mathf.Min(Mathf.Min(point.x-(cx-radius)*CellSize,(cx+radius+1)*CellSize-point.x),Mathf.Min(point.z-(cz-radius)*CellSize,(cz+radius+1)*CellSize-point.z));
                if(best<=edge*edge)return true;
            }
            // Rare off-road queries retain exact nearest-segment behavior.
            for(int i=0;i<segments.Count;i++)Check(i,point,ref nearest,ref best);
            return best<float.MaxValue;
        }
        // Bounded queries for the airfield planner. A clear field must not
        // trigger a full map search for a road that may be kilometres away.
        internal static bool Overlaps(RoadNetwork network,GlobalPosition point,float clearance)
        {
            if(network==null||network.roads==null||network.roads.Count==0)return false;
            var map=cache.GetValue(network,n=>new RoadGeometry(n));
            float best=clearance*clearance;
            var nearest=point;
            for(int x=Mathf.FloorToInt((point.x-clearance)/CellSize);x<=Mathf.FloorToInt((point.x+clearance)/CellSize);x++)
                for(int z=Mathf.FloorToInt((point.z-clearance)/CellSize);z<=Mathf.FloorToInt((point.z+clearance)/CellSize);z++)
                    if(map.cells.TryGetValue(Key(x,z),out var list))
                        foreach(int index in list)
                        {
                            map.Check(index,point,ref nearest,ref best);
                            if(best<clearance*clearance)return true;
                        }
            return false;
        }
        internal static bool Nearest(RoadNetwork network,GlobalPosition point,out GlobalPosition nearest)
        {return cache.GetValue(network,n=>new RoadGeometry(n)).Find(point,out nearest);}
        internal static void Invalidate(RoadNetwork network){cache.Remove(network);}
    }
    [HarmonyPatch(typeof(RoadNetwork),"RegenerateNetwork")]
    internal static class InfantryRoadGraphRefresh
    {private static void Postfix(RoadNetwork __instance){RoadGeometry.Invalidate(__instance);}}
}
