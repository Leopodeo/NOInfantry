using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static partial class CargoStyleChecks
    {
        private static void Check(bool ok,string text){if(!ok)throw new Exception(text);}
        internal static async UniTask Run()
        {
            string output=Path.Combine(BepInEx.Paths.GameRootPath,"cargo-style-validation.txt");
            File.WriteAllText(output,"Native selector hierarchy, slot bounds, font fit and control actions.\n");
            if(NuclearOption.UIStyleSystem.ThemeManager.Active==null)NuclearOption.UIStyleSystem.ThemeManager.InitThemeManager();
            File.WriteAllLines(Path.Combine(BepInEx.Paths.GameRootPath,"native-build-scenes.txt"),Enumerable.Range(0,UnityEngine.SceneManagement.SceneManager.sceneCountInBuildSettings).Select(UnityEngine.SceneManagement.SceneUtility.GetScenePathByBuildIndex));
            await UnityEngine.SceneManagement.SceneManager.LoadSceneAsync("GameWorld",UnityEngine.SceneManagement.LoadSceneMode.Additive);
            await UniTask.Delay(200);
            var native=GameplayUI.i==null?GameAssets.i.settingsMenu:F.Get<GameObject>(GameplayUI.i,"aircraftSelectionMenu");
            File.AppendAllText(output,"Native donor: "+native.name+"\n");
            var integrationHost=new GameObject("Inactive native loadout fixture");integrationHost.SetActive(false);integrationHost.transform.SetParent(F.Get<Canvas>(GameplayUI.i,"menuCanvas").transform,false);
            var nativeInstance=UnityEngine.Object.Instantiate(native,integrationHost.transform,false);
            var loadout=nativeInstance.GetComponentInChildren<LoadoutSelector>(true);
            Check(loadout!=null,"Native gameplay loadout selector was not loaded.");
            foreach(string aircraftName in new[]{"Ibis","Tarantula","Mercator"})
            {
                var prefab=Encyclopedia.i.aircraft.First(a=>a.unitName.Contains(aircraftName)).unitPrefab.GetComponent<Aircraft>();
                F.Set(loadout,"aircraft",prefab);AccessTools.Method(typeof(LoadoutSelector),"ShowHardpoints").Invoke(loadout,null);await UniTask.Yield();
                var attached=loadout.GetComponent<InfantryCargoPanel>();Check(attached!=null,"Native loadout did not receive the cargo menu.");
                var integrated=F.Get<NativeCargoView>(attached,"view");var host=F.Get<Transform>(loadout,"backgroundTransform");
                Check(integrated!=null&&integrated.EntrySlot.parent==host&&integrated.Entry.transform.parent==integrated.EntrySlot,"Cargo entry escaped the native loadout panel.");
                Check(host.GetComponentsInChildren<Button>(true).Count(b=>b.name=="INFANTRY CARGO")==1,"Aircraft switching duplicated the cargo entry.");
                await CheckEntry(host,integrated,aircraftName,output);
                integrated.Entry.onClick.Invoke();Check(integrated.Root.activeSelf,"Native loadout entry failed to open.");
                var nativeRows=F.Get<System.Collections.Generic.List<WeaponSelector>>(loadout,"weaponSelectors");
                await CargoPicture(integrated,"cargo-"+aircraftName+".png");
                if(aircraftName=="Ibis"&&Environment.GetCommandLineArgs().Contains("--infantry-mp1"))
                {
                    foreach(var row in nativeRows)row.SetValue(null);
                    var pylons=nativeRows.Where(row=>F.Get<HardpointSet>(row,"hardpointSet").weaponOptions.Contains(SupplyGlideStore.PylonMount)).ToArray();
                    Check(pylons.Length==2,"Expected two Ibis Grasshopper pylons");
                    foreach(var row in pylons)row.SetValue(SupplyGlideStore.PylonMount);
                    attached.SyncLoadedManifest();
                    int team=Array.FindIndex(Catalog.Specs,spec=>spec.Members.Length==2);
                    attached.ChangeSquad(team,1,true);
                    Check(F.Get<bool>(attached,"pending"),"Expected uncommitted cargo edits");
                    var menu=nativeInstance.GetComponentInChildren<AircraftSelectionMenu>(true);
                    Check(menu!=null&&F.Get<LoadoutSelector>(menu,"loadoutSelector")==loadout,"Native Fly menu selector missing");
                    // Use the same handler called before the actual Fly coroutine.
                    SpawnManifest.CommitBeforeFly(menu);
                    Check(!F.Get<bool>(attached,"pending"),"Fly did not commit staged cargo");
                    var request=(Loadout)AccessTools.Method(typeof(LoadoutSelector),"GenerateLoadoutFromDropdowns").Invoke(loadout,null);
                    // Emulate an older 0.9.1 Ibis preset with 17 slots.
                    var legacy=request.Clone();
                    int slotCount=legacy.mounts.Count;
                    Check(slotCount>17,"Ibis did not get fixed schema");
                    legacy.mounts.RemoveRange(17,slotCount-17);
                    string original=SpawnManifest.Describe(legacy);
                    NativeInfantryCargoOptions.NormalizeSavedCargoSlots(prefab,legacy);
                    Check(legacy.mounts.Count==slotCount&&SpawnManifest.Describe(legacy)==original,
                        "Old preset selections were not preserved while padding trailing cargo slots");
                    File.AppendAllText(output,"PASS: existing 17-slot preset migrated without changing occupied slots.\n");
                    string manifest=SpawnManifest.Describe(request);
                    File.AppendAllText(output,manifest+"\n");
                    Check(CargoConfiguration.Seats(request)==Transport.Capacity(prefab)&&request.mounts.Count(m=>m.WeaponMount==SupplyGlideStore.PylonMount)==2,"Mixed request lost content");
                    using(var w=Mirage.Serialization.NetworkWriterPool.GetWriter()){
                        LoadoutWriters.WriteLoadout(w,request);
                        using(var reader=Mirage.Serialization.NetworkReaderPool.GetReader(w.ToArraySegment(),null))
                            Check(request.SameManifest(LoadoutWriters.ReadLoadout(reader)),"Mixed request changed in transit");
                    }
                    File.AppendAllText(output,"PASS: full Ibis infantry and both Grasshoppers round-trip.\n");
                    return;
                }
                var front=nativeRows.First(row=>(CargoBayOccupancy.Bay(F.Get<HardpointSet>(row,"hardpointSet"))&CargoBayOccupancy.Bays.Front)!=0);
                var stock=BayTestMount(front);front.SetValue(stock);
                var extra=nativeRows.First(row=>CargoConfiguration.Extra(F.Get<HardpointSet>(row,"hardpointSet")));extra.SetValue(Catalog.CargoMounts[4]);F.Get<int[]>(attached,"counts")[4]=1;
                CheckOnlyCargoMenu(prefab,nativeRows,front,extra,stock);
                File.AppendAllText(output,"PASS: "+aircraftName+" deployable infantry hidden from regular cargo, legacy mod cargo migrated.\n");
                attached.SyncLoadedManifest();Check(F.Get<int[]>(attached,"counts")[4]==1,"Restored native selectors did not populate cargo quantities");attached.ResetInfantry(false);Check(front.GetValue()==stock&&nativeRows.All(row=>!Catalog.CargoMounts.Contains(row.GetValue())),"Reset removed native cargo or retained custom infantry");
                front.SetValue(null);attached.SyncLoadedManifest();
                if(Environment.GetCommandLineArgs().Contains("--infantry-field076-profile"))
                {
                    for(int kind=0;kind<4;kind++)
                    {
                        FieldLoadout.Set(prefab,0,kind);
                        FieldLoadout.SetInternal(prefab,kind,false);
                    }
                    var tab=integrated.Root.GetComponentsInChildren<Button>(true)
                        .Single(button=>button.GetComponentInChildren<TMP_Text>(true).text=="EMPLACEMENTS");
                    tab.onClick.Invoke();
                    Check(integrated.FieldPage.activeSelf,"Emplacements tab did not show.");
                    integrated.FieldModes[0].onClick.Invoke();
                    bool internalMode=(FieldLoadout.InternalMask(prefab)&1)!=0;
                    bool accepted=FieldCargoFit.Plan(prefab,CargoBayOccupancy.Bays.None,0,new[]{1,0,0,0},1,out _,out _,out _);
                    Check(internalMode==accepted,aircraftName+" selector did not enforce real gun fit.");
                    if(accepted)
                    {
                        integrated.FieldPluses[0].onClick.Invoke();
                        Check(FieldLoadout.Count(prefab,0)==1,"Tarantula internal gun quantity did not save.");
                        Check(integrated.FieldModes[0].GetComponentInChildren<TMP_Text>(true).text=="INTERNAL CARRY",
                            "The field mode label did not update.");
                        var rear=nativeRows.First(row=>(CargoBayOccupancy.Bay(F.Get<HardpointSet>(row,"hardpointSet"))&CargoBayOccupancy.Bays.Rear)!=0);
                        var rearStock=BayTestMount(rear);
                        // This inactive menu fixture does not instantiate stock UnitCargo.
                        // MercatorFieldCargoChecks covers the occupied native main hold.
                        if(!rearStock.Cargo)
                        {
                            rear.SetValue(rearStock);
                            attached.SyncLoadedManifest();
                            Check(integrated.Notice.text.IndexOf("rear cargo",StringComparison.OrdinalIgnoreCase)>=0,
                                "Native cargo conflict was not explained in the loadout.");
                            rear.SetValue(null);
                        }
                        attached.SyncLoadedManifest();
                        FieldLoadout.Set(prefab,0,0);
                        FieldLoadout.SetInternal(prefab,0,false);
                    }
                    File.AppendAllText(output,"PASS "+aircraftName+" actual Emplacements loadout, mode and fit.\n");
                    integrated.Root.GetComponentsInChildren<Button>(true)
                        .Single(button=>button.GetComponentInChildren<TMP_Text>(true).text=="INFANTRY")
                        .onClick.Invoke();
                }
                await CheckFitting(integrated,attached,aircraftName,output);
                if(aircraftName=="Mercator")
                {
                    int team=Array.FindIndex(Catalog.Specs,spec=>spec.Members.Length==2);
                    Check(team>=0,"Missing two-person team.");
                    attached.ChangeSquad(team,1,true);
                    int available=F.Get<int[]>(attached,"counts")[team];
                    Check(available==CargoConfiguration.Limit(prefab)/2&&available>8,
                        "Mercator bulk load stopped at "+available+" squads.");
                    integrated.BackButton.onClick.Invoke();
                    Check(nativeRows.Count(row=>row.GetValue()==Catalog.MountFor(team,false))==available,
                        "Failed to commit full Mercator manifest.");
                    attached.SyncLoadedManifest();
                    Check(F.Get<int[]>(attached,"counts")[team]==available,"Reopening lost Mercator squads.");
                    attached.ResetInfantry(false);
                    integrated.Entry.onClick.Invoke();
                    File.AppendAllText(output,"PASS: Mercator loaded, saved and restored "+available+" two-person squads with a responsive cargo selector.\n");
                }
                integrated.PlusButtons[5].onClick.Invoke();
                integrated.PlusButtons[11].onClick.Invoke();
                Check(nativeRows.All(row=>!Catalog.CargoMounts.Contains(row.GetValue())),"Changing the preset applied it before closing.");
                integrated.BackButton.onClick.Invoke();
                Check(nativeRows.Any(row=>row.GetValue()==Catalog.CargoMounts[5])&&
                    nativeRows.Any(row=>row.GetValue()==Catalog.CargoMounts[11]),"Back did not commit both support presets.");
                integrated.Entry.onClick.Invoke();
                attached.ResetInfantry(false);
                integrated.PlusButtons[4].onClick.Invoke();
                integrated.PlusButtons[4].onClick.Invoke();
                integrated.ChuteButtons[4].onClick.Invoke();
                Check(integrated.ChuteButtons[4].GetComponentInChildren<TMP_Text>(true).text=="CHUTES 1/2",
                    "Per-squad parachute count is wrong.");
                integrated.BackButton.onClick.Invoke();
                Check(nativeRows.Count(row=>row.GetValue()==Catalog.MountFor(4,true))==1&&
                    nativeRows.Count(row=>row.GetValue()==Catalog.MountFor(4,false))==1,
                    "Mixed normal and equipped native cargo selections were not saved.");
                attached.SyncLoadedManifest();
                Check(F.Get<int[]>(attached,"chuteCounts")[4]==1,"Reopening the loadout lost its parachute option.");
                integrated.Entry.onClick.Invoke();
                File.AppendAllText(output,"PASS: "+aircraftName+" selected, committed and restored one equipped and one normal Recon Team.\n");
                File.AppendAllText(output,"PASS: "+aircraftName+" RESET INFANTRY preserved a native bay selection while clearing custom selections.\n");

                AccessTools.Method(typeof(InfantryCargoPanel),"OnDisable").Invoke(attached,null);Check(!integrated.Root.activeSelf,"Closing loadout left the modal visible.");
                File.AppendAllText(output,"PASS: "+aircraftName+" native ShowHardpoints integration, single entry, modal open/close; host layout="+(host.GetComponent<LayoutGroup>()?.GetType().Name??"anchored fallback")+"\n");
            }
            UnityEngine.Object.Destroy(integrationHost);await UniTask.Yield();
            if(Environment.GetCommandLineArgs().Contains("--infantry-cargo-only078"))return;
            var buttons=native.GetComponentsInChildren<Button>(true);
            var donor=buttons.FirstOrDefault(b=>b.GetComponentInChildren<TMP_Text>(true)!=null&&b.name.IndexOf("Save",StringComparison.OrdinalIgnoreCase)>=0)??buttons.FirstOrDefault(b=>b.GetComponentInChildren<TMP_Text>(true)!=null);
            Check(donor!=null,"Native settings menu has no usable button/font donor.");var text=donor.GetComponentInChildren<TMP_Text>(true);
            var canvasObject=new GameObject("Native cargo style fixture",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            var canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=200;
            var scaler=canvasObject.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);
            Canvas.ForceUpdateCanvases();int changes=0,applied=0,reset=0;
            var view=NativeCargoView.Build(canvas.transform,canvas,donor,text,NativeCargoView.Surface(donor.transform),(i,n)=>changes+=n,()=>applied++,()=>reset++);
            NativeCargoView.Bottom(view.EntrySlot,20,20,132,26);
            view.Summary.text="3 squads / 24 soldiers    |    Capacity 24";
            Check(view.Root.GetComponentsInChildren<ScrollRect>(true).Length==1&&view.Quantities.Length==Catalog.Specs.Length,"Menu lost native scrolling or squad rows.");
            Check(view.BackButton.onClick.GetPersistentEventCount()==0,"Native donor retained an unrelated click action.");
            Check(view.Summary.font==text.font&&view.BackButton.transition==donor.transition&&view.BackButton.colors.normalColor!=view.BackButton.colors.highlightedColor,"Game font or native button states were not retained.");
            Check(typeof(InfantryCargoPanel).GetMethod("OnGUI",BindingFlags.NonPublic|BindingFlags.Instance)==null,"Legacy IMGUI cargo panel remains.");
            var icon=ModelAssets.CargoFor(6).texture;var pixels=icon.GetPixels();int first=icon.height,last=0;for(int y=0;y<icon.height;y++)for(int x=0;x<icon.width;x++)if(pixels[y*icon.width+x].a>.05f){first=Mathf.Min(first,y);last=Mathf.Max(last,y);}Check(last-first+1<=52&&first>=20&&last<icon.height-16,"Cargo icon lacks vertical HUD clearance");File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,"cargo-icon-015.png"),icon.EncodeToPNG());
            view.Entry.onClick.Invoke();Check(view.Root.activeSelf,"Entry did not open the cargo menu.");
            var plus=view.Root.GetComponentsInChildren<Button>(true).First(b=>b.name=="+");plus.onClick.Invoke();Check(changes==1,"Quantity action failed.");
            view.BackButton.onClick.Invoke();Check(applied==1&&!view.Root.activeSelf,"Closing did not commit once.");
            view.Entry.onClick.Invoke();
            Check(view.ResetButton!=null,"Infantry loadout reset button is missing.");
            view.ResetButton.onClick.Invoke();Check(reset==1,"Reset handler was duplicated or failed.");
            NativeCargoView.SetEnabled(view.PlusButtons[0],false);
            Check(!view.PlusButtons[0].IsInteractable()&&view.PlusButtons[0].GetComponent<CanvasGroup>().alpha<.5f,
                "Over-capacity plus button did not dim or block interaction.");
            NativeCargoView.SetEnabled(view.PlusButtons[0],true);
            view.Notice.text="Controlled native UI preview — normal loadout placement still requires player inspection.";
            await Capture(canvas,"cargo-native-style.png");
            var scroll=view.Root.GetComponentInChildren<ScrollRect>();scroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();await UniTask.Delay(50);
            Check(scroll.content.rect.height>scroll.viewport.rect.height,"Cargo list is not scrollable.");
            await Capture(canvas,"cargo-native-style-bottom.png");
            view.Root.SetActive(false);view.EntrySlot.gameObject.SetActive(false);
            int policy=0,closed=0;
            var actions=new System.Collections.Generic.HashSet<int>();
            var commands=NativeTransportView.Build(canvasObject.transform,()=>policy++,n=>actions.Add(n),()=>closed++);
            Check(commands.AircraftControls.GetComponent<ScrollRect>().verticalScrollbar!=null,"F6 scrollbar missing.");
            commands.Root.SetActive(true);commands.Policy.text="Squads hold position until you issue a tactical-map order.";commands.Status.text="VL-49 Tarantula  |  Seats 16 / 24";
            commands.Survivors.text="Infantry Squad  |  8 aboard\nAssault Squad  |  7 aboard";
            commands.Message.text="";
            float savedTempo=Plugin.DeploymentTempo.Value;
            Check(commands.Tempo!=null&&commands.Tempo.minValue==.5f&&commands.Tempo.maxValue==2f,"F6 tempo slider range missing");
            commands.Tempo.value=1.37f;Check(Mathf.Abs(Plugin.DeploymentTempo.Value-1.37f)<.001f,"F6 slider failed to update existing tempo setting");
            commands.Tempo.value=10f;Check(Plugin.DeploymentTempo.Value==2f,"F6 slider did not clamp maximum tempo");Plugin.DeploymentTempo.Value=savedTempo;
            commands.Navigation.onClick.Invoke();
            foreach(var control in commands.AircraftControls.GetComponentsInChildren<Button>(true))if(!commands.DoorChoices.Contains(control))control.onClick.Invoke();
            Check(commands.DoorChoices.Length==4&&commands.DoorChoices.All(b=>b!=null),"Missing per-operation door choices");
            commands.Root.GetComponentsInChildren<Button>(true).First(b=>b.name=="CLOSE (ESC)").onClick.Invoke();
            Check(policy==1&&closed==1&&actions.SetEquals(new[]{0,7,10,11,14,15,16,17,18,19,20,21,34,35,36,37,(int)Stabo.Action,FieldCabin.UnloadAction}),
                "Command-menu callbacks changed.");
            TransportPolishChecks.Run(commands);
            Check(typeof(TransportUI).GetMethod("OnGUI",BindingFlags.NonPublic|BindingFlags.Instance)==null,"F6 still uses IMGUI.");
            await Capture(commands.CanvasObject.GetComponent<Canvas>(),"command-native-style.png",1600,900);
            File.AppendAllText(output,"PASS: F6 empty and full cabin, pickup and STABO, doors, kit eligibility, drop pod, passenger scroll and compact context.\n");
            commands.SetAircraftControls(false);commands.Status.text="Aircraft cargo controls appear in an Ibis or Tarantula.";commands.Message.text="Use tactical-map orders to command deployed infantry.";Check(!commands.AircraftControls.activeInHierarchy&&commands.Navigation.IsActive(),"On-foot navigation did not retain the policy control.");
            await Capture(commands.CanvasObject.GetComponent<Canvas>(),"command-native-style-onfoot.png");
            commands.Destroy();
            view.Destroy();UnityEngine.Object.Destroy(canvasObject);
            File.AppendAllText(output,"PASS: native styling, cargo commit on close, both support presets, F6 scrollbar and aircraft callbacks, and on-foot visibility.\n");
        }
        // 0.35 merges both Ibis halves and mounts ordinary cargo via UnitCargo.
        private static WeaponMount BayTestMount(WeaponSelector row) =>
            F.Get<HardpointSet>(row,"hardpointSet").weaponOptions
                .Where(m=>m!=null&&!NativeInfantryCargoOptions.Infantry(m))
                .OrderBy(m=>m.Cargo?2:m.name.Contains("Munitions")?0:1).First();

        private static void CheckOnlyCargoMenu(Aircraft aircraft,System.Collections.Generic.List<WeaponSelector> rows,
            WeaponSelector front,WeaponSelector extra,WeaponMount stock)
        {
            foreach(var row in rows)
            {
                var set=F.Get<HardpointSet>(row,"hardpointSet");
                if(CargoConfiguration.Extra(set))
                {
                    Check(!row.gameObject.activeSelf,
                        "An Infantry Cargo-only row is visible in the native loadout.");
                    continue;
                }
                var options=F.Get<System.Collections.IList>(row,"dropdownOptions");
                var dropdown=F.Get<TMP_Dropdown>(row,"dropdown");
                Check(options.Count==dropdown.options.Count&&options.Cast<object>().All(item=>
                    !NativeInfantryCargoOptions.Infantry(F.Get<WeaponMount>(item,"Item2"))),
                    "Native dropdown exposes deployable infantry or has mismatched indices.");
            }

            var sets=aircraft.weaponManager.hardpointSets;
            var legacy=new Loadout();
            foreach(var set in sets)legacy.WeaponSlots().Add(null);
            var modMount=Catalog.MountFor(4,true);
            int frontIndex=rows.IndexOf(front),extraIndex=rows.IndexOf(extra);
            int rearIndex=Array.FindIndex(sets,set=>CargoBayOccupancy.Bay(set)==CargoBayOccupancy.Bays.Rear);
            var stockTroops=sets[frontIndex].weaponOptions.FirstOrDefault(m=>m!=null&&m.Troops);
            Check(front.GetValue()==stock,"A native bay selection failed.");
            if(rearIndex<0)rearIndex=frontIndex;
            else legacy.WeaponSlots()[frontIndex]=stock;
            legacy.WeaponSlots()[rearIndex]=modMount;
            legacy.WeaponSlots()[extraIndex]=Catalog.CargoMounts[4];
            NativeInfantryCargoOptions.MoveLegacySelections(aircraft,legacy);
            Check((frontIndex==rearIndex||legacy.WeaponSlots()[frontIndex]==stock)&&legacy.WeaponSlots()[rearIndex]==null&&
                legacy.WeaponSlots()[extraIndex]==Catalog.CargoMounts[4]&&legacy.WeaponSlots().Count(m=>m==modMount)==1,
                "Legacy infantry migration lost native cargo or the squad's parachute choice.");
            if(stockTroops!=null)
            {
                legacy.WeaponSlots()[frontIndex]=stockTroops;
                NativeInfantryCargoOptions.MoveLegacySelections(aircraft,legacy);
                front.SetValue(stockTroops);
                Check(front.GetValue()==null&&legacy.WeaponSlots()[frontIndex]==null,
                    "Legacy stock troops still load from the regular cargo menu.");
                front.SetValue(stock);
            }
        }

        internal static async UniTask CargoPicture(NativeCargoView view,string filename,int width=1280,int height=800)
        {
            var obj=new GameObject("Test screen",typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            var canvas=obj.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=200;
            var parent=view.Root.transform.parent;
            view.Root.transform.SetParent(obj.transform,false);
            Canvas.ForceUpdateCanvases();
            try{await Capture(canvas,filename,width,height);}
            finally{view.Root.transform.SetParent(parent,false);UnityEngine.Object.Destroy(obj);}
        }
        // Exercise the same category, button listeners, hidden selectors and
        // final Fly commit as a player. Only the inactive test menu is changed.
        private static void CheckSpecialistCargo(NativeCargoView view,InfantryCargoPanel panel,string name,string output)
        {
            var tabs=F.Get<Button[]>(view,"filters");
            var loadout=F.Get<LoadoutSelector>(panel,"selector");
            var generate=AccessTools.Method(typeof(LoadoutSelector),"GenerateLoadoutFromDropdowns");
            foreach(var key in new[]{FpvSquad.Key,FpvSquad.WingKey,Crockett.Key,"GREEN_LIGHT"})
            {
                int id=Array.FindIndex(Catalog.Specs,s=>s.Key==key);
                int category=key==Crockett.Key?2:key=="GREEN_LIGHT"?5:4;
                string label=name+" "+key;
                tabs[category].onClick.Invoke();
                var button=view.PlusButtons[id];
                Check(button&&button.interactable&&button.gameObject.activeSelf&&button.transform.parent.gameObject.activeSelf,
                    label+" missing from the appropriate category");
                button.onClick.Invoke();
                bool optional=key==FpvSquad.Key;
                if(optional)view.ChuteButtons[id].onClick.Invoke();
                tabs[6].onClick.Invoke();
                Check(button.transform.parent.gameObject.activeSelf&&view.Quantities[id].text=="1",label+" missing under Loaded");
                panel.CommitPendingForSpawn();
                var request=(Loadout)generate.Invoke(loadout,null);
                Check(request.WeaponSlots().Count(m=>m==Catalog.MountFor(id,optional))==1,label+" mount not committed");
                panel.SyncLoadedManifest();
                Check(F.Get<int[]>(panel,"counts")[id]==1&&F.Get<int[]>(panel,"chuteCounts")[id]==(optional?1:0),
                    label+" failed to reopen with the chosen equipment");
                view.MinusButtons[id].onClick.Invoke();
                panel.CommitPendingForSpawn();
                panel.SyncLoadedManifest();
                Check(F.Get<int[]>(panel,"counts")[id]==0,label+" could not be removed");
            }
            tabs[0].onClick.Invoke();
            File.AppendAllText(output,"PASS: "+name+" four specialist cargo types via native selectors, commit, reopen and remove.\n");
        }
        private static async UniTask CheckFitting(NativeCargoView v,InfantryCargoPanel panel,string name,string output)
        {
            CheckSpecialistCargo(v,panel,name,output);
            foreach(int i in CargoRosterOrder.Indices)
            {
                var spec=Catalog.Specs[i];
                bool release=InfantryCargoPanel.SupportsRelease(i,true);
                Check(release==(!SupportTeams.GroundOnly(spec)&&!Motorbikes.Is(spec)),"Drop-only eligibility "+i);
                if(release&&!ParachutePlan.Capable(spec))Check(Catalog.MountFor(i,true)!=Catalog.MountFor(i,false),"Missing drop-only mount "+i);
            }
            var can=AccessTools.Method(typeof(InfantryCargoPanel),"MayAdd");
            Action check=()=>{
                foreach(int id in CargoRosterOrder.Indices)
                {
                    bool valid=(bool)can.Invoke(panel,new object[]{id});
                    bool loaded=F.Get<int[]>(panel,"counts")[id]>0;
                    Check(v.PlusButtons[id].transform.parent.gameObject.activeSelf==(loaded||valid),name+" wrong fit visibility "+id);
                    Check(v.PlusButtons[id].gameObject.activeSelf==valid&&v.MinusButtons[id].gameObject.activeSelf==loaded,name+" wrong quantity action "+id);
                    if(v.ChuteButtons[id]!=null)Check(v.ChuteButtons[id].gameObject.activeSelf==loaded,"Stray chute choice "+id);
                }
            };
            check();
            v.Root.GetComponentsInChildren<Button>(true).Single(b=>b.name=="Airborne").onClick.Invoke();
            Check(v.PlusButtons[5].transform.parent.gameObject.activeSelf&&v.PlusButtons[11].transform.parent.gameObject.activeSelf,"Both airborne support teams must be reachable");
            if(name=="Ibis")await CargoPicture(v,"cargo-airborne.png",1600,900);
            v.Root.GetComponentsInChildren<Button>(true).Single(b=>b.name=="INFANTRY").onClick.Invoke();
            v.PlusButtons[6].onClick.Invoke();check();
            panel.ChangeSquad(4,1,true);check();
            panel.SetChutes(4,true);
            int q=F.Get<int[]>(panel,"counts")[4];
            Check(q>0&&!v.CanAdd(4)&&F.Get<int[]>(panel,"chuteCounts")[4]==q,"Bulk fill/chutes incorrect");
            v.Root.GetComponentsInChildren<Button>(true).Single(b=>b.name=="Loaded").onClick.Invoke();
            Check(CargoRosterOrder.Indices.Count(i=>v.PlusButtons[i].transform.parent.gameObject.activeSelf)==2,"Loaded must show two team types");
            if(name=="Ibis")await CargoPicture(v,"cargo-loaded.png",1024,600);
            v.ResetButton.onClick.Invoke();
            Check(v.UndoClear.gameObject.activeSelf&&F.Get<int[]>(panel,"counts").Sum()==0,"No reset recovery");
            v.UndoClear.onClick.Invoke();
            Check(!v.UndoClear.gameObject.activeSelf&&F.Get<int[]>(panel,"counts")[6]==1&&F.Get<int[]>(panel,"chuteCounts")[4]==q,"Undo did not restore the manifest and kits");
            panel.ChangeSquad(4,-1,true);
            v.Root.GetComponentsInChildren<Button>(true).Single(b=>b.name=="INFANTRY").onClick.Invoke();
            v.MinusButtons[6].onClick.Invoke();check();
            if(name=="Tarantula")
            {
                v.Root.GetComponentsInChildren<Button>(true).Single(b=>b.name=="EMPLACEMENTS").onClick.Invoke();
                await CargoPicture(v,"cargo-gear.png",1280,720);
                v.Root.GetComponentsInChildren<Button>(true).Single(b=>b.name=="INFANTRY").onClick.Invoke();
            }
            File.AppendAllText(output,"PASS: "+name+" fit filtering, loaded review, fill, clear, reset recovery and parachutes.\n");
        }
        internal static async UniTask Capture(Canvas canvas,string filename,int width=1280,int height=800)
        {
            foreach(var node in canvas.GetComponentsInChildren<Transform>(true))node.gameObject.layer=5;
            var cameraObject=new GameObject("Native menu preview camera");var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.05f,.065f,.075f);camera.cullingMask=1<<5;
            var target=new RenderTexture(width,height,24);camera.targetTexture=target;
            canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=1;
            Canvas.ForceUpdateCanvases();await UniTask.Delay(200);Canvas.ForceUpdateCanvases();foreach(var mask in canvas.GetComponentsInChildren<RectMask2D>())mask.PerformClipping();
            File.WriteAllLines(Path.Combine(BepInEx.Paths.GameRootPath,filename+"-layout.txt"),canvas.GetComponentsInChildren<RectTransform>().Select(r=>r.name+" rect="+r.rect+" pos="+r.position+" culled="+(r.GetComponent<CanvasRenderer>()?.cull.ToString()??"n/a")));
            camera.Render();var old=RenderTexture.active;RenderTexture.active=target;
            var picture=new Texture2D(width,height,TextureFormat.RGB24,false);picture.ReadPixels(new Rect(0,0,width,height),0,0);picture.Apply();RenderTexture.active=old;
            File.WriteAllBytes(Path.Combine(BepInEx.Paths.GameRootPath,filename),picture.EncodeToPNG());
            camera.targetTexture=null;target.Release();UnityEngine.Object.Destroy(target);UnityEngine.Object.Destroy(picture);UnityEngine.Object.Destroy(cameraObject);
        }
    }
}
