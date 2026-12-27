using System;
using System.IO;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using P = NOInfantry.Squads.RhibPolicy;

namespace NOInfantry.Squads
{
    internal static class Rhib
    {
        internal static ShipDefinition Definition;
        internal static VehicleDefinition Team;
        static WeaponMount package;
        static Mesh mesh;
        static Material[] paint;
        static Vector3 mountPoint, bow;
        static readonly Vector3[] seats = new Vector3[P.TeamSize];
        internal static float Bow => bow.z;

        internal static void Install(Harmony h)
        {
            try
            {
                Prefix(h, typeof(LandingCraftAI), "SetDestination", nameof(Order));
                Prefix(h, typeof(LandingCraftAI), "Steer", nameof(Steer));
                Prefix(h, typeof(Ship), "ApplyJobResults", nameof(Forces));
                Prefix(h, typeof(MountedUnit), "MountedCargo_OnPartDetached", nameof(Detach));
                installed = true;
            }
            catch(Exception e) { Plugin.Log.LogError("RHIB hooks unavailable " + e); }
        }
        static bool installed;
        static void Prefix(Harmony h, Type type, string name, string hook)
        {
            h.Patch(AccessTools.Method(type,name), prefix:new HarmonyMethod(typeof(Rhib),hook));
        }
        static bool Detach(MountedUnit __instance)
        {
            if (!(__instance is RhibCargo)) return true;
            if (__instance != null && __instance.gameObject.activeSelf) ((RhibCargo)__instance).Consume();
            return false;
        }
        static bool Forces(Ship __instance)
        {
            return Definition == null || __instance.definition != Definition || __instance.disabled;
        }
        static void Order(LandingCraftAI __instance, GlobalPosition __0)
        {
            var boat = (RhibBoat)__instance.GetComponent(typeof(RhibBoat));
            if (boat != null) boat.Order(__0);
        }
        static bool Steer(LandingCraftAI __instance)
        {
            var boat = (RhibBoat)__instance.GetComponent(typeof(RhibBoat));
            return boat == null || boat.UseNativeSteering(__instance);
        }

        internal static void Register(Encyclopedia e)
        {
            if (!installed || Catalog.Templates == null) return;
            try
            {
                for (int i=0; i<Catalog.Definitions.Count; ++i)
                    if (Catalog.Specs[i].Key == P.TeamKey && Catalog.Specs[i].Members.Length == P.TeamSize)
                        Team = Catalog.Definitions[i];
                if (!Team) throw new InvalidOperationException("Missing Special Forces squad");
                foreach (var aircraft in e.aircraft)
                {
                    if (aircraft.unitName.IndexOf("Tarantula",StringComparison.OrdinalIgnoreCase)<0) continue;
                    foreach (var set in aircraft.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)
                    {
                        if (set.hardpoints.Count!=1 || set.hardpoints[0].transform.name!=P.CombinedMount) continue;
                        if (!package)
                        {
                            WeaponMount seed = null;
                            foreach (var option in e.weaponMounts)
                                if (option && option.prefab && option.prefab.GetComponentInChildren<MountedUnit>(true) &&
                                    !(option.jsonKey ?? "").StartsWith("LEO_")) { seed=option; break; }
                            if (!seed) throw new InvalidOperationException("Missing combined cargo template");
                            foreach (var hull in e.ships)
                                if (hull.jsonKey=="LandingCraft1") { Build(hull,seed); break; }
                        }
                        if (!package) throw new InvalidOperationException("Missing stock landing craft");
                        if (!e.ships.Contains(Definition)) e.ships.Add(Definition);
                        if (!e.weaponMounts.Contains(package)) e.weaponMounts.Add(package);
                        if (!set.weaponOptions.Contains(package)) set.weaponOptions.Add(package);
                        Plugin.Log.LogInfo("SF-08 registered on " + aircraft.unitName + " combined cargo bay");
                        return;
                    }
                }
                Plugin.Log.LogWarning("SF-08 missing Tarantula combined mount");
            }
            catch(Exception error) { Plugin.Log.LogError("SF-08 unavailable " + error); }
        }

