using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Mirage;
using UnityEngine;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    // One new squad, one separately crewable field piece, and one shared
    // unguided round. All three are native prefabs by the time AfterLoad
    // registers the encyclopedia and Mirage's spawn table on each peer.
    [HarmonyPatch]
    internal static partial class VcsRecoilless
    {
        internal const string TeamKey="RCL_TEAM",WeaponName="VR-96",AmmoName="96 HEAT";
        internal const string FieldKey="LEO_FIELD_VCS_VR96",RoundKey="VCS_VR96_HEAT";
        internal const int FieldKind=6,FeedKind=5,TeamRounds=8,FieldRounds=16;
        internal const int TeamHash=1280399601,FieldHash=1280399602,RoundHash=1280399603;
        internal const float Length=1.162f,Range=1850f,Velocity=415f;
        const float ElevationLow=-14f,ElevationHigh=38f;

        // Pitch is positive down in the input packet. The stops are relative
        // to the trunnion base, even on a gun emplaced on a slope. Resolve
        // their world pitch at this azimuth without changing horizontal aim.
        internal static float LimitPitch(float pitch,float yaw,Vector3 up)
        {
            if(up.y>.999999f||up.y<.05f)return Mathf.Clamp(pitch,-ElevationHigh,-ElevationLow);
            float a=yaw*Mathf.Deg2Rad;
            float along=Mathf.Sin(a)*up.x+Mathf.Cos(a)*up.z;
            float scale=Mathf.Sqrt(up.y*up.y+along*along);
            float slope=Mathf.Atan2(along,up.y)*Mathf.Rad2Deg;
            float lower=Mathf.Asin(Mathf.Max(-1,Mathf.Sin(ElevationLow*Mathf.Deg2Rad)/scale))*Mathf.Rad2Deg;
            float upper=Mathf.Asin(Mathf.Min(1,Mathf.Sin(ElevationHigh*Mathf.Deg2Rad)/scale))*Mathf.Rad2Deg;
            return Mathf.Clamp(pitch,Mathf.Max(-84,slope-upper),Mathf.Min(84,slope-lower));
        }
        internal static readonly Vector3 Offset=new(.251f,0,.608f),Seat=new(-.226f,.316f,-.864f),
            Aperture=new(-.188f,.206f,-.504f),Handles=new(-.212f,-.168f,-.166f);
        internal const float GripWidth=.094f;
        internal static int TeamIndex { get; private set; }=-1;
        internal static VehicleDefinition Emplacement { get; private set; }
        internal static MissileDefinition Round { get; private set; }
        internal static bool Is(Squad squad)=>TeamIndex>=0&&squad&&squad.SpecIndex==TeamIndex;
        internal static bool Is(FieldWeapon field)=>field&&field.Kind==FieldKind&&field.Vehicle&&field.Vehicle.definition==Emplacement;
        internal static bool Gunner(Member m)=>m!=null&&m.Role==Role.MachineGun&&Is(m.Owner);

        // These arrays are the core's index-aligned catalogue. Grow references
        // once before its first BuildTeam. Never reorder any existing entry,
        // rewrite the on-disk core or reassign a live vehicle's definition.
        static readonly Stack<Action> originals=new();
        internal static void Rollback()
        {
            if(Catalog.Definitions.Count>0||TeamIndex<0)return;
            while(originals.Count>0)originals.Pop()();
            Recipe=TeamIndex=-1;
        }
        static void Extend<T>(Type owner,string name,T value,int index=-1)
        {
            ref T[] array=ref AccessTools.StaticFieldRefAccess<T[]>(owner,name);
            if(index<0)index=TeamIndex;
            var original=array;
            if(index!=original.Length)throw new InvalidOperationException("VCS VR-96 requires an aligned catalogue: "+owner.Name+"."+name);
            originals.Push(()=>AccessTools.StaticFieldRefAccess<T[]>(owner,name)=original);
            Array.Resize(ref array,index+1);
            array[index]=value;
        }
        // Run from add-on startup. A prefix on Catalog.Build would execute
        // after Mono had compiled that method with its original readonly
        // array references, leaving a 38-row loop over a 39-row catalog.
        internal static void PrepareTeam()
        {
            if(TeamIndex>=0||Catalog.Definitions.Count>0)return;
            int duplicate=Array.FindIndex(Catalog.Specs,s=>s.Key==TeamKey);
            if(duplicate>=0)throw new InvalidOperationException("Multiple recoilless rifle squad registrations");
            TeamIndex=Catalog.Specs.Length;
            Extend(typeof(Catalog),"chuteMounts",(WeaponMount)null);
            Extend(typeof(Economy),nameof(Economy.Prices),18000);
            Extend(typeof(CombatBalance),nameof(CombatBalance.Prices),285000);
            Extend(typeof(CombatBalance),nameof(CombatBalance.Draft051Prices),32500);
            Extend(typeof(Catalog),nameof(Catalog.Specs),new TeamSpec(TeamKey,"Recoilless Rifle Squad",
                "VR-96 recoilless rifle, eight unguided HEAT rounds. Gunner, rifleman and spotter. Stops to deploy. Direct fire only.",
                Role.MachineGun,Role.Rifle,Role.Recon));
            // An earlier UI request may already have initialized the icon cache.
            // Append only. Use the same startup transaction and restore both entries on failure.
            Array.Resize(ref ModelAssets.SquadIcons,TeamIndex+1);
            Array.Resize(ref ModelAssets.CargoIcons,TeamIndex+1);
            RegisterProject();
        }

        [HarmonyPostfix,HarmonyPatch(typeof(Emplacements),"CrewServed")]
        static void TeamStation(Squad __0,Member __1,ref bool __result)
        {
            if(!__result&&__1!=null&&__1.Role==Role.MachineGun&&Is(__0))__result=true;
        }

        [HarmonyPostfix,HarmonyPatch(typeof(Catalog),"BuildTeam")]
        static void Team(TeamSpec __4,VehicleDefinition __result)
        {
            if(__4?.Key==VcsFpv.Key&&__result)
            {
                int index=Array.FindIndex(Catalog.Specs,spec=>spec.Key==VcsFpv.Key);
                __result.unitPrefab.GetComponent<NetworkIdentity>().PrefabHash=1280399604;
                DesignationIcons(index,true);
                __result.mapIcon=__result.friendlyIcon=__result.hostileIcon=ModelAssets.SquadIcons[index];
                return;
            }
            if(__4?.Key!=TeamKey||!__result)return;
            var prefab=__result.unitPrefab;
            var s=prefab.GetComponent<Squad>();
            prefab.GetComponent<NetworkIdentity>().PrefabHash=TeamHash;
            __result.roleIdentity=new RoleIdentity{antiSurface=1};
            DesignationIcons(TeamIndex,false);
            __result.mapIcon=__result.friendlyIcon=__result.hostileIcon=ModelAssets.SquadIcons[TeamIndex];
            var gunner=s.Members[0];
            Fit((Gun)gunner.Weapon,gunner.Turret,s.Vehicle,false);
            var tripod=gunner.Model.Tripod;
            tripod.transform.localPosition=Offset;
            tripod.GetComponent<MeshRenderer>().enabled=false;
            tripod.SetActive(true);
            DirectModel.InstallRifle(tripod.transform,gunner.Turret,s,null,1.30f);
        }

        [HarmonyPostfix,HarmonyPatch(typeof(InfantryProjectiles),"Build")]
        static void Projectile(Encyclopedia __0)
        {
            if(TeamIndex<0)return;
            if(Round)
            {
                if(!__0.missiles.Contains(Round))__0.missiles.Add(Round);
                return;
            }
            // Borrow only the game's ballistic casing, impact effects and
            // collision path. RPGFlight arms it and never steers or designates.
            var d=Object.Instantiate(InfantryProjectiles.CannonShell);
            d.name=d.jsonKey=RoundKey;
            d.unitName=d.bogeyName=d.code="VR-96 HEAT";
            d.description="Unguided direct-fire round for the VR-96 recoilless rifle.";
            d.mass=6.2f;d.value=Economy.Dollars(490);
            var go=Object.Instantiate(d.unitPrefab,Catalog.Templates.transform,false);
            go.name=d.name;go.transform.localScale*=.8f;d.unitPrefab=go;
            go.GetComponent<NetworkIdentity>().PrefabHash=RoundHash;
            var m=go.GetComponent<Missile>();
            m.definition=d;F.Set(m,"mass",d.mass);
            go.GetComponentInChildren<Rigidbody>(true).mass=d.mass;
            foreach(var seeker in go.GetComponents<MissileSeeker>())Object.DestroyImmediate(seeker);
            F.Set(m,"seeker",go.AddComponent<RPGFlight>());
            F.Set(m,"finArea",0f);F.Set(m,"torque",0f);F.Set(m,"impactFuse",true);
            F.Set(m,"impactFuseDelay",0f);F.Set(m,"dragCurve",AnimationCurve.Constant(-180,180,0));
            F.Set(m,"liftCurve",AnimationCurve.Constant(-180,180,0));
            var info=Object.Instantiate(m.GetWeaponInfo());
            Ballistics(info,d);
            info.name=info.weaponName=d.unitName;
            F.Set(m,"info",info);F.Set(m,"blastYield",info.blastDamage);
            F.Set(m,"pierceDamage",info.pierceDamage);
            Round=d;
            __0.missiles.Add(d);
        }

        static void Ballistics(WeaponInfo info,MissileDefinition round)
        {
            info.name=info.weaponName="VR-96 recoilless rifle";
            info.description=round.description;
            info.shortName=AmmoName;
            info.muzzleVelocity=info.maxSpeed=Velocity;info.gravMult=1;info.dragCoef=0;
            info.blastDamage=3.35f;info.pierceDamage=965;info.armorTierEffectiveness=3;
            info.massPerRound=round.mass;info.costPerRound=round.value;
            info.fireInterval=4.35f;info.effectiveness=new RoleIdentity{antiSurface=1};
            info.targetRequirements=new TargetRequirements
            {
                lineOfSight=true,minRange=38,maxRange=Range,minAltitude=-10000,maxAltitude=10000,maxSpeed=140
            };
        }

        static void Fit(Gun gun,Turret turret,Unit unit,bool field)
        {
            gun.attachedUnit=unit;
            gun.info=Object.Instantiate(gun.info);
            Ballistics(gun.info,Round);gun.info.gun=true;
            gun.info.weaponIcon=ModelAssets.SquadIcons[TeamIndex];
            gun.Rearmable=true;gun.ForceServerAuthority=true;
            int total=field?FieldRounds:TeamRounds;
            F.Set(gun,"guidedProjectile",Round);F.Set(gun,"proximityTimer",false);
            F.Set(gun,"magazineCapacity",1);F.Set(gun,"bulletsLoaded",1);
            F.Set(gun,"maxMagazines",total-1);F.Set(gun,"magazines",total-1);
            F.Set(gun,"startLoaded",true);F.Set(gun,"timeUntilReload",0f);gun.ammo=total;
            F.Set(gun,"reloadTime",4.35f);F.Set(gun,"fireRate",60f/4.35f);
            F.Set(gun,"bulletSpread",.00118f);F.Set(gun,"bulletSelfDestruct",8f);
            F.Set(gun,"ejectionPrefab",null);F.Set(gun,"heatEnabled",false);
            F.Set(gun,"recoilImpulse",.7f);F.Set(gun,"recoilTravel",0f);
            F.Set(gun,"volume",.56f);F.Set(gun,"pitch",.77f);
            var axis=F.Get<Transform>(turret,"elevationTransform");
            var port=F.Get<Transform[]>(gun,"muzzles")[0];
            port.SetParent(axis,false);
            // The portable cradle stands in front of the operator. Offset
            // the trunnion once in the traverse frame, so that elevating the
            // gun does not move its pivot, muzzle or native AI launch path.
            if(!field&&axis!=turret.transform)axis.position=turret.transform.TransformPoint(Offset);
            port.localPosition=Vector3.forward*Length+(!field&&axis==turret.transform?Offset:Vector3.zero);
            port.localRotation=Quaternion.identity;
            F.Set(gun,"muzzles",new[]{port});Catalog.AttachNativeMuzzleParticles(gun,port,.45f);
            F.Set(turret,"attachedUnit",unit);F.Set(turret,"traverseRange",360f);
            F.Set(turret,"maxElevation",ElevationHigh);F.Set(turret,"minElevation",ElevationLow);
            F.Set(turret,"traverseRate",64f);F.Set(turret,"elevationRate",46f);
            foreach(var station in F.Get<WeaponStation[]>(turret,"weaponStations"))
            {
                station.WeaponInfo=gun.info;station.Weapons=new List<Weapon>{gun};
                station.Turrets=new List<Turret>();
            }
        }

        [HarmonyPostfix,HarmonyPatch(typeof(FieldVariants),"Build")]
        static void Field(Encyclopedia __0)
        {
            if(TeamIndex<0||!Round)return;
            if(Catalog.Definitions.Count<=TeamIndex)
            {
                Plugin.Log.LogError("NOInfantry: BattleSpace VR-96 squad missing from native catalogue. Skipping dependent field registration.");
                return;
            }
            if(Emplacement)
            {
                if(!__0.vehicles.Contains(Emplacement))__0.vehicles.Add(Emplacement);
                return;
            }
            var d=Object.Instantiate(FieldEmplacements.Definition);
            d.name=d.jsonKey=FieldKey;
            d.unitName=d.bogeyName=d.code="VR-96 Recoilless Rifle";
            d.description="Two-person VR-96 emplacement. 16 unguided HEAT rounds. Assign two friendly infantry, or join as gunner with a nearby squad.";
            d.mass=370;d.length=3.12f;d.width=2.24f;d.height=1.38f;d.value=Economy.Dollars(148000);
            d.roleIdentity=new RoleIdentity{antiSurface=1};
            d.mapIcon=d.hostileIcon=d.friendlyIcon=ModelAssets.SquadIcons[TeamIndex];
            var go=Object.Instantiate(d.unitPrefab,Catalog.Templates.transform,false);
            d.unitPrefab=go;go.name=d.name;go.GetComponent<NetworkIdentity>().PrefabHash=FieldHash;
            var vehicle=go.GetComponent<GroundVehicle>();vehicle.definition=d;
            var station=go.GetComponent<FieldWeapon>();
            station.Vehicle=vehicle;station.Kind=FieldKind;
            if(station.CannonCrew)
            {
                var old=station.CannonCrew.Elevation.Find("23 mm crew controls");
                if(old)Object.DestroyImmediate(old.gameObject);
                Object.DestroyImmediate(station.CannonCrew);station.CannonCrew=null;
            }
            var parts=go.GetComponentsInChildren<UnitPart>(true);
            foreach(var part in parts)part.parentUnit=vehicle;
            var body=parts.First(p=>p.rb);
            body.mass=d.mass;F.Set(body,"baseMass",d.mass);
            body.rb.mass=d.mass;station.Gun.velocityInherit=body.rb;
            var turret=station.Turret;
            foreach(var old in turret.GetComponentsInChildren<MeshRenderer>(true))old.enabled=false;
            var axis=F.Get<Transform>(turret,"elevationTransform");
            turret.transform.localPosition+=new Vector3(0,1.04f,0)-go.transform.InverseTransformPoint(axis.position);
            Fit(station.Gun,turret,vehicle,true);
            var cradle=new GameObject("VR-96 field cradle").transform;
            cradle.SetParent(turret.transform,false);cradle.position=axis.position;
            DirectModel.InstallRifle(cradle,turret,null,station,.49f);
            FieldMobility.Configure(go,d.mass);
            go.SetActive(true);Emplacement=d;__0.vehicles.Add(d);
            Plugin.Log.LogInfo("NOInfantry: BattleSpace VR-96 registered. Squad "+TeamIndex+" of "+Catalog.Definitions.Count+", field "+FieldKind+", HEAT "+RoundKey+".");
        }

        [HarmonyPrefix,HarmonyPatch(typeof(FieldVariants),"Get")]
        static bool Lookup(int __0,ref VehicleDefinition __result)
        {
            if(__0!=FieldKind)return true;
            __result=Emplacement;return false;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(ModCompatibility),"InfantryOwned")]
        static void Owned(UnitDefinition __0,ref bool __result)
        {
            if(!__result&&Emplacement&&__0==Emplacement)__result=true;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(FieldWeapon),"CrewRequirement")]
        static void Operators(int __0,ref int __result)
        {
            if(__0==FieldKind)__result=2;
        }

        // Match the native monochrome, tintable category symbols. Draw once
        // during catalog build, including the small badge on cargo cards.
        static void DesignationIcons(int index,bool quad)
        {
            bool Mark(float x,float y)
            {
                if(ModelAssets.Ring(x,y,0,0,28,25.8f))return true;
                if(quad)
                {
                    x=Mathf.Abs(x);y=Mathf.Abs(y);
                    return ModelAssets.Ring(x,y,11,11,7.8f,4.7f)||ModelAssets.Line(x,y,0,0,11,11,3.8f)||x<4&&y<6;
                }
                return ModelAssets.Line(x,y,-14,2,19,10,3)||
                    ModelAssets.Line(x,y,-12,2,-18,-3,2)||
                    ModelAssets.Line(x,y,-12,3,-20,7,2)||
                    ModelAssets.Line(x,y,-4,12,5,14,1.8f)||
                    ModelAssets.Line(x,y,0,12,0,7,2)||
                    ModelAssets.Line(x,y,0,5,-12,-15,2)||
                    ModelAssets.Line(x,y,0,5,12,-15,2)||
                    ModelAssets.Line(x,y,0,1,0,-12,1.4f);
            }
            Sprite Glyph(bool cargo)
            {
                int w=cargo?192:64,h=cargo?96:64;
                var t=new Texture2D(w,h,TextureFormat.RGBA32,false)
                    {name=(quad?"VCS / FPV":"VCS / VR-96")+(cargo?" cargo":" team"),filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
                var data=new Color32[w*h];
                for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                {
                    int ink=0;
                    for(int i=0;i<9;i++)
                    {
                        float u=x+(i%3+.5f)/3-w*.5f,v=y+(i/3+.5f)/3-h*.5f;
                        if(!cargo){if(Mark(u,v))ink++;continue;}
                        u/=56;v/=56;
                        if(ModelAssets.CargoPerson(u,v,-.22f,.07f,.88f)||
                           ModelAssets.CargoPerson(u,v,-.67f,-.06f,.65f)||
                           ModelAssets.CargoPerson(u,v,.23f,-.06f,.65f)||Mark((u-.79f)*80f,(v+.04f)*80f))ink++;
                    }
                    data[y*w+x]=new Color32(255,255,255,(byte)((ink*255+4)/9));
                }
                t.SetPixels32(data);t.Apply(false);
                return Sprite.Create(t,new Rect(0,0,w,h),new Vector2(.5f,.5f),h);
            }
            ModelAssets.SquadIcons[index]=Glyph(false);
            ModelAssets.CargoIcons[index]=Glyph(true);
        }
    }
}
