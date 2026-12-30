using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static Color GlassLine=>VcsInterface.P.Rule;
        static Color PanelType=>VcsInterface.P.Dim;
        static Color TacticalGreen=>VcsInterface.P.Key;
        static Color GlassShade=>VcsInterface.P.Row;
        static Color GlassBody=>VcsInterface.P.Ink;
        static readonly Color RadioBlue=new Color32(101,202,251,255),GlassBlack=new Color32(2,8,14,244),
            GridLine=new Color32(196,206,194,41);
        static Texture2D cone,needle;
        static void DestroyDisplay()
        {
            DropTerrain();DropRoads();DropMeters();
            if(plotRing)Object.Destroy(plotRing);plotRing=null;
            for(int i=0;i<plotMarks.Length;i++)
            {
                if(plotMarks[i])Object.Destroy(plotMarks[i]);
                plotMarks[i]=null;
            }
            plotBins.Clear();
            if(cone)Object.Destroy(cone);if(needle)Object.Destroy(needle);
            cone=needle=null;nearRoads.Clear();seenRoads.Clear();mappedWidth=0;
        }
        static void DrawPlate(float x,float y,float width,float height,bool right=false)
            =>VcsInterface.Underlay(new Rect(x,y,width,height),right);
        static void BuildHeadingCone()
        {
            const int n=144;
            var arc=new Color32[n*n];
            var head=new Color32[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float dx=(x+.5f)*2/n-1f,dy=(y+.5f)*2/n-1f;
                float r=Mathf.Sqrt(dx*dx+dy*dy);
                if(dy>0&&r<1&&Mathf.Abs(dx)<dy*.86f)
                    arc[x+y*n]=new Color32(118,232,224,(byte)((1-r)*(Mathf.Abs(dx)>dy*.82f?205:102)));
                float edge=Mathf.Max(Mathf.Abs(dx)-(.85f-dy)*.39f,Mathf.Abs(dx)*.50f-dy-.45f);
                head[x+y*n]=edge<-.06f?new Color32(246,255,255,255):edge<.09f?new Color32(2,12,17,253):default;
            }
            Texture2D Make(Color32[] data)
            {
                var t=new Texture2D(n,n,TextureFormat.RGBA32,true){name="VCS / heading",wrapMode=TextureWrapMode.Clamp};
                t.SetPixels32(data);t.Apply(true,true);return t;
            }
            cone=Make(arc);needle=Make(head);
        }
        static bool Plot=>VcsSettings.MapInset&&!VcsKit.Zoomed&&VcsLink.Local&&
            VcsLink.Local.Mode==SquadMode.Ground&&!VcsTactical.Open&&!VcsPad.Wheel;
        static float RadioTop=>h-(Plot?MapHeight+74:72)-(VcsInterface.Section?44:0);
        // Plot-space coordinates are east / south. Rotate every mark by
        // the same angle as the terrain, leaving captions horizontally level.
        internal static Vector2 MapPoint(Vector2 delta,float heading)
        {
            if(heading==0)return delta;
            float a=heading*Mathf.Deg2Rad,c=Mathf.Cos(a),s=Mathf.Sin(a);
            return new Vector2(c*delta.x+s*delta.y,c*delta.y-s*delta.x);
        }

        // A rotated IMGUI group also rotates its clip. Draw the source quad
        // into a small bounded surface and composite the result with a fixed
        // orientation. No camera, CPU readback or per-frame allocation.
        static RenderTexture terrainTile;
        static Texture tileSource;
        static Vector2 tileLocation;
        static float tileAngle,tileSpan;
        static bool tileForVehicle;
        static void DropTerrain()
        {
            if(terrainTile){terrainTile.Release();Object.Destroy(terrainTile);}
            terrainTile=null;tileSource=null;
        }
        internal static void DrawLocalTerrain(Rect map,Vector2 center,float span,float heading)
        {
            if(!(map.width>0&&map.height>0&&span>0))return;
            if(heading==0){Terrain(map,center,span);return;}
            Box(map.x,map.y,map.width,map.height,ScreenBase);
            if(Event.current.type!=EventType.Repaint)return;
            float size=map.size.magnitude+2f;
            var bounds=new Rect(-size*.5f,-size*.5f,size,size);
            if(!ProjectMap(bounds,center,size*span/map.width,out var texture,out var clip,out var uv))return;
            int width=Mathf.Clamp(Mathf.CeilToInt(map.width*1.35f),96,512);
            int height=Mathf.Clamp(Mathf.CeilToInt(map.height*1.35f),64,512);
            if(!terrainTile||terrainTile.width!=width||terrainTile.height!=height||!terrainTile.IsCreated())
            {
                DropTerrain();
                terrainTile=new RenderTexture(width,height,0,RenderTextureFormat.ARGB32)
                    {name="VCS / heading terrain",wrapMode=TextureWrapMode.Clamp,
                        filterMode=FilterMode.Bilinear,hideFlags=HideFlags.DontSave};
                if(!terrainTile.Create()){DropTerrain();return;}
            }
            float metresPerPixel=span/width;
            if(tileForVehicle!=VcsVehicle.DrawingField||tileSource!=texture||tileSpan!=span||Mathf.Abs(Mathf.DeltaAngle(tileAngle,heading))>.08f||
                (tileLocation-center).sqrMagnitude>metresPerPixel*metresPerPixel*.0625f)
            {
                var old=RenderTexture.active;
                GL.PushMatrix();
                try
                {
                    RenderTexture.active=terrainTile;
                    GL.Clear(false,true,ScreenBase);
                    GL.LoadPixelMatrix(-map.width*.5f,map.width*.5f,map.height*.5f,-map.height*.5f);
                    GL.MultMatrix(Matrix4x4.Rotate(Quaternion.Euler(0,0,-heading)));
                    Graphics.DrawTexture(clip,texture,uv,0,0,0,0);
                    tileAngle=heading;tileSource=texture;tileSpan=span;tileLocation=center;
                    tileForVehicle=VcsVehicle.DrawingField;
                }
                finally{GL.PopMatrix();RenderTexture.active=old;}
            }
            GUI.color=TerrainTint;
            GUI.DrawTexture(map,terrainTile);
        }
        // Bake borders and silhouettes together. This avoids changing the
        // whole IMGUI transform twice per hostile and drawing each wing,
        // stem and shadow as its own quad.
        static readonly Texture2D[] plotMarks=new Texture2D[6];
        static readonly System.Collections.Generic.Dictionary<int,int> plotBins=new(128);
        static Texture2D MapMark(int kind)
        {
            if(plotMarks[kind])return plotMarks[kind];
            const int n=36;
            Color32 fill=kind==5?(Color)new Color32(255,73,43,255):kind==4?Amber:kind%2==0?RadioBlue:Danger;
            Color32 edge=GlassBlack;
            var data=new Color32[n*n];
            for(int iy=0;iy<n;iy++)for(int ix=0;ix<n;ix++)
            {
                float x=Mathf.Abs((ix+.5f)*12/n-6),y=(iy+.5f)*12/n-6;
                float h=Mathf.Abs(y);
                float d=kind switch
                {
                    0=>Mathf.Max(x,h)-2.5f,
                    1=>(x+h-3.85f)*.7071f,
                    2 or 3=>Mathf.Min(Mathf.Max(x-5,h-1),Mathf.Min(Mathf.Max(x-1,h-4.7f),
                        Mathf.Max(x-2.85f,Mathf.Abs(y+3.75f)-.74f))),
                    _=>Mathf.Abs(Mathf.Sqrt(x*x+y*y)-3.4f)-(kind==5?1.55f:1f)
                };
                if(d<=1)data[ix+iy*n]=d<=0?fill:edge;
                if(kind==5&&x*x+y*y<1)data[ix+iy*n]=new Color32(255,229,210,255);
            }
            var t=new Texture2D(n,n,TextureFormat.RGBA32,true){name="VCS / field symbol",
                filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave};
            t.SetPixels32(data);t.Apply(true,true);plotMarks[kind]=t;return t;
        }
        static Texture2D plotRing;
        static void ReferenceRings(Vector2 mid,float radius)
        {
            if(!plotRing)
            {
                const int size=256;
                var pixels=SymmetricPixels.Bake(size,(x,y)=>
                {
                    float dx=x-127.5f,dy=y-127.5f;
                    float dist=Mathf.Abs(Mathf.Sqrt(dx*dx+dy*dy)-125f);
                    return new Color32(143,216,221,(byte)(98*Mathf.Clamp01(1.7f-dist)));
                });
                plotRing=new Texture2D(size,size,TextureFormat.RGBA32,true){
                    name="VCS / plot range",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
                plotRing.SetPixels32(pixels);plotRing.Apply(true,true);
            }
            GUI.color=Color.white;
            for(int i=1;i<=2;i++)
            {
                float half=radius*1.024f/i;
                GUI.DrawTexture(new Rect(mid.x-half,mid.y-half,half*2,half*2),plotRing);
            }
        }
        static void PlotMap(Squad team,float x,float y,float width,float height)
        {
            if(!needle)BuildHeadingCone();
            var feet=VcsLink.Feet;
            var wp=feet.ToGlobalPosition();
            var coord=new Vector2(wp.x,wp.z);
            float span=VcsSettings.MapSpan,k=width/span;
            var map=new Rect(x,y,width,height);
            Vector2 mid=map.center;
            Box(x-1,y-1,width+2,height+2,GlassLine);
            float orientation=VcsSettings.HeadingUp?Vcs.Yaw:0f;
            DrawLocalTerrain(map,coord,span,orientation);
            var background=VcsInterface.P.Ink;background.a=93;
            Box(x,y,width,height,background);
            if(VcsInterface.Section)VcsInterface.Corners(map,GlassLine,5);
            MapGeometry(map,coord,span,orientation);
            float step=span>=5000?1000:span>=2000?500:span>=980?250:span>=420?100:50;
            var gridOrigin=VcsSettings.HeadingUp?Vector2.zero:new Vector2(wp.x,wp.z);
            for(float q=mid.x-Mathf.Repeat(gridOrigin.x,step)*k;q<map.xMax;q+=step*k)
            {
                Box(q,y,1,height,GridLine);Box(q,y,1,4,Soft);
            }
            for(float q=mid.x-Mathf.Repeat(gridOrigin.x,step)*k-step*k;q>map.x;q-=step*k)
            {
                Box(q,y,1,height,GridLine);Box(q,y,1,4,Soft);
            }
            float z=mid.y+Mathf.Repeat(gridOrigin.y,step)*k;
            while(z>map.y)z-=step*k;
            for(z+=step*k;z<map.yMax;z+=step*k){Box(x,z,width,1,GridLine);Box(x,z,4,1,Soft);}
            var old=GUI.matrix;
            VcsHud.Rotate(Vcs.Yaw-orientation,mid);
            GUI.color=Color.white;
            float radCone=Mathf.Min(62,height*.45f);
            GUI.DrawTexture(new Rect(mid.x-radCone,mid.y-radCone,radCone*2,radCone*2),cone);
            GUI.matrix=old;
            bool Inside(Vector2 a)=>Mathf.Abs(a.x-mid.x)<width*.5f-7&&Mathf.Abs(a.y-mid.y)<height*.5f-7;
            bool OnTop(Vector2 a)=>(a-mid).sqrMagnitude<53;
            if(VcsInterface.Section)ReferenceRings(mid,Mathf.Min(height*.45f,step*k));
            int plotted=0;
            plotBins.Clear();
            float rad=orientation*Mathf.Deg2Rad,cos=k*Mathf.Cos(rad),sin=k*Mathf.Sin(rad);
            foreach(var r in VcsDatalink.Reports)
            {
                var v=mid+new Vector2(r.Delta.x*cos+r.Delta.y*sin,r.Delta.y*cos-r.Delta.x*sin);
                if(!Inside(v)||r.Ally&&OnTop(v))continue;
                plotted++;
                int key=((int)(v.y*.25f)<<16)|(int)(v.x*.25f);
                int type=r.Threat?5:r.Missile?4:(r.Air?2:0)+(r.Ally?0:1);
                int rank=r.Ally?0:r.Threat?4:r.Missile?3:r.Air?2:1;
                // Keep the correct LINK count even when several reports
                // collapse onto one symbol at the widest map setting.
                if(plotBins.TryGetValue(key,out var last)&&rank<=last)continue;
                plotBins[key]=rank;
                GUI.DrawTexture(new Rect(v.x-6,v.y-6,12,12),MapMark(type));
            }
            for(int i=0;i<team.Members.Length;i++)
            {
                var m=team.Members[i];
                if(i==VcsLink.Index||!m.Part||m.Part.hitPoints<=0||m.Model.Dead)continue;
                Vector3 delta=m.Part.transform.position-feet;
                var at=mid+MapPoint(new Vector2(delta.x,-delta.z),orientation)*k;
                if(!Inside(at))continue;
                if(VcsMedical.Down(m))
                {Box(at.x-4,at.y-1,8,2,Amber);Box(at.x-1,at.y-4,2,8,Amber);}
                else if(!OnTop(at))
                {Box(at.x-3,at.y-3,6,6,GlassBlack);Box(at.x-2,at.y-2,4,4,TacticalGreen);}
            }
            void Point(GlobalPosition destination,Color c,bool line)
            {
                var delta=MapPoint(new Vector2(destination.x-coord.x,coord.y-destination.z),orientation)*k;
                float limit=Mathf.Max(1,Mathf.Max(Mathf.Abs(delta.x)/(width*.5f-9),Mathf.Abs(delta.y)/(height*.5f-9)));
                delta/=limit;float d=delta.magnitude;
                if(d<9)return;
                if(line)for(float t=11;t<d-6;t+=8)
                {
                    Vector2 at=mid+delta*(t/d);Box(at.x-1,at.y-1,2.4f,2.4f,c);
                }
                var pos=mid+delta;
                VcsHud.Rotate(45,pos);
                Box(pos.x-5,pos.y-5,10,10,GlassBlack);
                Box(pos.x-4,pos.y-4,8,8,c);Box(pos.x-2,pos.y-2,4,4,GlassBlack);
                GUI.matrix=old;
            }
            var route=VcsOrders.DisplayRoute(team);
            if(route.Length>0)Point(route[0],TacticalGreen,true);
            else if(team.Server&&team.HasDestination)Point(team.Destination,TacticalGreen,true);
            if(VcsTools.Marked)Point(VcsTools.Mark,Amber,false);
            VcsHud.Rotate(Vcs.Yaw-orientation,mid);
            GUI.color=Color.white;GUI.DrawTexture(new Rect(mid.x-10,mid.y-10,20,20),needle);
            GUI.matrix=old;
            string range=span>=1000?(span/1000).ToString("0.#")+" km":span.ToString("0")+" m";
            Caption(x+6,y+11,54,range,Bright,11);
            Caption(x+width-49,y+11,42,VcsSettings.HeadingUp?"HDG":"N ↑",Bright,11,TextAnchor.MiddleRight);
            if(!VcsInterface.Section)return;
            float bar=step*k;
            Box(x+8,y+height-8,bar,1,Bright);
            Box(x+8,y+height-11,1,4,Bright);Box(x+7+bar,y+height-11,1,4,Bright);
            Caption(x+7,y+height-18,bar+4,step==1000?"1 km":step+" m",Bright,10,TextAnchor.MiddleCenter);
            Caption(x+width-68,y+height-12,62,"LINK   "+plotted.ToString("00"),Mint,11,TextAnchor.MiddleRight);
        }
    }
}
