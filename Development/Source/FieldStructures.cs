using System.Linq;
using HarmonyLib;
using Mirage;
using UnityEngine;
using Object=UnityEngine.Object;
namespace NOInfantry.Squads
{
    internal static class FieldStructures
    {
        internal const string CategoryName="Field Structures";
        internal static int Category {get;private set;}=-1;
        internal static readonly VehicleDefinition[] Definitions=new VehicleDefinition[2];
        internal static void Build(Encyclopedia e)
        {
            Category=e.vehicleTypes.FindIndex(type=>type.typeName==CategoryName);
            if(Category<0)
            {
                Category=e.vehicleTypes.Count;
                e.vehicleTypes.Add(new Encyclopedia.UnitType {typeName=CategoryName,typeSprite=MapSymbol(false)});
            }
            for(int kind=0;kind<2;kind++)
            {
                if(Definitions[kind]!=null){if(!e.vehicles.Contains(Definitions[kind]))e.vehicles.Add(Definitions[kind]);continue;}
                var d=Object.Instantiate(FieldEmplacements.Definition);d.name=d.jsonKey=kind==0?"LEO_AMMO_CACHE":"LEO_FIELD_BARRICADE";d.unitName=d.code=d.bogeyName=kind==0?"Field Ammunition Cache":"Field Barricade";
                d.description=kind==0?"Engineer-built finite100kg ammunition cache. Native supply/rearming within45m;120 construction supplies.":"Engineer-built solid protective barricade. Blocks movement and direct fire until destroyed;40 construction supplies.";
                d.mass=kind==0?180:1200;d.value=Economy.Dollars(kind==0?60000:15000);d.CanSlingLoad=false;d.length=kind==0?2:1;d.width=kind==0?2:4.4f;d.height=1.2f;d.armorTier=kind==0?0:1;d.damageTolerance=kind==0?60:200;
                d.roleIdentity=new RoleIdentity();
                d.vehicleType=(VehicleType)Category;
                d.WorkshopTag=CategoryName;
                d.mapOrient=false;
                d.friendlyIcon=d.hostileIcon=d.mapIcon=MapSymbol(kind==0);
                var prefab=Object.Instantiate(FieldEmplacements.Definition.unitPrefab,Catalog.Templates.transform,false);prefab.name=d.name;d.unitPrefab=prefab;prefab.GetComponent<NetworkIdentity>().PrefabHash=1280298250+kind;var v=prefab.GetComponent<GroundVehicle>();v.definition=d;
                var field=prefab.GetComponent<FieldWeapon>();Object.DestroyImmediate(field);
                // The donor is a pushable gun. Static cover and caches have no
                // carriage, and must not run its FixedUpdate during editor drags.
                var mobility=prefab.GetComponent<FieldMobility>();if(mobility!=null)Object.DestroyImmediate(mobility);
                var crew=prefab.GetComponent<FieldCannonCrew>();if(crew!=null)Object.DestroyImmediate(crew);
                foreach(var turret in prefab.GetComponentsInChildren<Turret>(true))Object.DestroyImmediate(turret.gameObject);
                // A cloned initializer may retain serialized particle references from removed child objects.
                // Prune null and out-of-template references before Unity invokes Start on templates or network clones.
                foreach(var initializer in prefab.GetComponentsInChildren<SetGlobalParticles>(true))
                {
                    var original=F.Get<System.Collections.Generic.List<ParticleSystem>>(initializer,"systems");
                    var valid=StructureVisualLifecycle.Retain(original,ps=>ps!=null&&ps.transform.IsChildOf(prefab.transform));
                    F.Set(initializer,"systems",valid);
                }
                foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
                foreach(var collider in prefab.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(collider);
                var body=prefab.GetComponentsInChildren<UnitPart>(true).First(p=>p.rb!=null);body.mass=d.mass;F.Set(body,"baseMass",d.mass);body.rb.mass=d.mass;body.rb.isKinematic=false;body.rb.useGravity=false;body.rb.constraints=RigidbodyConstraints.FreezeAll;Catalog.CleanPart(body,d.damageTolerance);
                var shape=body.gameObject.AddComponent<BoxCollider>();shape.center=new Vector3(0,.55f,0);shape.size=kind==0?new Vector3(1.8f,1.1f,1.4f):new Vector3(4.4f,1.1f,.8f);
                var mesh=ModelAssets.Get(kind==0?"field ammunition pallet":"field barrier sections",kind==0?(System.Action<MeshBuild>)Ammunition:Barricade);
                var view=ModelAssets.MeshObject(kind==0?"Ammunition crates":"Protective barricade",prefab.transform,Vector3.zero,mesh);
                var state=prefab.AddComponent<FieldStructure>();state.Vehicle=v;state.Visual=view.gameObject;state.Shape=shape;
                if(kind==0){var station=prefab.AddComponent<Rearmer>();station.attachedUnit=v;station.Range=45;station.Capacity=100;station.AvailableForMission=true;F.Set(station,"accessTransform",prefab.transform);F.Set(station,"singleUse",false);state.Station=station;}
                Definitions[kind]=d;e.vehicles.Add(d);prefab.SetActive(true);
            }
        }

        private static Sprite MapSymbol(bool cache)
        {
            const int size=40;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){name=cache?"Field cache map symbol":"Barricade map symbol"};
            var pixels=new Color32[size*size];
            var ink=new Color32(255,255,255,255);
            for(int y=8;y<32;y++)
            for(int x=5;x<35;x++)
            {
                bool mark=cache
                    ? y<11||y>=29||x<8||x>=32||y>=22&&y<25||x>=18&&x<22&&y>=16&&y<22
                    : y>=12&&y<27&&(y<15||y>=24||x<8||x>=32||(x+y)%8<3);
                if(mark)pixels[y*size+x]=ink;
            }
            texture.SetPixels32(pixels);
            texture.Apply(false,true);
            return Sprite.Create(texture,new Rect(0,0,size,size),new Vector2(.5f,.5f));
        }
        private static void Ammunition(MeshBuild mesh)
        {
            foreach(float z in new[]{-.48f,0,.48f})
                mesh.Box(new Vector3(0,.055f,z),new Vector3(1.72f,.17f,.15f),11);
            for(int i=0;i<6;i++)mesh.BevelBox(new Vector3(-.732f+i*.293f,.17f,0),new Vector3(.280f,.10f,1.32f),12,.008f);
            for(int x=-1;x<=1;x++)for(int z=0;z<2;z++)
            {
                var at=new Vector3(x*.55f,.42f,z*.57f-.285f);
                mesh.BevelBox(at,new Vector3(.48f,.39f,.49f),(x+z)%2==0?0:1,.018f);
                mesh.BevelBox(at+Vector3.up*.20f,new Vector3(.49f,.064f,.50f),5,.010f);
                foreach(float rib in new[]{-.15f,0f,.15f})mesh.BevelBox(at+new Vector3(rib,.234f,0),new Vector3(.026f,.009f,.38f),1,.003f);
                foreach(float side in new[]{-.246f,.246f}){mesh.Beam(at+new Vector3(side,-.045f,-.15f),at+new Vector3(side,-.045f,.15f),.011f,1);mesh.BevelBox(at+new Vector3(side,.047f,0),new Vector3(.010f,.060f,.12f),2,.004f);}
                foreach(float edge in new[]{-.19f,.19f})
                    mesh.Box(at+new Vector3(edge,.03f,.252f),new Vector3(.027f,.25f,.019f),2);
                mesh.BevelBox(at+new Vector3(0,.11f,.254f),new Vector3(.13f,.064f,.020f),2,.006f);mesh.Box(at+new Vector3(0,.11f,.266f),new Vector3(.088f,.024f,.003f),10);
                mesh.BevelBox(at+new Vector3(0,-.057f,.252f),new Vector3(.19f,.057f,.010f),8,.003f);
                for(int j=0;j<3;j++)mesh.Box(at+new Vector3(-.043f+j*.043f,-.057f,.259f),new Vector3(.027f,.009f,.003f),2);
            }
            foreach(float x in new[]{-.47f,.47f})
            {
                mesh.Box(new Vector3(x,.676f,0),new Vector3(.048f,.020f,1.1f),2);
                mesh.Box(new Vector3(x,.403f,.553f),new Vector3(.048f,.55f,.020f),2);
            }
        }

