using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Global metres, east/north. A displaced view stays fixed on terrain
        // through hull movement, floating-origin shifts and changes of view.
        static bool mapPinned,mapPressed,mapDragging;
        static Vector2 chartOrigin,pressPoint,grabWorld;
        static Vector2 HullXZ
        {
            get
            {
                var world=mine.Unit.transform.position.ToGlobalPosition();
                return new Vector2(world.x,world.z);
            }
        }
        static Vector2 MapOrigin=>mapPinned?chartOrigin:HullXZ;
        static Vector2 FlipNorth(Vector2 p)=>new Vector2(p.x,-p.y);
        static Vector2 PixelOffset(Rect map,Vector2 pixel,float angle)=>
            FlipNorth(VcsHud.MapPoint(pixel-map.center,-angle))*(span/map.width);
        static Vector2 MapOffset(Vector2 pixel)=>PixelOffset(chart,pixel,0)+(mapPinned?chartOrigin-HullXZ:Vector2.zero);
        // Snapshot once per contact pass. Keep this on the stack so panning,
        // floating-origin changes and the next view never use a stale transform.
        readonly struct ChartProjection
        {
            readonly Vector3 hull;
            readonly Vector2 center,shift;
            readonly float scale,cos,sin;
            internal ChartProjection(Rect map,float angle)
            {
                hull=mine.Unit.transform.position;
                shift=mapPinned?HullXZ-chartOrigin:Vector2.zero;
                center=map.center;
                scale=map.width/span;
                float radians=angle*Mathf.Deg2Rad;
                cos=angle==0?1:Mathf.Cos(radians);
                sin=angle==0?0:Mathf.Sin(radians);
            }
            internal Vector2 Pixel(Vector3 point)
            {
                var d=point-hull;
                var p=FlipNorth(new Vector2(d.x,d.z)+shift);
                return center+new Vector2(cos*p.x+sin*p.y,cos*p.y-sin*p.x)*scale;
            }
        }
        static Vector2 MapPixel(Rect map,Vector3 position,float angle)=>
            new ChartProjection(map,angle).Pixel(position);
        static void PinMap(Vector2 world)
        {
            var settings=LevelInfo.i!=null?LevelInfo.i.LoadedMapSettings:null;
            Vector2 size=settings!=null?settings.MapSize:new Vector2(81920,81920);
            if(size.x>0&&size.y>0)
                world=Vector2.Max(-size*.5f,Vector2.Min(size*.5f,world));
            chartOrigin=world;mapPinned=true;nextPaint=0;
        }
        static void CancelPan()=>mapPressed=mapDragging=false;
        static void FollowHull()
        {
            CancelPan();mapPinned=false;nextPaint=0;
        }
        static Rect HomeKey(Rect map,bool outside)=>outside?
            new Rect(map.center.x-27,map.y+1,54,20):new Rect(map.xMax-84,map.y+7,77,25);
        static void DrawHome(Rect map,bool outside)
        {
            if(!mapPinned||outside&&!overlayPointer)return;
            var key=HomeKey(map,outside);
            Tile(key.x,key.y,key.width,key.height,deckInk);
            CenterAt(key.center.x,key.center.y,key.width,"HOME",deckOrange,12);
        }
        // Capture only a press that started on the map. A drag remains a
        // drag even after crossing the bezel or returning to its start point.
        static bool MapInput(Rect map,Vector2 at,bool outside,bool down,bool held,float wheel)
        {
            if(Down(KeyCode.Home))
            {FollowHull();CabCue();return true;}
            bool over=map.Contains(at);
            float angle=outside?ChartBearing:0;
            if(mapPressed)
            {
                if((at-pressPoint).sqrMagnitude>=16f)mapDragging=true;
                if(mapDragging)
                {
                    var edge=Vector2.Max(map.min,Vector2.Min(map.max,at));
                    PinMap(grabWorld-PixelOffset(map,edge,angle));
                }
                if(!held)
                {
                    bool pick=!mapDragging&&over;
                    CancelPan();
                    if(pick)MapPick(at,map,outside);
                }
                return true;
            }
            if(!over)return false;
            if(Mathf.Abs(wheel)>.01f)
            {
                var point=MapOrigin+PixelOffset(map,at,angle);
                float before=span;
                StepScale(wheel>0?-1:1);
                if(before!=span&&(mapPinned||wheel>0&&(at-map.center).sqrMagnitude>16))
                    PinMap(point-PixelOffset(map,at,angle));
                if(!outside)CabCue();
                return true;
            }
            if(!down)return false;
            if(mapPinned&&HomeKey(map,outside).Contains(at))
            {FollowHull();CabCue();return true;}
            if(!held){MapPick(at,map,outside);return true;}
            mapPressed=true;pressPoint=at;
            grabWorld=MapOrigin+PixelOffset(map,at,angle);
            return true;
        }
        static void MapPick(Vector2 at,Rect map,bool outside)
        {
            if(outside)FieldClick(at,map);
            else ChartClick(at);
        }
        // Keep the ownship symbol inside the chart. The hull stays at its
        // true position for all measurements, including when off the display.
        static bool RingVisible(Rect map,Vector2 at,float radius)
        {
            float half=map.width*.708f;
            return Mathf.Abs((at-map.center).magnitude-radius)<=half;
        }
        static void FieldRing(Rect map,Vector2 at,float radius,Color tint)
        {
            if(radius<6||!RingVisible(map,at,radius))return;
            int steps=Mathf.Clamp(Mathf.CeilToInt(radius*.55f),32,360);
            for(int i=0;i<steps;i+=2)
            {
                var a=at+CompassAxis(i*360f/steps)*radius;
                var b=at+CompassAxis((i+1)*360f/steps)*radius;
                if(map.Contains(a)&&map.Contains(b))BeamLine(a,b,1.25f,tint);
            }
        }
        static float ChartLength(Rect r,Vector2 start,Vector2 dir,float length)
        {
            if(Mathf.Abs(dir.x)>.0001f)length=Mathf.Min(length,((dir.x>0?r.xMax-3:r.x+3)-start.x)/dir.x);
            if(Mathf.Abs(dir.y)>.0001f)length=Mathf.Min(length,((dir.y>0?r.yMax-3:r.y+3)-start.y)/dir.y);
            return Mathf.Max(0,length);
        }
        static bool HullOnMap(Rect r,Vector2 at,bool outside)
        {
            var d=at-r.center;
            if(Mathf.Abs(d.x)<=r.width*.5f-9&&Mathf.Abs(d.y)<=r.height*.5f-9)return true;
            var dir=d.normalized;
            var pos=r.center+dir*(ChartLength(r,r.center,dir,2*r.width)-5);
            var side=new Vector2(-dir.y,dir.x)*4;
            for(int sign=-1;sign<=1;sign+=2)
            {
                var tail=pos-dir*7+side*sign;
                if(outside)BeamLine(tail,pos,2,deckGreen);
                else ink.Stroke(tail,pos,2,deckGreen);
            }
            return false;
        }
    }
}
