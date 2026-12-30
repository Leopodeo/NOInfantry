using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    // Called on the disposable native transport view in CargoStyleChecks.
    internal static class TransportPolishChecks
    {
        internal static void Run(NativeTransportView view)
        {
            void Check(bool valid,string message)
            {
                if(!valid)throw new InvalidOperationException("Transport UI: "+message);
            }
            Button Control(string key)=>view.AircraftControls.GetComponentsInChildren<Button>(true).Single(b=>b.name==key);
            bool Visible(string key)=>Control(key).gameObject.activeInHierarchy;
            var oldLow=Plugin.F6LowUI.Value;
            string manifest=view.Survivors.text;
            var scroller=view.AircraftControls.GetComponent<ScrollRect>();
            try
            {
                Plugin.F6LowUI.Value=true;
                view.ShowOptions(new NativeTransportView.CabinOptions{Doors=7,RopeEnabled=true});
                Check(Visible("PICK UP")&&!view.StaboButton.IsActive()&&!Visible("AUTO DEPLOY")&&!Visible("AIRDROP")&&
                    !Visible("GROUND UNLOAD")&&!view.Rope.IsActive()&&!view.LZ.IsActive(),"empty aircraft choices");
                Check(view.DoorChoices[3].IsActive()&&view.DoorChoices.Count(b=>b.IsActive())==1,"pickup doors only");

                view.ShowOptions(new NativeTransportView.CabinOptions{Doors=7,RopeEnabled=true,Squads=2,Foot=2,Full=true});
                Check(Visible("GROUND UNLOAD")&&!Visible("PICK UP"),"full cabin pickup");
                view.ShowOptions(new NativeTransportView.CabinOptions{Doors=7,RopeEnabled=true,Stabo=true,Full=true});
                Check(!Visible("PICK UP")&&view.StaboButton.IsActive(),"STABO duplicated airborne pickup");
                var load=new NativeTransportView.CabinOptions{Doors=1,RearOnly=true,Squads=2,Foot=2,Chutes=1,
                    Steerable=1,HasLZ=true,Equipment=true,Rescue=true};
                view.ShowOptions(load);
                Check(!view.DoorChoices.Any(b=>b.IsActive())&&!view.Rope.IsActive()&&view.FieldUnload.IsActive()&&
                    Visible("RETURN PILOTS AT BASE")&&Visible("CLEAR LZ")&&view.LZ.IsActive()&&view.JumpMode.IsActive(),
                    "rear ramp, pilots, field cargo or LZ");
                view.ShowOptions(new NativeTransportView.CabinOptions{Doors=7,RopeEnabled=true,Attached=true,Squads=2,
                    Foot=2,Chutes=1});
                Check(Visible("AIRDROP")&&view.Rope.IsActive()&&view.RopeStow.IsActive()&&!view.JumpMode.IsActive()&&
                    !Visible("CLEAR LZ")&&!view.LZ.IsActive(),"ordinary parachute or rope actions");
                Plugin.F6LowUI.Value=false;
                view.ShowOptions(new NativeTransportView.CabinOptions{Pods=true,Squads=1,Chutes=1,Steerable=1,Foot=1});
                Check(Visible("AIRDROP")&&!Visible("GROUND UNLOAD")&&!Visible("PICK UP")&&!view.Rope.IsActive()&&!Visible("READY TROOPS"),
                    "drop pods exposed ground choices");

                view.Survivors.text=string.Join("\n",Enumerable.Repeat("Infantry Squad   /   8 aboard",45));
                load.Manifest=true;
                view.ShowOptions(load);
                Canvas.ForceUpdateCanvases();
                Check(view.AircraftControls.GetComponentsInChildren<ScrollRect>(true).Length==1&&
                    scroller.content.rect.height>scroller.viewport.rect.height+125,"long manifest scroll");
                scroller.content.anchoredPosition=new Vector2(0,125);
                load.Rescue=false;
                view.ShowOptions(load);
                Check(Mathf.Abs(scroller.content.anchoredPosition.y-125)<.1f,"passenger change reset scroll");
            }
            finally
            {
                Plugin.F6LowUI.Value=oldLow;
                view.Survivors.text=manifest;
                scroller.content.anchoredPosition=Vector2.zero;
                view.ShowOptions(new NativeTransportView.CabinOptions{Doors=7,RopeEnabled=true,
                    Squads=2,Foot=2,Chutes=1,Steerable=1,Manifest=true});
            }
        }
    }
}