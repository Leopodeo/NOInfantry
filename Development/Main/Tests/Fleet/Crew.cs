using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using NuclearOption.SavedMission;
using UnityEngine;

// A private range. The fixture supplies inputs, reported aircraft and the end
// of one target's life. Shots, aim corrections and controls run in the mod.
public sealed partial class VcsPeerTest
{
    static readonly string[] AirKeys={"Linebreaker_SAM","SPAAG1","Truck2-LADS"};
    static bool pressSpace;
    static Vector2 lookStep;
    static float Motion(string input)=>synthetic?(input=="Mouse X"?lookStep.x:input=="Mouse Y"?lookStep.y:0):Input.GetAxisRaw(input);
    static GroundVehicle rangeVehicle;
    void InspectChannel(Aircraft target)
    {
        var monitor=Field<object>("monitor");
        var eye=AccessTools.Property(monitor.GetType(),"LensEye").GetValue(monitor) as Camera;
        var store=((Array)Get(Lease,"Mounts")).GetValue(Intent.Weapon);
        var w=(Weapon)Get(store,"Weapon");
        var strength=w.info.effectiveness;
        var point=eye?eye.WorldToViewportPoint(target.transform.position):default;
        bool eligible=(bool)Call("Report",Lease,target,null,null);
        int known=eye?VcsDatalink.MonitorContacts(hull,eye.transform.position).Count(p=>p.Unit==target):0;
        Logger.LogInfo($"CREW E {key} axis={Axis} channel={(eye?eye.transform.forward:default)} at {point} available={eligible} entry={known} shot={Intent.Weapon} AA={strength.antiAir} AM={strength.antiMissile} auto={Intent.AutoGun} source={Get(monitor,"source")}");
    }
    static void RecordMapPress(Vector2 __0)
    {
        if(!rangeVehicle||!VcsVehicle.Active||!rangeVehicle.NetworkHQ)return;
        var db=rangeVehicle.NetworkHQ.trackingDatabase;
        if(db==null)return;
        string row="";
        foreach(var report in db.Values)
        {
            if(report==null||!report.TryGetUnit(out var unit)||!unit||!(unit is Aircraft)||unit.HQ.Value==rangeVehicle.NetworkHQ)continue;
            var point=report.GetPosition().ToLocalPosition();
            var pos=(Vector2)Call("ToChart",point);
            row+=$" #{unit.persistentID.Id} off={unit.disabled} report={report.Observed()} map={pos} pix={Vector2.Distance(pos,__0):0.0}";
        }
        Debug.Log($"RANGE HIT {rangeVehicle.definition.jsonKey} {__0} selected={Selection.Count} current={Primary} {row}");
    }
    static readonly List<Unit> launches=new();
    static readonly List<Missile> recentRounds=new();
    static void SurveyMissile(Missile __result,Unit __4,Unit __5)
    {
        if(rangeVehicle&&__5==rangeVehicle&&__result&&__result.IsServer)
        {launches.Add(__4);recentRounds.Add(__result);}
    }
    int verified;
    static IList Selection=>Field<IList>("targets");
    static object Card=>Get(Lease,"Order");
    static Unit Primary=>Get(Card,"Track") as Unit;
    static bool TriggerIdle=>!Intent.Fire&&!(bool)Get(Lease,"Pulling")&&!Field<bool>("volleyActive");
    static string Signal=>Get(Lease,"Signal").ToString();
    static Vector3 Axis=>(Vector3)AccessTools.Property(Lease.GetType(),"Axis").GetValue(Lease);
    Aircraft[] airTargets=new Aircraft[2];
    float nextReport;

