using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Fictional game morale event; the cloud is presentation only. The existing
    // squad movement/cover system remains responsible for navigation.
    internal sealed class SquadMorale
    {
        private int lastAlive=-1;
        private bool consumed;
        internal static bool BelowThreshold(int alive,int total)=>alive>0&&total>0&&alive*5<total*3;
        internal bool Observe(int alive,int total,bool directCombat)
        {
            bool lost=lastAlive>=0&&alive<lastAlive;
            lastAlive=alive;
            if(!BelowThreshold(alive,total)){consumed=false;return false;}
            if(!lost||!directCombat||consumed)return false;
            consumed=true;
            return true;
        }
    }

    internal sealed class MoraleCloud : MonoBehaviour
    {
        internal const byte PacketKind=47;
        private static Material shared;
        private GlobalPosition point;
        private ParticleSystem particles;
        private float until,stop;
        private bool stopped;
        internal static void Emit(Squad squad)
        {
            var at=squad.transform.position.ToGlobalPosition();
            try{Show(at);}catch(Exception e){Plugin.Log.LogWarning("Morale visual unavailable: "+e.Message);}
            var data=new byte[12];
            Buffer.BlockCopy(BitConverter.GetBytes(at.x),0,data,0,4);
            Buffer.BlockCopy(BitConverter.GetBytes(at.y),0,data,4,4);
            Buffer.BlockCopy(BitConverter.GetBytes(at.z),0,data,8,4);
            SquadNet.BroadcastAuthenticated(PacketKind,data);
        }
        internal static bool Decode(byte[] data,out GlobalPosition at)
        {
            at=default;
            if(data==null||data.Length!=12)return false;
            float x=BitConverter.ToSingle(data,0),y=BitConverter.ToSingle(data,4),z=BitConverter.ToSingle(data,8);
            if(float.IsNaN(x)||float.IsNaN(y)||float.IsNaN(z)||float.IsInfinity(x)||float.IsInfinity(y)||float.IsInfinity(z)||
               Mathf.Abs(x)>1000000||Mathf.Abs(y)>1000000||Mathf.Abs(z)>1000000)return false;
            at=new GlobalPosition(x,y,z);return true;
        }
        internal static void Receive(byte[] data)
        {if(Decode(data,out var at))Show(at);}
        internal static void Show(GlobalPosition at)
        {
            if(GameManager.IsHeadless||!MissionManager.IsRunning||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            var mat=Material();if(mat==null)return;
            var cloud=new GameObject("NOInfantry white morale smoke");
            var effect=cloud.AddComponent<MoraleCloud>();
            effect.point=at;effect.transform.position=at.ToLocalPosition()+Vector3.up*.25f;
            effect.until=Time.time+16f;effect.stop=Time.time+5f;
            var p=cloud.AddComponent<ParticleSystem>();effect.particles=p;
            p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=p.main;main.loop=true;main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.maxParticles=110;main.startLifetime=new ParticleSystem.MinMaxCurve(8f,10f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(.25f,.9f);main.startSize=new ParticleSystem.MinMaxCurve(1.7f,3.8f);
            main.startColor=new Color(.91f,.93f,.95f,.48f);main.startRotation=new ParticleSystem.MinMaxCurve(-3.14f,3.14f);
            var emission=p.emission;emission.rateOverTime=16f;
            var shape=p.shape;shape.enabled=true;shape.shapeType=ParticleSystemShapeType.Sphere;shape.radius=.6f;
            var size=p.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1f,AnimationCurve.EaseInOut(0,.35f,1,1.8f));
            var color=p.colorOverLifetime;color.enabled=true;
            var fade=new Gradient();fade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(1,.12f),new GradientAlphaKey(.65f,.7f),new GradientAlphaKey(0,1)});
            color.color=fade;
            var view=cloud.GetComponent<ParticleSystemRenderer>();view.sharedMaterial=mat;view.renderMode=ParticleSystemRenderMode.Billboard;
            view.shadowCastingMode=ShadowCastingMode.Off;view.receiveShadows=false;
            p.Play();
        }
        private static Material Material()
        {
            if(shared!=null)return shared;
            var shader=Shader.Find("Sprites/Default");if(shader==null)return null;
            var tex=new Texture2D(64,64,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
            var pixels=new Color32[64*64];
            for(int y=0;y<64;y++)for(int x=0;x<64;x++)
            {
                float dx=(x-31.5f)/31.5f,dy=(y-31.5f)/31.5f;
                float noise=Mathf.PerlinNoise(x*.11f+3,y*.11f+7)*.18f;
                byte alpha=(byte)(220*Mathf.Pow(Mathf.Clamp01(1.08f-dx*dx-dy*dy-noise),2f));
                pixels[y*64+x]=new Color32(255,255,255,alpha);
            }
            tex.SetPixels32(pixels);tex.Apply(false,true);
            return shared=new Material(shader){name="NOInfantry white morale cloud",mainTexture=tex,renderQueue=3000};
        }
        private void Update()
        {
            if(!MissionManager.IsRunning||Time.time>=until){Destroy(gameObject);return;}
            transform.position=point.ToLocalPosition()+Vector3.up*.25f;
            if(!stopped&&Time.time>=stop){stopped=true;particles.Stop(true,ParticleSystemStopBehavior.StopEmitting);}
        }
    }
}