        static void Build(ShipDefinition hull, WeaponMount seed)
        {
            ReadModel();
            var d = Object.Instantiate(hull);
            d.name=d.jsonKey="LEO_RHIB_SF08";
            d.unitName=d.bogeyName=d.code="SF-08 RHIB";
            d.description="Carries eight Special Forces. The squad disembarks after the boat stops within 6 m of shore for eight seconds.";
            d.length=8.035f; d.width=2.76f; d.height=2.58f;
            d.spawnOffset=new Vector3(0,1.3f,0); d.manpower=P.TeamSize; d.value=Team.value+0.12f;
            var go=Object.Instantiate(hull.unitPrefab,Catalog.Templates.transform,false);
            d.unitPrefab=go; go.name=d.name;
            var ship=go.GetComponent<Ship>();
            ship.definition=d; ship.MapUniqueName=""; ship.MapHQ=null; ship.MapAirbase=null;
            go.GetComponent<Mirage.NetworkIdentity>().PrefabHash=1280199488;
            go.transform.localScale=new Vector3(.20f,.24f,.295f);
            foreach(var lod in go.GetComponentsInChildren<LODGroup>(true)) lod.enabled=false;
            foreach(var item in go.GetComponentsInChildren<Renderer>(true)) item.enabled=false;
            foreach(var item in go.GetComponentsInChildren<Light>(true)) item.enabled=false;
            foreach(var item in go.GetComponentsInChildren<ParticleSystem>(true))
            { var emission=item.emission; emission.enabled=false; }
            foreach(var item in go.GetComponentsInChildren<MonoBehaviour>(true))
            {
                switch(item.GetType().Name)
                {
                    case "Turret": case "Gun": case "MissileLauncher":
                        item.gameObject.SetActive(false); break;
                    case "AirCushion": case "ShipPropulsion": case "Downwash":
                    case "WaterEffect": case "BuildingLights": case "UnitStorage":
                        item.enabled=false; break;
                }
            }
            var ai=go.GetComponent<LandingCraftAI>();
            Object.DestroyImmediate(go.GetComponent<UnitStorage>());
            AccessTools.Field(typeof(LandingCraftAI),"airCushion").SetValue(ai,null);
            float factor=3600f/ship.GetPrefabMass();
            foreach(var part in go.GetComponentsInChildren<UnitPart>(true)) part.mass*=factor;
            d.mass=ship.GetPrefabMass();
            go.GetComponent<Rigidbody>().mass=d.mass;
            MakeModel(go.transform,false);
            go.AddComponent(typeof(RhibBoat));

            var m=Object.Instantiate(seed);
            m.name=m.jsonKey="LEO_RHIB_MOUNT";
            m.mountName="SF-08 RHIB + 8 Special Forces";
            m.ammo=1; m.Cargo=false; m.Troops=false; m.GearSafety=m.GroundSafety=false;
            m.emptyCost=m.emptyMass=m.emptyDrag=m.drag=0; m.mass=d.mass;
            m.prefab=new GameObject(m.name);
            m.prefab.transform.SetParent(Catalog.Templates.transform,false);
            var cargo=(RhibCargo)m.prefab.AddComponent(typeof(RhibCargo));
            cargo.definition=d; cargo.ammo=1; cargo.Rearmable=false;
            var armor=AccessTools.Field(typeof(MountedUnit),"armorProperties");
            armor.SetValue(cargo,armor.GetValue(seed.prefab.GetComponentInChildren<MountedUnit>(true)));
            cargo.info=m.info=Object.Instantiate(seed.info);
            m.info.name=m.info.weaponName=m.info.shortName=m.mountName;
            m.info.description="Lower the fully open ramp to within 0.5 m of the water or dip the tip in. Release at 50 km/h or less over clear water. "+d.description;
            m.info.cargo=false; m.info.mountedUnit=true; m.info.troops=false; m.info.massPerRound=d.mass;
            m.info.costPerRound=d.value; m.info.weaponPrefab=null;
            MakeModel(m.prefab.transform,true);
            Definition=d; package=m;
        }

