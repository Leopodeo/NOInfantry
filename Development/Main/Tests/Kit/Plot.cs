using System;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

public sealed partial class VcsPeerTest
{
    // This helper runs only for Plot.scenario.jsonc, inside a private framework
    // profile. The launcher always chooses its own target from the faction HQ.
    static VcsPeerTest plot;
    static readonly System.Reflection.PropertyInfo mapHeading=AccessTools.Property(typeof(VcsSettings),"HeadingUp");
    static bool HeadingUp=>mapHeading!=null&&(bool)mapHeading.GetValue(null);
    BepInEx.Configuration.ConfigEntry<int> plotMode;
    Aircraft farTarget,nearTarget;
    FactionHQ own,hostile;
    float resetAt;
    bool anchored,magnified,identified;
    float farDistance,anchorError=9999;
    string identity="";
    byte lockState;
    void AttachPlot(Harmony h)
    {
        plot=this;
        plotMode=Config.Bind("Probe","Plot",0,"1 distant contact, 2 second aircraft for the seeker check");
        h.Patch(AccessTools.Method(typeof(Vcs),"ReadInput"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Steer)));
        h.Patch(AccessTools.Method(typeof(VcsDatalink),"Draw"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckPlot)));
        h.Patch(AccessTools.Method(typeof(VcsLauncher),"Caption"),postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CheckLabel)));
        h.Patch(AccessTools.Method(typeof(UnitPart),"TakeDamage"),prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(Spare)));
    }
    static bool Spare(UnitPart __instance)=>!plot||!plot.nearTarget||__instance.parentUnit!=plot.nearTarget;
    static void CheckLabel(string __1)
    {
        var t=plot;
        if(!t||!t.nearTarget||!t.Seventh||VcsKit.Slot!=1)return;
        VcsLauncher.Status(t.gunner,out t.lockState,out var id,out var progress);
        if(t.lockState!=4||progress<254||id!=t.nearTarget.persistentID.Id)return;
        if(string.IsNullOrEmpty(__1)||!__1.Contains(t.nearTarget.definition.unitName.ToUpperInvariant())||!__1.EndsWith("#"+id.ToString("000")))return;
        t.identified=true;t.identity=__1;
    }
    static void Steer()
    {
        var t=plot;
        if(!t||!t.Controlling||!VcsView.Camera||t.plotMode.Value<1)return;
        var unit=t.nearTarget?t.nearTarget:t.farTarget;
        if(!unit)return;
        var a=Quaternion.LookRotation(unit.transform.position-VcsView.Camera.transform.position).eulerAngles;
        Vcs.Yaw=a.y;Vcs.Pitch=Mathf.DeltaAngle(0,a.x);
    }
    static void CheckPlot()
    {
        var t=plot;
        if(!t||!t.Controlling||!t.farTarget||t.nearTarget||!VcsView.Camera||t.magnified)return;
        if(!VcsDatalink.TryFocus(out var seen,out var point,out var metres)||seen!=t.farTarget||metres<10500)return;
        var p=VcsView.Camera.WorldToScreenPoint(point.ToLocalPosition());
        if(p.z<=0)return;
        var gui=new Vector2(p.x,Screen.height-p.y);
        var occupied=(Rect[])AccessTools.Field(typeof(VcsDatalink),"taken").GetValue(null);
        float min=9999;
        for(int i=0;i<VcsDatalink.Count;i++)min=Mathf.Min(min,Vector2.Distance(occupied[i].center,gui));
        if(min>.8f)return;
        t.farDistance=metres;t.anchorError=min;
        if(VcsKit.Zoomed&&VcsKit.Slot==3)t.magnified=true;
        else if(VcsKit.Primary&&!VcsKit.Zoomed)t.anchored=true;
    }
    Aircraft Contact(float range,float bearing)
    {
        var model=Encyclopedia.i.aircraft.Single(d=>d.jsonKey=="COIN");
        var load=new Loadout();
        foreach(var set in model.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
        var feet=VcsLink.Feet.ToGlobalPosition();
        var dir=Quaternion.Euler(-18,Mathf.Atan2(-feet.x,-feet.z)*Mathf.Rad2Deg+bearing,0)*Vector3.forward;
        var position=feet.ToLocalPosition()+dir*range;
        var target=Spawner.i.SpawnAircraft(null,model.unitPrefab,load,1,default(LiveryKey),position.ToGlobalPosition(),
            Quaternion.LookRotation(Vector3.right),Vector3.zero,null,hostile,"Sight test",1,1);
        if(!target||!target.rb)throw new Exception("Test aircraft unavailable");
        target.HQ.Value=hostile;
        var id=target.persistentID;
        if(!id.TryGetUnit(out var unit)||unit!=target)
            UnitRegistry.persistentUnitLookup[id]=new PersistentUnit(target,id);
        target.enabled=false;
        foreach(var turret in target.GetComponentsInChildren<Turret>(true))turret.enabled=false;
        foreach(var rb in target.GetAllParts().Where(a=>a!=null&&a.rb).Select(a=>a.rb).Append(target.rb).Distinct())
        {
            if(rb.isKinematic)continue;
            rb.useGravity=false;rb.constraints=RigidbodyConstraints.FreezeAll;
        }
        Physics.SyncTransforms();
        Logger.LogInfo("HUD fixture "+id.Id+" at "+range);
        return target;
    }
    void Observe(Aircraft target)
    {
        if(!target||target.disabled)throw new Exception("HUD fixture target disabled");
        var id=target.persistentID;
        if(!own.trackingDatabase.TryGetValue(id,out var info))
        {
            own.RpcUpdateTrackingInfo(id);
            if(!own.trackingDatabase.TryGetValue(id,out info))return;
        }
        info.UpdateInfo(target.transform.position.ToGlobalPosition());
    }
    void PlotStep()
    {
        if(plotMode.Value==0||!Controlling)return;
        own=team.Vehicle.NetworkHQ;
        if(!hostile)hostile=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).FirstOrDefault(h=>h&&h!=own);
        if(!hostile||!own)return;
        // Point away from the adjacent Ibis blades for the binocular capture.
        if(!farTarget)farTarget=Contact(12000,-55);
        if(plotMode.Value==2&&Seventh&&!nearTarget)
            nearTarget=Contact(Mathf.Min(1800,gunner.Secondary.info.targetRequirements.maxRange*.71f),-12);
        Observe(farTarget);
        if(nearTarget)Observe(nearTarget);
        if(Time.time>=resetAt){NativeContacts.Reset();resetAt=Time.time+.2f;}
    }
}
