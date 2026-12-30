using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using NuclearOption.Networking;
using RoadPathfinding;
using UnityEngine;
using static NOInfantry.Squads.AirfieldFootprint;

namespace NOInfantry.Squads
{
    // One finite pass, owned by the mission host. No permanent AI controller,
    // fabricated capture strength, post-capture reinforcements or client spawns.
    internal static class AirfieldGuards
    {
        private struct Gate
        {
            internal Vector2 Point, Out;
            internal float Alignment;
        }
        internal struct Post
        {
            internal string Base, Kind, Key;
            internal uint Id;
            internal GlobalPosition Position;
            internal float View;
        }
        private sealed class Plan
        {
            internal readonly SavedAirbase Saved;
            internal readonly Airbase Base;
            internal readonly FactionHQ Owner;
            internal readonly Building Tower;
            internal readonly Vector2 Center;
            internal readonly float Radius;
            internal readonly int Want;
            internal readonly List<Gate> Gates=new List<Gate>();
            internal readonly List<Vector2> Occupied=new List<Vector2>();
            internal int Slot, Count;
            internal bool Valid=>Base&&Owner&&!Saved.Disabled&&!Base.disabled&&
                Base.CurrentHQ==Owner&&Saved.Airbase==Base&&!Base.AttachedAirbase;
            internal Plan(SavedAirbase s)
            {
                Saved=s;Base=s.Airbase;Owner=Base.CurrentHQ;
                Center=Flat(s.Center);Radius=s.CaptureRange;
                Tower=F.Get<Building>(Base,"tower")??F.Get<Building>(Base,"MapTower");
                int intended=Radius<190f?1:Mathf.Clamp(2+Mathf.FloorToInt((Radius-380f)/490f),2,16);
                Want=Mathf.Clamp(Mathf.RoundToInt(intended*Plugin.BaseGuardDensity.Value),1,Plugin.BaseGuardLimit.Value);
            }

            // Solve segment/circle intersections in map coordinates. A road
            // merely tangent to the perimeter is not an approach to the base.
            internal void Survey(RoadNetwork network)
            {
                if(network?.roads==null)return;
                float r=.91f*Radius;
                float gap=Mathf.Clamp(Radius*.22f,65f,460f);
                foreach(var road in network.roads)
                {
                    if(road?.points==null||road.points.Count<2)continue;
                    Vector2 prev=Flat(road.points[0])-Center;
                    bool inside=prev.sqrMagnitude<=r*r;
                    for(int i=1;i<road.points.Count;i++)
                    {
                        Vector2 next=Flat(road.points[i])-Center;
                        bool now=next.sqrMagnitude<=r*r;
                        if(inside!=now)Cross(inside?prev:next,inside?next:prev,r,gap);
                        else if(!inside)
                        {
                            // Very sparse custom road graphs can span the whole
                            // capture circle without a vertex on the inside.
                            var d=next-prev;
                            if(d.sqrMagnitude>4f)
                            {
                                float t=-Vector2.Dot(prev,d)/d.sqrMagnitude;
                                if(t>0&&t<1)
                                {
                                    var nearest=prev+d*t;
                                    if(nearest.sqrMagnitude<r*r){Cross(nearest,next,r,gap);Cross(nearest,prev,r,gap);}
                                }
                            }
                        }
                        prev=next;inside=now;
                    }
                }
                Gates.Sort((a,b)=>b.Alignment.CompareTo(a.Alignment));
            }
            private void Cross(Vector2 inside, Vector2 outside,float r,float gap)
            {
                Vector2 d=(outside-inside).normalized;
                float b=Vector2.Dot(inside,d);
                Vector2 cross=inside+d*(Mathf.Sqrt(Mathf.Max(0,b*b+r*r-inside.sqrMagnitude))-b);
                float alignment=Vector2.Dot(cross,d)/r;
                if(alignment<.37f)return;
                var g=new Gate{Point=Center+cross,Out=d,Alignment=alignment};
                for(int i=0;i<Gates.Count;i++)
                {
                    if((Gates[i].Point-g.Point).sqrMagnitude>gap*gap)continue;
                    if(alignment>Gates[i].Alignment)Gates[i]=g;
                    return;
                }
                if(Gates.Count<48)Gates.Add(g);
            }
            internal float Separation(Vector2 p)
            {
                float closest=Radius;
                for(int i=0;i<Occupied.Count;i++)closest=Mathf.Min(closest,Vector2.Distance(Occupied[i],p));
                if(closest<Mathf.Clamp(.18f*Radius,22f,275f))return -1;
                return closest/Radius;
            }
        }

