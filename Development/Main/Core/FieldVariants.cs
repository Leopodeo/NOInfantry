using System;
using System.Linq;
using System.Collections.Generic;
using HarmonyLib;
using Mirage;
using UnityEngine;
using Object=UnityEngine.Object;
namespace NOInfantry.Squads
{
    internal static class FieldVariants
    {
        internal static readonly string[] Names={"23mm AA Gun","20mm PIVADS","AT-145 Launcher","155mm Howitzer"};
        internal static readonly VehicleDefinition[] Definitions=new VehicleDefinition[4];
        // Kinds 4 and 5 belong to structures. Never confuse the compact
        // fifth loadout row with a building or use that row as a prefab ID.
        internal const int ExtensionKind=6;
        internal static VehicleDefinition Extension;
        internal static string ExtensionAmmo;
        internal static int CargoRows=>Extension?5:4;
        internal static int CargoKind(int row)=>row==4?ExtensionKind:row;
        internal static string Name(int kind)=>kind==ExtensionKind&&Extension?Extension.unitName:
            kind>=0&&kind<Names.Length?Names[kind]:"Field weapon";
        internal static VehicleDefinition Get(int kind)=>kind==ExtensionKind?Extension:
            kind>=0&&kind<Definitions.Length?Definitions[kind]:null;
        internal static void Build(Encyclopedia e)
        {
            Definitions[0]=FieldEmplacements.Definition;
            for(int kind=1;kind<4;kind++)
            {
                if(Definitions[kind]!=null){if(!e.vehicles.Contains(Definitions[kind]))e.vehicles.Add(Definitions[kind]);continue;}
                var d=Object.Instantiate(Definitions[0]);d.name=d.jsonKey=kind==1?"LEO_FIELD_HMG127":kind==2?"LEO_FIELD_AT145":"LEO_FIELD_HOWITZER155";
                d.unitName=d.bogeyName=d.code="Deployable "+Names[kind];d.mass=kind==1?850:kind==2?250:1900;d.value=Economy.Dollars(kind==1?160000:kind==2?240000:450000);
                if(kind==3){d.length=7;d.width=2.5f;d.height=2.1f;}
                d.roleIdentity=kind==1?new RoleIdentity{antiSurface=1,antiAir=.8f}:new RoleIdentity{antiSurface=1};d.friendlyIcon=d.hostileIcon=d.mapIcon=Catalog.Definitions[kind==1?1:2].mapIcon;
                d.description=kind==3?"155mm guided howitzer,36 shells, 30 km range. Shared native/F7 point missions and enemy queues. Three operators.":kind==1?"20mm PIVADS:3000 APHE rounds, native ground/air acquisition. Requires two operators. Trained crew aim and reload faster.":"Crew-operated native AT-145 missile launcher,4 missiles. Engineers:160 supplies/25 seconds. Sling-loadable; finite native rearm.";
                var prefab=Object.Instantiate(Definitions[0].unitPrefab,Catalog.Templates.transform,false);d.unitPrefab=prefab;prefab.name=d.name;
                prefab.GetComponent<NetworkIdentity>().PrefabHash=1280298240+kind;var v=prefab.GetComponent<GroundVehicle>();v.definition=d;
                var field=prefab.GetComponent<FieldWeapon>();field.Vehicle=v;field.Kind=kind;
                // Only the donor AA gun has this two-station geometry.
                if(field.CannonCrew!=null)
                {
                    var controls=field.CannonCrew.Elevation.Find("23 mm crew controls");
                    if(controls!=null)Object.DestroyImmediate(controls.gameObject);
                    Object.DestroyImmediate(field.CannonCrew);
                    field.CannonCrew=null;
                }
                foreach(var part in prefab.GetComponentsInChildren<UnitPart>(true))part.parentUnit=v;
                var body=prefab.GetComponentsInChildren<UnitPart>(true).First(p=>p.rb!=null);body.mass=d.mass;F.Set(body,"baseMass",d.mass);body.rb.mass=d.mass;
                if(kind==1)
                {
                    var gun=field.Gun;gun.attachedUnit=v;gun.info=Object.Instantiate(gun.info);var info=gun.info;info.name=info.weaponName="Emplaced20mm PIVADS APHE";info.shortName="20APHE";
                    info.blastDamage=.18f;info.pierceDamage=110;info.muzzleVelocity=1030;info.massPerRound=.26f;info.costPerRound=Economy.Dollars(7);info.fireInterval=.02f;info.effectiveness=new RoleIdentity{antiSurface=1,antiAir=.8f};
                    var req=info.targetRequirements;req.lineOfSight=true;req.minRange=0;req.maxRange=3400;info.targetRequirements=req;
                    F.Set(gun,"magazineCapacity",500);F.Set(gun,"bulletsLoaded",500);F.Set(gun,"maxMagazines",5);F.Set(gun,"magazines",5);F.Set(gun,"fireRate",3000f);F.Set(gun,"reloadTime",6f);F.Set(gun,"bulletSpread",.0025f);F.Set(gun,"bulletSelfDestruct",7f);gun.ammo=3000;gun.velocityInherit=body.rb;
                    foreach(var render in field.Turret.GetComponentsInChildren<MeshRenderer>(true))render.enabled=false;
                    var elevation=F.Get<Transform>(field.Turret,"elevationTransform");
                    ModelAssets.MeshObject("PIVADS traverse housing",prefab.transform,new Vector3(0,.55f,0),
                        ModelAssets.Get("PIVADS detailed traverse housing",FieldEquipmentModels.PivadsPedestal));
                    ModelAssets.MeshObject("PIVADS rotary cannon",elevation,Vector3.zero,
                        ModelAssets.Get("PIVADS detailed mount",FieldEquipmentModels.PivadsHead));
                    ModelAssets.MeshObject("PIVADS rotor",elevation,Vector3.zero,
                        ModelAssets.Get("PIVADS rotor",FieldEquipmentModels.Rotor));
                    var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];muzzle.localPosition=Vector3.forward*1.58f;
                }
                else if(kind==2)
                {
                    Object.DestroyImmediate(field.Turret.gameObject);
                    var donor=e.buildings.First(x=>x.name=="Emplacement1_ATGM").unitPrefab.GetComponentInChildren<Turret>(true);
                    var turret=Object.Instantiate(donor.gameObject,prefab.transform,false).GetComponent<Turret>();turret.name="Native AT-145 field launcher";turret.transform.localPosition=Vector3.up*.55f;turret.transform.localRotation=Quaternion.identity;
                    foreach(var collider in turret.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(collider);
                    foreach(var p in turret.GetComponentsInChildren<UnitPart>(true)){p.parentUnit=v;p.mass=0;Catalog.CleanPart(p,60);}
                    foreach(var decoration in turret.GetComponentsInChildren<Renderer>(true)){string name=(decoration.name+" "+(decoration.GetComponent<MeshFilter>()?.sharedMesh?.name??"")).ToLowerInvariant();if(new[]{"crew","infantry","soldier","gunner"}.Any(name.Contains))decoration.enabled=false;}
                    F.Set(turret,"attachedUnit",v);F.Set(turret,"criticalParts",new[]{body});F.Set(turret,"targetDetectors",new List<TargetDetector>());F.Set(turret,"targetAcquisitionMode",Enum.ToObject(AccessTools.Field(typeof(Turret),"targetAcquisitionMode").FieldType,3));F.Set(turret,"onlyDefensive",false);F.Set(turret,"targetAssessmentInterval",.8f);
                    F.Set(turret,"firingCones",new FiringCone[0]);F.Set(turret,"manual",false);
                    var launcher=turret.GetComponentInChildren<MissileLauncher>(true);launcher.attachedUnit=v;launcher.info=Object.Instantiate(launcher.info);launcher.info.name=launcher.info.weaponName="Emplaced AT-145";launcher.info.shortName="AT-145";launcher.Rearmable=true;
                    var req=launcher.info.targetRequirements;req.lineOfSight=true;req.minRange=60;req.maxRange=Plugin.ATRange.Value;launcher.info.targetRequirements=req;
                    launcher.ammo=4;F.Set(launcher,"maxAmmo",4);F.Set(launcher,"reloadTime",0f);F.Set(launcher,"fireInterval",10f);
                    field.Gun=null;field.Launcher=launcher;field.Turret=turret;turret.gameObject.SetActive(true);
                }
                if(kind==3){field.Gun.info=Object.Instantiate(field.Gun.info);FieldHowitzer.Build(field,e);}
                FieldMobility.Configure(prefab,d.mass);
                var weapon=field.Armament;F.Set(field.Turret,"attachedUnit",v);
                foreach(var station in F.Get<WeaponStation[]>(field.Turret,"weaponStations")){station.WeaponInfo=weapon.info;station.Weapons=new List<Weapon>{weapon};station.Turrets=new List<Turret>();}
                Definitions[kind]=d;e.vehicles.Add(d);prefab.SetActive(true);
            }
            FieldStructures.Build(e);FieldDefenses.Build(e);
        }
    }
}
