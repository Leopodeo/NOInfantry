using System;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Receipt=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    // One authenticated command channel for the wheel, optics and casualty care.
    // The host resolves the actual member, sight line and nearby patient. No client
    // can provide a hit, damage, path, aircraft assignment or a healing amount.
    [HarmonyPatch]
    internal static class VcsTactical
    {
        internal const byte Action=100,MedicalReport=101,LaserReport=102,SquadReport=103;
        sealed class ReceiptCache
        {
            internal uint Token;
            internal Receipt Last;
        }
        static ConditionalWeakTable<Squad,ReceiptCache> receipts=new();
        static uint pending,token;
        static float sentAt,began,nextAid;
        static bool command,helping,discardUntilRelease;
        static int selected=-1,frame=-1,padFrame=-2;
        static Vector2 cursor,padStick;
        static bool padHeld,padAid,padDrag,padLaser,padStrike;
        static Unit hover;
        static GlobalPosition mark;
        static bool hasMark;
        static readonly System.Collections.Generic.List<Unit> strikeTracks=new();
        static uint selectionToken;
        static Squad observer;
        internal static int StrikeCount=>strikeTracks.Count;
        internal static Unit StrikeTrack(int i)=>strikeTracks[i];
        static void ValidateTracks(Squad s)
        {
            if(!s||s!=observer||!s.Vehicle||s.Mode!=SquadMode.Ground||VcsLink.Assignment(s)!=selectionToken)
            {
                strikeTracks.Clear();observer=s;selectionToken=s?VcsLink.Assignment(s):0;return;
            }
            for(int i=strikeTracks.Count-1;i>=0;i--)
                if(!NativeContacts.KnownEnemy(s.Vehicle.NetworkHQ,strikeTracks[i]))strikeTracks.RemoveAt(i);
        }
        static bool SelectStrike(Squad s)
        {
            Pick(s);
            if(VcsRecon.UnlockArea(SurfaceTarget)){VcsRecon.CancelSupport();return true;}
            if(!SurfaceTarget||!NativeContacts.KnownEnemy(s.Vehicle.NetworkHQ,hover))
                return Feedback("Aim at a reported surface contact   /   X clears selection");
            int i=strikeTracks.IndexOf(hover);
            if(i>=0)strikeTracks.RemoveAt(i);
            else
            {
                if(strikeTracks.Count>=TacticalRules.MaxStrikeTracks)return Feedback("Air support   /   Selection full");
                strikeTracks.Add(hover);
            }
            Vcs.Notify((i<0?"Selected   /   ":"Removed   /   ")+hover.unitName+"   /   "+StrikeCount+" marked");
            VcsAudio.Cue(2);return true;
        }
        internal static bool Open=>command&&Time.unscaledTime-began>=TacticalRules.OpenAfter;
        internal static bool Blocked=>VcsRecon.DeskOpen||VcsRecon.DeskClosedThisFrame||command||helping||discardUntilRelease&&frame==Time.frameCount;
        internal static int Selected=>selected;
        internal static Vector2 Cursor=>cursor;
        internal static bool Helping=>helping;
        internal static bool PadAidHeld=>padFrame==Time.frameCount&&padAid;
        internal static bool AimingTarget=>hover;
        internal static bool SurfaceTarget=>hover&&!(hover is Aircraft||hover is Missile);
        internal static bool HasMark=>hasMark;

        internal static void Pad(bool commandHeld,Vector2 rightStick,bool aidHeld,bool dragPressed,bool laserPressed,bool strikePressed)
        {
            padFrame=Time.frameCount;
            padHeld=commandHeld;padStick=rightStick;padAid=aidHeld;
            padDrag=dragPressed;padLaser=laserPressed;padStrike=strikePressed;
        }
        static void ResetInput()
        {
            command=helping=false;
            selected=-1;cursor=default;hover=null;mark=default;hasMark=false;nextAid=0;
        }
        static bool Optical=>VcsKit.Slot==3||VcsKit.Slot==4;
        static void Pick(Squad s)
        {
            hover=null;mark=default;hasMark=false;
            var cam=VcsView.Camera;
            if(!cam)return;
            var eye=cam.transform.position;var forward=cam.transform.forward;
            if(VcsDatalink.Hover(out var candidate,out var pos)&&candidate&&candidate.NetworkHQ!=s.Vehicle.NetworkHQ)
            {
                hover=candidate;mark=pos;hasMark=true;
            }
            if(!hover)
            {
                // A direct hit lets the wheel address a building, even though
                // the infantry HUD normally shows no symbol for it.
                if(Physics.Raycast(eye,forward,out var hit,TacticalRules.LaserRange,
                    ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                {
                    var direct=WalkSurface.Owner(hit.collider);
                    // The carrier proxy also owns every squadmate's hitbox.
                    // Ignore this squad for point selection just as the host
                    // does in ShotPath. Keep walls and allied vehicles solid.
                    if(direct==s.Vehicle)
                    {
                        float nearest=float.MaxValue;
                        foreach(var h in Physics.RaycastAll(eye,forward,TacticalRules.LaserRange,
                            ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                        {
                            if(h.distance>=nearest)continue;
                            var unit=WalkSurface.Owner(h.collider);
                            if(unit==s.Vehicle)continue;
                            nearest=h.distance;hit=h;direct=unit;
                        }
                        if(nearest==float.MaxValue){hit=default;direct=null;}
                    }
                    if(direct&&NativeContacts.KnownEnemy(s.Vehicle.NetworkHQ,direct))
                    {hover=direct;mark=hit.point.ToGlobalPosition();hasMark=true;}
                    else if(direct&&!(direct is Scenery))return;
                    else if(hit.normal.y>.50f&&hit.distance<=(Optical?TacticalRules.LaserRange:850f))
                    {mark=hit.point.ToGlobalPosition();hasMark=true;}
                }
                // The HUD deliberately floats symbols above a unit. The
                // silhouette under the reticle must also be selectable even
                // when a narrow physical ray just misses its hull.
                if(!hover&&VcsDatalink.TryFocus(out var focused,out var location,out _)&&
                   focused&&NativeContacts.KnownEnemy(s.Vehicle.NetworkHQ,focused))
                {hover=focused;mark=location;hasMark=true;}
            }
        }
        static bool Feedback(string text)
        {
            Vcs.Notify(text);VcsAudio.Cue(3);return true;
        }
        static bool Do(Squad s,TacticalTask kind)
        {
            if(kind==TacticalTask.HoldFire)
            {
                VcsOrders.Send(MapOrderReceipt.Ground(MapOrderReceipt.NextId(),(byte)(s.HoldFire?16:15),
                    new[]{s.Vehicle.persistentID.Id}),s.HoldFire?"Weapons free":"Hold fire");
                return true;
            }
            if(s.Mode!=SquadMode.Ground)return Feedback("Wait for the rest of the squad to exit");
            if(kind==TacticalTask.Transport){VcsTransport.RequestMenu(s);return true;}
            if(kind==TacticalTask.Laser&&VcsRecon.Lasing(s))kind=TacticalTask.StopLaser;
            if(kind==TacticalTask.Evacuate)
            {
                VcsMedicalEvac.DismissOffer();
                if(VcsMedicalEvac.CanCancel(s))kind=TacticalTask.CancelEvac;
            }
            if(kind==TacticalTask.Drag&&VcsMedical.Dragging(s.Members[VcsLink.Index]))kind=TacticalTask.Drop;
            if((kind==TacticalTask.Strike||kind==TacticalTask.Laser)&&!Optical)
                return Feedback("Use binoculars or a spotting scope");
            if(kind==TacticalTask.Strike)
            {
                ValidateTracks(s);
                if(StrikeCount>0){hover=null;mark=default;}
                else if(!hasMark)return Feedback("Aim at terrain or select a contact with E");
            }
            if((kind==TacticalTask.Strike||kind==TacticalTask.Assault)&&hover&&!SurfaceTarget)
                return Feedback("Select a surface target");
            if((kind==TacticalTask.Designate||kind==TacticalTask.Laser)&&!hover)
                return Feedback("Aim at a reported enemy");
            if((kind==TacticalTask.Assault||kind==TacticalTask.Suppress)&&!hasMark)return Feedback("Aim at an enemy or clear ground");
            if(kind==TacticalTask.Defend&&(!hasMark||hover))
            {mark=VcsLink.Feet.ToGlobalPosition();hover=null;hasMark=true;}
            if(kind==TacticalTask.Strike)
            {
                VcsRecon.OpenDesk(s,hover,mark,strikeTracks);
                return true;
            }
            Send(s,kind);
            return true;
        }
        internal static void ShareSpot(Squad s,Unit contact,GlobalPosition location)
        {
            hover=contact;mark=location;hasMark=true;
            Do(s,TacticalTask.Ping);
        }
        internal static void FromMenu(Squad s,TacticalTask task)
        {
            if(!s||s!=VcsLink.Local||VcsLink.Pending||s.Mode!=SquadMode.Ground||
                (uint)VcsLink.Index>=s.Members.Length||FieldOperators.Detached(s.Members[VcsLink.Index]))
            {Feedback("Return to your squad before issuing this order.");return;}
            if(token!=VcsLink.Assignment(s)){ResetInput();token=VcsLink.Assignment(s);pending=0;}
            Pick(s);
            Do(s,task);
        }
        internal static bool Inputs(Squad s)
        {
            int i=VcsLink.Index;
            if(!s||!VcsTransit.OnFoot(s,i)||i<0||i>=s.Members.Length||!Application.isFocused||
               Time.timeScale<=0||VcsPad.Wheel||VcsLink.Pending||FieldOperators.Detached(s.Members[i]))
            {ResetInput();return false;}
            frame=Time.frameCount;
            if(token!=VcsLink.Assignment(s)){ResetInput();token=VcsLink.Assignment(s);pending=0;}
            bool pad=padFrame==Time.frameCount;
            bool held=Input.GetMouseButton(2)||pad&&padHeld;
            bool aid=Input.GetKey(KeyCode.J)||PadAidHeld;
            if(!held)discardUntilRelease=false;
            if(held&&discardUntilRelease)return true;
            if(held&&!command)
            {
                if(helping){helping=false;Send(s,TacticalTask.StopAid);}
                Pick(s);command=true;began=Time.unscaledTime;selected=-1;cursor=Vector2.zero;
            }
            if(command)
            {
                if(Input.GetMouseButtonDown(1)||Input.GetKeyDown(KeyCode.Escape)||pad&&VcsPad.Back)
                {discardUntilRelease=true;ResetInput();return true;}
                if(Open)
                {
                    if(pad&&padHeld)cursor=Vector2.ClampMagnitude(new Vector2(padStick.x,-padStick.y),1);
                    else cursor=Vector2.ClampMagnitude(cursor+new Vector2(Input.GetAxisRaw("Mouse X"),-Input.GetAxisRaw("Mouse Y"))*.16f,1);
                    int next=TacticalRules.Sector(cursor.x,cursor.y);
                    if(next!=selected&&next>=0)VcsAudio.Cue(2);
                    selected=next;
                }
                if(held)return true;
                bool wheel=Open;
                int chosen=selected;
                command=false;selected=-1;
                if(!wheel)
                {
                    if(!hasMark&&VcsTools.Sight(Optical?30000f:5000f,out var hit,out _))
                    {hover=null;mark=hit;hasMark=true;}
                    if(!hasMark)return Feedback("Mark terrain or a reported contact");
                    ShareSpot(s,hover,mark);return true;
                }
                if(chosen>=0)VcsCommand.FromWheel(s,chosen);
                return true;
            }
            if(s.Mode!=SquadMode.Ground)return false;
            // The release must remain reachable after the helper switches
            // to optics or squeezes the aim trigger. A drop takes precedence
            // over a laser mark and a simultaneous request to start treatment.
            if((Input.GetKeyDown(KeyCode.K)||pad&&VcsPad.Right)&&VcsMedical.Dragging(s.Members[i]))
                return Do(s,TacticalTask.Drop);
            if(aid)
            {
                if(!VcsMedical.Nearby(s,i,out _)||VcsMedical.Dragging(s.Members[i]))
                {
                    if(helping){helping=false;Send(s,TacticalTask.StopAid);}
                    return false;
                }
                if(!helping)
                {
                    helping=true;nextAid=0;
                    if(Vcs.Notice=="Casualty released")Vcs.Notice=null;
                }
                if(Time.time>=nextAid){Send(s,TacticalTask.Aid);nextAid=Time.time+.45f;}
                return true;
            }
            if(helping){helping=false;Send(s,TacticalTask.StopAid);return true;}
            if(TacticalInput.ToggleStrikeTarget){ValidateTracks(s);return SelectStrike(s);}
            if(Optical&&Input.GetKeyDown(KeyCode.X))
            {
                if(VcsRecon.SupportActive){VcsRecon.CancelSupport();return true;}
                if(StrikeCount>0){strikeTracks.Clear();Vcs.Notify("Air support selection cleared");return true;}
            }
            if(Input.GetKeyDown(KeyCode.K)||pad&&padDrag)return Do(s,TacticalTask.Drag);
            if(Input.GetKeyDown(KeyCode.L)||pad&&padLaser){Pick(s);return Do(s,TacticalTask.Laser);}
            if(TacticalInput.StrikePressed||pad&&padStrike){Pick(s);return Do(s,TacticalTask.Strike);}
            return false;
        }
        internal static void AbortStrike(Squad s,uint order)
        {
            if(!s||s!=VcsLink.Local||VcsLink.Pending||order==0)return;
            strikeTracks.Clear();
            SendPacket(s,TacticalTask.CancelStrike,order);
        }
        internal static void ConfirmStrike(Squad s)=>SendPacket(s,TacticalTask.RequestStrike,0);
        static void Send(Squad s,TacticalTask kind)=>SendPacket(s,kind,0);
        internal static void BuyEvac(Squad s,uint quote)
        {
            if(!s||s!=VcsLink.Local||VcsLink.Pending||s.Mode!=SquadMode.Ground||
               (uint)VcsLink.Index>=s.Members.Length||FieldOperators.Detached(s.Members[VcsLink.Index])||
               !VcsMedicalEvac.ConsumeOffer(s,quote))
            {Feedback("MEDEVAC offer expired. Request a new pickup.");return;}
            SendPacket(s,TacticalTask.BuyEvac,quote);
        }
        static void SendPacket(Squad s,TacticalTask kind,uint reference)
        {
            using var stream=new MemoryStream(TacticalRules.OrderSize);
            using var w=new BinaryWriter(stream);
            pending=MapOrderReceipt.NextId();sentAt=Time.unscaledTime;
            w.Write(pending);w.Write(Action);w.Write(VcsLink.Assignment(s));
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write((byte)VcsLink.Index);w.Write((byte)kind);
            if(kind==TacticalTask.RequestStrike)VcsRecon.WriteDesk(w);
            else if(kind==TacticalTask.CancelStrike||kind==TacticalTask.BuyEvac)
            {
                w.Write(reference);w.Write(0u);w.Write(0f);w.Write(0f);w.Write(0f);
            }
            else
            {
                w.Write(hover?hover.persistentID.Id:0u);w.Write(hover?hover.NetId:0u);
                w.Write(mark.x);w.Write(mark.y);w.Write(mark.z);
            }
            if(kind==TacticalTask.Strike)
                foreach(var u in strikeTracks){w.Write(u.persistentID.Id);w.Write(u.NetId);}
            MapOrderReceipt.Send(stream.ToArray());
        }
        [HarmonyPostfix,HarmonyPatch(typeof(MapOrderReceipt),"Deliver")]
        static void Delivered(Receipt __0)
        {
            if(pending==0||__0.Id!=pending)return;
            pending=0;
            if(__0.Accepted==0&&helping)helping=false;
            if(string.IsNullOrEmpty(__0.Text)||__0.Text=="Aiding"||__0.Text=="Aid stopped")return;
            string prompt=__0.Text=="Casualty attached"?
                VcsPad.Last?"Dragging   /   D-pad right to release":"Dragging   /   K to release":__0.Text;
            Vcs.Notify(prompt);
            if(__0.Accepted==0||!VcsSoundPack.Play("CommandSend"))VcsAudio.Cue(__0.Accepted==0?3:2);
        }

        internal static Receipt Apply(Player p,INetworkPlayer peer,byte[] data,Receipt r)
        {
            r.Requested=1;r.Text="Squad unavailable";
            if(p?.HQ==null||!TacticalRules.ValidOrder(data)||r.Id!=BitConverter.ToUInt32(data,0)||
               !new PersistentID{Id=BitConverter.ToUInt32(data,9)}.TryGetUnit(out var unit)||!unit||unit.disabled||
               unit.NetId!=BitConverter.ToUInt32(data,13)||unit.HQ.Value!=p.HQ||!unit.TryGetComponent<Squad>(out var s)||
               !s.Initialized||!s.Server||s.Mode!=SquadMode.Ground||!VcsLink.Controls(p,s)||
               VcsLink.Assignment(s)!=BitConverter.ToUInt32(data,5)||peer!=null&&!SquadNet.VisibleTo(peer,unit)||
               !VcsLink.Active(s,data[17])||!VcsMotor.Eligible(s,data[17]))return r;
            var m=s.Members[data[17]];var d=VcsMotor.Driver(m);
            if(d==null||VcsMedical.Down(m)||FieldOperators.Detached(m))return r;
            var seen=receipts.GetValue(s,_=>new ReceiptCache());
            if(seen.Token==VcsLink.Assignment(s)&&seen.Last.Id!=0)
            {
                if(r.Id==seen.Last.Id)return seen.Last;
                if(unchecked((int)(r.Id-seen.Last.Id))<=0)return r;
            }
            var job=(TacticalTask)data[18];
            bool ok;
            if(job==TacticalTask.Aid||job==TacticalTask.StopAid||job==TacticalTask.Drag||job==TacticalTask.Drop)
                r.Text=VcsMedical.Order(m,job,out ok);
            else if(job==TacticalTask.Evacuate||job==TacticalTask.CancelEvac)
                r.Text=VcsMedicalEvac.Order(p,s,job==TacticalTask.CancelEvac,out ok);
            else if(job==TacticalTask.BuyEvac)
                r.Text=VcsMedicalEvac.Purchase(p,s,BitConverter.ToUInt32(data,19),out ok);
            else if(job==TacticalTask.CancelStrike)
                r.Text=VcsRecon.Recall(p,s,BitConverter.ToUInt32(data,19),out ok);
            else
            {
                var point=new GlobalPosition(BitConverter.ToSingle(data,27),BitConverter.ToSingle(data,31),BitConverter.ToSingle(data,35));
                Unit target=null;
                uint targetId=BitConverter.ToUInt32(data,19);
                bool strike=job==TacticalTask.Strike||job==TacticalTask.RequestStrike;
                bool needsTarget=job==TacticalTask.Ping&&targetId!=0||job==TacticalTask.Designate||job==TacticalTask.Laser||strike&&targetId!=0;
                if(needsTarget||targetId!=0&&(job==TacticalTask.Suppress||job==TacticalTask.Assault||job==TacticalTask.Cover))
                {
                    if(!new PersistentID{Id=targetId}.TryGetUnit(out target)||!target||
                       target.NetId!=BitConverter.ToUInt32(data,23)||peer!=null&&!SquadNet.VisibleTo(peer,target)||
                       !VcsRecon.Sighted(m,d,target,out point))
                    {r.Text="Target lost or obscured";return r;}
                }
                if(job==TacticalTask.Ping||job==TacticalTask.Designate)
                {
                    if(!target&&(point-m.Part.transform.position.ToGlobalPosition()).sqrMagnitude>30100f*30100f)
                    {r.Text="Choose a nearer point";return r;}
                    r.Text=VcsTransport.ShareFocus(p,s,m,target,point,out ok);
                }
                else if(strike)
                    r.Text=VcsRecon.Support(m,d,target,point,peer,data,out ok);
                else if(job==TacticalTask.Laser||job==TacticalTask.StopLaser)
                    r.Text=VcsRecon.Order(m,d,job,target,out ok);
                else r.Text=VcsSquadTactics.Order(p,s,m,job,target,point,out ok);
            }
            r.Accepted=ok?1:0;
            seen.Token=VcsLink.Assignment(s);seen.Last=r;
            return r;
        }

        internal static bool Receive(byte kind,byte[] data)
        {
            switch(kind)
            {
                case MedicalReport:VcsMedical.Receive(data);return true;
                case LaserReport:VcsRecon.Receive(data);return true;
                case VcsRecon.Report:VcsRecon.ReceiveSupport(data);return true;
                case VcsRecon.FlightReport:VcsRecon.ReceiveFlights(data);return true;
                case VcsRecon.PilotReport:VcsRecon.ReceivePilot(data);return true;
                case SquadReport:VcsSquadTactics.Receive(data);return true;
                default:return false;
            }
        }
        internal static bool Team(byte[] b,out Squad team)
        {
            team=null;
            return b!=null&&b.Length>=8&&GameManager.GetLocalPlayer<Player>(out var p)&&p?.HQ!=null&&
                new PersistentID{Id=BitConverter.ToUInt32(b,0)}.TryGetUnit(out var unit)&&unit&&!unit.IsServer&&
                unit.NetId==BitConverter.ToUInt32(b,4)&&unit.HQ.Value==p.HQ&&unit.TryGetComponent(out team)&&team.Initialized&&team.Members!=null;
        }
        internal static void Tick()
        {
            if(!NetworkManagerNuclearOption.IsLoaded||!MissionManager.IsRunning)return;
            if(frame!=Time.frameCount)ResetInput();
            if(StrikeCount>0)ValidateTracks(VcsLink.Local);
            if(pending!=0&&Time.unscaledTime-sentAt>4){pending=0;Vcs.Notify("Squad order unconfirmed");}
            bool server=NetworkManagerNuclearOption.i.Server.Active;
            VcsMedical.Tick(server);
            VcsRecon.Tick(server);
            if(server)VcsMedicalEvac.Tick();
            VcsSquadTactics.Tick(server);
        }
        internal static void Clear()
        {
            strikeTracks.Clear();observer=null;selectionToken=0;
            receipts=new();token=pending=0;frame=-1;padFrame=-2;discardUntilRelease=false;
            ResetInput();VcsHud.ClearTactical();VcsSquadTactics.Clear();VcsRecon.Clear();VcsMedicalEvac.Clear();VcsMedical.Clear();
        }
    }
}
