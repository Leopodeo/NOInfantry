using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The game's Gun counts time remaining, while MissileLauncher reports
        // elapsed time. A long between-round interval can also be the only
        // reload on a multi-cell vehicle. Read all timers on the simulator.
        static void SampleCycle(Station seat,Weapon weapon)
        {
            seat.CycleLength=seat.CycleLeft=0;
            seat.CycleSample=Time.time;
            if(!seat.Weapons||seat.Door||seat.Input.AutoGun||!weapon||
                !(weapon is Gun||weapon is MissileLauncher))return;
            float last=F.Get<float>(weapon,"lastFired");
            float interval=F.Get<float>(weapon,"fireInterval");
            float now=Time.timeSinceLevelLoad;
            // The first artillery round can still be waiting for Gun.FixedUpdate
            // to queue it. A zero lastFired is a valid mission-start timestamp.
            bool starting=last==0&&seat.Desk==OperatorDesk.Artillery&&weapon is Gun&&
                F.Get<float>(weapon,"queuedBullets")<1f;
            if(interval>=.25f&&(last>0||starting)&&now>=last&&now-last<interval&&seat.Loaded+seat.Reserve>0)
            {
                seat.CycleLength=interval;
                seat.CycleLeft=interval-(now-last);
            }
            float remaining;
            if(weapon is Gun)remaining=F.Get<float>(weapon,"timeUntilReload");
            else
            {
                if(!F.Get<bool>(weapon,"reloadInProgress"))return;
                // The native reload task finishes at the later of its start
                // and lastFired + reloadTime, including a late resupply.
                remaining=last+F.Get<float>(weapon,"reloadTime")-now;
                // The native coroutine checks at one-second intervals.
                // Keep the bar in its terminal step until it actually ends.
                if(remaining<=0)remaining=.01f;
            }
            if(!(remaining>seat.CycleLeft))return;
            float length=F.Get<float>(weapon,"reloadTime");
            if(!(length>0))return;
            seat.CycleLength=length;
            seat.CycleLeft=Mathf.Min(length,remaining);
        }

        // Apply only to private ground-operator poses. Neither the update
        // rate nor delivery jitter should make one continuous cycle rewind.
        // A new shot, slot or loader duration starts its own display clock.
        static void ReadCycle(Station l,byte[] b,int shots)
        {
            float length=System.BitConverter.ToSingle(b,16),left=System.BitConverter.ToSingle(b,20);
            float now=Time.time;
            if(!l.Weapons||l.Input.AutoGun||b[27]!=l.Input.Weapon||
                !(length>0&&left>0&&left<=length)||float.IsInfinity(length))left=length=0;
            else if(l.SupplySlot==b[27]&&l.Shots==shots&&l.CycleLength==length&&l.CycleLeft>0)
            {
                float elapsed=now-l.CycleSample;
                if(elapsed>0&&elapsed<VehicleRules.Grace)
                    left=Mathf.Min(left,Mathf.Max(.01f,l.CycleLeft-elapsed));
            }
            l.CycleSample=now;l.CycleLength=length;l.CycleLeft=left;
        }

        // Only the local operator receives private ammunition and timing.
        // Never carry a bar across a slot change, handback or missing stream.
        static bool ReloadProgress(Station l,out float fraction,out float seconds)
        {
            fraction=seconds=0;
            if(l==null||l!=mine||!l.Weapons||l.Door||l.Input.AutoGun||
                l.SupplySlot!=l.Input.Weapon||!(l.CycleLength>0&&l.CycleLeft>0&&l.CycleLeft<=l.CycleLength)||
                !Host&&Time.unscaledTime-l.Last>VehicleRules.Grace)return false;
            seconds=Mathf.Max(Mathf.Min(.01f,l.CycleLeft),l.CycleLeft-Mathf.Max(0,Time.time-l.CycleSample));
            fraction=Mathf.Clamp01(1f-seconds/l.CycleLength);
            return true;
        }

        static int lastTenth;
        static string cycleLabel;
        static string CycleLabel(float seconds)
        {
            int tenth=Mathf.Max(1,Mathf.CeilToInt(seconds*10));
            if(tenth!=lastTenth){lastTenth=tenth;cycleLabel=(tenth*.1f).ToString("0.0")+" S";}
            return cycleLabel;
        }
    }
}
