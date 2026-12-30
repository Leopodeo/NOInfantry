using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Model the signal as a small transparent mesh. Native effects can be
    // culled, pooled, or stopped independently without interrupting the marker.
    internal sealed class PilotSignalSmoke:MonoBehaviour
    {
        private const int Puffs=22;
        private const float Lifetime=12f;
        private static readonly Color FriendlyColor=new Color(.12f,.77f,.20f);
        private static readonly Color EnemyColor=new Color(.88f,.075f,.045f);
        private static Material material;
        private PilotDismounted pilot;
        private GameObject smoke;
        private Mesh plume;
        private MeshRenderer view;
        private Vector3[] vertices;
        private Color[] colors;
        private float nextCheck,nextMesh;
        private Color tint;
        internal bool Emitting=>smoke!=null&&smoke.activeInHierarchy;
        internal Color Tint=>tint;

        private void Awake()
        {
            pilot=GetComponent<PilotDismounted>();
            nextCheck=Time.unscaledTime+(GetInstanceID()&7)*.10f;
        }

        private static bool Eligible(PilotDismounted p,FactionHQ viewer,Vector3 position)
        {
            if(p==null||viewer==null||!Plugin.CSAREnabled.Value||p.disabled||p.HQ.Value==null||
                p.IsOnEjectionRail||p.IsSlung()||CSAR.Controlled(p)||SFRescue.Controlled(p)||
                F.Get<bool>(p,"captured")||F.Get<float>(p,"hitPoints")<=0||
                (p.transform.position-position).sqrMagnitude>25000000f)return false;
            return CSAR.TryGround(p,null,out _,out _);
        }

        internal static bool Eligible(PilotDismounted p,Aircraft a,bool hasRescuers)
        {return a!=null&&!a.disabled&&Eligible(p,a.HQ.Value as FactionHQ,a.transform.position);}

        internal void RefreshSignal(Aircraft aircraft,bool hasRescuers)
        {
            if(aircraft==null||aircraft.disabled){Retire();return;}
            RefreshSignal(aircraft.HQ.Value as FactionHQ,aircraft.transform.position,Camera.main);
        }

        internal void RefreshSignal(FactionHQ viewer,Vector3 position,Camera camera)
        {
            if(!Eligible(pilot,viewer,position)){Retire();return;}
            tint=viewer==pilot.HQ.Value?FriendlyColor:EnemyColor;
            if(smoke==null||!smoke.activeInHierarchy||plume==null||view==null)
            {
                Retire();
                if(!Create())return;
            }
            view.enabled=true;
            view.forceRenderingOff=false;
            Animate(camera,Time.unscaledTime);
        }

        private void Update()
        {
            if(!MissionManager.IsRunning){if(smoke!=null)Retire();return;}
            var now=Time.unscaledTime;
            if(now<nextMesh||now<nextCheck&&!Emitting)return;
            nextMesh=now+.06f;
            var camera=Camera.main;
            if(now>=nextCheck)
            {
                nextCheck=now+.62f;
                GameManager.GetLocalPlayer<Player>(out var player);
                GameManager.GetLocalAircraft(out var aircraft);
                var viewer=player?.HQ??aircraft?.HQ.Value as FactionHQ;
                if(camera==null&&aircraft==null){Retire();return;}
                var position=camera!=null?camera.transform.position:aircraft.transform.position;
                RefreshSignal(viewer,position,camera);
            }
            else if(Emitting)Animate(camera,now);
        }

        private static Material SmokeMaterial()
        {
            if(material!=null)return material;
            var shader=Shader.Find("Sprites/Default");
            if(shader==null)return null;
            var texture=new Texture2D(64,64,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[64*64];
            for(int y=0;y<64;y++)
                for(int x=0;x<64;x++)
                {
                    float dx=(x-31.5f)/31.5f,dy=(y-31.5f)/31.5f;
                    float turbulence=Mathf.PerlinNoise(x*.105f+6,y*.105f+4)*.20f;
                    float alpha=Mathf.Pow(Mathf.Clamp01((1.03f-dx*dx-dy*dy-turbulence)*1.18f),2f);
                    pixels[y*64+x]=new Color32(255,255,255,(byte)(alpha*218));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            material=new Material(shader){name="Pilot signal plume",mainTexture=texture,renderQueue=3000};
            return material;
        }

        private bool Create()
        {
            var shared=SmokeMaterial();
            if(shared==null)return false;
            smoke=new GameObject("Downed pilot signal plume");
            var filter=smoke.AddComponent<MeshFilter>();
            view=smoke.AddComponent<MeshRenderer>();
            view.sharedMaterial=shared;
            view.shadowCastingMode=ShadowCastingMode.Off;
            view.receiveShadows=false;
            view.allowOcclusionWhenDynamic=false;
            vertices=new Vector3[Puffs*4];
            colors=new Color[Puffs*4];
            var uv=new Vector2[Puffs*4];
            var indices=new int[Puffs*6];
            for(int i=0;i<Puffs;i++)
            {
                int v=i*4,j=i*6;
                uv[v]=Vector2.zero;uv[v+1]=Vector2.right;uv[v+2]=Vector2.one;uv[v+3]=Vector2.up;
                indices[j]=v;indices[j+1]=v+1;indices[j+2]=v+2;
                indices[j+3]=v;indices[j+4]=v+2;indices[j+5]=v+3;
            }
            plume=new Mesh{name="Persistent pilot smoke billboards"};
            plume.MarkDynamic();
            plume.vertices=vertices;
            plume.uv=uv;
            plume.triangles=indices;
            plume.bounds=new Bounds(Vector3.up*12f,new Vector3(28,34,28));
            filter.sharedMesh=plume;
            return true;
        }

        private void Animate(Camera camera,float now)
        {
            smoke.transform.position=pilot.transform.position+Vector3.up*.15f;
            Vector3 right=camera==null?Vector3.right:camera.transform.right;
            Vector3 up=camera==null?Vector3.up:camera.transform.up;
            for(int i=0;i<Puffs;i++)
            {
                float at=Mathf.Repeat(now/Lifetime+(float)i/Puffs,1);
                float phase=i*12.79f;
                var p=new Vector3(Mathf.Sin(phase+at*4)*at*2.0f+at*3.8f,
                    .65f+at*24,Mathf.Cos(phase+at*3)*at*2.4f);
                float size=1.65f+at*4.2f;
                float angle=phase+at*2.8f;
                var a=(right*Mathf.Cos(angle)+up*Mathf.Sin(angle))*size;
                var b=(-right*Mathf.Sin(angle)+up*Mathf.Cos(angle))*size;
                int v=i*4;
                vertices[v]=p-a-b;vertices[v+1]=p+a-b;vertices[v+2]=p+a+b;vertices[v+3]=p-a+b;
                var color=tint;
                color.a=.47f*Mathf.Clamp01(at*18f)*Mathf.Clamp01((1-at)*3);
                for(int j=0;j<4;j++)colors[v+j]=color;
            }
            plume.vertices=vertices;
            plume.colors=colors;
        }

        private void Retire()
        {
            if(smoke!=null)Destroy(smoke);
            if(plume!=null)Destroy(plume);
            smoke=null;
            plume=null;
            view=null;
        }

        private void OnDisable(){Retire();}
        private void OnDestroy(){Retire();}

        [HarmonyPatch(typeof(PilotDismounted),"OnStartClient")]
        private static class Attach
        {
            private static void Postfix(PilotDismounted __instance)
            {
                if(__instance.GetComponent<PilotSignalSmoke>()==null)
                    __instance.gameObject.AddComponent<PilotSignalSmoke>();
            }
        }
    }
}
