using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using RoadPathfinding;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One small, short-lived map of the no-spawn areas. Keep coordinates in
    // global space as the floating origin can move while a batch is planning.
    internal sealed class AirfieldFootprint
    {
        private struct Strip
        {
            internal Vector2 A, Axis;
            internal float Length, Width;
        }
        private readonly List<Strip> strips=new List<Strip>();
        private readonly List<RoadNetwork> taxi=new List<RoadNetwork>();
        private readonly RoadNetwork roads;
        private readonly Collider[] touching=new Collider[48];
        private readonly List<Unit> nearby=new List<Unit>(64);
        private readonly Dictionary<Collider,bool> soil=new Dictionary<Collider,bool>();
        private static int Mask=>PhysicsLayers.StaticsMask|PhysicsLayers.DefaultMask|PhysicsLayers.ShipsMask|PhysicsLayers.WaterMask;
        internal static Vector2 Flat(GlobalPosition p)=>new Vector2(p.x,p.z);
        internal static GlobalPosition Global(Vector2 p,float h)=>new GlobalPosition(p.x,h,p.y);
        internal static Vector3 Horizontal(Vector2 p)=>new Vector3(p.x,0f,p.y);

        private void Reserve(GlobalPosition a,GlobalPosition b,float clear)
        {
            Vector2 start=Flat(a), d=Flat(b)-start;
            strips.Add(new Strip{A=start,Axis=d.normalized,Length=d.magnitude,Width=clear});
        }
        private void Pad(Transform t,float radius)
        {
            if(!t)return;
            var point=t.position.ToGlobalPosition();
            Reserve(point,point,radius);
        }
        private void Taxi(RoadNetwork network)
        {
            if(network?.roads!=null&&network.roads.Count>0&&!taxi.Contains(network))taxi.Add(network);
        }
        internal AirfieldFootprint(Mission mission,RoadNetwork routes)
        {
            roads=routes;
            // Keep neighbouring bases clear as well, even if they are neutral.
            foreach(var site in mission.airbases)
            {
                if(site==null)continue;
                var b=site.Airbase;
                if(b!=null && b.AttachedAirbase)continue;
                Taxi(site.roads);
                if(site.runways!=null)foreach(var rw in site.runways)
                    if(rw!=null)Reserve(rw.Start,rw.End,Mathf.Max(22f,rw.Width*.5f+14f));
                if(site.VerticalLandingPoints!=null)foreach(var v in site.VerticalLandingPoints)Reserve(v,v,34);
                if(site.ServicePoints!=null)foreach(var v in site.ServicePoints)Reserve(v,v,25);
                if(!b)continue;
                Taxi(b.GetTaxiNetwork());
                if(b.runways!=null)foreach(var rw in b.runways)
                    if(rw!=null&&rw.Start&&rw.End)Reserve(rw.Start.position.ToGlobalPosition(),
                       rw.End.position.ToGlobalPosition(),Mathf.Max(22f,rw.GetWidth()*.5f+14f));
                if(b.verticalLandingPoints!=null)foreach(var v in b.verticalLandingPoints)if(v!=null)Pad(v.point,34);
                var services=F.Get<Transform[]>(b,"servicePoints");
                if(services!=null)foreach(var t in services)Pad(t,25);
            }
        }

        internal bool Restricted(GlobalPosition p,float extent)
        {
            if(RoadGeometry.Overlaps(roads,p,extent+13f))return true;
            Vector2 q=Flat(p);
            for(int i=0;i<strips.Count;i++)
            {
                var s=strips[i];var v=q-s.A;
                v-=s.Axis*Mathf.Clamp(Vector2.Dot(v,s.Axis),0f,s.Length);
                float r=s.Width+extent;
                if(v.sqrMagnitude<=r*r)return true;
            }
            for(int i=0;i<taxi.Count;i++)
                if(RoadGeometry.Overlaps(taxi[i],p,extent+21f))return true;
            return false;
        }

        private static bool Has(string s,string term)=>s.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0;

        private bool NaturalSurface(Collider shape)
        {
            if(soil.TryGetValue(shape,out var valid))return valid;
            valid=IsLandscape(shape);
            soil[shape]=valid;
            return valid;
        }

        // A ray hitting a flat warehouse roof isn't a terrain sample. Some
        // maps use mesh quadrants instead of Unity terrain. Require positive
        // evidence of ground, including on city maps with static mesh props.
        private static bool IsLandscape(Collider c)
        {
            if(c.attachedRigidbody || c.GetComponentInParent<Unit>())return false;
            if(c is TerrainCollider)return true;
            if(!(c is MeshCollider m)||m.convex||m.sharedMesh==null)return false;
            var size=m.bounds.size;
            if(size.x<120f||size.z<120f)return false;
            string name=c.name+" "+m.sharedMesh.name+" "+(c.sharedMaterial?c.sharedMaterial.name:"");
            if(Has(name,"runway")||Has(name,"taxi")||Has(name,"apron")||Has(name,"building")||
               Has(name,"bridge")||Has(name,"_road")||Has(name,"pavement")||Has(name,"tarmac")||
               Has(name,"urban")||Has(name,"_base")||Has(name,"water"))return false;
            return Has(name,"terrain")||Has(name,"grass")||Has(name,"fields")||Has(name,"landscape")||
                Has(name,"soil")||Has(name,"ground")||Has(name,"desert");
        }
        private static bool Surface(GlobalPosition sample,out RaycastHit hit)
        {
            // Search from above the entire site, including towers and trees.
            Vector3 from=sample.ToLocalPosition();
            from.y=Mathf.Max(from.y+500,Datum.LocalSeaY+3000);
            return Physics.Raycast(from,Vector3.down,out hit,from.y-Datum.LocalSeaY+1f,Mask,
               QueryTriggerInteraction.Ignore)&&hit.point.y>Datum.LocalSeaY+.85f;
        }
        internal static float Extent(int size)
        {
            float sq=0;
            for(int i=0;i<size;i++)sq=Mathf.Max(sq,Catalog.Formation(i,size).sqrMagnitude);
            return Mathf.Sqrt(sq)+2.4f;
        }
        internal bool Fit(GlobalPosition candidate,Quaternion facing,int members,float extent,out GlobalPosition root)
        {
            root=default;
            if(Restricted(candidate,extent)||!Surface(candidate,out var hit)||hit.normal.y<.963f||
               !NaturalSurface(hit.collider))return false;
            Vector3 center=hit.point;
            // Block the whole formation, including space for initial settling.
            // Any other geometry in this volume (even an empty vehicle,
            // foliage, wreck or an unowned scenery building) vetoes the site.
            int n=Physics.OverlapSphereNonAlloc(center+Vector3.up*1.1f,extent,touching,Mask,QueryTriggerInteraction.Ignore);
            if(n>=touching.Length)return false;
            for(int i=0;i<n;i++)
                if(touching[i]!=hit.collider)return false;
            for(int i=0;i<members;i++)
            {
                Vector3 shift=facing*Catalog.Formation(i,members);
                if(!Physics.Raycast(center+shift+Vector3.up*4f,Vector3.down,out var h,8f,Mask,QueryTriggerInteraction.Ignore)||
                    h.collider!=hit.collider||h.normal.y<.957f||h.point.y<Datum.LocalSeaY+.8f||
                    Mathf.Abs(h.point.y-center.y)>1.1f||Mathf.Abs(Vector3.Dot(hit.normal,h.point-center))>.43f)
                    return false;
            }
            // A parked aircraft or disabled ground unit can be outside
            // physics LOD even with a perfectly valid grid entry. Explicitly
            // reserve the footprint of its hull independent of active meshes.
            nearby.Clear();
            BattlefieldGrid.GetUnitsInRangeNonAlloc(center.ToGlobalPosition(),extent+65f,nearby);
            foreach(var other in nearby)
            {
                if(!other||other is Missile||!(other is GroundVehicle||other is Aircraft||other is Building||other is Scenery))continue;
                var diff=other.transform.position-center;
                float hull=Mathf.Clamp(other.maxRadius,2f,60f);
                if(other.definition is VehicleDefinition body)
                    hull=Mathf.Max(hull,.5f*Mathf.Max(body.length,body.width));
                if(Mathf.Abs(diff.y)>hull+4f)continue;
                float radius=extent+hull+2;
                if(diff.x*diff.x+diff.z*diff.z<=radius*radius)return false;
            }
            // Don't stack on a squad whose physical colliders are culled at
            // this distance. Embarked squads are covered by vehicle geometry.
            foreach(var other in Squad.Live)
            {
                if(!other||!other.Vehicle||other.Vehicle.disabled||other.Mode!=SquadMode.Ground)continue;
                if((other.transform.position-center).sqrMagnitude<(extent+13f)*(extent+13f))return false;
            }
            root=center.ToGlobalPosition();
            return true;
        }

        // Compare views of the actual road surface and a short fan to the sides.
        // A wall, bank or another vehicle can spoil a good-looking map location.
        internal float View(GlobalPosition p, Vector2 focus,Vector2 bearing,float reach)
        {
            Vector3 eye=p.ToLocalPosition()+Vector3.up*1.42f;
            float score=0;
            for(int j=0;j<5;j++)
            {
                float offset=j==3?.34f:j==4?-.34f:0;
                var ray=bearing+new Vector2(-bearing.y,bearing.x)*offset;
                var spot=Global(focus+ray*reach*(j==0?.19f:j==1?.53f:j==2?1f:.47f),p.y);
                if(!Surface(spot,out var hit))continue;
                Vector3 aim=hit.point+Vector3.up*1.05f;
                if(!Physics.Linecast(eye,aim,Mask,QueryTriggerInteraction.Ignore))
                    score+=j<3?1.4f:1;
            }
            return score;
        }
    }
}
