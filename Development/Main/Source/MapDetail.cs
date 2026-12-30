using System.Collections.Generic;
using RoadPathfinding;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        // The theatre map is too coarse at squad range. Project mission roads,
        // taxiways and runway centrelines in global metres over that same map.
        // No physics scan, render camera or extra world-unit queries.
        readonly struct Strip
        {
            internal readonly Vector2 A,B;
            internal readonly float Width;
            internal readonly int Type;
            internal Strip(GlobalPosition a,GlobalPosition b,float width,int type)
            {
                A=new Vector2(a.x,a.z);B=new Vector2(b.x,b.z);
                Width=width;Type=type;
            }
        }
        static readonly List<Strip> nearRoads=new(128);
        static readonly HashSet<RoadNetwork> seenRoads=new();
        static Vector2 mapped;
        static float mappingTime,mappedWidth;
        static readonly Color Tarmac=new Color32(69,92,102,238),Lane=new Color32(179,197,196,205),
            Shoulder=new Color32(55,80,87,229),Ramp=new Color32(113,143,150,232);
        static void NearLines(Vector2 here,float span)
        {
            float reach=span*.92f;
            lineSpan=0;
            nearRoads.Clear();seenRoads.Clear();mapped=here;mappedWidth=span;mappingTime=Time.unscaledTime;
            bool Add(GlobalPosition a,GlobalPosition b,float width,int type)
            {
                if(nearRoads.Count>600)return false;
                if(Mathf.Min(a.x,b.x)-reach<=here.x&&Mathf.Max(a.x,b.x)+reach>=here.x&&
                   Mathf.Min(a.z,b.z)-reach<=here.y&&Mathf.Max(a.z,b.z)+reach>=here.y)
                    nearRoads.Add(new Strip(a,b,width,type));
                return true;
            }
            void Road(RoadNetwork network,int type)
            {
                if(network?.roads==null||!seenRoads.Add(network))return;
                foreach(var road in network.roads)
                {
                    if(road.points==null)continue;
                    for(int i=1;i<road.points.Count;i++)
                        if(!Add(road.points[i-1],road.points[i],type==2?7:4,type))return;
                }
            }
            var sites=MissionManager.CurrentMission?.airbases;
            if(sites!=null)foreach(var site in sites)
            {
                if(site==null||site.Airbase&&site.Airbase.AttachedAirbase)continue;
                if((new Vector2(site.Center.x,site.Center.z)-here).sqrMagnitude>16000000)continue;
                if(site.runways!=null)foreach(var rw in site.runways)
                    if(rw!=null)Add(rw.Start,rw.End,Mathf.Max(12,rw.Width),1);
                if(site.Airbase&&(site.runways==null||site.runways.Count==0)&&site.Airbase.runways!=null)
                    foreach(var rw in site.Airbase.runways)
                        if(rw!=null&&rw.Start&&rw.End)Add(rw.Start.position.ToGlobalPosition(),rw.End.position.ToGlobalPosition(),Mathf.Max(12,rw.GetWidth()),1);
                Road(site.roads,2);
                if(site.roads==null&&site.Airbase)Road(site.Airbase.GetTaxiNetwork(),2);
            }
            if(LevelInfo.i)Road(LevelInfo.i.roadNetwork,0);
            seenRoads.Clear();
        }
        static bool ClipAxis(float pos,float diff,float min,float max,ref float near,ref float far)
        {
            if(Mathf.Abs(diff)<.00001f)return pos>=min&&pos<=max;
            float a=(min-pos)/diff,b=(max-pos)/diff;
            near=Mathf.Max(near,Mathf.Min(a,b));far=Mathf.Min(far,Mathf.Max(a,b));
            return far>near;
        }
        static void MapGeometry(Rect map,Vector2 here,float span,float orientation)
        {
            if(mappedWidth!=span||Time.unscaledTime-mappingTime>12||Time.unscaledTime<mappingTime||
                (mapped-here).sqrMagnitude>span*span*.042f)NearLines(here,span);
            if(nearRoads.Count==0)return;
            if(ChartStrokes(map,here,span,orientation))
            {
                GUI.color=Color.white;
                GUI.DrawTexture(map,lineTile);
            }
            else DrawStreets(map,here,span,orientation,false);
        }

        // Roads and runway markings rarely move a screen pixel at infantry
        // speeds. Keep a single supersampled overlay. Targets, friendlies,
        // heading, range rings and route data are always drawn separately.
        static Material lineInk;
        static RenderTexture lineTile;
        static Vector2 lineCenter;
        static float lineSpan,lineHeading;
        static bool fallbackInk;
        static void DropRoads()
        {
            if(lineTile){lineTile.Release();Object.Destroy(lineTile);}
            if(lineInk)Object.Destroy(lineInk);
            lineTile=null;lineInk=null;lineSpan=0;fallbackInk=false;
        }

        static bool ChartStrokes(Rect map,Vector2 here,float span,float heading)
        {
            if(fallbackInk)return false;
            if(!lineInk)
            {
                var shader=Shader.Find("Hidden/Internal-Colored");
                if(!shader||!shader.isSupported){fallbackInk=true;return false;}
                lineInk=new Material(shader){hideFlags=HideFlags.DontSave,name="VCS / field linework"};
                lineInk.SetInt("_ZWrite",0);lineInk.SetInt("_ZTest",8);lineInk.SetInt("_Cull",0);
                lineInk.SetInt("_SrcBlend",1);lineInk.SetInt("_DstBlend",0);
            }
            int width=Mathf.CeilToInt(map.width*2),height=Mathf.CeilToInt(map.height*2);
            if(!lineTile||lineTile.width!=width||lineTile.height!=height||!lineTile.IsCreated())
            {
                if(lineTile){lineTile.Release();Object.Destroy(lineTile);}
                lineTile=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32)
                {
                    name="VCS / roads",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear,
                    useMipMap=true,autoGenerateMips=true,hideFlags=HideFlags.DontSave
                };
                if(!lineTile.Create()){fallbackInk=true;return false;}
                lineSpan=0;
            }
            float pixel=span/map.width;
            if(span==lineSpan&&Mathf.Abs(Mathf.DeltaAngle(lineHeading,heading))<.075f&&
                (here-lineCenter).sqrMagnitude<pixel*pixel*.04f)return true;
            var old=RenderTexture.active;
            GL.PushMatrix();
            try
            {
                RenderTexture.active=lineTile;
                GL.LoadPixelMatrix(map.x,map.xMax,map.yMax,map.y);
                GL.Clear(false,true,Color.clear);
                if(!lineInk.SetPass(0)){fallbackInk=true;return false;}
                GL.Begin(GL.QUADS);
                try{DrawStreets(map,here,span,heading,true);}
                finally{GL.End();}
                lineSpan=span;lineCenter=here;lineHeading=heading;
                return true;
            }
            finally{GL.PopMatrix();RenderTexture.active=old;}
        }

        static void Street(Vector2 a,Vector2 b,float width,Color ink,bool batch)
        {
            if(!batch){Segment(a.x,a.y,b.x,b.y,width,ink);return;}
            Vector2 d=b-a;
            float size=width*.5f/Mathf.Max(.001f,d.magnitude);
            float x=-d.y*size,y=d.x*size;
            GL.Color(ink);
            GL.Vertex3(a.x+x,a.y+y,0);GL.Vertex3(b.x+x,b.y+y,0);
            GL.Vertex3(b.x-x,b.y-y,0);GL.Vertex3(a.x-x,a.y-y,0);
        }

        static void DrawStreets(Rect map,Vector2 here,float span,float orientation,bool batch)
        {
            float k=map.width/span;
            float a0=orientation*Mathf.Deg2Rad,cos=k*Mathf.Cos(a0),sin=k*Mathf.Sin(a0);
            Vector2 ProjectRoad(Vector2 point)=>new Vector2(cos*point.x-sin*point.y,-cos*point.y-sin*point.x);
            foreach(var s in nearRoads)
            {
                var a=map.center+ProjectRoad(s.A-here);
                var diff=ProjectRoad(s.B-s.A);
                float t=0,u=1,line=Mathf.Clamp(s.Width*k,1.35f,29);
                float border=line*.5f;
                if(!ClipAxis(a.x,diff.x,map.x+border,map.xMax-border,ref t,ref u)||
                   !ClipAxis(a.y,diff.y,map.y+border,map.yMax-border,ref t,ref u))continue;
                Vector2 v=a+diff*t,b=a+diff*u;
                float length=(b-v).magnitude;
                if(length<.7f)continue;
                Street(v,b,line,s.Type==1?Tarmac:s.Type==2?Ramp:Shoulder,batch);
                if(s.Type==1&&length>12)
                {
                    var dir=(b-v)/length;
                    for(float n=2;n<length-6;n+=12)
                    {
                        var head=v+dir*n;var tail=head+dir*6;
                        Street(head,tail,1.25f,Lane,batch);
                    }
                }
                else if(s.Type==0&&length>3&&span<=2000)Street(v,b,.85f,Lane,batch);
            }
        }
    }
}
