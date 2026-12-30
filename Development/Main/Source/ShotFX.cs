using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // Let Gun.SpawnBullet configure the native BulletSim. Only the tracer
    // appearance is borrowed during direct control. No projectile stand-ins.
    internal static partial class VcsShotFX
    {
        sealed class Saved
        {
            internal int Ratio,Seed;
            internal float Size;
            internal Color Tint;
        }
        static readonly ConditionalWeakTable<Gun,Saved> settings=new ConditionalWeakTable<Gun,Saved>();
        // The game caches a tracer material keyed by color. Keep one stable key.
        static readonly Color tracer=new Color(2.35f,1.22f,.39f,1f);
        internal static void Arm(Gun gun)
        {
            if(!gun||settings.TryGetValue(gun,out _))return;
            var old=new Saved{
                Ratio=F.Get<int>(gun,"tracerRatio"),
                Seed=F.Get<int>(gun,"tracerSeed"),
                Size=F.Get<float>(gun,"tracerSize"),
                Tint=F.Get<Color>(gun,"tracerColor")
            };
            settings.Add(gun,old);
            F.Set(gun,"tracerRatio",1);
            F.Set(gun,"tracerSeed",1); // include the very first round
            F.Set(gun,"tracerSize",Mathf.Max(1.72f,old.Size));
            F.Set(gun,"tracerColor",tracer);
        }

        internal static void Restore(Gun gun)
        {
            if(!gun||!settings.TryGetValue(gun,out var old))return;
            settings.Remove(gun);
            F.Set(gun,"tracerRatio",old.Ratio);
            F.Set(gun,"tracerSeed",old.Seed);
            F.Set(gun,"tracerSize",old.Size);
            F.Set(gun,"tracerColor",old.Tint);
        }

        static GameObject flash;
        static Material material;
        static Mesh mesh;
        static Texture2D texture;
        static Light light;
        static float started,duration,width,roll;
        static int sequence;
        static bool unsupported;
        internal static bool Visible=>flash&&flash.activeSelf;

        // White core, asymmetric gas jets, fine rays and a softer amber halo.
        // Bake one small texture on equip, without touching Unity's RNG state.
        static Texture2D Flare()
        {
            const int n=96;
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++)
            for(int x=0;x<n;x++)
            {
                var p=new Vector2((x+.5f)*2f/n-1,(y+.5f)*2f/n-1);
                float r=p.magnitude;
                if(r>=1f)continue;
                float a=Mathf.Atan2(p.y,p.x);
                float flare=.5f+.5f*Mathf.Cos(5f*a+.31f*Mathf.Sin(3*a));
                float fine=.5f+.5f*Mathf.Cos(11f*a+.67f*Mathf.Sin(4*a));
                float jet=.109f+.52f*Mathf.Pow(flare,5f)*(.83f+.17f*Mathf.Sin(3*a))
                    +.21f*Mathf.Pow(fine,15f);
                float heat=Mathf.Clamp01(1.36f-r/jet);
                float glow=Mathf.Pow(1f-r,3.8f)*.48f;
                float alpha=Mathf.Clamp01(heat*heat+glow);
                pixels[y*n+x]=new Color(1f,.30f+.65f*heat,.055f+.74f*heat*heat,alpha);
            }
            var result=new Texture2D(n,n,TextureFormat.RGBA32,false){
                name="VCS / propellant",hideFlags=HideFlags.DontSave,
                wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear
            };
            result.SetPixels32(pixels);result.Apply(false,true);
            return result;
        }

        static void Build(Camera camera)
        {
            var shader=Shader.Find("Sprites/Default");
            if(!shader||!shader.isSupported){unsupported=true;return;}
            flash=new GameObject("VCS / muzzle flash"){hideFlags=HideFlags.DontSave};
            flash.SetActive(false);
            flash.transform.SetParent(camera.transform,false);
            texture=Flare();
            material=new Material(shader){
                name="VCS / gas glow",mainTexture=texture,hideFlags=HideFlags.DontSave,
                renderQueue=(int)RenderQueue.Transparent+40
            };
            mesh=new Mesh{name="VCS / muzzle plane",hideFlags=HideFlags.DontSave};
            mesh.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),
                new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
            mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            mesh.triangles=new[]{0,2,1,0,3,2};
            mesh.RecalculateBounds();
            flash.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=flash.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=material;
            renderer.receiveShadows=false;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            light=flash.AddComponent<Light>();
            light.type=LightType.Point;
            light.shadows=LightShadows.None;
            light.range=2.8f;
            light.color=new Color(1f,.52f,.18f);
        }

        static void Hide()
        {
            duration=0;
            if(Visible)flash.SetActive(false);
        }

        // Called immediately after the weapon pose is updated. One flash per
        // confirmed burst, including when several shots share a network frame.
        internal static void Tick(Squad s,int index,int fired,Camera camera)
        {
            if(StationFX(s,index,fired,camera)){Hide();return;}
            if(unsupported||!camera||!s||!(VcsKit.Primary||VcsKit.Slot==2&&s.Spec.Key=="MG_TEAM")||!VcsTransit.OnFoot(s,VcsLink.Index)||s!=VcsLink.Local||Vcs.Roster||
               (uint)index>=s.Members.Length||VcsView.Blocked||DynamicMap.mapMaximized)
            {Hide();return;}
            if(!flash||flash.transform.parent!=camera.transform)
            {
                Clear();
                Build(camera);
                if(!flash)return;
            }
            float now=Time.unscaledTime;
            float ads=VcsKit.Zoomed?1f:Vcs.Aim;
            if(fired>0)
            {
                var role=s.Members[index].Role;
                bool heavy=role==Role.MachineGun||role==Role.Sniper;
                sequence=(sequence+1)&255;
                roll=sequence*137.508f;
                started=now;
                duration=(heavy?.060f:.047f)*(1f-.23f*ads);
                width=(heavy?.325f:.26f)*(.94f+.12f*Mathf.Sin(sequence*13.7f))*(1f-.38f*ads);
            }
            float elapsed=now-started;
            if(duration<=0||elapsed<0||elapsed>=duration){Hide();return;}
            var local=camera.transform.InverseTransformPoint(VcsDirectLoad.Station?VcsDirectLoad.Muzzle:VcsHands.Muzzle);
            if(!(local.z>.08f&&local.z<2f)){Hide();return;}
            float t=elapsed/duration;
            float energy=(1f-t)*(1f-t);
            flash.transform.localPosition=local+Vector3.forward*.026f;
            flash.transform.localRotation=Quaternion.AngleAxis(roll+12f*t,Vector3.forward);
            flash.transform.localScale=Vector3.one*(width*(1f+.34f*t));
            material.color=new Color(2.1f,1.65f,1.24f,energy*(1f-.45f*ads));
            light.intensity=2.1f*energy*(1f-.64f*ads);
            if(!flash.activeSelf)flash.SetActive(true);
        }

        internal static void Clear()
        {
            DropStation();
            Hide();
            if(flash)Object.Destroy(flash);
            if(material)Object.Destroy(material);
            if(mesh)Object.Destroy(mesh);
            if(texture)Object.Destroy(texture);
            flash=null;material=null;mesh=null;texture=null;light=null;
            unsupported=false;
        }
    }
}
