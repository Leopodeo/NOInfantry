using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Both HUD insets are north/heading-up views of the faction picture.
    // They never depend on which marks survived the forward camera's draw
    // or which filter is active on a separate fire-control page.
    internal static class FieldInset
    {
        internal readonly struct Projection
        {
            internal readonly Rect Bounds;
            readonly Vector2 origin,center;
            readonly float cos,sin;
            internal Projection(Rect map,Vector2 origin,float span,float heading)
            {
                Bounds=map;this.origin=origin;center=map.center;
                float scale=map.width/span,radians=heading*Mathf.Deg2Rad;
                cos=scale*Mathf.Cos(radians);sin=scale*Mathf.Sin(radians);
            }
            internal Vector2 Pixel(GlobalPosition known)
            {
                float east=known.x-origin.x,south=origin.y-known.z;
                return center+new Vector2(east*cos+south*sin,south*cos-east*sin);
            }
        }

        internal readonly struct Mark
        {
            internal readonly Unit Unit;
            internal readonly Vector2 Pixel;
            internal readonly uint Id;
            internal readonly bool Friendly,Missile,Air,Urgent,Selected,LastKnown;
            internal Mark(in VcsDatalink.Contact c,Vector2 pixel,bool selected)
            {
                Unit=c.Unit;Pixel=pixel;Id=c.Unit.persistentID.Id;
                Friendly=c.Friendly;Missile=c.Missile;Air=c.Air;Urgent=c.Urgent;
                Selected=selected;LastKnown=c.LastKnown;
            }
        }

        // Draw remembered fixes first, followed by live returns, then weapons
        // and alerts. Only optically identical returns in the same tiny cell
        // coalesce. A building or stale fix can never suppress a live missile.
        internal const int Weapons=3;
        internal static readonly List<Mark>[] Layers={
            new(32),new(96),new(64),new(16),new(24),new(8)
        };
        static readonly HashSet<int> cells=new();
        internal static int Gather(Unit own,Vector3 eye,in Projection map,bool vehicle,Unit selected=null)
        {
            foreach(var layer in Layers)layer.Clear();
            cells.Clear();
            int plotted=0;
            foreach(var c in VcsDatalink.MonitorContacts(own,eye))
            {
                // In particular, do not read c.Unit.transform on an old fix.
                var at=map.Pixel(c.Known);
                if(!map.Bounds.Contains(at))continue;
                plotted++;
                bool chosen=vehicle&&!c.Friendly&&!c.LastKnown&&
                    (selected==c.Unit||VcsVehicle.InsetSelected(own,c.Unit));
                int band=c.LastKnown?0:c.Urgent||chosen?5:c.Missile?c.Friendly?3:4:c.Friendly?1:2;
                if(!c.Missile&&!chosen)
                {
                    int kind=(c.Friendly?1:0)|(c.Air?2:0)|(c.LastKnown?4:0);
                    int cell=(int)((at.x-map.Bounds.x)/2)|((int)((at.y-map.Bounds.y)/2)<<12)|(kind<<24);
                    if(!cells.Add(cell))continue;
                }
                Layers[band].Add(new Mark(c,at,chosen));
            }
            return plotted;
        }

        // A symbol that straddles the frame is cropped at the frame, never
        // moved to a false position or dropped several pixels early.
        internal static void Icon(Rect map,Vector2 at,Texture image,float size,bool stale)
        {
            float half=size*.5f;
            var rect=new Rect(at.x-half,at.y-half,size,size);
            if(stale)GUI.color=new Color(1,1,1,.62f);
            if(rect.xMin>=map.xMin&&rect.yMin>=map.yMin&&rect.xMax<=map.xMax&&rect.yMax<=map.yMax)
                GUI.DrawTexture(rect,image);
            else
            {
                var clip=Rect.MinMaxRect(Mathf.Max(rect.xMin,map.xMin),Mathf.Max(rect.yMin,map.yMin),
                    Mathf.Min(rect.xMax,map.xMax),Mathf.Min(rect.yMax,map.yMax));
                GUI.DrawTextureWithTexCoords(clip,image,new Rect((clip.x-rect.x)/size,
                    (rect.yMax-clip.yMax)/size,clip.width/size,clip.height/size));
            }
            if(stale)GUI.color=Color.white;
        }

        static Texture2D ping;
        static Texture2D PingGlyph()
        {
            if(ping)return ping;
            const int n=36;
            var data=new Color32[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float r=(Mathf.Abs(x-17.5f)+Mathf.Abs(y-17.5f))/3;
                if(r<2.1f||r>5.85f)continue;
                data[x+y*n]=r>=3.1f&&r<=4.85f?new Color32(255,201,82,255):new Color32(4,7,9,250);
            }
            ping=new Texture2D(n,n,TextureFormat.RGBA32,true){name="BattleSpace / passenger mark",
                hideFlags=HideFlags.DontSave,filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};
            ping.SetPixels32(data);ping.Apply(true,true);return ping;
        }
        internal static void Pings(in Projection map)
        {
            int n=VcsTransport.PingCount;
            if(n<=0)return;
            var color=GUI.color;GUI.color=Color.white;
            for(int i=0;i<n;i++)
            {
                var at=map.Pixel(VcsTransport.PingPoint(i));
                if(map.Bounds.Contains(at))Icon(map.Bounds,at,PingGlyph(),13,false);
            }
            GUI.color=color;
        }
        internal static void Clear()
        {
            foreach(var layer in Layers)layer.Clear();
            cells.Clear();
            if(ping)Object.Destroy(ping);
            ping=null;
        }
    }
}