        static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        static void ReadModel()
        {
            using(var r=new BinaryReader(typeof(Rhib).Assembly.GetManifestResourceStream("NOInfantry.SF08")))
            {
                if(new string(r.ReadChars(4))!="SF08") throw new InvalidDataException();
                mountPoint=ReadVector(r); bow=ReadVector(r);
                for(int i=0;i<seats.Length;i++) seats[i]=ReadVector(r);
                int n=r.ReadInt32(), groups=r.ReadInt32();
                var vertices=new Vector3[n]; var normals=new Vector3[n];
                for(int i=0;i<n;i++) { vertices[i]=ReadVector(r); normals[i]=ReadVector(r); }
                mesh=new Mesh { name="SF-08", vertices=vertices, normals=normals, subMeshCount=groups };
                var shader=Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
                var uv=new Vector2[n];for(int i=0;i<n;i++){var pt=vertices[i];var norm=normals[i];var axis=Mathf.Abs(norm.x)>Mathf.Abs(norm.y)&&Mathf.Abs(norm.x)>Mathf.Abs(norm.z)?0:Mathf.Abs(norm.y)>Mathf.Abs(norm.z)?1:2;uv[i]=new Vector2(axis==0?pt.z:pt.x,axis==1?pt.z:pt.y)*1.5f;}mesh.uv=uv;var materialGroup=new int[n];
                paint=new Material[groups];
                for(int g=0;g<groups;g++)
                {
                    var color=ReadVector(r);
                    var mat=new Material(shader);
                    float originalMetal=r.ReadSingle(),originalGloss=r.ReadSingle();ArtSurface.Boat(mat,g,new Color(color.x,color.y,color.z,1).gamma,originalMetal,originalGloss);
                    paint[g]=mat;
                    var indices=new int[r.ReadInt32()];
                    for(int i=0;i<indices.Length;i++){indices[i]=r.ReadUInt16();materialGroup[indices[i]]=g;}
                    mesh.SetTriangles(indices,g,false);
                }
                mesh.RecalculateBounds();ArtSurface.SmoothMesh(mesh,materialGroup);
            }
        }
        static void MakeModel(Transform parent,bool mounted)
        {
            var model=new GameObject("SF08"); model.transform.SetParent(parent,false);
            Vector3 scale=parent.localScale;
            model.transform.localScale=new Vector3(1/scale.x,1/scale.y,1/scale.z);
            // The mount is 30 cm below the deck. Center the hull along the usable cabin floor.
            if(mounted) model.transform.localPosition=-mountPoint+new Vector3(0,.31f,-.89f);
            model.AddComponent<MeshFilter>().sharedMesh=mesh;
            model.AddComponent<MeshRenderer>().sharedMaterials=paint;
        }
        internal static void SeatCrew(Transform root)
        {
            var model=root.Find("SF08");
            if (!model) return; var oldCrew=model.Find("Crew"); if(oldCrew){foreach(Transform child in oldCrew)FactionUniform.Apply(child.gameObject,FactionUniform.For(root.GetComponentInParent<Unit>() ?? root.GetComponentInParent<MountedUnit>()?.attachedUnit),true);return;}
            var crew=new GameObject("Crew").transform; crew.SetParent(model,false);crew.gameObject.AddComponent<CrewFactionRefresh>().Root=root;
            var roles=Team.unitPrefab.GetComponent<Squad>().Spec.Members;
            for(int i=0;i<seats.Length;i++)
            {
                var body=SoldierAppearance.CreateVisual(roles[i],crew,FactionUniform.For(root.GetComponentInParent<Unit>() ?? root.GetComponentInParent<MountedUnit>()?.attachedUnit),true);
                if (!body) continue;
                body.transform.localPosition=seats[i]-Vector3.up*.90f;
                body.transform.localRotation=Quaternion.identity;
                SoldierAppearance.PoseCargoPreview(body);
            }
        }
    }

    public sealed class RhibCargo : MountedUnit
    {
        CargoRamp ramp;
        Transform lip, model;
        Vector3 home;
        WeaponStation station;
        bool pending, consumed;
        float deadline, clear, travel, nextNotice, nextReminder;
        P.Decision lastNotice;
        int index;

