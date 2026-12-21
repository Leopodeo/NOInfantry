using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
namespace MissionModChecker {
internal static class AudioPackage {
    internal const string Receipt=".ammdd-audio.json";
    const int Limit=256, ReceiptLimit=96*1024;
    internal sealed class Record { public string sha256; public Dictionary<string,string> files; }
    internal static string Hash(string path) {
        using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static bool Clip(string s) => Manifest.SafeAudioName(s) &&
        new[]{".mp3",".ogg",".wav"}.Contains(Path.GetExtension(s).ToLowerInvariant());
    internal static bool Installed(Requirement expected,string root,Func<string,string> safePath) {
        try {
            var receipt=safePath(root+"/"+Receipt);
            if(!File.Exists(receipt)||new FileInfo(receipt).Length>ReceiptLimit)return false;
            var record=JsonConvert.DeserializeObject<Record>(File.ReadAllText(receipt),new JsonSerializerSettings{MaxDepth=5});
            if(record==null||!String.Equals(record.sha256,expected.sha256,StringComparison.OrdinalIgnoreCase)||
                record.files==null||record.files.Count<1||record.files.Count>Limit)return false;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total=0;
            foreach(var p in record.files){
                if(!Clip(p.Key)||!names.Add(p.Key)||!Manifest.ValidHash(p.Value))return false;
                var file=safePath(root+"/"+p.Key);
                if(!File.Exists(file))return false;
                var length=new FileInfo(file).Length;
                if(length<=0||length>StandardPackage.MaxBytes||(total+=length)>96L*1024*1024||Hash(file)!=p.Value)return false;
            }
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}catch(JsonException){return false;}
    }
    internal static bool Conflicts(string target,string staged,bool receipt) =>
        File.Exists(target)&&!String.Equals(Hash(target),Hash(staged),StringComparison.Ordinal)&&!receipt;
    internal static Dictionary<string,string> Stage(string path,string dir,string root,Requirement expected) {
        var record=new Record{sha256=Hash(path),files=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase)};
        if(!String.Equals(record.sha256,expected.sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Audio pack SHA-256 did not match.");
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        using(var file=File.OpenRead(path))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
            if(zip.Entries.Count<1||zip.Entries.Count>Limit)throw new InvalidDataException("Invalid audio clip count.");
            long total=0;
            foreach(var e in zip.Entries){
                string name=e.FullName;
                int unix=(e.ExternalAttributes>>16)&0xf000;
                if(!Clip(name)||record.files.ContainsKey(name)||(unix!=0&&unix!=0x8000)||(e.ExternalAttributes&0x400)!=0)
                    throw new InvalidDataException("Audio packs may contain only uniquely named MP3, OGG or WAV files at the ZIP root.");
                if(e.Length<=0||e.Length>StandardPackage.MaxBytes||(total+=e.Length)>96L*1024*1024)
                    throw new InvalidDataException("Unpacked audio pack is too large or contains an empty clip.");
                var staged=Path.Combine(dir,Guid.NewGuid().ToString("N")+".stage");
                using(var input=e.Open())using(var output=File.Create(staged)){
                    byte[] b=new byte[32768]; int n; long copied=0;
                    while((n=input.Read(b,0,b.Length))!=0){if((copied+=n)>e.Length)throw new InvalidDataException("Invalid compressed size.");output.Write(b,0,n);}
                    if(copied!=e.Length)throw new InvalidDataException("Incomplete audio clip.");
                }
                record.files.Add(name,Hash(staged));
                result.Add(root+"/"+name,staged);
            }
        }
        var marker=Path.Combine(dir,Guid.NewGuid().ToString("N")+".stage");
        File.WriteAllText(marker,JsonConvert.SerializeObject(record));
        result.Add(root+"/"+Receipt,marker);
        return result;
    }
}
}
