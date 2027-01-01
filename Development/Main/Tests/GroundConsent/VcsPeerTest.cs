using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

// Framework-only test. Exercise the real consent and soldier channels without
// patching any ownership, timers, messages, soldier input or gameplay decisions.
[BepInPlugin(Guid,"BattleSpace ground consent QA","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    const string Guid="leo.vcs.groundconsent";
    ConfigEntry<int> step;
    Harmony hooks;
    Squad team;
    Player me;
    int seen,errors,leader,alternate;
    uint initial,first,second,active;
    float began,rejectedAt;
    string reason="";
    bool host,ready,asked,declined,retried,accepted,transferred,occupied,protectedSeat,released;
    bool contested,dual,early,regressed,stolen;
    bool opened,firstVisible,secondVisible,clickedDecline,clickedApprove;
    float visibleSince;
    string ui="";
    bool Buttons(out Button yes,out Button no)
    {
        yes=no=null;
        if(!DynamicMap.mapMaximized){ui="map did not maximize";return false;}
        var panel=GameObject.Find("Squad command requests/Squad permission");
        if(!panel||!panel.TryGetComponent<Image>(out var surface)||!surface.isActiveAndEnabled||
           !surface.raycastTarget||!surface.canvas||!surface.canvas.isActiveAndEnabled)
        {ui="no active permission card with pointer input / "+CursorManager.GetFlags()+" / "+Cursor.lockState;return false;}
        if(!panel.GetComponentsInChildren<TMP_Text>().Any(t=>t.isActiveAndEnabled&&t.text=="SQUAD COMMAND REQUEST"))
        {ui="incoming title not visible";return false;}
        foreach(var b in panel.GetComponentsInChildren<Button>())
        {
            if(!b.isActiveAndEnabled||!b.IsInteractable()||!b.image||!b.image.raycastTarget)continue;
            var text=b.GetComponentInChildren<TMP_Text>();
            if(!text||!text.isActiveAndEnabled)continue;
            var corners=new Vector3[4];
            ((RectTransform)b.transform).GetWorldCorners(corners);
            if(corners[2].x<=corners[0].x||corners[2].y<=corners[0].y||
               corners.Any(v=>v.x<0||v.x>Screen.width||v.y<0||v.y>Screen.height))continue;
            if(text.text=="GIVE CONTROL")yes=b;
            if(text.text=="DECLINE")no=b;
        }
        ui=yes&&no?"Both choices visible and interactive":$"Button missing or disabled: give={yes!=null}, decline={no!=null}";
        return yes&&no;
    }
    void InspectCard(bool give)
    {
        if(!Buttons(out _,out _)){visibleSince=0;return;}
        if(visibleSince==0)visibleSince=Time.unscaledTime;
        if(Time.unscaledTime-visibleSince<.55f)return;
        if(give)secondVisible=true;else firstVisible=true;
    }
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Scenario action.");
        hooks=new Harmony(Guid);
        hooks.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    void OnDestroy()=>hooks?.UnpatchSelf();
    // Same framework-only payload trim as the MP fixture.
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    bool Rights=>team&&me&&SquadOwnership.CanCommand(team,me);
    bool Waiting=>team&&SquadHandoff.Waiting(team);
    bool Acting=>team&&team==VcsLink.Local;
    bool CanAsk=>team&&SquadHandoff.CanAsk(team);
    bool Idle=>team&&VcsLink.Assignment(team)==0&&VcsLink.Local==null;
    bool Granted=>team&&team.CommandPlayerId!=0&&team.CommandPlayerId!=initial&&Rights!=host;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"host",host},{"step",seen},{"reason",reason},{"errors",errors},
        {"id",team&&team.Vehicle?team.Vehicle.persistentID.Id:0u},{"initial",initial},
        {"current",team?team.CommandPlayerId:0u},{"rights",Rights},{"canAsk",CanAsk},
        {"waiting",Waiting},{"incoming",SquadHandoff.Incoming},{"first",first},{"second",second},
        {"asked",asked},{"declined",declined},{"retried",retried},{"accepted",accepted},
        {"transferred",transferred},{"idle",Idle},{"acting",Acting},{"occupied",occupied},
        {"protectedSeat",protectedSeat},{"released",released},{"assignment",team?VcsLink.Assignment(team):0u},
        {"dual",dual},{"early",early},{"regressed",regressed},{"stolen",stolen},
        {"mapOpen",DynamicMap.mapMaximized},{"opened",opened},{"ui",ui},{"firstVisible",firstVisible},
        {"secondVisible",secondVisible},{"clickedDecline",clickedDecline},{"clickedApprove",clickedApprove},
        {"notice",Vcs.Notice??""}
    };
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe();}catch(Exception e){errors++;reason=e.Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out me)||!me||!me.HQ||!me.Aircraft||
               !me.Aircraft.IsLanded()||!VcsLink.CanEnter(me)){reason="waiting for parked aircraft";return;}
            if(!team)
            {
                // Pick the authored team only, never the default rifle guards
                // generated by the core at nearby airfields.
                team=Squad.Live.FirstOrDefault(s=>s&&s.Initialized&&s.Vehicle&&s.Vehicle.HQ.Value==me.HQ&&
                    s.Mode==SquadMode.Ground&&s.Spec.Key=="RIFLE_SQUAD"&&
                    (s.Vehicle.MapUniqueName=="ExistingFriendlyGroundSquad"||
                     (s.transform.position.ToGlobalPosition()-new GlobalPosition(27899f,139f,-19320f)).sqrMagnitude<100f));
                if(!team){reason="waiting for authored rifle team";return;}
                host=team.Server;
                if(host)
                {
                    NavigationPolicy.Hold(team);
                    SquadOwnership.RecordDeployment(team,me);
                    SquadNet.Dirty=true;
                }
            }
            reason="waiting for replicated deployment owner";
            if(team.CommandPlayerId==0||Rights!=host||!Idle||!host&&!CanAsk)return;
            leader=VcsRules.Leader(team);
            alternate=Array.FindIndex(team.Members,m=>m!=null&&m.RuntimeIndex!=leader&&VcsRules.Eligible(team,m.RuntimeIndex));
            if(leader<0||alternate<0){reason="waiting for two eligible soldiers";return;}
            initial=team.CommandPlayerId;
            ready=true;reason="";
        }
        if(!team||!team.Vehicle||team.Vehicle.disabled||team.AliveCount!=6)
            throw new InvalidOperationException("Original team missing or damaged.");
        if(step.Value!=seen)
        {
            seen=step.Value;began=Time.unscaledTime;
            if(host)
            {
                if(seen==10)
                {
                    if(!DynamicMap.i||first==0||SquadHandoff.Incoming!=first)
                        throw new InvalidOperationException("No live request when opening the map.");
                    if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
                    opened=true;
                }
                if(seen==1||seen==2)
                {
                    if(!Idle||!Rights||SquadHandoff.Incoming==0||
                       SquadHandoff.Incoming!=(seen==1?first:second))
                        throw new InvalidOperationException("Stale consent prompt.");
                    if(!(seen==1?firstVisible:secondVisible)||!Buttons(out var yes,out var no))
                        throw new InvalidOperationException("Cannot press consent button: "+ui);
                    var button=seen==1?no:yes;
                    button.onClick.Invoke();
                    if(button.interactable||SquadHandoff.Incoming!=0)
                        throw new InvalidOperationException("Consent click had no effect: "+ui);
                    if(seen==1)clickedDecline=true;else clickedApprove=true;
                    visibleSince=0;
                }
                if(seen==3)
                {
                    if(!occupied||Rights||VcsLink.Local||VcsLink.Assignment(team)!=active||active==0)
                        throw new InvalidOperationException("Original holder unexpectedly has access.");
                    // Exercise both the Take shortcut and direct request while
                    // the peer is operating a different member of the team.
                    VcsLink.Take(team,alternate);
                    SquadHandoff.Request(team);
                    contested=true;
                }
            }
            else
            {
                if(seen==1||seen==2)
                {
                    if(!CanAsk||!Idle||Waiting||Rights)throw new InvalidOperationException("Request unavailable.");
                    SquadHandoff.Request(team);
                }
                if(seen==3)
                {
                    if(!transferred||!Granted||!Idle||Waiting)throw new InvalidOperationException("Transfer incomplete.");
                    VcsLink.Take(team,leader);
                }
                if(seen==4)VcsLink.Release();
            }
        }
        uint token=SquadHandoff.Incoming;
        if(host)
        {
            if(seen==0&&token!=0&&Idle&&Rights)first=token;
            if(seen==10&&first==token&&!firstVisible)InspectCard(false);
            if(seen==1&&clickedDecline&&first!=0&&token==0&&Rights&&Idle&&team.CommandPlayerId==initial)declined=true;
            if(seen==1&&declined&&token!=0&&token!=first&&Rights&&Idle)second=token;
            if(seen==1&&token!=0&&token==second&&!secondVisible)InspectCard(true);
            if(seen==2&&clickedApprove&&second!=0&&token==0&&Granted)accepted=true;
        }
        else
        {
            if(seen==1&&Waiting)asked=true;
            if(seen==1&&asked&&!Waiting&&rejectedAt==0)rejectedAt=Time.unscaledTime;
            if(seen==1&&rejectedAt>0&&!Waiting&&Time.unscaledTime-rejectedAt>=2.8f&&CanAsk&&!Rights&&Idle&&
                team.CommandPlayerId==initial)declined=true;
            if(seen==2&&Waiting)retried=true;
            if(seen==2&&retried&&!Waiting&&Granted)accepted=true;
            if(token!=0)stolen=true;
        }
        if(!transferred&&accepted&&Idle)transferred=true;
        if(transferred&&!Granted)regressed=true;
        if((seen<2||seen==10)&&(!Idle||team.CommandPlayerId!=initial||Rights!=host))early=true;
        if(!host&&seen==2&&!Idle)early=true;
        int n=0;
        for(int i=0;i<team.Members.Length;i++)if(VcsLink.Active(team,i))n++;
        if(n>1)dual=true;
        if(transferred&&n==1&&VcsLink.Active(team,leader)&&
           (host?!VcsLink.Local&&VcsLink.Controller(team)&&VcsLink.Controller(team)!=me:Acting&&VcsLink.Index==leader))
        {
            occupied=true;
            if(active==0)active=VcsLink.Assignment(team);
        }
        if(host&&contested&&!released)
        {
            if(VcsLink.Local||Waiting||VcsLink.Active(team,alternate)||Rights||
                VcsLink.Assignment(team)!=0&&VcsLink.Assignment(team)!=active)stolen=true;
            if(!protectedSeat&&VcsLink.Assignment(team)!=active)stolen=true;
            if(!protectedSeat&&Time.unscaledTime-began>=1.8f&&VcsLink.Assignment(team)==active&&
                VcsLink.Active(team,leader)&&!stolen)protectedSeat=true;
        }
        if(occupied&&(host?protectedSeat:seen==4)&&Idle&&Granted&&!Waiting&&token==0)released=true;
    }
}
