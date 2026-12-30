using System;
using System.Collections;
using HarmonyLib;
using NOInfantry.Squads;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Btn=UnityEngine.InputSystem.LowLevel.GamepadButton;

// A virtual Input System device in the isolated game process. No physical
// controller, desktop mouse or key remapping is needed by this test.
public sealed partial class VcsPeerTest
{
    Gamepad crewController;
    void DropController()
    {
        if(crewController!=null&&crewController.added)InputSystem.RemoveDevice(crewController);
        crewController=null;
    }
    IEnumerator ControllerPulse(GamepadState buttons,float duration=.06f)
    {
        InputSystem.QueueStateEvent(crewController,buttons);
        yield return Pause(duration,2);
        InputSystem.QueueStateEvent(crewController,new GamepadState());
        yield return Pause(.12f,4);
    }
    IEnumerator PadSeat(Sample sample)
    {
        stage="Create controller";synthetic=true;pixel=new Vector3(-50,-50);
        probes.Patch(AccessTools.Method(typeof(VcsPad),"Tick"),transpiler:new HarmonyMethod(typeof(VcsPeerTest),nameof(IsolatedInput)));
        crewController=InputSystem.AddDevice<Gamepad>();
        if(!crewController.enabled)InputSystem.EnableDevice(crewController);
        crewController.MakeCurrent();
        VcsVehicle.Take(hull,VehicleSeat.Gunner);
        yield return Until(()=>VcsVehicle.Active&&VcsVehicle.Seat==VehicleSeat.Gunner&&VcsView.Camera,"crew occupied");
        yield return Pause(.6f);
        Require(TriggerIdle&&!Intent.AutoGun&&!VcsVehicle.OpticActive&&Field<bool>("seatVisible"),"Fresh cab");
        // WithButton mutates the struct. Starting from a reused RB value
        // would hold D-pad up and LB forever and turn the safety back on.
        GamepadState RB()=>new GamepadState().WithButton(Btn.RightShoulder);
        var lb=new GamepadState().WithButton(Btn.LeftShoulder);
        stage="Cab D-pad";
        yield return ControllerPulse(RB().WithButton(Btn.DpadUp));
        yield return Until(()=>VcsPad.Last&&VcsView.Camera.fieldOfView<64,"Zoom with RB",4);
        Require(TriggerIdle,"Cab zoom disturbed trigger");
        var head=Field<Vector2>("head");
        var start=Axis;
        stage="Cab RT";
        yield return ControllerPulse(new GamepadState{rightTrigger=1,rightStick=new Vector2(.35f,.83f)},.23f);
        yield return Pause(.4f);
        Require(Vector3.Angle(start,Axis)>4&&Axis.y>.06f&&Vector2.Distance(head,Field<Vector2>("head"))<.2f,"Slew or head isolation "+Axis);
        rangeVehicle=hull;launches.Clear();
        PlaceAircraft(0,hull.transform.position+Axis*1450);
        yield return Pause(.58f);
        stage="Cab LB";
        yield return ControllerPulse(lb);
        Require(Primary==airTargets[0]&&Card!=null&&TriggerIdle,"LB lock");
        yield return WaitReady();
        Require(TriggerIdle&&Primary==airTargets[0]&&VcsVehicle.ShotCount==0,"LB lock must wait for an explicit trigger");
        yield return Capture(sample,'C',"CabPad");
        stage="Late modifier";
        InputSystem.QueueStateEvent(crewController,new GamepadState{rightTrigger=1});
        yield return Pause(.25f);
        yield return ControllerPulse(new GamepadState{rightTrigger=1}.WithButton(Btn.RightShoulder),.22f);
        Require(VcsVehicle.ShotCount==0&&TriggerIdle&&Primary==airTargets[0],"Late modifier fired");
        stage="Scoped RS";
        yield return ControllerPulse(new GamepadState{leftTrigger=1});
        yield return Pause(.3f);
        Require(VcsVehicle.OpticActive,"LT did not latch");
        yield return ControllerPulse(new GamepadState{rightStick=new Vector2(.83f,.1f)},.32f);
        Require(Primary==airTargets[0]&&Field<bool>("sightBrowsing"),"Lost pad track after panning");
        yield return ControllerPulse(new GamepadState().WithButton(Btn.RightStick));
        Require(VcsVehicle.OpticActive&&Primary==airTargets[0]&&Vector3.Angle(Axis,VcsView.Camera.transform.forward)<.85f,"Scoped stick click");
        yield return Capture(sample,'C',"SightPad");
        yield return ControllerPulse(new GamepadState().WithButton(Btn.East));
        yield return Pause(.28f);
        Require(!VcsVehicle.OpticActive&&TriggerIdle,"B did not return to cab");
        stage="Fire pad";
        liveWindow=true;
        yield return WaitReady();
        InputSystem.QueueStateEvent(crewController,RB());
        yield return Pause(.1f);
        Require(TriggerIdle&&VcsPad.CrewModifier&&!VcsPad.Fire,"RB alone has changed the station");
        InputSystem.QueueStateEvent(crewController,new GamepadState{rightTrigger=1}.WithButton(Btn.RightShoulder));
        for(int frame=0;frame<16;frame++)
        {
            yield return null;
            if(frame<4||frame%4==0)Logger.LogInfo($"PAD frame={frame} rt={VcsPad.Fire} down={VcsPad.FireDown} mod={VcsPad.CrewModifier} edge={Field<bool>("padTrigger")} latch={Field<bool>("spaceLatched")} console={VcsVehicle.ConsoleOpen} fire={Intent.Fire} signal={Signal} shots={VcsVehicle.ShotCount} seat={Field<bool>("inside")}");
        }
        InputSystem.QueueStateEvent(crewController,new GamepadState());
        yield return Pause(.12f,4);
        Logger.LogInfo($"PAD release rt={VcsPad.Fire} mod={VcsPad.CrewModifier} fire={Intent.Fire} signal={Signal} shots={VcsVehicle.ShotCount}");
        Require(VcsVehicle.ShotCount>0&&!Intent.Fire,"RB RT fire or release");
        int count=VcsVehicle.ShotCount;
        yield return Pause(.25f);
        Require(VcsVehicle.ShotCount==count,"Shot after RT release");
        yield return ControllerPulse(RB().WithButton(Btn.East));
        Require(Card==null&&Selection.Count==0&&TriggerIdle,"Pad clear");
        Require(VcsVehicle.ShotCount==count,"Pad clear changed shot count");
        Logger.LogInfo($"PAD PASS {key} actions with {count} observed shots");
        rangeVehicle=null;TakeDown(0);DropController();
        yield return Pause(.12f);
        ReleaseSeat();yield return Pause(.1f);synthetic=liveWindow=false;
        verified++;
    }
}
