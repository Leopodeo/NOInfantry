using System.Linq;
using System;
using System.IO;
using System.IO.Compression;
using MissionModChecker;
using Newtonsoft.Json.Linq;
public static class PackageTests {
    public static string VerifyMissionAudio(string test) {
        var req=Manifest.Read(Path.Combine(test,"Five Minutes to Midnight.required-mods.TEMPLATE.json")).Find(m=>m.IsAudio);
        var root="NOEditorTools/Packs/"+req.audioPack;
        var archive=Path.Combine(test,"Five-Minutes-to-Midnight-Audio-v1.zip");
        var mock=Path.Combine(test,"Mock-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(mock);
        Func<string,string> path=p=>Path.Combine(mock,p);
        try {
            if(AudioPackage.Installed(req,root,path))throw new Exception("Clean install falsely identified");
            var files=AudioPackage.Stage(archive,mock,root,req);
            foreach(var pair in files){
                Directory.CreateDirectory(Path.GetDirectoryName(path(pair.Key)));
                File.Move(pair.Value,path(pair.Key));
            }
            if(!AudioPackage.Installed(req,root,path))throw new Exception("Installed pack not identified");
            using(var src=File.OpenRead(archive))using(var zip=new ZipArchive(src,ZipArchiveMode.Read))foreach(var e in zip.Entries){
                if(!File.Exists(path(root+"/"+e.Name))||new FileInfo(path(root+"/"+e.Name)).Length!=e.Length)
                    throw new Exception("Missing or incomplete Workshop clip: "+e.Name);
            }
            return (files.Count-1)+" Workshop clips staged and verified in a clean fixture.";
        }finally{Directory.Delete(mock,true);}
    }
    public static string Run(string release){
        int count=0;
        Action<bool> check=b=>{if(!b)throw new Exception("Package check "+(count+1));count++;};
        var pluginRoot=Path.Combine(Path.GetTempPath(),"no-test-plugins");
        var standard=Path.Combine(pluginRoot,"MissionModChecker");
        var bundled=Path.Combine(pluginRoot,"NOInfantry","MissionModChecker");
        check(KnownUpgrade.RestartHelper(Path.Combine(standard,"MissionModChecker.dll"),pluginRoot)==Path.Combine(standard,"RestartNuclearOption.exe"));
        check(KnownUpgrade.RestartHelper(Path.Combine(bundled,"MissionModChecker.dll"),pluginRoot)==Path.Combine(bundled,"RestartNuclearOption.exe"));
        check(KnownUpgrade.RestartHelper(Path.Combine(pluginRoot+"-elsewhere","MissionModChecker.dll"),pluginRoot)==null);
        check(KnownUpgrade.RestartHelper(null,pluginRoot)==null);
        check(KnownUpgrade.RestartHelper(Path.Combine(pluginRoot,"..","Escape","MissionModChecker.dll"),pluginRoot)==null);
        check(KnownUpgrade.Source("leo.nuclearoption.editortools",KnownUpgrade.EditorOld,"0.8.5")==KnownUpgrade.EditorZip);
        check(KnownUpgrade.Source("leo.nuclearoption.editortools",KnownUpgrade.EditorOld,"0.8.6")==KnownUpgrade.EditorOld);
        check(KnownUpgrade.Source("unrelated",KnownUpgrade.EditorOld,"0.8.5")==KnownUpgrade.EditorOld);
        check(KnownUpgrade.Path("leo.no.infantry",KnownUpgrade.InfantryZip)=="NOInfantry/NOInfantry.dll");
        check(KnownUpgrade.Path("leo.no.infantry",KnownUpgrade.EditorZip)==null);
        check(KnownUpgrade.Newer(new Version(0,7,49,5),new Version(0,7,49,3)));
        check(!KnownUpgrade.Newer(new Version(0,7,49,3),new Version(0,7,49,5)));
        check(KnownUpgrade.Dll("editor")=="NOEditorTools/NOEditorTools.dll"&&KnownUpgrade.Dll("../editor")==null);
        Action<Action> bad=f=>{bool failed=false;try{f();}catch(InvalidDataException){failed=true;}check(failed);};
        var a="https://github.com/BepInEx/BepInEx.ConfigurationManager/releases";
        var tag=a+"/tag/v18.4.1";
        var dl=a+"/download/v18.4.1/";
        var mono=dl+"BepInEx.ConfigurationManager_BepInEx5_v18.4.1.zip";
        var il=dl+"BepInEx.ConfigurationManager_IL2CPP_v18.4.1.zip";
        string digest;
        check(StandardPackage.Kind(tag)=="tag");
        check(StandardPackage.Kind(a)=="latest");
        check(StandardPackage.Kind(a+"/latest")=="latest");
        check(StandardPackage.Kind(dl+"Example.DLL")=="dll");
        check(StandardPackage.Kind(dl+"Example.exe")==null);
        check(StandardPackage.Kind("https://www.nexusmods.com/nuclearoption/mods/11")==null);
        check(StandardPackage.Api(tag)=="https://api.github.com/repos/BepInEx/BepInEx.ConfigurationManager/releases/tags/v18.4.1");
        var good=new JObject {["browser_download_url"]=mono,["digest"]="sha256:"+new string('a',64)};
        var wrong=new JObject {["browser_download_url"]=il};
        check(StandardPackage.ReleaseAsset(tag,new JObject{["assets"]=new JArray(good,wrong)}.ToString(),out digest)==mono&&digest==new string('a',64));
        bad(()=>StandardPackage.ReleaseAsset(tag,new JObject{["assets"]=new JArray(new JObject{["browser_download_url"]="https://github.com/other/repo/releases/download/v18.4.1/file.zip"})}.ToString(),out digest));
        bad(()=>StandardPackage.ReleaseAsset(tag,new JObject{["assets"]=new JArray(new JObject{["browser_download_url"]=dl+"one.zip"},new JObject{["browser_download_url"]=dl+"two.zip"})}.ToString(),out digest));
        var dir=Path.Combine(Path.GetTempPath(),"ammdd-fixture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try{
            Version ver;
            var inf=new Requirement{id="leo.no.infantry",minVersion="0.7.49.3"};
            var et=new Requirement{id="leo.nuclearoption.editortools",minVersion="0.8.3"};
            var infPath=Path.Combine(release,"NOInfantry-v0.7.49.5.zip");
            var editorPath=Path.Combine(release,"NOEditorTools-v0.8.4.zip");
            if(File.Exists(infPath)){
                var result=StandardPackage.Stage(infPath,dl+"fixture.zip",dir,inf,out ver);
                check(ver.ToString()=="0.7.49.5"&&result.ContainsKey("NOInfantry/NOInfantry.dll")&&result.Count>3);
                var dll=result["NOInfantry/NOInfantry.dll"];
                check(StandardPackage.Stage(dll,dl+"fixture.dll",dir,inf,out ver).ContainsKey("leo.no.infantry/fixture.dll"));
                bad(()=>StandardPackage.Stage(dll,dl+"fixture.dll",dir,et,out ver));
                bad(()=>StandardPackage.Stage(dll,dl+"fixture.dll",dir,new Requirement{id=inf.id,minVersion="9.0.0"},out ver));
            }
            if(File.Exists(editorPath)){
                var result=StandardPackage.Stage(editorPath,dl+"fixture.zip",dir,et,out ver);
                check(ver.ToString()=="0.8.4"&&result.ContainsKey("NOEditorTools/NOEditorTools.dll"));
            }
            var cmPath=Path.Combine(Path.GetDirectoryName(release),"AMMDD-0.6.7","Fixtures","ConfigurationManager-18.4.1.zip");
            var cm=new Requirement{id="com.bepis.bepinex.configurationmanager",minVersion="18.4.1"};
            var cmStaged=StandardPackage.Stage(cmPath,mono,dir,cm,out ver);
            check(ver>=new Version("18.4.1")&&cmStaged.Keys.Any(k=>k.EndsWith("/ConfigurationManager.dll")));
            check(!cmStaged.Keys.Any(k=>k.EndsWith(".xml",StringComparison.OrdinalIgnoreCase)||k.EndsWith(".cs",StringComparison.OrdinalIgnoreCase))&&cmStaged.ContainsKey("ConfigurationManager/LICENSE"));
            var strayXml=Path.Combine(dir,"stray.xml.zip");
            File.Copy(cmPath,strayXml);
            using(var stream=File.Open(strayXml,FileMode.Open))using(var z=new ZipArchive(stream,ZipArchiveMode.Update))
                using(var w=new StreamWriter(z.CreateEntry("BepInEx/plugins/ConfigurationManager/Standalone.xml").Open()))w.Write("<test/>");
            bad(()=>StandardPackage.Stage(strayXml,mono,dir,cm,out ver));
            var audio=Path.Combine(dir,"audio.zip");
            Action<string[]> zipAudio=entries=>{
                using(var f=File.Create(audio))using(var z=new ZipArchive(f,ZipArchiveMode.Create))
                    foreach(var name in entries)using(var w=new StreamWriter(z.CreateEntry(name).Open()))w.Write("audio fixture");
            };
            var pack=new Requirement{id="test.audio",name="Mission audio",audioPack="Test Pack-123",url=dl+"audio.zip"};
            var packRoot="mods/EditorTools/Packs/"+pack.audioPack;
            Func<string,string> pathFor=p=>Path.Combine(dir,p);
            zipAudio(new[]{"Radio one.mp3","Score.ogg"});
            pack.sha256=AudioPackage.Hash(audio);
            var roundtrip=Manifest.Parse(Manifest.Write(new[]{pack}))[0];
            check(roundtrip.IsAudio&&roundtrip.audioPack==pack.audioPack&&roundtrip.sha256==pack.sha256);
            check(!AudioPackage.Installed(pack,packRoot,pathFor));
            var map=AudioPackage.Stage(audio,dir,packRoot,pack);
            check(map.Count==3&&map.ContainsKey(packRoot+"/Score.ogg"));
            foreach(var item in map){
                var dst=pathFor(item.Key);Directory.CreateDirectory(Path.GetDirectoryName(dst));File.Copy(item.Value,dst);
            }
            check(AudioPackage.Installed(pack,packRoot,pathFor));
            var receipt=packRoot+"/"+AudioPackage.Receipt;
            File.WriteAllText(pathFor(receipt),"{\"sha256\":\"old\"}");
            check(!AudioPackage.Installed(pack,packRoot,pathFor));
            check(!AudioPackage.Conflicts(pathFor(receipt),map[receipt],true));
            check(AudioPackage.Conflicts(pathFor(receipt),map[receipt],false));
            check(!AudioPackage.Conflicts(pathFor(packRoot+"/Score.ogg"),map[packRoot+"/Score.ogg"],false));
            File.Copy(map[receipt],pathFor(receipt),true);
            check(AudioPackage.Installed(pack,packRoot,pathFor));
            File.WriteAllText(pathFor(packRoot+"/Radio one.mp3"),"edited");
            check(!AudioPackage.Installed(pack,packRoot,pathFor));
            foreach(var entries in new[]{new[]{"../outside.mp3"},new[]{"bad.dll"},new[]{"nested/Track.wav"},new[]{"Track.wav","track.wav"},new[]{"CON.wav"}}){
                zipAudio(entries);
                pack.sha256=AudioPackage.Hash(audio);
                bad(()=>AudioPackage.Stage(audio,dir,packRoot,pack));
            }
            zipAudio(new[]{"Track.wav"});
            pack.sha256=new string('0',64);
            bad(()=>AudioPackage.Stage(audio,dir,packRoot,pack));
            var invalid=Path.Combine(dir,"unsafe.zip");
            using(var f=File.Create(invalid))using(var z=new ZipArchive(f,ZipArchiveMode.Create)){
                using(var w=new StreamWriter(z.CreateEntry("../outside.dll").Open()))w.Write("not a DLL");
            }
            bad(()=>StandardPackage.Stage(invalid,dl+"fixture.zip",dir,inf,out ver));
        } finally {Directory.Delete(dir,true);}
        return count+" package checks passed.";
    }
}


