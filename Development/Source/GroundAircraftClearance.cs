using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class GroundAircraftClearance
    {
        private const float CellSize=48f;
        private const float RefreshInterval=.4f;
        private static readonly Dictionary<Vector2Int,List<Aircraft>> parked=new Dictionary<Vector2Int,List<Aircraft>>();
        private static readonly Stack<List<Aircraft>> spareLists=new Stack<List<Aircraft>>();
        private static float nextRefresh;

        internal static bool Applies(Unit owner,Unit carrier)
        {
            return carrier==null&&owner!=null&&Catalog.Is(owner.definition)&&
                owner.TryGetComponent<Squad>(out var squad)&&squad.Mode==SquadMode.Ground;
        }

        internal static void Reset()
        {
            foreach(var bucket in parked.Values){bucket.Clear();spareLists.Push(bucket);}
            parked.Clear();
            nextRefresh=0;
        }

        private static int Cell(float coordinate)=>Mathf.FloorToInt(coordinate/CellSize);

        private static void Refresh()
        {
            if(Time.time<nextRefresh)return;
            Reset();
            nextRefresh=Time.time+RefreshInterval;
            foreach(var entry in UnitRegistry.persistentUnitLookup)
            {
                if(!entry.Key.TryGetUnit(out var unit)||!(unit is Aircraft aircraft)||!Parked(aircraft))continue;
                var position=aircraft.transform.position.ToGlobalPosition();
                float radius=aircraft.definition.length+4f;
                for(int z=Cell(position.z-radius);z<=Cell(position.z+radius);z++)
                for(int x=Cell(position.x-radius);x<=Cell(position.x+radius);x++)
                {
                    var key=new Vector2Int(x,z);
                    if(!parked.TryGetValue(key,out var list))
                        parked.Add(key,list=spareLists.Count==0?new List<Aircraft>():spareLists.Pop());
                    list.Add(aircraft);
                }
            }
        }

        private static bool Parked(Aircraft aircraft)
        {
            return aircraft!=null&&!aircraft.disabled&&aircraft.definition!=null&&
                aircraft.gameObject.activeInHierarchy&&aircraft.IsLanded()&&!ReconDroneAirframe.Is(aircraft);
        }

        internal static bool Blocks(Vector3 from,Vector3 to,float edgeClearance=.1f)
        {
            Refresh();
            if(parked.Count==0)return false;
            var a=from.ToGlobalPosition();
            var b=to.ToGlobalPosition();
            for(int z=Cell(Mathf.Min(a.z,b.z));z<=Cell(Mathf.Max(a.z,b.z));z++)
            for(int x=Cell(Mathf.Min(a.x,b.x));x<=Cell(Mathf.Max(a.x,b.x));x++)
            {
                if(!parked.TryGetValue(new Vector2Int(x,z),out var aircraft))continue;
                foreach(var plane in aircraft)
                    if(Parked(plane)&&CrossesHull(plane,from,to,edgeClearance))return true;
            }
            return false;
        }

        private static bool CrossesHull(Aircraft aircraft,Vector3 from,Vector3 to,float edgeClearance)
        {
            // Parked aircraft colliders can sit above the movement probe.
            // Reserve the central fuselage below them without blocking ground
            // below the whole wingspan or treating an open ramp as a walkway.
            var frame=aircraft.transform;
            var start=frame.InverseTransformPoint(from);
            var end=frame.InverseTransformPoint(to);
            float length=aircraft.definition.length;
            float halfWidth=Mathf.Clamp(length*.11f,1.1f,3.2f);
            float rear=-length*.46f,front=length*.46f;
            float floor=0;
            if(Transport.Supported(aircraft.definition))
            {
                var cabin=Cabin.For(aircraft);
                halfWidth=Mathf.Max(halfWidth,cabin.HalfWidth+.35f);
                rear=Mathf.Min(rear,cabin.Rear-.35f);
                front=Mathf.Max(front,cabin.Front+1.4f);
                floor=cabin.Floor;
            }
            halfWidth+=edgeClearance;
            rear-=edgeClearance;
            front+=edgeClearance;
            float bottom=floor-4f,top=floor+3f;
            if(start.y<bottom&&end.y<bottom||start.y>top&&end.y>top)return false;

            // A landing aircraft can settle over an existing squad. Allow a
            // soldier already inside to step toward the nearest edge only.
            if(start.y>=bottom&&start.y<=top&&start.x>-halfWidth&&start.x<halfWidth&&start.z>rear&&start.z<front)
            {
                var left=start.x+halfWidth;
                var right=halfWidth-start.x;
                var aft=start.z-rear;
                var nose=front-start.z;
                var nearest=Mathf.Min(Mathf.Min(left,right),Mathf.Min(aft,nose));
                const float tie=.02f;
                return !((left<=nearest+tie&&end.x<start.x)||
                    (right<=nearest+tie&&end.x>start.x)||
                    (aft<=nearest+tie&&end.z<start.z)||
                    (nose<=nearest+tie&&end.z>start.z));
            }

            float enter=0,exit=1;
            return Clip(start.x,end.x-start.x,-halfWidth,halfWidth,ref enter,ref exit)&&
                Clip(start.z,end.z-start.z,rear,front,ref enter,ref exit)&&
                Clip(start.y,end.y-start.y,bottom,top,ref enter,ref exit)&&exit>enter;
        }

        private static bool Clip(float position,float step,float min,float max,ref float enter,ref float exit)
        {
            if(Mathf.Abs(step)<.00001f)return position>min&&position<max;
            float a=(min-position)/step,b=(max-position)/step;
            enter=Mathf.Max(enter,Mathf.Min(a,b));
            exit=Mathf.Min(exit,Mathf.Max(a,b));
            return enter<=exit;
        }
    }
}
