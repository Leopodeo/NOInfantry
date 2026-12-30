using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
namespace NOInfantry.Squads
{
    // Presentation only. Identity comes from the owning unit, not the local player.
    internal enum InfantryFactionLook { Unknown, BDF, PALA }
    internal sealed class CrewFactionRefresh : MonoBehaviour {internal Transform Root; private float next;private void Update(){if(!Root||Time.unscaledTime<next)return;next=Time.unscaledTime+1f;var look=FactionUniform.For(Root.GetComponentInParent<Unit>()??Root.GetComponentInParent<MountedUnit>()?.attachedUnit);foreach(Transform child in transform)FactionUniform.Apply(child.gameObject,look,true);}}
    internal sealed class FactionUniform : MonoBehaviour
    {
        private static readonly Dictionary<(Material,InfantryFactionLook,bool,bool),Material> uniforms=new Dictionary<(Material,InfantryFactionLook,bool,bool),Material>();
        private static readonly Dictionary<(Texture,InfantryFactionLook,bool,bool),Texture2D> uniformImages=new Dictionary<(Texture,InfantryFactionLook,bool,bool),Texture2D>();
        private static readonly Dictionary<InfantryFactionLook,Material> insignia=new Dictionary<InfantryFactionLook,Material>();
        private static readonly Dictionary<(Mesh,string),Mesh> patches=new Dictionary<(Mesh,string),Mesh>();
        private Renderer[] renderers; private Material[][] original;
        private MeshRenderer[] badges;
        private InfantryFactionLook current;private bool currentSpecial;
        internal InfantryFactionLook Current=>current;internal bool IsSpecialOps=>currentSpecial;
        internal static bool Special(TeamSpec spec)=>spec!=null&&spec.Key=="CSAR_SF";
        internal static InfantryFactionLook For(Unit unit)
        {
            string name=(unit?.HQ.Value as FactionHQ)?.faction?.factionName??"";
            return Parse(name);
        }
        internal static InfantryFactionLook Parse(string name)
        {
            if(string.IsNullOrEmpty(name))return InfantryFactionLook.Unknown;
            if(name.IndexOf("Boscal",StringComparison.OrdinalIgnoreCase)>=0||name.Equals("BDF",StringComparison.OrdinalIgnoreCase))return InfantryFactionLook.BDF;
            if(name.IndexOf("Primev",StringComparison.OrdinalIgnoreCase)>=0||name.Equals("PALA",StringComparison.OrdinalIgnoreCase))return InfantryFactionLook.PALA;
            return InfantryFactionLook.Unknown;
        }
        internal static void Apply(GameObject visual,InfantryFactionLook look,bool special=false)
        {
            if(!visual||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||look==InfantryFactionLook.Unknown)return;
            var state=visual.GetComponent<FactionUniform>()??visual.AddComponent<FactionUniform>();
            state.SetLook(look,special);
        }
        private void SetLook(InfantryFactionLook look,bool special)
        {
            if(current==look&&currentSpecial==special)return;
            if(renderers==null){renderers=GetComponentsInChildren<Renderer>(true);original=renderers.Select(r=>r.sharedMaterials).ToArray();}
                        bool fitted=transform.Find("Ibis animated native body")!=null;
            for(int i=0;i<renderers.Length;i++)if(renderers[i]) {
                // The detailed body's original authored skin is the weapon-only mesh.
                // Keep its standard colors: the special uniform applies to clothing and gear only.
                bool clothes=special&&!(fitted&&renderers[i].name.StartsWith("SoldierMesh_",StringComparison.Ordinal));
                bool head=renderers[i].name=="Ibis soldier head";
                if(head&&FieldHelmet.Colour(renderers[i],look,clothes))continue;
                renderers[i].sharedMaterials=original[i].Select(m=>Uniform(m,look,clothes,head)).ToArray();
            }
            var badge=Badge(look);
            if(badge!=null)
            {
                if(badges==null)badges=BuildPatches();
                foreach(var renderer in badges)if(renderer)renderer.sharedMaterial=badge;
            }
            current=look;currentSpecial=special;
        }
        private static Texture2D Read(Texture source,int targetWidth=0,int targetHeight=0)
        {
            var rt=RenderTexture.GetTemporary(targetWidth>0?targetWidth:source.width,targetHeight>0?targetHeight:source.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            var previous=RenderTexture.active;
            try{Graphics.Blit(source,rt);RenderTexture.active=rt;var tex=new Texture2D(rt.width,rt.height,TextureFormat.RGBA32,true,false);tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0,false);return tex;}
            finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);}
        }
        private static Material Uniform(Material m,InfantryFactionLook look,bool special,bool head)
        {
            if(!m||FieldWeapons.IsFinish(m))return m;
            var tex=m.HasProperty("_BaseMap")?m.GetTexture("_BaseMap"):m.mainTexture;
            if(!tex)return m;
            bool native=tex.name.Equals("soldier1_b",StringComparison.OrdinalIgnoreCase), atlas=tex.name.IndexOf("InfantryPalette",StringComparison.OrdinalIgnoreCase)>=0;
            if(!native&&!atlas)return m;
            if(uniforms.TryGetValue((m,look,special,head),out var cached))return cached;
            var imageKey=(tex,look,special,native&&head);
            if(!uniformImages.TryGetValue(imageKey,out var dst)||!dst)
            {
            string bakeKey=atlas?"atlas:"+tex.name+":"+tex.width+"x"+tex.height+":"+look+":"+special:null;
            dst=atlas?VisualBakeCache0910.ReadTexture(bakeKey,1536,2304,false):null;
            if(!dst)
            {
            dst=atlas?Read(tex,1536,2304):Read(tex); var px=dst.GetPixels32(); int w=dst.width,h=dst.height;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                int i=y*w+x; Color32 c=px[i]; float lum=(.25f*c.r+.60f*c.g+.15f*c.b)/255f;
                if(atlas) {
                    int tile=Mathf.Min(5,y*6/h)*4+Mathf.Min(3,x*4/w);
                    // Preserve skin, glass, metal, boots and small hardware. Only cloth / armour / webbing changes.
                    if(tile!=0&&tile!=1&&tile!=6&&tile!=8&&tile!=9&&tile!=10&&tile!=12&&tile!=13&&tile!=14&&tile!=16&&tile!=17)continue;
                    if(tile==0){px[i]=UniformFinish.Cloth(c,x,y,w,h,look,special);continue;}
                    if(special) {
                        // Distinct in-game palettes only; no changes to mesh, silhouette, or unit mechanics.
                        bool uniformCloth=tile==0;
                        bool helmet=tile==8;
                        var dark=look==InfantryFactionLook.BDF?(uniformCloth?new Color(.14f,.19f,.24f):new Color(.12f,.15f,.18f)):(uniformCloth?new Color(.22f,.16f,.12f):new Color(.17f,.145f,.12f));
                        var light=look==InfantryFactionLook.BDF?(uniformCloth?new Color(.36f,.42f,.48f):new Color(.31f,.36f,.40f)):(uniformCloth?new Color(.49f,.36f,.25f):new Color(.40f,.34f,.27f));
                        if(helmet){dark*=.83f;light*=.90f;}
                        px[i]=UniformFinish.Detail(Tone(c,lum,dark,light,uniformCloth?.25f:.14f,uniformCloth?.59f:.55f),x,y,tile);continue;
                    }
                    if(tile==0) {
                        if(look==InfantryFactionLook.PALA) px[i]=Tone(c,lum,new Color(.39f,.32f,.22f),new Color(.67f,.57f,.40f),.25f,.59f);
                        else px[i]=Tone(c,lum,new Color(.20f,.265f,.17f),new Color(.43f,.52f,.35f),.24f,.59f);
                    } else {
                        if(tile==8&&look==InfantryFactionLook.PALA){px[i]=Tone(c,lum,new Color(.25f,.19f,.13f),new Color(.49f,.40f,.28f),.16f,.48f);continue;}
                        float f=look==InfantryFactionLook.PALA?1.14f:1.06f;
                        px[i]=look==InfantryFactionLook.PALA?new Color32(B(c.r*f+18),B(c.g*f+10),B(c.b*f+1),c.a):new Color32(B(c.r*.94f),B(c.g*f),B(c.b*.90f),c.a);
                        px[i]=UniformFinish.Detail(px[i],x,y,tile);
                    }
                } else {
                    // The native atlas is grey-green textile with near-black rubber and hardware.
                    if(lum<.15f||c.r>c.g*1.26f&&c.r>c.b*1.25f)continue;
                    float fabric=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.15f,.31f,lum));
                    var adjusted=look==InfantryFactionLook.PALA?Tone(c,lum,new Color(.36f,.30f,.22f),new Color(.66f,.55f,.39f),.22f,.62f):Tone(c,lum,new Color(.16f,.20f,.15f),new Color(.35f,.41f,.30f),.22f,.62f);
                    if(head&&!special){Color darkened=adjusted;darkened*=.85f;darkened.a=adjusted.a/255f;adjusted=darkened;}
                                        if(special) {
                        var dark=look==InfantryFactionLook.BDF?new Color(.13f,.18f,.22f):new Color(.20f,.15f,.11f);
                        var light=look==InfantryFactionLook.BDF?new Color(.35f,.40f,.45f):new Color(.47f,.35f,.25f);
                        if(head){dark*=.80f;light*=.85f;}
                        adjusted=Tone(c,lum,dark,light,.22f,.62f);
                    }
                    px[i]=Color32.Lerp(c,UniformFinish.Weave(adjusted,x,y,head),fabric);
                }
            }
            if(atlas)VisualBakeCache0910.ExportTexture(bakeKey,w,h,false,px);
            dst.SetPixels32(px);
            }
            if(atlas)UniformFinish.Layer(dst,look,special);
            dst.name="NOInfantry "+look+(special?" Special Ops":"")+" "+tex.name;dst.filterMode=tex.filterMode;dst.wrapMode=tex.wrapMode;dst.anisoLevel=atlas?4:tex.anisoLevel;dst.Apply(true,true);
            uniformImages[imageKey]=dst;
            }
            var clone=new Material(m){name= m.name+" / "+look+(special?" Special Ops":""),enableInstancing=true};if(clone.HasProperty("_BaseMap"))clone.SetTexture("_BaseMap",dst);if(clone.HasProperty("_MainTex"))clone.SetTexture("_MainTex",dst);if(atlas)ArtSurface.Uniform(clone);else ArtSurface.NativeBody(clone,head);uniforms[(m,look,special,head)]=clone;return clone;
        }
        private static byte B(float value)=>(byte)Mathf.Clamp(Mathf.RoundToInt(value),0,255);
        private static Color32 Tone(Color32 original,float l,Color dark,Color light,float min,float max)
        {var v=Color.Lerp(dark,light,Mathf.InverseLerp(min,max,l));v.a=original.a/255f;return v;}
        private static Material Badge(InfantryFactionLook look)
        {
            if(insignia.TryGetValue(look,out var material))return material;
            string name=look+"_roundel";
            var emblem=Resources.FindObjectsOfTypeAll<Texture2D>().FirstOrDefault(t=>t.name==name);
            if(!emblem)return null; // never invent a faction emblem or distribute game files
            var read=Read(emblem);int w=read.width,h=read.height;var px=read.GetPixels32();Destroy(read);
            int xmin=w,ymin=h,xmax=0,ymax=0;
            // Black or transparent pixels are negative space in the game's own mark.
            bool Ink(Color32 c)=>c.a>10&&Math.Max(c.r,Math.Max(c.g,c.b))>15;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)if(Ink(px[y*w+x])){xmin=Math.Min(xmin,x);xmax=Math.Max(xmax,x);ymin=Math.Min(ymin,y);ymax=Math.Max(ymax,y);}
            if(xmax<=xmin||ymax<=ymin)return null;
            const int size=128;var output=new Color32[size*size];float scale=104f/Math.Max(xmax-xmin,(ymax-ymin)*1.25f);
            for(int y=0;y<size;y++)for(int x=0;x<size;x++) {
                int dist=Math.Min(Math.Min(x,size-1-x),Math.Min(y,size-1-y));
                float weave=((x+y)%3==0?1.025f:.97f); Color c=look==InfantryFactionLook.PALA?new Color(.26f,.21f,.15f):new Color(.12f,.18f,.18f);
                if(dist<4)c*=.65f;else if(dist<7&&((x+y)%4<2))c*=1.24f;
                int sx=Mathf.RoundToInt((x-63.5f)/scale+(xmin+xmax)*.5f),sy=Mathf.RoundToInt((y-63.5f)/scale*.80f+(ymin+ymax)*.5f);
                if(sx>=0&&sx<w&&sy>=0&&sy<h&&Ink(px[sy*w+sx])){var ink=(Color)px[sy*w+sx];c=Color.Lerp(c,ink,ink.a);}
                c*=weave;c.a=1;output[y*size+x]=c;
            }
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,true,false){name=look+" woven shoulder patch",filterMode=FilterMode.Trilinear,wrapMode=TextureWrapMode.Clamp};texture.SetPixels32(output);texture.Apply(true,true);
            var shader=Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");if(!shader)return null;
            material=new Material(shader){name=texture.name,mainTexture=texture,enableInstancing=true,color=Color.white};if(material.HasProperty("_BaseMap"))material.SetTexture("_BaseMap",texture);if(material.HasProperty("_Smoothness"))material.SetFloat("_Smoothness",.04f);insignia[look]=material;return material;
        }
        private MeshRenderer[] BuildPatches()
        {
            // The authored rig's shoulder-to-elbow axes are obtained from its bind poses.
            // The cloth patch overlays the authored shoulder pad and follows the upper arm.
            var skin=GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.bones.Any(b=>b&&b.name=="Arm_L"));
            if(!skin||!skin.sharedMesh)return new MeshRenderer[0];
            bool fitted=GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(r=>r.name=="Ibis fitted equipment"&&
                r.sharedMesh&&r.sharedMesh.name.EndsWith("articulated field dress",StringComparison.Ordinal));
            // Both full authored and native fitted 0.8.35 models use the same field-kit shoulder pads.
            var result=new List<MeshRenderer>();var bind=skin.sharedMesh.bindposes;var meshToVisual=transform.worldToLocalMatrix*skin.transform.localToWorldMatrix;
            for(int side=-1;side<=1;side+=2) {
                string key=side<0?"L":"R";int ai=Array.FindIndex(skin.bones,b=>b&&b.name=="Arm_"+key),ei=Array.FindIndex(skin.bones,b=>b&&b.name=="Forearm_"+key);
                if(ai<0||ei<0||ai>=bind.Length||ei>=bind.Length)continue;
                if(!patches.TryGetValue((skin.sharedMesh,key),out var patch)) {
                    
                    
                    
                    var toBone=bind[ai]*meshToVisual.inverse;
                    var verts=new List<Vector3>();var uv=new List<Vector2>();var face=new List<int>();
                    const int rows=6,cols=8;
                    for(int r=0;r<=rows;r++)for(int c=0;c<=cols;c++) {
                        float v=r/(float)rows,u=c/(float)cols;
                        
                        Vector3 point;
                        { // Existing field-kit insignia mount, hide the old two-bar patch
                            var up=new Vector3(0,Mathf.Cos(.23f),-Mathf.Sin(.23f));var across=new Vector3(0,Mathf.Sin(.23f),Mathf.Cos(.23f))*(-side);
                            float x=.3125f;
                            if(fitted)
                            {
                                float a=-side*(u-.5f)*1.36f,b=(v-.5f)*.88f+.055f;
                                x=.3248f-FieldUniform.ShoulderInset-.008f*a*a-.003f*b*b+.0014f*Mathf.Sin(6*b+1.9f*a);
                            }
                            point=new Vector3(side*x,1.313f,.030f)+up*((v-.5f)*.064f)+across*((u-.5f)*.087f);
                        }
                        verts.Add(toBone.MultiplyPoint3x4(point));uv.Add(new Vector2(u,v));
                    }
                    for(int r=0;r<rows;r++)for(int c=0;c<cols;c++){int n=r*(cols+1)+c;face.AddRange(new[]{n,n+1,n+cols+1,n+1,n+cols+2,n+cols+1});}
                    patch=new Mesh{name="Woven shoulder insignia "+key};patch.SetVertices(verts);patch.SetUVs(0,uv);patch.SetTriangles(face,0);patch.RecalculateNormals();patch.RecalculateBounds();patches[(skin.sharedMesh,key)]=patch;
                }
                var go=new GameObject("Faction shoulder patch "+key);go.layer=skin.gameObject.layer;go.transform.SetParent(skin.bones[ai],false);go.AddComponent<MeshFilter>().sharedMesh=patch;var mr=go.AddComponent<MeshRenderer>();mr.shadowCastingMode=ShadowCastingMode.Off;result.Add(mr);
            }
            return result.ToArray();
        }
    }
}
