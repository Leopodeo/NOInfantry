using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One finite set of non-interactive effects per game scene. These do not
    // have colliders, hitboxes, sounds, damage or their own update methods.
    internal static class WeaponDischarge
    {
        private static ParticleSystem smudge,cases,hot;
        private static int frame,shots;
        private static Material white,amber;
        internal static int Flashes {get;private set;}
        internal static int Plumes {get;private set;}
        internal static int Ejected {get;private set;}

        private static float Unit()=>RecordingBank.Variation();

        internal static GameObject Flash(Transform parent)
        {
            if(white==null||amber==null)
            {
                var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Color")??
                    Shader.Find("Universal Render Pipeline/Lit")??Shader.Find("Standard");
                if(shader==null)return null;
                Material Prepare(string name,Color color)
                {
                    var mat=new Material(shader){name=name};
                    if(mat.HasProperty("_BaseColor"))mat.SetColor("_BaseColor",color);
                    if(mat.HasProperty("_Color"))mat.SetColor("_Color",color);
                    if(mat.HasProperty("_EmissionColor"))
                    {
                        mat.EnableKeyword("_EMISSION");mat.SetColor("_EmissionColor",color);
                    }
                    return mat;
                }
                white=Prepare("Muzzle core",new Color(4.5f,3.8f,1.8f,1));
                amber=Prepare("Expanding gases",new Color(3.2f,.94f,.19f,1));
            }
            var core=ModelAssets.MeshObject("Short muzzle pulse",parent,Vector3.zero,
                ModelAssets.Get("Muzzle hot core",b=>
                {
                    b.Frustum(Vector3.forward*.003f,Vector3.forward*.062f,.013f,.034f,14,9);
                    b.Frustum(Vector3.forward*.062f,Vector3.forward*.161f,.034f,.003f,14,9);
                }));
            core.sharedMaterial=white;core.shadowCastingMode=ShadowCastingMode.Off;
            core.receiveShadows=false;
            var tongues=ModelAssets.MeshObject("Gas jets",core.transform,Vector3.zero,ModelAssets.Get("Gas jets shallow",b=>
            {
                for(int i=0;i<5;i++)
                {
                    float t=i*1.256637f;
                    var r=new Vector3(Mathf.Cos(t),Mathf.Sin(t),0);
                    var tip=r*(i%2==0?.096f:.058f)+Vector3.forward*(i==1?.238f:.131f+.014f*i);
                    b.Frustum(r*.013f+Vector3.forward*.024f,tip,.017f,.001f,9,5);
                }
            }));
            tongues.sharedMaterial=amber;tongues.shadowCastingMode=ShadowCastingMode.Off;
            tongues.receiveShadows=false;
            Flashes++;
            return core.gameObject;
        }

        private static ParticleSystem SystemFor(string label,int pool,bool brass,bool sparks)
        {
            var obj=new GameObject(label);
            var ps=obj.AddComponent<ParticleSystem>();
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;
            main.loop=true;main.playOnAwake=false;
            main.simulationSpace=ParticleSystemSimulationSpace.World;
            main.maxParticles=pool;
            main.gravityModifier=brass?.97f:sparks?.43f:-.068f;
            main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;
            var emission=ps.emission;emission.enabled=false;
            var shape=ps.shape;shape.enabled=false;
            var view=ps.GetComponent<ParticleSystemRenderer>();
            view.receiveShadows=false;view.shadowCastingMode=ShadowCastingMode.Off;
            if(brass)
            {
                view.renderMode=ParticleSystemRenderMode.Mesh;
                view.mesh=ModelAssets.Get("Ejected brass",b=>
                {
                    b.Cylinder(-Vector3.up*.024f,Vector3.up*.018f,.0062f,8,7);
                    b.Cylinder(-Vector3.up*.026f,-Vector3.up*.022f,.007f,8,7);
                    b.Frustum(Vector3.up*.018f,Vector3.up*.026f,.006f,.004f,8,7);
                    b.Cylinder(Vector3.up*.026f,Vector3.up*.0268f,.0032f,15,7);
                });
                view.sharedMaterial=ModelAssets.Material;
                main.startRotation3D=true;
            }
            else
            {
                view.sharedMaterial=DroneLaunchEffects.Smoke();
                var tint=ps.colorOverLifetime;
                tint.enabled=true;
                var color=new Gradient();
                color.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(new Color(.82f,.86f,.91f),1)},
                    new[]{new GradientAlphaKey(.87f,0),new GradientAlphaKey(.44f,.38f),new GradientAlphaKey(0,1)});
                tint.color=color;
                var scale=ps.sizeOverLifetime;scale.enabled=true;
                scale.size=new ParticleSystem.MinMaxCurve(1f,AnimationCurve.EaseInOut(0,.66f,1,sparks?.125f:3.85f));
                if(sparks){view.renderMode=ParticleSystemRenderMode.Stretch;view.velocityScale=.018f;view.lengthScale=1.6f;}
            }
            ps.Play(false);return ps;
        }

        internal static void Emit(Vector3 muzzle, Vector3 ejection, Quaternion bore,bool launcher,bool heavy)
        {
            var cam=FieldAudio.Listener;
            if(cam==null||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            float sq=(cam.transform.position-muzzle).sqrMagnitude;
            float range=launcher?245f:132f;
            if(sq>range*range)return;
            // Nearby scenery illumination is independent of the smoke/brass particle budget.
            DischargeIllumination.Pulse(muzzle,launcher,heavy);
            if(frame!=Time.frameCount){shots=0;frame=Time.frameCount;}
            if(++shots>14)return;
            if(smudge==null)smudge=SystemFor("Infantry propellant residue",216,false,false);
            var f=bore*Vector3.forward;
            var side=bore*Vector3.right;
            float size=launcher?2.45f:heavy?1.31f:1f;
            int n=launcher?8:heavy?4:3;
            for(int i=0;i<n;i++)
            {
                var motion=f*(.32f+Unit()*1.08f)+Vector3.up*(.15f+.45f*Unit())+side*((Unit()-.5f)*.38f);
                var puff=new ParticleSystem.EmitParams
                {
                    position=muzzle+f*(.041f+Unit()*.08f),
                    velocity=motion*size,
                    startSize=(.084f+.096f*Unit())*size,
                    startLifetime=(.205f+Unit()*.39f)*(launcher?1.6f:1f),
                    rotation=360*Unit(),angularVelocity=(Unit()-.5f)*115f,
                    startColor=new Color(.81f,.79f,.76f,launcher?.61f:.38f)
                };
                smudge.Emit(puff,1);
            }
            Plumes++;
            if(sq>62*62)return;
            if(!launcher&&sq<35*35)
            {
                if(cases==null)cases=SystemFor("Discarded cases",100,true,false);
                var spent=new ParticleSystem.EmitParams
                {
                    position=ejection,
                    velocity=side*(1.46f+.66f*Unit())+Vector3.up*(1.4f+Unit()*.62f)-f*(.35f+.66f*Unit()),
                    startSize=heavy?1.36f:1f,
                    startLifetime=.47f+Unit()*.10f,
                    rotation3D=new Vector3(27,65*Unit(),150*Unit()),
                    angularVelocity3D=new Vector3(731+Unit()*438f,501+Unit()*324f,-662f)
                };
                cases.Emit(spent,1);Ejected++;
            }
            if(!heavy&&!launcher&&Unit()>.19f)return;
            if(hot==null)hot=SystemFor("Falling embers",68,false,true);
            for(int i=0;i<(launcher?6:2);i++)
            {
                var fleck=new ParticleSystem.EmitParams
                {
                    position=muzzle,velocity=f*(2.58f+Unit()*3.15f)+Vector3.up*(Unit()-.5f)*1.23f+side*(Unit()-.5f)*1.33f,
                    startSize=.016f+Unit()*.027f,startLifetime=.046f+.081f*Unit(),
                    startColor=new Color(1f,.71f,.22f,.92f)
                };
                hot.Emit(fleck,1);
            }
        }
    }
}