    void PlaceAircraft(int i,Vector3 position)
    {
        var sim=MissionManager.CurrentMission;
        var enemy=sim.airbases.Where(b=>b!=null&&b.Airbase).Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=pilot.HQ);
        var model=Encyclopedia.i.aircraft.First(d=>d.jsonKey=="UtilityHelo1");
        var load=new Loadout();
        foreach(var set in model.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets)load.WeaponSlots().Add(null);
        var target=Spawner.i.SpawnAircraft(null,model.unitPrefab,load,1,default(LiveryKey),position.ToGlobalPosition(),
            Quaternion.identity,Vector3.zero,null,enemy,"Gunnery range "+i,1,1);
        target.HQ.Value=enemy;
        target.rb.constraints=RigidbodyConstraints.FreezeAll;
        foreach(var t in target.GetComponentsInChildren<Turret>(true))t.enabled=false;
        Physics.SyncTransforms();
        airTargets[i]=target;
    }
    void RefreshContacts()
    {
        if(Time.time<nextReport)return;
        nextReport=Time.time+.08f;
        bool changed=false;
        foreach(var u in airTargets)
        {
            if(!u||u.disabled)continue;
            var info=new TrackingInfo(u);
            info.UpdateInfo(u.transform.position.ToGlobalPosition());info.lastSpottedTime=Time.timeSinceLevelLoad;
            pilot.HQ.trackingDatabase[u.persistentID]=info;changed=true;
        }
        if(changed)NativeContacts.Reset();
    }
    void TakeDown(int i)
    {
        var u=airTargets[i];airTargets[i]=null;
        if(!u)return;
        pilot.HQ.trackingDatabase.Remove(u.persistentID);
        if(!u.disabled)u.DisableUnit();
        NativeContacts.Reset();
    }

    IEnumerator Look(float yaw,float pitch,int duration=3)
    {
        lookStep=new Vector2(yaw,pitch*(Vcs.LookInverted?1:-1))/(Vcs.LookScale*duration);
        for(int i=0;i<duration;i++)yield return null;
        lookStep=default;yield return Pause(.1f,3);
    }
    IEnumerator TapOptic()
    {
        aim=true;yield return null;aim=false;yield return Pause(.3f,4);
    }
    IEnumerator WaitReady(float limit=12)
    {
        float end=Time.time+limit;
        string last="";
        while(Time.time<end)
        {
            string signal=Signal;
            if(signal!=last)Logger.LogInfo($"CREW {key} {stage} {signal} fire={Intent.Fire} target={Primary} shots={VcsVehicle.ShotCount} parked={Get(Lease,"ParkBrake")} velocity={hull.rb.linearVelocity}");
            last=signal;
            if(signal=="Ready")yield break;
            yield return null;
        }
        Require(false,"Not ready "+Signal+" "+Vcs.Notice);
    }
    // The test changes the reported speed for synchronous eligibility
    // checks only. The physical aircraft, weapon and shot remain native.
    void CheckAirGate(Aircraft target,bool missile)
    {
        var mount=Get(Lease,"Operated");
        var weapon=(Weapon)Get(mount,"Weapon");
        Require((missile?weapon is MissileLauncher:weapon is Gun)&&Primary==target&&TriggerIdle,
            "Wrong selected store, lost track or uncommanded fire");
        Require(!(bool)Call("Report",Lease,plane,null,mount),"Friendly aircraft accepted");
        var original=weapon.info.targetRequirements;
        var limits=(TargetRequirements)Call("TrackLimits",Lease,mount,target);
        var speed=target.speed;
        try
        {
            if(limits.maxSpeed<=0)limits.maxSpeed=50;
            target.speed=Mathf.Max(230,limits.maxSpeed+25);
            float range=Vector3.Distance(target.transform.position,hull.transform.position);
            Require((VehicleSignal)Call("TrackEnvelope",limits,target,range)==VehicleSignal.Ready,
                "AI target speed still blocks the operator");
            Require((VehicleSignal)Call("AssessOrder",Lease,mount)==VehicleSignal.Ready,
                "Air designation lost its fire permit above AI speed");
            if(missile)Require((bool)Call("TrackContact",Lease,target,0f),"Free seeker rejected reported aircraft");
            Logger.LogInfo($"AIR LOCK {weapon.info.shortName} gate speed={target.speed} AI speed={original.maxSpeed} AGL={target.radarAlt}");
        }
        finally{target.speed=speed;}
        var after=weapon.info.targetRequirements;
        Require(original.minAltitude==after.minAltitude&&original.maxAltitude==after.maxAltitude&&
            original.maxSpeed==after.maxSpeed,"Player gate changed the shared stock store");
    }

    IEnumerator AirLock()
    {
        stage="MBT aircraft lock";synthetic=true;pixel=new Vector3(-50,-50);
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"MBT gunner");
        yield return Pause(.65f,6);
        if(Intent.AutoGun)yield return Pulse(KeyCode.G);
        yield return TapOptic();
        Require(VcsVehicle.OpticActive&&Intent.Weapon==0&&TriggerIdle,"No MBT cannon sight");
        rangeVehicle=hull;launches.Clear();recentRounds.Clear();
        for(int i=0;i<2;i++)
        {
            stage=i==0?"E, cannon to ATGM":"E, cannon fire";
            var eye=VcsView.Camera.transform;
            float gain=.84f/Field<float>("currentPower");
            yield return Look((i==0?0:24)/gain,Mathf.DeltaAngle(eye.eulerAngles.x,-5f)/gain);
            yield return Pause(.48f);
            Require(eye.forward.y>.04f&&eye.forward.y<.2f,"Sight outside aircraft corridor");
            PlaceAircraft(i,eye.position+eye.forward*1280);
            var target=airTargets[i];
            yield return Pause(.58f);
            yield return Pulse(KeyCode.E);
            Require(Primary==target&&Selection.Count==1&&TriggerIdle,"E rejected reported aircraft");
            yield return WaitReady();
            CheckAirGate(target,false);
            if(i==0)
            {
                yield return Pulse(KeyCode.Alpha2);
                yield return Pause(.3f);
                Require(Intent.Weapon==1&&Primary==target&&TriggerIdle,"ATGM lost the cannon's air track");
                yield return WaitReady();
                CheckAirGate(target,true);
            }
            var weapon=(Weapon)Get(Get(Lease,"Operated"),"Weapon");
            int before=weapon.GetAmmoTotal();
            Require(VcsVehicle.ShotCount==i&&before>0,"Uncommanded shot or no ammo");
            liveWindow=true;pressSpace=true;
            yield return Until(()=>VcsVehicle.ShotCount>i,"native shot on aircraft",6f);
            pressSpace=false;yield return Pause(.35f);
            fired=VcsVehicle.ShotCount;
            Require(fired==i+1&&weapon.GetAmmoTotal()==before-1&&TriggerIdle,"Wrong ammunition debit or held trigger");
            if(i==0)
            {
                Require(launches.Count==1&&launches[0]==target,"Native missile had the wrong target");
                yield return Until(()=>!recentRounds[0]||recentRounds[0].disabled,"missile flight",38f);
            }
            TakeDown(i);
            yield return Until(()=>Card==null&&Selection.Count==0&&TriggerIdle,"dead track release");
            if(i==0){yield return Pulse(KeyCode.Alpha1);yield return Pause(.4f);}
        }
        yield return Pause(5.5f);
        Require(VcsVehicle.ShotCount==2&&TriggerIdle,"Late shot");
        rangeVehicle=null;ReleaseSeat();liveWindow=synthetic=false;verified++;
    }

    IEnumerator BrokenTracks(Sample sample)
    {
        stage="Four reported aircraft";synthetic=true;pixel=new Vector3(-50,-50);
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"crew occupied");
        yield return Pause(.54f,5);
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"panel");
        if(!Operator){Key(6);yield return Pause(.2f);}
        Require(Operator&&!Intent.AutoGun&&TriggerIdle,"SAM desk");
        rangeVehicle=hull;launches.Clear();airTargets=new Aircraft[4];
        var at=hull.transform.position+hull.transform.forward*2900f+Vector3.up*680f;
        for(int i=0;i<4;i++)PlaceAircraft(i,at+hull.transform.right*((i-1.5f)*610f));
        yield return Pause(.62f);
        foreach(var aircraft in airTargets)
        {
            var p=MapPixel((Vector2)Call("ToChart",aircraft.transform.position));
            yield return Gesture(p,p);
        }
        Require(Primary==airTargets[0]&&Selection.Count==4&&TriggerIdle&&VcsVehicle.ShotCount==0,"Four marks must not fire without input");
        yield return WaitReady();
        stage="Second contact lost";liveWindow=true;
        var ids=airTargets.Select(u=>u.persistentID.Id).ToArray();
        pressSpace=true;yield return Until(()=>launches.Count>0,"first",4);
        TakeDown(1);
        yield return Until(()=>!Field<bool>("volleyActive"),"three confirmed releases",36);
        yield return Pause(.86f);
        Logger.LogInfo($"BREAK native shots={launches.Count} ids={string.Join(",",launches.Select(u=>u.persistentID.Id))} marks={Selection.Count} fire={Intent.Fire} reason={Vcs.Notice}");
        Require(launches.Count==3&&launches[0].persistentID.Id==ids[0]&&launches[1].persistentID.Id==ids[2]&&
            launches[2].persistentID.Id==ids[3]&&VcsVehicle.ShotCount==3&&TriggerIdle,"Lost contact blocked others or fired twice");
        Require(Field<IDictionary>("rippleMarks").Count>=3&&Vcs.Notice.Contains("3 FIRED"),"Missing native launch receipts");
        yield return Capture(null,'C',"Confirmed");
        pressSpace=false;yield return Pause(.15f);
        yield return Pulse(KeyCode.X);
        Require(Field<IDictionary>("rippleMarks").Count==0,"Stale map receipts");
        Require(TriggerIdle&&Selection.Count==0&&Card==null,"Clear left a live trigger or track");
        for(int i=0;i<airTargets.Length;i++)TakeDown(i);
        stage="Abort held press";
        at=hull.transform.position+hull.transform.forward*1850f+Vector3.up*560f;
        PlaceAircraft(0,at);PlaceAircraft(1,at+hull.transform.right*1120f);
        yield return Pause(.7f);
        for(int i=0;i<2;i++)
        {
            var p=MapPixel((Vector2)Call("ToChart",airTargets[i].transform.position));
            yield return Gesture(p,p);
        }
        Require(Selection.Count==2&&Primary==airTargets[0]&&TriggerIdle,"New marks missing or firing early");
        yield return WaitReady();
        pressSpace=true;yield return Until(()=>launches.Count==4,"start second volley",5);
        yield return Pulse(KeyCode.X);yield return Pause(1.45f);
        Logger.LogInfo($"BREAK cancelled shots={launches.Count} selected={Selection.Count} fire={Intent.Fire} reason={Vcs.Notice}");
        Require(launches.Count==4&&VcsVehicle.ShotCount==4&&TriggerIdle&&
            !Field<bool>("volleyActive")&&Selection.Count==2,"X did not stop held trigger");
        Require(Vcs.Notice.Contains("1 FIRED")&&Vcs.Notice.Contains("CANCELLED"),"Cancel receipt omitted confirmed round");
        yield return Pause(.65f);
        Require(TriggerIdle&&launches.Count==4,"Held trigger restarted a cancelled salvo");
        pressSpace=false;yield return Pause(.15f);
        yield return Pulse(KeyCode.X);
        rangeVehicle=null;
        TakeDown(0);TakeDown(1);
        ReleaseSeat();yield return Pause(.15f);
        synthetic=liveWindow=false;verified++;
    }
    IEnumerator CrewViews(Sample sample)
    {
        stage="Live seat";synthetic=true;pixel=new Vector3(-50,-50);
        bool sam=key=="Linebreaker_SAM",laser=key=="Truck2-LADS";
        var role=laser?VehicleSeat.Commander:VehicleSeat.Gunner;
        VcsVehicle.Take(hull,role);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==role&&VcsView.Camera,"crew occupied");
        yield return Pause(.56f,6);
        if(Intent.AutoGun&&!laser)yield return Pulse(KeyCode.G);
        Require((laser||!Intent.AutoGun)&&TriggerIdle&&Selection.Count==0&&Card==null,"Wrong initial gunner state");
        float deployAt=Time.time;
        if(laser)
        {
            yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"focus");
            yield return Pause(.24f);
            if(!Operator){Key(6);yield return Pause(.22f);}
            Require(Operator&&Intent.AutoGun&&(bool)Get(Lease,"ParkBrake")&&Intent.Brake,"FCS did not set PARK");
            yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"cab");
        }
        stage="Free look";
        yield return Pulse(KeyCode.V);yield return Until(()=>VcsVehicle.TurretActive,"V");
        Vector3 before=Axis;
        yield return Look(27,-13);
        Require(Vector3.Angle(before,Axis)<.15f&&Vector3.Angle(before,VcsView.Camera.transform.forward)>21&&!Intent.Fire,"V moved turret");
        if(sam)yield return Capture(sample,'C',"Observe");
        var gun=(Turret)Get(Get(Lease,"Selected"),"Turret");
        var muzzle=(Transform)Get(Get(Lease,"Selected"),"Muzzle");
        bool folded=(bool)Get(gun,"stowed");
        Logger.LogInfo($"SLEW {key} deploy={Time.time-deployAt:0.00}s folded={folded} signal={Signal} enabled={gun.enabled} before={before} muzzle={muzzle.forward}");
        if(laser&&folded)
        {
            Require(Signal=="Deploying"&&(string)Call("Indicator",Lease)=="DEPLOYING","Stowed LADS gave no setup feedback");
            holdClick=true;yield return Pause(.12f,4);
            Require(!Intent.AutoGun&&!Intent.Fire&&Vector3.Angle(before,Axis)>22,"LADS did not accept the manual request during setup");
            if(modeId==12)
            {
                // In the independent laser case release early, before the mast
                // has risen. The old aim must not be replayed after deployment.
                holdClick=false;yield return Pause(.12f,4);
                Require((bool)Get(Lease,"HoldBearing"),"No stop token after releasing the folded mount");
            }
            yield return Until(()=>!(bool)Get(gun,"stowed")&&gun.enabled,"native LADS deployment",12);
            yield return Pause(.20f,4);
            Logger.LogInfo($"SLEW {key} raised in {Time.time-deployAt:0.00}s held={holdClick} signal={Signal} axis={Axis} muzzle={muzzle.forward}");
            if(modeId==12)
            {
                Vector3 released=muzzle.forward;
                yield return Pause(.41f,9);
                Require(Vector3.Angle(muzzle.forward,released)<1f&&Vector3.Angle(muzzle.forward,Axis)<1.5f&&
                    Vector3.Angle(muzzle.forward,VcsView.Camera.transform.forward)>12f&&!Intent.AutoGun,"Unfold replayed released drag");
                before=Axis;
            }
        }
        // Keep the original time limit and angle on the live actuator.
        holdClick=true;yield return Pause(1.05f,9);holdClick=false;yield return Pause(.1f);
        float turn=Vector3.Angle(before,Axis),error=Vector3.Angle(muzzle.forward,Axis);
        Logger.LogInfo($"SLEW {key} turn={turn:0.00} residual={error:0.00} enabled={gun.enabled} auto={Intent.AutoGun} signal={Signal} stop={Get(Lease,"HoldBearing")}");
        Require(!Intent.Fire&&!Intent.AutoGun&&turn>22,"LMB did not slew");
        Require(error<1.6f&&(bool)Get(Lease,"HoldBearing"),"Physical mount did not stop on release");
        before=Axis;
        yield return Look(-16,4);
        Require(Vector3.Angle(before,Axis)<.15f&&Vector3.Angle(before,VcsView.Camera.transform.forward)>10,"V moved after release");
        yield return Pulse(KeyCode.V);yield return Until(()=>Field<bool>("seatVisible"),"cab");
        stage="Cab zoom";
        yield return Zoom(3);yield return Until(()=>VcsView.Camera.fieldOfView<55,"cab zoom");
        var head=Field<Vector2>("head");before=Axis;
        holdClick=true;
        yield return Look(-23,-2);yield return Pause(.8f,6);
        holdClick=false;yield return Pause(.15f);
        Require(Vector3.Angle(before,Axis)>10&&Vector2.Distance(head,Field<Vector2>("head"))<.15f&&!Intent.Fire,"Cab moved head instead of gun");
        Require(Axis.y>.11f&&Axis.y<.45f,"Test angle "+Axis);
        rangeVehicle=hull;launches.Clear();
        var eye=VcsView.Camera;
        // Keep the third vehicle's targets clear of disabled aircraft left
        // by the two preceding exercises on the same live range.
        var point=hull.transform.position+Axis*(sam?1850:laser?1400:1080);
        PlaceAircraft(0,point);
        PlaceAircraft(1,point+hull.transform.right*480+Vector3.up*55);
        yield return Pause(.62f);
        stage="Cab E";
        InspectChannel(airTargets[0]);
        yield return Pulse(KeyCode.E);yield return Pause(.25f);
        Require(Primary==airTargets[0]&&Card!=null&&Selection.Count==1&&TriggerIdle,"Cab E "+Vcs.Notice+" signal "+Signal);
        if(sam)yield return Capture(sample,'C',"Monitor");
        yield return Pulse(KeyCode.X);
        Require(Card==null&&Selection.Count==0,"X failed");
        yield return Zoom(-3);
        stage="Optic E";
        yield return TapOptic();
        Require(VcsVehicle.OpticActive,"Optic did not open");
        yield return Pulse(KeyCode.E);
        Require(Primary==airTargets[0]&&Selection.Count==1&&TriggerIdle,"E missing track "+Vcs.Notice);
        yield return WaitReady();
        Require(TriggerIdle&&Card!=null&&VcsVehicle.ShotCount==0,"Lock fired in the sight");
        if(sam)yield return Capture(sample,'C',"Track");
        yield return Look(88,-2);
        Require(Primary==airTargets[0]&&Field<bool>("sightBrowsing")&&Vector3.Angle(Axis,eye.transform.forward)>50,"Panning broke track");
        if(!sam)
        {
            float angle=Vector3.Angle(before=Axis,eye.transform.forward);
            var first=airTargets[0].transform.position;
            var right=hull.transform.right;
            airTargets[0].rb.constraints=RigidbodyConstraints.FreezeRotation|RigidbodyConstraints.FreezePositionY;
            float begin=Time.time,peakLead=0;
            // A gentle speed ramp avoids killing the test pilot with G forces.
            while(Time.time-begin<5.2f)
            {
                var q=airTargets[0];
                Require(q&&!q.disabled,"Aircraft lost during crossing");
                float phase=(Time.time-begin)/5.2f;
                q.rb.linearVelocity=right*(43*Mathf.Sin(phase*Mathf.PI));
                var direction=(q.transform.position-hull.transform.position).normalized;
                float lead=Vector3.SignedAngle(direction,Axis,Vector3.up);
                if(phase>.35f&&phase<.65f)peakLead=Mathf.Max(peakLead,lead);
                yield return null;
            }
            Logger.LogInfo($"CREW lateral lead {key} {peakLead:0.00} degrees");
            if(!laser)Require(peakLead>.55f,"No measurable lateral gun lead");
            airTargets[0].rb.linearVelocity=Vector3.zero;
            airTargets[0].rb.constraints=RigidbodyConstraints.FreezeAll;
            yield return Pause(1.05f,4);
            var expected=(airTargets[0].transform.position-hull.transform.position).normalized;
            pilot.HQ.TryGetKnownPosition(airTargets[0],out var report);
            Logger.LogInfo($"CREW PAN {key} motion={(airTargets[0].transform.position-first).magnitude:0.00} reported={(report.ToLocalPosition()-first).magnitude:0.00} angle={angle:0.00} on={Primary==airTargets[0]} requested={Vector3.Angle(before,expected):0.00} turned={Vector3.Angle(before,Axis):0.00} error={Vector3.Angle(Axis,expected):0.00} signal={Signal}");
            Require(Primary==airTargets[0]&&Vector3.Angle(before,Axis)>2.1f&&angle>50&&Vector3.Angle(Axis,expected)<1.9f,"Stopped tracking during look-away");
        }
        yield return Pulse(KeyCode.Home);yield return Pause(.18f);
        Require(Primary==airTargets[0]&&Field<bool>("sightBrowsing")&&Vector3.Angle(Axis,eye.transform.forward)<.8f,"No recenter");
        yield return TapOptic();
        stage="Multi pick";
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"focus FCS");
        yield return Pause(.26f);
        if(!Operator){Key(6);yield return Pause(.22f);}
        Require(Operator&&!Field<bool>("filterTracks")&&!Field<bool>("missilePicture")&&!Field<bool>("localPicture"),"Initial picture is not ALL");
        Require(Primary==airTargets[0]&&Card!=null&&TriggerIdle&&Selection.Count==1,"Lost mark or fired on returning to glass");
        yield return WaitReady();
        Require(TriggerIdle&&VcsVehicle.ShotCount==0,"READY caused a shot on the panel");
        foreach(var u in airTargets)
        {
            Require(u&&!u.disabled,"Target destroyed before click");
            Logger.LogInfo($"CREW Plot {key} {u} OK={Call("Report",Lease,u,null,null)} actual={Call("ToChart",u.transform.position)}");
        }
        var p=MapPixel((Vector2)Call("ToChart",airTargets[1].transform.position));
        yield return Gesture(p,p);
        Require(Selection.Count==2&&Primary==airTargets[0]&&TriggerIdle,"FCS add second "+Vcs.Notice+" count "+Selection.Count);
        yield return Gesture(p,p);
        Require(Selection.Count==1&&Primary==airTargets[0]&&TriggerIdle,"FCS deselect");
        yield return Gesture(p,p);
        Require(Selection.Count==2&&Primary==airTargets[0]&&TriggerIdle,"FCS reselect");
        yield return WaitReady();
        yield return Capture(sample,'C',"Selected");
        liveWindow=true;
        if(sam)
        {
            stage="SAM one press";
            pressSpace=true;yield return null;pressSpace=false;
            yield return Until(()=>!Field<bool>("volleyActive")&&VcsVehicle.ShotCount>=2,"two releases "+Signal,22);
            yield return Pause(.85f);
            Logger.LogInfo($"CREW missile targets {string.Join(" + ",launches.Select(u=>u?u.name:"gone"))} shots {VcsVehicle.ShotCount}");
            Require(launches.Count==2&&launches[0]==airTargets[0]&&launches[1]==airTargets[1]&&VcsVehicle.ShotCount==2&&TriggerIdle,"Wrong native launches");
            yield return Capture(sample,'C',"Fired");
        }
        else
        {
            stage="Cab Space";
            yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"cab");
            pressSpace=true;
            yield return Until(()=>Intent.Fire&&(bool)Get(Lease,"Pulling"),"Crew firing "+Signal);
            yield return Pause(.13f);
            Require(laser||VcsVehicle.ShotCount>0,"No gun shots");
            TakeDown(0);
            yield return Until(()=>Primary==airTargets[1],"move to next target");
            yield return WaitReady();
            yield return Until(()=>Intent.Fire&&(bool)Get(Lease,"Pulling"),"Crew continued shooting "+Signal);
            pressSpace=false;yield return Pause(.27f);
            Require(TriggerIdle&&Card!=null&&Selection.Count==1,"Lost mark or held the trigger on Space release");
            if(laser)Require((bool)Get(Lease,"ParkBrake")&&Intent.Brake&&hull.rb.linearVelocity.magnitude<1,"Laser truck moved");
            yield return Capture(sample,'C',"Second");
        }
        yield return Pulse(KeyCode.X);
        Require(Selection.Count==0&&Card==null&&TriggerIdle,"CLEAR did not release firing state");
        Logger.LogInfo($"CREW PASS {key} V, seated slew, E, off-axis, multi, Space, restore, count={VcsVehicle.ShotCount} launches={launches.Count} parked={Get(Lease,"ParkBrake")}");
        rangeVehicle=null;TakeDown(0);TakeDown(1);
        yield return Pause(.1f);
        ReleaseSeat();yield return Pause(.1f);synthetic=liveWindow=false;
        verified++;
    }

    IEnumerator Cameras(Sample sample)
    {
        bool armed=((Array)Call("WeaponsOn",hull)).Length>0;
        var role=armed?VehicleSeat.Gunner:VehicleSeat.Driver;
        stage="Camera";synthetic=true;pixel=new Vector3(-50,-50);
        VcsVehicle.Take(hull,role);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==role&&VcsView.Camera,"camera test");
        yield return Pause(.36f,5);
        yield return Pulse(KeyCode.V);yield return Until(()=>VcsVehicle.TurretActive,"view");
        yield return Pause(.12f,2);
        var camera=VcsView.Camera.transform;
        var start=hull.transform.InverseTransformPoint(camera.position);
        if(armed)
        {
            var before=Axis;
            yield return Look(-54,5);
            Require(Vector3.Angle(before,Axis)<.15f&&Vector3.Angle(before,camera.forward)>40,"Orbit steered the gun");
            yield return Look(54,-5);
            yield return Capture(sample,'C',"V");
            yield return TapOptic();yield return Until(()=>VcsVehicle.OpticActive,"scope");
            var scoped=hull.transform.InverseTransformPoint(camera.position);
            yield return Look(6,-25);
            var p=hull.transform.InverseTransformPoint(camera.position);
            Require(Vector3.Distance(scoped,p)<.65f,"Camera followed elevation "+scoped+" -> "+p);
            yield return Look(-6,25);
            yield return Capture(sample,'C',"Gun");
            Logger.LogInfo($"CAMERA {key} V={start} optic={scoped} delta={Vector3.Distance(scoped,p)}");
        }
        else
        {
            yield return Capture(sample,'D',"V");
            Logger.LogInfo($"CAMERA {key} driver={start}");
        }
        ReleaseSeat();yield return Pause(.1f);synthetic=false;
        verified++;
    }
}