        private static void Barricade(MeshBuild mesh)
        {
            mesh.Box(new Vector3(0,.104f,0),new Vector3(4.36f,.20f,.78f),12);
            for(int section=0;section<4;section++)
            {
                float x=(section-1.5f)*1.08f;
                mesh.BevelBox(new Vector3(x,.55f,0),new Vector3(1.055f,.81f,.65f),13,.043f);
                mesh.BevelBox(new Vector3(x,.96f,0),new Vector3(1.067f,.10f,.71f),10,.015f);
                foreach(float side in new[]{-.331f,.331f})
                {
                    for(int j=0;j<5;j++)
                        mesh.Cylinder(new Vector3(x-.43f+j*.216f,.185f,side),new Vector3(x-.43f+j*.216f,.935f,side),.0085f,6,6);
                    for(int j=0;j<3;j++)
                        mesh.Cylinder(new Vector3(x-.5245f,.30f+j*.24f,side),new Vector3(x+.5245f,.30f+j*.24f,side),.0085f,6,6);
                }
                mesh.Box(new Vector3(x,.92f,.36f),new Vector3(.27f,.048f,.018f),8);
            }
        }

        internal static Unit Spawn(int kind,FactionHQ hq,Vector3 at,Quaternion rotation)
        {var v=Spawner.i.SpawnVehicle(Definitions[kind].unitPrefab,at.ToGlobalPosition(),rotation,Vector3.zero,hq,StructureVisualLifecycle.NextName(kind,name=>UnitRegistry.allUnits.Any(u=>u!=null&&u.UniqueName==name)),1,true,null);v.HQ.Value=hq;UnitRegistry.persistentUnitLookup[v.persistentID]=new PersistentUnit(v,v.persistentID);return v;}
    }
    internal sealed class FieldStructure:MonoBehaviour
    {
        public GroundVehicle Vehicle;public GameObject Visual;public BoxCollider Shape;public Rearmer Station;private float next;
        private readonly CacheInactivity inactivity = new CacheInactivity();
        internal void MarkAIDelivered()
        {
            if(Vehicle!=null && Vehicle.IsServer && Station!=null && !Vehicle.disabled)
                inactivity.Arm(true,Time.time,Station.Capacity);
        }
        internal void ObserveStock(Rearmer station)
        {
            if(Vehicle!=null && Vehicle.IsServer && !Vehicle.disabled && Station==station && inactivity.Armed)
                inactivity.Observe(Time.time,station.Capacity);
        }
        private void Start()
        {
            // NewUnitPanel disables the cursor clone's colliders. Re-enabling
            // one here or in Update makes the next placement ray hit the clone
            // and walk it toward the camera. The editor spawns a separate unit
            // on commit and owns its selection, visibility and deletion too.
            if(GameManager.gameState==GameState.Editor){enabled=false;return;}
            // In play these structures have native damage, identity and RPCs,
            // but no driving controller or suspension jobs.
            Vehicle.enabled=false;
            Vehicle.onDisableUnit+=Disabled;
        }
        private void OnDestroy(){if(Vehicle!=null)Vehicle.onDisableUnit-=Disabled;}
        private void Disabled(Unit unit)
        {
            // Ordinary networked retirement has no optional damage record;
            // keep lifecycle diagnostics independent of that metadata.
            if(Vehicle!=null)Plugin.Log.LogInfo("Field structure disabled: "+(Vehicle.definition?.jsonKey??"unknown")+" at="+transform.position);
        }
        private void Update()
        {
            if(Vehicle==null||Time.time<next)return;next=Time.time+.5f;bool alive=!Vehicle.disabled;
            if(Visual!=null)Visual.SetActive(alive);if(Shape!=null)Shape.enabled=alive;
            if(Station!=null)
            {
                Station.Range=alive?45:0;Station.AvailableForMission=alive&&Station.Capacity>0;
                if(alive && Vehicle.IsServer && MissionManager.IsRunning && inactivity.Armed)
                {
                    inactivity.Observe(Time.time,Station.Capacity); // Also covers direct native stock changes.
                    if(inactivity.Expired(Time.time))
                    {
                        // Same ordinary networked entity removal as the game's RemoveUnitOutcome.
                        // Disable now (remove from play/map), destroy after the native two-second cleanup delay.
                        Station.AvailableForMission=false;
                        Vehicle.DisableUnit();
                        Object.Destroy(Vehicle.gameObject,2f);
                    }
                }
            }
        }
    }

