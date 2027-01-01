using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // Presentation only. No projectile, shockwave, collider or damage component
    // is instantiated here, including when a peer receives its own visual.
    internal static class VcsGrenadeEffects
    {
        const int Count=104;
        sealed class Bank
        {
            internal ParticleSystem System;
            internal Color Tint;
            internal readonly ParticleSystem.Particle[] Puffs=new ParticleSystem.Particle[Count];
        }
        static readonly ConditionalWeakTable<GameObject,Bank> banks=new();
        static Material smoke;

        internal static ParticleSystem Particles(GameObject root,int count,Material material)
        {
            var ps=root.AddComponent<ParticleSystem>();
            ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;
            main.playOnAwake=false;main.loop=false;main.maxParticles=count;
            main.simulationSpace=ParticleSystemSimulationSpace.Local;
            main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var emission=ps.emission;emission.enabled=false;
            var shape=ps.shape;shape.enabled=false;
            var view=ps.GetComponent<ParticleSystemRenderer>();
            view.renderMode=ParticleSystemRenderMode.Billboard;
            view.sharedMaterial=material;
            view.shadowCastingMode=ShadowCastingMode.Off;view.receiveShadows=false;
            view.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            view.sortMode=ParticleSystemSortMode.Distance;
            view.maxParticleSize=6f;
            return ps;
        }

        // A broad opaque center and feathered, irregular edges keep the screen
        // full at eye height without needing hundreds of tiny particles.
        internal static Material Smoke()
        {
            if(smoke)return smoke;
            var shader=Shader.Find("Sprites/Default");
            if(!shader||!shader.isSupported)return DroneLaunchEffects.Smoke();
            const int n=128;
            var pixels=new Color32[n*n];
            for(int y=0;y<n;y++)
            for(int x=0;x<n;x++)
            {
                float a=(x+.5f)*2f/n-1f,b=(y+.5f)*2f/n-1f;
                float noise=.58f*Mathf.PerlinNoise(a*3+9,b*3+7)+.29f*Mathf.PerlinNoise(a*8+9,b*8+6)
                    +.13f*Mathf.PerlinNoise(a*19+25,b*19+21);
                float mask=Mathf.SmoothStep(0,1,(.78f-a*a-b*b+(noise-.5f)*.51f)*1.48f);
                float tint=.79f+noise*.31f;
                pixels[y*n+x]=new Color(tint,tint,tint,mask*(.74f+noise*.26f));
            }
            var texture=new Texture2D(n,n,TextureFormat.RGBA32,true){
                name="VCS / rolling smoke",wrapMode=TextureWrapMode.Clamp,hideFlags=HideFlags.DontSave};
            texture.SetPixels32(pixels);texture.Apply(true,true);
            return smoke=new Material(shader){name="VCS / smoke screen",mainTexture=texture,
                hideFlags=HideFlags.DontSave,renderQueue=(int)RenderQueue.Transparent};
        }

        // Per-cloud RGB only. Keep the shared material, puff density and alpha independent of dye.
        static Color Dye(SmokeTint tint)=>tint switch
        {
            SmokeTint.Red=>new Color(1.30f,.24f,.20f),
            SmokeTint.Green=>new Color(.25f,1.14f,.38f),
            SmokeTint.Purple=>new Color(.85f,.36f,1.30f),
            SmokeTint.Yellow=>new Color(1.34f,1.13f,.20f),
            _=>new Color(.80f,.80f,.80f) // Neutral gray, including legacy and AI screens.
        };
        internal static GameObject Cloud(Vector3 ground,SmokeTint tint)
        {
            var root=new GameObject("VCS / concealment smoke");
            root.transform.position=ground;
            var ps=Particles(root,Count,Smoke());
            ps.Play(false);ps.Pause(false);
            banks.Add(root,new Bank{System=ps,Tint=Dye(tint)});
            return root;
        }

        // Absolute age rather than frame integration. A newly connected client
        // sees a developed bank immediately, and relocation cannot leave a trail.
        internal static void UpdateCloud(GameObject cloud,Vector3 ground,float radius,float opacity,float age)
        {
            if(!cloud||!banks.TryGetValue(cloud,out var bank)||!bank.System)return;
            cloud.transform.position=ground;
            var puffs=bank.Puffs;
            var tint=bank.Tint;
            var sun=RenderSettings.sun;
            float light=sun&&sun.enabled?Mathf.Lerp(.48f,1f,
                Mathf.Clamp01(-sun.transform.forward.y*2f*sun.intensity)):.91f;
            float lift=Mathf.Min(2f,radius*.46f);
            float fade=Mathf.Clamp01(opacity);
            for(int i=0;i<Count;i++)
            {
                // Three overlapping, slowly folding layers. The first is a
                // low continuous bank. The others swell and lift over its top.
                bool low=i<42;
                float seed=i*2.399963f;
                float cycle=Mathf.Repeat(i*.7548777f+age*(low?.053f:.091f),1f);
                float swell=Mathf.Sin(cycle*Mathf.PI);
                float spin=seed+age*.042f+.083f*Mathf.Sin(age*.87f+seed);
                float height=low?-.11f+.1f*Mathf.Sin(seed+age*.66f):
                    -.17f+.88f*cycle+.055f*Mathf.Cos(seed*2f+age);
                float reach=Mathf.Sqrt(Mathf.Repeat(.15f+i*.41421356f,1f));
                float spread=low?.73f:.72f*Mathf.Sqrt(1-height*height);
                float r=radius*reach*(spread+.034f*Mathf.Sin(age*.74f+seed*3f));
                float shade=light*(.67f+.21f*height+.049f*Mathf.Cos(seed+age*.59f));
                float alpha=fade*(low?.86f:.76f*Mathf.Min(1f,3.8f*swell));
                ref var p=ref puffs[i];
                p.position=new Vector3(r*Mathf.Cos(spin),lift+radius*height,r*Mathf.Sin(spin));
                p.startSize=radius*(.75f+.09f*Mathf.Cos(seed)+.14f*swell);
                p.rotation=seed*57.3f+age*7f*((i&1)==0?1f:-1f);
                p.startColor=new Color(shade*tint.r,shade*tint.g,shade*tint.b,alpha);
                p.startLifetime=p.remainingLifetime=30f;
            }
            bank.System.SetParticles(puffs,Count);
        }

        static AudioClip Clip(MissileDefinition definition)
        {
            var missile=definition&&definition.unitPrefab?definition.unitPrefab.GetComponent<Missile>():null;
            if(!missile)return null;
            var clip=F.Get<AudioClip>(missile,"nearbyDetonationClip");
            if(clip)return clip;
            var warhead=F.Get<object>(missile,"warhead");
            var fx=warhead==null?null:F.Get<GameObject>(warhead,"terrainEffect");
            if(fx)foreach(var audio in fx.GetComponentsInChildren<AudioSource>(true))
                if(audio.clip)return audio.clip;
            return null;
        }

        static void Report(GameObject root,Vector3 origin)
        {
            var clip=Clip(InfantryProjectiles.LightRocket)??Clip(InfantryProjectiles.Mortar);
            if(!clip)return;
            float distance=FieldAudio.TryListenerPosition(out var ear)?Vector3.Distance(origin,ear):0;
            if(distance>550f)return;
            var audio=root.AddComponent<AudioSource>();
            audio.playOnAwake=false;audio.outputAudioMixerGroup=FieldAudio.Effects(true);
            audio.clip=clip;audio.spatialBlend=1;audio.dopplerLevel=0;
            audio.minDistance=10f;audio.maxDistance=550f;audio.volume=.86f;
            audio.rolloffMode=AudioRolloffMode.Logarithmic;
            audio.pitch=1.19f;audio.PlayDelayed(distance/343f);
        }

        static ParticleSystem Burst(GameObject root,bool fragments)
        {
            var obj=new GameObject(fragments?"Hot fragments":"Ground dust");
            obj.transform.SetParent(root.transform,false);
            var ps=Particles(obj,40,fragments?DroneLaunchEffects.Smoke():Smoke());
            if(fragments)
            {
                var view=obj.GetComponent<ParticleSystemRenderer>();
                view.renderMode=ParticleSystemRenderMode.Stretch;
                view.velocityScale=.019f;view.lengthScale=1.6f;
                var main=ps.main;main.gravityModifier=1;
            }
            var growth=ps.sizeOverLifetime;growth.enabled=true;
            growth.size=new ParticleSystem.MinMaxCurve(1f,AnimationCurve.EaseInOut(0,1f,1,fragments?.12f:4.1f));
            var color=ps.colorOverLifetime;color.enabled=true;
            var tint=new Gradient();
            tint.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.54f,.41f),new GradientAlphaKey(0,1)});
            color.color=tint;ps.Play(false);
            return ps;
        }

        internal static void Blast(Vector3 position)
        {
            var root=new GameObject("VCS / fragmentation");
            root.transform.SetParent(Datum.origin,false);
            root.transform.position=position+Vector3.up*.12f;
            Object.Destroy(root,8f);
            // URP may add a component depending on Light. Retire the entire
            // flash together so the dust's longer lifetime never holds it on.
            var flashObject=new GameObject("VCS / fragmentation flash");
            flashObject.transform.SetParent(root.transform,false);
            var light=flashObject.AddComponent<Light>();
            light.type=LightType.Point;light.shadows=LightShadows.None;
            light.color=new Color(1,.71f,.39f);light.intensity=9;light.range=9;
            Object.Destroy(flashObject,.071f);
            var dust=Burst(root,false);var streaks=Burst(root,true);
            // Keep presentation local and independent of Unity's gameplay RNG.
            var random=new System.Random(unchecked((int)(position.x*109+position.z*383)));
            float Next()=>(float)random.NextDouble();
            for(int i=0;i<32;i++)
            {
                float theta=i*2.399963f;
                var axis=new Vector3(Mathf.Cos(theta),.035f+Next()*.64f,Mathf.Sin(theta));
                streaks.Emit(new ParticleSystem.EmitParams{velocity=axis*(10+Next()*23),
                    startSize=.055f+Next()*.075f,startLifetime=.055f+Next()*.15f,
                    startColor=new Color(1,.69f+Next()*.25f,.31f,1)},1);
                bool flash=i<7;
                float value=.29f+Next()*.26f;
                dust.Emit(new ParticleSystem.EmitParams{velocity=axis*(flash?3f:1.2f+Next()*2.2f),
                    startSize=flash?.91f:.63f+Next()*.56f,rotation=Next()*360,
                    startLifetime=flash?.115f:1.2f+Next()*1.7f,
                    startColor=flash?new Color(1,.78f,.36f,.96f):new Color(value,value*.92f,value*.81f,.81f)},1);
            }
            Report(root,position);
        }
    }
}
