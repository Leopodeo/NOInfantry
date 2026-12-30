using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Optional continuation of Specialists after handback to the parked pilot.
// The only orders are issued through the production formation sender. The
// probe reads host assignment, native route caches and real hull movement.
public sealed partial class VcsPeerTest
{
    readonly GlobalPosition[] starts=new GlobalPosition[4],goals=new GlobalPosition[4];
    GlobalPosition mark;
    Player convoyPlayer;
    int playerHolds,stopped,routes,senders,issued;
    float markRange,minGap,maxOffset,bestProgress,drivenMetres,observedAt;
    bool heldAll,resumedAll,uncrewed,uncharged,separated,sameSender,aiProgress;
    string mover="",positions="";
    void ConvoyState(Dictionary<string,object> state)
    {
        state["issued"]=issued;state["holdFlags"]=playerHolds;state["nativeHolds"]=stopped;
        state["heldAll"]=heldAll;state["resumedAll"]=resumedAll;state["uncrewed"]=uncrewed;
        state["uncharged"]=uncharged;state["routes"]=routes;state["senders"]=senders;
        state["sameSender"]=sameSender;state["separated"]=separated;
        state["markX"]=mark.x;state["markZ"]=mark.z;state["markRange"]=markRange;
        state["minGap"]=minGap;state["maxOffset"]=maxOffset;state["positions"]=positions;
        state["travel"]=drivenMetres;state["progress"]=bestProgress;state["mover"]=mover;
        state["aiProgress"]=aiProgress;
    }
    static float Distance(GlobalPosition a,GlobalPosition b)
    {
        var d=a-b;
        return Mathf.Sqrt(d.x*d.x+d.z*d.z);
    }
    static GlobalPosition At(GroundVehicle v)=>v.transform.position.ToGlobalPosition();
    GlobalPosition PickMark()
    {
        var first=vehicles[0];
        var origin=At(first);
        var footprint=new AirfieldFootprint(MissionManager.CurrentMission,LevelInfo.i.roadNetwork);
        bool Clear(GlobalPosition candidate,out GlobalPosition center)
        {
            center=default;
            float range=Distance(candidate,origin);
            if(range<120||range>200||!footprint.Fit(candidate,Quaternion.identity,1,9,out var ground)||
                !SquadCommandUI.TryMapGround(ground,out center))return false;
            var d=center-origin;d.y=0;d.Normalize();
            var right=Vector3.Cross(Vector3.up,d);
            // Screen the surrounding staging area for buildings, other hulls,
            // water, runway and taxi restrictions. The host chooses each bay.
            foreach(var offset in new[]{-24*d-23*right,-24*d+23*right,-48*d-23*right})
                if(!footprint.Fit(center+offset,Quaternion.identity,1,8,out _))return false;
            return true;
        }
        // Same Terrain1 strip as the APC fixture. Airbase assembly points
        // vary, so only use this known patch when it is actually in range.
        if(Clear(new GlobalPosition(27970,139,-19320),out var accepted))return accepted;
        var forward=Vector3.ProjectOnPlane(first.transform.forward,Vector3.up).normalized;
        if(forward.sqrMagnitude<.9f)forward=Vector3.forward;
        for(int i=0;i<32;i++)
        {
            float turn=(i%2==0?1:-1)*((i+1)/2)*11.25f;
            var direction=Quaternion.AngleAxis(turn,Vector3.up)*forward;
            foreach(float range in new[]{160f,185f,135f,197f,122f})
                if(Clear(origin+direction*range,out accepted))return accepted;
        }
        throw new InvalidOperationException("No clear four-vehicle assembly point 120 to 200 m from Alpha");
    }
    void CheckConvoy(Player p)
    {
        Require(crewClear&&returned&&p==convoyPlayer&&NetworkManagerNuclearOption.i.Server.Active,
            "Lost original sender or handback before convoy command");
        CheckOwners(p);
        var accounts=Read<IDictionary>("accounts");
        uncharged=accounts.Count==1&&Value<int>(accounts.Values.Cast<object>().Single(),"Balance")==remaining&&
            Read<int>("points")==remaining;
        Require(uncharged,"Orders changed the deployment balance");
        uncrewed=!VcsVehicle.Active&&!VcsVehicle.Pending&&!VcsLink.Local&&!VcsView.Active&&
            VehicleField<IList>("active").Count==0&&VehicleField<IDictionary>("drivers").Count==0&&
            vehicles.All(v=>v.IsServer&&v.UnitCommand&&!VcsVehicle.HasCrew(v)&&!VcsVehicle.Driving(v));
        Require(uncrewed,"Crewed or manually driven hull in an AI formation");
        var camera=CameraStateManager.i;
        Require(camera&&camera.followingUnit==parked,"Formation command changed pilot view");
    }
    void ReadRoutes(Player p)
    {
        routes=senders=0;minGap=float.MaxValue;maxOffset=0;
        for(int i=0;i<vehicles.Length;i++)
        {
            var v=vehicles[i];
            var command=v.UnitCommand.GetCommandCached();
            if(command.FromPlayer&&command.player==p)senders++;
            var destination=v.GetDestination();
            if(destination==default||Distance(command.position,destination)>3||v.GetHoldOrderedByPlayer())continue;
            goals[i]=destination;
            routes++;
            maxOffset=Mathf.Max(maxOffset,Distance(mark,destination));
            for(int j=0;j<i;j++)minGap=Mathf.Min(minGap,Distance(destination,goals[j]));
        }
        if(routes!=4){minGap=0;return;}
        positions=string.Join(" | ",goals.Select(g=>$"{g.x:0.0},{g.z:0.0}"));
        sameSender=senders==4;
        separated=Distance(mark,goals[0])<=9&&maxOffset<=70&&minGap>=8;
        if(!sameSender||!separated)return;
        Logger.LogInfo($"Native destinations for {p}: {positions}. Nearest spacing {minGap:0.0} m");
    }
    void ObserveMovement()
    {
        bool advanced=false;
        for(int i=0;i<4;i++)
        {
            var v=vehicles[i];
            var now=At(v);
            float progress=Distance(starts[i],goals[i])-Distance(now,goals[i]);
            if(progress>bestProgress)
            {
                bestProgress=progress;drivenMetres=Distance(starts[i],now);mover=hullKeys[i];
            }
            if(progress<3||Distance(starts[i],now)<3.5f||v.GetHoldOrderedByPlayer())continue;
            var command=v.UnitCommand.GetCommandCached();
            if(command.player!=convoyPlayer||Distance(command.position,goals[i])>3)continue;
            advanced=true;
        }
        if(!advanced){observedAt=0;return;}
        if(observedAt==0)observedAt=Time.unscaledTime;
        if(Time.unscaledTime-observedAt<.6f)return;
        aiProgress=true;
        Logger.LogInfo($"Uncrewed convoy: {mover} travelled {drivenMetres:0.0} m, gained {bestProgress:0.0} m toward its native order");
        Complete();
    }
    void RunConvoy(Player p)
    {
        Require(seen>=32&&seen<=35,"Unknown convoy step");
        if(seen==32&&phase==0)convoyPlayer=p;
        CheckConvoy(p);
        if(completed==seen)return;
        float elapsed=Time.unscaledTime-since;
        Require(elapsed<(seen==35?36f:12f),
            $"Convoy timeout. Held {playerHolds}/{stopped}, routes {routes}, senders {senders}, "+
            $"points {positions}, nearest {minGap:0.0} m, progress {bestProgress:0.0} m");
        if(seen==35){ObserveMovement();return;}
        if(phase==0)
        {
            if(seen==34)
            {
                Require(heldAll&&resumedAll,"Move before confirmed hold and resume");
                mark=PickMark();
                for(int i=0;i<4;i++)starts[i]=At(vehicles[i]);
                markRange=Distance(starts[0],mark);
                Require(markRange>=120&&markRange<=200,"Movement mark out of bounds");
                Logger.LogInfo($"Formation mark {mark.x:0.0},{mark.z:0.0} at {markRange:0.0} m from Alpha");
            }
            byte command=(byte)(seen-32);
            Require(VcsDeployment.SendFormation(p,command,mark,false),"Formation sender rejected command "+command);
            issued++;phase=1;CheckConvoy(p);
        }
        playerHolds=vehicles.Count(v=>v.GetHoldOrderedByPlayer());
        stopped=vehicles.Count(v=>v.GetHoldPosition());
        if(seen==34)
        {
            ReadRoutes(p);
            if(routes==4&&sameSender&&separated&&playerHolds==0)Complete();
            return;
        }
        bool applied=seen==32?playerHolds==4&&stopped==4:playerHolds==0&&stopped==0;
        if(!applied){observedAt=0;return;}
        if(observedAt==0)observedAt=Time.unscaledTime;
        if(Time.unscaledTime-observedAt<.45f)return;
        if(seen==32)heldAll=true;else resumedAll=true;
        observedAt=0;Complete();
    }
}
