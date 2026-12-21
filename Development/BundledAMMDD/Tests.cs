using System;
using System.Collections.Generic;
using MissionModChecker;
public static class ManifestTests {
    public static string Run() {
        int n=0;
        Action<bool> check=b=>{if(!b)throw new Exception("Test failed: "+(n+1));n++;};
        Action<Action> bad=f=>{bool failed=false;try{ f(); } catch {failed=true;} check(failed);};
        var a=new Requirement{id="test.camera",name="Camera Controls",minVersion="1.2.0",url="https://github.com/TestOwner/Camera/releases/download/v1.2/camera.zip"};
        var json=Manifest.Write(new[]{a});
        check(Manifest.Parse(json)[0].url==a.url);
        check(Manifest.Parse(Manifest.Write(new Requirement[0])).Count==0);
        check(Manifest.meets(new Version(1,2),"1.2.0"));
        check(!Manifest.meets(new Version(1,1,45),"1.2.0"));
        check(!Manifest.meets(null,""));
        check(Manifest.meets(new Version(2,0),""));
        check(Manifest.ApprovedUrl(a.url));
        check(Manifest.ApprovedUrl("https://www.nexusmods.com/nuclearoption/mods/11"));
        check(Manifest.ApprovedUrl("https://thunderstore.io/c/nuclear-option/p/example/test/"));
        check(Manifest.ApprovedUrl("https://github.com/TestOwner/Camera/releases/latest"));
        foreach(var url in new[]{
            "file:///C:/test.zip","http://github.com/x/y/releases","https://github.com.evil.example/a/b/releases",
            "https://github.com@other.example/a/b/releases","https://github.com/a/b/releases/download/v1/evil.exe",
            "https://github.com/a/b/releases/download/v1/evil.ps1","https://github.com/a/b/releases?go=https://other.example",
            "https://github.com/a/b/%2e%2e/releases","https://github.com/a/../b/releases",
            "https://github.com/a/b/releases#bad","https://github.com:8080/a/b/releases",
            "https://www.nexusmods.com/other/mods/11","https://github.com/a/b/releases/download/v1/my%20file.zip"})
            check(!Manifest.ApprovedUrl(url));
        bad(()=>Manifest.Parse("{\"format\":1,\"format\":1,\"required\":[]}"));
        bad(()=>Manifest.Parse("{\"format\":2,\"required\":[]}"));
        bad(()=>Manifest.Parse("{\"format\":1,\"required\":[]}{}"));
        bad(()=>Manifest.Parse("{\"format\":1,\"required\":[null]}"));
        bad(()=>Manifest.Parse(new string(' ',Manifest.MaxBytes+1)));
        bad(()=>Manifest.Write(new[]{a,a}));
        bad(()=>Manifest.Write(new[]{new Requirement{id="bad key",name="Name"}}));
        bad(()=>Manifest.Write(new[]{new Requirement{id="test.version",name="Name",minVersion="latest"}}));
        var sample="{\"manifest\":[{\"id\":\"camera.pkg\",\"displayName\":\"Camera\",\"artifacts\":[{\"category\":\"release\",\"version\":\"1.2.0\"},{\"category\":\"release\",\"version\":\"1.10.0\",\"downloadUrl\":\"https://github.com/TestOwner/Camera/releases/download/v1.10/camera.zip\"},{\"category\":\"preRelease\",\"version\":\"99.0.0\"}]},{\"id\":\"other.pkg\",\"artifacts\":[{\"category\":\"release\",\"version\":\"3.0\",\"downloadUrl\":\"https://bad.example/archive.zip\"}]}]}";
        var catalog=NommCatalog.Parse(new System.IO.StringReader(sample));
        check(catalog.Find("CAMERA.PKG").Name=="Camera");
        check(catalog.Find("camer")==null);
        check(catalog.Candidate(a)==null);
        a.nommId="camera.pkg";
        check(catalog.Candidate(a).ToString()=="1.10.0");
        check(catalog.SafeDownload(a).Contains("/v1.10/"));
        check(catalog.SafeDownload(new Requirement{id="other.pkg", name="Other"})==null);
        check(Manifest.Parse(Manifest.Write(new[]{a}))[0].nommId=="camera.pkg");
        var pack=Newtonsoft.Json.Linq.JArray.Parse(catalog.MakePack(new[]{a}));
        check((string)pack[0]["id"]=="camera.pkg"&&(string)pack[0]["version"]=="1.10.0");
        check(pack[0]["url"]==null&&pack[0]["name"]==null);
        var alias=new Requirement{id="test.alias",name="Same package",nommId="CAMERA.PKG",minVersion="1.0"};
        check(Newtonsoft.Json.Linq.JArray.Parse(catalog.MakePack(new[]{a,alias})).Count==1);
        a.minVersion="2.0";
        bad(()=>catalog.MakePack(new[]{a}));
        bad(()=>catalog.MakePack(new Requirement[0]));
        a.nommId="../abc";
        bad(()=>Manifest.Write(new[]{a}));
        bad(()=>NommCatalog.Parse(new System.IO.StringReader("{\"manifest\":{}}")));
        var localPath=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"NOMM","manifest.json");
        if(System.IO.File.Exists(localPath)) {
            var local=NommCatalog.ReadLocal();
            check(System.Linq.Enumerable.Any(local.Packages));
            // Exercise the same export format against a real cached package when present.
            if(local.Find("com.nikkorap.blueprinter")!=null) {
                var livePack=Newtonsoft.Json.Linq.JArray.Parse(local.MakePack(new[]{new Requirement{id="com.nikkorap.blueprinter",name="Blueprinter"}}));
                check((string)livePack[0]["id"]=="com.nikkorap.blueprinter");
            }
        }
        var tmp=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"mmc-tests-"+Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(tmp);
        try {
            var auto=System.IO.Path.Combine(tmp,"mission.json");
            var main=System.IO.Path.Combine(tmp,"Five Minutes to Midnight.json");
            System.IO.File.WriteAllText(auto,"{}");
            var legacy=MissionFiles.Sidecar(auto);
            System.IO.File.WriteAllText(legacy,"{}");
            check(MissionFiles.AuthorPath(main)==null);
            check(MissionFiles.ReadPath(auto,main)==legacy);
            System.IO.File.WriteAllText(main,"{}");
            var canonical=MissionFiles.AuthorPath(main);
            check(canonical.EndsWith("Five Minutes to Midnight.required-mods.json"));
            check(MissionFiles.ReadPath(auto,main)==legacy);
            System.IO.File.WriteAllText(canonical,"{}");
            check(MissionFiles.ReadPath(auto,main)==canonical);
            check(MissionFiles.ReadPath(main,main)==canonical);
            check(MissionFiles.Sidecar("not-a-mission.exe")==null);
        } finally {System.IO.Directory.Delete(tmp,true);}
        var deps=new List<Requirement>();
        check(!MissionRequirementProbe.AddKnownRequirements(deps,"{\"Type\":13138216980}"));
        check(!MissionRequirementProbe.AddKnownRequirements(deps,"{\"OtherType\":1313821698}"));
        check(MissionRequirementProbe.AddKnownRequirements(deps,"{\"Type\": 1313821698,\"Overlap\":true}"));
        check(deps.Count==1 && deps[0].id=="leo.nuclearoption.editortools" && deps[0].minVersion=="0.8.3");
        check(!MissionRequirementProbe.AddKnownRequirements(deps,"{\"Type\":1313821698}"));
        deps.Clear();
        check(MissionRequirementProbe.AddKnownRequirements(deps,"{\"Type\":1313821698,\"MuteInGameMusic\":true}") && deps[0].minVersion=="0.8.2");
        deps.Clear();
        check(MissionRequirementProbe.AddKnownRequirements(deps,"{\"Type\":1313821698}") && deps[0].minVersion=="0.8.1");
        var draft=new EditorDraft();
        var priorManifest=Manifest.Parse(json);
        draft.Load(priorManifest);
        check(!draft.Dirty && draft.Rows.Count==1);
        check(Manifest.Write(draft.ForSave())==Manifest.Write(priorManifest));
        check(draft.Add(new Requirement{id="TEST.CAMERA",name="Duplicate"})==null);
        var row=draft.Add(new Requirement());
        check(draft.Dirty&&draft.Error(row)!=null);
        row.id="  gui.other  ";row.name=" Other ";
        check(draft.Error(row)==null);
        var save=draft.ForSave();
        check(save[1].id=="gui.other"&&save[1].name=="Other");
        row.id="TEST.CAMERA";
        check(draft.Error(row)!=null);
        bad(()=>draft.ForSave());
        draft.Rows.Remove(row);
        check(!draft.Dirty);
        draft.Rows[0].name="Edited";
        check(draft.Dirty&&priorManifest[0].name=="Camera Controls");
        draft.Load(draft.ForSave());
        check(!draft.Dirty&&draft.Rows[0].name=="Edited");
        return n+" manifest, NOMM, mission path, and editor draft checks passed.";
    }
}
