using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    // Purely graphical finish and shade controls. Never edit native shared game materials.
    internal static class ArtSurface
    {
        private static Texture2D uniformSurface;
        private static readonly Dictionary<int,Texture2D> boatTextures=new Dictionary<int,Texture2D>();private static readonly Dictionary<int,Texture2D> boatNormals=new Dictionary<int,Texture2D>();
        private static readonly Dictionary<Material,Material> imported=new Dictionary<Material,Material>();
        private static Texture2D braided;
        internal static void Smoothness(Material m,float value) {
            if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",value);
            if(m.HasProperty("_Glossiness"))m.SetFloat("_Glossiness",value);
        }
        private static void Normal(Material m,Texture normal,float strength) {
            if(normal&&m.HasProperty("_BumpMap")){m.SetTexture("_BumpMap",normal);m.EnableKeyword("_NORMALMAP");if(m.HasProperty("_BumpScale"))m.SetFloat("_BumpScale",strength);}
        }
        private static void FinishMap(Material m,Texture map,float fallback) {
            if(map&&m.HasProperty("_MetallicGlossMap")){
                m.SetTexture("_MetallicGlossMap",map);m.EnableKeyword("_METALLICSPECGLOSSMAP");if(m.HasProperty("_Glossiness"))m.EnableKeyword("_METALLICGLOSSMAP");if(m.HasProperty("_SmoothnessTextureChannel"))m.SetFloat("_SmoothnessTextureChannel",0);m.DisableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");Smoothness(m,fallback);
            }else Smoothness(m,fallback);
        }
        internal static void Equipment(Material m,bool cloth=false) {
            // URP multiplies the atlas alpha by the scalar smoothness. The old
            // low scalar flattened every response, including glass and brushed steel.
            FinishMap(m,EquipmentFinish.Surface(cloth),cloth?.20f:.54f);
            if(!m.HasProperty("_MetallicGlossMap"))Smoothness(m,cloth?.035f:.13f);
            if(m.HasProperty("_GlossMapScale"))m.SetFloat("_GlossMapScale",cloth?.2f:.54f);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",0);
            Normal(m,EquipmentFinish.Normal(cloth),cloth?.65f:.76f);
        }
        internal static void Headwear(Material m,Texture response,Texture relief)
        {
            // Cloth and optical coatings share a draw. Preserve smoothness in the
            // material response texture so the weave cannot inherit a lens gloss.
            FinishMap(m,response,.29f);
            if(!m.HasProperty("_MetallicGlossMap"))Smoothness(m,.11f);
            if(m.HasProperty("_GlossMapScale"))m.SetFloat("_GlossMapScale",.29f);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",0);
            Normal(m,relief,.72f);
        }
        internal static void NativeBody(Material m,bool head) {
            // Native soldier materials arrive with smoothness 1. Keep the existing per-pixel map, but scale its response.
            Smoothness(m,head?.135f:.065f);
            if(m.HasProperty("_GlossMapScale"))m.SetFloat("_GlossMapScale",head?.135f:.065f);
            if(!head&&m.HasProperty("_SpecularHighlights")){m.SetFloat("_SpecularHighlights",0);m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");}
            if(!head&&m.HasProperty("_EnvironmentReflections")){m.SetFloat("_EnvironmentReflections",0);m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");}
        }
        internal static void Uniform(Material m) {
            if(!uniformSurface) {
                const int w=768,h=1152;
                uniformSurface=VisualBakeCache0910.ReadTexture("uniform-surface",w,h,true);
                if(!uniformSurface) {
                var px=new Color32[w*h];
                for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                    int tile=y*6/h*4+x*4/w;bool metal=tile==4||tile==18||tile==23;bool optic=tile==5||tile==22;
                    float smooth=optic?.26f:metal?.16f:UniformFinish.Fabric(tile)?.035f:.055f;float metallic=metal?.40f:0;
                    px[y*w+x]=new Color(metallic,0,0,smooth);
                }
                VisualBakeCache0910.ExportTexture("uniform-surface",w,h,true,px);
                uniformSurface=new Texture2D(w,h,TextureFormat.RGBA32,true,true);uniformSurface.SetPixels32(px);
                }
                UniformFinish.Response(uniformSurface);
                uniformSurface.name="NOInfantry uniform material response";uniformSurface.filterMode=FilterMode.Trilinear;uniformSurface.wrapMode=TextureWrapMode.Clamp;uniformSurface.Apply(true,true);
            }
            // Some stripped URP variants ignore the runtime response map.
            // Keep the scalar low enough for uniform cloth even in that case.
            FinishMap(m,uniformSurface,.05f);
            if(m.HasProperty("_GlossMapScale"))m.SetFloat("_GlossMapScale",.05f);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",0);
            if(m.HasProperty("_SpecularHighlights")){m.SetFloat("_SpecularHighlights",0);m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");}
            if(m.HasProperty("_EnvironmentReflections")){m.SetFloat("_EnvironmentReflections",0);m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");}
            Normal(m,UniformFinish.FabricNormal(),.46f);
        }
        internal static Material Authored(Material original) {
            if(!original||!original.mainTexture||original.mainTexture.name.IndexOf("InfantryPalette",StringComparison.OrdinalIgnoreCase)<0)return original;
            if(imported.TryGetValue(original,out var cached))return cached;
            cached=new Material(original){name=original.name+" / matte detail"};Uniform(cached);imported[original]=cached;return cached;
        }
        internal static Texture2D Rope() {
            if(braided)return braided;
            const int w=64,h=128;var data=new Color32[w*h];for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
                float a=.5f+.5f*Mathf.Cos((x/(float)w+y/(float)h*4f)*Mathf.PI*2);float b=.5f+.5f*Mathf.Cos((x/(float)w-y/(float)h*4f)*Mathf.PI*2);
                float grain=EquipmentFinish.Noise(x,y,55)*.04f;float v=.33f+.25f*a+.25f*b+grain;
                data[y*w+x]=new Color(v,v,v,1);
            }
            braided=new Texture2D(w,h,TextureFormat.RGBA32,true,false){name="NOInfantry braided line",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};braided.SetPixels32(data);braided.Apply(true,true);return braided;
        }
        internal static void Boat(Material m,int group,Color tint,float originalMetal,float originalGloss) {
            bool lens=group==5||group==6||group>=13;bool metal=group==3||group==4;bool rubber=group==1||group==12;bool cloth=group>=8&&group<=11;
            int profile=lens?4:metal?2:rubber?1:cloth?3:0;
            if(!boatTextures.TryGetValue(profile,out var tex)) {
                const int size=256;var pixels=new Color32[size*size];for(int y=0;y<size;y++)for(int x=0;x<size;x++) {
                    float grain=EquipmentFinish.Noise(x,y,profile+15),broad=EquipmentFinish.Noise(x/12,y/12,37);float v=profile==4?.97f:profile==3?.88f+grain*.14f+broad*.07f+((x+2*y)%5<2?.035f:-.022f):profile==1?.88f+grain*.14f+broad*.08f:.91f+grain*.10f+broad*.075f;
                    pixels[y*size+x]=new Color(v,v,v,1);
                }
                tex=new Texture2D(size,size,TextureFormat.RGBA32,true){name="SF08 "+(profile==4?"optical":profile==2?"brushed metal":profile==1?"rubber grain":profile==3?"seat fabric":"painted hull"),wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};tex.SetPixels32(pixels);tex.Apply(true,true);boatTextures[profile]=tex;
            }
            m.name=tex.name;m.mainTexture=tex;if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",tex);
            var paint=tint*(lens?1f:.84f);paint.a=1;m.color=paint;if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",paint);
            if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metal?Mathf.Min(.6f,originalMetal):lens?.08f:0);
                        Smoothness(m,lens?.29f:metal?.19f:rubber?.035f:cloth?.04f:.075f);
            if(!lens){if(!boatNormals.TryGetValue(profile,out var bump)){
                const int size=256;var pixels=new Color32[size*size];for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                    float amp=profile==3?.12f:profile==1?.075f:profile==2?.045f:.055f;float nx=EquipmentFinish.Noise(x,y,101+profile)*amp,ny=EquipmentFinish.Noise(x,y,157+profile)*amp;
                    if(profile==3){nx+=(x%5<2?.035f:-.023f);ny+=(y%4<2?.026f:-.018f);}
                    pixels[y*size+x]=new Color(nx*.5f+.5f,ny*.5f+.5f,Mathf.Sqrt(1-nx*nx-ny*ny)*.5f+.5f,1);
                }
                bump=new Texture2D(size,size,TextureFormat.RGBA32,true,true){name=tex.name+" surface normal",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=4};bump.SetPixels32(pixels);bump.Apply(true,true);boatNormals[profile]=bump;
            }Normal(m,bump,.45f);}
        }
        // MeshBuild generates independent triangle vertices. Smooth only coincidences on the same material swatch,
        // and preserve creases, flat panels, opposing faces and silhouette positions.
        internal static void SmoothMesh(Mesh mesh,int[] explicitGroup=null) {
            var v=mesh.vertices;var uv=mesh.uv;var n=mesh.normals;if(n.Length!=v.Length||uv.Length!=v.Length)return;
            var candidates=new Dictionary<(Vector3Int,int),List<int>>();float eps=Mathf.Max(.000001f,mesh.bounds.size.magnitude*.00001f);
            for(int i=0;i<v.Length;i++) {int group=explicitGroup==null?Mathf.Clamp(Mathf.FloorToInt(uv[i].x*16f),0,15):explicitGroup[i];var key=(Vector3Int.RoundToInt(v[i]/eps),group);if(!candidates.TryGetValue(key,out var list))candidates[key]=list=new List<int>();list.Add(i);}
            var original=(Vector3[])n.Clone();foreach(var list in candidates.Values)if(list.Count>1)foreach(int i in list){var sum=original[i];int count=1;foreach(int j in list)if(j!=i&&Vector3.Dot(original[i],original[j])>.70f){sum+=original[j];count++;}if(count>1&&sum.sqrMagnitude>.0001f)n[i]=sum.normalized;}
            mesh.normals=n;mesh.RecalculateTangents();
        }
    }
}