        public override void AttachToHardpoint(Aircraft aircraft, Hardpoint point, WeaponMount mount)
        {
            base.AttachToHardpoint(aircraft,point,mount);
            ramp=point.GetCargoDoor() as CargoRamp;
            if(ramp) lip=(Transform)AccessTools.Field(typeof(CargoRamp),"rampLatch").GetValue(ramp);
            model=transform.Find("SF08"); home=model.localPosition;
            enabled=true;
        }
        void Start() { Rhib.SeatCrew(transform); }
        public override void Fire(Unit owner,Unit target,Vector3 velocity,WeaponStation source,GlobalPosition point)
        {
            if(pending || consumed || !owner || !owner.IsServer || hardpoint==null || !IsAttached()) return;
            if(hardpoint.transform.name!=P.CombinedMount || !lip || !ramp || !owner.NetworkHQ) return;
            station=source;
            index=source.Weapons.IndexOf(this);
            pending=true; deadline=Time.time+20f; nextNotice=0;
            ramp.OpenDoor(22f);
        }

        void Cancel()
        {
            pending=false; travel=clear=0;
            model.localPosition=home; model.localRotation=Quaternion.identity;
            if(index>=0 && index<station.Weapons.Count && station.Weapons[index]==this)
                AccessTools.Field(typeof(WeaponStation),"weaponIndex").SetValue(station,index);
            station.AccountAmmo(); station.Updated();
        }
        internal void Consume()
        {
            if(consumed) return;
            consumed=true; pending=false;
            AccessTools.Field(typeof(MountedUnit),"fired").SetValue(this,true);
            ammo=0;
            gameObject.SetActive(false);
            AccessTools.Method(typeof(MountedUnit),"RemoveFromHardpoint").Invoke(this,null);
            if(station!=null) { station.AccountAmmo(); station.Updated(); }
        }
        static string LaunchPrompt(P.Decision decision,float speed)
        {
            switch(decision)
            {
                case P.Decision.WaitForRamp: return "Opening the ramp for boat launch.";
                case P.Decision.WaitForWater: return $"Move over water at least {P.MinWaterDepth:F1} m deep.";
                case P.Decision.WaitForHeight: return $"Bring the ramp tip within {P.MaxRampGap:F1} m of the water.";
                case P.Decision.SlowDown: return speed>P.MaxReleaseSpeed
                    ? $"Slow to {P.MaxReleaseSpeed*3.6f:F0} km/h for boat launch."
                    : $"Hold altitude. Keep climb or descent under {P.MaxVerticalSpeed:F1} m/s.";
                default: return "Keep the water behind the ramp clear.";
            }
        }
        bool Clear(Vector3 pos, Quaternion rotation)
        {
            foreach(var hit in Physics.OverlapBox(pos+Vector3.up*.72f,new Vector3(1.43f,1.30f,4.2f),
                                                 rotation,~0,QueryTriggerInteraction.Ignore))
            {
                if(hit.transform.IsChildOf(attachedUnit.transform) || hit.attachedRigidbody==attachedUnit.rb ||
                   hit.GetComponentInParent<UnitPart>()?.parentUnit==attachedUnit) continue;
                return false;
            }
            return true;
        }
        void Update()
        {
            if(!pending) return;
            if(!attachedUnit || attachedUnit.disabled || !IsAttached() || !lip || !ramp || !attachedUnit.NetworkHQ)
            { Cancel(); return; }

            var carrier=attachedUnit as Aircraft;
            Vector3 forward=Vector3.ProjectOnPlane(attachedUnit.transform.forward,Vector3.up).normalized;
            var rotation=Quaternion.LookRotation(forward);
            Vector3 launch=lip.position-forward*4.65f;
            float sea=Datum.LocalSeaY;
            launch.y=sea;
            var v=attachedUnit.rb.velocity;
            bool open=ramp.IsOpen() && (int)AccessTools.Field(typeof(CargoRamp),"rampState").GetValue(ramp)==1;
            bool water=open && !Physics.Raycast(launch+Vector3.up*4f,Vector3.down,4+P.MinWaterDepth,
                                                  PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            bool safe=water && Clear(launch,rotation);
            // The one-second timer measures an unobstructed path, independently of hover.
            clear=safe ? Mathf.Min(P.ClearSeconds,clear+Time.deltaTime) : 0;
            float gap=lip.position.y-sea;
            float speed=new Vector2(v.x,v.z).magnitude;
            var decision=P.Release(open,water,water?P.MinWaterDepth:0,gap,speed,v.y,safe,clear);
            if(decision!=P.Decision.Release)
            {
                if(!safe || gap>P.ResetRampGap)
                {
                    travel=0; model.localPosition=home; model.localRotation=Quaternion.identity;
                }
                if(Time.time>=deadline)
                {
                    Cancel(); TransportUI.NoticeFor(carrier,"Boat launch cancelled. "+LaunchPrompt(decision,speed));
                    return;
                }
                if(Time.time>=nextNotice && (decision!=lastNotice||Time.time>=nextReminder) &&
                    (!safe || decision!=P.Decision.WaitForClearance))
                {
                    lastNotice=decision;
                    nextNotice=Time.time+1.5f;
                    nextReminder=Time.time+6f;
                    TransportUI.NoticeFor(carrier,LaunchPrompt(decision,speed));
                }
                if(travel<=0) return;
            }
            else travel+=Time.deltaTime/2.5f;
            model.position=Vector3.Lerp(transform.TransformPoint(home),launch,Mathf.SmoothStep(0,1,travel));
            model.rotation=Quaternion.Slerp(transform.rotation,rotation,travel);
            if(travel<1 || decision!=P.Decision.Release) return;
            pending=false;
            Ship vessel;
            try
            {
                vessel=NetworkSceneSingleton<Spawner>.i.SpawnShip(definition.unitPrefab,launch.ToGlobalPosition(),
                    rotation,attachedUnit.NetworkHQ,"",1f,false);
            }
            catch(Exception e) { Plugin.Log.LogError("RHIB launch failed "+e); Cancel(); return; }
            if(!vessel) { Cancel(); return; }
            var boat=vessel.GetComponent<RhibBoat>();
            if(boat!=null)boat.LaunchCarrier=carrier;
            Consume();
            Plugin.Log.LogInfo($"SF-08 released. Ramp gap {gap:F2} m, speed {speed*3.6f:F1} km/h.");
            TransportUI.NoticeFor(carrier,"RHIB in the water. Stop near shore to land the squad.");
        }
    }

