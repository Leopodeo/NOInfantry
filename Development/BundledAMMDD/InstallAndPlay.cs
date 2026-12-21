
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Diagnostics;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Newtonsoft.Json;
using NuclearOption.SavedMission;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.Networking;

namespace MissionModChecker {
public sealed partial class Checker {
    sealed class Resume {
        public string Key, Workshop, MissionHash, ManifestHash;
        public long ExpiresUtc;
    }
    static string ResumePath => Path.Combine(Paths.ConfigPath,"MissionModChecker","InstallAndPlay.json");
    MissionKey playKey;
    bool installing, resumeStopped, editorAudioRepair;
    int installStep, downloadIndex, downloadCount;
    float downloadFraction=-1;
    string failedDownload;
    bool retryDownload,cancelInstall,reviewReady,approveInstall,skipDownload;
    readonly HashSet<string> verifiedDownloads=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string NicePackage(string id) => missing?.FirstOrDefault(m=>m.id==id)?.name??id;
    readonly Dictionary<string,string> inspected=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string> manual=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    float resumeStarted=-1f, nextResumeCheck;
    static string Digest(string path) {
        using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    void OfferInstall(MissionPicker picker,MissionKey key) {
        playKey=default(MissionKey);
        if(installing || GameManager.gameState!=GameState.Menu) return;
        var menu=UnityEngine.Object.FindFirstObjectByType<SinglePlayerMenu>();
        if(menu==null || !ReferenceEquals(AccessTools.Field(typeof(SinglePlayerMenu),"picker")?.GetValue(menu),picker)) return;
        if(key.WorkshopId.HasValue || ReferenceEquals(key.Group,MissionGroup.User)) playKey=key;
    }
    static string AudioRoot(Requirement m,string stagedEditorDir=null) {
        string relative=stagedEditorDir;
        if(Chainloader.PluginInfos.TryGetValue(MissionRequirementProbe.EditorId,out PluginInfo p)&&p.Instance!=null){
            string root=Path.GetFullPath(Paths.PluginPath).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            string dll=Path.GetFullPath(p.Location);
            if(!dll.StartsWith(root,StringComparison.OrdinalIgnoreCase))return null;
            relative=Path.GetDirectoryName(dll.Substring(root.Length));
        }
        if(relative==null)return null;
        return Path.Combine(relative,"Packs",m.audioPack).Replace('\\','/');
    }
    static bool AudioInstalled(Requirement m) {
        var root=AudioRoot(m);
        return root!=null&&AudioPackage.Installed(m,root,SafeTarget);
    }
    string SourceFor(Requirement m)=>KnownUpgrade.Source(m.id,!String.IsNullOrEmpty(m.url)?m.url:nomm?.SafeDownload(m),m.minVersion);
    static string LoadedUpgradePath(Requirement m,string url) {
        string relative=KnownUpgrade.Path(m.id,url);
        if(relative==null || !Chainloader.PluginInfos.TryGetValue(m.id,out PluginInfo p) ||
           p.Instance==null || Manifest.meets(p.Metadata.Version,m.minVersion))return null;
        return String.Equals(Path.GetFullPath(p.Location),SafeTarget(relative),StringComparison.OrdinalIgnoreCase)?relative:null;
    }
    List<Requirement> InstallPlan() {
        if(!playKey.IsValid()||missing==null||missing.Count==0)return null;
        var list=missing.Where(m=>StandardPackage.Kind(SourceFor(m))!=null&&(m.IsAudio||!Chainloader.PluginInfos.ContainsKey(m.id)||LoadedUpgradePath(m,SourceFor(m))!=null)).OrderBy(m=>m.IsAudio?1:0).ToList();
        return list.Count==0?null:list;
    }
    void StartInstall() {
        var plan=InstallPlan();
        if(installing||plan==null)return;
        verifiedDownloads.Clear();inspected.Clear();manual.Clear();
        foreach(var m in missing.Where(m=>!plan.Contains(m))){
            manual[m.id]=Chainloader.PluginInfos.ContainsKey(m.id)?"Installed copy needs a manual update":"Use the download page for this package";
        }
        failedDownload=null;retryDownload=cancelInstall=reviewReady=approveInstall=skipDownload=false;
        installStep=0; downloadCount=plan.Count; downloadIndex=0; downloadFraction=-1; installing=true;
        notice="Inspecting downloads. Nothing will install until you approve."; playerReady=false;
        StartCoroutine(ReportInstall(InstallAndPlay(playKey,plan)));
    }
    IEnumerator InstallAndPlay(MissionKey key,List<Requirement> plan) {
        var dir=Path.Combine(Paths.ConfigPath,"MissionModChecker","stage-"+System.Guid.NewGuid().ToString("N"));
        var files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var added=new List<string>();
        var upgrades=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        var upgradeArgs=new List<string>();
        var receipts=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var replaced=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        bool audioOnly=plan.All(p=>p.IsAudio);
        var originalState=GameManager.gameState;
        bool success=false, ticketWritten=false;
        string stagedEditorDir=null;
        try {
            Directory.CreateDirectory(dir);
            var missionFile=JsonPath(key);
            var manifestFile=ReadPath(key);
            var ticket=new Resume { Key=key.Key, Workshop=key.WorkshopId.HasValue?key.WorkshopId.Value.ToString():null,
                MissionHash=Digest(missionFile), ManifestHash=Digest(manifestFile), ExpiresUtc=DateTime.UtcNow.AddMinutes(10).Ticks };
            var plugin=KnownUpgrade.RestartHelper(Info.Location, Paths.PluginPath);
            foreach(var p in plan){
                downloadIndex++; downloadFraction=-1;
                notice="Inspecting "+p.name+"."; playerReady=false;
                string url=SourceFor(p), expectedHash=p.IsAudio?p.sha256.ToLowerInvariant():null, issue=null;
                string upgrade=LoadedUpgradePath(p,url);
                if(upgrade!=null||!p.IsAudio)expectedHash=KnownUpgrade.ArchiveHash(p.id,url)??expectedHash;
                string audioRoot=p.IsAudio?AudioRoot(p,stagedEditorDir):null;
                if(p.IsAudio && audioRoot==null){manual[p.id]="Install NO Editor Tools before this audio pack.";continue;}
                string download=Path.Combine(dir,p.id+".download");
                var kind=StandardPackage.Kind(url);
                if(kind=="tag"||kind=="latest"){
                    string metadata=Path.Combine(dir,p.id+".release");
                    bool ok=false;
                    using(var request=UnityWebRequest.Get(StandardPackage.Api(url))){
                        request.SetRequestHeader("Accept","application/vnd.github+json");
                        request.SetRequestHeader("User-Agent","AMMDD-NuclearOption");
                        request.downloadHandler=new DownloadHandlerFile(metadata);
                        request.timeout=25;request.redirectLimit=0;
                        var op=request.SendWebRequest();
                        while(!op.isDone){if(request.downloadedBytes>1024UL*1024){request.Abort();break;}yield return null;}
                        ok=request.result==UnityWebRequest.Result.Success;
                    }
                    try {
                        if(!ok||new FileInfo(metadata).Length>1024L*1024)throw new IOException("Could not read the public release.");
                        url=StandardPackage.ReleaseAsset(url,File.ReadAllText(metadata),out expectedHash);
                    } catch(Exception e){issue=e.Message;}
                }
                if(issue==null){
                    while(true){
                        bool ok;
                        if(File.Exists(download))File.Delete(download);
                        using(var request=UnityWebRequest.Get(url)){
                            request.downloadHandler=new DownloadHandlerFile(download);
                            request.timeout=90;request.redirectLimit=3;
                            var op=request.SendWebRequest();
                            while(!op.isDone){
                                downloadFraction=request.downloadProgress>0?request.downloadProgress:-1f;
                                if(request.downloadedBytes>(ulong)StandardPackage.MaxBytes){request.Abort();break;}
                                yield return null;
                            }
                            ok=request.result==UnityWebRequest.Result.Success;
                        }
                        if(ok)break;
                        failedDownload=p.id;retryDownload=false;downloadFraction=-1;
                        notice="Could not download "+p.name+". Retry or skip it.";playerReady=false;
                        while(!retryDownload&&!cancelInstall&&!skipDownload)yield return null;
                        failedDownload=null;playerReady=false;
                        if(cancelInstall)yield break;
                        if(skipDownload){skipDownload=false;issue="Download failed. Install manually.";break;}
                    }
                }
                if(issue==null)try{
                    if(new FileInfo(download).Length>StandardPackage.MaxBytes)throw new InvalidDataException("Download is too large.");
                    var digest=Digest(download);
                    if(expectedHash!=null&&digest!=expectedHash)throw new InvalidDataException("Release checksum did not match.");
                    Version version=null;
                    var staged=p.IsAudio?AudioPackage.Stage(download,dir,audioRoot,p):
                        StandardPackage.Stage(download,url,dir,p,out version);
                    if(upgrade!=null&&(!staged.ContainsKey(upgrade)||staged.Keys.Count(k=>k.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))!=1||
                       !KnownUpgrade.Newer(version,Chainloader.PluginInfos[p.id].Metadata.Version)))
                        throw new IOException("The release does not provide a newer in-place replacement.");
                    string editorDir=null;
                    if(!p.IsAudio&&String.Equals(p.id,MissionRequirementProbe.EditorId,StringComparison.OrdinalIgnoreCase)){
                        var dll=staged.Keys.FirstOrDefault(k=>String.Equals(Path.GetFileName(k),"NOEditorTools.dll",StringComparison.OrdinalIgnoreCase));
                        if(dll!=null)editorDir=Path.GetDirectoryName(dll);
                    }
                    foreach(var f in staged){
                        var output=SafeTarget(f.Key);
                        if((files.TryGetValue(f.Key,out string prior)&&Digest(prior)!=Digest(f.Value))||
                           AudioPackage.Conflicts(output,f.Value,String.Equals(f.Key,upgrade,StringComparison.OrdinalIgnoreCase)||(p.IsAudio&&String.Equals(f.Key,audioRoot+"/"+AudioPackage.Receipt,StringComparison.OrdinalIgnoreCase))))throw new IOException("An existing file differs from the verified package. Your copy was preserved.");
                    }
                    if(upgrade!=null)upgrades.Add(upgrade,Digest(SafeTarget(upgrade)));
                    foreach(var f in staged)files[f.Key]=f.Value;
                    if(p.IsAudio)receipts.Add(audioRoot+"/"+AudioPackage.Receipt);
                    if(editorDir!=null)stagedEditorDir=editorDir;
                    inspected[p.id]=(p.IsAudio?"Audio only":upgrade==null?"Version "+version:"Upgrade "+Chainloader.PluginInfos[p.id].Metadata.Version+" → "+version)+"  /  "+url+"\nSHA-256: "+digest;
                    verifiedDownloads.Add(p.id);
                }catch(Exception e){issue=e.Message;}
                if(issue!=null)manual[p.id]=issue;
            }
            if(verifiedDownloads.Count==0){notice="Nothing could be installed automatically. See the reasons beside each mod.";yield break;}
            reviewReady=true;playerReady=false;
            notice=manual.Count==0?"Only install downloads you trust. Audio packs contain no plugins.":
                "Some mods need manual setup. You can install the ready packages now.";
            while(!approveInstall&&!cancelInstall)yield return null;
            reviewReady=false;playerReady=false;
            if(cancelInstall){notice="No mods were installed.";yield break;}
            if(!audioOnly&&(manual.Count==0||upgrades.Count>0)&&(!File.Exists(plugin)||File.Exists(ResumePath)))
                throw new IOException("The restart helper is missing or there is a pending restart.");
            if(GameManager.gameState!=originalState || Digest(missionFile)!=ticket.MissionHash || Digest(manifestFile)!=ticket.ManifestHash)
                throw new InvalidOperationException("The mission changed while downloading. Reopen it and try again.");
            foreach(var f in files){
                var output=SafeTarget(f.Key);
                if(upgrades.TryGetValue(f.Key,out string currentHash)){
                    if(!File.Exists(output)||Digest(output)!=currentHash||File.Exists(output+KnownUpgrade.Pending))
                        throw new IOException("Installed copy changed or an update is already pending.");
                    continue;
                }
                if(AudioPackage.Conflicts(output,f.Value,receipts.Contains(f.Key)))
                    throw new IOException("An existing file needs a manual update: "+f.Key);
            }
            foreach(var f in files.OrderBy(f=>receipts.Contains(f.Key)?1:0)){
                var output=SafeTarget(f.Key);
                if(upgrades.TryGetValue(f.Key,out string currentHash)){
                    var pending=SafeTarget(f.Key+KnownUpgrade.Pending);
                    using(var from=File.OpenRead(f.Value))using(var to=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        added.Add(pending);
                        from.CopyTo(to);
                    }
                    upgradeArgs.Add(KnownUpgrade.Code(f.Key)+":"+currentHash+":"+Digest(f.Value));
                    continue;
                }
                bool present=File.Exists(output);
                if(present&&Digest(output)==Digest(f.Value))continue;
                if(present&&!receipts.Contains(f.Key))throw new IOException("An existing file changed: "+f.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                var temp=output+"."+System.Guid.NewGuid().ToString("N")+".stage";
                try {
                    File.Copy(f.Value,temp);
                    if(present){
                        var backup=temp+".bak";
                        File.Replace(temp,output,backup);
                        replaced.Add(output,backup);
                    }else{File.Move(temp,output);added.Add(output);}
                } finally{if(File.Exists(temp))File.Delete(temp);}
            }
            if(audioOnly){
                if(plan.Where(p=>verifiedDownloads.Contains(p.id)).Any(p=>!AudioInstalled(p)))
                    throw new IOException("The installed audio did not pass verification.");
                success=true;installing=false;playerReady=false;
                notice=manual.Count==0?"Audio verified. No restart needed. Go back and reopen the mission.":
                    "Ready audio installed. See the remaining package notes.";
                if(manual.Count==0)missing.Clear();
                yield break;
            }
            if(manual.Count!=0&&upgradeArgs.Count==0){
                success=true;installing=false;playerReady=false;
                notice="Ready packages installed. Finish the remaining mods manually, then restart Nuclear Option.";
                yield break;
            }
            installStep=1; notice="Mods installed. Restarting through Steam…"; yield return null; if(manual.Count==0)using(var h=new FileStream(ResumePath,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {ticketWritten=true;using(var w=new StreamWriter(h))w.Write(JsonConvert.SerializeObject(ticket));}
            using(var current=Process.GetCurrentProcess()){
                var helper=Process.Start(new ProcessStartInfo(plugin,current.Id.ToString()+(upgradeArgs.Count==0?"":" "+String.Join(" ",upgradeArgs.ToArray()))){
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(plugin)});
                if(helper==null)throw new IOException("Could not start the Steam restart helper.");
                helper.Dispose();
            }
            success=true;
            notice="Mods installed. Restarting through Steam…";
            Application.Quit();
        } finally {
            foreach(var old in replaced)try {
                if(success)File.Delete(old.Value);
                else File.Replace(old.Value,old.Key,null);
            }catch(Exception e){Logger.LogWarning(e.Message);}
            if(!success){
                foreach(var path in added)try{File.Delete(path);}catch(Exception e){Logger.LogWarning(e.Message);}
                if(ticketWritten)try{File.Delete(ResumePath);}catch(Exception e){Logger.LogWarning(e.Message);}
                installing=false;failedDownload=null;reviewReady=false;verifiedDownloads.Clear();playerReady=false;
            }
            try{if(Directory.Exists(dir))Directory.Delete(dir,true);}catch(Exception e){Logger.LogWarning(e.Message);}
        }
    }
    void SafeInstallUpdate() {
        if(resumeStopped || installing || Time.realtimeSinceStartup<nextResumeCheck) return;
        nextResumeCheck=Time.realtimeSinceStartup+1f;
        if(!File.Exists(ResumePath)){resumeStopped=true;return;}
        if(GameManager.gameState!=GameState.Menu) return;
        var main=UnityEngine.Object.FindFirstObjectByType<MainMenu>();
        if(main==null || Convert.ToInt32(AccessTools.Property(typeof(MainMenu),"State")?.GetValue(null,null))!=2) return;
        if(resumeStarted<0)resumeStarted=Time.realtimeSinceStartup;
        try {
            if(new FileInfo(ResumePath).Length>4096)throw new IOException("Invalid restart ticket.");
            var ticket=JsonConvert.DeserializeObject<Resume>(File.ReadAllText(ResumePath));
            if(ticket==null || DateTime.UtcNow.Ticks>ticket.ExpiresUtc)throw new IOException("The restart ticket expired.");
            MissionGroup group=ticket.Workshop==null?(MissionGroup)MissionGroup.User:MissionGroup.Workshop;
            var key=group.GetMissions().FirstOrDefault(k=>k.Key==ticket.Key &&
                (ticket.Workshop==null ? !k.WorkshopId.HasValue : k.WorkshopId.HasValue&&k.WorkshopId.Value.ToString()==ticket.Workshop));
            if(!key.IsValid()){
                if(Time.realtimeSinceStartup-resumeStarted<45f)return;
                throw new IOException("The saved mission was not found. Open it from the mission picker.");
            }
            File.Delete(ResumePath);resumeStopped=true;
            if(Digest(JsonPath(key))!=ticket.MissionHash || Digest(ReadPath(key))!=ticket.ManifestHash)
                throw new IOException("The mission changed after restart. Select it again to review the changes.");
            if(!Check(key)) return;
            Mission mission;string error;
            if(!key.TryLoad(out mission,out error))throw new IOException(error);
            MissionManager.SetMission(mission,false);
            NetworkManagerNuclearOption.i.StartHost(new HostOptions(SocketType.Offline,GameState.SinglePlayer,mission.MapKey));
        } catch(Exception e){
            resumeStopped=true;
            try{File.Delete(ResumePath);}catch{}
            Logger.LogWarning("Install & Play: "+e.Message);
            Show("Install & Play",null,"Automatic start stopped: "+e.Message);
        }
    }
    static string SafeTarget(string relative) {
        var root=Path.GetFullPath(Paths.PluginPath);
        var file=Path.GetFullPath(Path.Combine(root,relative));
        if(!file.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unexpected package path.");
        for(var p=file;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
            if((File.Exists(p)||Directory.Exists(p)) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Automatic installation does not follow linked folders.");
        return file;
    }
    IEnumerator ReportInstall(IEnumerator job){
        using(job as IDisposable)while(true){
            bool more;object val;
            try{more=job.MoveNext();val=more?job.Current:null;}
            catch(Exception e){notice="Install stopped: "+e.Message;Logger.LogWarning(notice);yield break;}
            if(!more)yield break;
            yield return val;
        }
    }
}
}
