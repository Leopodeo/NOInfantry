using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// A private host fixture. No visibility patches, artificial faction membership,
// pose edits or direct modifications to the picture and its caches. Only the
// scripted tracking entries are scoped over a single synchronous read.
[BepInPlugin("leo.vcs.picture","BattleSpace contact picture check","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    enum Phase { Waiting,Unknown,Stored,Observed,Expired,Withdrawn,Reacquired,Done }
    Phase phase;
    FactionHQ own,opposing;
    GroundVehicle receiver,truck;
    Missile incoming,outgoing;
    Building building,hidden;
    Unit[] subjects;
    TrackingInfo[] saved;
    bool[] hadEntry;
    float start,settled,staleOffset;
    int samples,restores;
    bool failed,allied,hostile,structure,unreported,stale,fresh,expired,removed,reacquired;
    int infantryChecks,vehicleChecks;
    string ids="",result="Waiting for Sandrift";
    GlobalPosition fix;
    static readonly System.Reflection.MethodInfo optical=AccessTools.Method(typeof(VcsDatalink),"ReadTrack");
    bool active;

    void Awake()=>active=Environment.GetCommandLineArgs().Contains("-agentic");
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"done",phase==Phase.Done},{"result",result},{"error",failed},{"ids",ids},{"staleOffset",staleOffset},
        {"hostile",hostile},{"allied",allied},{"building",structure},{"unreported",unreported},{"stale",stale},
        {"fresh",fresh},{"expired",expired},{"removed",removed},{"reacquired",reacquired},
        {"infantryInset",infantryChecks},{"vehicleInset",vehicleChecks},
        {"restored",samples>0&&samples==restores}
    };
    static void Check(bool state,string text){if(!state)throw new InvalidOperationException(text);}
    void Begin(Phase next)
    {
        phase=next;start=Time.unscaledTime;
        if(phase==Phase.Done)return; // Report the final restore from finally.
        result=next.ToString();
        Logger.LogInfo("PICTURE "+result);
    }
    void LateUpdate()
    {
        if(!active||phase==Phase.Done||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try
        {
            if(phase==Phase.Waiting)Prepare();
            else Observe();
        }
        catch(Exception e)
        {
            result=phase+" / "+e.GetBaseException().Message;phase=Phase.Done;failed=true;
            Logger.LogError("PICTURE "+result+" "+e);
        }
    }
    void Prepare()
    {
        if(!GameManager.GetLocalPlayer<Player>(out var player)||!player||!player.HQ||!player.Aircraft||
            !player.Aircraft.IsLanded()||!player.Aircraft.rb||player.Aircraft.rb.linearVelocity.sqrMagnitude>4||
            !NetworkManagerNuclearOption.i.Server.Active)return;
        if(settled==0)settled=Time.unscaledTime;
        if(Time.unscaledTime-settled<2)return;
        own=player.HQ;
        opposing=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
            .Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=own);
        receiver=FindObjectsOfType<GroundVehicle>().FirstOrDefault(v=>v&&v.IsServer&&v.NetworkHQ==own&&
            v.definition&&v.definition.jsonKey=="MBT1"&&v.persistentID.IsValid&&!v.disabled);
        Check(receiver,"Missing native friendly tank");
        var sites=FindObjectsOfType<Building>().Where(b=>b&&!b.disabled&&b.NetworkHQ==opposing&&
            b.persistentID.IsValid&&b.gameObject.activeInHierarchy).ToArray();
        building=sites.FirstOrDefault(b=>!b.radar&&!(b.weaponStations?.Count>0)&&!F.Get<bool>(b,"hideOnMap"));
        hidden=sites.FirstOrDefault(b=>F.Get<bool>(b,"hideOnMap"));
        Check(building,"No unarmed map-visible opposing building at an airbase");
        var model=Encyclopedia.i.vehicles.First(d=>d&&d.jsonKey=="Truck2-R");
        Vector3 eye=receiver.transform.position;
        // Put the unarmed opposing radar truck well outside the tank's range.
        for(int i=0;i<96&&!truck;i++)
        {
            var point=eye+Quaternion.Euler(0,245+(i%32)*3,0)*Vector3.forward*(13000-3500*(i/32));
            if(!SquadCommandUI.TryMapGround(point.ToGlobalPosition(),out var ground)||ground.y<4)continue;
            ground.y+=.35f;
            truck=Spawner.i.SpawnVehicle(model.unitPrefab,ground,Quaternion.identity,Vector3.zero,opposing,"Picture survey",1,true,null);
        }
        Check(truck&&truck.NetworkHQ==opposing,"No opposing radar truck");
        var missile=Encyclopedia.i.missiles.First(d=>d&&d.unitPrefab&&d.unitPrefab.GetComponent<ARHSeeker>());
        Missile Spawn(Unit owner,Unit target,float side)
        {
            var at=eye+new Vector3(side*3700,1800,2750);
            var axis=(target.transform.position-at).normalized;
            return Spawner.i.SpawnMissile(missile,at,Quaternion.LookRotation(axis),axis*215f,target,owner);
        }
        incoming=Spawn(truck,receiver,-1);
        outgoing=Spawn(receiver,truck,1);
        Check(incoming&&outgoing&&incoming!=outgoing,"Native missile spawn failed");
        subjects=hidden?new Unit[]{truck,building,incoming,hidden}:new Unit[]{truck,building,incoming};
        hadEntry=new bool[subjects.Length];saved=new TrackingInfo[subjects.Length];
        // An old fix is hundreds of metres off the live unit, deliberately at
        // another range. Reading even the right ID from the wrong pose fails.
        fix=(truck.transform.position+new Vector3(950,15,-615)).ToGlobalPosition();
        ids=$"tank {receiver.persistentID.Id}, enemy truck {truck.persistentID.Id}, {building.name} {building.persistentID.Id}, "+
            $"enemy missile {incoming.persistentID.Id}, allied missile {outgoing.persistentID.Id}, "+
            (hidden?$"hidden site {hidden.persistentID.Id}":"no map-hidden opposing site in scene");
        Logger.LogInfo("PICTURE "+ids);
        Begin(Phase.Unknown);
    }
    // Exercise the same projection and layer buffers the HUD consumes, even
    // on a headless client. No synthetic contacts enter the renderer.
    void CheckInset(Unit u,GlobalPosition point,Vector3 eye,bool visible,bool remembered,bool vehicle)
    {
        var rect=vehicle?new Rect(22,554,244,244):new Rect(18,325,153,135);
        float span=vehicle?15000:5000;
        var origin=new Vector2(point.x,point.z);
        // A close allied missile used to disappear under the player's icon.
        // Other returns exercise the last two pixels of a rotated map edge.
        float offset=u==outgoing?1.5f:rect.width*.5f-1.6f;
        if(vehicle)origin.x-=span*offset/rect.width;
        else origin.y+=span*offset/rect.width;
        var chart=new FieldInset.Projection(rect,origin,span,vehicle?0:90);
        FieldInset.Gather(receiver,eye,chart,vehicle,vehicle?u:null);
        int matches=0;
        for(int i=0;i<FieldInset.Layers.Length;i++)
        foreach(var blip in FieldInset.Layers[i])
        {
            if(blip.Id!=u.persistentID.Id)continue;
            matches++;
            Check(blip.LastKnown==remembered&&blip.Friendly==(u==outgoing)&&blip.Missile==(u is Missile),
                "Inset classification mismatch for "+u.name);
            Check(!remembered||!blip.Selected&&!blip.Urgent,"Remembered map mark became live");
            Check(!(u is Missile)||remembered||i>=FieldInset.Weapons,"Live shot hidden under map layers");
            Check(Vector2.Distance(blip.Pixel,rect.center+Vector2.right*offset)<.04f,"Wrong inset position for "+u.name);
        }
        Check(matches==(visible?1:0),$"{(vehicle?"Vehicle":"Infantry")} inset #{u.persistentID.Id} had {matches} marks");
        if(vehicle)vehicleChecks++;else infantryChecks++;
    }
    void VerifyInsets(Unit u,GlobalPosition point,Vector3 eye,bool visible,bool remembered=false)
    {
        CheckInset(u,point,eye,visible,remembered,false);
        CheckInset(u,point,eye,visible,remembered,true);
    }
    void Observe()
    {
        var reports=own.trackingDatabase;
        bool blank=phase==Phase.Unknown||phase==Phase.Withdrawn;
        bool stored=phase==Phase.Stored||phase==Phase.Expired;
        float age=Time.unscaledTime-start;
        Check(receiver&&!receiver.disabled&&truck&&!truck.disabled&&building&&!building.disabled,"Fixture unit disappeared");
        Check(incoming&&!incoming.disabled&&outgoing&&!outgoing.disabled,"A missile expired before the checks completed");
        if(phase==Phase.Unknown&&age<.8f&&(!incoming.persistentID.IsValid||!outgoing.persistentID.IsValid||
            !own.factionUnits.Contains(outgoing.persistentID)))return;
        Check(own.factionUnits.Contains(outgoing.persistentID)&&outgoing.NetworkHQ==own,"Native allied missile missing from faction");
        Check(incoming.persistentID.IsValid&&incoming.NetworkHQ==opposing&&!own.factionUnits.Contains(incoming.persistentID),
            "Incoming missile is not hostile");
        for(int i=0;i<subjects.Length;i++)
            hadEntry[i]=reports.TryGetValue(subjects[i].persistentID,out saved[i]);
        samples++;
        try
        {
            for(int i=0;i<subjects.Length;i++)
            {
                var unit=subjects[i];
                if(blank){reports.Remove(unit.persistentID);continue;}
                bool old=stored||unit==building;
                var entry=new TrackingInfo(unit);
                var position=unit==truck&&old?fix:unit.GlobalPosition();
                if(unit==incoming&&old)position=(unit.transform.position+Vector3.right*605).ToGlobalPosition();
                entry.UpdateInfo(position);
                if(old)entry.lastSpottedTime=Time.timeSinceLevelLoad-6;
                Check(entry.Observed()!=old,"Unexpected native observation age");
                reports[unit.persistentID]=entry;
            }
            var eye=receiver.transform.position+Vector3.up*2;
            var contacts=VcsDatalink.MonitorContacts(receiver,eye);
            if(hidden)Check(!contacts.Any(c=>c.Unit==hidden),"A hidden map building leaked into the picture");
            // Allow the normal membership sweep to acquire new reports. Withdrawing
            // an existing report or losing observation must affect the very next read.
            bool settled=age>=.23f;
            if(blank)
            {
                foreach(var c in contacts)
                    Check(!subjects.Contains(c.Unit),"Unreported or withdrawn contact leaked "+c.Unit.persistentID.Id);
            }
            if(!settled&&phase!=Phase.Expired&&phase!=Phase.Observed)return;
            VcsDatalink.Contact One(Unit u)
            {
                var matches=contacts.Where(c=>c.Unit==u).ToArray();
                Check(matches.Length==1,$"Expected one contact #{u.persistentID.Id} ({u.name}), got {matches.Length}");
                return matches[0];
            }
            var ally=One(outgoing);
            Check(ally.Friendly&&ally.Air&&ally.Missile&&!ally.LastKnown&&!ally.Urgent,"Wrong friendly missile state");
            allied=true;
            if(settled)VerifyInsets(outgoing,ally.Known,eye,true);
            if(blank)
            {
                foreach(var unit in subjects)VerifyInsets(unit,unit.GlobalPosition(),eye,false);
                if(phase==Phase.Unknown){unreported=true;Begin(Phase.Stored);}
                else{removed=true;Begin(Phase.Reacquired);}
                return;
            }
            var ground=One(truck);var weapon=One(incoming);var fixedSite=One(building);
            Check(!fixedSite.Friendly&&!fixedSite.Missile&&!fixedSite.LastKnown,"Static building marked as mobile or stale");
            Check(!ground.Friendly&&!ground.Air&&ground.LastKnown==stored,"Vehicle freshness or affiliation mismatch");
            Check(!weapon.Friendly&&weapon.Missile&&weapon.Air&&weapon.LastKnown==stored,"Missile freshness or affiliation mismatch");
            structure=true;
            foreach(var c in new[]{ground,weapon,fixedSite})
            {
                var expected=reports[c.Unit.persistentID].GetPosition().ToLocalPosition();
                Check(Vector3.Distance(c.Point,expected)<.1f&&Vector3.Distance(c.Known.ToLocalPosition(),expected)<.1f&&
                      Mathf.Abs(c.Metres-Vector3.Distance(expected,eye))<.1f,"Contact point or range differs from faction report");
            }
            if(stored)
            {
                staleOffset=Vector3.Distance(ground.Point,truck.transform.position);
                Check(staleOffset>700&&Vector3.Distance(ground.Point,fix.ToLocalPosition())<.1f,"Hidden vehicle transform leaked");
                Check(!weapon.Urgent&&VcsDatalink.ClosestThreat!=incoming&&Vector3.Distance(weapon.Point,incoming.transform.position)>500,
                    "Unobserved missile leaked a threat or its live position");
                foreach(var c in new[]{ground,weapon})
                    Check(!(bool)optical.Invoke(null,new object[]{own,c.Source,eye,null,null,null}),"Stale icon became an optical pick");
            }
            else
            {
                Check(Vector3.Distance(ground.Point,truck.GlobalPosition().ToLocalPosition())<.1f,"Live observation stayed at old fix");
                hostile=true;
            }
            if(!settled)return;
            VerifyInsets(truck,ground.Known,eye,true,stored);
            VerifyInsets(incoming,weapon.Known,eye,true,stored);
            VerifyInsets(building,fixedSite.Known,eye,true);
            if(hidden)VerifyInsets(hidden,hidden.GlobalPosition(),eye,false);
            switch(phase)
            {
                case Phase.Stored:stale=true;Begin(Phase.Observed);break;
                case Phase.Observed:fresh=true;Begin(Phase.Expired);break;
                case Phase.Expired:expired=true;Begin(Phase.Withdrawn);break;
                case Phase.Reacquired:reacquired=true;Begin(Phase.Done);break;
            }
        }
        finally
        {
            for(int i=0;i<subjects.Length;i++)
            {
                var id=subjects[i].persistentID;
                if(hadEntry[i])reports[id]=saved[i];else reports.Remove(id);
                Check(reports.TryGetValue(id,out var actual)==hadEntry[i]&&ReferenceEquals(actual,saved[i]),"Tracking restore failed");
            }
            restores++;
            if(phase==Phase.Done)
            {
                result=$"Pass, {samples} samples and {restores} scoped restores, "+
                    $"{infantryChecks} infantry and {vehicleChecks} vehicle inset checks.";
                Logger.LogInfo("PICTURE "+result);
            }
        }
    }
}
