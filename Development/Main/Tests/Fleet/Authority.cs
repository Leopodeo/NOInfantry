using System;
using System.Collections;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

public sealed partial class VcsPeerTest
{
    static Vector3 PhysicalGun
    {
        get
        {
            var m=((Array)Get(Lease,"Mounts")).GetValue(Intent.Weapon);
            var el=Get(m,"Elevation") as Transform;
            return (el?el:(Transform)Get(m,"Muzzle")).forward;
        }
    }
    IEnumerator LookAtVehicle(int index)
    {
        var eye=VcsView.Camera.transform;
        var d=contactsOnRange[index].transform.position-eye.position;
        var angle=Quaternion.LookRotation(d).eulerAngles;
        var a=eye.rotation.eulerAngles;
        float gain=.84f/Field<float>("currentPower");
        yield return Look(Mathf.DeltaAngle(a.y,angle.y)/gain,Mathf.DeltaAngle(a.x,angle.x)/gain);
        Require(Vector3.Angle(eye.forward,d)<.5f,"Test ray missed truck "+index+" by "+Vector3.Angle(eye.forward,d));
    }

    IEnumerator GroundDesignation()
    {
        stage="Scope ground selection";
        yield return TapOptic();
        Require(VcsVehicle.OpticActive&&Intent.Weapon==0,"No MBT cannon sight");
        // Find an open patch of physical ground from the actual optic. Do
        // not create a dummy unit or a prearranged fire-control solution.
        var eye=VcsView.Camera.transform;
        var origin=((Transform)Get(Get(Lease,"Selected"),"Muzzle")).position;
        var limits=((Weapon)Get(Get(Lease,"Selected"),"Weapon")).info.targetRequirements;
        Vector3 direction=default;
        for(int i=0;i<48;i++)
        {
            var ray=Quaternion.Euler(.65f+(i%3)*.35f,eye.eulerAngles.y+(i/3)*22.5f,0)*Vector3.forward;
            if(!Physics.Raycast(eye.position,ray,out var hit,1800f,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                hit.distance<Mathf.Max(65f,limits.minRange+15f)||hit.distance>limits.maxRange-15f||
                hit.normal.y<.85f||!ShotPath.Segment(origin,hit.point+Vector3.up*.25f,hull,null))continue;
            direction=ray;break;
        }
        Require(direction!=default,"No clear ground lane");
        float gain=.84f/Field<float>("currentPower");
        var rot=Quaternion.LookRotation(direction).eulerAngles;
        yield return Look(Mathf.DeltaAngle(eye.eulerAngles.y,rot.y)/gain,Mathf.DeltaAngle(eye.eulerAngles.x,rot.x)/gain);
        var heldView=eye.forward;
        // The hull-mounted aperture moves during traverse. Compare against
        // the frame at the actual selection edge, not the pre-slew ray.
        Require(Physics.Raycast(eye.position,heldView,out var visible,limits.maxRange,
            PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore),"No ground beneath live optic");
        var point=visible.point;
        Logger.LogInfo($"AUTHORITY POINT eye={eye.position} mark={point} range={visible.distance:0.0}");
        yield return Pulse(KeyCode.R);
        Require(Card!=null&&(uint)Get(Card,"Contact")==0&&Selection.Count==0&&
            Vector3.Angle(heldView,eye.forward)<.15f,"R did not place a camera-independent ground point");
        var ground=(GlobalPosition)Get(Card,"Mark");
        Require(Vector3.Distance(ground.ToLocalPosition(),point)<4,"Ground mark missed the visible surface");
        yield return WaitReady(12);
        yield return Look(28/gain,0);
        Require(Vector3.Angle(heldView,eye.forward)>15&&Vector3.Distance(((GlobalPosition)Get(Card,"Mark")).ToLocalPosition(),point)<4,
            "Looking away moved the ground mark");
        int first=VcsVehicle.ShotCount;
        liveWindow=true;pressSpace=true;
        yield return Until(()=>VcsVehicle.ShotCount>first,"native cannon fired on ground",8);
        pressSpace=false;yield return Pause(.25f);
        fired=VcsVehicle.ShotCount-first;
        Require(fired==1&&!Intent.Fire&&Card!=null&&!Primary,"Ground trigger fired more than once or acquired a unit");
        yield return Pulse(KeyCode.X);
        Require(Card==null,"Could not clear point");
        yield return Look(-28/gain,0);yield return TapOptic();yield return Until(()=>Field<bool>("seatVisible"),"ground cab");
        stage="Cab ground selection";
        holdClick=true;yield return Look(0,0);yield return Pause(.34f,5);
        yield return Pulse(KeyCode.V);
        Require(SavedRange>0&&(bool)Get(Lease,"CabCapture")&&Field<bool>("inside")&&!VcsVehicle.OpticActive,
            "Cab V changed view or missed live sight");
        yield return Pulse(KeyCode.R);
        Require(Card!=null&&(uint)Get(Card,"Contact")==0&&TriggerIdle,"Cab point moved the trigger");
        var pinned=Card;
        yield return Look(14,0);
        Require(Card==pinned&&(bool)Get(Lease,"CabCapture")&&!Intent.Fire,"Held drag dropped a newly selected point");
        holdClick=false;yield return Pause(.15f);
        yield return Pulse(KeyCode.X);
        stage="FCS ground selection";
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"point FCS");
        if(!Operator){Key(6);yield return Pause(.2f);}
        Require(Operator,"No FCS chart");
        var clickAt=MapPixel((Vector2)Call("ToChart",ground.ToLocalPosition()));
        yield return Gesture(clickAt,clickAt);
        Require(Card!=null&&(uint)Get(Card,"Contact")==0&&Selection.Count==0&&!Intent.Fire&&
            Vector3.Distance(((GlobalPosition)Get(Card,"Mark")).ToLocalPosition(),ground.ToLocalPosition())<12,
            "Chart point was ignored, moved or became a unit");
        yield return Pulse(KeyCode.X);yield return Pulse(KeyCode.F);
        yield return Until(()=>Relaxed,"leave FCS");
        Require(Card==null&&VcsVehicle.ShotCount==first+1,"Uncommanded ground fire");
        Logger.LogInfo($"AUTHORITY POINT PASS scope / cab / chart, range {SavedRange} m, shots {fired}");
    }

