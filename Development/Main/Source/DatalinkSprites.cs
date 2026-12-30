using System.Collections.Generic;
using NuclearOption.PhysicalHUD;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static partial class VcsDatalink
    {
        // The aircraft renderer has already normalized the source rectangles
        // into one RGBA slice per sprite. Its opaque DXT1 masks encode the
        // opening in the RGB channels. Drawing them as ordinary GUI textures
        // would put a solid black rectangle around every tank and aircraft.
        static class AircraftMarks
        {
            const int MaxCached=192,MaxPending=4,PerFrame=2;
            static readonly Dictionary<int,Texture2D> masks=new(96);
            static Texture2DArray atlas;
            static int epoch,pending,frame=-1,budget;
            static bool canRead;

            internal static void Clear()
            {
                epoch++;
                foreach(var mask in masks.Values)if(mask)Object.Destroy(mask);
                masks.Clear();
                atlas=null;canRead=false;pending=0;frame=-1;
            }

            internal static void Begin()
            {
                int now=Time.frameCount;
                if(frame==now)return;
                var source=GameManager.IsHeadless?null:PhysicalHUDMarkerAtlas.TextureArray;
                if(!ReferenceEquals(source,atlas))
                {
                    Clear();
                    atlas=source;
                    canRead=atlas&&SystemInfo.supportsAsyncGPUReadback&&
                        atlas.format==TextureFormat.RGBA32&&atlas.width==atlas.height&&
                        atlas.width>=16&&atlas.width<=256&&SystemInfo.IsFormatSupported(
                            atlas.graphicsFormat,GraphicsFormatUsage.ReadPixels);
                }
                frame=now;budget=PerFrame;
            }

            internal static Texture2D Get(Sprite sprite,bool minimizedAlly)
            {
                // Stock GameAssets leaves minimizedFriendlySprite empty. The
                // native HUD intentionally uses the round dot on slice zero.
                int key=sprite?sprite.GetInstanceID():0;
                if(key==0&&!minimizedAlly)return null;
                if(masks.TryGetValue(key,out var result))return result;
                if(budget<=0||masks.Count>=MaxCached)return null;
                int slice=canRead&&atlas?PhysicalHUDMarkerAtlas.GetSliceIndex(sprite):-1;
                if((slice>0||slice==0&&key==0)&&slice<atlas.depth)
                {
                    if(pending>=MaxPending)return null;
                    budget--;
                    masks.Add(key,null);
                    ReadSlice(key,slice,epoch);
                    return null;
                }

                // NOInfantry can add squad definitions after the main menu built
                // the atlas. Its own icons are readable, stand-alone RGBA images.
                var t=key==0?null:sprite.texture;
                if(t&&t.isReadable&&t.format==TextureFormat.RGBA32&&t.width==t.height&&
                   t.width>=16&&t.width<=256&&!sprite.packed&&!sprite.associatedAlphaSplitTexture&&
                   sprite.rect.width==t.width&&sprite.rect.height==t.height)
                {
                    budget--;
                    result=Bake(t.GetPixelData<Color32>(0),t.width);
                }
                masks.Add(key,result);
                return result;
            }

            // Keep the delegate allocation on cache misses only. Never wait for
            // the GPU, touch a render target, or carry a pending mask into a
            // different scene. Until completion the ordinary outline is used.
            static void ReadSlice(int key,int slice,int revision)
            {
                int size=atlas.width;
                pending++;
                AsyncGPUReadback.Request(atlas,0,0,size,0,size,slice,1,request=>
                {
                    if(revision!=epoch)return;
                    pending--;
                    if(request.hasError||request.layerCount!=1)return;
                    masks[key]=Bake(request.GetData<Color32>(),size);
                });
            }

            static Texture2D Bake(NativeArray<Color32> input,int n)
            {
                if(input.Length!=n*n)return null;
                var texture=new Texture2D(n,n,TextureFormat.RGBA32,true){
                    name="VCS / datalink mask",hideFlags=HideFlags.DontSave,
                    wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
                var data=texture.GetPixelData<Color32>(0);
                int ink=0;
                for(int i=0;i<input.Length;i++)
                {
                    var p=input[i];
                    int luminance=Mathf.Max(p.r,Mathf.Max(p.g,p.b));
                    // Clear compression noise. Alpha-only marks (including
                    // missiles) have white RGB and keep their original coverage.
                    int alpha=luminance<=4?0:(luminance*p.a+127)/255;
                    data[i]=new Color32(255,255,255,(byte)alpha);
                    ink+=alpha;
                }
                // Refuse blank or solid placeholders from an unrelated mod.
                if(ink<data.Length||ink>data.Length*244)
                {
                    Object.Destroy(texture);
                    return null;
                }

                // One subtle undershadow survives downsampling against snow
                // and sky. Store straight alpha so the tint uses one draw.
                int shift=Mathf.Max(1,Mathf.RoundToInt(n/BaseMarkSize))*n;
                for(int i=0;i<data.Length-shift;i++)
                {
                    int fg=data[i].a;
                    int cover=fg+((255-fg)*data[i+shift].a*215+32512)/65025;
                    if(cover<=fg)continue;
                    byte v=(byte)(16+(239*fg+cover/2)/cover);
                    data[i]=new Color32(v,v,v,(byte)cover);
                }
                texture.Apply(true,true);
                return texture;
            }
        }
    }
}
