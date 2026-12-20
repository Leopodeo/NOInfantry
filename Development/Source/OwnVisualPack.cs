using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class OwnVisualPack
    {
        private const string BundleName="noinfantryvisuals";

        private static readonly Dictionary<string,UnityEngine.Object> blueprinterAssets =
            new Dictionary<string,UnityEngine.Object>(StringComparer.OrdinalIgnoreCase);
        private static AssetBundle blueprinterBundle;

        internal static T FindBlueprinterAsset<T>(string suffix) where T:UnityEngine.Object
        {
            foreach(var pair in blueprinterAssets)
                if(pair.Key.EndsWith(suffix,StringComparison.OrdinalIgnoreCase) && pair.Value is T asset && asset!=null)
                    return asset;
            if(blueprinterBundle!=null)
                foreach(var path in blueprinterBundle.GetAllAssetNames())
                    if(path.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                        return blueprinterBundle.LoadAsset<T>(path);
            return null;
        }

        private static void WatchBlueprinter(Assembly assembly)
        {
            try
            {
                var api=assembly.GetType("Blueprinter.Api");
                var evt=api?.GetEvent("StateChanged",BindingFlags.Public|BindingFlags.Static);
                var state=api?.GetProperty("CurrentState",BindingFlags.Public|BindingFlags.Static);
                if(evt==null||state==null||!state.PropertyType.IsEnum)
                {
                    Plugin.Log.LogWarning("NO Infantry: Blueprinter asset readiness event unavailable.");
                    return;
                }
                var method=typeof(OwnVisualPack).GetMethod(nameof(BlueprinterStateChanged),BindingFlags.Static|BindingFlags.NonPublic)
                    .MakeGenericMethod(state.PropertyType);
                evt.AddEventHandler(null,Delegate.CreateDelegate(evt.EventHandlerType,method));
                if(state.GetValue(null)?.ToString()=="Ready") RetainBlueprinterAssets();
            }
            catch(Exception ex)
            {
                Plugin.Log.LogWarning("NO Infantry: unable to subscribe to Blueprinter visuals: "+ex.Message);
            }
        }

        private static void BlueprinterStateChanged<T>(T state)
        {
            string value=state.ToString();
            if(value!="ApplyingPatches"&&value!="Ready")return;
            try { RetainBlueprinterAssets(); }
            catch(Exception ex) { Plugin.Log.LogWarning("NO Infantry: could not retain Blueprinter visuals: "+ex.Message); }
        }

        private static void RetainBlueprinterAssets()
        {
            if(blueprinterBundle!=null&&blueprinterAssets.Count>0)return;
            foreach(var bundle in AssetBundle.GetAllLoadedAssetBundles())
            {
                if(bundle==null||!string.Equals(bundle.name,BundleName,StringComparison.OrdinalIgnoreCase))continue;
                blueprinterBundle=bundle;
                foreach(var path in bundle.GetAllAssetNames())
                {
                    string name=Path.GetFileName(path);
                    UnityEngine.Object asset=null;
                    if((name.StartsWith("NOInfantrySoldier_",StringComparison.OrdinalIgnoreCase)||
                        name.StartsWith("NOInfantryLauncher_",StringComparison.OrdinalIgnoreCase))&&
                        name.EndsWith(".prefab",StringComparison.OrdinalIgnoreCase))
                        asset=bundle.LoadAsset<GameObject>(path);
                    else if(name.IndexOf("_Ibis",StringComparison.OrdinalIgnoreCase)>=0&&
                        name.EndsWith(".asset",StringComparison.OrdinalIgnoreCase))
                        asset=bundle.LoadAsset<Mesh>(path);
                    if(asset!=null)blueprinterAssets[path]=asset;
                }
                Plugin.Log.LogInfo("NO Infantry: retained "+blueprinterAssets.Count+" visual assets from Blueprinter without reopening the bundle.");
                return;
            }
        }

        internal static void Load(string folder)
        {
            if(string.IsNullOrEmpty(folder))return;
            foreach(var loaded in AssetBundle.GetAllLoadedAssetBundles())
                if(string.Equals(loaded.name,BundleName,StringComparison.OrdinalIgnoreCase))return;
            string stem=Path.Combine(folder,"NOInfantryVisuals_"+Plugin.VisualsVersion);
            string external=stem+".nobp";
            string file=stem+".bundle";
            // Blueprinter scans later during game startup. An early check for an
            // already-loaded AssetBundle alone cannot prevent that second load.
            bool hasExternal=File.Exists(external);
            if(hasExternal &&
                Chainloader.PluginInfos.TryGetValue("com.nikkorap.blueprinter",out var blueprinter) &&
                blueprinter.Instance!=null)
            {
                Plugin.Log.LogInfo("NO Infantry: Blueprinter will load "+Path.GetFileName(external)+
                    "; NO Infantry will not open either copy.");
                WatchBlueprinter(blueprinter.Instance.GetType().Assembly);
                return;
            }
            if(!File.Exists(file))
            {
                Plugin.Log.LogWarning(hasExternal
                    ? "NO Infantry: found .nobp visuals but Blueprinter is not active. Install Blueprinter or use the standalone .bundle. Using fallback models."
                    : "Infantry visual bundle missing. Using fallback models.");
                return;
            }

            var bundle=AssetBundle.LoadFromFile(file);
            if(bundle==null)
                Plugin.Log.LogWarning("Infantry visual bundle failed to load. Using fallback models.");
            else
                Plugin.Log.LogInfo("Loaded infantry visual bundle "+Plugin.VisualsVersion+" ("+bundle.GetAllAssetNames().Length+" assets).");
        }
    }
}
