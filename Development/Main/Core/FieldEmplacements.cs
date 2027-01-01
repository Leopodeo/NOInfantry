using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Object=UnityEngine.Object;
namespace NOInfantry.Squads
{
    internal static class FieldEmplacements
    {
        internal const int BuildCost=120;
        internal const float BuildSeconds=20;
        internal static VehicleDefinition Definition;
        internal static readonly HashSet<FieldWeapon> Live=new HashSet<FieldWeapon>();
        internal static bool Crew(TeamSpec s)=>s?.Key=="CREWMEN";
        internal static void Build(Encyclopedia e,VehicleDefinition chassis)
        {
            if(Definition!=null){if(!e.vehicles.Contains(Definition))e.vehicles.Add(Definition);FieldVariants.Build(e);return;}
            var native=CannonPresentation.Donor;
            var source=e.buildings.FirstOrDefault(d=>d.unitPrefab!=null&&d.unitPrefab.GetComponentsInChildren<Gun>(true).Contains(native));
            var donor=source==null?null:source.unitPrefab.GetComponentInChildren<Turret>(true);
            if(donor==null)throw new InvalidOperationException("Native23mm emplacement turret unavailable");
            var d=Object.Instantiate(chassis);d.name=d.jsonKey="LEO_FIELD_AA23";d.unitName=d.bogeyName=d.code="Deployable 23mm AA Gun";
            d.description="Sling-loadable field gun: 200 rounds with two living infantry operators. Engineers build it for120 supplies. Cannot fire while uncrewed or suspended.";
            d.vehicleType=(VehicleType)Catalog.Category;d.WorkshopTag="Infantry";d.CanSlingLoad=true;
            d.length=3.2f;d.width=2.4f;d.height=1.8f;d.spawnOffset=Vector3.up*.08f;d.mass=600;d.value=Economy.Dollars(180000);
            d.manpower=0;d.captureStrength=d.captureDefense=0;d.captureCapacity=0;d.visibleRange=InfantryVisibility.FieldOptical;d.radarSize=InfantryVisibility.FieldRadar;d.damageTolerance=100;d.armorTier=0;d.IsObstacle=true;
            // Native WeaponStation opportunity multiplies weapon effectiveness
            // by the shooter's unit role. A zero role suppresses every target.
            d.roleIdentity=new RoleIdentity{antiSurface=.6f,antiAir=1f};d.friendlyIcon=d.hostileIcon=d.mapIcon=Catalog.Definitions[11].mapIcon;d.mapOrient=true;
            var prefab=Object.Instantiate(chassis.unitPrefab,Catalog.Templates.transform,false);prefab.name=d.name;d.unitPrefab=prefab;
            var v=prefab.GetComponent<GroundVehicle>();v.definition=d;v.MapUniqueName="";v.MapHQ=null;v.MapAirbase=null;
            prefab.GetComponent<NetworkIdentity>().PrefabHash=1280298240;
            foreach(var lod in prefab.GetComponentsInChildren<LODGroup>(true))Object.DestroyImmediate(lod);
            foreach(var render in prefab.GetComponentsInChildren<Renderer>(true))render.enabled=false;
            foreach(var collider in prefab.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(collider);
            foreach(var old in prefab.GetComponentsInChildren<Turret>(true))old.gameObject.SetActive(false);
            foreach(var radar in prefab.GetComponentsInChildren<Radar>(true))Object.DestroyImmediate(radar);
            foreach(var ps in prefab.GetComponentsInChildren<ParticleSystem>(true)){var emission=ps.emission;emission.enabled=false;}
            foreach(var name in new[]{"engineIdleSound","engineDriveSound"}){var audio=F.Get<AudioSource>(v,name);if(audio!=null)audio.mute=true;F.Set(v,name,null);}
            F.Set(v,"wheels",new GameObject[0]);F.Set(v,"tracks",null);F.Set(v,"wreckage",null);F.Set(v,"parachuteSystem",null);
            F.Set(v,"topSpeedOnroad",0f);F.Set(v,"topSpeedOffroad",0f);F.Set(v,"acceleration",0f);F.Set(v,"suspensionTravel",.08f);F.Set(v,"springRate",90000f);F.Set(v,"dampingRate",10800f);
            var parts=prefab.GetComponentsInChildren<UnitPart>(true);var body=parts.First(p=>p.GetComponent<Rigidbody>()!=null);
            foreach(var part in parts){part.parentUnit=v;part.mass=part==body?600f:0f;Catalog.CleanPart(part,100f);}
            var rb=body.GetComponent<Rigidbody>();rb.mass=600;rb.centerOfMass=new Vector3(0,.45f,0);rb.constraints=RigidbodyConstraints.None;rb.collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;rb.angularDrag=2;
            // Native sling code toggles a root BoxCollider on attach/detach.
            // A capsule keeps the field carriage supported after hook release.
            var colliderRoot=body.gameObject.AddComponent<CapsuleCollider>();colliderRoot.radius=.85f;colliderRoot.height=1.1f;colliderRoot.center=Vector3.up*.55f;
            var t=Object.Instantiate(donor.gameObject,prefab.transform,false);t.name="Native23mm field weapon";t.SetActive(true);t.transform.localPosition=Vector3.up*.55f;t.transform.localRotation=Quaternion.identity;
            foreach(var c in t.GetComponentsInChildren<Collider>(true))Object.DestroyImmediate(c);
            foreach(var decoration in t.GetComponentsInChildren<Renderer>(true))if(decoration.name=="crew")decoration.enabled=false;
            foreach(var p in t.GetComponentsInChildren<UnitPart>(true)){p.parentUnit=v;p.mass=0;Catalog.CleanPart(p,60);}
            var turret=t.GetComponent<Turret>();F.Set(turret,"attachedUnit",v);F.Set(turret,"criticalParts",new[]{body});F.Set(turret,"targetDetectors",new List<TargetDetector>());
            F.Set(turret,"targetAcquisitionMode",Enum.ToObject(AccessTools.Field(typeof(Turret),"targetAcquisitionMode").FieldType,3));F.Set(turret,"onlyDefensive",false);F.Set(turret,"targetAssessmentInterval",.8f);
            // The donor's building-specific exclusion transforms can sit
            // outside the copied turret. Field carriages have360deg traverse;
            // retain native elevation/LOS checks without those stale cones.
            F.Set(turret,"firingCones",new FiringCone[0]);F.Set(turret,"manual",false);
            var gun=t.GetComponentInChildren<Gun>(true);gun.attachedUnit=v;gun.info=Object.Instantiate(gun.info);gun.Rearmable=true;gun.ForceServerAuthority=true;gun.velocityInherit=rb;
            var muzzle=F.Get<Transform[]>(gun,"muzzles")[0];var savedPosition=muzzle.localPosition;var savedRotation=muzzle.localRotation;
            AirDefense.ConfigureCannon(gun,turret,F.Get<Transform>(turret,"elevationTransform"));muzzle.localPosition=savedPosition;muzzle.localRotation=savedRotation;
            gun.info.name=gun.info.weaponName="Field23mm AA cannon";F.Set(gun,"guidedProjectile",null);F.Set(gun,"magazineCapacity",50);F.Set(gun,"maxMagazines",3);F.Set(gun,"magazines",3);F.Set(gun,"bulletsLoaded",50);F.Set(gun,"startLoaded",true);F.Set(gun,"timeUntilReload",0f);gun.ammo=200;
            var stations=F.Get<WeaponStation[]>(turret,"weaponStations");foreach(var station in stations){station.WeaponInfo=gun.info;station.Weapons=new List<Weapon>{gun};station.Turrets=new List<Turret>();}
            ModelAssets.MeshObject("Field gun transport carriage",prefab.transform,Vector3.zero,
                ModelAssets.Get("Detailed light field carriage",FieldEquipmentModels.LightCarriage));
            var state=prefab.AddComponent<FieldWeapon>();prefab.AddComponent<FieldMobility>();state.Vehicle=v;state.Gun=gun;state.Turret=turret;
            state.CannonCrew=FieldCannonCrew.Create(prefab.transform,gun,F.Get<Transform>(turret,"elevationTransform"));
            FieldMobility.Configure(prefab,d.mass);
            Definition=d;e.vehicles.Add(d);prefab.SetActive(true);FieldVariants.Build(e);Plugin.Log.LogInfo("Field weapons and engineer structures registered; universal individual operators enabled.");
        }
        internal static FieldWeapon Spawn(Squad engineer,Vector3 at)
        {
            return Spawn(engineer.Vehicle.HQ.Value as FactionHQ,at,engineer.transform.rotation);
        }
        internal static FieldWeapon Spawn(FactionHQ hq,Vector3 at,Quaternion rotation)
        {return Spawn(0,hq,at,rotation);}
        internal static FieldWeapon Spawn(int kind,FactionHQ hq,Vector3 at,Quaternion rotation,Player owner=null)
        {
            var d=FieldVariants.Get(kind);if(d==null)return null;
            var v=Spawner.i.SpawnVehicle(d.unitPrefab,at.ToGlobalPosition(),rotation,Vector3.zero,hq,"Field weapon",1,true,null);
            v.HQ.Value=hq;
            UnitRegistry.persistentUnitLookup[v.persistentID]=new PersistentUnit(v,v.persistentID);
            var field=v.GetComponent<FieldWeapon>();
            field.ClaimKillCredit(owner);
            return field;
        }
        internal static string Apply(Player player,byte[] data)
        {
            if(player?.HQ==null||data==null||data.Length<5)return "Invalid emplacement order.";
            byte action=data[0];uint id=BitConverter.ToUInt32(data,1);
            if(action>=4&&action<=7)
            {
                int length=action==4?17:5;
                if(data.Length!=length)return "Invalid emplacement order.";
                var selected=Live.FirstOrDefault(f=>f!=null&&f.Vehicle.IsServer&&!f.Vehicle.disabled&&
                    f.Vehicle.HQ.Value==player.HQ&&f.Vehicle.persistentID.Id==id);
                if(selected==null)return "Select a friendly emplacement.";
                if(action==4)
                {
                    var point=new GlobalPosition(BitConverter.ToSingle(data,5),BitConverter.ToSingle(data,9),BitConverter.ToSingle(data,13));
                    return selected.Mobility?.Order(point)==true?"Emplacement repositioning.":"Cannot reposition this emplacement here.";
                }
                if(action==5)
                {
                    selected.Mobility?.Stop();
                    return "Emplacement holding position.";
                }
                if(action==6)
                {
                    int recalled=selected.ReleaseCrew(commander:player);
                    return recalled>0?$"{recalled} operator(s) returning to their squads.":
                        "No operators from squads you can command are assigned to this emplacement.";
                }
                return IndirectFire.CancelField(selected)?"Fire missions cleared.":"No queued fire missions.";
            }
            var squad=Squad.Live.FirstOrDefault(s=>s!=null&&s.Server&&!s.Vehicle.disabled&&
                SquadOwnership.CanCommand(s,player)&&s.Vehicle.persistentID.Id==id);
            if(squad==null)return "Select a friendly squad.";
            if(action==2&&data.Length==5)
            {
                foreach(var gun in Live.ToArray())if(gun!=null)gun.ReleaseCrew(squad);
                return "Operators returning to their original squads.";
            }
            if(squad.Mode!=SquadMode.Ground)return "Select a deployed friendly squad.";
            if(action==0&&data.Length==17)return EngineeringWork.OrderGun(squad,new GlobalPosition(BitConverter.ToSingle(data,5),BitConverter.ToSingle(data,9),BitConverter.ToSingle(data,13)),player);
            if(action==3&&data.Length==18)return EngineeringWork.OrderBuild(squad,data[17],new GlobalPosition(BitConverter.ToSingle(data,5),BitConverter.ToSingle(data,9),BitConverter.ToSingle(data,13)),player);
            if(action!=1||data.Length!=9)return "Invalid crew order.";
            uint gunId=BitConverter.ToUInt32(data,5);
            var field=Live.FirstOrDefault(f=>f!=null&&f.Vehicle.IsServer&&f.Vehicle.persistentID.Id==gunId);
            if(field==null||field.Vehicle.disabled||field.Vehicle.HQ.Value!=player.HQ)return "Choose a friendly field gun.";
            if((squad.transform.position-field.transform.position).sqrMagnitude>500f*500f)return "Choose a gun within 500 m of the crew.";
            if(field.Vehicle.IsSlung()||field.Mobility?.Carried==true)return "Set the gun down before assigning operators.";
            return field.Assign(squad,player);
        }
        internal static void Request(byte action,Squad squad,uint target=0,GlobalPosition point=default(GlobalPosition),byte recipe=0)
        {
            byte[] data;using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write(action);w.Write(squad.Vehicle.persistentID.Id);if(action==0||action==3){w.Write(point.x);w.Write(point.y);w.Write(point.z);if(action==3)w.Write(recipe);}else if(action==1)w.Write(target);data=stream.ToArray();}
            var net=NetworkManagerNuclearOption.i;if(net.Server.Active){Player p;GameManager.GetLocalPlayer<Player>(out p);TransportUI.Notice(Apply(p,data));}else net.Client.Send(new InfantryPacket{Kind=32,Data=data},Channel.Reliable);
        }
        internal static void Move(FieldWeapon field,GlobalPosition point)=>RequestField(4,field,point);