    public sealed class RhibBoat : MonoBehaviour
    {
        internal Aircraft LaunchCarrier { private get; set; }
        Ship ship;
        LandingCraftAI landingAI;
        GlobalPosition goal;
        bool unloaded, retrying, ordered;
        readonly Vector3[] feet=new Vector3[P.TeamSize];
        readonly Vector3[] candidateFeet=new Vector3[P.TeamSize];
        const float ShoreProbeInterval=.2f, ShoreProbeHeight=8f, FootOffset=.08f;
        float retryAt, nextShoreProbe, shoreSince=-1f;
        int retries;
        // Water legs use the same small hull rather than a landing craft sea lane
        // when there is a directly navigable corridor to the ordered point.
        readonly RaycastHit[] waterLegHits=new RaycastHit[24];
        float nextWaterLegProbe;
        bool waterLegClear;
        static readonly System.Reflection.FieldInfo destination=AccessTools.Field(typeof(ShipAI),"destination");

        void Awake(){ ship=GetComponent<Ship>(); landingAI=GetComponent<LandingCraftAI>(); }
        void Start(){ Rhib.SeatCrew(transform); }

        internal void Order(GlobalPosition point)
        {
            goal=point; ordered=true; retryAt=0; nextWaterLegProbe=0; waterLegClear=false;
            if(!retrying) retries=0;
        }
        void FixedUpdate()
        {
            if(!ship || ship.disabled || !ship.rb) return;
            if(ship.IsServer&&!unloaded&&ship.NetworkHQ) CheckStoppedAtShore();
            if(!ship.LocalSim || ship.rb.isKinematic) return;
            var body=ship.rb;
            body.constraints=RigidbodyConstraints.FreezeRotationX|RigidbodyConstraints.FreezeRotationZ;
            var input=ship.GetInputs();
            Vector3 speed=body.velocity;
            float vertical=speed.y; speed.y=0;
            Vector3 target=transform.forward*(P.ForwardSpeed*Mathf.Clamp(input.throttle,-.22f,1f));
            speed=Vector3.MoveTowards(speed,target,(target.sqrMagnitude<speed.sqrMagnitude?6f:4f)*Time.fixedDeltaTime);
            speed.y=vertical+((Datum.LocalSeaY-body.position.y)*32f-vertical*9f-
                    (body.useGravity?Physics.gravity.y:0))*Time.fixedDeltaTime;
            body.velocity=speed;
            body.angularVelocity=Vector3.up*(-Mathf.Clamp(input.steering,-1,1)*.84f);
        }

