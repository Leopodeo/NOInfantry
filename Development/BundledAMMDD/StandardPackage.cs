using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using Mono.Cecil;
using Newtonsoft.Json.Linq;

namespace MissionModChecker {
internal static class StandardPackage {
    internal const long MaxBytes=64L*1024*1024;
    internal static string Kind(string url) {
        if(!Manifest.ApprovedUrl(url))return null;
        var u=new Uri(url);
        if(u.Host!="github.com")return null;
        var p=u.AbsolutePath.Trim('/').Split('/');
        if(p.Length==6&&p[3]=="download"){
            if(p[5].EndsWith(".zip",StringComparison.OrdinalIgnoreCase))return "zip";
            if(p[5].EndsWith(".dll",StringComparison.OrdinalIgnoreCase))return "dll";
        }
        if(p.Length==3||(p.Length==4&&p[3]=="latest"))return "latest";
        if(p.Length==5&&p[3]=="tag")return "tag";
        return null;
    }
    internal static string Api(string url) {
        var p=new Uri(url).AbsolutePath.Trim('/').Split('/');
        return "https://api.github.com/repos/"+p[0]+"/"+p[1]+"/releases/"+
            (Kind(url)=="tag"?"tags/"+Uri.EscapeDataString(p[4]):"latest");
    }
    internal static string ReleaseAsset(string url,string json,out string digest) {
        digest=null;
        var root=JObject.Parse(json);
        var source=new Uri(url).AbsolutePath.Trim('/').Split('/');
        var assets=(root["assets"] as JArray??new JArray()).OfType<JObject>().Where(a=>{
            var link=(string)a["browser_download_url"];
            var kind=Kind(link);
            if(kind!="zip"&&kind!="dll")return false;
            var parts=new Uri(link).AbsolutePath.Trim('/').Split('/');
            if(!parts[0].Equals(source[0],StringComparison.OrdinalIgnoreCase)||!parts[1].Equals(source[1],StringComparison.OrdinalIgnoreCase)||
                (Kind(url)=="tag"&&!parts[4].Equals(source[4],StringComparison.Ordinal)))return false;
            var name=parts[5].ToLowerInvariant();
            return !name.Contains("il2cpp")&&!name.Contains("bepinex6")&&!name.Contains("source")&&!name.Contains("symbols");
        }).Take(40).ToList();
        var mono=assets.Where(a=>new Uri((string)a["browser_download_url"]).Segments.Last().ToLowerInvariant().Contains("bepinex5")).ToList();
        if(mono.Count==1)assets=mono;
        if(assets.Count!=1)throw new InvalidDataException("This release has no single compatible download. Use a direct ZIP or DLL link.");
        var sha=(string)assets[0]["digest"];
        if(sha!=null&&Regex.IsMatch(sha,@"\Asha256:[A-Fa-f0-9]{64}\z"))digest=sha.Substring(7).ToLowerInvariant();
        return (string)assets[0]["browser_download_url"];
    }
    static bool SafePart(string s) => s.Length>0&&s.Length<=100&&s!="."&&s!=".."&&s[0]!=' '&&
        s[s.Length-1]!=' '&&s[s.Length-1]!='.'&&s.IndexOfAny(Path.GetInvalidFileNameChars())<0&&
        !Regex.IsMatch(s,@"[\\/:*?""<>|\x00-\x1f]")&&
        !Regex.IsMatch(s.Split('.')[0],@"\A(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])\z",RegexOptions.IgnoreCase);
    static string Rel(string s) {
        if(s.Length>220||s.Split('/').Any(x=>!SafePart(x)))throw new InvalidDataException("Unsafe archive path.");
        return s;
    }
    static void CheckAssembly(string path,Requirement expected,ref Version found) {
        using(var asm=AssemblyDefinition.ReadAssembly(path)){
            foreach(var attr in asm.MainModule.Types.SelectMany(t=>t.CustomAttributes).Where(a=>a.AttributeType.FullName=="BepInEx.BepInPlugin")){
                var args=attr.ConstructorArguments;
                if(args.Count!=3||!String.Equals(args[0].Value as string,expected.id,StringComparison.OrdinalIgnoreCase)||found!=null)
                    throw new InvalidDataException("The package contains an unexpected or duplicate BepInEx plugin.");
                Version v;
                if(!Version.TryParse(args[2].Value as string,out v)||!Manifest.meets(v,expected.minVersion))
                    throw new InvalidDataException("The package does not meet the minimum version.");
                found=v;
            }
        }
    }
    internal static Dictionary<string,string> Stage(string path,string url,string dir,Requirement expected,out Version found) {
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        found=null;
        if(Kind(url)=="dll"){
            CheckAssembly(path,expected,ref found);
            result.Add(Rel(expected.id+"/"+new Uri(url).Segments.Last()),path);
        } else {
            using(var file=File.OpenRead(path))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
                if(zip.Entries.Count>2500)throw new InvalidDataException("Too many archive entries.");
                string prefix="BepInEx/plugins/";
                var entries=zip.Entries.Where(e=>!e.FullName.EndsWith("/",StringComparison.Ordinal)).ToList();
                bool layout=entries.Any(e=>e.FullName.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
                long total=0;
                foreach(var e in entries){
                    var name=Rel(e.FullName);
                    int unix=(e.ExternalAttributes>>16)&0xf000;
                    if((unix!=0&&unix!=0x8000)||(e.ExternalAttributes&0x400)!=0)throw new InvalidDataException("Archive links are not supported.");
                    if(layout&&!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))continue;
                    var dest=layout?name.Substring(prefix.Length):expected.id+"/"+name;
                    var ext=Path.GetExtension(dest).ToLowerInvariant();
                    if(ext==".md"||ext==".txt"||ext==".pdb")continue;
                    // XML API documentation next to its DLL is not runtime content.
                    if(ext==".xml"&&entries.Any(s=>String.Equals(s.FullName,
                        Path.ChangeExtension(e.FullName,".dll"),StringComparison.OrdinalIgnoreCase)))continue;
                    // Some plugins ship an inert attributes example next to the library.
                    const string exampleSuffix="Attributes.cs";
                    if(name.EndsWith(exampleSuffix,StringComparison.OrdinalIgnoreCase)&&
                        entries.Any(s=>String.Equals(s.FullName,name.Substring(0,name.Length-exampleSuffix.Length)+".dll",StringComparison.OrdinalIgnoreCase)))continue;
                    bool license=String.Equals(Path.GetFileName(dest),"LICENSE",StringComparison.OrdinalIgnoreCase);
                    if(!license&&!new[]{".dll",".nobp",".bundle",".assetbundle",".ogg",".wav",".mp3",".png",".jpg",".jpeg",".dds",".json"}.Contains(ext))
                        throw new InvalidDataException("Unsupported package file: "+dest);
                    if(e.Length<0||e.Length>MaxBytes||(total+=e.Length)>96L*1024*1024)throw new InvalidDataException("Unpacked package is too large.");
                    var staged=Path.Combine(dir,Guid.NewGuid().ToString("N")+".stage");
                    using(var input=e.Open())using(var output=File.Create(staged)){
                        byte[] b=new byte[32768]; int n; long copied=0;
                        while((n=input.Read(b,0,b.Length))!=0){if((copied+=n)>e.Length)throw new InvalidDataException("Invalid compressed size.");output.Write(b,0,n);}
                        if(copied!=e.Length)throw new InvalidDataException("Incomplete archive entry.");
                    }
                    if(ext==".dll")CheckAssembly(staged,expected,ref found);
                    result.Add(Rel(dest),staged);
                }
            }
        }
        if(found==null)throw new InvalidDataException("No matching BepInEx plugin was found.");
        return result;
    }
}
}