        internal static void RequestField(byte action,FieldWeapon field,GlobalPosition point=default(GlobalPosition))
        {
            byte[] data;
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(action);
                writer.Write(field.Vehicle.persistentID.Id);
                if(action==4){writer.Write(point.x);writer.Write(point.y);writer.Write(point.z);}
                data=stream.ToArray();
            }
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active)
            {
                GameManager.GetLocalPlayer<Player>(out var player);
                TransportUI.Notice(Apply(player,data));
            }
            else net.Client.Send(new InfantryPacket{Kind=32,Data=data},Channel.Reliable);
        }
        internal static FieldWeapon For(Squad squad)=>squad==null?null:FieldOperators.Gun(squad);
        internal static byte[] Snapshot()
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){var rows=Live.Where(f=>f!=null&&f.Vehicle!=null&&!f.Vehicle.disabled).Take(256).ToArray();w.Write((ushort)rows.Length);foreach(var f in rows){w.Write(f.Vehicle.persistentID.Id);w.Write((byte)f.AssignedCrew);w.Write((byte)f.ReadyCrew);w.Write(f.OrderFlags);}FieldOperators.Write(w);return stream.ToArray();}
        }
        internal static void Mirror(byte[] data)
        {
            if(data==null||data.Length<4)return;
            using(var stream=new MemoryStream(data))
            using(var reader=new BinaryReader(stream))
            {
                int count=reader.ReadUInt16();
                if(count>256||data.Length<4+count*7)return;
                var byId=Live.Where(f=>f!=null&&!f.Vehicle.IsServer).ToDictionary(f=>f.Vehicle.persistentID.Id);
                foreach(var f in byId.Values)f.MirrorCrew(0,0,0);
                for(int i=0;i<count;i++)
                {
                    uint id=reader.ReadUInt32();
                    int assigned=reader.ReadByte(),ready=reader.ReadByte();
                    byte flags=reader.ReadByte();
                    if(byId.TryGetValue(id,out var field))field.MirrorCrew(assigned,ready,flags);
                }
                FieldOperators.Read(reader);
            }
        }
    }
    internal sealed class FieldWeapon:MonoBehaviour
    {
        // Field mounts only exist on their own chassis or a static defense.
        // An infantry-carried weapon cannot belong to a field mount, even
        // while its operator is using one. Keep the native fallback for
        // unrelated units and for other mods' vehicles.
        internal static FieldWeapon ForStation(Unit unit)
        {
            if(unit==null||Catalog.Is(unit.definition))return null;
            return unit.TryGetComponent<FieldWeapon>(out var mount)?mount:null;
        }
        public Unit Vehicle;public Gun Gun;public MissileLauncher Launcher;public Turret Turret;public int Kind;
        public FieldCannonCrew CannonCrew;
        internal CrewStationView StationView;
        internal Weapon Armament=>Gun!=null?(Weapon)Gun:Launcher;
        internal FieldMobility Mobility;
        internal static int CrewRequirement(int kind)
        {
            switch(kind)
            {
                case 0:
                case 1:
                case 4:
                case 5:
                case FieldVariants.ExtensionKind: return 2;
                case 3: return 3;
                default: return 1;
            }
        }
        internal int RequiredCrew=>CrewRequirement(Kind);
        internal int AssignedCrew { get; private set; }
        internal int ReadyCrew { get; private set; }
        internal bool HoldFire { get; private set; }
        internal bool AutomaticFire=>Kind!=3||automaticHowitzer;
        private bool automaticHowitzer;
        internal byte OrderFlags=>(byte)((Repositioning?1:0)|(HoldFire?2:0)|(automaticHowitzer?4:0));
        internal string EngagementStatus=>HoldFire?"Hold fire":AutomaticFire?"Automatic engagement":"Manual fire missions";
        internal bool Repositioning=>Vehicle.IsServer?Mobility!=null&&Mobility.Moving:remoteMoving;
        internal bool Operating=>ReadyCrew>=RequiredCrew;
        internal uint CrewId=>Crew?.Vehicle.persistentID.Id??0;
        internal Squad Crew=>FieldOperators.Operators(this).OrderBy(a=>a.Slot).FirstOrDefault()?.Squad;
        internal int OperatorIndex=>FieldOperators.Operators(this).OrderBy(a=>a.Slot).FirstOrDefault()?.Index??-1;
        internal Vector3 OperatorSlot=>Slot(0);
        internal string FiringBlock
        {
            get
            {
                if(Vehicle==null||Vehicle.disabled)return "Emplacement disabled";
                if(HoldFire)return "Hold fire enabled on emplacement";
                if(Vehicle.IsSlung()||Mobility?.Carried==true)return "Unload the emplacement first";
                if(Repositioning)return "Repositioning";
                if(!Operating)
                {
                    if(Vehicle.IsServer && FieldOperators.Operators(this).Any(a=>a.Ready&&a.Squad.HoldFire))
                        return "An operator's squad is holding fire";
                    return ReadyCrew+"/"+RequiredCrew+" operators ready, "+AssignedCrew+" assigned";
                }
                if(Vehicle.rb!=null&&Vehicle.rb.velocity.sqrMagnitude>=.25f)return "Waiting for carriage to settle";
                if(Vector3.Angle(transform.up,Vector3.up)>=25f)return "Carriage is tilted too far";
                return null;
            }
        }
        internal string Status
        {
            get
            {
                var transport=FieldCabin.Status(this);
                if(transport!=null)return transport;
                if(Vehicle.IsSlung())return "Sling loaded";
                if(Repositioning)return "Repositioning";
                if(Operating)return "Ready "+ReadyCrew+"/"+RequiredCrew;
                return ReadyCrew+"/"+RequiredCrew+" in position"+(AssignedCrew>ReadyCrew?" ("+(AssignedCrew-ReadyCrew)+" approaching)":"");
            }
        }
        private bool remoteMoving;
        internal void MirrorCrew(int assigned,int ready,byte flags)
        {
            AssignedCrew=Mathf.Clamp(assigned,0,RequiredCrew);
            ReadyCrew=Mathf.Clamp(ready,0,AssignedCrew);
            remoteMoving=(flags&1)!=0;
            HoldFire=(flags&2)!=0;
            automaticHowitzer=(flags&4)!=0;
        }

        internal bool ApplyMapOrder(byte action)
        {
            switch(action)
            {
                case 0:
                    if(Mobility==null)return false;
                    Mobility.Stop();
                    return true;
                case 6:
                case 7:
                    if(Kind!=3)return false;
                    automaticHowitzer=action==7;
                    break;
                case 15:
                case 16:
                    HoldFire=action==15;
                    if(HoldFire)SetWeaponSafety(false);
                    break;
                case MapOrderReceipt.ClearFire:
                    return Kind==3&&IndirectFire.CancelField(this);
                default:
                    return false;
            }
            CombatSafety.ReleaseTrigger(Armament);
            SquadNet.Dirty=true;
            return true;
        }
        internal Vector3 Slot(int index)
        {
            if(CannonCrew!=null)return CannonCrew.Slot(index);
            Vector3 offset;
            if(Kind==3)offset=index==0?new Vector3(-.86f,0,-.32f):
                index==1?new Vector3(.89f,0,-.65f):new Vector3(0,0,-2.2f);
            else offset=index==0?new Vector3(-.62f,0,-.82f):new Vector3(1.33f,0,-.66f);
            if(Vehicle is Building)return FieldDefenseAccess.Slot(this,index);
            return transform.TransformPoint(offset);
        }
        internal Vector3 Controls(int index,int hand)
        {
            float side=hand==0?-.16f:.16f;
            if(Vehicle is Building)
                return Slot(index)+transform.forward*.41f+transform.up*.94f+transform.right*side;
            if(Kind==3)
                return Turret.transform.TransformPoint(index==0?new Vector3(-.53f+side,.57f,-.3f):
                    index==1?new Vector3(.62f+side,.58f,-.68f):new Vector3(side,.50f,-1.12f));
            if(index==0)return Turret.transform.TransformPoint(new Vector3(-.4f+side,.43f,-.43f));
            return Slot(index)+transform.forward*.45f+transform.up*.95f+transform.right*side;
        }
        private float nextAcquire;
        private static readonly System.Reflection.MethodInfo nativeSearch=AccessTools.Method(typeof(Turret),"DatalinkTargetSearch");
        private float reloadBase,assessmentBase,elevationBase,traverseBase;
        private Turret[] turrets;
        private Weapon[] weapons;
        private void Start()
        {
            FieldEmplacements.Live.Add(this);
            // Presentation may be absent on a headless server or older game assets.
            try { StationView=CrewStationView.Attach(this); }
            catch(Exception e) { Plugin.Log.LogWarning("Field station presentation unavailable. "+e.Message); }
            Mobility=GetComponent<FieldMobility>();
            turrets=GetComponentsInChildren<Turret>();
            weapons=turrets.SelectMany(t=>t.GetComponentsInChildren<Weapon>()).Distinct().ToArray();
            SetWeaponSafety(false);
            if(Gun!=null)reloadBase=F.Get<float>(Gun,"reloadTime");
            assessmentBase=F.Get<float>(Turret,"targetAssessmentInterval");
            traverseBase=F.Get<float>(Turret,"traverseRate");
            elevationBase=F.Get<float>(Turret,"elevationRate");
        }
        private void OnDestroy(){ReleaseCrew();FieldEmplacements.Live.Remove(this);}
        internal bool CanFire=>!HoldFire&&Operating&&Vehicle!=null&&!Vehicle.disabled&&!Vehicle.IsSlung()&&
            Mobility?.Carried!=true&&!Repositioning&&(Vehicle.rb==null||Vehicle.rb.velocity.sqrMagnitude<.25f)&&
            Vector3.Angle(transform.up,Vector3.up)<25;
        internal bool Trained=>FieldOperators.Operators(this).Any(a=>a.Ready&&FieldEmplacements.Crew(a.Squad.Spec));

        // Use the native damage record without assigning vehicle control.
        // Keep ownership stable when teammates operate the same emplacement.
        internal void ClaimKillCredit(Player player)
        {
            if(player==null||Vehicle==null||!Vehicle.IsServer||!Vehicle.persistentID.IsValid||
                player.HQ==null||player.HQ!=Vehicle.HQ.Value)return;
            if(!UnitRegistry.TryGetPersistentUnit(Vehicle.persistentID,out var record)||record==null)
            {
                record=new PersistentUnit(Vehicle,Vehicle.persistentID);
                UnitRegistry.persistentUnitLookup[Vehicle.persistentID]=record;
            }
            if(record.player==null||record.player.HQ!=Vehicle.HQ.Value)record.player=player;
        }

        internal string Assign(Squad squad,Player player=null)
        {
            var free=new HashSet<int>(Enumerable.Range(0,RequiredCrew));
            foreach(var a in FieldOperators.Operators(this))free.Remove(a.Slot);
            if(free.Count==0)return "This emplacement already has its full crew.";
            var candidates=FieldOperators.Candidates(squad).Take(free.Count).ToArray();
            if(candidates.Length==0)return "No available living soldier in this squad.";
            var slots=free.OrderBy(i=>i).ToArray();
            int assigned=0;
            for(int i=0;i<candidates.Length;i++)
            {
                GlobalPosition[] access=null;
                if(Vehicle is Building)
                {
                    access=FieldDefenseAccess.Route(this,squad,slots[i]);
                    if(access==null)continue;
                }
                FieldOperators.Bind(this,squad,candidates[i],slots[i],access:access);
                assigned++;
            }
            if(assigned==0)return "No accessible path to the defense crew position.";
            ClaimKillCredit(player);
            UpdateReadiness();
            SquadNet.Dirty=true;
            return assigned+" operator(s) moving to emplacement. Crew assigned "+AssignedCrew+"/"+RequiredCrew+".";
        }

        internal int ReleaseCrew(Squad squad=null,Player commander=null)
        {
            int released=FieldOperators.Leave(this,squad,commander);
            if(released==0&&commander!=null)return 0;
            if(Vehicle!=null&&Vehicle.IsServer)UpdateReadiness();
            if(!Operating)SetWeaponSafety(false);
            return released;
        }

        private void UpdateReadiness()
        {
            var crew=FieldOperators.Operators(this).ToArray();
            int ready=crew.Count(a=>a.Ready&&!a.Squad.HoldFire);
            if(ReadyCrew==ready&&AssignedCrew==crew.Length)return;
            AssignedCrew=crew.Length;
            ReadyCrew=ready;
            SquadNet.Dirty=true;
        }

        private void SetWeaponSafety(bool fire)
        {
            if(weapons==null)return;
            foreach(var weapon in weapons)
            {
                if(weapon==null)continue;
                weapon.Safety=!fire;
                if(!fire)CombatSafety.ReleaseTrigger(weapon);
            }
        }
        private void Update()
        {
            if(Vehicle==null||Armament==null||!Vehicle.IsServer)return;
            if(AssignedCrew>0)
            {
                if(Vehicle.disabled||Vehicle.IsSlung()||Mobility?.Carried==true)ReleaseCrew();
                else{FieldOperators.Tick(this,Time.deltaTime);UpdateReadiness();}
            }
            bool fire=CanFire;
            SetWeaponSafety(fire);
            foreach(var turret in turrets)
            {
                if(turret==null)continue;
                turret.SetStowed(!fire);
                turret.enabled=fire&&Kind!=3;
            }
            if(!fire)return;
            bool trained=Trained;
            if(Gun!=null)F.Set(Gun,"reloadTime",reloadBase*(trained?.65f:1.25f));
            F.Set(Turret,"traverseRate",traverseBase*(trained?1.25f:.7f));
            F.Set(Turret,"elevationRate",elevationBase*(trained?1.25f:.7f));
            if(Kind==3||Time.time<nextAcquire)return;
            nextAcquire=Time.time+assessmentBase*(trained?.65f:1.3f);
            foreach(var turret in turrets)if(turret!=null)nativeSearch.Invoke(turret,null);
        }

    }
    [HarmonyPatch(typeof(Gun),"Fire")]
    internal static class FieldWeaponFireGate
    {private static bool Prefix(Gun __instance){var field=FieldWeapon.ForStation(__instance.attachedUnit);return field==null||field.CanFire;}}
    [HarmonyPatch(typeof(Gun),"FixedUpdate")]
    internal static class FieldWeaponQueuedFireGate
    {private static bool Prefix(Gun __instance){var field=FieldWeapon.ForStation(__instance.attachedUnit);if(field==null||field.CanFire)return true;CombatSafety.ReleaseTrigger(__instance);return false;}}
    [HarmonyPatch(typeof(MissileLauncher),"Fire")]
    internal static class FieldLauncherFireGate
    {private static bool Prefix(MissileLauncher __instance){var field=FieldWeapon.ForStation(__instance.attachedUnit);return field==null||field.CanFire;}}
    [HarmonyPatch(typeof(GroundVehicle),"AttachOrDetachSlingHook")]
    internal static class FieldWeaponSlingSafety
    {private static void Prefix(GroundVehicle __instance,bool __1){if(__1)__instance.GetComponent<FieldWeapon>()?.ReleaseCrew();}}
}