        internal bool UseNativeSteering(LandingCraftAI ai)
        {
            var input=ship.GetInputs();
            if(ship.disabled || ai.state==ShipAI.ShipAIState.holding)
            { input.throttle=input.steering=0; return false; }
            if(ai.state==ShipAI.ShipAIState.navigating&&ordered&&SteerWaterLeg(ai))return false;
            if(ai.state!=ShipAI.ShipAIState.landing) return true;
            Vector3 point=((GlobalPosition)destination.GetValue(ai)).ToLocalPosition();
            Vector3 delta=point-transform.position; delta.y=0;
            float distance=delta.magnitude;
            if(distance>Mathf.Max(125,ship.maxRadius+110)) return true;

            // Only replace the large craft's early hold, keeping its chosen shoreline.
            Vector3 fwd=transform.forward;
            float yaw=Vector3.SignedAngle(fwd,delta,Vector3.up);
            input.steering=Mathf.Clamp(-yaw*.10f,-1,1);
            float left=Mathf.Max(0,distance-Rhib.Bow-.35f);
            float speed=Mathf.Min(left,Mathf.Sqrt(9f*left));
            if(distance<=P.ApproachRadius) speed=Mathf.Min(speed,P.ApproachSpeed);
            input.throttle=speed/P.ForwardSpeed*Mathf.Clamp01(1-Mathf.Abs(yaw)/65f);
            if(distance>P.ApproachRadius || ship.rb.velocity.magnitude>P.MaxLandingSpeed || Mathf.Abs(yaw)>20)
            { retryAt=0; return false; }
            if(unloaded) { if(distance<=P.LandingRadius) Hold(ai); return false; }
            if(shoreSince>=0f){retryAt=0;return false;}
            if(retryAt==0) retryAt=Time.time+P.RetrySeconds;
            if(Time.time>=retryAt)
            {
                if(retries>=P.MaxRetries)
                {
                    Hold(ai);
                    TransportUI.NoticeFor(LaunchCarrier,"RHIB holding offshore. Choose another landing spot.");
                }
                else
                {
                    retries++; retrying=true;
                    try { ship.UnitCommand.SetDestination(goal,false); }
                    finally { retrying=false; retryAt=Time.time+P.RetrySeconds; }
                }
            }
            return false;
        }

        // Preserve the stock pathfinder for blocked water legs and shore approach.
        // The small boat may turn in place and does not inherit the stock craft's
        // 100m+ arrival radius or reverse throttle during open-water map orders.
        bool SteerWaterLeg(LandingCraftAI ai)
        {
            var delta=goal.ToLocalPosition()-transform.position;delta.y=0f;
            float distance=delta.magnitude;
            if(Time.time>=nextWaterLegProbe)
            {
                nextWaterLegProbe=Time.time+.5f;
                waterLegClear=ClearWaterLeg(delta,distance);
            }
            if(!waterLegClear)return false;
            var input=ship.GetInputs();
            float remaining=Mathf.Max(0f,distance-P.WaterArrivalRadius);
            if(remaining<=0f)
            {
                input.throttle=input.steering=0f;
                var velocity=ship.rb.velocity;
                if(P.Stopped(velocity.x*velocity.x+velocity.z*velocity.z))Hold(ai);
                return true;
            }
            float yaw=Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward,Vector3.up),delta,Vector3.up);
            input.steering=Mathf.Clamp(-yaw*.10f,-1f,1f);
            float speed=Mathf.Min(P.ForwardSpeed,Mathf.Sqrt(9f*remaining));
            input.throttle=speed/P.ForwardSpeed*Mathf.Clamp01(1f-Mathf.Abs(yaw)/65f);
            return true;
        }

