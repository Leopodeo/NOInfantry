using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One white mask atlas for both the IMGUI charts and the physical displays.
    // Unity cannot use a different mainTexture for each quad in a Canvas mesh.
    internal static class MapSymbols
    {
        const int Pitch=56,Across=16,Edge=Pitch*Across,Size=Pitch-4;
        static readonly Dictionary<int,int> slots=new();
        static Texture2D sheet;
        static int epoch,frame=-1,issued,pending;
        static bool dirty;
        static readonly Vector2 solid=new(4f/Edge,4f/Edge);
        internal static Vector2 Solid=>solid;
        internal static Texture Sheet=>sheet?sheet:Texture2D.whiteTexture;
        internal static int Count=>slots.Count;
        internal static void Clear()
        {
            epoch++;pending=issued=0;slots.Clear();dirty=false;
            if(sheet)Object.Destroy(sheet);
            sheet=null;
        }
        static void Prepare()
        {
            if(!sheet)
            {
                sheet=new Texture2D(Edge,Edge,TextureFormat.RGBA32,false,true)
                    {name="BattleSpace / map symbols",hideFlags=HideFlags.DontSave,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                var data=sheet.GetPixelData<Color32>(0);
                for(int i=0;i<data.Length;i++)data[i]=default;
                for(int j=0;j<8;j++)for(int i=0;i<8;i++)data[j*Edge+i]=new Color32(255,255,255,255);
                dirty=true;
            }
            if(dirty){sheet.Apply(false,false);dirty=false;}
        }
        static void Store(int k,int slot,Unity.Collections.NativeArray<Color32> data)
        {
            if(!sheet||data.Length!=Size*Size)return;
            int x=slot%Across*Pitch+2,y=slot/Across*Pitch+2;
            var dest=sheet.GetPixelData<Color32>(0);
            int min=255,max=0;
            foreach(var p in data){min=Mathf.Min(min,p.a);max=Mathf.Max(max,p.a);}
            // Some aircraft use a cutout alpha, others an opaque intensity mask.
            // Retain small internal openings when the texture is downscaled.
            int ink=0;
            for(int j=0;j<Size;j++)for(int i=0;i<Size;i++)
            {
                var p=data[j*Size+i];
                byte a=min<max-32?p.a:(byte)(Mathf.Max((int)p.r,Mathf.Max((int)p.g,p.b))*p.a/255);
                dest[(y+j)*Edge+x+i]=new Color32(255,255,255,a);
                ink+=a;
            }
            if(ink<Size*Size||ink>Size*Size*248)return;
            slots[k]=slot;dirty=true;
        }
        static void Request(Sprite icon,int k)
        {
            var tex=icon.texture;
            if(!tex||issued>=3||pending>=6||slots.Count>=Across*Across-1)return;
            int slot=slots.Count+1;
            slots[k]=0;issued++;
            var uv=UnityEngine.Sprites.DataUtility.GetOuterUV(icon);
            float w=uv.z-uv.x,h=uv.w-uv.y;
            if(Mathf.Abs(w*h)<1e-10f)return;
            // Do not sample neighbouring packed sprites.
            var target=RenderTexture.GetTemporary(Size,Size,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
            var prior=RenderTexture.active;
            int version=epoch;
            bool queued=false;
            try
            {
                Graphics.Blit(tex,target,new Vector2(w,h),new Vector2(uv.x,uv.y));
                if(SystemInfo.supportsAsyncGPUReadback)
                {
                    AsyncGPUReadback.Request(target,0,TextureFormat.RGBA32,r=>{
                        try
                        {
                            if(version!=epoch)return;
                            pending--;
                            if(!r.hasError)Store(k,slot,r.GetData<Color32>());
                        }
                        finally{RenderTexture.ReleaseTemporary(target);}
                    });
                    pending++;queued=true;
                }
                else
                {
                    var copy=new Texture2D(Size,Size,TextureFormat.RGBA32,false,true);
                    try
                    {
                        RenderTexture.active=target;
                        copy.ReadPixels(new Rect(0,0,Size,Size),0,0,false);
                        Store(k,slot,copy.GetPixelData<Color32>(0));
                    }
                    finally{Object.Destroy(copy);}
                }
            }
            finally{RenderTexture.active=prior;if(!queued)RenderTexture.ReleaseTemporary(target);}
        }
        internal static float Heading(Unit u,bool stale,float bearing)
        {
            if(!u||!u.definition||stale||!u.definition.mapOrient&&!(u is Aircraft))return 0;
            return Mathf.DeltaAngle(bearing,u.transform.eulerAngles.y);
        }
        internal static bool Lookup(Unit u,bool friendly,out Rect region,bool hud=false)
        {
            region=default;
            if(!u||!u.definition||GameManager.IsHeadless)return false;
            var d=u.definition;
            var sym=friendly?d.friendlyIcon:d.hostileIcon;
            var sprite=hud&&sym?sym:d.mapIcon?d.mapIcon:sym;
            if(!sprite)return false;
            if(frame!=Time.frameCount){issued=0;frame=Time.frameCount;}
            Prepare();
            int key=sprite.GetInstanceID();
            if(!slots.TryGetValue(key,out var slot)){Request(sprite,key);return false;}
            if(slot==0)return false;
            region=new Rect((slot%Across*Pitch+2f)/Edge,(slot/Across*Pitch+2f)/Edge,Size/(float)Edge,Size/(float)Edge);
            return true;
        }
        internal static bool Draw(Unit u,bool friendly,bool stale,Vector2 p,Rect bounds,float size,float bearing,Color tint,bool hud=false)
        {
            if(!Lookup(u,friendly,out var uv,hud))return false;
            var matrix=GUI.matrix;var old=GUI.color;
            bool clip=p.x-bounds.xMin<size||bounds.xMax-p.x<size||p.y-bounds.yMin<size||bounds.yMax-p.y<size;
            if(clip){GUI.BeginGroup(bounds);p-=bounds.position;}
            float angle=hud?0:Heading(u,stale,bearing);
            if(Mathf.Abs(angle)>.01f)VcsHud.Rotate(angle,p);
            if(stale)tint.a*=.62f;
            GUI.color=tint;
            GUI.DrawTextureWithTexCoords(new Rect(p.x-size*.5f,p.y-size*.5f,size,size),sheet,uv);
            GUI.matrix=matrix;GUI.color=old;
            if(clip)GUI.EndGroup();
            return true;
        }
    }
}