        private sealed class Search
        {
            internal readonly Plan Site;
            internal readonly bool Outer;
            internal readonly string Key;
            private readonly float extent;
            private readonly int team;
            private readonly int members;
            private int index;
            private float best=-1f;
            private GlobalPosition at;
            private Quaternion rotation;
            private string kind;
            private float quality;
            internal Search(Plan p)
            {
                Site=p;
                // Give each field both a perimeter and a capture-area guard
                // before filling additional approaches. No AA/mortar spam.
                Outer=p.Want>1 && p.Slot%2==0;
                Key=!Outer?"RIFLE_SQUAD":p.Slot%4==0?"STANDARD_SQUAD":"MG_TEAM";
                team=Array.FindIndex(Catalog.Specs,s=>s.Key==Key);
                members=Catalog.Specs[team].Members.Length;
                extent=Extent(members);
            }
            private void Consider(Vector2 pos,Vector2 aim,Vector2 bearing,float bonus,string type)
            {
                float distance=Vector2.Distance(pos,Site.Center);
                if(distance+extent>Site.Radius*.993f|| (Outer ? distance<Site.Radius*.69f : distance>Site.Radius*.70f))return;
                float separation=Site.Separation(pos);
                if(separation<0)return;
                var candidate=Global(pos,Site.Saved.Center.y);
                var facing=Quaternion.LookRotation(Horizontal(bearing));
                if(!footprint.Fit(candidate,facing,members,extent,out var ground))return;
                var view=footprint.View(ground,aim,bearing,Mathf.Clamp(Site.Radius*.32f,48f,390f));
                if(view<1f)return;
                float score=bonus+view+separation*2.7f;
                if(score<=best)return;
                at=ground;rotation=facing;best=score;kind=type;quality=view;
            }
            private int Crossings=>Outer?Mathf.Min(Site.Gates.Count,12)*8:0;
            internal bool Step()
            {
                int k=index++;
                int roads=Crossings;
                if(k<roads)
                {
                    var g=Site.Gates[k%Mathf.Min(Site.Gates.Count,12)];
                    int pass=k/Mathf.Min(Site.Gates.Count,12);
                    float dx=(pass<2?extent+19f:pass<4?extent+33f:pass<6?extent+25f:extent+53f)*(pass%2==0?-1:1);
                    float along=pass<4?0f:pass<6?-Mathf.Min(72,.07f*Site.Radius):Mathf.Min(33,.04f*Site.Radius);
                    Vector2 p=g.Point+new Vector2(g.Out.y,-g.Out.x)*dx+g.Out*along;
                    Consider(p,g.Point,g.Out,8f+g.Alignment+(pass<4?.45f:0),"roadside");
                    return false;
                }
                if(roads>0&&best>0)return true;
                // If roads are absent or completely obstructed, look for a
                // safe, spaced perimeter sector. The centre ring favors views
                // across the airfield and its service areas.
                k-=roads;
                float angle=(k+Site.Slot*7)*2.39996323f;
                var radial=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                float proportion=Outer?.77f+.038f*(k%5):.235f+.058f*(k%8);
                var pos=Site.Center+radial*(Site.Radius*proportion);
                var bearing=Outer?radial:-radial;
                float weight=0f;
                if(!Outer&&Site.Tower)
                {
                    var hub=Flat(Site.Tower.transform.position.ToGlobalPosition());
                    var toward=hub-pos;
                    if(toward.sqrMagnitude>100f&&toward.magnitude<Site.Radius*.7f)
                    {
                        bearing=toward.normalized;
                        weight=Mathf.Max(0,1.8f-toward.magnitude/Mathf.Min(Site.Radius*.42f,380));
                    }
                }
                Consider(pos,pos,bearing,weight,Outer?"perimeter":"inside");
                return k>=55;
            }
            internal bool Place()
            {
                if(best<0||!Site.Valid||!footprint.Fit(at,rotation,members,extent,out var final))return false;
                var guard=Spawner.i.SpawnVehicle(Catalog.Definitions[team].unitPrefab,final,rotation,Vector3.zero,
                    Site.Owner,"Airfield guard "+Site.Saved.UniqueName+" "+(Site.Slot+1),1f,false,null);
                if(!guard)return false;
                var s=guard.GetComponent<Squad>();
                if(!s){Spawner.i.ServerObjectManager.Destroy(guard.gameObject);return false;}
                s.Initialize();
                NavigationPolicy.Hold(s,false);
                Site.Occupied.Add(Flat(final));
                Site.Count++;
                Posts.Add(new Post{Base=Site.Saved.UniqueName,Kind=kind,Key=Key,Id=guard.persistentID.Id,Position=final,View=quality});
                if(kind=="roadside")Roadside++;
                if(kind=="inside")Inner++;
                return true;
            }
        }

