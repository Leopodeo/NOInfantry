using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MissionModChecker;
static class RestartNuclearOption {
    static string Hash(string path) {
        using(var sha=SHA256.Create())using(var stream=File.OpenRead(path))
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static bool Plain(string path) {
        for(string p=path;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p))
            if((File.Exists(p)||Directory.Exists(p))&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    static int Main(string[] args) {
        string root=null;
        var done=new List<KeyValuePair<string,string>>();
        try {
            int id;
            if(args.Length<1 || args.Length>3 || !Int32.TryParse(args[0],out id)) return 1;
            var targets=new Dictionary<string,string[]>(StringComparer.OrdinalIgnoreCase);
            using(var game=Process.GetProcessById(id)){
                if(!String.Equals(game.ProcessName,"NuclearOption",StringComparison.OrdinalIgnoreCase))return 2;
                if(args.Length>1){
                    root=Path.GetDirectoryName(game.MainModule.FileName);
                    string plugins=Path.Combine(root,"BepInEx","plugins");
                    for(int i=1;i<args.Length;i++){
                        string[] row=args[i].Split(':');
                        if(row.Length!=3||!Regex.IsMatch(row[1],"^[a-f0-9]{64}$")||!Regex.IsMatch(row[2],"^[a-f0-9]{64}$"))return 5;
                        string relative=KnownUpgrade.Dll(row[0]);
                        if(relative==null)return 5;
                        targets.Add(Path.Combine(plugins,relative.Replace('/',Path.DirectorySeparatorChar)),row);
                    }
                }
                if(!game.WaitForExit(60000))return 3;
            }
            foreach(var pair in targets){
                string target=pair.Key,next=target+KnownUpgrade.Pending;
                if(!Plain(target)||!Plain(next)||Hash(target)!=pair.Value[1]||Hash(next)!=pair.Value[2])
                    throw new IOException("Staged or installed file changed: "+Path.GetFileName(target));
            }
            foreach(var pair in targets){
                string backup=pair.Key+".ammdd-"+Guid.NewGuid().ToString("N")+".bak";
                File.Replace(pair.Key+KnownUpgrade.Pending,pair.Key,backup);
                done.Add(new KeyValuePair<string,string>(pair.Key,backup));
            }
            Thread.Sleep(2500);
            Process.Start(new ProcessStartInfo("steam://run/2168680"){UseShellExecute=true});
            return 0;
        }catch(Exception e){
            foreach(var pair in done)try{File.Replace(pair.Value,pair.Key,null);}catch{}
            if(root!=null)try{File.AppendAllText(Path.Combine(root,"BepInEx","AMMDD-upgrade-error.log"),DateTime.UtcNow.ToString("o")+" "+e.Message+Environment.NewLine);}catch{}
            return 4;
        }
    }
}