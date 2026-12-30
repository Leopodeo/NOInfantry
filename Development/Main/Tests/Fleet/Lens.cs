using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

public sealed partial class VcsPeerTest
{
    // Synthetic input is confined to the add-on in the private -agentic
    // profile. The production HUD, lens, render pass and lens cache are
    // observed through their normal control paths.
    static KeyCode pulse;
    static bool synthetic,aim,alt,holdClick,shiftHeld,controlHeld;
    static int SavedRange=>(int)Call("SavedZeroMetres",Lease);
    static float scroll;
    static bool Button(int k)=>synthetic?k==0?holdClick:k==1&&aim:Input.GetMouseButton(k);
    static bool KeyEdge(KeyCode key)=>synthetic?pulse==key:Input.GetKeyDown(key);
    static bool KeyHeld(KeyCode key)=>synthetic?key==KeyCode.LeftControl&&controlHeld||key==KeyCode.LeftShift&&shiftHeld||key==KeyCode.LeftAlt&&alt||key==KeyCode.Space&&pressSpace:Input.GetKey(key);
    static Vector2 Wheel()=>synthetic?new Vector2(0,scroll):Input.mouseScrollDelta;
    static readonly string[] LensKeys={"MBT1","SPAAG1","6x6_1_IFV"};
    static int SensorFrames=>(int)AccessTools.Property(typeof(VcsThermal),"Frames").GetValue(null);
    static bool Overlay=>Field<bool>("overlayPointer");
    static bool Mobility=>Systems&&Field<int>("systemsTab")==1&&ReadGlass("workGlass").Any(t=>t.StartsWith("MOBILITY"));
    static bool Focused=>VcsVehicle.ConsoleOpen&&Field<float>("transition")>.995f;
    static bool Relaxed=>!VcsVehicle.ConsoleOpen&&Field<float>("transition")<.001f;
    BepInEx.Configuration.ConfigEntry<bool> dynamics;
    bool liveWindow;
    int fired;
    float hullAngle,drift,travel;
    int handoffs,controls,channels,observed;
    IEnumerator Pulse(KeyCode key)
    {
        pulse=key;yield return null;pulse=KeyCode.None;
        yield return Pause(.04f,2);
    }
    IEnumerator Zoom(int direction)
    {
        scroll=direction;yield return null;scroll=0;
        yield return Pause(.25f,5);
    }
    IEnumerator Soft(int k)
    {
        float s=VcsDismount.Scale;
        var hit=(Rect)Call("SoftKey",k,Screen.width/s,Screen.height/s);
        pixel=new Vector3(hit.center.x*s,Screen.height-hit.center.y*s,0);
        Require(pixel.x>0&&pixel.x<Screen.width&&pixel.y>0&&pixel.y<Screen.height,"Hidden overlay control "+k);
        yield return Pause(.07f);
        click=holdClick=true;
        yield return null;
        click=false;
        yield return Pause(.06f);
        holdClick=false;
        yield return Pause(.06f);
        Require(Overlay&&!Intent.Fire,"Pointer command escaped to gun");
        controls++;
    }
    static Vector3 MapPixel(Vector2 p)
    {
        var face=Field<Transform>("face");
        return VcsView.Camera.WorldToScreenPoint(face.TransformPoint(new Vector3(
            (p.x/820f-.5f)*.41f,(.5f-p.y/428f)*.214f,-.01615f)));
    }
    static bool Pinned=>Field<bool>("mapPinned");
    static Vector2 Pin=>Field<Vector2>("chartOrigin");
    IEnumerator Gesture(Vector3 start,Vector3 end)
    {
        pixel=start;yield return null;
        holdClick=click=true;yield return null;click=false;
        for(int i=1;i<=5;i++){pixel=Vector3.Lerp(start,end,i/5f);yield return null;}
        holdClick=false;yield return Pause(.1f,3);
    }
    IEnumerator MapViews(Sample sample)
    {
        stage="map seat";synthetic=true;pixel=new Vector3(-50,-50);
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"map gunner");
        yield return Pause(.46f,6);
        yield return MeasurePage("seated");
        Require(!Pinned,"Carried pan to new seat");
        var map=Field<Rect>("chart");
        var delta=new Vector2(70,-40);
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"focus");
        yield return Pause(.22f,4);
        Require(!Systems&&!DriverPage,"Navigation missing");
        stage="drag "+key;
        if(!Operator){Key(6);yield return Pause(.18f,4);}
        Require(Operator,"Fire page missing");
        var start=MapPixel(map.center);
        var end=MapPixel(map.center+delta);
        yield return Gesture(start,end);
        Require(Pinned&&!Field<bool>("mapPressed")&&Get(Lease,"Order")==null,"Drag either marked or did not pan");
        var own=(Vector2)Call("ToChart",hull.transform.position);
        Require(Vector2.Distance(own,map.center+delta)<4,"Wrong map translation "+own);
        var rel=(Vector2)Call("MapOffset",own);
        Require(rel.magnitude<1,"Ownship pick wrong");
        var prior=Pin;
        yield return Capture(sample,'C',"Panned");
        yield return MeasurePage("panned");
        yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"back");
        Require(Pinned&&Pin==prior,"F reset");
        alt=true;yield return Pulse(KeyCode.LeftAlt);yield return Until(()=>Field<bool>("reaching"),"Alt hover");
        yield return Pause(.15f,3);
        yield return Gesture(MapPixel(map.center),MapPixel(map.center+new Vector2(35,0)));
        Require(Pinned&&Vector2.Distance(prior,Pin)>900,"Alt drag");
        alt=false;yield return Until(()=>Relaxed,"release");
        yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"return");
        yield return Pause(.16f,3);
        pixel=MapPixel(map.center+new Vector2(-72,12));
        var cursor=(Vector2)Call("CursorPoint",(Rect)Call("Face"));
        var before=(Vector2)Call("MapOffset",cursor);
        yield return Zoom(1);
        Require(Field<float>("span")==8000&&Vector2.Distance(before,(Vector2)Call("MapOffset",cursor))<40,"Wheel drift");
        yield return Zoom(-1);
        if(key=="HLT-MART")
        {
            var point=map.center+new Vector2(43,15);
            var expected=(Vector2)Call("MapOffset",point);
            var pick=MapPixel(point);
            yield return Gesture(pick,pick);
            var order=Get(Lease,"Order");
            Require(order!=null&&Vector2.Distance((Vector2)Get(order,"Offset"),expected)<45,"Wrong ground mark");
        }
        yield return Pulse(KeyCode.Home);
        Require(!Pinned,"Home did not reset");
        if(key=="MBT1")
        {
            yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"release F");
            yield return Pulse(KeyCode.K);yield return Until(()=>VcsVehicle.ExteriorActive,"external");
            alt=true;yield return Until(()=>Overlay,"alt");
            yield return Soft(26);
            float s=VcsDismount.Scale;
            var outside=(Rect)Call("FieldMap",Screen.width/s,Screen.height/s);
            Vector3 P(Vector2 at)=>new Vector3(at.x*s,Screen.height-at.y*s,0);
            yield return Gesture(P(outside.center),P(outside.center+delta));
            Require(Pinned&&Vector2.Distance((Vector2)Call("FieldPoint",outside,hull.transform.position),outside.center+delta)<4,"Heading-up pan");
            yield return Capture(sample,'C',"Rotated");
            var home=(Rect)Call("HomeKey",outside,true);
            yield return Gesture(P(home.center),P(home.center));
            Require(!Pinned,"Click home");
            yield return Soft(26);
            alt=false;yield return Until(()=>!Overlay,"exit pointer");
        }
        Logger.LogInfo("PAN PASS "+key);
        ReleaseSeat();yield return Pause(.1f);synthetic=false;
    }

    IEnumerator LensViews(Sample sample)
    {
        stage="Gunner";
        synthetic=true;
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"gunner");
        yield return Pause(.45f,6);
        InspectSeat(sample,VehicleSeat.Gunner);
        gunners++;
        Require(!VcsVehicle.OpticThermal&&VcsVehicle.OpticZoom==1,"New gunner did not start in daylight 1x");
        Require(Field<object>("zeroMount")==null&&SavedRange==0,"Seat inherited a zero");
        int gen=key=="6x6_1_IFV"?1:3;
        Require(VcsVehicle.OpticGeneration==gen&&VcsVehicle.OpticNoise<.6f,"Unexpected generation or noise");
        if(key=="MBT1")
        {
            stage="Persistent glass";
            var panel=Field<RectTransform>("workGlass");
            Require(ReferenceEquals(panel,Field<RectTransform>("instruments")),"Two instrument planes");
            float scale=Field<float>("span");
            yield return Pulse(KeyCode.F);
            yield return Until(()=>Focused,"F panel");
            Key(8);yield return Pause(.1f,4); // R3 Systems
            Key(1);yield return Pause(.16f,4); // L2 Mobility
            Require(Mobility,"Mobility page missing at focus");
            yield return Capture(sample,'C',"Focused");
            yield return Pulse(KeyCode.F);
            yield return Until(()=>Relaxed,"normal seat");
            yield return Pause(.12f,4);
            Require(Mobility&&Field<RectTransform>("workGlass")==panel,"Page changed on F exit");
            yield return Capture(sample,'C',"Seated");
            alt=true;yield return Pulse(KeyCode.LeftAlt);
            yield return Until(()=>Field<bool>("reaching"),"physical Alt reach");
            Require(Mobility&&Field<float>("transition")<.01f,"Alt changed page or moved the eye");
            alt=false;yield return Until(()=>Relaxed,"Alt release");
            yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"F again");
            Require(Mobility,"F did not restore previous page");
            Key(8);yield return Pause(.1f); // R3 return to navigation
            Key(6);yield return Pause(.16f); // R1 fire control
            Require(Operator&&!Systems&&Field<float>("span")==scale,"Fire control changed span");
            Key(7);yield return Pause(.1f); // R2 wider
            float changed=Field<float>("span");
            Require(changed>scale&&changed<=80000,"Range key did not widen");
            yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"exit fire control");
            Require(Operator&&Field<float>("span")==changed,"F discarded FCS or scale");
            yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"refocus fire control");
            Require(Operator&&Field<float>("span")==changed,"Refocus discarded FCS or scale");
            Key(0);yield return Pause(.1f); // leave fire control
            Key(8);yield return Pause(.1f);Key(1);yield return Pause(.1f);
            yield return Pulse(KeyCode.F);yield return Until(()=>Relaxed,"exit to mobility");
            Require(Mobility,"Return to mobility failed");
            handoffs++;
        }
        stage="Day lens";
        aim=true;
        yield return Until(()=>VcsVehicle.OpticActive,"enter sight");
        yield return Pause(.4f,6);
        Require(!Field<bool>("seatVisible")&&Intent.Aim&&!VcsVehicle.OpticThermal&&VcsVehicle.OpticZoom==1,
            "Holding RMB forced magnification or failed to enter daylight");
        float wide=VcsView.Camera.fieldOfView;
        Require(wide>44,"Unexpected 1x field of view "+wide);
        var original=Intent;
        var inputField=AccessTools.Field(Lease.GetType(),"Input");
        var rangeAim=original;
        rangeAim.Pitch=.25f;
        inputField.SetValue(Lease,rangeAim);
        yield return Pause(.65f,10);
        var gun=(Transform)Get(Get(Lease,"Selected"),"Muzzle");
        var sightBefore=VcsView.Camera.transform.forward;
        float startBore=gun.forward.y;
        float d=(float)Call("SightRange");
        yield return Pulse(KeyCode.V);
        var nativeGun=(Gun)Get(Get(Lease,"Selected"),"Weapon");
        var life=AccessTools.Field(typeof(Gun),"bulletSelfDestruct").GetValue(nativeGun);
        Logger.LogInfo($"LONG ZERO {key} {d} m command={Field<float>("zeroElevation")} deg maxAI={nativeGun.info.targetRequirements.maxRange} life={life} speed={nativeGun.info.muzzleVelocity}");
        if(key=="6x6_1_IFV")
        {
            // Compare expiry against the shortest trajectory to the distant ground point.
            var start=gun.position.ToGlobalPosition();
            var point=(VcsView.Camera.transform.position+sightBefore*d).ToGlobalPosition();
            var speed=nativeGun.info.muzzleVelocity;
            var target=point-start;
            float seconds=0;
            for(int j=0;j<7;j++)
            {
                Kinematics.TrajectorySim(false,nativeGun.info,target.normalized*speed,
                    start,point,Vector3.zero,Vector3.zero,d/(96*speed),out var miss,out seconds);
                if(miss.sqrMagnitude<.01f)break;
                target-=miss;
            }
            Logger.LogInfo($"IFV FLIGHT far={seconds} s life={life} s");
            var arguments=new object[]{Lease,(gun.position+sightBefore*1000f).ToGlobalPosition(),Get(Lease,"Selected"),true,Vector3.zero};
            bool solved=(bool)Call("SolvePoint",arguments);
            var aimVector=((Vector3)arguments[4]).normalized;
            Logger.LogInfo($"IFV FLIGHT 1000m solved={solved} lift={(aimVector.y-sightBefore.y)*Mathf.Rad2Deg}");
            Require(solved&&aimVector.y>sightBefore.y,"No IFV 1000 m trajectory");
            rangeAim.Pitch=1.6f;
            inputField.SetValue(Lease,rangeAim);
            yield return Pause(.65f,10);
            sightBefore=VcsView.Camera.transform.forward;
            startBore=gun.forward.y;
            d=(float)Call("SightRange");
            yield return Pulse(KeyCode.V);
        }
        float lift=Field<float>("zeroElevation");
        yield return Pause(.6f,12);
        float moved=(gun.forward.y-startBore)*Mathf.Rad2Deg;
        float sightDrift=Vector3.Angle(sightBefore,VcsView.Camera.transform.forward);
        Logger.LogInfo($"ZERO TEST {key} {d} m command={lift} deg actual change={moved} deg drift={sightDrift} active={VcsVehicle.OpticActive}");
        Require(lift>.001f&&moved>.001f&&sightDrift<.05f&&VcsVehicle.OpticActive&&!Intent.Fire,"Gun failed to elevate on "+key);
        int measured=SavedRange;
        Require(measured>0&&Mathf.Abs(measured-d)<Mathf.Max(6,d*.03f),"Displayed zero did not match manual V return");
        yield return Capture(sample,'C',"Day");
        rangeAim.Pitch=-49;
        inputField.SetValue(Lease,rangeAim);
        yield return Pause(.19f,5);
        Require(lift==Field<float>("zeroElevation"),"Zero followed aim");
        yield return Pulse(KeyCode.V);
        Require(SavedRange==measured&&Field<float>("zeroElevation")==lift&&VcsVehicle.OpticActive&&
            Field<float>("zeroFailedUntil")>0,"A missed V observation changed the previous solution");
        inputField.SetValue(Lease,original);
        yield return Pause(.14f,4);
        yield return Zoom(1);
        Require(VcsVehicle.OpticActive&&VcsVehicle.OpticZoom==2&&VcsView.Camera.fieldOfView<wide*.83f,"Zoom in failed");
        yield return Zoom(-1);
        Require(VcsVehicle.OpticActive&&Intent.Aim&&VcsVehicle.OpticZoom==1&&VcsView.Camera.fieldOfView>wide*.9f,
            "Zoom out closed the sight or did not return to 1x");
        aim=false;yield return Until(()=>!VcsVehicle.OpticActive,"momentary release");
        yield return Pause(.12f,4);
        Require(Field<bool>("seatVisible"),"Hold release did not restore seat");
        stage="Thermal lens";
        aim=true;yield return null;aim=false;yield return Pause(.16f,4);
        Require(VcsVehicle.OpticActive,"Short tap did not latch the sight");
        int before=SensorFrames;
        if(key=="MBT1")
        {
            alt=true;yield return Until(()=>Overlay,"optic pointer");
            yield return Soft(23);
            alt=false;yield return Until(()=>!Overlay,"optic pointer release");
        }
        else yield return Pulse(KeyCode.N);
        yield return Until(()=>VcsVehicle.OpticThermal&&SensorFrames-before>=4,"live thermal image");
        rangeAim.Pitch=key=="6x6_1_IFV"?1.6f:.25f;
        inputField.SetValue(Lease,rangeAim);
        yield return Pause(.55f,8);
        yield return Pulse(KeyCode.V);
        Require(Field<float>("zeroElevation")>0&&VcsVehicle.OpticThermal&&VcsVehicle.OpticActive&&!Intent.Fire,"Thermal pulse failed");
        measured=SavedRange;
        Require(measured>0,"Thermal zero was not recorded");
        Logger.LogInfo("THERMAL ZERO PASS "+key+" "+measured+" m");
        yield return Capture(sample,'C',"Thermal");
        channels++;
        if(key=="MBT1")
        {
            stage="Thermal controls";
            float gain=VcsVehicle.OpticGain,noise=VcsVehicle.OpticNoise;
            yield return Pulse(KeyCode.PageUp);yield return Pulse(KeyCode.P);yield return Pulse(KeyCode.Backslash);
            Require(VcsVehicle.OpticGain>gain&&VcsVehicle.OpticNoise<noise&&!VcsVehicle.OpticWhite,"Gain, lines or polarity");
            yield return Pulse(KeyCode.F);yield return Until(()=>Focused,"lens to MFD");
            Require(Mobility&&!VcsVehicle.OpticActive,"Lens focus did not preserve MFD");
            yield return Pulse(KeyCode.F);yield return Until(()=>VcsVehicle.OpticActive,"MFD to lens");
            Require(!VcsVehicle.OpticWhite&&VcsVehicle.OpticThermal&&VcsVehicle.OpticGain>gain,"Lost lens settings during F");
            handoffs++;
        }
        aim=true;yield return null;aim=false;yield return Pause(.14f,3);
        Require(SavedRange==measured&&Field<object>("zeroMount")!=null,"Cab lost the gunner's zero");
        if(key=="MBT1")
        {
            yield return Pulse(KeyCode.Alpha2);
            Require(Intent.Weapon==1&&SavedRange==0,"Missile displayed cannon zero");
            yield return Pulse(KeyCode.Alpha1);
            Require(Intent.Weapon==0&&SavedRange==measured&&!Intent.Fire,"Store change lost cannon zero");
            Logger.LogInfo("SAVED ZERO PASS cab and stores "+measured+" m");
        }
        Require(!VcsVehicle.OpticActive&&Field<bool>("seatVisible"),"Second tap did not return to cab");
        stage="External";
        yield return Pulse(KeyCode.C);
        yield return Until(()=>VcsVehicle.ExteriorActive,"external camera");
        yield return Pause(.15f,3);
        var eye=VcsView.Camera.transform.position;
        Require(!Field<bool>("seatVisible")&&Vector3.Distance(eye,hull.transform.position)>4,"Camera remained inside hull");
        if(key=="MBT1")
        {
            alt=true;yield return Until(()=>Overlay,"outside pointer");
            float span=Field<float>("span");
            yield return Soft(24);
            Require(Field<float>("span")<span,"Alt map range did not narrow");
            yield return Soft(25);
            Require(Field<float>("span")==span,"Alt map range did not restore");
            yield return Capture(sample,'C',"Pointer");
            alt=false;yield return Until(()=>!Overlay,"pointer released");
        }
        yield return Capture(sample,'C',"External");
        // Exercise the real chase camera with a synthetic free-look angle.
        var axis=AccessTools.Property(Lease.GetType(),"Axis");
        var beforeLook=(Vector3)axis.GetValue(Lease);
        var orbit=Field<VehicleIntent>("orbit");
        orbit.Azimuth=Mathf.DeltaAngle(0,orbit.Azimuth+35f);
        orbit.Pitch=-10;
        AccessTools.Field(V,"orbit").SetValue(null,orbit);
        yield return Pause(.18f,4);
        Require(Vector3.Angle(beforeLook,(Vector3)axis.GetValue(Lease))<.1f,"Orbit steered the gun");
        Require(Vector3.Angle(beforeLook,VcsView.Camera.transform.forward)>20,"Camera did not orbit");
        var nvg=NightVision.i;
        Require(nvg,"No native NVG");
        AccessTools.Method(typeof(NightVision),"SetActive").Invoke(nvg,new object[]{true});
        Require(!((Behaviour)Get(nvg,"postProcessing")).enabled,"NVG leaked onto crew camera");
        holdClick=true;
        yield return Pause(.90f,5);
        Require(!Intent.Fire&&Vector3.Angle(beforeLook,(Vector3)axis.GetValue(Lease))>20,"Slew did not move aim safely");
        aim=true;
        yield return Pause(.38f,6);
        aim=false;yield return Pause(.16f,4);
        Require(VcsVehicle.OpticActive&&!Intent.Fire,"RMB did not latch safely with LMB held");
        holdClick=false;yield return Pause(.12f,3);
        if(dynamics.Value&&key=="6x6_1_IFV")
        {
            yield return Pause(1.0f,10);
            var view=VcsView.Camera.transform.forward;
            var body=hull.rb;
            var initial=body.rotation;
            var start=body.position;
            liveWindow=true;
            // The game parks ground vehicles until a real destination is assigned.
            hull.SetHoldPosition(false,true);
            hull.UnitCommand.SetDestination((start+hull.transform.forward*175+hull.transform.right*58).ToGlobalPosition(),true,false);
            yield return Until(()=>Vector3.Distance(body.position,start)>1,"native driver moved IFV",7);
            holdClick=true;
            float until=Time.time+2.2f;
            while(Time.time<until)
            {
                yield return null;
                fired=VcsVehicle.ShotCount;
                hullAngle=Mathf.Max(hullAngle,Quaternion.Angle(initial,body.rotation));
                travel=Mathf.Max(travel,Vector3.Distance(body.position,start));
                drift=Mathf.Max(drift,Vector3.Angle(view,VcsView.Camera.transform.forward));
            }
            holdClick=false;
            Require(fired>1&&hullAngle>1&&travel>1&&drift<.1f,$"Movement test {fired} shots / {hullAngle} deg / {travel} m / drift {drift}");
        }
        aim=true;yield return Pause(.08f,2);aim=false;
        yield return Until(()=>VcsVehicle.ExteriorActive,"return to exterior");
        Require(!Intent.Fire,"Unexpected trigger");
        Logger.LogInfo("CHASE PASS "+key+"  free orbit, NVG suppressed, LMB slew, held trigger safe, RMB toggle");

        yield return Pulse(KeyCode.V);yield return Until(()=>Field<bool>("seatVisible"),"external to cab");
        yield return Pause(.1f,4);
        if(key=="MBT1")Require(Mobility,"External camera reset physical MFD");
        yield return Pulse(KeyCode.V);
        yield return Until(()=>VcsVehicle.TurretActive,"turret view");
        Require(!VcsVehicle.ExteriorActive&&!VcsVehicle.OpticActive&&!Overlay,"Mixed camera flags");
        if(key=="SPAAG1")yield return Capture(sample,'C',"Turret");
        observed++;
        Logger.LogInfo($"LENS {key} gen={gen} max={VcsVehicle.OpticMax} wide={wide:F1} thermalFrames={SensorFrames-before} switches={controls} noShots={noShots} F={handoffs}");
        stage="Release";
        ReleaseSeat();yield return Pause(.08f);
        synthetic=false;
    }
}

