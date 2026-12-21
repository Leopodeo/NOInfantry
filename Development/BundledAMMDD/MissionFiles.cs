using System;
using System.IO;
namespace MissionModChecker {
public static class MissionFiles {
    public static string Sidecar(string json) {
        if(String.IsNullOrWhiteSpace(json)||!String.Equals(Path.GetExtension(json),".json",StringComparison.OrdinalIgnoreCase))
            return null;
        return Path.ChangeExtension(Path.GetFullPath(json),Manifest.Suffix.TrimStart('.'));
    }
    public static string AuthorPath(string mainJson) {
        return !String.IsNullOrWhiteSpace(mainJson)&&File.Exists(mainJson)?Sidecar(mainJson):null;
    }
    public static string ReadPath(string versionJson,string mainJson) {
        var main=AuthorPath(mainJson);
        if(main!=null&&File.Exists(main))return main;
        var version=Sidecar(versionJson);
        return version!=null&&File.Exists(version)?version:null;
    }
}
}
