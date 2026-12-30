using System;
using UnityEngine;
using UnityEditor;
using System.IO;
using System.Linq;
public static class PackVcsOptics
{
    static void Check(Shader shader)
    {
        if(!shader)throw new Exception("Optic shader failed to import");
        var errors=ShaderUtil.GetShaderMessages(shader).Where(x=>x.severity.ToString()=="Error").ToList();
        if(errors.Count!=0)throw new Exception(string.Join("\n",errors.Select(x=>x.line+" "+x.message)));
    }
    public static void Build()
    {
        const string asset="Assets/Thermal.shader";
        var s=AssetDatabase.LoadAssetAtPath<Shader>(asset);
        Check(s);
        if(!Directory.Exists("Packed"))Directory.CreateDirectory("Packed");
        var result=BuildPipeline.BuildAssetBundles("Packed",
            new[]{new AssetBundleBuild{assetBundleName="vcs-optics",assetNames=new[]{asset}}},
            BuildAssetBundleOptions.ForceRebuildAssetBundle|BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.StrictMode|
            BuildAssetBundleOptions.DisableLoadAssetByFileName|BuildAssetBundleOptions.DisableLoadAssetByFileNameWithExtension,
            BuildTarget.StandaloneWindows64);
        Check(s);
        if(!result||!File.Exists("Packed/vcs-optics"))throw new Exception("Thermal asset bundle not created");
        var check=AssetBundle.LoadFromFile(Path.GetFullPath("Packed/vcs-optics"));
        if(!check)throw new Exception("Optic asset bundle failed to reopen. Enable com.unity.modules.assetbundle before building.");
        try
        {
            if(!check.LoadAsset<Shader>(asset))throw new Exception("Packed sight shader missing");
        }
        finally {check.Unload(true);}
        Debug.Log("VCS OPTICS BUILT "+new FileInfo("Packed/vcs-optics").Length);
    }
}
