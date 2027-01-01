using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal sealed partial class FpvSquad
    {
        internal sealed class View
        {
            static AudioClip whine,pusher;
            readonly GameObject root;
            readonly Transform[] blades;
            readonly Transform frame;
            readonly Renderer nearQuad;
            readonly AudioSource motor;
            readonly FpvWingArt wing;
            float spin,running,checkDistance;
            bool audible=true;
            static AudioClip Sound()
            {
                if(whine)return whine;
                const int hz=24000;
                var pcm=new float[hz];
                for(int i=0;i<hz;i++)
                {
                    float t=i*(2*Mathf.PI/hz);
                    float r=0;
                    foreach(int h in harmonics)
                    {
                        float a=h*t+.15f*Mathf.Sin(7*t);
                        r+=.104f*Mathf.Sin(a)+.045f*Mathf.Sin(2*a)+.035f*Mathf.Sin(3*a)+.014f*Mathf.Sin(6*a);
                    }
                    pcm[i]=r;
                }
                whine=AudioClip.Create("FPV / four motors",hz,1,hz,false);
                whine.SetData(pcm,0);
                return whine;
            }
            static readonly int[] harmonics={213,218,222,229};
            // Separate single-motor sound. Integer periods keep the two-blade
            // pulse and the higher winding tone phase continuous at the loop.
            static AudioClip PusherSound()
            {
                if(pusher)return pusher;
                const int hz=24000;
                var samples=new float[hz];
                var rng=new System.Random(8231);
                float slow=0,fast=0;
                for(int i=0;i<samples.Length;i++)
                {
                    float t=i*(2*Mathf.PI/hz);
                    float phase=91*t+.16f*Mathf.Sin(3*t)+.065f*Mathf.Sin(11*t);
                    float blade=phase*2;
                    float noise=(float)rng.NextDouble()*2-1;
                    slow+=.08f*(noise-slow);
                    fast+=.52f*(noise-fast);
                    float air=(fast-slow)*(.078f+.044f*Mathf.Sin(blade));
                    float motor=.063f*Mathf.Sin(phase)+.187f*Mathf.Sin(blade)+.071f*Mathf.Sin(blade*2)+
                        .044f*Mathf.Sin(blade*3+.4f)+.030f*Mathf.Sin(blade*5)+.028f*Mathf.Sin(13*phase);
                    samples[i]=motor+air*Mathf.Clamp01(Mathf.Min(i,hz-i)/256f);
                }
                pusher=AudioClip.Create("Kestrel / pusher and prop wash",hz,1,hz,false);
                pusher.SetData(samples,0);
                return pusher;
            }
            internal static void Preview(Transform parent,bool fixedWing=false)
            {
                if(fixedWing){new FpvWingArt(parent,true);return;}
                var body=FpvQuadArt.Create(parent);
                body.name=ReconDroneAirframe.PreviewName;
            }
            internal View(bool fixedWing=false)
            {
                root=new GameObject(fixedWing?"NOInfantry / Kestrel":"NOInfantry / FPV");
                if(fixedWing)
                {
                    wing=new FpvWingArt(root.transform,false);
                    frame=wing.Frame;
                }
                else
                {
                    blades=new Transform[4];
                    frame=FpvQuadArt.Create(root.transform,true);
                    for(int i=0;i<4;i++)blades[i]=frame.Find("Rotor "+i);
                    nearQuad=blades[0].GetComponent<MeshRenderer>();
                }
                motor=root.AddComponent<AudioSource>();motor.loop=true;motor.playOnAwake=false;
                motor.spatialBlend=1;motor.minDistance=fixedWing?5:2;motor.maxDistance=fixedWing?220:85;
                motor.dopplerLevel=fixedWing?.80f:.55f;motor.volume=0;
                motor.velocityUpdateMode=AudioVelocityUpdateMode.Dynamic;
            }
            internal void Update(GlobalPosition position,Quaternion rotation,float motorLevel,bool riding)
            {
                if(!root)return;
                var local=position.ToLocalPosition();
                root.transform.SetPositionAndRotation(local,rotation);
                if(frame.gameObject.activeSelf==riding)frame.gameObject.SetActive(!riding);
                float load=Mathf.Clamp01(Mathf.Abs(motorLevel)/32);
                float dt=Time.deltaTime;
                running=wing==null?load:Mathf.Lerp(running,load,1-Mathf.Exp(-11*dt));
                spin=(spin+(wing==null?1230+load*1940:530+running*2350)*dt)%360;
                if(!riding)
                {
                    if(wing!=null)wing.Animate(rotation,spin,dt);
                    else if(nearQuad.isVisible)
                        for(int i=0;i<4;i++)blades[i].localRotation=Quaternion.Euler(0,(i==0||i==3?spin:-spin)+i*24,0);
                }
                // Log rolloff never reaches silence on its own. Don't let
                // distant drone loops consume voices across the whole map.
                if(!riding&&Time.unscaledTime>=checkDistance)
                {
                    checkDistance=Time.unscaledTime+.15f;
                    var camera=CameraStateManager.i;
                    float range=motor.maxDistance+(audible?15:0);
                    audible=!camera||!camera.mainCamera||(camera.mainCamera.transform.position-local).sqrMagnitude<range*range;
                }
                if(!riding&&!audible||Time.timeScale<=0)
                {
                    if(motor.isPlaying)motor.Stop();
                    motor.volume=0;
                    return;
                }
                if(!motor.clip)motor.clip=wing==null?Sound():PusherSound();
                motor.pitch=wing==null?.84f+load*.85f:.72f+running*.77f;
                motor.spatialBlend=riding?0:1;
                float volume=wing==null?(riding?.092f:.44f)*Mathf.Clamp01(load*5+.05f):
                    (riding?.125f:.74f)*(.18f+.82f*running);
                motor.volume=Mathf.MoveTowards(motor.volume,volume,dt*4);
                if(!motor.isPlaying)motor.Play();
            }
            internal void Dispose(){if(root)Object.Destroy(root);}
            internal static void Clear()
            {
                if(whine)Object.Destroy(whine);whine=null;
                if(pusher)Object.Destroy(pusher);pusher=null;
            }
        }
    }
}
