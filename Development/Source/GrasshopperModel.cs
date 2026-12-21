using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal sealed class GrasshopperModel : MonoBehaviour
    {
        private const float FoldedAngle=77f;
        [SerializeField] private Transform leftWing,rightWing,gear,fan,chute,extractor,canopyPack;
        [SerializeField] private Transform[] wheels,risers;
        private AudioSource engine;
        private float rotorAngle;
        private static Material dustMaterial;

        internal static GrasshopperModel Create(Transform parent)
        {
            var shell=Part("Grasshopper cargo glider",parent,Vector3.zero,"Grasshopper contoured plywood hull",Hull);
            var model=shell.gameObject.AddComponent<GrasshopperModel>();
            model.leftWing=Wing(shell,-1);
            model.rightWing=Wing(shell,1);
            model.gear=new GameObject("Retracting launch wheels").transform;
            model.gear.SetParent(shell,false);
            model.wheels=new Transform[4];
            for(int i=0;i<model.wheels.Length;i++)
            {
                var at=new Vector3(i%2==0?-.204f:.204f,-.236f,i<2?.37f:-.43f);
                model.wheels[i]=Part("Launch roller",model.gear,at,"Grasshopper protected roller",b=>
                {
                    b.Cylinder(Vector3.left*.028f,Vector3.right*.028f,.086f,2,20);
                    b.Cylinder(Vector3.left*.037f,Vector3.right*.037f,.045f,6,12);
                    b.Box(new Vector3(.039f,0,0),new Vector3(.007f,.062f,.014f),9);
                    b.Box(new Vector3(-.039f,0,0),new Vector3(.007f,.062f,.014f),9);
                });
            }
            model.fan=Part("Intake rotor",shell,new Vector3(0,.27f,.215f),"Grasshopper turbine fan",b=>
            {
                b.Cylinder(Vector3.zero,Vector3.forward*.02f,.025f,10,12);
                for(int i=0;i<9;i++)
                {
                    var q=Quaternion.Euler(0,0,i*40f);
                    b.Box(q*new Vector3(.044f,0,0),new Vector3(.052f,.012f,.008f),6,q);
                }
            });
            model.canopyPack=Part("Stowed recovery pack",shell,new Vector3(0,0,-.897f),
                "Grasshopper folded parachute",AirframeDetail.Pack);
            model.chute=Canopy(shell);
            model.chute.gameObject.SetActive(false);
            model.extractor=Canopy(shell);
            model.extractor.name="Extractor parachute";
            model.extractor.gameObject.SetActive(false);
            model.risers=new Transform[8];
            for(int i=0;i<model.risers.Length;i++)
                model.risers[i]=Part("Parachute suspension line",shell,Vector3.zero,"Grasshopper parachute riser",
                    b=>b.Cylinder(Vector3.zero,Vector3.forward,.007f,11,5));
            model.Stowed(0);
            return model;
        }

        private static Transform Part(string name,Transform parent,Vector3 at,string mesh,System.Action<MeshBuild> make)
            =>ModelAssets.MeshObject(name,parent,at,ModelAssets.Get(mesh,make)).transform;

        private static void Hull(MeshBuild b)
        {
            AirframeDetail.SupplyCradle(b);
            // Plywood fairing with chamfered sections, a padded belly and contrasting access bands.
            Vector3 Section(int i,float z,float x,float y)
            {
                const float cut=.70f;
                return i switch
                {
                    0=>new Vector3(x*cut,y,z),1=>new Vector3(x,y*cut,z),
                    2=>new Vector3(x,-y*cut,z),3=>new Vector3(x*cut,-y,z),
                    4=>new Vector3(-x*cut,-y,z),5=>new Vector3(-x,-y*cut,z),
                    6=>new Vector3(-x,y*cut,z),_=>new Vector3(-x*cut,y,z)
                };
            }
            float[] z={-.89f,-.66f,-.49f,.52f,.70f,.84f};
            float[] w={.14f,.22f,.254f,.254f,.222f,.161f};
            float[] h={.105f,.155f,.202f,.202f,.174f,.106f};
            for(int ring=0;ring<z.Length-1;ring++)
            for(int i=0;i<8;i++)
            {
                int j=(i+1)%8;
                int paint=ring==0?1:12;
                b.Quad(Section(j,z[ring],w[ring],h[ring]),Section(i,z[ring],w[ring],h[ring]),
                    Section(i,z[ring+1],w[ring+1],h[ring+1]),Section(j,z[ring+1],w[ring+1],h[ring+1]),paint);
            }
            for(int i=0;i<8;i++)
            {
                int j=(i+1)%8;
                b.Tri(new Vector3(0,0,z[0]),Section(i,z[0],w[0],h[0]),Section(j,z[0],w[0],h[0]),1);
                b.Tri(new Vector3(0,0,z[5]),Section(j,z[5],w[5],h[5]),Section(i,z[5],w[5],h[5]),12);
            }
            foreach(float side in new[]{-1f,1f})
            {
                float x=.23f*side;
                b.Box(new Vector3(x,-.169f,-.02f),new Vector3(.065f,.052f,1.31f),1);
                b.Box(new Vector3(side*.16f,-.09f,-.73f),new Vector3(.50f,.032f,.30f),5,
                    Quaternion.Euler(0,18f*side,0));
                b.Box(new Vector3(side*.366f,.036f,-.84f),new Vector3(.035f,.258f,.23f),1,
                    Quaternion.Euler(-22f,0,-12f*side));
            }
            foreach(float at in new[]{-.365f,.36f})
            {
                b.Box(new Vector3(0,.206f,at),new Vector3(.41f,.024f,.038f),11);
                b.Box(new Vector3(0,-.203f,at),new Vector3(.41f,.023f,.038f),11);
            }
            b.Box(new Vector3(0,.216f,.478f),new Vector3(.263f,.072f,.193f),5);
            b.Box(new Vector3(0,.255f,.478f),new Vector3(.143f,.012f,.098f),8);
            b.Box(new Vector3(0,-.189f,.04f),new Vector3(.35f,.07f,.88f),1);
            var inlet=new Vector3(0,.27f,.17f);
            var outlet=new Vector3(0,.27f,-.78f);
            b.Frustum(inlet,outlet,.112f,.09f,2,24);
            b.Cylinder(inlet+Vector3.forward*.007f,inlet+Vector3.forward*.037f,.105f,6,24);
            b.Cylinder(inlet+Vector3.forward*.038f,inlet+Vector3.forward*.039f,.080f,15,20);
            b.Cylinder(outlet,outlet+Vector3.back*.137f,.079f,10,20);
            b.Cylinder(outlet+Vector3.back*.139f,outlet+Vector3.back*.140f,.062f,15,20);
            for(int i=0;i<6;i++)b.Box(new Vector3(.103f,.27f,-.08f-i*.068f),new Vector3(.023f,.057f,.029f),3,
                Quaternion.Euler(0,26f,0));
        }

        private static Transform Wing(Transform parent,int side)
        {
            return Part(side<0?"Left folding wing":"Right folding wing",parent,new Vector3(.222f*side,.105f,.19f),
                "Grasshopper swept wing "+side,b=>
                {
                    Vector3[] root={new Vector3(.02f*side,0,.235f),new Vector3(1.34f*side,.045f,.017f),
                        new Vector3(1.31f*side,.042f,-.184f),new Vector3(.54f*side,0,-.332f),new Vector3(.024f*side,0,-.398f)};
                    var upper=Vector3.up*.030f;
                    for(int i=1;i<root.Length-1;i++)
                    {
                        Face(b,root[0]+upper,root[i]+upper,root[i+1]+upper,side,5);
                        Face(b,root[0],root[i+1],root[i],side,1);
                    }
                    for(int i=0;i<root.Length;i++)
                    {
                        int j=(i+1)%root.Length;
                        b.Quad(root[i],root[j],root[j]+upper,root[i]+upper,10);
                        b.Quad(root[i]+upper,root[j]+upper,root[j],root[i],10);
                    }
                    b.Cylinder(new Vector3(.054f*side,.015f,-.29f),new Vector3(.054f*side,.015f,.16f),.04f,2,12);
                    b.Box(new Vector3(.91f*side,.062f,-.22f),new Vector3(.63f,.021f,.078f),1,
                        Quaternion.Euler(0,-12f*side,0));
                    b.Box(new Vector3(1.215f*side,.073f,-.06f),new Vector3(.15f,.009f,.190f),9);
                    b.Box(new Vector3(.73f*side,.049f,-.092f),new Vector3(.038f,.009f,.273f),13);
                });
        }

        private static void Face(MeshBuild b,Vector3 a,Vector3 v,Vector3 w,int sign,int paint)
        {
            if(sign<0)b.Tri(a,w,v,paint);
            else b.Tri(a,v,w,paint);
        }

        internal static Transform Canopy(Transform parent)
        {
            var fabric=Part("Supply cargo parachute",parent,Vector3.zero,"Grasshopper stitched cargo canopy",b=>
            {
                const int panels=36, rings=8;
                Vector3 Sample(int i,int r)
                {
                    float angle=i*2f*Mathf.PI/panels;
                    float t=(float)r/rings;
                    float ea=Mathf.Sin(t*Mathf.PI*.5f);
                    return new Vector3(Mathf.Sin(angle)*1.70f*ea,Mathf.Cos(t*Mathf.PI*.5f)*.96f+
                        (r==rings&&i%2==0?-.058f:0f),Mathf.Cos(angle)*1.70f*ea);
                }
                for(int i=0;i<panels;i++)
                for(int r=0;r<rings;r++)
                {
                    var a=Sample(i,r);var c=Sample(i+1,r+1);
                    var next=Sample(i+1,r);var low=Sample(i,r+1);
                    int fabric=i/4%2==0?9:13;
                    b.Quad(a,next,c,low,fabric);
                    b.Quad(low,c,next,a,fabric);
                    if(i%4==0)b.Cylinder(a+Vector3.up*.008f,low+Vector3.up*.008f,.006f,12,6);
                }
            });fabric.GetComponent<MeshRenderer>().sharedMaterial=ModelAssets.FabricMaterial;return fabric;
        }

        internal void Stowed(float distance)
        {
            if(canopyPack!=null){canopyPack.gameObject.SetActive(true);canopyPack.localScale=Vector3.one;}
            SetWings(0f);
            foreach(var wheel in wheels)wheel.localRotation=Quaternion.Euler(distance*671f,0,0);
            foreach(var riser in risers)riser.gameObject.SetActive(false);
        }
        internal void PylonStowed() { Stowed(0f); gear.gameObject.SetActive(false); }
        private void SetWings(float spread)
        {
            float fold=Mathf.Lerp(FoldedAngle,0f,spread);
            leftWing.localRotation=Quaternion.Euler(0,-fold,0);
            rightWing.localRotation=Quaternion.Euler(0,fold,0);
            gear.localScale=new Vector3(1f,Mathf.Lerp(1f,.05f,spread),1f);
            gear.gameObject.SetActive(spread<.995f);
        }

        private bool canopyHeard,lockHeard;
        internal void Airborne(float age,float terminal,float jetEnd,Vector3 heading)
        {
            float spread=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.47f,1.63f,age));
            SetWings(spread);
            if(spread>.93f&&!lockHeard)
            {
                lockHeard=true;
                if(age<1.88f)FieldAudio.Play(Recording.Latch,transform.position,FieldAudio.Bus.Hardware,.37f,46f,.81f,.07f);
            }
            float jet=spread*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(jetEnd-.55f,jetEnd+.1f,age)));
            if(engine==null&&jet>.01f)engine=GrasshopperAudio.Engine(transform);
            if(engine!=null)
            {
                engine.volume=.46f*jet*Plugin.EquipmentGain.Value;
                engine.pitch=Mathf.Lerp(.70f,.94f,jet);
                if(jet>.01f&&!engine.isPlaying)engine.Play();
                else if(jet<=.01f&&engine.isPlaying)engine.Stop();
            }
            rotorAngle=Mathf.Repeat(rotorAngle+Time.deltaTime*2100f*jet,360f);
            fan.localRotation=Quaternion.Euler(0,0,rotorAngle);
            float since=age-terminal;
            float pull=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0f,.59f,since));
            if(canopyPack!=null&&canopyPack.gameObject.activeSelf)
            {
                canopyPack.localScale=new Vector3(1f,1f,1f-.93f*pull);
                if(pull>.79f)canopyPack.gameObject.SetActive(false);
            }
            float inflate=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.40f,1.55f,since));
            if(inflate>.14f&&!canopyHeard)
            {
                canopyHeard=true;
                if(inflate<.94f)FieldAudio.Play(Recording.Chute,transform.position,FieldAudio.Bus.Air,.63f,90f,.8f,.08f);
            }
            var headingRotation=Quaternion.LookRotation(heading,Vector3.up);
            var tail=transform.TransformPoint(new Vector3(0,.19f,-.41f));
            extractor.gameObject.SetActive(pull>.01f&&inflate<.46f);
            if(extractor.gameObject.activeSelf)
            {
                extractor.SetPositionAndRotation(tail+Vector3.up*(.20f+pull*2.35f)-heading*(.18f+pull*.54f),headingRotation);
                extractor.localScale=Vector3.one*Mathf.Max(.01f,.22f*pull*(1f-inflate));
            }
            chute.gameObject.SetActive(inflate>.001f);
            foreach(var riser in risers)riser.gameObject.SetActive(inflate>.001f);
            if(!chute.gameObject.activeSelf)return;
            float sway=Mathf.Sin(since*3.1f)*.19f*inflate;
            chute.SetPositionAndRotation(tail+Vector3.up*(.45f+2.45f*inflate)+headingRotation*Vector3.right*sway-
                heading*(.32f*(1f-inflate)),headingRotation*Quaternion.Euler(0,0,sway*18f));
            chute.localScale=new Vector3(Mathf.Lerp(.16f,1f,inflate),Mathf.Lerp(.34f,1f,inflate),Mathf.Lerp(.16f,1f,inflate));
            for(int i=0;i<risers.Length;i++)
            {
                float angle=i*2f*Mathf.PI/risers.Length;
                var from=tail+transform.right*(i<4?-.137f:.137f);
                var to=chute.TransformPoint(new Vector3(Mathf.Sin(angle)*1.69f,-.04f,Mathf.Cos(angle)*1.69f));
                risers[i].SetPositionAndRotation(from,Quaternion.LookRotation(to-from));
                risers[i].localScale=new Vector3(1f,1f,Vector3.Distance(from,to));
            }
        }

        internal static void Impact(Vector3 at,float yaw,uint seed,bool parachute)
        {
            var debris=new GameObject("Crushed supply glider shell");
            debris.transform.SetPositionAndRotation(at,Quaternion.Euler(0,yaw,0));
            debris.transform.SetParent(Datum.origin,true);
            debris.AddComponent<GrasshopperTouchdown>().Begin(seed,parachute);
            var surface=InfantryFootsteps.Ground(at);
            bool hard=surface==Recording.Hard||surface==Recording.Deck||surface==Recording.Plank;
            GrasshopperAudio.Touchdown(debris,hard);
            var dust=debris.AddComponent<ParticleSystem>();
            var main=dust.main;
            main.playOnAwake=false;
            main.loop=false;
            main.startLifetime=new ParticleSystem.MinMaxCurve(.25f,.56f);
            main.startSpeed=new ParticleSystem.MinMaxCurve(.85f,2.1f);
            main.startSize=new ParticleSystem.MinMaxCurve(.14f,.37f);
            main.startColor=new Color(.68f,.57f,.44f,.42f);
            main.gravityModifier=-.16f;
            main.maxParticles=18;
            var emission=dust.emission;emission.enabled=false;
            var life=dust.colorOverLifetime;
            life.enabled=true;
            var fade=new Gradient();
            fade.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(.73f,0),new GradientAlphaKey(0,1)});
            life.color=fade;
            if(dustMaterial==null)
            {
                var shader=Shader.Find("Sprites/Default");
                if(shader!=null)
                {
                    var tex=new Texture2D(32,32,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
                    var pixels=new Color[1024];
                    for(int i=0;i<pixels.Length;i++)
                    {
                        var uv=new Vector2((i%32+.5f)/16f-1f,(i/32+.5f)/16f-1f);
                        pixels[i]=new Color(1f,1f,1f,Mathf.Pow(Mathf.Clamp01(1f-uv.sqrMagnitude),2f));
                    }
                    tex.SetPixels(pixels);tex.Apply(false,true);
                    dustMaterial=new Material(shader){mainTexture=tex,name="Grasshopper touchdown dust"};
                }
            }
            debris.GetComponent<ParticleSystemRenderer>().sharedMaterial=dustMaterial;
            dust.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            dust.Play();
            dust.Emit(16);
            Object.Destroy(debris,25f);
        }
    }

    internal sealed class GrasshopperTouchdown:MonoBehaviour
    {
        private const float SettleTime=1.36f;
        private Transform[] panels;
        private Vector3[] rest;
        private Transform canopy;
        private Vector3 canopyRest;
        private float begin;

        internal void Begin(uint seed,bool parachute)
        {
            begin=Time.time;
            panels=new Transform[8];rest=new Vector3[panels.Length];
            for(int i=0;i<panels.Length;i++)
            {
                int type=i%4;
                var mesh=ModelAssets.Get("Grasshopper split plywood panel "+type,b=>
                {
                    b.Box(Vector3.zero,new Vector3(.48f+type*.06f,.035f,.29f+type*.035f),type%2==0?3:13,
                        Quaternion.Euler(0,7f*type,0));
                    b.Box(new Vector3(-.15f,.025f,0),new Vector3(.042f,.032f,.29f),11);
                });
                panels[i]=ModelAssets.MeshObject("Broken plywood",transform,Vector3.up*.48f,mesh).transform;
                float angle=(i*44f+seed%37)*Mathf.Deg2Rad;
                var drift=new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle))*(1.16f+i%3*.46f);
                rest[i]=Supported(drift,.055f);
            }
            if(parachute)
            {
                canopy=GrasshopperModel.Canopy(transform);
                canopy.name="Detached cargo canopy";
                canopyRest=Supported(new Vector3(-.48f,0,-2.62f),.10f);
            }
            Update();
        }

        private Vector3 Supported(Vector3 local,float lift)
        {
            var guess=transform.TransformPoint(local);
            if(Physics.Raycast(guess+Vector3.up*2f,Vector3.down,out var hit,4f,
                PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore))
                local.y=transform.InverseTransformPoint(hit.point).y;
            local.y+=lift;
            return local;
        }

        private void Update()
        {
            float t=Mathf.Clamp01((Time.time-begin)/SettleTime);
            for(int i=0;i<panels.Length;i++)
            {
                float travel=Mathf.Clamp01(t/.73f);
                float slide=1f-(1f-travel)*(1f-travel);
                panels[i].localPosition=Vector3.Lerp(Vector3.up*.51f,rest[i],slide)+
                    Vector3.up*(Mathf.Sin(travel*Mathf.PI)*(.25f+i%3*.095f));
                panels[i].localRotation=Quaternion.Euler(Mathf.Sin(travel*Mathf.PI)*(80f+i*16f),i*57f+slide*95f,
                    Mathf.Sin(travel*Mathf.PI)*(60f-i*17f));
            }
            if(canopy!=null)
            {
                float fall=t*t;
                canopy.localPosition=Vector3.Lerp(new Vector3(0,3.27f,-.24f),canopyRest,fall);
                canopy.localRotation=Quaternion.Euler(-t*18f,t*20f,t*28f*(1f-t));
                canopy.localScale=new Vector3(Mathf.Lerp(1f,.76f,t),Mathf.Lerp(1f,.105f,fall),Mathf.Lerp(1f,.55f,t));
            }
            if(t>=1f)enabled=false;
        }
    }
}
