using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace MissionModChecker {
public sealed class Requirement {
    public string id;
    public string name;
    public string minVersion;
    public string url;
    public string nommId;
    [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string audioPack;
    [JsonProperty(NullValueHandling=NullValueHandling.Ignore)] public string sha256;
    [JsonIgnore] public bool IsAudio => audioPack!=null || sha256!=null;
}
public static class Manifest {
    public const string Suffix = ".required-mods.json";
    public const int Limit = 16;
    public const int MaxBytes = 32768;
    static readonly Regex Id = new Regex(@"\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}\z");
    const string Slug = "[A-Za-z0-9_.-]+";
    static readonly Regex Github = new Regex(@"\A/"+Slug+"/"+Slug+@"/releases(?:/(?:latest|tag/"+Slug+@"|download/"+Slug+@"/"+Slug+@"\.(?:zip|dll|7z|rar|nobp)))?/?\z", RegexOptions.IgnoreCase);
    static readonly Regex Nexus = new Regex(@"\A/nuclearoption/mods/[0-9]+/?\z");
    static readonly Regex Thunder = new Regex(@"\A/c/nuclear-option/p/"+Slug+"/"+Slug+@"/?\z");
    public static bool ApprovedUrl(string raw) {
        Uri u;
        if (String.IsNullOrEmpty(raw) || raw.Length > 350 || raw.Contains("%") || raw.Contains("\\")
            || raw.Any(Char.IsWhiteSpace) || raw.Any(Char.IsControl)
            || !raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || !Uri.TryCreate(raw, UriKind.Absolute, out u) || u.Scheme != "https"
            || !u.IsDefaultPort || u.UserInfo.Length != 0 || u.Query.Length != 0 || u.Fragment.Length != 0) return false;
        int idx = raw.IndexOf('/', 8);
        if (idx < 0 || !String.Equals(raw.Substring(idx), u.AbsolutePath, StringComparison.Ordinal)
            || u.AbsolutePath.Split('/').Any(s => s == "." || s == "..")) return false;
        return u.Host == "github.com" && Github.IsMatch(u.AbsolutePath)
            || u.Host == "www.nexusmods.com" && Nexus.IsMatch(u.AbsolutePath)
            || u.Host == "thunderstore.io" && Thunder.IsMatch(u.AbsolutePath);
    }
    internal static bool ValidHash(string s) => s!=null && Regex.IsMatch(s,@"\A[a-fA-F0-9]{64}\z");
    internal static bool SafeAudioName(string s) => !String.IsNullOrWhiteSpace(s) && s.Length<=150 && s.Trim()==s &&
        !s.EndsWith(".",StringComparison.Ordinal) && !s.Any(Char.IsControl) &&
        !Regex.IsMatch(s,@"[\\/:*?""<>|]") &&
        !Regex.IsMatch(s.Split('.')[0].TrimEnd(),@"\A(CON|PRN|AUX|NUL|COM[0-9¹²³]|LPT[0-9¹²³])\z",RegexOptions.IgnoreCase);
    static Version Normalize(Version v) { return new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision)); }
    public static bool meets(Version have, string need) {
        return have != null && (String.IsNullOrEmpty(need) || Normalize(have).CompareTo(Normalize(Version.Parse(need))) >= 0);
    }
    public static void Validate(IList<Requirement> list) {
        if (list == null || list.Count > Limit) throw new FormatException("Use at most "+Limit+" required mods.");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var packs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in list) {
            if (m == null || m.id == null || !Id.IsMatch(m.id) || !ids.Add(m.id))
                throw new FormatException("Each mod needs a unique BepInEx plugin ID.");
            if (String.IsNullOrWhiteSpace(m.name) || m.name.Length > 80 || m.name.Any(Char.IsControl) || m.name.Contains("|"))
                throw new FormatException("Use a display name of 1–80 characters, without vertical bars.");
            if(m.IsAudio){
                if(!SafeAudioName(m.audioPack)||!packs.Add(m.audioPack)||!ValidHash(m.sha256)||
                    !String.IsNullOrEmpty(m.minVersion)||!String.IsNullOrEmpty(m.nommId)||
                    !ApprovedUrl(m.url)||new Uri(m.url).Host!="github.com"||
                    !Regex.IsMatch(new Uri(m.url).AbsolutePath,@"/releases/download/[^/]+/[^/]+\.zip\z",RegexOptions.IgnoreCase))
                    throw new FormatException("Audio packs need a unique pack folder, a direct GitHub ZIP and its SHA-256.");
            }
            if (!String.IsNullOrEmpty(m.nommId) && !NommCatalog.ValidId(m.nommId))
                throw new FormatException("NOMM package ID contains unsupported characters.");
            Version v;
            if (!String.IsNullOrEmpty(m.minVersion) && (m.minVersion.Length > 32 || !Version.TryParse(m.minVersion,out v)))
                throw new FormatException("Minimum version must look like 1.2.3, or be blank.");
            if (!String.IsNullOrEmpty(m.url) && !ApprovedUrl(m.url))
                throw new FormatException("Use a GitHub release page/archive, a Nuclear Option Nexus or Thunderstore page, or leave the URL blank.");
        }
    }
    public static List<Requirement> Parse(string json) {
        if (json == null || Encoding.UTF8.GetByteCount(json) > MaxBytes) throw new FormatException("Requirements file is too large.");
        using (var sr = new StringReader(json))
        using (var reader = new JsonTextReader(sr) { MaxDepth = 8, DateParseHandling = DateParseHandling.None }) {
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read() || root["format"]?.Type != JTokenType.Integer || root["format"].ToString() != "1" || !(root["required"] is JArray))
                throw new FormatException("Unsupported requirements format.");
            var arr = (JArray)root["required"];
            if (arr.Count > Limit) throw new FormatException("Too many required mods.");
            var list = new List<Requirement>();
            foreach (var token in arr) {
                var obj = token as JObject;
                if (obj == null) throw new FormatException("Invalid dependency entry.");
                foreach (var p in obj.Properties()) if (p.Value.Type != JTokenType.String && p.Value.Type != JTokenType.Null) throw new FormatException("Dependency values must be text.");
                list.Add(new Requirement { id=(string)obj["id"], name=(string)obj["name"], minVersion=(string)obj["minVersion"], url=(string)obj["url"], nommId=(string)obj["nommId"], audioPack=(string)obj["audioPack"], sha256=(string)obj["sha256"] });
            }
            Validate(list);
            return list;
        }
    }
    public static List<Requirement> Read(string path) {
        using (var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            if (stream.Length > MaxBytes) throw new FormatException("Requirements file is too large.");
            var b = new byte[MaxBytes+1]; int n = 0, c;
            while (n < b.Length && (c = stream.Read(b,n,b.Length-n)) > 0) n+=c;
            if(n > MaxBytes) throw new FormatException("Requirements file is too large.");
            string s = new UTF8Encoding(false,true).GetString(b,0,n);
            return Parse(s.TrimStart('\uFEFF'));
        }
    }
    public static string Write(IList<Requirement> list) {
        Validate(list);
        var s = JsonConvert.SerializeObject(new { format=1, required=list }, Formatting.Indented);
        if (Encoding.UTF8.GetByteCount(s) > MaxBytes) throw new FormatException("Requirements file is too large.");
        return s;
    }
}
}
