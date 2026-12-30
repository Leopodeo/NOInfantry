using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The program lives only at the player's desk, on this exact order.
        // Each pulse is an ordinary trigger edge. The server still validates
        // the mark, operator, store, clearance and cycle before every shot.
        // No background fire command survives a disconnected client.
        sealed class SalvoProgram
        {
            internal int Size=1,Remaining,Confirmed;
            internal float Deadline,AckUntil,Next,SettleUntil;
            internal uint AckFrame;
            internal bool Awaiting;
            internal string Result;
            internal bool Running=>Remaining>0;
        }

        static bool SalvoControl(Station l)
        {
            var op=l?.Order;
            if(op==null||op.Lost||l.Desk!=OperatorDesk.Artillery||!l.Weapons||
                op.Weapon!=l.Input.Weapon||op.Weapon>=l.Mounts.Length)return false;
            var m=l.Mounts[op.Weapon];
            // Avoid programming an auxiliary rapid-fire gun. A short buffered
            // press must not emit several rounds before the next host tick.
            return Suitable(l,m)&&(m.Missile?op.Contact!=0:
                m.Weapon is Gun g&&(g.info.fireInterval>=.25f||F.Get<MissileDefinition>(g,"guidedProjectile")));
        }
        static bool SalvoStock(Station l,SalvoProgram s)=>
            s==null||s.Size<=1||l.Loaded+l.Reserve>=(s.Running?s.Remaining:s.Size);
        static bool SalvoAvailable(int key,out bool enabled)
        {
            enabled=false;
            var op=mine.Order;
            var s=op?.Salvo;
            if(s?.Running==true)
            {
                if(key==8){enabled=true;return true;} // CEASE remains live during reload
                if(key==4)return true;
            }
            if(key==4&&SalvoControl(mine)){enabled=true;return true;}
            return key==8&&!SalvoStock(mine,s);
        }

        // L5 is the store selector until a mark is placed. The mark binds the
        // selected store, so its key can then set quantity between programs.
        static bool SalvoKey(int key)
        {
            var l=mine;
            var op=l.Order;
            if(op==null)return false;
            var s=op.Salvo;
            if(key==4&&SalvoControl(l))
            {
                s=op.Salvo??=new SalvoProgram();
                s.Size=s.Size switch{1=>2,2=>3,3=>6,_=>1};
                s.Result=null;
                CabCue();return true;
            }
            if(s==null)return false;
            if(s.Running&&key==8)
            {
                EndSalvo(l,"CEASED");CabCue();return true;
            }
            if(key!=8||s.Size==1)return false;
            if(op.Lost||!SalvoControl(l)||!SalvoStock(l,s)||l.Signal!=VehicleSignal.Ready)
            {CabCue(denied:true);return true;}
            s.Result=null;s.Remaining=s.Size;s.Confirmed=l.Shots;
            s.Awaiting=false;s.Next=s.SettleUntil=0;s.Deadline=Time.time+3;
            CabCue();return true;
        }
        static void EndSalvo(Station l,string result)
        {
            var op=l?.Order;
            if(op?.Salvo==null)return;
            var s=op.Salvo;
            s.Remaining=0;s.Awaiting=false;s.Result=result;
            l.Input.Fire=false;l.PressUntil=0;l.Pressed=false;
            if(l==mine){ResetTrigger();spaceLatched=true;}
            if(Host)StopFire(l);
        }
        static void TickSalvo(Station l)
        {
            var op=l.Order;
            var s=op?.Salvo;
            if(s==null||!s.Running)return;
            // The console can be in reach (Alt) or close-up (F). A sight
            // handoff is an explicit end to automatic trigger pulses.
            if((!console&&!overlayPointer)||!operatorPage||l!=mine||op.Lost||!SalvoControl(l)||l.Input.AutoGun||
                Pending||DynamicMap.mapMaximized||VcsView.InMenu||Time.timeScale<=0||VcsDeployment.Open)
            {EndSalvo(l,"CEASED");return;}
            if(!Host&&Time.unscaledTime-l.Last>VehicleRules.Grace)
            {EndSalvo(l,"LINK LOST");return;}
            if(op.Contact!=0&&!Report(l,op.Track,out _))
            {EndSalvo(l,"TRACK LOST");return;}
            // A late pose is evidence of a past shot, never permission to
            // resume a program whose acknowledgement window already elapsed.
            if(s.Awaiting&&Time.unscaledTime>s.AckUntil){EndSalvo(l,"NO RESPONSE");return;}
            if(Time.time>s.Deadline){EndSalvo(l,"TIMED OUT");return;}
            // A gun queues its emission and a launcher may reject a trigger.
            // Count only native SpawnBullet / confirmed launcher expenditure,
            // never a click or an estimate based on nominal firing rate.
            if(s.Awaiting&&l.Shots==s.Confirmed+1)
            {
                s.Confirmed=l.Shots;s.Awaiting=false;s.AckFrame=l.Frame;
                if(--s.Remaining==0){EndSalvo(l,"COMPLETE");return;}
                var store=l.Mounts[op.Weapon].Weapon;
                float cycle=Mathf.Max(F.Get<float>(store,"fireInterval"),F.Get<float>(store,"reloadTime"));
                s.Deadline=Time.time+Mathf.Clamp(cycle*1.5f+6f,20f,90f);
                s.Next=Time.time+.14f;
                s.SettleUntil=Time.time+1.25f;
                return; // always release the trigger between rounds
            }
            if(l.Shots!=s.Confirmed){EndSalvo(l,"CHECK STORE");return;}
            switch(l.Signal)
            {
                // Native cannon recoil briefly exceeds the movement limit.
                // Keep the program only after a confirmed emission, without
                // overriding the host's halt, aim or reload interlocks.
                case VehicleSignal.Halt:
                    if(Time.time<=s.SettleUntil&&Mathf.Abs(l.Input.Throttle)<.07f&&Mathf.Abs(l.Input.Turn)<.07f)return;
                    EndSalvo(l,"STOP VEHICLE");return;
                case VehicleSignal.Reload:case VehicleSignal.Aligning:
                case VehicleSignal.Deploying:case VehicleSignal.Waiting:case VehicleSignal.Tracking:return;
                case VehicleSignal.Ready:break;
                default:EndSalvo(l,Indicator(l));return;
            }
            if(s.Awaiting||Time.time<s.Next||l.Loaded<1)return;
            // The pose that confirmed the previous shot may still carry the
            // pre-shot READY flag. Wait for a later host frame after it.
            if(!Host&&s.Remaining<s.Size&&!VehicleRules.Newer(l.Frame,s.AckFrame))return;
            if(l.Loaded+l.Reserve<s.Remaining){EndSalvo(l,"LOW AMMO");return;}
            // Never retry an unacknowledged pulse. A delayed packet must not
            // create an extra shot or quietly restart a stopped fire mission.
            triggerKey=true;
            s.Awaiting=true;s.AckUntil=Time.unscaledTime+2.5f;
        }

        static string ProgramName=>CurrentMount?.Missile==true?"RIPPLE":"SALVO";
        static void SalvoLegend(int key,ref string label,ref string note,ref bool live,ref Color32 tint)
        {
            var s=mine.Order?.Salvo;
            if(key==4&&SalvoControl(mine))
            {
                label=ProgramName;note=s==null||s.Size==1?"SINGLE":s.Size+" ROUNDS";
                live=s!=null&&s.Size>1;tint=SalvoStock(mine,s)?phosphor:deckOrange;
            }
            if(key!=8||s==null||s.Size<=1)return;
            if(s.Running){label="CEASE";note=s.Remaining+" LEFT";tint=deckOrange;live=true;}
            else if(!SalvoStock(mine,s))note="LOW AMMO";
            else if(live)note=s.Size+" ROUNDS";
        }
        static bool SalvoStatus(OperatorOrder op,bool lost,string status)
        {
            var s=op?.Salvo;
            if(s==null||s.Size<=1||lost)return false;
            string line=ProgramName+"   "+(s.Running?s.Remaining+" LEFT":s.Size+" RDS");
            string result=s.Result??(!s.Running&&!SalvoStock(mine,s)?"LOW AMMO":
                s.Awaiting&&mine.Signal==VehicleSignal.Ready?"FIRING":
                s.Running&&mine.Signal==VehicleSignal.Halt&&Time.time<=s.SettleUntil?"SETTLING":status);
            DataRow(5,line,result,s.Result=="COMPLETE"?deckGreen:s.Result!=null||result=="LOW AMMO"?deckOrange:Status(mine),16);
            return true;
        }
        static string SalvoHint(string fallback)
        {
            if(!SalvoControl(mine))return fallback;
            var s=mine.Order.Salvo;
            if(s?.Running==true)return "R4   CEASE FIRE     /     L4   CLEAR MARK";
            if(!SalvoStock(mine,s))return "L5   REDUCE SIZE     /     LOW AMMO";
            return s!=null&&s.Size>1?"R4   FIRE "+s.Size+"     /     L5   CHANGE SIZE":
                "L5   "+ProgramName+" SIZE     /     R4   FIRE";
        }
    }
}
