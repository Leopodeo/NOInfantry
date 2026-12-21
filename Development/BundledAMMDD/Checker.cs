using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace MissionModChecker {
[BepInPlugin(Guid, "AMMDD", "0.6.11")]
public sealed partial class Checker : BaseUnityPlugin {
    public const string Guid = "leo.nuclearoption.missionmodchecker";
    internal static Checker Instance;
    Harmony patches;
    string title, problem, notice, editorPath;
    bool author, visible, confirmPack;
    List<Requirement> allRequirements;
    NommCatalog nomm;
    float catalogRefreshAt;
    BepInEx.Configuration.ConfigEntry<string> nommExe;
    void RefreshCatalog(bool now=false) {
        if(!now&&Time.realtimeSinceStartup<catalogRefreshAt)return;
        catalogRefreshAt=Time.realtimeSinceStartup+30f;
        try {nomm=NommCatalog.ReadLocal();} catch(Exception e) {nomm=null;Logger.LogDebug("NOMM registry: "+e.Message);}
    }
    void OpenNomm() {
        try {
            string path=nommExe.Value.Trim();
            if(path.Length==0){Application.OpenURL(NommCatalog.ReleasesUrl);return;}
            // The executable path comes only from the player's local config, never from a mission.
            if(!Path.IsPathRooted(path)||path.StartsWith(@"\\")||!Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase)||!File.Exists(path))
                throw new InvalidOperationException("Set NOMM Executable to the full local path of your NOMM .exe.");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Path.GetFullPath(path)) {
                UseShellExecute=false, WorkingDirectory=Path.GetDirectoryName(Path.GetFullPath(path))
            });
        } catch(Exception e){notice="Couldn't open NOMM: "+e.Message;}
    }
    void ExportPack() {
        try {
            string pack=nomm.MakePack(allRequirements);
            string dir=Path.Combine(Paths.ConfigPath,"MissionModChecker","Modpacks");
            Directory.CreateDirectory(dir);
            string path=Path.Combine(dir,"mission-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+System.Guid.NewGuid().ToString("N").Substring(0,8)+".nomm.json");
            using(var fs=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var wr=new StreamWriter(fs,new UTF8Encoding(false)))wr.Write(pack);
            GUIUtility.systemCopyBuffer=path;
            notice="Modpack saved. Path copied. In NOMM: Library → ⋯ → Import Modpack. Only import if you want to switch loadouts.";
        } catch(Exception e) {notice="Not exported: "+e.Message;}
        finally {confirmPack=false;}
    }
    List<Requirement> missing;
    void Awake() {
        Instance=this;
        nommExe=Config.Bind("NOMM","Executable", "", "Optional full path to your own local NOMM executable. Used only when you click Open NOMM; never set by missions.");
        patches=new Harmony(Guid);
        Hook(typeof(MissionSaveLoad).FullName, "TryReadJson",
            new[]{typeof(MissionKey),typeof(string),typeof(Mission).MakeByRefType(),typeof(string).MakeByRefType()}, "BeforeDeserialization", false);
        Hook("MissionPicker", "SelectMission", new[]{typeof(MissionKey)}, "BeforePicker", false);
        Hook("MissionPicker", "ConfirmPressed", Type.EmptyTypes, "BeforePickerAction", false);
        Hook("MissionPicker", "HidePicker", Type.EmptyTypes, "BeforePickerAction", false);
        Hook("NuclearOption.MissionEditorScripts.MissionEditorLoadMenuV2", "LoadMission", new[]{typeof(MissionKey)}, "BeforeEditor", false);
        var settings=AccessTools.TypeByName("NuclearOption.MissionEditorScripts.MissionSettingTabManager");
        if(settings!=null) Hook(settings.FullName,"OpenParameters",Type.EmptyTypes,"BeforeParameters",false);
        var upload=AccessTools.TypeByName("NuclearOption.ModScripts.WorkshopUploadItem");
        if(upload!=null) Hook("NuclearOption.ModScripts.Impl.MissionMod", "GetUploadFiles",
            new[]{typeof(List<string>),upload}, "AfterUploadList", true);
    }
    void Hook(string typeName,string name,Type[] args,string callback,bool after) {
        try {
            var t=AccessTools.TypeByName(typeName);
            var original=t==null?null:AccessTools.DeclaredMethod(t,name,args);
            if(original==null){Logger.LogWarning("Unsupported game build: "+typeName+"."+name);return;}
            var method=new HarmonyMethod(typeof(Checker),callback);
            if(after) patches.Patch(original,postfix:method); else patches.Patch(original,prefix:method);
            Logger.LogInfo("Hooked "+typeName+"."+name);
        } catch(Exception e) {Logger.LogError(name+": "+e.Message);}
    }
    static bool BeforePicker(MissionPicker __instance,ref MissionKey __0) {
        if(Instance==null)return true;
        if(Instance.visible || Instance.PickerLocked(__instance))return false;
        if(!__0.IsValid())return true;
        __0=ResolveWorkshopKey(__0);
        if(Instance.Check(__0))return true;
        Instance.OfferInstall(__instance,__0);
        Instance.LockPicker(__instance);
        // Let the game clear the old preview and disable its Play button once.
        __0=default(MissionKey);
        return true;
    }
    static bool BeforePickerAction(MissionPicker __instance) {
        return Instance==null || !Instance.PickerLocked(__instance);
    }
    void OnDestroy() {
        UnlockPicker();
        DestroyNative();
        patches?.UnpatchSelf();
        if(Instance==this)Instance=null;
    }
    static bool BeforeEditor(MissionKey __0) {
        if(Instance==null)return true;
        if(Instance.visible)return false;
        if(!__0.IsValid()||Instance.Check(__0))return true;
        if(Instance.missing!=null&&Instance.missing.Count>0&&Instance.missing.All(m=>m.IsAudio)&&
           !__0.WorkshopId.HasValue&&MainJson(__0)!=null) {
            Instance.playKey=__0;
            Instance.editorAudioRepair=true;
        }
        return false;
    }
    static void AfterUploadList(List<string> __0, object __1) {
        try {
            if(__0==null || __1==null)return;
            var t=__1.GetType();
            string folder=AccessTools.Field(t,"Folder")?.GetValue(__1) as string;
            string name=AccessTools.Field(t,"DisplayName")?.GetValue(__1) as string;
            if(String.IsNullOrEmpty(folder)||String.IsNullOrEmpty(name)||name=="."||name==".."||name!=Path.GetFileName(name)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return;
            string file=name+Manifest.Suffix;
            var path=Path.Combine(folder,file);
            if(File.Exists(path)) {
                Manifest.Read(path);
                if(!__0.Contains(file)) __0.Add(file);
                Instance.Logger.LogInfo("Including mission requirements in Workshop upload: "+file);
            }
        } catch(Exception e){throw new InvalidOperationException("Mission requirements could not be staged. Fix the required-mods file in the mission editor before uploading.",e);}
    }
    static MissionKey ResolveWorkshopKey(MissionKey key) {
        if(!key.IsValid()||!key.WorkshopId.HasValue)return key;
        if(!String.IsNullOrEmpty(key.Key)&&String.Equals(Path.GetExtension(key.Key),".json",StringComparison.OrdinalIgnoreCase)&&File.Exists(key.Key))return key;
        return MissionGroup.Workshop.ResolveKey(key);
    }
    static string JsonPath(MissionKey key) {
        key=ResolveWorkshopKey(key);
        string path;
        return key.IsValid() && key.Group!=null && key.Group.TryGetFilePath(key,out path)?path:null;
    }
    static string MainJson(MissionKey key) {
        if(!key.IsValid()||key.WorkshopId.HasValue)return null;
        if(ReferenceEquals(key.Group,MissionGroup.User))return JsonPath(key);
        if(ReferenceEquals(key.Group,MissionGroup.EditorMissions))
            return JsonPath(EditorMissionGroup.CreateUserKey(key));
        return null;
    }
    static string AuthorPath(MissionKey key) {return MissionFiles.AuthorPath(MainJson(key));}
    static string ReadPath(MissionKey key) {return MissionFiles.ReadPath(JsonPath(key),MainJson(key));}
    static List<Requirement> ReadRequirements(MissionKey key,string raw=null) {
        var path=ReadPath(key);
        var required=path!=null&&File.Exists(path)?Manifest.Read(path):new List<Requirement>();
        if(!required.Any(m=>String.Equals(m.id,MissionRequirementProbe.EditorId,StringComparison.OrdinalIgnoreCase))) {
            if(raw==null)raw=MissionRequirementProbe.ReadBoundedMission(JsonPath(key));
            MissionRequirementProbe.AddKnownRequirements(required,raw);
        }
        return required;
    }
    static List<Requirement> Unmet(List<Requirement> required) {
        return required.Where(mod=>mod.IsAudio ? !AudioInstalled(mod) : !Chainloader.PluginInfos.TryGetValue(mod.id,out PluginInfo p)
            ||p.Instance==null||!Manifest.meets(p.Metadata.Version,mod.minVersion)).ToList();
    }
    // Covers any native path that reads a saved mission without going through the picker.
    // Avoid spawning a modal while the game is scanning Workshop items.
    static bool BeforeDeserialization(MissionKey __0,string __1,ref Mission __2,ref string __3,ref bool __result) {
        if(Instance==null||!__0.IsValid()||__0.Group==null)return true;
        try {
            var unmet=Unmet(ReadRequirements(__0,__1));
            if(unmet.Count==0)return true;
            __3="Required mods not loaded: "+String.Join(", ",unmet.Select(m=>m.name).ToArray())+
                ". Select the mission in the mission browser to see the requirements.";
            Instance.Logger.LogInfo(__3);
        } catch(Exception e) {
            __3="The mission requirements could not be read: "+e.Message;
            Instance.Logger.LogWarning(__3);
        }
        __2=null;__result=false;return false;
    }
    bool Check(MissionKey key) {
        try {
            var required=ReadRequirements(key);
            var unmet=Unmet(required);
            if(unmet.Count==0) { if(!author)visible=false; return true; }
            RefreshCatalog();
            Show(key.Name,unmet,null);
            allRequirements=required;
            return false;
        } catch(Exception e){Logger.LogWarning(e.Message);Show(key.Name,null,"The requirements file could not be read. Ask the mission author for a corrected copy.");return false;}
    }
    void Show(string heading,List<Requirement> mods,string error){
        playKey=default(MissionKey); editorAudioRepair=false; allRequirements=null; confirmPack=false; notice=null; details=false; playerReady=false; failedDownload=null; verifiedDownloads.Clear(); reviewReady=false; inspected.Clear(); manual.Clear();
        title=heading; missing=mods; problem=error; visible=true; author=false;
    }
    void Update() {
        if(!visible)UnlockPicker(); UpdateNative(); SafeInstallUpdate();
        if(visible && Input.GetKeyDown(KeyCode.Escape)){ if(author)CloseNative();else if(!installing)ClosePanel();else if(failedDownload!=null||reviewReady)cancelInstall=true;return;}
        if(installing)return;
        if(!Input.GetKeyDown(KeyCode.F8)||GameManager.gameState!=GameState.Editor)return;
        if(visible&&author)return;
        OpenAuthor();
    }
    void OpenAuthor() {
        if(GameManager.gameState!=GameState.Editor||visible)return;
        ResetAuthorUi();
        title="Required mods";notice=null;
        author=true;visible=true;editorPath=null;
        RefreshCatalog(true);
        try {
            Mission current=MissionManager.CurrentMission;
            if(current==null || !current.LoadKey.HasValue || current.LoadKey.Value.WorkshopId.HasValue)
                {notice="Save a local copy with Save As, then reopen Required Mods.";return;}

            var key=current.LoadKey.Value;
            title=String.IsNullOrWhiteSpace(current.Name)?key.Name:current.Name;
            editorPath=AuthorPath(key);
            if(editorPath==null){notice="Save the mission with Save or Save As (not just autosave), then press F8 again.";return;}
            var previous=ReadPath(key);
            if(previous!=null){
                draft.Load(Manifest.Read(previous));
                if(!String.Equals(previous,editorPath,StringComparison.OrdinalIgnoreCase))
                    notice="Found requirements in this autosave. Click Save Required Mods to copy them to the main mission. The old copy is unchanged.";
            }
        } catch(Exception e){notice="Could not read the previous list: "+e.Message;}
    }
    void Save() {
        try {
            if(editorPath==null) return;
            Mission active=MissionManager.CurrentMission;
            if(GameManager.gameState!=GameState.Editor||active==null||!active.LoadKey.HasValue||
                active.LoadKey.Value.WorkshopId.HasValue||!String.Equals(editorPath,AuthorPath(active.LoadKey.Value),StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("The selected mission changed. Close this panel and press F8 again.");
            var list=draft.ForSave();
            var output=Manifest.Write(list);
            string temp=editorPath+"."+System.Guid.NewGuid().ToString("N")+".tmp";
            try {
                File.WriteAllText(temp,output,new UTF8Encoding(false));
                if(File.Exists(editorPath))File.Replace(temp,editorPath,null);else File.Move(temp,editorPath);
            } finally { if(File.Exists(temp))File.Delete(temp); }
            draft.Load(list);unsavedDialog=false;
            notice="Saved "+list.Count+" requirement(s) beside the main mission. Workshop uploads include this file; include it yourself when sharing a folder.";
        } catch(Exception e){notice="Not saved: "+e.Message;}
    }
}
}

