using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace MissionModChecker {
public sealed class NommPackage {
    public readonly string Id, Name;
    public readonly Version[] Releases;
    internal readonly Dictionary<Version,string> DownloadLinks;
    internal NommPackage(string id,string name,Version[] releases,Dictionary<Version,string> downloadLinks) {
        Id=id;Name=name;Releases=releases;DownloadLinks=downloadLinks;
    }
}
public sealed class NommCatalog {
    public const string ReleasesUrl="https://github.com/Combat787/NOMM/releases/latest";
    public const int MaxCatalogBytes=16*1024*1024;
    static readonly Regex IdRx=new Regex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}\z");
    public static bool ValidId(string id){return id!=null&&IdRx.IsMatch(id);}
    readonly Dictionary<string,NommPackage> packages=new Dictionary<string,NommPackage>(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<NommPackage> Packages {get {return packages.Values;}}
    static string Text(JToken t) {return t!=null && t.Type==JTokenType.String ? (string)t : null;}
    public NommPackage Find(string id) {
        NommPackage p;
        return id!=null&&packages.TryGetValue(id,out p)?p:null;
    }
    public static NommCatalog Parse(TextReader input) {
        var c=new NommCatalog();
        using(var reader=new JsonTextReader(input){MaxDepth=20,DateParseHandling=DateParseHandling.None}) {
            var root=JObject.Load(reader,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
            if(reader.Read()||!(root["manifest"] is JArray))throw new FormatException("Invalid NOMM registry.");
            var rows=(JArray)root["manifest"];
            if(rows.Count>15000)throw new FormatException("NOMM registry is too large.");
            foreach(var t in rows.OfType<JObject>()) {
                string id=Text(t["id"]);
                if(!ValidId(id)||c.packages.ContainsKey(id))continue;
                var artifacts=t["artifacts"] as JArray;
                if(artifacts==null)continue;
                var versions=new List<Version>();
                var links=new Dictionary<Version,string>();
                foreach(var a in artifacts.OfType<JObject>()) {
                    if(!String.Equals(Text(a["category"]),"release",StringComparison.OrdinalIgnoreCase))continue;
                    Version v;
                    if(Version.TryParse(Text(a["version"]),out v)) {
                        versions.Add(v);
                        var link=Text(a["downloadUrl"])??Text(a["downloadURL"]);
                        if(Manifest.ApprovedUrl(link)&&!links.ContainsKey(v))links.Add(v,link);
                    }
                }
                if(versions.Count==0)continue;
                var name=Text(t["displayName"]);
                if(String.IsNullOrWhiteSpace(name)||name.Length>100||name.Any(Char.IsControl))name=id;
                c.packages.Add(id,new NommPackage(id,name,versions.OrderByDescending(v=>v).Distinct().ToArray(),links));
            }
        }
        return c;
    }
    public static NommCatalog ReadLocal() {
        var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"NOMM","manifest.json");
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite)) {
            if(stream.Length>MaxCatalogBytes)throw new FormatException("NOMM registry is too large.");
            using(var sr=new StreamReader(stream,new UTF8Encoding(false,true)))return Parse(sr);
        }
    }
    public NommPackage Find(Requirement mod) { return Find(String.IsNullOrEmpty(mod.nommId)?mod.id:mod.nommId); }
    public Version Candidate(Requirement mod) {
        var found=Find(mod);
        return found==null?null:found.Releases.FirstOrDefault(v=>Manifest.meets(v,mod.minVersion));
    }
    public string SafeDownload(Requirement mod) {
        var p=Find(mod);
        var v=Candidate(mod);
        string url;
        return p!=null&&v!=null&&p.DownloadLinks.TryGetValue(v,out url)?url:null;
    }
    public string MakePack(IList<Requirement> requirements) {
        Manifest.Validate(requirements);
        if(requirements.Count==0)throw new FormatException("There are no requirements to export.");
        var pins=new Dictionary<string,Version>(StringComparer.OrdinalIgnoreCase);
        foreach(var mod in requirements) {
            var p=Find(mod);
            var candidate=Candidate(mod);
            if(p==null||candidate==null)throw new FormatException("No matching NOMM stable release for "+mod.name+".");
            Version previous;
            if(!pins.TryGetValue(p.Id,out previous)||candidate>previous)pins[p.Id]=candidate;
        }
        return JsonConvert.SerializeObject(pins.OrderBy(p=>p.Key,StringComparer.OrdinalIgnoreCase)
            .Select(p=>new{id=p.Key,version=p.Value.ToString()}),Formatting.Indented);
    }
}
}
