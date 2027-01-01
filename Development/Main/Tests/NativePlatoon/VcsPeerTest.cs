using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using HarmonyLib;

[BepInPlugin("leo.vcs.nativeplatoon","Native cargo platoon QA","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    BepInEx.Configuration.ConfigEntry<int> step;
    Player me;
    Aircraft a;
    MountedUnit mount;
    Squad mine;
    bool host,ready,leading,separate,split,cycled,ground,linked,ended;
    int seen,errors;
    bool asked,approved,detached,joined,cleared;
    Squad transferTeam;
    void OnGrant(Squad team,Player p)
    {
        if(!host||team!=transferTeam||p!=me)return;
        // Check before the next patrol update can silently fix stale membership.
        var groups=(System.Collections.IEnumerable)AccessTools.Field(typeof(VcsDeployment),"patrols").GetValue(null);
        foreach(var g in groups)
        {
            var slots=(System.Collections.IEnumerable)AccessTools.Field(g.GetType(),"Slots").GetValue(g);
            foreach(var slot in slots)
                if((Squad)AccessTools.Field(slot.GetType(),"Squad").GetValue(slot)==team)return;
        }
        detached=SquadOwnership.CanCommand(team,me);
    }
    void OnDestroy(){SquadHandoff.Transferred-=OnGrant;}
    readonly HashSet<Squad> carried=new();
    uint carrier;
    string roster="";
    float retry;
    string reason="";
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic"))return;
        step=Config.Bind("Probe","Step",0,"Passenger test");
        var h=new Harmony("leo.vcs.nativeplatoon");
        h.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(CountOnly)));
    }
    static void CountOnly(string type,Dictionary<string,object> __result)
    {
        if(type=="UtilityHelo1"&&__result.TryGetValue("sets",out var sets)&&sets is List<Dictionary<string,object>> rows)
            foreach(var row in rows)row.Remove("mounts");
    }
    bool Own=>mine&&mine==VcsLink.Local;
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"ready",ready},{"leading",leading},{"separate",separate},{"split",split},{"cycled",cycled},
        {"ground",ground},{"linked",linked},{"ended",ended},{"errors",errors},{"reason",reason},
        {"rows",VcsDeployment.AboardRows},{"wings",VcsDeployment.WingCount},{"notice",Vcs.Notice??""},
        {"own",Own},{"carrier",carrier},{"manifest",roster},
        {"canApprove",!host&&SquadHandoff.Incoming!=0},{"detached",detached},{"asked",asked},
        {"linkedAfterGrant",joined},{"noOldRights",cleared},{"approved",approved},
        {"independent",ground&&Own&&host&&!VcsDeployment.Linked}
    };
    void LateUpdate()
    {
        if(step==null||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||Time.time<retry)return;
        retry=Time.time+.1f;
        try{Observe();}catch(Exception e){errors++;reason=e.Message;Logger.LogError(e);}
    }
    void Observe()
    {
        if(!ready)
        {
            if(!GameManager.GetLocalPlayer<Player>(out me)||!me||!me.HQ||!VcsLink.CanEnter(me))return;
            host=NetworkManagerNuclearOption.i.Server.Active;
            a=FindObjectsOfType<Aircraft>().FirstOrDefault(v=>v&&!v.Player&&v.HQ.Value==me.HQ&&
                Transport.IsIbis(v.definition)&&Transport.Fresh(v).Length==3);
            if(!a)return;
            mount=Transport.Fresh(a).FirstOrDefault(c=>c.definition.jsonKey==
                (host?"LEO_INF_RECON":"LEO_INF_RIFLE_SQUAD"));
            if(!mount)mount=Transport.Fresh(a).FirstOrDefault(c=>c.definition.unitPrefab.GetComponent<Squad>().Spec.Key==
                (host?"RECON":"RIFLE_SQUAD"));
            ready=mount&&VcsCabin.Eligible(a,mount)&&Transport.SeatsUsed(a)==14;
            if(ready)carrier=a.persistentID.Id;
            return;
        }
        // Sandrift and the other airfields spawn friendly rifle garrisons.
        // Observe actual passengers while carried or deploying and keep their
        // identities after CarrierId clears on the ground. A late net update
        // may show the AI wing on foot before seeing the deployment state.
        foreach(var s in Squad.Live)
            if(s&&s.Vehicle&&s.Initialized&&s.Vehicle.HQ.Value==me.HQ&&
                (s.CarrierId==carrier||!host&&VcsDeployment.WingNumber(s.Vehicle)==1))
                carried.Add(s);
        roster=string.Join(" ",carried.Select(s=>s&&s.Vehicle?
            $"{s.Spec.Key}#{s.Vehicle.persistentID.Id}/{s.Vehicle.NetId}:{s.Mode}:{s.AliveCount}:lease{VcsLink.Assignment(s)}":"lost"));
        if(seen!=step.Value)
        {
            seen=step.Value;
            if(seen==1)VcsManifest.Request(a,mount);
            if(seen==2)VcsLink.Take(mine,1);
            if(seen==3)VcsDeployment.PlatoonCommand(me,0,VcsDeployment.PlatoonStop);
        }
        if(!mine&&VcsLink.Local)mine=VcsLink.Local;
        if(!Own)return;
        if(mine.Spec.Key!=(host?"RECON":"RIFLE_SQUAD"))throw new InvalidOperationException("Wrong local squad");
        if(VcsDeployment.AboardRows==3)
        {
            int self=0,ai=0,other=0;
            for(int i=0;i<3;i++)
            {
                int row=VcsDeployment.AboardRole(i);
                if((row&128)!=0)self=row&127;
                else if(row==0)ai++;
                else if(row==1||row==2)other++;
            }
            leading|=!host&&self==1&&ai==2;
            separate|=host&&self==2&&ai==1&&other==1;
            split|=!host&&self==1&&ai==1&&other==1;
            cycled|=seen==2&&VcsLink.Index==1&&self==1&&other==1;
        }
        if(mine.Mode!=SquadMode.Ground)return;
        var teams=carried.ToArray();
        if(teams.Length!=3||!carried.Contains(mine)||teams.Any(s=>!s||!s.Vehicle||s.Vehicle.disabled||
            s.Vehicle.HQ.Value!=me.HQ||s.Mode!=SquadMode.Ground)||teams.Sum(s=>s.AliveCount)!=14||
            !teams.Any(s=>s.Spec.Key=="RIFLE_SQUAD"&&s.AliveCount==6)||
            !teams.Any(s=>s.Spec.Key=="RECON"&&s.AliveCount==4)||
            !teams.Any(s=>s.Spec.Key=="AT_SQUAD"&&s.AliveCount==4))return;
        var wing=teams.Single(s=>s.Spec.Key=="AT_SQUAD");
        ground=teams.Select(s=>s.Vehicle.NetId).Distinct().Count()==3&&!VcsLink.Active(wing,0)&&
            VcsLink.Assignment(wing)==0&&teams.Count(s=>VcsLink.Assignment(s)!=0)==2;
        linked|=ground&&!host&&VcsDeployment.WingCount==1&&VcsDeployment.WingNumber(wing.Vehicle)==1;
        ended|=linked&&seen==3&&Own&&!VcsDeployment.Linked;
        if(!ground)return;
        if(host&&seen==4&&!asked&&SquadHandoff.CanAsk(wing))
        {
            asked=true;transferTeam=wing;
            SquadHandoff.Transferred+=OnGrant;
            SquadHandoff.Request(wing);
        }
        if(!host&&seen==5&&!approved&&SquadHandoff.Incoming!=0)
        {
            approved=true;
            SquadHandoff.Respond(true);
        }
        if(approved&&!host&&!VcsDeployment.Linked&&!SquadOwnership.CanCommand(wing,me))cleared=true;
        if(host&&seen==6&&detached&&!VcsDeployment.ContainsUnit(wing.Vehicle))
        {
            VcsDeployment.Toggle(wing,me);
            VcsDeployment.PlatoonCommand(me,wing.Vehicle.persistentID.Id,VcsDeployment.PlatoonForm);
        }
        if(host&&seen==6&&Own&&VcsDeployment.WingNumber(wing.Vehicle)==1&&SquadOwnership.CanCommand(wing,me))joined=true;
    }
}
