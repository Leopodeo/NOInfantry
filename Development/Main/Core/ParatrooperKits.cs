using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class ParatrooperKits
    {
        internal static void ConfigurePrimary(TeamSpec spec,Role role,Gun gun)
        {
            if(spec.Key=="PARA_AT"||spec.Key=="PARATROOPER"&&role==Role.Rifle||spec.Key=="GREEN_LIGHT"&&role==Role.Recon)
            {ConfigureDMR(gun);return;}
            if(spec.Key!="PARATROOPER" && spec.Key!="GREEN_LIGHT" &&
                !(ParachutePlan.Capable(spec) && (role==Role.Rifle||role==Role.Recon||role==Role.Manpads)))return;

            bool lmg=role==Role.LightMachineGun;
            var info=gun.info;
            info.name=info.weaponName=lmg?"Paratrooper light machine gun":"Paratrooper carbine";
            info.shortName=lmg?"5.56 LMG":"5.56";
            info.muzzleVelocity=850f;
            info.pierceDamage=14f;
            info.massPerRound=.012f;
            info.costPerRound=Economy.Dollars(1);
            info.fireInterval=lmg?.1f:.15f;
            if(lmg)info.effectiveness=new RoleIdentity{antiSurface=1f,antiAir=.55f};
            var requirements=info.targetRequirements;
            requirements.maxRange=lmg?600f:450f;
            info.targetRequirements=requirements;
            F.Set(gun,"magazineCapacity",lmg?60:30);
            F.Set(gun,"magazines",(lmg?Plugin.ParaLMGBelts.Value:Plugin.ParaCarbineMagazines.Value)-1);
            F.Set(gun,"fireRate",lmg?600f:400f);
            F.Set(gun,"reloadTime",lmg?5f:3f);
        }

        // Shared native BulletSim rifle, with an actual 7.62 projectile profile,
        // deliberate semi-auto cadence and lighter, finite airborne magazines.
        private static void ConfigureDMR(Gun gun)
        {
            var info=gun.info;info.name=info.weaponName="Airborne 7.62 DMR";info.shortName="7.62 DMR";info.dragCoef=.067f;F.Set(gun,"bulletSelfDestruct",7f);
            info.description="Lightweight designated-marksman rifle; native bullets, limited airborne magazines and deliberate semi-auto fire.";
            info.muzzleVelocity=840f;info.pierceDamage=22f;info.blastDamage=0;info.massPerRound=.024f;
            info.costPerRound=Economy.Dollars(2);info.fireInterval=.34f;
            var req=info.targetRequirements;req.maxRange=2500f;info.targetRequirements=req;
            F.Set(gun,"magazineCapacity",20);F.Set(gun,"magazines",Plugin.ParaCarbineMagazines.Value-1);
            F.Set(gun,"fireRate",176f);F.Set(gun,"reloadTime",3.1f);F.Set(gun,"bulletSpread",.00030f);
            F.Set(gun,"recoilImpulse",1.3f);
        }

        internal static void ConfigureGrenade(Gun gun,Transform elevation)
        {
            // The cloned UGV grenade gun retains the native BulletSim, explosive
            // damage and impact effects. One round per magazine fits the existing
            // secondary ammunition snapshot without flattening a carbine magazine.
            gun.info=Object.Instantiate(gun.info);
            var info=gun.info;
            info.name=info.weaponName="Infantry HEDP grenade launcher";
            // Preserve the native 40mm donor damage/penetration profile.
            info.shortName="40mm";
            info.dragCoef=0f;
            var requirements=info.targetRequirements;
            requirements.minRange=36f;
            requirements.maxRange=Mathf.Clamp(requirements.maxRange,100f,350f);
            requirements.lineOfSight=true;
            info.targetRequirements=requirements;
            info.effectiveness=new RoleIdentity{antiSurface=1f,antiAir=0};
            info.fireInterval=2f;
            var muzzle=new GameObject("Grenade launcher muzzle").transform;
            muzzle.SetParent(elevation,false);
            muzzle.localPosition=new Vector3(.14f,0,.48f);
            F.Set(gun,"muzzles",new[]{muzzle});
            Catalog.AttachNativeMuzzleParticles(gun,muzzle,.35f);
            F.Set(gun,"magazineCapacity",1);
            F.Set(gun,"magazines",Plugin.ParaGrenades.Value-1);
            F.Set(gun,"startLoaded",true);
            F.Set(gun,"fireRate",30f);
            F.Set(gun,"reloadTime",2f);
            F.Set(gun,"recoilTravel",0f);
            F.Set(gun,"heatEnabled",false);
            gun.velocityInherit=gun.attachedUnit.GetComponentInChildren<Rigidbody>(true);
            gun.Rearmable=true;
        }

        internal static bool GrenadeAim(Gun gun,Unit target,Vector3 start,out Vector3 aim)
        {
            var point=RocketFireControl.TargetPoint(target);
            var infantry=target.GetComponent<Squad>();
            if(infantry!=null&&infantry.Initialized)
            {
                float closest=float.PositiveInfinity;
                foreach(var member in infantry.Members)
                {
                    if(member.Part.hitPoints<=0||member.Model.Dead||!member.Hitbox.enabled)continue;
                    var foot=member.Part.transform.position;
                    float distance=(foot-start).sqrMagnitude;
                    if(distance<closest){closest=distance;point=foot+Vector3.up*.3f;}
                }
            }
            return MortarBallistics.SolveLeadBranch(point-start,MortarFireControl.EstimatedTargetVelocity(target),
                gun.info.muzzleVelocity,9.81f*gun.info.gravMult,1f,false,out aim);
        }

        internal static DemolitionWeapon ConfigureCharges(Gun donor,GroundVehicle owner,Turret turret)
        {
            var charges=donor.gameObject.AddComponent<DemolitionWeapon>();
            charges.attachedUnit=owner;
            charges.info=Object.Instantiate(donor.info);
            charges.info.name=charges.info.weaponName="Demolition charges";
            charges.info.shortName="DEMO";
            charges.info.gun=false;
            charges.info.massPerRound=6f;
            charges.info.costPerRound=Economy.Dollars(1000);
            charges.info.effectiveness=new RoleIdentity();
            charges.info.targetRequirements=new TargetRequirements();
            charges.SetCapacity(Plugin.ParaCharges.Value);
            charges.Rearmable=true;
            foreach(var station in F.Get<WeaponStation[]>(turret,"weaponStations"))
            {
                int index=station.Weapons.IndexOf(donor);
                if(index>=0)station.Weapons[index]=charges;
                station.WeaponInfo=charges.info;
                charges.SetWeaponStation(station);
            }
            Object.DestroyImmediate(donor);
            return charges;
        }

        internal static GameObject GrenadeVisual(Transform parent)
        {
            var visual=new GameObject("Paratrooper grenade launcher visual");
            visual.transform.SetParent(parent,false);
            ModelAssets.MeshObject("Grenade launcher",visual.transform,Vector3.zero,ModelAssets.Get("paratrooper grenade launcher",b=>{
                // Recessed tube, hinge and ribbed handguard. Keep the existing
                // grip, shoulder and muzzle locations used by the gameplay rig.
                var z=Vector3.forward;var y=Vector3.up;var x=Vector3.right;
                b.Cylinder(-z*.27f,-z*.006f,.034f,2,14);
                b.Cylinder(-z*.021f,-z*.002f,.041f,10,14);
                b.Cylinder(-z*.006f,Vector3.zero,.032f,15,14);
                b.Cylinder(-z*.217f,-z*.074f,.046f,1,14);
                for(int i=0;i<8;i++)b.Cylinder(-z*(.09f+i*.016f),-z*(.084f+i*.016f),.048f,2,14);
                b.Box(-y*.009f-z*.298f,new Vector3(.087f,.097f,.147f),0);
                b.Box(y*.052f-z*.304f,new Vector3(.044f,.017f,.184f),2);
                for(int i=0;i<8;i++)b.Box(y*.065f-z*(.219f+i*.019f),new Vector3(.053f,.009f,.011f),1);
                b.Box(y*.089f-z*.338f,new Vector3(.053f,.047f,.052f),2);
                b.Box(y*.089f-z*.311f,new Vector3(.042f,.035f,.007f),4);
                b.Box(-y*.085f-z*.318f,new Vector3(.043f,.114f,.049f),2,Quaternion.Euler(17,0,0));
                b.Box(-y*.067f-z*.274f,new Vector3(.021f,.037f,.047f),15);
                b.Box(-y*.031f-z*.449f,new Vector3(.049f,.059f,.182f),1);
                b.Box(-y*.053f-z*.541f,new Vector3(.062f,.129f,.028f),2);
                b.Beam(-y*.05f-z*.37f,-y*.097f-z*.53f,.022f,2);
                b.Cylinder(-x*.048f-z*.246f-y*.024f,x*.048f-z*.246f-y*.024f,.014f,10,9);
            }));
            Anchor(visual.transform,"Grip_R",new Vector3(0,-.087f,-.31f));
            Anchor(visual.transform,"Grip_L",new Vector3(0,-.038f,-.16f));
            Anchor(visual.transform,"ShoulderRest",new Vector3(0,-.048f,-.555f));
            return visual;
        }

        private static void Anchor(Transform parent,string name,Vector3 position)
        {
            var node=new GameObject(name).transform;
            node.SetParent(parent,false);
            node.localPosition=position;
        }
    }
}