        internal static readonly List<Post> Posts=new List<Post>();
        private static readonly List<Plan> sites=new List<Plan>();
        private static AirfieldFootprint footprint;
        private static Mission current;
        private static int session;
        private static Search search;
        private static float after;
        private static int cursor, surveyed;
        internal static int Skipped, Roadside, Inner;
        internal static bool Complete {get; private set;}
        private static void Clear()
        {
            session=0;current=null;search=null;footprint=null;sites.Clear();Posts.Clear();
            cursor=surveyed=Skipped=Roadside=Inner=0;Complete=false;after=0;
        }
        private static void Done()
        {
            Complete=true;search=null;footprint=null;
            Plugin.Log.LogInfo("Airbase guards "+Posts.Count+" squads at "+sites.FindAll(p=>p.Count>0).Count+
                "/"+sites.Count+" sites, "+Roadside+" roadside, "+Inner+" inside, "+Skipped+" skipped.");
            sites.Clear();
        }
        private static void Prepare()
        {
            if(current.airbases==null||!Plugin.BaseGuardEnabled.Value){Complete=true;return;}
            footprint=new AirfieldFootprint(current,LevelInfo.i.roadNetwork);
            var unique=new HashSet<Airbase>();
            foreach(var s in current.airbases)
            {
                var b=s?.Airbase;
                if(b==null||!b.CurrentHQ||!b.CurrentHQ.faction||s.Disabled||b.disabled||b.AttachedAirbase||
                   (!s.Capturable&&!Plugin.BaseGuardNonCapturable.Value)||!unique.Add(b)||
                   !(s.CaptureRange>=85f)||float.IsInfinity(s.CaptureRange))continue;
                sites.Add(new Plan(s));
            }
            if(sites.Count==0)Done();
        }
        internal static void Tick()
        {
            // Leave no stale references across mission loads, including a
            // restart that retains the same saved-mission object.
            if(current!=null&&(current!=MissionManager.CurrentMission||
               !MissionManager.IsRunning||!Spawner.i||session!=Spawner.i.GetInstanceID()))Clear();
            // Pause through a short network/load transition. A joining
            // peer must never start a second pass in a running mission.
            if(!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
               !NetworkManagerNuclearOption.i||!NetworkManagerNuclearOption.i.Server.Active)return;
            if(Complete||!Catalog.Ready||!Spawner.i||!LevelInfo.i)return;
            if(current==null)
            {
                current=MissionManager.CurrentMission;
                session=Spawner.i.GetInstanceID();
                after=Time.time+1.35f;
                return;
            }
            if(Time.time<after)return;
            try
            {
                if(footprint==null){Prepare();return;}
                if(surveyed<sites.Count){sites[surveyed++].Survey(LevelInfo.i.roadNetwork);return;}
                if(Posts.Count>=Plugin.BaseGuardTotal.Value){Done();return;}
                for(int i=0;search==null&&i<sites.Count;i++)
                {
                    var site=sites[cursor];
                    cursor=(cursor+1)%sites.Count;
                    if(site.Slot<site.Want&&site.Valid)search=new Search(site);
                }
                if(search==null){Done();return;}
                var check=search;
                long begin=System.Diagnostics.Stopwatch.GetTimestamp();
                for(int n=0;n<16;n++)
                {
                    if(!check.Site.Valid||check.Step())
                    {
                        if(!check.Place())Skipped++;
                        check.Site.Slot++;
                        search=null;return;
                    }
                    if((System.Diagnostics.Stopwatch.GetTimestamp()-begin)*1000L>=System.Diagnostics.Stopwatch.Frequency)break;
                }
            }
            catch(Exception e)
            {
                // A malformed custom site must not flood the log or retry a spawn.
                if(search!=null){Skipped++;search.Site.Slot++;search=null;}
                else Done();
                Plugin.Log.LogWarning("Airfield planning skipped an invalid site. "+e);
            }
        }
    }
}