        bool ClearWaterLeg(Vector3 delta,float distance)
        {
            if(distance<=P.WaterArrivalRadius)return true;
            var origin=transform.position;origin.y=Datum.LocalSeaY+.35f;
            int count=Physics.SphereCastNonAlloc(origin,Rhib.Definition.width*.5f,delta/distance,
                waterLegHits,distance,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore);
            // A full buffer is inconclusive, so retain the native route planner.
            if(count>=waterLegHits.Length)return false;
            for(int i=0;i<count;i++)
            {
                var hit=waterLegHits[i].collider;
                if(hit!=null&&hit.attachedRigidbody!=ship.rb&&!hit.transform.IsChildOf(transform))return false;
            }
            return true;
        }

        void CheckStoppedAtShore()
        {
            var velocity=ship.rb.velocity;
            if(!P.Stopped(velocity.x*velocity.x+velocity.z*velocity.z))
            {
                shoreSince=-1f;
                nextShoreProbe=0f;
                return;
            }
            float now=Time.fixedTime;
            if(now<nextShoreProbe)return;
            nextShoreProbe=now+ShoreProbeInterval;
            var forward=Vector3.ProjectOnPlane(transform.forward,Vector3.up).normalized;
            bool ready=shoreSince>=0f&&P.ReadyToLand(now-shoreSince);
            if(ready&&Exit(forward,out var exit))
            {
                Land(exit,forward,false);
                return;
            }
            if(!FindShore(forward,ready,out var dry,out var inland))
            {
                shoreSince=-1f;
                return;
            }
            if(shoreSince<0f)shoreSince=now;
            if(ready&&inland!=Vector3.zero)Land(dry,inland,true);
        }

        bool FindShore(Vector3 forward,bool findFormation,out Vector3 dry,out Vector3 inland)
        {
            var origin=transform.position;
            var right=Vector3.Cross(Vector3.up,forward);
            float bow=Rhib.Bow, stern=bow-Rhib.Definition.length, halfWidth=Rhib.Definition.width*.5f;
            float range=P.ShoreRange, sea=Datum.LocalSeaY;
            dry=inland=Vector3.zero;
            // Only scan when there is static geometry in the dry band around the hull.
            if(!Physics.CheckBox(new Vector3(origin.x,sea+ShoreProbeHeight*.5f,origin.z)+forward*((bow+stern)*.5f),
                new Vector3(halfWidth+range,ShoreProbeHeight*.5f,(bow-stern)*.5f+range),
                Quaternion.LookRotation(forward),PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))return false;

            bool coast=false;
            float best=float.PositiveInfinity;
            // Include the outer edges of the scan so a shore alongside either
            // end of the hull or parallel to its sides qualifies too.
            int columns=Mathf.CeilToInt((halfWidth+range)*4f);
            int rows=Mathf.CeilToInt((bow-stern+2f*range)*2f);
            for(int z=0;z<=rows;z++)
            for(int x=0;x<=columns;x++)
            {
                float across=Mathf.Lerp(-halfWidth-range,halfWidth+range,x/(float)columns);
                float along=Mathf.Lerp(stern-range,bow+range,z/(float)rows);
                float distance=P.HullDistanceSquared(across,along,halfWidth,stern,bow);
                if(distance>range*range+.001f||distance>=best)continue;
                if(!ShoreGround(origin+across*right+along*forward,out var hit))continue;
                coast=true;
                if(!findFormation)return true;
                var heading=(across-Mathf.Clamp(across,-halfWidth,halfWidth))*right+
                    (along-Mathf.Clamp(along,stern,bow))*forward;
                heading=heading.sqrMagnitude>.001f?heading.normalized:forward;
                if(!FindShoreFormation(hit.point,heading,out var at))continue;
                best=distance; dry=at; inland=heading;
                Array.Copy(candidateFeet,feet,feet.Length);
            }
            return coast;
        }

