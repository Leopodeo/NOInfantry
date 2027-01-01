using System;
using System.IO;
using System.Linq;
using System.Text;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal sealed partial class EngineeringWork:MonoBehaviour
    {
        internal const int FobCost=240;

        private Squad squad;private Player builder;private GlobalPosition site;private bool ordered;private int recipe;private float completes,next;
        internal string Status=>TryProgress(out var project)?project.Label:"Ready";
        internal Airbase LastBuilt;
        internal FieldWeapon LastGun;
        internal Unit LastStructure;
        private float withdrawUntil;private GlobalPosition withdrawGoal,withdrawFace;
        internal static bool Backing(Squad s){var work=s?.GetComponent<EngineeringWork>();return work!=null&&work.withdrawUntil>Time.time&&s.HasDestination&&Vector3.Distance(s.Destination.ToLocalPosition(),work.withdrawGoal.ToLocalPosition())<2;}
        internal static Vector3 Facing(Squad s)=>s.GetComponent<EngineeringWork>().withdrawFace.ToLocalPosition();
        private void Withdraw(Vector3 from)
        {
            var away=squad.transform.position-from;away.y=0;if(away.sqrMagnitude<1)away=-squad.transform.forward;away.Normalize();
            Vector3 ground;if(!WalkSurface.GroundNear(squad.transform.position+away*8,squad.Vehicle,null,Plugin.GroundHeight.Value,2,3,out ground)||!WalkSurface.Free(ground,squad.Vehicle,null))return;
            withdrawFace=from.ToGlobalPosition();withdrawGoal=ground.ToGlobalPosition();
            if(GroundMovement.SetDestination(squad,withdrawGoal,true)){withdrawUntil=Time.time+15;InfantryDiagnostics.Event("engineer_clearance",squad,"backing away from finished construction");}
        }
        private void Start(){squad=GetComponent<Squad>();}
        internal static void Request(Squad squad,GlobalPosition point)
        {
            byte[] data;using(var stream=new MemoryStream())using(var writer=new BinaryWriter(stream)){writer.Write(squad.Vehicle.persistentID.Id);writer.Write(point.x);writer.Write(point.y);writer.Write(point.z);data=stream.ToArray();}
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active){Player player;GameManager.GetLocalPlayer<Player>(out player);TransportUI.Notice(Apply(player,data));}
            else net.Client.Send(new InfantryPacket{Kind=28,Data=data},Channel.Reliable);
        }
        internal static string Apply(Player player,byte[] data)
        {
            if(data?.Length==17)return ApplyRepair(player,data);
            if(player?.HQ==null||data==null||data.Length!=16)return "Invalid engineer order.";
            uint id=BitConverter.ToUInt32(data,0);float x=BitConverter.ToSingle(data,4),y=BitConverter.ToSingle(data,8),z=BitConverter.ToSingle(data,12);
            if(!Finite(x)||!Finite(y)||!Finite(z))return "Invalid FOB location.";
            var s=Squad.Live.FirstOrDefault(sq=>sq!=null&&sq.Vehicle.persistentID.Id==id);
            if(s==null||!s.Server||!SquadOwnership.CanCommand(s,player)||!SupportTeams.Engineer(s.Spec)||s.Mode!=SquadMode.Ground||s.Vehicle.disabled)return "Select one deployed friendly engineer squad.";
            return OrderBuild(s,0,new GlobalPosition(x,y,z));
        }
        internal static string OrderGun(Squad s,GlobalPosition point,Player player=null)=>OrderBuild(s,1,point,player);
        internal static string OrderBuild(Squad s,int recipe,GlobalPosition point,Player player=null)
        {
            if(!EngineerRecipes.Valid(recipe))return "Unknown construction option.";
            if(s==null||!s.Server||!SupportTeams.Engineer(s.Spec)||s.Mode!=SquadMode.Ground||s.Vehicle.disabled)return "Select deployed friendly engineers.";
            if(!Finite(point.x)||!Finite(point.y)||!Finite(point.z))return "Invalid construction site.";
            int cost=EngineerRecipes.Costs[recipe];string name=EngineerRecipes.Names[recipe];
            if(SupportTeams.Materials(s)<cost)return name+" requires "+cost+" construction supplies.";
            var work=s.GetComponent<EngineeringWork>();if(work==null||work.ordered)return "Engineers unavailable or already building.";
            GlobalPosition supported;if(!SquadCommandUI.TryMapGround(point,out supported))return "Choose dry supported land for construction.";
            var requested=supported.ToLocalPosition()-Vector3.up*Plugin.GroundHeight.Value;
            if((requested-s.transform.position).sqrMagnitude>500f*500f)return "Choose a site within500m of the engineers.";
            Vector3 ground;
            if(recipe==0)
            {
                if(!FobPlacement.TryFit(s,requested,out var pad,out var blocked))return blocked;
                ground=pad.Ground;
            }
            else if(!ValidGunSite(s,requested,out ground,out var gunReason,recipe))return gunReason;
            if((ground-s.transform.position).sqrMagnitude>12f*12f&&!GroundMovement.SetDestination(s,ground.ToGlobalPosition(),true))return "No reachable path to construction site.";
            work.withdrawUntil=0;if((ground-s.transform.position).sqrMagnitude<=12f*12f)NavigationPolicy.Hold(s);
            work.squad=s;work.builder=player;work.site=ground.ToGlobalPosition();work.recipe=recipe;work.ordered=true;work.completes=0;
            return "Engineers ordered to build "+name+": "+cost+" supplies, "+EngineerRecipes.Seconds[recipe]+" seconds on site.";
        }
        private static bool ValidGunSite(Squad s,Vector3 requested,out Vector3 ground,out string reason,int recipe=1)
        {
            reason="Construction needs dry supported ground.";
            if(!WalkSurface.Ground(requested,s.Vehicle,null,0,out ground)||ground.y<Datum.LocalSeaY)return false;
            bool defense=recipe==7||recipe==8;
            float x=defense?5:recipe==5?2.3f:recipe==6?2f:1.4f,z=defense?5:recipe==5?.6f:recipe==6?4f:1.4f;
            foreach(var delta in new[]{new Vector3(-x,0,-z),new Vector3(x,0,-z),new Vector3(-x,0,z),new Vector3(x,0,z)})
            {Vector3 sample;if(!WalkSurface.Ground(ground+s.transform.TransformDirection(delta),s.Vehicle,null,0,out sample)||Mathf.Abs(sample.y-ground.y)>.65f){reason="Field gun footprint is unsupported or too uneven.";return false;}}
            foreach(var shape in Physics.OverlapBox(ground+Vector3.up*.8f,new Vector3(x,.65f,z),s.transform.rotation,Physics.AllLayers,QueryTriggerInteraction.Ignore))
            {var owner=WalkSurface.Owner(shape);if(owner!=s.Vehicle&&(owner!=null&&owner.GetComponent<Squad>()==null&&!(owner is Missile)||owner==null&&shape.bounds.max.y>ground.y+.15f)){reason="Construction site occupied by "+(owner==null?"an obstacle":owner.unitName)+".";return false;}}
            reason="";return true;
        }
        private static bool Finite(float n)=>!float.IsNaN(n)&&!float.IsInfinity(n)&&Mathf.Abs(n)<1000000;
        private void Update()
        {
            if(squad==null||!squad.Server||!ordered||Time.time<next)return;next=Time.time+.5f;
            if(recipe==RepairIndex){TickRepair();return;}
            int cost=EngineerRecipes.Costs[recipe];
            if(squad.Vehicle.disabled||squad.Mode!=SquadMode.Ground||SupportTeams.Materials(squad)<cost){ordered=false;TransportUI.Notice("FOB construction cancelled: engineers unavailable or supplies lost.");return;}
            if((site.ToLocalPosition()-squad.transform.position).sqrMagnitude>14f*14f){if(completes>0){ordered=false;TransportUI.Notice("FOB construction cancelled after engineers left the site.");}return;}
            if(completes==0){NavigationPolicy.Hold(squad);completes=Time.time+EngineerRecipes.Seconds[recipe];return;}
            if(Time.time<completes)return;
            ordered=false;
            var requested=site.ToLocalPosition();
            FobPlacement.Site placement=default(FobPlacement.Site);
            Vector3 ground=requested;
            if(recipe==0)
            {
                if(!FobPlacement.TryFit(squad,requested,out placement,out var blocked))
                {TransportUI.Notice(blocked);return;}
                ground=placement.Ground;
            }
            else if(!ValidGunSite(squad,requested,out ground,out var gunReason,recipe))
            {TransportUI.Notice(gunReason);return;}
            try
            {
                // Spawn before committing supplies; no await or second order
                // can intervene in this authoritative transaction.
                if(recipe!=0)
                {
                    Unit created;
                    int kind=EngineerRecipes.FieldKind(recipe);
                    if(kind>=0)
                    {
                        var gun=FieldEmplacements.Spawn(kind,squad.Vehicle.HQ.Value as FactionHQ,ground,squad.transform.rotation,builder);
                        if(gun==null)throw new Exception("Field weapon failed to spawn");
                        LastGun=gun;created=gun.Vehicle;
                    }
                    else if(recipe==7||recipe==8)created=FieldDefenses.Spawn(recipe-7,squad,ground);
                    else created=FieldStructures.Spawn(recipe-4,squad.Vehicle.HQ.Value as FactionHQ,ground,squad.transform.rotation);
                    if(created==null)throw new Exception("Construction failed to spawn");
                    if(!SupportTeams.Spend(squad,cost)){NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(created.gameObject);throw new Exception("Construction resource transaction failed");}
                    created.GetComponent<FieldWeapon>()?.ClaimKillCredit(builder);
                    LastStructure=created;Withdraw(ground);TransportUI.Notice(EngineerRecipes.Names[recipe]+" built; "+cost+" supplies used."+(kind>=0?" Assign any infantry squad to operate it.":""));return;
                }
                var built=CreateFob(squad,placement);
                if(built==null)throw new Exception("Native FOB failed to register");
                if(!SupportTeams.Spend(squad,FobCost))throw new Exception("FOB resource transaction failed");
                LastBuilt=built;Withdraw(ground);TransportUI.Notice("Helipad FOB operational;240 construction supplies used.");
            }
            catch(Exception ex){Plugin.Log.LogError("Engineer construction failed: "+ex);TransportUI.Notice("Construction failed; supplies retained. See log.");}
        }
        internal static Airbase CreateFob(Squad squad,Vector3 ground)
        {
            if(!FobPlacement.TryFit(squad,ground,out var placement,out var reason))
                throw new InvalidOperationException(reason);
            return CreateFob(squad,placement);
        }

        private static Airbase CreateFob(Squad squad,FobPlacement.Site placement)
        {
            if(GameAssets.i.airbasePrefab==null)throw new Exception("Native airbase template unavailable");
            var deck=placement.Position+placement.Rotation*(Vector3.up*placement.DeckHeight);
            Unit pad=null;GameObject baseObject=null;SavedAirbase saved=null;
            try
            {
                pad=Spawner.i.SpawnUnit(placement.Definition,placement.Position,placement.Rotation,Vector3.zero,squad.Vehicle,null);pad.HQ.Value=squad.Vehicle.HQ.Value;
                UnitRegistry.persistentUnitLookup[pad.persistentID]=new PersistentUnit(pad,pad.persistentID);
                AccessTools.Property(typeof(Unit),"NetworkUniqueName").SetValue(pad,"NOINF_FOB_"+pad.persistentID.Id,null);
                // 0.35 removed this optional pad label SyncVar. The native
                // attached airbase still has its own saved/display name.
                AccessTools.Property(typeof(Unit),"NetworkunitName")?.SetValue(pad,"Engineer FOB Helipad",null);
                baseObject=UnityEngine.Object.Instantiate(GameAssets.i.airbasePrefab,Catalog.Templates.transform,false);baseObject.SetActive(false);baseObject.transform.SetParent(pad.transform,false);baseObject.transform.localPosition=Vector3.zero;
                var airbase=baseObject.GetComponent<Airbase>();if(airbase==null)throw new Exception("Native base component missing");
                saved=new SavedAirbase{UniqueName="<UNIT_AIRBASE>++"+pad.UniqueName,DisplayName="Infantry FOB "+pad.persistentID.Id,faction=((FactionHQ)squad.Vehicle.HQ.Value).faction.factionName,Capturable=true,CaptureDefense=1,CaptureRange=60,Center=deck.ToGlobalPosition(),SelectionPosition=(deck+new Vector3(0,15,-25)).ToGlobalPosition()};
                saved.VerticalLandingPoints=new System.Collections.Generic.List<GlobalPosition>{(deck+placement.Rotation*(Vector3.up*.1f)).ToGlobalPosition()};saved.ServicePoints=new System.Collections.Generic.List<GlobalPosition>{deck.ToGlobalPosition()};
                F.Set(airbase,"airbaseSettings",saved);F.Set(airbase,"attachedUnit",pad);MissionManager.CurrentMission.airbases.Add(saved);
                baseObject.SetActive(true);AccessTools.Method(typeof(Airbase),"SetupAttachedAirbase").Invoke(airbase,new object[]{pad});
                NetworkManagerNuclearOption.i.ServerObjectManager.Spawn(baseObject);
                foreach(var hangar in pad.GetComponentsInChildren<Hangar>(true))airbase.AddHangar(hangar);
                AccessTools.Method(typeof(Airbase),"CaptureFaction").Invoke(airbase,new object[]{squad.Vehicle.HQ.Value as FactionHQ});
                if(!airbase.GetAvailableAircraft().Any())throw new Exception("Native FOB has no usable aircraft/hangar");
                return airbase;
            }
            catch
            {
                if(saved!=null)MissionManager.CurrentMission.airbases.Remove(saved);
                if(baseObject!=null){try{NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(baseObject);}catch{UnityEngine.Object.Destroy(baseObject);}}
                if(pad!=null)NetworkManagerNuclearOption.i.ServerObjectManager.Destroy(pad.gameObject);
                throw;
            }
        }
    }

    // Native Airbase.attachedUnit is a serialized prefab reference, not a
    // SyncVar. Restore our dynamic attachment from its server-assigned key
    // before the native client initialization chooses custom/attached mode.
    [HarmonyPatch(typeof(Airbase),"OnStartClientOnly")]
    internal static class EngineeringBaseAttachment
    {
        private const string Prefix="<UNIT_AIRBASE>++NOINF_FOB_";
        internal static bool Ours(Airbase airbase)=>F.Get<string>(airbase,"networkUniqueName")?.StartsWith(Prefix,StringComparison.Ordinal)==true;
        internal static bool Link(Airbase airbase)
        {
            string name=F.Get<string>(airbase,"networkUniqueName");uint id;Unit pad;
            if(name==null||!name.StartsWith(Prefix,StringComparison.Ordinal))return true;
            if(!uint.TryParse(name.Substring(Prefix.Length),out id)||!new PersistentID{Id=id}.TryGetUnit(out pad)||pad==null)return false;
            F.Set(pad,"UniqueName","NOINF_FOB_"+id);F.Set(airbase,"attachedUnit",pad);airbase.transform.SetParent(pad.transform,false);airbase.transform.localPosition=Vector3.zero;
            var saved=airbase.SavedAirbase;if(saved!=null)saved.DisplayName="Infantry FOB "+id;
            return true;
        }
        private static bool PrefixInit(Airbase __instance)
        {
            if(__instance.IsServer||!Ours(__instance)||Link(__instance))return true;
            var pending=__instance.GetComponent<EngineeringBaseClientLink>()??__instance.gameObject.AddComponent<EngineeringBaseClientLink>();pending.Wait(__instance);return false;
        }
        // Explicit Harmony name because the string prefix constant shares the
        // ordinary convention name used by Harmony's automatic discovery.
        [HarmonyPrefix]private static bool Before(Airbase __instance)=>PrefixInit(__instance);
    }
    internal sealed class EngineeringBaseClientLink:MonoBehaviour
    {
        private Airbase airbase;private float until;
        internal void Wait(Airbase value){airbase=value;until=Time.unscaledTime+30;}
        private void Update()
        {
            if(airbase==null){enabled=false;return;}
            if(EngineeringBaseAttachment.Link(airbase)){enabled=false;AccessTools.Method(typeof(Airbase),"OnStartClientOnly").Invoke(airbase,null);}
            else if(Time.unscaledTime>=until){enabled=false;Plugin.Log.LogWarning("Engineer FOB attachment did not arrive within30seconds; base initialization deferred.");}
        }
    }
}
