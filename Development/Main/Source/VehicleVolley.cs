using UnityEngine;
using System.Collections.Generic;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Snapshot membership on FIRE. The single active card and every
        // physical launch still pass the normal, authoritative station gates.
        static readonly List<Unit> volley=new(12);
        static bool volleyActive,awaitingShot,spaceLatched,padTrigger;
        static int volleyBase,volleyIndex,volleyFired,volleySkipped;
        // A short annotation on selected tracks is a launch receipt. It is
        // never used for target validation and never implies a confirmed hit.
        static readonly Dictionary<Unit,bool> rippleMarks=new(12);
        static float receiptsUntil;
        static void ForgetReceipts(){rippleMarks.Clear();receiptsUntil=0;}
        static void ReceiptFor(Unit target,bool sent)
        {
            if(target)rippleMarks[target]=sent;
        }
        static void PaintReceipt(Unit target,Vector2 p)
        {
            if(!target||(!volleyActive&&Time.unscaledTime>=receiptsUntil)||
                !rippleMarks.TryGetValue(target,out bool sent))return;
            float y=p.y-12;
            if(y<chart.y+2)y=p.y+12;
            float x=p.x-5;
            if(sent)Tile(x,y-1,10,3,deckGreen);
            else {Tile(x,y-1,4,3,deckOrange);Tile(x+6,y-1,4,3,deckOrange);}
        }
        static float volleyDeadline,ackDeadline,nextPulse,unavailableAt;
        static float VolleyLimit()
        {
            var w=CurrentMount.Weapon;
            float cycle=Mathf.Max(F.Get<float>(w,"fireInterval"),F.Get<float>(w,"reloadTime"));
            return Time.time+Mathf.Clamp(cycle+10f,14f,80f);
        }
        static bool MultipleMissiles=>CurrentMount?.Missile==true&&targets.Count>1;
        static int VolleyLeft=>volley.Count-volleyIndex;
        static void ResetVolley()
        {
            volley.Clear();volleyActive=awaitingShot=false;
            volleyIndex=volleyFired=volleySkipped=0;unavailableAt=-1;
        }
        static void HaltVolley(string note)
        {
            if(!volleyActive)return;
            // Input (X, view change) can arrive after the host has
            // expended a round but before our next poll of its shot counter.
            // Account for that launch without advancing to another target.
            if(awaitingShot&&mine!=null&&mine.Shots==volleyBase+1&&volleyIndex<volley.Count)
            {
                ReceiptFor(volley[volleyIndex],true);volleyFired++;awaitingShot=false;
            }
            receiptsUntil=Time.unscaledTime+6f;
            string tally=volleyFired+" FIRED"+(volleySkipped>0?"  "+volleySkipped+" SKIPPED":"");
            Vcs.Notify("RIPPLE   /   "+tally+"   "+(awaitingShot?"UNCONFIRMED":note));
            ResetVolley();ResetTrigger();spaceLatched=true;nextPaint=0;
        }
        static void CommitVolley()
        {
            if(volleyActive||!MultipleMissiles||!HandFire||mine.Order==null||
                mine.Order.Lost||mine.Order.Salvo?.Running==true||mine.Loaded+mine.Reserve<=0)
            {CabCue(denied:true);return;}
            ResetVolley();ForgetReceipts();
            foreach(var u in targets)if(u&&!u.disabled&&!volley.Contains(u))volley.Add(u);
            if(volley.Count==0)return;
            ResetTrigger();spaceLatched=true;
            volleyActive=true;volleyBase=mine.Shots;nextPulse=0;
            volleyDeadline=VolleyLimit();
            CabCue("VehicleLever");nextPaint=0;
        }
        static void AdvanceVolley(bool fired)
        {
            ReceiptFor(volley[volleyIndex],fired);
            if(fired)volleyFired++;else volleySkipped++;
            awaitingShot=false;
            while(++volleyIndex<volley.Count)
            {
                var next=volley[volleyIndex];
                if(!next||next.disabled||!ChoosePrimary(next,default))
                {ReceiptFor(next,false);volleySkipped++;continue;}
                targets.Remove(next);targets.Insert(0,next);
                volleyBase=mine.Shots;nextPulse=Time.time+.12f;
                unavailableAt=-1;volleyDeadline=VolleyLimit();
                return;
            }
            HaltVolley("COMPLETE");
        }
        static bool VolleyPulse(Station l,bool suspended)
        {
            if(!volleyActive)return false;
            var order=l.Order;
            if(suspended||!HandFire||order==null||order.Weapon!=l.Input.Weapon||
                CurrentMount?.Missile!=true||(!Host&&Time.unscaledTime-l.Last>VehicleRules.Grace))
            {HaltVolley("CANCELLED");return false;}
            // Never resend an unacknowledged edge. The remote pose counter,
            // not a launch sound or locally estimated timer, confirms a shot.
            if(awaitingShot)
            {
                if(l.Shots==volleyBase+1)AdvanceVolley(true);
                else if(Time.unscaledTime>=ackDeadline||l.Shots!=volleyBase)HaltVolley("CHECK LINK");
                return false;
            }
            if(order.Track!=volley[volleyIndex]||l.Shots!=volleyBase){HaltVolley("CHANGED");return false;}
            if(order.Lost||!order.Track||order.Track.disabled||l.Signal==VehicleSignal.Lost)
            {AdvanceVolley(false);return false;}
            if(l.Loaded+l.Reserve<=0||l.Signal==VehicleSignal.Empty)
            {HaltVolley("STOPPED");return false;}
            // The outgoing missile or a momentary obstruction can block
            // the next channel. Keep the trigger cold until a fresh clear
            // solution. An inaccessible mark must not cancel other marks.
            if(l.Signal==VehicleSignal.Friendly||l.Signal==VehicleSignal.Parked)
            {HaltVolley(Indicator(l));return false;}
            if(Time.time>volleyDeadline){AdvanceVolley(false);return false;}
            if(l.Signal is VehicleSignal.Blocked or VehicleSignal.Outside or VehicleSignal.TooFar or
                VehicleSignal.TooNear or VehicleSignal.NoSolution or VehicleSignal.AzLimit or VehicleSignal.ElLimit or
                VehicleSignal.Masked or VehicleSignal.Above or VehicleSignal.Below or VehicleSignal.Cold or VehicleSignal.Fast or
                VehicleSignal.Silent or VehicleSignal.RadarLost)
            {
                if(unavailableAt<0)unavailableAt=Time.time;
                if(Time.time-unavailableAt>=1.35f)AdvanceVolley(false);
                return false;
            }
            unavailableAt=-1;
            if(l.Signal!=VehicleSignal.Ready||Time.time<nextPulse||l.Loaded<=0)return false;
            awaitingShot=true;ackDeadline=Time.unscaledTime+2.5f;
            return true;
        }

        static bool NeedsStationary(Station l)
        {
            if(l==null||l.Door||!l.Ground)return false;
            return l.Desk==OperatorDesk.Artillery||l.Unit.definition.jsonKey is
                "Truck2-LADS" or "Truck2-CRAM" or "Truck2-RSAM" or "HLT-MART" or "Truck2-MLRS" or "HLT-TBM" or "Truck2-TBM";
        }
        static bool SoloStop(Station l)=>l.Role==VehicleSeat.Gunner&&NeedsStationary(l)&&
            (l==mine?!Crewed(l.Unit,VehicleSeat.Driver)&&!Crewed(l.Unit,VehicleSeat.Commander):FreeDriver(l));
        static void EnsureStationary(Station l)
        {
            if(!NeedsStationary(l)||l.ParkBrake||Handling(l.Ground))return;
            if(l.Helm||SoloStop(l))
            {
                l.Park();
                if(Host)StartDrive(l);
                l.Next=0;
            }
            else Vcs.Notify("Fire control   /   waiting for driver to stop");
        }
        static bool CrewHotkeys()
        {
            if(!mine.Stabilized)return false;
            if((Down(KeyCode.X)||VcsPad.CrewModifier&&VcsPad.Back)&&(mine.Order!=null||volleyActive))
            {
                // X is cease first while a burst is under way. Preserve its
                // receipts and selection. A subsequent X clears the mark set.
                if(volleyActive)HaltVolley("CANCELLED");else DropLock(mine,false);
                return true;
            }
            if(console||overlayPointer||transition>.002f)return false;
            if(inside&&!peeking&&VcsPad.CrewModifier&&(VcsPad.Up||VcsPad.Down))
            {
                desiredFov=Mathf.Clamp(desiredFov+(VcsPad.Up?-6f:6f),26,68);
                return true;
            }
            if((VcsPad.TrackDown&&!VcsPad.CrewModifier||Down(KeyCode.E)&&!Held(KeyCode.LeftShift)&&!Held(KeyCode.RightShift))&&
               (inside||peeking||ChaseLook)&&mine.Weapons)
            {SightLock();return true;}
            return false;
        }
        static bool SpaceFireMode=>!Door&&HandFire&&
            (inside&&!peeking||console&&operatorPage||OpticActive);
        static bool CanCabFire=>inside&&!peeking&&!console&&monitor!=null&&monitor.Source==0&&monitor.LensEye;
        static void CrewTriggers(Station l,bool suspended,bool fire,bool orbiting,bool blocked,bool observing)
        {
            ref var x=ref l.Input;
            var op=l.Order;
            // An RT gesture started while slewing cannot become a shot
            // because the modifier arrived late. A fresh edge is required.
            if(!inside||peeking||blocked||suspended||!VcsPad.CrewModifier||!VcsPad.Fire)padTrigger=false;
            else if(VcsPad.FireDown&&HandFire)padTrigger=true;
            bool space=Held(KeyCode.Space)||padTrigger;
            bool field=OpticActive&&!blocked&&!observing;
            bool panel=operatorPage&&(console||overlayPointer);
            bool keyboard=!suspended&&SpaceFireMode&&(!console||operatorPage&&(reaching||transition>.97f))&&
                (op!=null||CanCabFire||field)&&(!overlayPointer||panel);
            bool firstSpace=keyboard&&space&&!spaceLatched;
            if(!space)spaceLatched=false;
            else if(!keyboard)spaceLatched=true;
            bool cannot=suspended||!l.Weapons||x.AutoGun;
            if(cannot)
            {
                if(volleyActive)HaltVolley("CANCELLED");
                if(op!=null)
                {
                    if(!l.Weapons||x.AutoGun)CancelOrder(l);
                    else if(op.Salvo?.Running==true)EndSalvo(l,"CEASED");
                }
                // A paused or obscured view suppresses the trigger. Keep the
                // validated report through a map check or a focus change.
                ResetTrigger();spaceLatched=space;
                // The AI owns fire, not the input edge. Observe a released
                // trigger here too, or AUTO re-latches safety on every frame
                // and the next press can never request the manual station.
                if(!fire&&!blocked&&!observing&&!suspended&&l.Weapons&&x.AutoGun&&
                    Time.unscaledTime-lastSeat>.20f)safe=false;
                return;
            }
            bool mouse=field&&fire&&!safe;
            bool key=keyboard&&space&&!spaceLatched;
            bool click=panel&&triggerKey;
            if(op!=null)
            {
                if(op.Salvo?.Running==true)
                {
                    TickSalvo(l);
                    x.Fire=panel&&triggerKey&&!op.Lost&&l.Signal==VehicleSignal.Ready;
                    return;
                }
                if(MultipleMissiles||volleyActive)
                {
                    bool running=volleyActive;
                    if(!running&&!op.Lost&&(firstSpace||mouse&&!l.Pressed||click))CommitVolley();
                    bool context=panel||field||inside&&!peeking;
                    x.Fire=VolleyPulse(l,!context);
                    // Inhibit a held trigger on completion, never a new LMB
                    // edge on an idle, armed sight with multiple selections.
                    if(running&&!volleyActive){safe=true;spaceLatched=space;}
                    else if(space&&!volleyActive)spaceLatched=true;
                    return;
                }
                // A preset single-track artillery mission keeps its own quantity.
                if(panel&&ArtilleryDesk&&op.Salvo?.Size>1)
                {
                    if(firstSpace&&!op.Lost)SalvoKey(8);
                    if(space)spaceLatched=true;
                    x.Fire=false;return;
                }
                bool held=panel&&HoldingKeyFire(l);
                x.Fire=!op.Lost&&(mouse||key||(click||held)&&l.Signal==VehicleSignal.Ready);
                if(!x.Fire&&op.Lost)l.PressUntil=0;
                return;
            }
            if(key&&(field||inside&&!console&&monitor?.Source==0))AimAtSight(l);
            x.Fire=mouse||key;
            if(orbiting||observing)l.PressUntil=0;
        }
    }
}