        bool FindShoreFormation(Vector3 shore,Vector3 inland,out Vector3 dry)
        {
            // The six metres qualify the shoreline contact. Give the squad a
            // short step inland if a lip or seawall occupies the water's edge.
            for(float step=0f;step<=2.5f;step+=1.25f)
            {
                if(!ShoreGround(shore+inland*step,out var hit))continue;
                dry=hit.point+Vector3.up*FootOffset;
                if(RoomForSquad(dry,inland,candidateFeet))return true;
            }
            dry=default;
            return false;
        }

        static bool ShoreGround(Vector3 point,out RaycastHit hit)
        {
            float sea=Datum.LocalSeaY;
            point.y=sea+ShoreProbeHeight;
            return Physics.Raycast(point,Vector3.down,out hit,ShoreProbeHeight-.04f,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)&&WalkSurface.Owner(hit.collider)==null;
        }

        bool Exit(Vector3 fwd,out Vector3 dry)
        {
            for(float step=1;step<=4;step+=.5f)
            {
                Vector3 p=transform.position+fwd*(Rhib.Bow+step);
                if(!ShoreGround(p,out var hit))continue;
                dry=hit.point+Vector3.up*FootOffset;
                if(dry.y-transform.position.y<=1.8f&&
                    WalkSurface.Segment(transform.position+fwd*Rhib.Bow+Vector3.up*.48f,dry,null,ship)&&
                    RoomForSquad(dry,fwd,feet))return true;
            }
            dry=default; return false;
        }
        bool RoomForSquad(Vector3 dry,Vector3 fwd,Vector3[] positions)
        {
            if(!WalkSurface.Free(dry,null,null))return false;
            var right=Vector3.Cross(Vector3.up,fwd);
            float slope=Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad);
            for(int i=0;i<positions.Length;i++)
            {
                var slot=dry+fwd*(i/2)*.92f+right*(i%2==0?-.47f:.47f);
                if(!ShoreGround(slot,out var hit)||hit.normal.y<slope)return false;
                positions[i]=hit.point+Vector3.up*FootOffset;
                if(!WalkSurface.Free(positions[i],null,null)||
                    !WalkSurface.ConnectedGround(dry,positions[i],null,ship,FootOffset))return false;
            }
            return true;
        }
        void Hold(LandingCraftAI ai)
        {
            ship.GetInputs().throttle=ship.GetInputs().steering=0;
            if(ai!=null)ai.state=ShipAI.ShipAIState.holding;
            ship.SetHoldPosition(true);
        }
        void Land(Vector3 dry,Vector3 forward,bool relocated)
        {
            var spawner=NetworkSceneSingleton<Spawner>.i;
            if(!spawner||!Rhib.Team)return;
            var unit=spawner.SpawnVehicle(Rhib.Team.unitPrefab,dry.ToGlobalPosition(),
                        Quaternion.LookRotation(forward),Vector3.zero,ship.NetworkHQ,"",ship.skill,false,null);
            if(!unit) return;
            unloaded=true;
            Hold(landingAI);
            var crew=transform.Find("SF08/Crew");
            if(crew) crew.gameObject.SetActive(false);
            var team=unit.GetComponent<Squad>();
            team.Initialize();
            for(int i=0;i<feet.Length;i++)
            {
                team.Members[i].Part.transform.position=feet[i];
                team.ReseedFootSupport(i,feet[i]);
            }
            MemberNavigation.Reset(team);
            if(ordered&&WalkSurface.Ground(goal.ToLocalPosition(),null,ship,0f,out var objective))
            {
                team.AutonomousObjectives=true;
                NavigationPolicy.RememberObjective(team,objective.ToGlobalPosition());
                GroundMovement.SetDestination(team,objective.ToGlobalPosition());
            }
            SquadNet.Dirty=true;
            Plugin.Log.LogInfo(relocated?"SF-08 placed one Special Forces squad ashore.":"SF-08 landed one Special Forces squad.");
        }
    }
}
