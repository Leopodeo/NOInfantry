// Private two-peer profile only. The client controls a live infantryman, the
// host remains in a different aircraft. All observations are read-only.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

[BepInPlugin("leo.vcs.factionping","BattleSpace faction ping probe","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    static VcsPeerTest probe;
    Harmony hooks;
    ConfigEntry<int> step;
    Player me,caller;
    Squad team;
    Aircraft aircraft;
    uint token,pending;
    bool host,took,ready,sent,received,drawing,visible,removed,cleared,complete;
    int command,accepted,errors,count;
    float parked=-1,aimed=-1,opened=-1,painted=-1,lastPaint=-1,empty=-1;
    GlobalPosition ordered,point;
    string status="Waiting for both pilots";
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"host",host},{"ready",ready},{"visible",visible},{"cleared",cleared},{"complete",complete},
        {"count",count},{"errors",errors},{"accepted",accepted},{"status",status},
        {"contact",contact},{"focused",focused},{"priority",priority},{"focusGone",focusGone}
    };
    void Awake()
    {
        if(!Environment.GetCommandLineArgs().Contains("-agentic")){enabled=false;return;}
        step=Config.Bind("Probe","Step",0,"1 send, 2 clear, 3 finish");
        probe=this;
        hooks=new Harmony("leo.vcs.factionping");
        HarmonyMethod Hook(string method)=>new HarmonyMethod(typeof(VcsPeerTest),method);
        hooks.Patch(AccessTools.Method(typeof(MapOrderReceipt),"Send"),prefix:Hook(nameof(Outgoing)));
        hooks.Patch(AccessTools.Method(typeof(MapOrderReceipt),"Deliver"),postfix:Hook(nameof(Delivered)));
        // A world marker reaching the projection routine alone does not prove
        // the pin was on screen. Count the projected drawing call as well.
        hooks.Patch(AccessTools.Method(typeof(VcsTransport),"Marker",new[]{typeof(GlobalPosition),typeof(string),typeof(Color)}),
            prefix:Hook(nameof(BeginMarker)),postfix:Hook(nameof(EndMarker)));
        hooks.Patch(AccessTools.Method(typeof(VcsTransport),"Marker",new[]{typeof(Vector2),typeof(string),typeof(Color),typeof(Vector2?)}),
            postfix:Hook(nameof(Drawn)));
        var focus=typeof(VcsTransport).GetMethod("FocusMark",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
        if(focus!=null)
        {
            hooks.Patch(focus,prefix:Hook(nameof(BeginMarker)),postfix:Hook(nameof(EndMarker)));
            hooks.Patch(AccessTools.Method(typeof(VcsTransport),"DrawFocusSymbol"),postfix:Hook(nameof(Drawn)));
        }
    }
    void OnDestroy(){hooks?.UnpatchSelf();probe=null;}
    static void BeginMarker(GlobalPosition __0)
    {
        if(probe)probe.drawing=probe.received&&(__0-probe.point).sqrMagnitude<.1f;
    }
    static void EndMarker(){if(probe)probe.drawing=false;}
    static void Drawn()
    {
        if(!probe||!probe.drawing||!DynamicMap.mapMaximized||Event.current?.type!=EventType.Repaint)return;
        probe.lastPaint=Time.unscaledTime;
        if(probe.painted<0)probe.painted=probe.lastPaint;
    }
    static void Outgoing(byte[] __0)
    {
        if(!probe||probe.command==0)return;
        if(probe.pending!=0||__0==null||__0.Length<5){probe.Fail("Unexpected outgoing ping request");return;}
        probe.pending=BitConverter.ToUInt32(__0,0);
        if(probe.command==2)
        {
            if(__0.Length!=38||__0[4]!=VcsJourney.Destination||__0[37]!=VcsJourney.ClearPilotPing||
               BitConverter.ToUInt32(__0,9)!=probe.team.Vehicle.persistentID.Id||
               BitConverter.ToUInt32(__0,17)!=0||BitConverter.ToUInt32(__0,21)!=0)
                probe.Fail("Owner clear named an aircraft or the wrong team");
            return;
        }
        var focus=probe.command==4?probe.target:null;
        if(__0.Length!=39||__0[4]!=VcsTactical.Action||__0[17]!=0||__0[18]!=33||
           BitConverter.ToUInt32(__0,5)!=probe.token||BitConverter.ToUInt32(__0,9)!=probe.team.Vehicle.persistentID.Id||
           BitConverter.ToUInt32(__0,13)!=probe.team.Vehicle.NetId||
           BitConverter.ToUInt32(__0,19)!=(focus?focus.persistentID.Id:0u)||
           BitConverter.ToUInt32(__0,23)!=(focus?focus.NetId:0u))
        {probe.Fail("Mismatched tactical ping order for the leased soldier");return;}
        probe.ordered=new GlobalPosition(BitConverter.ToSingle(__0,27),BitConverter.ToSingle(__0,31),BitConverter.ToSingle(__0,35));
        var cam=VcsView.Camera.transform;
        var line=probe.ordered.ToLocalPosition()-cam.position;
        if(!(line.magnitude>3&&line.magnitude<5000&&Vector3.Angle(line,cam.forward)<1))
            probe.Fail("Ping did not match the infantry camera sightline");
    }
    static void Delivered(MapOrderReceipt.Result __0)
    {
        if(!probe||probe.pending==0||__0.Id!=probe.pending)return;
        probe.pending=0;
        if(__0.Requested!=1||__0.Accepted!=1){probe.Fail("Order denied / "+__0.Text);return;}
        probe.accepted++;
    }
    void Fail(string message){if(errors++==0){status=message;Logger.LogError(message);}}
    static void Require(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    static T Field<T>(object value,string key)=>(T)AccessTools.Field(value.GetType(),key).GetValue(value);
    void LateUpdate()
    {
        if(complete||errors!=0||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded)return;
        try{Observe(Time.unscaledTime);}catch(Exception e){Fail(e.GetBaseException().Message);}
    }
    bool Prepare(float now)
    {
        if(!GameManager.GetLocalPlayer<Player>(out me)||!me||!me.HQ||!me.Aircraft||me.AircraftSpawnPending||
           !me.Aircraft.IsLanded()||!me.Aircraft.rb||me.Aircraft.rb.linearVelocity.sqrMagnitude>4||!DynamicMap.i)
        {parked=-1;return false;}
        if(parked<0)parked=now;
        if(now-parked<1.6f)return false;
        host=NetworkManagerNuclearOption.i.Server.Active;
        if(!team)
        {
            team=Squad.Live.FirstOrDefault(x=>x&&x.Initialized&&x.Vehicle&&x.Vehicle.HQ.Value==me.HQ&&
                x.Mode==SquadMode.Ground&&VcsFpv.Ready(x)&&(host?x.Server:SquadOwnership.CanCommand(x,me)&&VcsRules.Eligible(x,0)));
            if(!team)return false;
            aircraft=me.Aircraft;
            if(host)NavigationPolicy.Hold(team);
        }
        if(host)
        {
            status="Waiting for the on-foot remote player and aim";
            caller=VcsLink.Controller(team);
            if(!caller||VcsLink.ControlledMember(team)!=0||!VcsLink.TryInput(team,0,out var input)||
               Mathf.Abs(input.Pitch-7)>1||Mathf.Abs(Mathf.DeltaAngle(input.Yaw,90))>1)return false;
        }
        else
        {
            caller=me;
            if(!took)
            {
                if(DynamicMap.mapMaximized)DynamicMap.i.Minimize();
                VcsLink.Take(team,0);took=true;status="Waiting for infantry control";return false;
            }
            if(VcsLink.Pending||VcsLink.Local!=team||!VcsView.Active||!VcsView.Camera)return false;
            // Face open ground east of the authored squad. Give the normal
            // input stream time to deliver the aim before ordering a mark.
            Vcs.Pitch=7;Vcs.Yaw=90;
            if(aimed<0)aimed=now;
            if(now-aimed<1.1f)return false;
        }
        token=VcsLink.Assignment(team);
        if(token==0)return false;
        status=host?"Host pilot observing remote infantry":"Client aiming on foot";
        return true;
    }
    void Observe(float now)
    {
        if(!ready){if(!Prepare(now))return;ready=true;}
        Require(team&&team.Mode==SquadMode.Ground&&team.Vehicle&&VcsLink.Assignment(team)==token&&
            me&&caller&&me.HQ==caller.HQ&&team.Vehicle.HQ.Value==me.HQ,"Lost the faction or ground assignment");
        if(host)
            Require(aircraft&&me.Aircraft==aircraft&&aircraft.Player==me&&caller!=me&&caller.Aircraft!=aircraft&&
                !VcsLink.Local&&VcsLink.Controls(caller,team)&&VcsLink.ControlledMember(team)==0,"Expected a separate same-faction pilot");
        else
            Require(VcsLink.Local==team&&VcsLink.Index==0&&VcsTransit.OnFoot(team,0),"Client lost on-foot control");
        if(!host&&!sent)
        {
            Vcs.Pitch=7;Vcs.Yaw=90;
            if(step.Value==1)
            {
                command=1;
                try{VcsTactical.FromMenu(team,TacticalTask.Ping);}finally{command=0;}
                Require(pending!=0&&VcsTactical.HasMark&&!VcsTactical.AimingTarget,"No point-only ping request under the sight");
                sent=true;status="Sent terrain ping";
            }
        }
        if(!host&&step.Value==2&&!removed)
        {
            Require(visible&&accepted==1&&pending==0,"Owner tried to clear before seeing the accepted ping");
            command=2;
            try{VcsTransport.RemoveTeamPing();}finally{command=0;}
            Require(pending!=0,"Owner clear sent no request");
            removed=true;status="Sent owner clear";
        }
        var marks=(IList)AccessTools.Field(typeof(VcsTransport),"pings").GetValue(null);
        count=marks.Count;
        if(focusMode||step.Value==4){ObserveFocus(now,marks);return;}
        if(count==0)
        {
            if(!received)return;
            Require(visible&&(host||removed),"Ping vanished before the owner clear");
            if(empty<0)empty=now;
            Require(!VcsTransport.HasTeamPing&&lastPaint<=empty,"Cleared faction marker remained active or was redrawn");
            cleared=now-empty>1.5f&&(host||accepted==2&&pending==0);
            if(step.Value==3)
            {
                Require(cleared,"Incomplete owner clear");
                complete=true;status="Faction pin drawn and removed";
            }
            return;
        }
        Require(count==1&&empty<0,"Duplicate or revived ping");
        var mark=marks[0];
        Require(Field<uint>(mark,"Unit")==0&&Field<uint>(mark,"Net")==0&&
            Field<uint>(mark,"Team")==team.Vehicle.persistentID.Id&&Field<uint>(mark,"Owner")==caller.NetId&&
            Field<uint>(mark,"Target")==0&&Field<uint>(mark,"TargetNet")==0&&
            Field<bool>(mark,"Mine")==!host&&VcsTransport.HasTeamPing==!host,
            "Expected an untargeted faction ping owned by the client infantryman");
        var p=Field<GlobalPosition>(mark,"Point");
        if(!received)
        {
            if(!host)Require(sent&&(p-ordered).sqrMagnitude<4,"Echo does not match the ordered point");
            else
            {
                var delta=p.ToLocalPosition()-(team.Members[0].Part.transform.position+Vector3.up*1.62f);
                Require(delta.magnitude<5000&&Vector3.Angle(delta,Quaternion.Euler(7,90,0)*Vector3.forward)<8,
                    "Host marker differs from the remote soldier's sightline");
            }
            point=p;received=true;opened=now;status="Checking projected pin";
            if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
        }
        Require((p-point).sqrMagnitude<.1f,"Marker changed without an order");
        if(DynamicMap.mapMaximized&&now-opened>.6f&&painted<0)
        {DynamicMap.i.SetZoomLevel(16);DynamicMap.i.SetMapTarget(point);}
        visible=painted>=0&&lastPaint-painted>1.5f&&(host||accepted==1||removed);
        if(visible&&!removed)status="One stable faction pin on map";
    }

    // Only the FactionFocus scenario enters this second phase. Spawn a real
    // unarmed vehicle after the infantryman has issued a normal hold-fire order.
    // Wait for the game's own contact reports, visibility and sight checks.
    bool focusMode,contact,focused,priority,focusSent,focusRemoved,focusGone,focusSeen;
    Unit target;
    float aimSince=-1;
    void SpawnContact()
    {
        var opfor=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
            .Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=me.HQ);
        var truck=Encyclopedia.i.vehicles.First(x=>x.jsonKey=="Truck2-M");
        var eye=team.Members[0].Part.transform.position+Vector3.up*1.62f;
        for(int i=0;i<16;i++)
        {
            var site=eye+Quaternion.Euler(0,90+(i%4-2)*9,0)*Vector3.forward*(112-(i/4)*14);
            if(!SquadCommandUI.TryMapGround(site.ToGlobalPosition(),out var ground))continue;
            ground.y+=1.35f;
            if(!ShotPath.Segment(eye,ground.ToLocalPosition(),team.Vehicle,null))continue;
            target=Spawner.i.SpawnVehicle(truck.unitPrefab,ground,Quaternion.identity,Vector3.zero,opfor,
                "Faction focus test truck",1f,true,null);
            Require(target,"Truck did not spawn");
            // Keep the range dummy intact under the parked Ibis defensive gun.
            // Observation, HQ reports, aim, focus and clearing use game paths.
            foreach(var part in target.GetAllParts())if(part&&part.hitPoints>0)part.hitPoints=100000;
            return;
        }
        throw new InvalidOperationException("No visible ground site for the opposing truck");
    }
    void ObserveFocus(float now,IList marks)
    {
        if(!focusMode)
        {
            Require(cleared&&count==0,"Terrain pin was not cleared before the focus test");
            focusMode=true;painted=lastPaint=empty=-1;
            if(DynamicMap.mapMaximized)DynamicMap.i.Minimize();
            if(!host&&!team.HoldFire)VcsTactical.FromMenu(team,TacticalTask.HoldFire);
            status="Waiting for normal hold-fire order and native vehicle report";
        }
        if(!contact)
        {
            if(!team.HoldFire||DynamicMap.mapMaximized)return;
            if(host&&!target)SpawnContact();
            if(me.HQ.trackingDatabase==null)return;
            if(!host&&!target)
            {
                foreach(var report in me.HQ.trackingDatabase.Values)
                    if(report!=null&&report.TryGetUnit(out var unit)&&unit is GroundVehicle&&unit&&!unit.disabled&&
                       NativeContacts.KnownEnemy(me.HQ,unit)&&(unit.transform.position-team.transform.position).sqrMagnitude<160*160)
                    {target=unit;break;}
            }
            if(!target||!NativeContacts.KnownEnemy(me.HQ,target)||!me.HQ.TryGetKnownPosition(target,out _))return;
            var member=team.Members[0];
            if(host)
            {
                var driver=VcsMotor.Driver(member);
                if(driver==null||!VcsRecon.Sighted(member,driver,target,out _))return;
            }
            else
            {
                if(!VcsView.Active||!VcsView.Camera)return;
                var direction=RocketFireControl.TargetPoint(target)-VcsView.Camera.transform.position;
                var angles=Quaternion.LookRotation(direction).eulerAngles;
                Vcs.Yaw=angles.y;Vcs.Pitch=Mathf.DeltaAngle(0,angles.x);
                if(Vector3.Angle(VcsView.Camera.transform.forward,direction)>.6f){aimSince=-1;return;}
                if(aimSince<0)aimSince=now;
                if(now-aimSince<.65f)return;
            }
            contact=true;status="Reported opposing truck under the soldier sight";
        }
        Require(target&&!target.disabled&&team.HoldFire&&NativeContacts.KnownEnemy(me.HQ,target),"Lost the real contact or hold-fire order");
        if(!host&&step.Value==5&&!focusSent)
        {
            command=4;
            try{VcsTactical.ShareSpot(team,target,RocketFireControl.TargetPoint(target).ToGlobalPosition());}
            finally{command=0;}
            Require(pending!=0,"No targeted ping sent");
            focusSent=true;
        }
        if(!host&&step.Value==6&&!focusRemoved)
        {
            Require(focused&&pending==0&&accepted==3,"Focus not yet confirmed");
            command=2;
            try{VcsTransport.RemoveTeamPing();}finally{command=0;}
            Require(pending!=0,"No focus clear request");
            focusRemoved=true;
        }
        if(count==0)
        {
            if(!focusSeen)return;
            Require(focused&&(host||focusRemoved)&&!VcsTransport.HasTeamPing,"Focus disappeared before owner clear");
            if(empty<0)empty=now;
            Require(lastPaint<=empty,"Cleared focus was redrawn");
            focusGone=now-empty>1.5f&&(host||accepted==4&&pending==0);
            if(step.Value==3)
            {
                Require(focusGone&&(!host||priority),"Incomplete focus sequence");
                complete=true;status="Target focus shown and cleared";
            }
            return;
        }
        Require(count==1&&empty<0,"Duplicate or revived focus");
        var mark=marks[0];
        Require(Field<uint>(mark,"Unit")==0&&Field<uint>(mark,"Net")==0&&
            Field<uint>(mark,"Team")==team.Vehicle.persistentID.Id&&Field<uint>(mark,"Owner")==caller.NetId&&
            Field<uint>(mark,"Target")==target.persistentID.Id&&Field<uint>(mark,"TargetNet")==target.NetId&&
            Field<bool>(mark,"Mine")==!host&&VcsTransport.HasTeamPing==!host,"Mismatched shared target or owner");
        point=Field<GlobalPosition>(mark,"Point");
        Require(me.HQ.trackingDatabase.TryGetValue(target.persistentID,out var known)&&known!=null&&
            (known.GetPosition()-point).sqrMagnitude<36,"Marker differs from the faction's own contact report");
        if(host)
        {
            var tactics=VcsSquadTactics.Find(team);
            priority=tactics!=null&&tactics.Active&&tactics.Target==target&&!tactics.Suppress;
            Require(priority,"No authoritative squad priority for the shared target");
        }
        if(!focusSeen)
        {
            focusSeen=true;opened=now;status="Projecting confirmed target";
            if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
        }
        if(DynamicMap.mapMaximized&&now-opened>.6f&&painted<0)
        {DynamicMap.i.SetZoomLevel(16);DynamicMap.i.SetMapTarget(point);}
        focused=painted>=0&&lastPaint-painted>1.5f&&(host||accepted>=3);
    }
}
