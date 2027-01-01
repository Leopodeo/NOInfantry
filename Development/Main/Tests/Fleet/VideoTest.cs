using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using NOInfantry.Squads;

public sealed partial class VcsPeerTest
{
    // Project the real 3D key face or a contact on the rendered glass
    // into the seated camera. Do not call selection or sensor logic here.
    IEnumerator GlassPress(Vector3 point)
    {
        pixel=VcsView.Camera.WorldToScreenPoint(point);
        Require(pixel.z>0&&pixel.x>1&&pixel.y>1&&pixel.x<Screen.width&&pixel.y<Screen.height,"Hidden key "+pixel);
        alt=true;yield return Pulse(KeyCode.LeftAlt);
        Require(Field<bool>("reaching")&&VcsVehicle.ConsoleOpen,"Free reach failed");
        yield return Gesture(pixel,pixel);
        alt=false;yield return Until(()=>Relaxed,"release reach");
        pixel=new Vector3(-50,-50);
        yield return Pause(.2f,3);
        Require(!Intent.Fire&&VcsVehicle.ShotCount==0&&!VcsVehicle.OpticActive,"Glass click escaped into weapon");
    }
    IEnumerator DisplayCheck(Sample sample)
    {
        stage="Live glass";
        var vid=Field<object>("monitor");
        Require(vid!=null&&hull&&VcsVehicle.Seat==VehicleSeat.Gunner,"No weapon monitor");
        var caps=(Transform[])Get(vid,"keys");
        var panel=(RectTransform)Get(vid,"screen");
        var eye=(Camera)Get(vid,"eye");
        var main=VcsView.Camera;
        var normal=main.transform.forward;
        bool Live()=>eye&&(bool)Get(vid,"live")&&eye.targetTexture&&eye.targetTexture.IsCreated();
        IEnumerator Push(int key)=>GlassPress(caps[key].position);
        void CheckStore(string at)
        {
            var name=(TMPro.TextMeshProUGUI)Get(vid,"storeName");
            var chip=(TMPro.TextMeshProUGUI)Get(vid,"slotBadge");
            var stock=(TMPro.TextMeshProUGUI)Get(vid,"stock");
            Require(name&&chip&&stock&&name.text==(string)Call("Armament",Lease)&&!string.IsNullOrEmpty(name.text)&&
                chip.text.StartsWith((Intent.Weapon+1)+" / ")&&stock.text.Contains("/")&&
                !name.isTextTruncated&&!chip.isTextTruncated&&!stock.isTextTruncated,"Unreadable weapon at "+at);
            Logger.LogInfo("MONITOR "+at+" slot="+chip.text+" weapon="+name.text+" ammo="+stock.text);
        }
        Vector3 Pos(Vector3 pos)=>panel.TransformPoint(new Vector3((pos.x-.5f)*panel.rect.width,(pos.y-.5f)*panel.rect.height));
        yield return Until(Live,"live feed");
        Require(!VcsVehicle.OpticThermal&&(int)Get(vid,"source")==0&&caps.Length==6&&Intent.Weapon==0,"Default settings");
        yield return Capture(sample,'C',"UpperDay");
        CheckStore("default");
        stage="Checking six bezel positions";
        yield return Push(2);Require(!(bool)Get(vid,"symbols"),"SYM did not hide");
        CheckStore("declutter");
        yield return Push(2);Require((bool)Get(vid,"symbols"),"SYM did not return");
        yield return Push(3);Require(!(bool)Get(vid,"power")&&!Live(),"Power");
        yield return Push(3);yield return Until(Live,"power restore");
        yield return Pause(.16f,3);CheckStore("restored");
        yield return Push(0);Require((int)Get(vid,"source")==1,"Front camera");
        yield return Push(0);Require((int)Get(vid,"source")==2,"Rear camera");
        CheckStore("rear");
        yield return Push(5);
        Require((int)Get(vid,"source")==0&&Intent.Weapon==1,"WPN failed to return bore");
        CheckStore("missile");
        yield return Pulse(KeyCode.Alpha1);yield return Pause(.46f);
        Require(Intent.Weapon==0&&Live(),"Main tank gun missing");
        var baseFov=eye.fieldOfView;
        yield return Push(1);yield return Until(()=>Live()&&eye.fieldOfView<baseFov*.65f,"2x magnification");
        Require(VcsVehicle.OpticZoom==2,"Lens power did not transfer from the display");
        int prev=SensorFrames;
        yield return Push(4);
        yield return Until(()=>Live()&&VcsVehicle.OpticThermal&&SensorFrames>prev+3,"Thermal pass on video alone");
        Require(!VcsVehicle.SensorThermal,"Cabin eyes were forced into infrared");
        Logger.LogInfo($"VIDEO bezel x6 power={VcsVehicle.OpticZoom} FOV={eye.fieldOfView:F1} screenIR={SensorFrames-prev} cabinIR={VcsVehicle.SensorThermal}");
        yield return Capture(sample,'C',"UpperIR");
        CheckStore("thermal");
        yield return TapOptic();yield return Until(()=>VcsVehicle.OpticActive,"glass to optic");
        Require(VcsVehicle.OpticThermal&&VcsVehicle.OpticZoom==2,"Wrong optic profile");
        yield return Capture(sample,'C',"SharedSight");
        yield return Pulse(KeyCode.P);Require(!VcsVehicle.OpticWhite,"Polarity");
        yield return TapOptic();yield return Until(()=>!VcsVehicle.OpticActive&&Live(),"return to glass");
        yield return Until(()=>((TMPro.TextMeshProUGUI)Get(vid,"channel")).text.Contains("BHOT"),"Polarity on monitor");
        yield return Push(4);Require(!VcsVehicle.OpticThermal,"Daylight restored");
        pixel=VcsView.Camera.WorldToScreenPoint(panel.position);
        alt=true;yield return Pulse(KeyCode.LeftAlt);
        float before=main.fieldOfView;
        yield return Zoom(-1);alt=false;yield return Until(()=>Relaxed,"release scroll");
        Require(VcsVehicle.OpticZoom==1&&Mathf.Abs(main.fieldOfView-before)<.3f,"Scroll changed the wrong view");
        yield return Pause(.3f);
        stage="Select from live monitor";
        var contact=contactsOnRange[0];
        yield return Until(()=>VcsDatalink.MonitorContacts(hull,eye.transform.position).Any(c=>c.Unit==contact),"Video contact");
        Vector3 Locate()=>eye.WorldToViewportPoint(VcsDatalink.MonitorContacts(hull,eye.transform.position).First(c=>c.Unit==contact).Point);
        var uv=Locate();
        Logger.LogInfo($"VIDEO truck on sensor {uv} forward={eye.transform.forward} target={contact.persistentID.Id}");
        Require(uv.z>0&&uv.x>.14f&&uv.x<.86f&&uv.y>.15f&&uv.y<.85f,"Range contact outside working region");
        yield return Capture(sample,'C',"AimOnGlass");
        var heldVideo=eye.transform.forward;
        var head=Field<Vector2>("head");
        yield return GlassPress(Pos(Locate()));
        Require(Primary==contact&&Selection.Count==1&&TriggerIdle,"Video failed to pick existing contact");
        yield return WaitReady();
        Require(Vector3.Angle(heldVideo,eye.transform.forward)<.18f&&
            Vector2.Distance(head,Field<Vector2>("head"))<.1f,"Monitor or head rotated on lock");
        yield return Capture(sample,'C',"TrackOnGlass");
        CheckStore("tracking");
        // The entire weapon row is informational glass. Pressing the model
        // or rounds there must not point the gun at hidden terrain or clear E.
        yield return GlassPress(Pos(new Vector3(425f/876f,73f/447f,0)));
        Require(Primary==contact&&Selection.Count==1&&TriggerIdle,"Weapon row cleared lock or fired");
        var readout=((TMPro.TextMeshProUGUI)Get(vid,"condition")).text;
        Require(readout.StartsWith(contact.definition.unitName.ToUpperInvariant()+"   /   ",StringComparison.Ordinal)
            &&!readout.Contains("#"),"Contact lost or numeric ID displayed on the weapon readout");
        yield return TapOptic();
        Require(TriggerIdle&&VcsVehicle.OpticActive&&Primary==contact,"Sight lost live panel");
        yield return TapOptic();
        yield return Until(Live,"live after sight");
        Require(TriggerIdle&&!VcsVehicle.OpticActive&&Primary==contact,"Returning to cabin dropped the track");
        yield return GlassPress(Pos(new Vector3(151f/876f,99f/447f,0)));
        Require(Primary==contact&&Selection.Count==1&&TriggerIdle,"Hull diagram cancelled a valid lock");
        yield return GlassPress(Pos(new Vector3(.32f,.74f,0)));
        Require(Card==null&&Selection.Count==0&&TriggerIdle,"Empty glass did not clear or fired the weapon");
        yield return GlassPress(Pos(new Vector3(.66f,.55f,0)));
        Require(Card==null&&Selection.Count==0&&Vector3.Angle(heldVideo,Axis)>2,"Empty glass did not point gun");
        var prior=Axis;
        yield return GlassPress(Pos(new Vector3(53f/876f,1f-171f/447f,0)));
        Require(Vector3.Angle(prior,Axis)>4&&Selection.Count==0&&TriggerIdle,"Visible gap between keys did not point gun");
        stage="Saved laser zero";
        var zero=(TMPro.TextMeshProUGUI)Get(vid,"zeroText");
        Require(zero&&string.IsNullOrEmpty(zero.text),"Cab invented a zero without a V pulse");
        yield return TapOptic();
        Require(VcsVehicle.OpticActive&&Intent.Weapon==0&&Card==null,"Manual main sight unavailable");
        // Use the range lane from the lens test, then point somewhere else.
        // The number on the glass must still describe the original pulse.
        var view=main.transform.eulerAngles;
        float gain=.84f/Field<float>("currentPower");
        yield return Look(Mathf.DeltaAngle(view.y,90)/gain,Mathf.DeltaAngle(view.x,.25f)/gain);
        yield return Pause(.6f,8);
        float Measure()=>(float)Call("SurfaceRange",main.transform.position,main.transform.forward,.05f,true);
        float measured=Measure();
        yield return Pulse(KeyCode.V);
        int metres=(int)Call("SavedZeroMetres",Lease);
        Require(measured>10&&metres>0&&Mathf.Abs(metres-measured)<Mathf.Max(3,measured*.02f),
            "No valid V measurement at "+measured+" m, saved "+metres);
        yield return Capture(sample,'C',"SavedZero");
        yield return Look(5,3);yield return Pause(.25f,4);
        float changed=Measure();
        Require(changed>0&&Mathf.Abs(changed-metres)>10&&(int)Call("SavedZeroMetres",Lease)==metres,
            "The saved zero followed live terrain");
        yield return TapOptic();
        bool OnGlass()=>Live()&&Lit(zero)&&!zero.isTextTruncated&&zero.text=="ZERO "+metres+" M";
        yield return Until(OnGlass,"saved V zero on the cabin reticle",3);
        var label=zero.rectTransform;
        var point=label.TransformPoint(label.rect.center);
        var local=panel.InverseTransformPoint(point);
        Require(local.x-label.rect.width*.5f>136&&local.x+label.rect.width*.5f<panel.rect.width*.5f-100&&
            Mathf.Abs(local.y)<3,"Saved zero intrudes on the reticle or right keys");
        yield return Capture(sample,'C',"GlassZero");
        var held=Axis;
        yield return GlassPress(point);
        Require(Vector3.Angle(held,Axis)<.15f&&OnGlass(),"Clicking the numeric zero moved the gun");
        yield return Push(5);
        Require(Intent.Weapon==1&&string.IsNullOrEmpty(zero.text),"Cannon zero leaked to the missile");
        yield return Pulse(KeyCode.Alpha1);
        yield return Until(OnGlass,"same saved V zero after returning to the cannon",3);
        Require(!Intent.Fire&&VcsVehicle.ShotCount==0,"Zero readout fired weapon");
        Logger.LogInfo($"ZERO GLASS pulse={measured:F1} saved={metres} live={changed:F1} label={zero.text} center={local}");
        Logger.LogInfo($"VIDEO PASS sensor scope + cab, hull click blocked, edge usable, contact picked and dropped, point={Vector3.Angle(heldVideo,Axis):0.0} noShots={noShots} seat={VcsVehicle.Seat}");
        ReleaseSeat();synthetic=false;
        foreach(var u in contactsOnRange)if(u)Spawner.i.ServerObjectManager.Destroy(u.gameObject);
        contactsOnRange.Clear();reportList.Clear();verified++;
        yield return Pause(.3f);
    }
}
