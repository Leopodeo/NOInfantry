using System;
using System.Linq;
using BepInEx;
using HarmonyLib;
using UnityEngine.SceneManagement;

// This fixture runs only in an unattended NO Agentic autohost. The game's
// first selected menu item can otherwise replace the scene mid-autoload.
[BepInPlugin("leo.vcs.test.menuguard","VCS unattended startup guard","1.0.0")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsMenuGuard:BaseUnityPlugin
{
    static bool initial;
    Harmony hooks;
    void Awake()
    {
        var args=Environment.GetCommandLineArgs();
        if(!args.Contains("-agentic")||!args.Contains("-agenticLockInput")||
           !args.Contains("-autoHost")||!args.Contains("-mission"))return;
        initial=true;
        hooks=new Harmony("leo.vcs.test.menuguard");
        hooks.Patch(AccessTools.DeclaredMethod(typeof(MainMenu),"SelectMissions"),
            prefix:new HarmonyMethod(typeof(VcsMenuGuard),nameof(AutoLoad)));
        SceneManager.sceneLoaded+=Loaded;
        UnityEngine.Debug.Log("[VCS test] Guarding initial menu during unattended mission launch.");
    }
    static bool AutoLoad()
    {
        if(!initial)return true;
        UnityEngine.Debug.Log("[VCS test] Ignored MainMenu.SelectMissions during unattended mission launch.");
        return false;
    }
    void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.name=="GameWorld")Disarm();
    }
    void OnDestroy()=>Disarm();
    void Disarm()
    {
        if(hooks==null)return;
        initial=false;
        SceneManager.sceneLoaded-=Loaded;
        hooks.UnpatchSelf();
        hooks=null;
    }
}
