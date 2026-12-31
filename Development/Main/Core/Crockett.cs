using UnityEngine;
namespace NOInfantry.Squads
{
    // Game-only support piece using the normal indirect orders and replicated flight.
    internal static class Crockett
    {
        internal const string Key="DAVY_CROCKETT";
        internal static MissileDefinition Round;
        internal static bool Is(Squad s)=>s&&(uint)s.SpecIndex<Catalog.Specs.Length&&s.Spec.Key==Key;
        internal static bool Available {get;private set;}
        internal static bool Allowed=>Available&&MissionManager.i&&MissionManager.AllowStrategic();
        internal static string Locked=>Available?"Nuclear weapons require strategic escalation":"Native nuclear payload unavailable";
        static bool Usable(Missile m)
        {
            if(!m||m.GetYield()<=0)return false;
            var w=F.Get<object>(m,"warhead");
            return w!=null&&(F.Get<GameObject>(w,"terrainEffect")||F.Get<GameObject>(w,"airEffect"));
        }
        internal static void Build(Encyclopedia e,MissileDefinition round,Missile pack)
        {
            Round=round;
            round.unitName=round.bogeyName=round.code="Davy Crockett";
            round.description="Single nuclear round. Explicit fire order only.";
            var projectile=round.unitPrefab.GetComponent<Missile>();
            var info=projectile.GetWeaponInfo();
            Missile donor=null;
            foreach(var mount in e.weaponMounts)
            {
                if(!mount||!mount.info||!mount.info.nuclear||!mount.info.weaponPrefab)continue;
                var candidate=mount.info.weaponPrefab.GetComponent<Missile>();
                if(Usable(candidate)&&(!donor||candidate.GetYield()<donor.GetYield()))donor=candidate;
            }
            foreach(var d in e.missiles)
            {
                if(!d||!d.unitPrefab)continue;
                var candidate=d.unitPrefab.GetComponent<Missile>();
                if(candidate&&candidate.GetWeaponInfo()&&candidate.GetWeaponInfo().nuclear&&Usable(candidate)&&
                   (!donor||candidate.GetYield()<donor.GetYield()))donor=candidate;
            }
            info.name=info.weaponName=round.unitName;info.shortName="Davy";
            Available=donor&&BindPayload(projectile,donor)&&BindPayload(pack,donor);
            if(!Available)Plugin.Log.LogWarning("Native nuclear payload unavailable. Green Light and Davy Crockett locked.");
            else Plugin.Log.LogInfo("Green Light and Davy Crockett nuclear payload: "+donor.name);
            ObservedShell.Setup(projectile,2f);
            F.Set(projectile,"finArea",.0035f);
            MortarBombVisual.Attach(round,false,1f);
            var model=round.unitPrefab.transform.Find("Custom mortar bomb");
            if(model)model.GetComponent<MeshFilter>().sharedMesh=ModelAssets.Get("DC flight body",Body);
        }
        static bool BindPayload(Missile round,Missile native)
        {
            // Keep independent fuse state on each registered prefab and instance.
            var source=F.Get<object>(native,"warhead");
            var target=F.Get<object>(round,"warhead");
            if(source==null||target==null)return false;
            var common=F.Get<GameObject>(source,"terrainEffect");
            if(!common)common=F.Get<GameObject>(source,"airEffect");
            if(!common)return false;
            foreach(string attr in new[]{"airEffect","armorEffect","terrainEffect","waterSurfaceEffect","underwaterEffect"})
            {
                var fx=F.Get<GameObject>(source,attr);
                F.Set(target,attr,fx?fx:common);
            }
            F.Set(round,"warhead",target);
            var info=round.GetWeaponInfo();
            info.nuclear=true;info.strategic=true;
            info.blastDamage=native.GetYield();info.pierceDamage=native.GetPierce();
            F.Set(round,"blastYield",info.blastDamage);F.Set(round,"pierceDamage",info.pierceDamage);
            return true;
        }
        internal static void Fit(Squad squad)
        {
            var m=squad.Members[0];
            var gun=(Gun)m.Weapon;
            var payload=Round.unitPrefab.GetComponent<Missile>().GetWeaponInfo();
            gun.info.name=gun.info.weaponName=Round.unitName;gun.info.shortName="Davy";
            gun.info.description=Round.description;gun.info.nuclear=payload.nuclear;gun.info.strategic=true;
            gun.info.blastDamage=payload.blastDamage;gun.info.pierceDamage=payload.pierceDamage;
            gun.info.muzzleVelocity=gun.info.maxSpeed=MortarBallistics.MaximumSpeed(false);
            F.Set(gun,"guidedProjectile",Round);gun.ForceServerAuthority=true;
            F.Set(gun,"magazineCapacity",1);F.Set(gun,"bulletsLoaded",1);
            F.Set(gun,"magazines",0);F.Set(gun,"maxMagazines",0);gun.ammo=1;gun.Rearmable=false;
            var root=m.Model.Tripod.transform;
            root.GetComponent<MeshFilter>().sharedMesh=ModelAssets.Get("DC folding mount",Mount);
            var pivot=root.Find("Mortar elevating tube");
            pivot.Find("Mortar barrel and sight").GetComponent<MeshFilter>().sharedMesh=ModelAssets.Get("DC sight and barrel",Barrel);
            ModelAssets.MeshObject("DC loaded round",pivot,Vector3.forward*1.04f,ModelAssets.Get("DC flight body",Body));
        }
        static void Mount(MeshBuild b)
        {
            var hub=new Vector3(0,.12f,.1f);
            for(int i=0;i<3;i++)
            {
                var q=Quaternion.Euler(0,120*i,0);
                var foot=hub+q*new Vector3(0,-.1f,-.58f);
                b.Cylinder(hub,foot,.032f,1,10);
                b.Box(foot,new Vector3(.13f,.04f,.16f),2,q);
                b.Cylinder(hub,Vector3.Lerp(hub,foot,.44f),.045f,0,12);
            }
            b.Cylinder(hub-Vector3.right*.17f,hub+Vector3.right*.17f,.08f,2,16);
            b.Box(new Vector3(-.42f,.11f,-.22f),new Vector3(.28f,.22f,.48f),1);
            b.Box(new Vector3(-.42f,.22f,-.22f),new Vector3(.29f,.03f,.49f),0);
        }
        static void Barrel(MeshBuild b)
        {
            var v=Vector3.forward;
            b.Frustum(-v*.12f,v*.08f,.116f,.083f,2,20);
            b.Cylinder(v*.08f,v*1.04f,.081f,0,24);
            foreach(float z in new[]{.1f,.32f,.62f,.98f})b.Cylinder(v*z,v*(z+.05f),.093f,1,20);
            b.Box(new Vector3(-.1f,0,.4f),new Vector3(.13f,.08f,.15f),1);
            b.Cylinder(new Vector3(-.16f,0,.22f),new Vector3(-.16f,0,.61f),.036f,2,12);
            b.Cylinder(new Vector3(-.16f,0,.21f),new Vector3(-.16f,0,.22f),.031f,4,12);
        }
        static void Body(MeshBuild b)
        {
            var v=Vector3.forward;
            b.Cylinder(-v*.05f,v*.13f,.052f,2,16);
            for(int i=0;i<4;i++){var r=Quaternion.AngleAxis(90*i,v);b.Box(r*new Vector3(.09f,0,.06f),new Vector3(.105f,.009f,.15f),1,r);}
            b.Frustum(v*.11f,v*.32f,.058f,.148f,1,24);
            b.Cylinder(v*.32f,v*.52f,.148f,0,24);
            b.Cylinder(v*.46f,v*.48f,.15f,8,24);
            b.Frustum(v*.52f,v*.60f,.148f,.126f,0,24);
            b.Frustum(v*.60f,v*.66f,.126f,.065f,1,24);
            b.Frustum(v*.66f,v*.68f,.065f,.003f,2,24);
        }
    }
}
