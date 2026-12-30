using System;
using System.IO;
using System.Security.Cryptography;

namespace NOInfantry.Squads
{
    // Refresh only byte-identical briefings shipped with the previous release.
    // Edited missions, metadata and user-created folders are left in place.
    internal static class VcsTraining
    {
        static string Original(string key)=>key switch
        {
            "VCS Field School"=>"9362188B69742853655864CB04BCE42D2F47B2F312E6C425438CB6CFA197CD34",
            "VCS Gun Line"=>"88933450CFC951A4194AA6BC58A1646D987B4EB7D85EE20C4AC96F155EBBC099",
            "VCS Inbound"=>"0AB8CBD656FCAF168ACE6545576F3A6FC59CEAA887B227C33EC684BE025E2CF9",
            "VCS Motor Pool"=>"5DC4BA72840400CCFBF409335A431FEA46FEDA471EA9FEB00EE568AEA77392BB",
            "VCS Overwatch"=>"57CC016D5B3F62F8A40698C3123C5DED114350B27A39D5DB4CB73F019EAB2A0B",
            "VCS Relay"=>"C20A116FA5D9C71225E08F25B7C431C733A1929C26468DD799F263E7FAA1C9D7",
            "VCS Skyguard"=>"B0851C6F9A48C9D346B49AC07D4FA26FBF33A7F3CE67A0710CE5B841598385AF",
            _=>null
        };
        static bool OriginalFile(string file,string key)
        {
            if(!File.Exists(file))return false;
            BundledMissionInstaller.RequireNoReparseAncestors(Path.GetDirectoryName(file));
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return false;
            using var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(input.Length>100_000)return false;
            using var sha=SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")==Original(key);
        }
        internal static void InstallVcs(string root,Action<string> warning)
        {
            foreach(var resource in new[]{"VCS Inbound","VCS Field School","VCS Motor Pool","VCS Skyguard","VCS Gun Line","VCS Overwatch","VCS Relay"})
            {
                var name="BattleSpace "+resource.Substring(4);
                using var data=typeof(VcsTraining).Assembly.GetManifestResourceStream(resource);
                if(data==null)continue;
                string stage=Path.Combine(root,"BattleSpace-Mission-"+Guid.NewGuid().ToString("N"));
                try
                {
                    var target=Path.Combine(root,"Missions",name);
                    if(BundledMissionInstaller.Exists(target))
                    {
                        string old=Path.Combine(target,name+".json");
                        if(!OriginalFile(old,resource))continue;
                        Directory.CreateDirectory(stage);
                        string next=Path.Combine(stage,name+".json");
                        using(var output=File.Create(next))data.CopyTo(output);
                        if(OriginalFile(old,resource))File.Replace(next,old,null);
                        continue;
                    }
                    BundledMissionInstaller.RequireNoReparseAncestors(target);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    Directory.CreateDirectory(stage);
                    using(var file=File.Create(Path.Combine(stage,name+".json")))data.CopyTo(file);
                    File.WriteAllText(Path.Combine(stage,"meta.json"),"{\"FileName\":\""+name+"\"}");
                    Directory.Move(stage,target);
                }
                catch(Exception e){warning?.Invoke("Could not install "+name+": "+e.Message);}
                finally
                {
                    try{if(Directory.Exists(stage)){File.Delete(Path.Combine(stage,name+".json"));File.Delete(Path.Combine(stage,"meta.json"));Directory.Delete(stage);}}
                    catch(IOException){}
                }
            }
        }
    }
}
