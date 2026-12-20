using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal sealed class DroneLaunchEffects
    {
        private static Material smokeMaterial;
        private readonly ParticleSystem exhaust;
        private readonly AudioSource launch, motor;
        private bool launchSeen;

        internal DroneLaunchEffects(Transform parent)
        {
            var plume=new GameObject("Booster exhaust");
            plume.SetActive(false);
            plume.transform.SetParent(parent,false);
            plume.transform.localPosition=Vector3.back*.9f;
            plume.transform.localRotation=Quaternion.Euler(0,180f,0);
            exhaust=plume.AddComponent<ParticleSystem>();
            var main=exhaust.main;
            main.playOnAwake=false;
            main.loop=true;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.startLifetime=new ParticleSystem.MinMaxCurve(.72f,1.60f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(7.3f,16.5f);
            main.startSize=new ParticleSystem.MinMaxCurve(.19f,.41f);
            main.startColor=new ParticleSystem.MinMaxGradient(new Color(.94f,.95f,.98f,.79f),new Color(.74f,.77f,.82f,.94f));
            main.maxParticles=132;
            var emissions=exhaust.emission;
            emissions.rateOverTime=103f;
            var shape=exhaust.shape;
            shape.shapeType=ParticleSystemShapeType.Cone;
            shape.angle=8;
            shape.radius=.072f;
            var life=exhaust.colorOverLifetime;
            life.enabled=true;
            var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(new Color(1f,.77f,.49f),0),new GradientColorKey(Color.white,.16f),new GradientColorKey(new Color(.60f,.65f,.70f),1)},
                new[]{new GradientAlphaKey(.93f,0),new GradientAlphaKey(.54f,.50f),new GradientAlphaKey(0,1)});
            life.color=gradient;
            var size=exhaust.sizeOverLifetime;
            size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.EaseInOut(0,.76f,1,4.4f));
            var renderer=plume.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial=Smoke();
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            plume.SetActive(true);

            launch=Source(parent,"Booster ignition",RecordingBank.Pick(Recording.Ignition),.3f,210f);
            launch.minDistance=6f;
            motor=Source(parent,"Pusher motor",RecordingBank.Pick(Recording.Pusher),0,100f);
            motor.loop=true;
        }

        internal bool Emitting=>exhaust.isEmitting;

        internal void Update(float age,float speed,bool powered)
        {
            if(powered&&!launchSeen&&age>0)
            {
                launchSeen=true;
                if(age<DronePresentation.BoosterTime)
                {
                    exhaust.Play(true);
                    if(launch.clip==null)launch.clip=RecordingBank.Pick(Recording.Ignition);
                    launch.volume=.3f*Plugin.EquipmentGain.Value;
                    if(age<.46f&&launch.clip!=null)launch.Play();
                }
            }
            if((!powered||age>=DronePresentation.BoosterTime)&&exhaust.isEmitting)
                exhaust.Stop(true,ParticleSystemStopBehavior.StopEmitting);
            if(age<.66f)return;
            if(motor.clip==null)motor.clip=RecordingBank.Pick(Recording.Pusher);
            if(motor.clip==null)return;
            if(!motor.isPlaying)motor.Play();
            motor.volume=Plugin.EquipmentGain.Value*Mathf.SmoothStep(0,Mathf.Lerp(.165f,.37f,Mathf.InverseLerp(22f,135f,speed)),Mathf.InverseLerp(.66f,1.72f,age));
            motor.pitch=Mathf.Lerp(motor.pitch,Mathf.Lerp(.81f,1.21f,Mathf.InverseLerp(0,135f,speed)),Mathf.Min(1,Time.deltaTime*5f));
        }

        private static AudioSource Source(Transform parent,string name,AudioClip clip,float volume,float distance)
        {
            var go=new GameObject(name);
            go.transform.SetParent(parent,false);
            var source=go.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.outputAudioMixerGroup=FieldAudio.Effects();
            source.clip=clip;
            source.spatialBlend=1;
            source.dopplerLevel=.22f;
            source.rolloffMode=AudioRolloffMode.Linear;
            source.minDistance=2f;
            source.maxDistance=distance;
            source.volume=volume;
            return source;
        }

        internal static Material Smoke()
        {
            if(smokeMaterial!=null)return smokeMaterial;
            var shader=Shader.Find("Sprites/Default");
            if(shader==null)return null;
            const int size=32;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)
            for(int x=0;x<size;x++)
            {
                var p=new Vector2((x+.5f)/size*2-1,(y+.5f)/size*2-1);
                float noise=Mathf.PerlinNoise(x*.22f,y*.22f)*.33f;
                float alpha=Mathf.Pow(Mathf.Clamp01(1-p.sqrMagnitude-noise),1.65f);
                pixels[y*size+x]=new Color32(255,255,255,(byte)(alpha*255));
            }
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            return smokeMaterial=new Material(shader){name="Recon booster vapor",mainTexture=texture,renderQueue=3000};
        }
    }
}