    IEnumerator AuthorityRange(Sample sample)
    {
        stage="Auto and V";
        Require(VcsVehicle.Seat==VehicleSeat.Gunner&&Intent.Weapon==0,"Start in MBT1 gun");
        yield return Pulse(KeyCode.G);
        Require(Intent.AutoGun,"Auto unavailable in gunner seat");
        yield return Pulse(KeyCode.V);yield return Until(()=>VcsVehicle.TurretActive,"roof");
        yield return Pulse(KeyCode.N);
        Require(CrewNightVision.Active,"Night vision did not engage at V");
        var nose=VcsView.Camera.transform;
        var start=PhysicalGun;
        yield return Look(96,-3);
        holdClick=true;yield return Pause(.27f,4);
        Logger.LogInfo($"AUTHORITY takeover Auto={Intent.AutoGun} Fire={Intent.Fire} sensor={VcsVehicle.OutsideSensor} night={CrewNightVision.Active} drag={Field<bool>("safe")} moving={Get(Lease,"OngoingSlew")} overlay={Overlay} click={holdClick} roof={VcsVehicle.TurretActive} weapons={Get(Lease,"Weapons")}");
        Require(!Intent.AutoGun&&!Intent.Fire&&VcsVehicle.OutsideSensor&&!CrewNightVision.Active,"V failed manual takeover");
        yield return Pulse(KeyCode.N);
        Require(VcsVehicle.OpticThermal&&!CrewNightVision.Active,"Thermal or goggles conflict");
        var fov=VcsView.Camera.fieldOfView;
        yield return Zoom(1);
        Require(VcsVehicle.OpticZoom==2&&VcsView.Camera.fieldOfView<fov-9,"V zoom failed");
        float turned=Vector3.Angle(start,PhysicalGun);
        holdClick=false;yield return Pause(.11f);
        var stopped=PhysicalGun;
        yield return Pause(.74f);
        float creep=Vector3.Angle(stopped,PhysicalGun),remaining=Vector3.Angle(PhysicalGun,nose.forward);
        Logger.LogInfo($"AUTHORITY V turned={turned:0.00} creep={creep:0.00} untraversed={remaining:0.00} hold={Get(Lease,"HoldBearing")} AI={Intent.AutoGun} yaw={Intent.Azimuth:0.00}");
        Require(turned>13&&creep<1&&remaining>10&&!Intent.AutoGun&&!Intent.Fire&&CrewNightVision.Active,"V drift, continued slew or automatic takeover after release");
        yield return Capture(sample,'C',"HoldV");
        yield return Pulse(KeyCode.N);
        Require(!CrewNightVision.Active&&VcsVehicle.OpticThermal,"Night vision and sensor memory");
        holdClick=true;yield return Pause(.12f);
        yield return Pulse(KeyCode.Tab);
        Require(Intent.Weapon==1&&VcsVehicle.Seat==VehicleSeat.Gunner,"Tab on roof changed the crew");
        holdClick=false;yield return Pause(.25f);
        yield return Pulse(KeyCode.C);
        Require(VcsVehicle.ExteriorActive,"C did not start chase");
        yield return Pulse(KeyCode.C);
        Require(VcsVehicle.TurretActive,"Second C lost roof");
        yield return Pulse(KeyCode.V);yield return Until(()=>Field<bool>("seatVisible"),"cab");
        stage="Station switches";
        yield return Pause(.35f);
        var head=Field<Vector2>("head");
        holdClick=true;yield return Look(-6,0);
        var beforeDrag=Axis;
        yield return Look(18,0);
        Require((bool)Get(Lease,"CabCapture")&&!Intent.Fire&&
            Vector3.Angle(beforeDrag,Axis)>3&&Vector2.Distance(head,Field<Vector2>("head"))<.1f,
            "Dragging the turret moved the head");
        yield return Pulse(KeyCode.Tab);
        var switched=Axis;
        yield return Look(-19,0);
        Require((bool)Get(Lease,"CabCapture")&&!Intent.Fire&&
            Vector3.Angle(switched,Axis)>3&&Vector2.Distance(head,Field<Vector2>("head"))<.1f,
            "Tab interrupted held turret control");
        yield return Pause(.18f);
        var heldAxis=Axis;
        yield return Look(16,0);
        Require(TriggerIdle&&Vector3.Angle(heldAxis,Axis)>3&&
            Vector2.Distance(head,Field<Vector2>("head"))<.1f,"Held drag was interrupted after a store change");
        holdClick=false;yield return Pause(.26f);
        Require(!(bool)Get(Lease,"CabCapture")&&(bool)Get(Lease,"HoldBearing"),"No physical stop on release");
        Logger.LogInfo("AUTHORITY cabin hold survived a store switch and a pause without head movement or firing");
        Require(Intent.Weapon==2&&VcsVehicle.Seat==VehicleSeat.Gunner,"Tab during cabin drag changed crew");
        yield return TapOptic();
        Require(VcsVehicle.OpticActive&&VcsVehicle.OpticThermal&&VcsVehicle.OpticZoom==2,"Scope lost shared settings");
        yield return Pulse(KeyCode.Tab);
        Require(Intent.Weapon==0&&VcsVehicle.Seat==VehicleSeat.Gunner,"Tab in optic changed crew");
        yield return Zoom(-1);
        yield return Pulse(KeyCode.N);
        yield return Pulse(KeyCode.G);
        Require(Intent.AutoGun,"Auto not selectable in scope");
        stage="E lock and manual takeover";
        yield return LookAtVehicle(0);
        var gaze=nose.forward;
        yield return Pulse(KeyCode.E);yield return Pause(.4f);
        Require(!Intent.AutoGun&&Primary==contactsOnRange[0]&&Selection.Count==1&&
            Vector3.Angle(gaze,nose.forward)<.12f,"E did not take over from auto or camera jumped");
        yield return Pulse(KeyCode.E);
        Require(!Primary&&Card==null&&Selection.Count==0&&!Intent.AutoGun,"Same target did not clear");
        yield return Pulse(KeyCode.E);
        Require(Primary==contactsOnRange[0],"Did not relock");
        yield return LookAtVehicle(1);
        gaze=nose.forward;
        yield return Pulse(KeyCode.E);
        Require(Primary==contactsOnRange[1]&&Selection.Count==1,"E failed to transfer");
        yield return Pause(1.05f);
        Require(Vector3.Angle(gaze,nose.forward)<.12f,"Lock rotated the camera");
        yield return Look(111,0);
        Require(Primary==contactsOnRange[1]&&Vector3.Angle(gaze,nose.forward)>82,"Look-away discarded lock");
        yield return Pulse(KeyCode.E);
        Require(Card==null&&Selection.Count==0&&!Intent.AutoGun,"Empty off-screen E failed");
        yield return LookAtVehicle(0);
        yield return Pulse(KeyCode.E);yield return Pause(.75f);
        Require(Primary==contactsOnRange[0],"E did not engage before target destruction");
        yield return Capture(sample,'C',"Marked");
        stage="MBT destroy and recover";
        gaze=nose.forward;
        var killed=contactsOnRange[0];
        pilot.HQ.trackingDatabase.Remove(killed.persistentID);
        killed.DisableUnit();
        NativeContacts.Reset();
        yield return Until(()=>Card==null&&Selection.Count==0,"killed contact cleared",3);
        yield return Pause(.18f);
        Require(Vector3.Angle(gaze,nose.forward)<.12f,"Sight snapped to former target");
        start=PhysicalGun;
        yield return Look(32,-3);yield return Pause(.95f);
        float slew=Vector3.Angle(start,PhysicalGun);
        Logger.LogInfo($"AUTHORITY MBT after kill physical={slew:0.00} commanded={Vector3.Angle(start,Axis):0.00} aim={Vector3.Angle(PhysicalGun,nose.forward):0.00} cleared={Card==null}");
        Require(slew>19&&!Intent.Fire&&!Intent.AutoGun,"Turret stuck after destruction");
        // Exercise the state left behind by a delayed native SetTarget(null)
        // even on runs where the unmodified destruction callback arrived early.
        stage="Late native target release";
        var ring=(Turret)Get(Get(Lease,"Selected"),"Turret");
        Require(ring&&ring.enabled&&!(bool)Get(ring,"disabled")&&!(bool)Get(ring,"stowed"),
            "No powered ring for delayed target clear");
        start=PhysicalGun;
        ring.enabled=false;
        yield return Until(()=>ring.enabled,"Reactivate occupied manual drive",.40f);
        yield return Look(-25,0);yield return Pause(.92f);
        float recovered=Vector3.Angle(start,PhysicalGun);
        Logger.LogInfo($"AUTHORITY injected target-clear recovered={recovered:0.00} error={Vector3.Angle(PhysicalGun,nose.forward):0.00} enabled={ring.enabled} auto={Intent.AutoGun}");
        Require(recovered>16&&Vector3.Angle(PhysicalGun,nose.forward)<1.9f&&
            !Intent.Fire&&!Intent.AutoGun&&Card==null,"Second loss of manual drive after lock cleared");
        yield return TapOptic();yield return Pause(.38f);
        stage="Cab AUTO takeover";
        yield return Pulse(KeyCode.G);
        Require(Intent.AutoGun,"Cab AUTO");
        holdClick=true;yield return Look(12,1);holdClick=false;yield return Pause(.32f);
        Require(!Intent.AutoGun&&!Intent.Fire,"Cab manual takeover");
        stage="Live native return to Auto";
        // Run the same delayed detector callback after acquiring a sleeping
        // drive. Do it in one frame, before the next AI tick can fire.
        var mounted=Get(Lease,"Selected");
        var rack=(WeaponStation)Get(mounted,"Rack");
        var original=ring.GetTarget();
        var detector=AccessTools.Method(typeof(Turret),"SetTarget",new[]{typeof(PersistentID),typeof(byte)});
        Call("ToggleWeapons");
        ring.enabled=false;
        Call("ToggleWeapons");
        Require((bool)Call("Arm",Lease,mounted,false)&&ring.enabled&&!(bool)Get(Lease,"BeforeTurret"),
            "Missing sleeping manual fixture");
        detector.Invoke(ring,new object[]{contactsOnRange[1].persistentID,(byte)rack.Number});
        Require(ring.GetTarget()==contactsOnRange[1]&&ring.enabled,"Detector update was not accepted");
        Call("ToggleWeapons");
        Require(Intent.AutoGun&&ring.enabled&&ring.GetTarget()==contactsOnRange[1],
            "New target was returned to a sleeping Auto station");
        Logger.LogInfo("AUTHORITY detector acquired while occupied, Auto returned with current target and drive enabled");
        detector.Invoke(ring,new object[]{original?original.persistentID:default(PersistentID),(byte)rack.Number});
        Call("ToggleWeapons");
        yield return Pause(.16f,4);
        Require(!Intent.AutoGun&&ring.enabled&&!Intent.Fire,"Manual reentry failed after detector test");
        yield return GroundDesignation();
        yield return Pulse(KeyCode.J);yield return Pause(.3f);
        Require(VcsVehicle.Seat==VehicleSeat.Gunner,"J changed seats");
        yield return Pulse(KeyCode.Tab);
        yield return Until(()=>VcsVehicle.Seat==VehicleSeat.Commander,"Tab to commander");
        Require(SavedRange==0&&Card==null&&TriggerIdle,"Previous gunner leaked lock, zero or fire into another crew slot");
        liveWindow=false;
        yield return Pause(.5f);
        shiftHeld=true;yield return Pulse(KeyCode.Tab);shiftHeld=false;
        yield return Until(()=>VcsVehicle.Seat==VehicleSeat.Gunner,"previous seat");
        yield return Pause(.54f);
        stage="Gunner AI route";
        yield return Pulse(KeyCode.V);yield return Until(()=>VcsVehicle.TurretActive,"roof for route");
        alt=true;yield return Until(()=>Overlay,"alt");
        float s=VcsDismount.Scale;
        var map=(Rect)Call("FieldMap",Screen.width/s,Screen.height/s);
        var from=hull.transform.position;
        var at=(Vector2)Call("FieldPoint",map,from+hull.transform.forward*510);
        var pick=new Vector3(at.x*s,Screen.height-at.y*s,0);
        shiftHeld=true;
        yield return Gesture(pick,pick);
        shiftHeld=false;
        Logger.LogInfo($"AUTHORITY route flag={Field<float>("flagUntil")} hold={hull.GetHoldPosition()} brake={Intent.Brake} park={Get(Lease,"ParkBrake")} result={Vcs.Notice}");
        Require(Field<float>("flagUntil")>Time.unscaledTime&&Card==null&&!hull.GetHoldPosition(),"Gunner AI driver refused valid mark");
        yield return Capture(sample,'C',"Route");
        alt=false;yield return Until(()=>!Overlay,"release alt");
        yield return Until(()=>Vector3.Distance(from,hull.transform.position)>2,"Gunner route travel",13);
        Logger.LogInfo($"AUTHORITY completed travel={Vector3.Distance(from,hull.transform.position):0.00} role={VcsVehicle.Seat} shots={VcsVehicle.ShotCount} cameraStable=true");
        ReleaseSeat();synthetic=false;
        foreach(var u in contactsOnRange)if(u)Spawner.i.ServerObjectManager.Destroy(u.gameObject);
        contactsOnRange.Clear();reportList.Clear();verified++;
        yield return Pause(.26f);
    }
}
