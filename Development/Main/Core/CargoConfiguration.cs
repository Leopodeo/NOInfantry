using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace NOInfantry.Squads
{
    internal static class CargoConfiguration
    {
        internal const string SlotPrefix="Infantry Cargo ";
        internal static bool Extra(HardpointSet set){return set.name!=null&&set.name.StartsWith(SlotPrefix,StringComparison.Ordinal);}
        internal static bool Extend(AircraftDefinition definition, Hardpoint customSeed = null,
            IReadOnlyList<WeaponMount> customOptions = null, int customSlots = 0)
        {
            var a=definition.unitPrefab.GetComponent<Aircraft>();var manager=a.weaponManager;
            if(manager.hardpointSets.Any(Extra))return true;
            // Keep at least the original eight slots for saved loadout compatibility.
            // Allocate enough for the smallest team, even when upgrading profiles
            // that used to cap the slot count at eight.
            int minimumTeam=Catalog.Specs.Where(spec=>!spec.Key.StartsWith("SOLO_",System.StringComparison.Ordinal)).Min(spec=>spec.Members.Length);
            int seats=Transport.Capacity(a);
            // Capacity settings still govern valid passengers, but cannot govern
            // the number of serialized slots: the game replaces an otherwise
            // valid incoming loadout if its count differs from the local definition.
            int schemaSeats=HelicopterTransport.Seats(definition)>0?HelicopterTransport.Seats(definition):
                CompactAirTransport.Is(definition)?CompactAirTransport.Seats:customSeed!=null?CargoSlotLayout.KarMaximum:
                PrimroseCompatibility.Is(definition)?CargoSlotLayout.PrimroseMaximum:
                ChimeraCompatibility.Is(definition)?CargoSlotLayout.ChimeraMaximum:
                MercatorCompatibility.Is(definition)?CargoSlotLayout.MercatorMaximum:
                definition.unitName.IndexOf("Tarantula",StringComparison.OrdinalIgnoreCase)>=0?
                    CargoSlotLayout.TarantulaMaximum:CargoSlotLayout.IbisMaximum;
            int minimumSlots=customSeed==null?8:customSlots;
            int requested=CargoSlotLayout.Count(schemaSeats,minimumTeam,minimumSlots,0,int.MaxValue);
            int desired=CargoSlotLayout.Count(schemaSeats,minimumTeam,minimumSlots,
                manager.hardpointSets.Length,TransportLoadoutBounds.Limit);
            if(requested>desired)
                Plugin.Log.LogWarning(definition.unitName+": "+desired+" of "+requested+" infantry slots fit in the native loadout.");
            if(desired==0)return false;
            var seed=customSeed??manager.hardpointSets.Where(s=>s.weaponOptions.Any(m=>m!=null&&m.Cargo)).SelectMany(s=>s.hardpoints).First();
            // Tarantula uses its native cargo floor; other aircraft retain their
            // established permanent attachment. Never own a selectable launcher part
            // or its door/window references. Deselecting the AGM-48 could otherwise
            // propagate native hide/detach state to an unrelated airframe part.
            UnitPart stableBody=customSeed?.part??PayloadStructure.For(a);
            if(stableBody==null)stableBody=a.GetAllParts().FirstOrDefault(part=>part!=null&&part.GetComponentInParent<Aircraft>()==a&&
                part.name.IndexOf("cockpit",StringComparison.OrdinalIgnoreCase)>=0);
            if(stableBody==null){Plugin.Log.LogWarning(definition.unitName+": no safe permanent cockpit for synthetic cargo slots; skipping extension.");return false;}
            var sets=manager.hardpointSets.ToList();int next=sets.SelectMany(s=>s.hardpoints).Max(h=>h.HardpointIndex)+1;
            for(int i=0;i<desired;i++)
            {
                // Extra cargo is aircraft-owned, not a child of a selectable launcher/pylon.
                // Reusing seed.transform as parent could detach our anchors as the player
                // deselects an unrelated weapon. Preserve the native hardpoint location.
                var anchor=new GameObject(SlotPrefix+(i+1).ToString("D2")).transform;
                anchor.SetParent(PayloadStructure.Tarantula(a)?stableBody.transform:a.transform,false);
                anchor.position=seed.transform.position;
                anchor.rotation=seed.transform.rotation;
                // Keep real native bay doors for the cargo Fire/RPC pathway. Do not
                // fabricate independent BayDoor components or change stock hardpoints.
                var point=new Hardpoint{transform=anchor,part=stableBody,bayDoors=new BayDoor[0],doorOpenDuration=0f,HardpointIndex=next++,BuiltInWeapons=new Weapon[0],BuiltInTurrets=new Turret[0]};
                // No pylon mesh/launcher visibility state may be shared with
                // an AGM-48 hardpoint. Retain the field's collection TYPE but
                // give each synthetic slot an independent empty collection.
                object pylons=F.Get<object>(seed,"pylonOptions");
                if(pylons!=null)
                {
                    var t=pylons.GetType();
                    if(t.IsArray)pylons=Array.CreateInstance(t.GetElementType(),0);
                    else if(t.GetConstructor(Type.EmptyTypes)!=null)pylons=Activator.CreateInstance(t);
                }
                F.Set(point,"pylonOptions",pylons);
                var options=new List<WeaponMount>{null};options.AddRange(customOptions??Catalog.InfantryMounts);
                sets.Add(new HardpointSet{name=SlotPrefix+(i+1).ToString("D2"),hardpoints=new List<Hardpoint>{point},weaponOptions=options,precludingHardpointSets=new List<byte>()});
            }
            manager.hardpointSets=sets.ToArray();
            Plugin.Log.LogInfo(definition.unitName+": added "+desired+" fixed infantry cargo slots (schema capacity "+schemaSeats+", local capacity "+seats+", smallest squad "+minimumTeam+").");
            return true;
        }
        internal static int Seats(Loadout loadout)
        {return loadout.WeaponSlots().Where(m=>m!=null&&m.prefab!=null).Select(m=>m.prefab.GetComponent<MountedUnit>()).Where(c=>c!=null&&Catalog.Is(c.definition)).Sum(c=>Motorbikes.Spaces(c.definition.unitPrefab.GetComponent<Squad>().Spec));}
        internal static int Limit(Aircraft a)
        {try{var layout=Cabin.For(a);return Mathf.Min(Transport.Capacity(a),MercatorCompatibility.Is(a.definition)?layout.Seats:layout.PackedSeats);}catch(InvalidOperationException){return Transport.Capacity(a);}}
        internal static void Validate(Aircraft a)
        {
            if(a==null||!Transport.Supported(a.definition)||a.loadout==null)return;
            int occupied=0;var sets=a.weaponManager.hardpointSets;
            var bays=CargoBayOccupancy.ForLoadout(a);
            int available=CargoBayOccupancy.MaxInfantry(a,bays);
            // Keep stock weapons/native cargo and their indices intact. Reject
            // ONLY synthetic infantry selections exceeding the free cabin half.
            for(int i=0;i<Mathf.Min(a.loadout.WeaponSlots().Count,sets.Length);i++)
            {
                var mount=a.loadout.WeaponSlots()[i];if(mount==null||mount.prefab==null)continue;
                var cargo=mount.prefab.GetComponent<MountedUnit>();if(cargo==null||!Catalog.Is(cargo.definition))continue;
                int count=Motorbikes.Spaces(cargo.definition.unitPrefab.GetComponent<Squad>().Spec);
                if(occupied+count>available||!CompactAirTransport.Usable(a,cargo.definition.unitPrefab.GetComponent<Squad>().Spec)||KarTransport.Is(a.definition)&&
                    (ParachuteKit.Equipped(cargo)||!KarTransport.CanCarry(cargo.definition.unitPrefab.GetComponent<Squad>().Spec))||
                    Motorbikes.Is(cargo.definition.unitPrefab.GetComponent<Squad>().Spec)&&!Motorbikes.Fits(a,occupied,cargo.definition.unitPrefab.GetComponent<Squad>().Members.Length))
                {a.loadout.WeaponSlots()[i]=null;Plugin.Log.LogWarning("Refused extra infantry cargo above "+available+" available seats on "+a.definition.unitName+" ("+CargoBayOccupancy.Description(bays)+").");}
                else occupied+=count;
            }
        }
    }
    [HarmonyPatch(typeof(WeaponManager),"SpawnWeapons")]
    internal static class InfantryCapacityGuard
    {
        private static void Prefix(WeaponManager __instance)
        {
            try
            {
                // Do not assume every WeaponManager is an aircraft manager.
                var field=AccessTools.Field(__instance.GetType(),"aircraft");
                if(field==null)return;
                var aircraft=field.GetValue(__instance) as Aircraft;
                // A late join can receive the authoritative aircraft before the
                // infantry handshake. Do not delete its replicated cargo using
                // this spectator's (possibly smaller) offline capacity.
                // Even with a handshake, the host may since have changed the
                // cap or staged a rearm. Only validate previews and authority.
                if(aircraft!=null&&!TransportSession.Replica(aircraft)&&!TransportSession.AwaitingHost&&
                    !CargoRearmSafety.HasPassengers(aircraft))
                    CargoConfiguration.Validate(aircraft);
            }
            catch(Exception ex)
            {
                // The custom capacity check must never abort native spawn.
                Plugin.Log.LogError("Infantry capacity guard failed without blocking native SpawnWeapons: "+ex);
            }
        }
    }

    // This belongs to the native spawn/rearm loadout screen, never the flight F6 UI.
    public sealed class InfantryCargoPanel : MonoBehaviour
    {
        private static InfantryCargoPanel active;
        internal static bool Editing(Aircraft a)=>active!=null&&active.selector!=null&&active.Aircraft==a&&active.selector.isActiveAndEnabled;
        internal static bool IsOpen=>active!=null&&active.isActiveAndEnabled&&active.view!=null&&active.view.Root!=null&&active.view.Root.activeInHierarchy;
        private LoadoutSelector selector;
        private int[] counts,chuteCounts,resetCounts,resetChutes;
        private NativeCargoView view;
        private Button nativeButton;
        private TMP_Text nativeText;
        private string notice="";
        private bool pending,locked;
        private float nextLockPoll;
        private bool DropOnly=>Aircraft!=null&&PrimroseCompatibility.Is(Aircraft.definition);
        internal static bool SupportsRelease(int index,bool dropOnly)
        {
            if(!dropOnly)return true;
            var spec=Catalog.Specs[index];
            return ParachutePlan.Capable(spec)||(!SupportTeams.GroundOnly(spec)&&!Motorbikes.Is(spec)&&Catalog.MountFor(index,true)!=Catalog.CargoMounts[index]);
        }
        private bool KarCarrier => Aircraft != null && KarTransport.Is(Aircraft.definition);
        // The native cargo editor can change a bay without changing its mount.
        private string previousNativeCargoSignature="";
        internal bool RestoringDefaults;
        internal void Bind(LoadoutSelector value)
        {
            active=this;selector=value;resetCounts=resetChutes=null;notice="";RestoringDefaults=false;pending=false;counts=new int[Catalog.Specs.Length];
            chuteCounts=new int[counts.Length];
            foreach(var row in Rows())
            {
                CountMount(row.GetValue());
                if(CargoConfiguration.Extra(F.Get<HardpointSet>(row,"hardpointSet")))row.SetHidden(true);
            }
            previousNativeCargoSignature=NativeSignature();
            if(!KarCarrier)FieldLoadout.Sync(Aircraft);BuildView();
        }
        internal void SyncAppliedManifest()
        {
            if(RestoringDefaults||reconciling||selector==null||counts==null)return;
            var signature=NativeSignature();
            if(signature!=previousNativeCargoSignature)ReconcileCargo(signature);
            else if(!pending)SyncLoadedManifest();
        }
        bool reconciling;
        // Keep compatible selections in their original slots, including the
        // parachute variant. Never rewrite a vehicle entry to make people fit.
        private void ReconcileCargo(string signature)
        {
            if(reconciling)return;
            reconciling=true;
            try
            {
                previousNativeCargoSignature=signature;
                resetCounts=resetChutes=null;
                if(CargoRearmSafety.HasPassengers(Aircraft)){SyncLoadedManifest();return;}
                int room=AvailableSeats(),used=0,removed=0;
                var bays=Bays();
                if(pending)
                {
                    for(int i=0;i<counts.Length;i++)
                    {
                        var spec=Catalog.Specs[i];
                        int size=Motorbikes.Spaces(spec),keep=0;
                        while(keep<counts[i]&&used+size<=room&&(!Motorbikes.Is(spec)||
                            !SharedCargo.Shared(bays)&&Motorbikes.Fits(Aircraft,used,spec.Members.Length)))
                        {used+=size;keep++;}
                        removed+=counts[i]-keep;
                        counts[i]=keep;chuteCounts[i]=Math.Min(keep,chuteCounts[i]);
                    }
                    if(removed>0)notice=removed+" squad(s) no longer fit.";
                    RefreshView();return;
                }
                foreach(var row in Rows())
                {
                    int index=Catalog.MountIndex(row.GetValue(),out _);
                    if(index<0)continue;
                    var spec=Catalog.Specs[index];
                    int size=Motorbikes.Spaces(spec);
                    if(used+size<=room&&(!Motorbikes.Is(spec)||
                        !SharedCargo.Shared(bays)&&Motorbikes.Fits(Aircraft,used,spec.Members.Length)))
                    {used+=size;continue;}
                    row.SetValue(null);removed++;
                }
                if(removed>0)AccessTools.Method(typeof(LoadoutSelector),"UpdateWeapons").Invoke(selector,new object[]{false});
                notice=removed>0?removed+" squad(s) removed to fit the cargo.":"";
                SyncLoadedManifest();
            }
            finally{reconciling=false;}
        }
        internal void SyncLoadedManifest()
        {
            if(selector==null||counts==null)return;
            pending=false;resetCounts=resetChutes=null;Array.Clear(counts,0,counts.Length);Array.Clear(chuteCounts,0,chuteCounts.Length);
            foreach(var row in Rows())CountMount(row.GetValue());
            previousNativeCargoSignature=NativeSignature();RefreshView();
        }
        private void CountMount(WeaponMount mount)
        {
            int index=Catalog.MountIndex(mount,out var chutes);
            if(index<0)return;
            counts[index]++;
            if(chutes)chuteCounts[index]++;
        }
        private static bool Shift=>Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
        internal void ChangeSquad(int index,int delta,bool bulk)
        {
            if(index<0||index>=counts.Length||Aircraft==null||CargoRearmSafety.HasPassengers(Aircraft))return;
            int before=counts[index];
            if(delta>0)
            {
                // Check the actual manifest and bay geometry, including the last slot of a bulk fill.
                while(MayAdd(index)){counts[index]++;if(!bulk)break;}
            }
            else counts[index]=bulk?0:Mathf.Max(0,before-1);
            if(counts[index]==before)return;
            resetCounts=resetChutes=null;
            chuteCounts[index]=DropOnly&&!ParachutePlan.Capable(Catalog.Specs[index])?counts[index]:Mathf.Min(chuteCounts[index],counts[index]);
            pending=true;notice="";RefreshView();
        }
        private void ToggleChutes(int index)=>SetChutes(index,Shift);
        internal void SetChutes(int index,bool bulk)
        {
            if(KarCarrier||DropOnly||index<0||index>=counts.Length||counts[index]==0||ParachutePlan.Capable(Catalog.Specs[index]))return;
            if(CargoRearmSafety.HasPassengers(Aircraft))return;
            chuteCounts[index]=bulk?(chuteCounts[index]==counts[index]?0:counts[index]):(chuteCounts[index]+1)%(counts[index]+1);
            pending=true;
            notice=chuteCounts[index]>0?"Standard parachutes halve ammunition, including rockets.":"";
            RefreshView();
        }
        private List<WeaponSelector> Rows(){return F.Get<List<WeaponSelector>>(selector,"weaponSelectors");}
        private Aircraft Aircraft {get{return selector==null?null:F.Get<Aircraft>(selector,"aircraft");}}
        private void BuildView()
        {
            var canvas=selector.GetComponentInParent<Canvas>();if(canvas==null)return;
            if(nativeButton==null)
                nativeButton=canvas.GetComponentsInChildren<Button>(true).Where(b=>b.GetComponentInChildren<TMP_Text>(true)!=null)
                    .OrderByDescending(b=>{var label=b.GetComponentInChildren<TMP_Text>(true).text??"";return label.IndexOf("save",StringComparison.OrdinalIgnoreCase)>=0||label.IndexOf("back",StringComparison.OrdinalIgnoreCase)>=0||label.IndexOf("close",StringComparison.OrdinalIgnoreCase)>=0;})
                    .FirstOrDefault();
            if(nativeText==null)nativeText=Rows().Select(r=>F.Get<TMP_Text>(r,"hardpointName")).FirstOrDefault(t=>t!=null);
            if(nativeText==null&&nativeButton!=null)nativeText=nativeButton.GetComponentInChildren<TMP_Text>(true);
            if(nativeButton==null||nativeText==null){Plugin.Log.LogWarning("Infantry Cargo menu could not find a native UI donor.");return;}
            if(view!=null)view.Destroy();
            var host=F.Get<Transform>(selector,"backgroundTransform");
            var surface=NativeCargoView.Surface(host);
            view=NativeCargoView.Build(host,canvas,nativeButton,nativeText,surface,(index,delta)=>ChangeSquad(index,delta,Shift),
                CommitChanges,ClearFromMenu,null,KarCarrier?null:(Action<int>)ToggleChutes,
                KarCarrier?null:()=>FieldLoadout.Count(Aircraft),count=>{FieldLoadout.Set(Aircraft,count);RefreshView();},kind=>FieldLoadout.Count(Aircraft,kind),ChangeFieldCount,kind=>(FieldLoadout.InternalMask(Aircraft)&(1<<kind))!=0,ToggleFieldCarry);
            view.DropOnly=DropOnly;view.GroundOnly=KarCarrier;
            view.OnOpen=()=>{resetCounts=resetChutes=null;notice="";RefreshView();};
            view.Restore=RestoreCleared;
            view.OnSectionChanged=()=>{notice="";RefreshView();};
            RefreshView();
        }
        private CargoBayOccupancy.Bays Bays()
        {
            if (CompactAirTransport.Is(Aircraft.definition))
            {
                var busy=CargoBayOccupancy.Bays.None;
                foreach(var row in Rows()){
                    var mount=row.GetValue();
                    if(mount==null || mount.Cargo&&!CargoBayOccupancy.Native(row))continue;
                    busy|=CompactAirTransport.Occupied(Aircraft,F.Get<HardpointSet>(row,"hardpointSet"),mount);
                }
                return busy;
            }
            return CargoBayOccupancy.ForRows(Aircraft,Rows());
        }
        private void ChangeFieldCount(int kind,int count)
        {
            if(Aircraft==null||CargoRearmSafety.HasPassengers(Aircraft))return;
            var current=FieldLoadout.Counts(Aircraft);
            int original=current[kind];
            current[kind]=count;
            if(count>original&&!CheckInternalFit(current,FieldLoadout.InternalMask(Aircraft)))return;
            resetCounts=resetChutes=null;
            FieldLoadout.Set(Aircraft,count,kind);
            RefreshView();
        }
        private void ToggleFieldCarry(int kind)
        {
            var aircraft=Aircraft;
            if(aircraft==null||CargoRearmSafety.HasPassengers(aircraft))return;
            bool internalNow=(FieldLoadout.InternalMask(aircraft)&(1<<kind))!=0;
            if(!internalNow&&!FieldCargoFit.Supported(aircraft))
            {
                notice="This aircraft has no supported internal gun ramp.";
                RefreshView();
                return;
            }
            int updatedMask=FieldLoadout.InternalMask(aircraft)^(1<<kind);
            var proposed=FieldLoadout.Counts(aircraft);
            proposed[kind]=Mathf.Max(1,proposed[kind]);
            if(!internalNow&&!CheckInternalFit(proposed,updatedMask))return;
            resetCounts=resetChutes=null;
            FieldLoadout.SetInternal(aircraft,kind,!internalNow);
            notice=internalNow?"Selected guns will spawn beside the pad.":
                MercatorCompatibility.Is(aircraft.definition)?"Unload the guns before deploying or picking up infantry.":
                "Selected guns will load into the cabin.";
            RefreshView();
        }
        private bool CheckInternalFit(int[] kinds,int mask)
        {
            if(kinds.Where((count,kind)=>(mask & (1<<kind))!=0).Any(count=>count>0)&&
                counts.Where((count,kind)=>Motorbikes.Is(Catalog.Specs[kind])).Any(count=>count>0))
            {notice="Motorbike squads require a clear ramp. Choose Sling Load for the gun.";RefreshView();return false;}
            if(FieldCargoFit.Plan(Aircraft,Bays(),SoldierTotal(),kinds,mask,out _,out _,out var reason))return true;
            notice=reason;
            RefreshView();
            return false;
        }
        private string NativeSignature()
        {
            string signature = string.Join("|",Rows().Where(CargoBayOccupancy.Native).Select(r=>{
                var value=r.GetValue();
                var key=(F.Get<HardpointSet>(r,"hardpointSet").name??"")+":"+(value.prefab==null?"mount":value.prefab.name);
                if(value.Cargo&&r.TryGetUnitCargo(out var container))
                    key+=":"+string.Join(",",container.GetCargoDefinitions().Select(d=>d?.jsonKey));
                return key;
            }).OrderBy(n=>n));
            return KarCarrier ? SelectedKarSeats() + "|" + signature : signature;
        }
        private int SelectedKarSeats()
        {
            var role = Rows().FirstOrDefault(row => KarTransport.IsRoleSelector(Aircraft, F.Get<HardpointSet>(row,"hardpointSet")));
            return role == null ? 0 : KarTransport.Seats(Aircraft, role.GetValue());
        }
        private bool HasConflictingCargo(){return !CargoBayOccupancy.Supported(Bays());}
        private int AvailableSeats()
        {
            var bays=Bays();
            if(KarCarrier)return bays==CargoBayOccupancy.Bays.None?SelectedKarSeats():0;
            if(!FieldCargoFit.Plan(Aircraft,bays,SoldierTotal(),FieldLoadout.Counts(Aircraft),
                FieldLoadout.InternalMask(Aircraft),out var guns,out _,out _))
                return CargoBayOccupancy.MaxInfantry(Aircraft,bays);
            return FieldCargoFit.PassengerCapacity(Aircraft,bays,guns);
        }
        private int SquadSlots(){return Rows().Count(r=>CargoConfiguration.Extra(F.Get<HardpointSet>(r,"hardpointSet")));}
        // Offer one-click recovery only until another edit, airframe change or close.
        private void ClearFromMenu()
        {
            if(counts.Sum()==0||CargoRearmSafety.HasPassengers(Aircraft))return;
            var saved=(int[])counts.Clone();var kits=(int[])chuteCounts.Clone();
            ResetInfantry(false);
            resetCounts=saved;resetChutes=kits;RefreshView();
        }
        private void RestoreCleared()
        {
            if(resetCounts==null||counts.Sum()!=0||CargoRearmSafety.HasPassengers(Aircraft))return;
            int[] blank=counts;counts=resetCounts;
            bool fits=counts.Sum()<=SquadSlots()&&SoldierTotal()<=AvailableSeats()&&BikeManifestFits()&&!HasConflictingCargo();
            if(!fits){counts=blank;notice="The previous squads no longer fit.";resetCounts=resetChutes=null;RefreshView();return;}
            chuteCounts=resetChutes;resetCounts=resetChutes=null;pending=true;notice="Infantry restored.";RefreshView();
        }
        // Reset only infantry cargo. Keep ammo, missiles, native bay cargo,
        // and the aircraft's other weapons or loadout selections untouched.
        internal void ResetInfantry(bool automatic)
        {
            if(CargoRearmSafety.HasPassengers(Aircraft)){notice=CargoRearmSafety.Reason;RefreshView();return;}
            bool changed=false;
            foreach(var row in Rows())
            {
                if(!Catalog.InfantryMount(row.GetValue()))continue;
                row.SetValue(null);changed=true;
            }
            pending=false;resetCounts=resetChutes=null;Array.Clear(counts,0,counts.Length);Array.Clear(chuteCounts,0,chuteCounts.Length);
            if(changed)AccessTools.Method(typeof(LoadoutSelector),"UpdateWeapons").Invoke(selector,new object[]{false});
            notice=automatic?"Cargo changed. Infantry selection reset.":"Infantry cleared. Other cargo and weapons kept.";
            RefreshView();
        }
        private bool BikeManifestFits(int addIndex=-1)
        {
            // counts already includes all saved infantry mounts, in the same order used by Apply.
            int cursor=0;
            for(int i=0;i<counts.Length;i++)for(int n=0;n<counts[i]+(addIndex==i?1:0);n++)
            {
                if(Motorbikes.Is(Catalog.Specs[i])&&!Motorbikes.Fits(Aircraft,cursor,Catalog.Specs[i].Members.Length))return false;
                cursor+=Motorbikes.Spaces(Catalog.Specs[i]);
            }
            return true;
        }
        private int SoldierTotal(){return counts.Select((n,i)=>n*Motorbikes.Spaces(Catalog.Specs[i])).Sum();}
        private bool MayAdd(int index)
        {
            var a=Aircraft;
            if(index<0||index>=counts.Length||!SupportsRelease(index,DropOnly))return false;
            if(a!=null&&!CompactAirTransport.Usable(a,Catalog.Specs[index]))return false;
            if(KarCarrier)return KarTransport.CanCarry(Catalog.Specs[index])&&
                counts.Sum()<SquadSlots()&&SoldierTotal()+Motorbikes.Spaces(Catalog.Specs[index])<=AvailableSeats();
            return a!=null&&index>=0&&index<counts.Length&&!HasConflictingCargo()&&
                (!Motorbikes.Is(Catalog.Specs[index])||!FieldLoadout.Counts(a)
                    .Where((count,kind)=>(FieldLoadout.InternalMask(a)&(1<<kind))!=0).Any(count=>count>0))&&
                BikeManifestFits(index)&&FieldCargoFit.Plan(a,Bays(),SoldierTotal()+Motorbikes.Spaces(Catalog.Specs[index]),
                    FieldLoadout.Counts(a),FieldLoadout.InternalMask(a),out _,out _,out _)&&counts.Sum()<SquadSlots()&&SoldierTotal()+Motorbikes.Spaces(Catalog.Specs[index])<=AvailableSeats();
        }
        private void RefreshView()
        {
            if(view==null||Aircraft==null)return;
            int soldiers=SoldierTotal(),squads=counts.Sum(),slots=SquadSlots(),limit=AvailableSeats();
            var bays=Bays();
            bool conflict=HasConflictingCargo();
            locked=CargoRearmSafety.HasPassengers(Aircraft);bool editable=!locked;
            string occupancy=bays==CargoBayOccupancy.Bays.None?"":CargoBayOccupancy.Description(bays);
            bool fit=FieldCargoFit.Plan(Aircraft,bays,soldiers,FieldLoadout.Counts(Aircraft),
                FieldLoadout.InternalMask(Aircraft),out var guns,out _,out var fitReason);
            bool bikes=counts.Where((count,i)=>count>0&&Motorbikes.Is(Catalog.Specs[i])).Any();
            int people=0;
            for(int i=0;i<counts.Length;i++)
            {
                var spec=Catalog.Specs[i];
                people+=counts[i]*spec.Members.Length;
                if(view.Quantities[i]==null)continue;
                // Reuse a single packing plan during redraw. Revalidate at click and commit.
                bool bike=Motorbikes.Is(spec);
                bool allowed=editable&&CompactAirTransport.Usable(Aircraft,spec)&&SupportsRelease(i,DropOnly)&&squads<slots&&soldiers+Motorbikes.Spaces(spec)<=limit&&
                    (KarCarrier?KarTransport.CanCarry(spec):!conflict&&fit&&(!bike||guns.Length==0)&&(!bikes&&!bike||BikeManifestFits(i)));
                view.ShowSquad(i,counts[i],chuteCounts[i],allowed,editable);
            }
            view.ShowTotals(Aircraft.definition.unitName,soldiers,limit,people,squads,slots,editable,resetCounts!=null);
            view.Notice.text=!editable?CargoRearmSafety.Reason:KarCarrier&&limit==0?"Select an APC or IFV turret configuration and leave the ammo-box rack empty.":
                !fit?fitReason:conflict?"Clear a cargo bay to make room for infantry.":
                soldiers>limit||squads>slots?"Remove squads to fit the available space.":
                (occupancy.Length>0?occupancy+(notice.Length>0?".  "+notice:""):notice);
        }
        private void OnDisable()
        {
            if(view==null||view.Root==null||!view.Root.activeSelf)return;
            CommitChanges();view.Root.SetActive(false);
        }
        private void OnDestroy(){if(active==this)active=null;if(view!=null)view.Destroy();}
        private void Update()
        {
            if(view==null)return;bool supported=Aircraft!=null&&Transport.Supported(Aircraft.definition);
            view.EntrySlot.gameObject.SetActive(supported);if(!supported){view.Root.SetActive(false);return;}
            if(!RestoringDefaults&&!reconciling){
                string signature=NativeSignature();
                if(signature!=previousNativeCargoSignature)ReconcileCargo(signature);
            }
            if(view.Root.activeSelf&&Time.unscaledTime>=nextLockPoll)
            {
                nextLockPoll=Time.unscaledTime+.4f;
                if(locked!=CargoRearmSafety.HasPassengers(Aircraft))SyncLoadedManifest();
            }
            if(view.Root.activeSelf&&Input.GetKeyDown(KeyCode.Escape)){CommitChanges();view.Root.SetActive(false);}
        }
        internal void CommitPendingForSpawn() { if(pending)CommitChanges(); }
        internal void CommitChanges()
        {
            MenuFlightSafety.ArmFireRelease();
            if(!pending||Aircraft==null)return;
            pending=false;Apply();RefreshView();
        }
        internal void Apply()
        {
            if(CargoRearmSafety.HasPassengers(Aircraft)){notice=CargoRearmSafety.Reason;RefreshView();return;}
            var a=Aircraft;var rows=Rows();var extras=rows.Where(r=>CargoConfiguration.Extra(F.Get<HardpointSet>(r,"hardpointSet"))).ToArray();
            var wanted=new List<WeaponMount>();
            for(int i=0;i<counts.Length;i++)
                for(int n=0;n<counts[i];n++)wanted.Add(Catalog.MountFor(i,n<chuteCounts[i]||DropOnly));
            if(!KarCarrier&&!CheckInternalFit(FieldLoadout.Counts(a),FieldLoadout.InternalMask(a)))return;
            if(!BikeManifestFits()||wanted.Count>extras.Length||counts.Select((n,i)=>n*Motorbikes.Spaces(Catalog.Specs[i])).Sum()>AvailableSeats()){notice="Manifest exceeds available cabin half.";return;}
            if(HasConflictingCargo())
            {notice="Both native cargo bays occupied or native bay unrecognized; no safe infantry section available.";return;}
            foreach(var row in rows)if(Catalog.InfantryMount(row.GetValue()))row.SetValue(null);
            for(int i=0;i<extras.Length;i++)extras[i].SetValue(i<wanted.Count?wanted[i]:null);
            AccessTools.Method(typeof(LoadoutSelector),"UpdateWeapons").Invoke(selector,new object[]{false});
            notice="";
        }
    }
    [HarmonyPatch(typeof(LoadoutSelector),"ShowHardpoints")]
    internal static class InfantryCargoLoadoutUI
    {
        private static void Postfix(LoadoutSelector __instance)
        {
            var a=F.Get<Aircraft>(__instance,"aircraft");if(a==null||!Transport.Supported(a.definition))return;
            var panel=__instance.GetComponent<InfantryCargoPanel>()??__instance.gameObject.AddComponent<InfantryCargoPanel>();panel.Bind(__instance);
        }
    }
    [HarmonyPatch(typeof(LoadoutSelector),"LoadDefaults")]
    internal static class CargoRestoredDefaults
    {
        static void Prefix(LoadoutSelector __instance)
        {
            NativeInfantryCargoOptions.RestoreSavedManifest(F.Get<Aircraft>(__instance,"aircraft"));
            var p=__instance.GetComponent<InfantryCargoPanel>();if(p!=null)p.RestoringDefaults=true;
        }
        static void Postfix(LoadoutSelector __instance){var p=__instance.GetComponent<InfantryCargoPanel>();if(p!=null){p.RestoringDefaults=false;p.SyncLoadedManifest();}}
        static Exception Finalizer(LoadoutSelector __instance,Exception __exception){var p=__instance.GetComponent<InfantryCargoPanel>();if(p!=null)p.RestoringDefaults=false;return __exception;}
    }
    [HarmonyPatch(typeof(LoadoutSelector),"UpdateWeapons")]
    internal static class CargoAppliedSelection
    {static void Postfix(LoadoutSelector __instance){__instance.GetComponent<InfantryCargoPanel>()?.SyncAppliedManifest();}}

}
