using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal sealed partial class FpvSquad
    {
        internal sealed class View
        {
            static AudioClip whine;
            readonly GameObject root;
            readonly Transform[] blades=new Transform[4];
            readonly Transform frame;
            readonly AudioSource motor;
            float spin;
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
            internal View()
            {
                root=new GameObject("NOInfantry / FPV");
                frame=DroneModel.Part("Airframe",root.transform,Vector3.zero,"VCS FPV body",Body);
                for(int i=0;i<4;i++)
                    blades[i]=DroneModel.Part("Tri-blade",frame,Hub(i)+Vector3.up*.03f,"VCS FPV rotor",Rotor);
                motor=root.AddComponent<AudioSource>();motor.loop=true;motor.playOnAwake=false;
                motor.clip=Sound();motor.spatialBlend=1;motor.minDistance=2;motor.maxDistance=85;
                motor.dopplerLevel=.55f;motor.volume=0;
            }
            static Vector3 Hub(int i)=>new Vector3((i%2==0?1:-1)*.178f,.022f,(i<2?1:-1)*.151f);
            static void Body(MeshBuild m)
            {
                void Box(float x,float y,float z,float a,float b,float c,int paint)=>m.Box(new Vector3(x,y,z),new Vector3(a,b,c),paint);
                Box(0,-.025f,0,.096f,.009f,.235f,4);Box(0,.026f,0,.094f,.008f,.213f,10);
                Box(0,0,0,.077f,.042f,.151f,2);
                for(int i=0;i<4;i++)
                {
                    Vector3 hub=Hub(i),foot=hub-Vector3.up*.043f;
                    var post=new Vector3(hub.x*.225f,-.023f,hub.z*.55f);
                    m.Cylinder(post,post+Vector3.up*.054f,.005f,5,8);
                    m.Box(foot*.5f-Vector3.up*.009f,new Vector3(.024f,.014f,.25f),4,
                        Quaternion.LookRotation(new Vector3(hub.x,0,hub.z)));
                    m.Cylinder(foot,hub,.023f,10,12);
                    m.Cylinder(hub-Vector3.up*.012f,hub-Vector3.up*.004f,.024f,i<2?6:1,12);
                    m.Cylinder(hub,hub+Vector3.up*.04f,.007f,5,8);
                }
                Box(0,.055f,-.016f,.078f,.051f,.146f,3);
                for(int side=-1;side<=1;side+=2)
                {
                    Box(0,.056f,side*.039f-.015f,.081f,.056f,.016f,4);
                    var tip=new Vector3(.078f*side,.106f,-.172f);
                    m.Cylinder(new Vector3(.034f*side,0,-.086f),tip,.003f,4,7);
                    m.Cylinder(tip,tip+Vector3.up*.027f,.009f,10,9);
                    var lens=new Vector3(.021f*side,0,.092f);
                    m.Cylinder(lens,lens+Vector3.forward*.039f,.019f,4,14);
                    m.Cylinder(lens+Vector3.forward*.039f,lens+Vector3.forward*.041f,.014f,side==1?7:12,14);
                }
                m.Cylinder(new Vector3(0,-.072f,-.13f),new Vector3(0,-.072f,.104f),.048f,2,16);
                m.Cylinder(new Vector3(0,-.072f,.076f),new Vector3(0,-.072f,.089f),.049f,6,16);
                Box(0,-.073f,0,.099f,.097f,.026f,4);
            }
            static void Rotor(MeshBuild m)
            {
                for(int i=0;i<3;i++)
                {
                    var q=Quaternion.Euler(0,i*120,0);
                    m.Box(q*new Vector3(.061f,0,0),new Vector3(.126f,.003f,.019f),4,q*Quaternion.Euler(12,0,0));
                    m.Box(q*new Vector3(.119f,0,0),new Vector3(.008f,.004f,.019f),1,q*Quaternion.Euler(12,0,0));
                }
            }
            internal void Update(GlobalPosition position,Quaternion rotation,float motorLevel,bool riding)
            {
                if(!root)return;
                root.transform.SetPositionAndRotation(position.ToLocalPosition(),rotation);
                if(frame.gameObject.activeSelf==riding)frame.gameObject.SetActive(!riding);
                float load=Mathf.Clamp01(Mathf.Abs(motorLevel)/32);
                spin=(spin+(1230+load*1940)*Time.deltaTime)%360;
                if(!riding)
                    for(int i=0;i<4;i++)blades[i].localRotation=Quaternion.Euler(0,(i==0||i==3?spin:-spin)+i*24,0);
                motor.pitch=.84f+load*.85f;
                motor.spatialBlend=riding?0:1;motor.volume=(riding?.092f:.44f)*Mathf.Clamp01(load*5+.05f);
                if(!motor.isPlaying&&Time.timeScale>0)motor.Play();
            }
            internal void Dispose(){if(root)Object.Destroy(root);}
            internal static void Clear(){if(whine)Object.Destroy(whine);whine=null;}
        }
    }
}
