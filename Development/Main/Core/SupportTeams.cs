using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace NOInfantry.Squads
{
    public sealed class ConstructionSupplies:Weapon
    {
        [SerializeField]private int capacity=40;
        public override int GetAmmoLoaded()=>ammo;
        public override int GetAmmoTotal()=>ammo;
        public override int GetFullAmmo()=>capacity;
        public override float GetMass()=>ammo;
        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation station,GlobalPosition aimpoint){}
        public override void Rearm(int quantity,WeaponStation station){ammo=Mathf.Clamp(ammo+quantity,0,capacity);station.AccountAmmo();station.Updated();SquadNet.Dirty=true;}
    }
    internal static class SupportTeams
    {
        internal const float CannonRange=30000f,CannonSpeed=650f;
        internal static bool Supply(TeamSpec spec)=>spec!=null&&(spec.Key=="PARA_SUPPLY"||spec.Key=="SUPPLY_TEAM");
        internal static bool Cannon(TeamSpec spec)=>spec!=null&&(spec.Key=="PARA_CANNON120"||spec.Key=="CANNON120");
        internal static bool Cannon(WeaponInfo info)=>info!=null&&(info.shortName=="120AT"||info.shortName=="155AT");
        internal static bool GroundOnly(TeamSpec spec)=>spec!=null&&(spec.Key=="CANNON120"||spec.Key=="SUPPLY_TEAM");
        internal static bool Engineer(TeamSpec spec)=>spec?.Key=="ENGINEER";
        internal static float ExtraMass(TeamSpec spec)=>spec?.Key==GroundDroneLauncher.TeamKey?24f:Supply(spec)?spec.Members.Length*100f:Cannon(spec)?787.5f:Engineer(spec)?480:0;
        internal static float CarriedMemberMass(Squad s)
        {
            float body=Motorbikes.Is(s.Spec)?210f:95f,extra=0;
            if(Supply(s.Spec)){var station=s.GetComponent<Rearmer>();extra=station==null?ExtraMass(s.Spec):Mathf.Max(0,station.Capacity);}
            else if(s.Spec.Key==GroundDroneLauncher.TeamKey)extra=ExtraMass(s.Spec);
            else if(Engineer(s.Spec))extra=Materials(s);
            else if(Cannon(s.Spec)){var gunner=s.Members.FirstOrDefault(m=>m.Role==Role.Mortar&&!m.Model.Dead&&m.Part.hitPoints>0);if(gunner?.Weapon is Gun gun)extra=400f+SquadSupply.GunAmmo(gun)*15.5f;}
            return body+extra/Mathf.Max(1,s.AliveCount);
        }
        internal static void Apply(Squad s)
        {
            if(s.Spec.Key==GroundDroneLauncher.TeamKey)s.gameObject.AddComponent<GroundDroneLauncher>();
            if(s.Spec.Key==FieldSpotter.Key)s.gameObject.AddComponent<FieldSpotter>();
            if(s.Spec.Key=="PARA_AA")s.gameObject.AddComponent<PortableAAView>();
            if(Supply(s.Spec))
            {
                var rearmer=s.gameObject.AddComponent<Rearmer>();rearmer.attachedUnit=s.Vehicle;rearmer.Range=45;rearmer.Capacity=s.Members.Length*100;rearmer.AvailableForMission=true;
                F.Set(rearmer,"accessTransform",s.transform);F.Set(rearmer,"singleUse",false);
                var controller=s.gameObject.AddComponent<SupplyTeamState>();controller.Station=rearmer;
            }
            if(Engineer(s.Spec))
            {
                s.gameObject.AddComponent<EngineeringWork>();
                var seed=s.Members[0].Weapon.info;
                var info=UnityEngine.Object.Instantiate(seed);info.name=info.weaponName="Construction supplies";info.shortName="SUPPLIES";info.gun=false;info.massPerRound=1;info.costPerRound=Economy.Dollars(100);info.effectiveness=new RoleIdentity();info.targetRequirements=new TargetRequirements();
                foreach(var m in s.Members)
                {
                    if(m.SecondaryTurret!=null)UnityEngine.Object.DestroyImmediate(m.SecondaryTurret.gameObject);
                    m.SecondaryTurret=null;var supplies=m.Part.gameObject.AddComponent<ConstructionSupplies>();supplies.attachedUnit=s.Vehicle;supplies.info=info;supplies.ammo=40;supplies.Rearmable=true;m.Secondary=supplies;
                }
            }
            if(Cannon(s.Spec))
            {
                var m=s.Members.First(x=>x.Role==Role.Mortar);var gun=(Gun)m.Weapon;
                gun.info.name=gun.info.weaponName="120mm AT/artillery cannon";gun.info.shortName="120AT";gun.info.massPerRound=15.5f;
                gun.info.description="25 shells and four AT missiles. Direct fire against visible vehicles. Field Spotters enable artillery missions.";
                gun.info.blastDamage=14;gun.info.pierceDamage=1600;gun.info.muzzleVelocity=CannonSpeed;gun.info.maxSpeed=CannonSpeed;gun.info.gravMult=1;gun.info.dragCoef=0;
                var req=gun.info.targetRequirements;req.minRange=40;req.maxRange=CannonRange;req.lineOfSight=false;gun.info.targetRequirements=req;
                F.Set(gun,"guidedProjectile",InfantryProjectiles.CannonShell);F.Set(gun,"magazineCapacity",1);F.Set(gun,"bulletsLoaded",1);F.Set(gun,"magazines",24);F.Set(gun,"maxMagazines",24);F.Set(gun,"startLoaded",true);F.Set(gun,"timeUntilReload",0f);gun.ammo=25;
                F.Set(gun,"reloadTime",9f/Plugin.MortarRateMultiplier.Value);F.Set(gun,"fireRate",60f/(9f/Plugin.MortarRateMultiplier.Value));
                m.Turret.transform.localPosition=new Vector3(0,.9f,.75f);F.Set(m.Turret,"minElevation",-5f);
                var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];muzzle.SetParent(m.Part.transform,false);muzzle.localPosition=new Vector3(0,.9f,2.65f);
                CannonRules.Configure(m,muzzle);
                s.gameObject.AddComponent<SupportCannonView>();
            }
            if(Supply(s.Spec)||Engineer(s.Spec))
                foreach(var m in s.Members)
                    ModelAssets.MeshObject("Support supply pack",m.Part.transform,new Vector3(0,1.1f,-.28f),
                        ModelAssets.Get("support backpack",SupportEquipmentModels.SupplyPack));
        }
        internal static void Initialize(Squad s)
        {
            if(s.Fpv!=null||s.Spec.Key==GroundDroneLauncher.TeamKey)
                DroneReserve.Attach(s.Vehicle,s,s.DroneTeam?s.DroneTeam:s.GetComponent<GroundDroneLauncher>());
            if(!Engineer(s.Spec))return;
            var items=s.Members.Select(m=>m.Secondary).OfType<ConstructionSupplies>().Cast<Weapon>().ToList();
            var station=new WeaponStation(s.Vehicle,false,false,false,false){Weapons=items,Turrets=new List<Turret>(),WeaponInfo=items[0].info};
            foreach(var item in items)item.SetWeaponStation(station);
            s.Vehicle.RegisterWeaponStation(station);station.AssessAmmo();station.AccountAmmo();
        }
        internal static void PlaceCannonMuzzle(Gun gun,Vector3 aim)
        {
            if(!Cannon(gun.info)||aim.sqrMagnitude<.01f)return;
            var s=gun.attachedUnit.GetComponent<Squad>();var member=s.Members.First(m=>m.Weapon==gun);
            var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];muzzle.position=member.Part.transform.TransformPoint(new Vector3(0,.9f,.75f))+aim.normalized*1.9f;muzzle.rotation=Quaternion.LookRotation(aim);
        }
        internal static int Materials(Squad s)=>s.Members.Where(m=>!m.Model.Dead&&m.Part.hitPoints>0).Sum(m=>m.Secondary is ConstructionSupplies?m.Secondary.ammo:0);
        internal static bool Spend(Squad s,int count)
        {
            if(!s.Server||count<0||Materials(s)<count)return false;
            foreach(var m in s.Members){if(m.Model.Dead||m.Part.hitPoints<=0||!(m.Secondary is ConstructionSupplies))continue;int used=Math.Min(count,m.Secondary.ammo);m.Secondary.ammo-=used;count-=used;var station=F.Get<WeaponStation>(m.Secondary,"weaponStation");station?.AccountAmmo();station?.Updated();if(count==0)break;}
            SquadNet.Dirty=true;return true;
        }
    }
    internal sealed class SupplyTeamState:MonoBehaviour
    {
        internal Rearmer Station;private Squad squad;private float next;
        private void Start(){squad=GetComponent<Squad>();if(Station==null)Station=GetComponent<Rearmer>();}
        private void Update(){if(squad==null||Station==null||Time.time<next)return;next=Time.time+.5f;bool active=squad.Initialized&&squad.Mode==SquadMode.Ground&&!squad.Vehicle.disabled&&squad.AliveCount>0;Station.Range=active?45f:0f;Station.AvailableForMission=active&&Station.Capacity>0;}
    }
    [HarmonyLib.HarmonyPatch(typeof(Rearmer),nameof(Rearmer.ProcessRearmRequest))]
    internal static class EmbarkedSupplySafety
    {
        private static bool Prefix(Rearmer __instance,ref int __1,ref bool __result)
        {
            var squad=__instance.attachedUnit==null?null:__instance.attachedUnit.GetComponent<Squad>();
            if(squad==null||!SupportTeams.Supply(squad.Spec)||squad.Mode==SquadMode.Ground&&!squad.Vehicle.disabled&&squad.AliveCount>0)return true;
            __1=0;__result=false;return false;
        }
    }
    internal sealed class SupportCannonView:MonoBehaviour
    {
        private Squad squad;private Member member;private GameObject root;private Transform barrel;
        private void Start(){squad=GetComponent<Squad>();member=squad.Members.First(m=>m.Role==Role.Mortar);}
        private void LateUpdate()
        {
            if(member==null)return;
            if(!squad.Server){var elevation=F.Get<Transform>(member.Turret,"elevationTransform");if(elevation!=null)SupportTeams.PlaceCannonMuzzle((Gun)member.Weapon,elevation.forward);}
            if(root==null)
            {
                root=new GameObject("120mm field gun");root.transform.SetParent(member.Part.transform,false);root.transform.localPosition=new Vector3(0,0,.75f);
                ModelAssets.MeshObject("Split trail carriage",root.transform,Vector3.zero,
                    ModelAssets.Get("120mm detailed carriage",FieldEquipmentModels.SupportCarriage));
                barrel=new GameObject("Elevating120mm barrel").transform;
                barrel.SetParent(root.transform,false);
                barrel.localPosition=new Vector3(0,.9f,0);
                ModelAssets.MeshObject("120mm cannon",barrel,Vector3.zero,
                    ModelAssets.Get("120mm detailed elevating tube",FieldEquipmentModels.SupportTube));
            }
            bool active=Emplacements.Deployed(squad,member,squad.WalkingSpeed);root.SetActive(active);
            if(active){if(member.Model.Tripod!=null)member.Model.Tripod.SetActive(false);var muzzles=F.Get<Transform[]>(member.Weapon,"muzzles");if(muzzles!=null&&muzzles.Length>0){var flat=muzzles[0].forward;flat.y=0;if(flat.sqrMagnitude>.01f)root.transform.rotation=Quaternion.LookRotation(flat);barrel.rotation=Quaternion.LookRotation(muzzles[0].forward);}}
        }
    }
}