    // Observe native stock metadata updates as they happen, including a withdrawal
    // and refill between the FieldStructure's periodic maintenance ticks.
    [HarmonyPatch(typeof(Rearmer),"SetCapacity")]
    internal static class AICacheStockObservation
    {
        private static void Postfix(Rearmer __instance)
        {
            if(__instance!=null && __instance.attachedUnit!=null && __instance.attachedUnit.IsServer &&
               __instance.TryGetComponent<FieldStructure>(out var structure)) structure.ObserveStock(__instance);
        }
    }
    [HarmonyPatch(typeof(GroundVehicle),"UnitCommand_ProcessSetDestination")]
    internal static class FixedFieldStructure
    {
        private static bool Prefix(GroundVehicle __instance)=>__instance.GetComponent<FieldStructure>()==null;
    }
    // Ammunition caches supply weapons, not the material used to build more
    // caches. Keep primary-gun service on engineers and normal logistics intact.
    [HarmonyPatch(typeof(Rearmer),nameof(Rearmer.ProcessRearmRequest))]
    internal static class CacheConstructionStock
    {
        private static void Prefix(Rearmer __instance,Unit __0,out System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<WeaponStation,int>> __state)
        {
            __state=null;if(__instance.attachedUnit?.GetComponent<FieldStructure>()==null||__0==null)return;
            foreach(var station in __0.weaponStations)
            {
                if(station.Weapons.Count==0||!station.Weapons.All(w=>w is ConstructionSupplies))continue;
                if(__state==null)__state=new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<WeaponStation,int>>();
                __state.Add(new System.Collections.Generic.KeyValuePair<WeaponStation,int>(station,station.FullAmmo));station.FullAmmo=station.GetAmmoTotal();
            }
        }
        private static void Finalizer(System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<WeaponStation,int>> __state)
        {if(__state!=null)foreach(var item in __state)item.Key.FullAmmo=item.Value;}

    }
}
