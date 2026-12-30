using HarmonyLib;
using UnityEngine;
using System;

namespace NOInfantry.Squads
{
    // One owner of the native low-light volume. The crew may use goggles
    // above the hatch. The thermal channel has its own video pipeline.
    [HarmonyPatch(typeof(NightVision),"SetActive")]
    internal static class CrewNightVision
    {
        static readonly Action<NightVision,bool> apply=AccessTools.MethodDelegate<Action<NightVision,bool>>(
            AccessTools.Method(typeof(NightVision),"SetActive"));
        static NightVision restore;
        static Behaviour volume;
        static bool original,wanted,setting;
        static bool Crew=>VcsVehicle.Active&&!VcsVehicle.Door&&VcsVehicle.Seat!=VehicleSeat.Passenger;
        static bool Prefix(bool __0)=>setting||!Crew;
        internal static bool Active=>wanted&&volume&&volume.enabled;
        static void Set(bool on)
        {
            if(!restore||!volume||restore!=NightVision.i||!LevelInfo.i||volume.enabled==on)return;
            setting=true;
            try{apply(restore,on);}finally{setting=false;}
        }
        internal static void Enter()
        {
            var n=NightVision.i;
            if(!n||!Crew||!LevelInfo.i)return;
            if(n!=restore||!volume)
            {
                restore=n;
                volume=F.Get<Behaviour>(n,"postProcessing");
                original=volume&&volume.enabled;
                wanted=false;
            }
            Set(false);
        }
        internal static void Sync(bool outside)
        {
            if(!Crew)return;
            if(!restore||!volume||restore!=NightVision.i)Enter();
            if(outside&&!VcsView.Blocked&&!Input.GetKey(KeyCode.LeftAlt)&&!Input.GetKey(KeyCode.RightAlt)&&
                (Input.GetKeyDown(KeyCode.N)||GameManager.playerInput!=null&&GameManager.playerInput.GetButtonDown("Night Vis")))
                wanted=!wanted;
            Set(outside&&wanted);
        }
        internal static void Exit()
        {
            if(Crew)return;
            Set(original);
            restore=null;volume=null;wanted=original=false;
        }
    }
}
