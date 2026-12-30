using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        // Use the existing mission road cache, including runways and taxiways.
        // This is the north-up physical vehicle chart only. Draw into the
        // existing plot mesh without a second texture, camera or world query.
        internal static void CabRoadPlot(VehicleGlassInk plot,Rect map,Vector2 here,float span)
        {
            if(!plot||span<=0||span>20500)return;
            if(mappedWidth!=span||Time.unscaledTime-mappingTime>12||Time.unscaledTime<mappingTime||
                (mapped-here).sqrMagnitude>span*span*.042f)NearLines(here,span);
            float k=map.width/span;
            var center=map.center;
            var road=new Color32(149,176,132,174);
            var taxi=new Color32(173,196,154,191);
            var runway=new Color32(215,228,198,215);
            foreach(var s in nearRoads)
            {
                var a=center+new Vector2(s.A.x-here.x,here.y-s.A.y)*k;
                var d=new Vector2(s.B.x-s.A.x,s.A.y-s.B.y)*k;
                if(d.sqrMagnitude<1f)continue;
                float width=s.Type==1?Mathf.Clamp(s.Width*k,3,8):s.Type==2?1.8f:1.55f;
                float t=0,u=1,edge=width*.5f;
                if(!ClipAxis(a.x,d.x,map.x+edge,map.xMax-edge,ref t,ref u)||
                    !ClipAxis(a.y,d.y,map.y+edge,map.yMax-edge,ref t,ref u))continue;
                plot.Stroke(a+d*t,a+d*u,width,s.Type==1?runway:s.Type==2?taxi:road);
            }
        }
    }
}
