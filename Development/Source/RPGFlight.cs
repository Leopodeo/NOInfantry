using System;
using HarmonyLib;
using UnityEngine;
namespace NOInfantry.Squads
{
    // The native seeker's other responsibility is safe arming and making a
    // missile collide with vehicles. A blank MissileSeeker never did either.
    public sealed class RPGFlight : MissileSeeker
    {
        private Missile round;
        private GlobalPosition origin;
        private bool ready;
        public override void Initialize(Unit target,GlobalPosition point)
        {round=GetComponent<Missile>();origin=transform.position.ToGlobalPosition();ready=false;round.rb.useGravity=true;}
        public override void Seek()
        {
            if(round==null)round=GetComponent<Missile>();
            if(round==null||ready||!round.IsServer)return;
            if(round.timeSinceSpawn<.06f||(transform.position-origin.ToLocalPosition()).sqrMagnitude<12f*12f)return;
            round.Arm();round.SetTangible(true);ready=true;
        }
    }
    internal static class RPGPresentation
    {
        internal static void Build(MissileDefinition definition)
        {
            var m=definition.unitPrefab.GetComponent<Missile>();
            // Keep a short native motor burn, its native smoke/trails and sound.
            // A small impulse maintains the existing 230 m/s launch profile.
            var motors=(Array)AccessTools.Field(typeof(Missile),"motors").GetValue(m);
            if(motors!=null)foreach(var motor in motors)
            {
                F.Set(motor,"thrust",80f*definition.mass/4.5f);F.Set(motor,"burnTime",.25f);F.Set(motor,"fuelMass",.02f);
                F.Set(motor,"delayTimer",.025f);F.Set(motor,"thrustVectoring",0f);F.Set(motor,"topSpeed",240f);
            }
            F.Set(m,"impactFuse",true);F.Set(m,"impactFuseDelay",0f);
            // Replace the aircraft rocket body, retaining native effects nodes.
            var empty=new Mesh{name="NOInfantry retired rocket body"};
            foreach(var renderer in m.GetComponentsInChildren<MeshRenderer>(true))
            {var f=renderer.GetComponent<MeshFilter>();if(f!=null){f.sharedMesh=empty;renderer.enabled=false;}}
            var visual=ModelAssets.MeshObject("RPG shaped-charge warhead",m.transform,Vector3.zero,ModelAssets.Get("RPG projectile",b=>{
                b.Cylinder(new Vector3(0,0,-.34f),new Vector3(0,0,-.13f),.022f,2,16);
                b.Frustum(new Vector3(0,0,-.13f),new Vector3(0,0,-.025f),.024f,.052f,1);
                b.Cylinder(new Vector3(0,0,-.025f),new Vector3(0,0,.10f),.052f,1,20);
                b.Frustum(new Vector3(0,0,.10f),new Vector3(0,0,.27f),.052f,.006f,1);
                b.Cylinder(new Vector3(0,0,.265f),new Vector3(0,0,.29f),.006f,6,12);
                for(int i=0;i<4;i++){var q=Quaternion.AngleAxis(i*90,Vector3.forward);b.Box(q*new Vector3(.036f,0,-.27f),new Vector3(.055f,.003f,.11f),2,q);}
            }));
            visual.transform.localScale=Vector3.one/.47f;
            foreach(var lod in m.GetComponentsInChildren<LODGroup>(true))UnityEngine.Object.DestroyImmediate(lod);
            var group=m.gameObject.AddComponent<LODGroup>();group.SetLODs(new[]{new LOD(.00002f,new Renderer[]{visual})});group.RecalculateBounds();
        }
    }
}
