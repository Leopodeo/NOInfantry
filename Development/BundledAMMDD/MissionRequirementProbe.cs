using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace MissionModChecker {
public static class MissionRequirementProbe {
    public const string EditorId="leo.nuclearoption.editortools";
    static readonly Regex Audio = new Regex(@"""Type""\s*:\s*1313821698(?=\s*[,}])",RegexOptions.CultureInvariant);
    static readonly Regex Overlap = new Regex(@"""Overlap""\s*:\s*true(?=\s*[,}])",RegexOptions.CultureInvariant);
    static readonly Regex Mute = new Regex(@"""MuteInGameMusic""\s*:\s*true(?=\s*[,}])",RegexOptions.CultureInvariant);
    public static bool AddKnownRequirements(List<Requirement> list,string json) {
        if(String.IsNullOrEmpty(json)||json.Length>40*1024*1024||list.Any(x=>String.Equals(x.id,EditorId,StringComparison.OrdinalIgnoreCase))||!Audio.IsMatch(json))return false;
        list.Add(new Requirement{id=EditorId,name="NO Editor Tools",minVersion=Overlap.IsMatch(json)?"0.8.3":Mute.IsMatch(json)?"0.8.2":"0.8.1"});
        return true;
    }
    public static string ReadBoundedMission(string path) {
        if(String.IsNullOrEmpty(path)||!File.Exists(path))return null;
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(file.Length>40L*1024*1024)return null;
            using(var reader=new StreamReader(file))return reader.ReadToEnd();
        }
    }
}
}

