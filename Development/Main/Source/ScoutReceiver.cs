using System;
using System.IO;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Receipt=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsScout
    {
        static Squad observer;
        static uint lease,pending,closingStick;
        // The core shares a 150 ms order limit between systems on each
        // remote peer. Keep one command awaiting acknowledgement, plus only
        // the latest course, speed, height and rail inputs for that lease.
        struct Transmission
        {
            internal Order Op;
            internal uint Flight;
            internal float X,Z;
            internal bool Retried;
            internal int Group=>Op switch
            {
                Order.Prepare or Order.Abort=>0,
                Order.Faster or Order.Slower=>1,
                Order.Higher or Order.Lower=>2,
                _=>3
            };
        }
        static readonly List<Transmission> outbox=new(4);
        static Transmission sent;
        static uint channel;
        static float sendAfter;
        static float requestAt,azimuth,tilt,zoom=1,nextTurn,nextHeight,nextSpeed,nextTrace,signalAt;
        static int oldHeight,oldSpeed,turning;
        static bool initial,railWatch;
        internal static float Clearance{get;private set;}
        // An operator joining an existing team starts with a fresh receiver.
        // Old loss/discard notices belong to the previous flight or operator.
        internal static bool CurrentFpvNotice(VcsFpv.Flight f)=>f!=null&&f.Active==false&&
            f.Lease==lease&&f.LastChange>=signalAt&&Time.unscaledTime-f.LastChange<2.1f;
        internal static bool Empty=>Open&&Team(observer)&&!Video&&observer.DroneTeam.Gone(0)&&Time.unscaledTime-signalAt>4;
        static void WatchCrew()
        {
            if(!railWatch||!observer.DroneTeam.SettingUp)return;
            float elapsed=observer.DroneTeam.Elapsed;
            float n=Mathf.SmoothStep(0,1,Mathf.InverseLerp(10.3f,13.4f,elapsed));
            var delta=observer.transform.TransformPoint(new Vector3(0,1.08f+n*.29f,n*.87f))-
                (VcsLink.Feet+Vector3.up*1.61f);
            if(delta.sqrMagnitude<.025f)return;
            var look=Quaternion.LookRotation(delta).eulerAngles;
            float amount=1-Mathf.Exp(-Time.unscaledDeltaTime*4.5f);
            Vcs.Yaw=Mathf.LerpAngle(Vcs.Yaw,look.y,amount);
            Vcs.Pitch=Mathf.Lerp(Vcs.Pitch,Mathf.Clamp(Mathf.DeltaAngle(0,look.x),-65,65),amount);
        }
        static DroneFlight feed;
        internal static bool Open=>observer&&lease!=0;
        internal static bool Video=>Open&&feed!=null;
        internal static bool Infrared=>(Video||Open&&VcsFpv.Live(observer)&&!VcsFpvHands.Visible)&&thermal&&VcsThermal.Available;
        internal static bool ThermalChannel=>thermal;
        static bool thermal;
        internal static int Power{get;private set;}=1;
        internal static Unit Mark{get;private set;}
        internal static DroneFlight Channel=>feed;
        internal static float Bearing=>Mathf.Repeat(azimuth,360);
        internal static float Depression=>tilt;
        internal static float GroundDistance{get;private set;}
        internal static bool Pending=>pending!=0||outbox.Count!=0;
        internal static bool Waiting(Squad s)=>Status(s)==2||s==observer&&pending!=0&&sent.Op==Order.Prepare;
        internal static bool Failed(Squad s)=>Status(s)==1;
        internal static bool Enabled(Squad s)=>(Ready(s)||VcsFpv.Ready(s))&&!VcsVehicle.Active&&!VcsDeath.Blocked;
        static Vector3 At(DroneFlight d)
        {
            // Centre of the dual optical gimbal in DronePresentation. Put the
            // entrance pupil just clear of its own fairing, beneath the nose.
            return d.Position.ToLocalPosition()+d.Attitude*new Vector3(0,-.224f,.442f);
        }
        static Quaternion Rotation=>Quaternion.Euler(tilt,azimuth,0);
        static void Send(Order cmd,float x=0,float z=0)
        {
            if(!Open||!Ready(observer)||observer!=VcsLink.Local||lease!=VcsLink.Assignment(observer))return;
            if(channel!=lease){ResetUplink();channel=lease;}
            var packet=new Transmission{Op=cmd,Flight=feed?.Id??0u,X=x,Z=z};
            if(observer.Server){Transmit(observer,packet);return;}
            // A stop or new destination supersedes the pending turn.
            // Repeated axis inputs otherwise keep their place in line.
            bool priority=cmd==Order.Abort||cmd==Order.Ahead||cmd==Order.Home||cmd==Order.Circle||cmd==Order.Watch;
            for(int i=0;i<outbox.Count;i++)
                if(outbox[i].Group==packet.Group)
                {
                    if(!priority){outbox[i]=packet;return;}
                    outbox.RemoveAt(i);
                    break;
                }
            if(priority)outbox.Insert(0,packet);
            else outbox.Add(packet);
            Drain();
        }
        static void Transmit(Squad s,Transmission packet)
        {
            using var ms=new MemoryStream(30);using var w=new BinaryWriter(ms);
            pending=MapOrderReceipt.NextId();requestAt=Time.unscaledTime;sent=packet;
            sendAfter=requestAt+.19f;
            w.Write(pending);w.Write(Action);w.Write(channel);
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write((byte)packet.Op);w.Write(packet.Flight);w.Write(packet.X);w.Write(packet.Z);
            MapOrderReceipt.Send(ms.ToArray());
        }
        static void ResetUplink()
        {
            channel=pending=0;sendAfter=0;sent=default;outbox.Clear();
        }
        static void Drain()
        {
            if(!Pending)return;
            var s=VcsLink.Local;
            if(!Ready(s)||channel==0||channel!=VcsLink.Assignment(s)||VcsLink.Pending)
            {ResetUplink();return;}
            if(pending!=0)
            {
                if(Time.unscaledTime-requestAt>3f)
                {ResetUplink();if(Open)Vcs.Notify("No response from the rail team");}
                return;
            }
            if(Time.unscaledTime<sendAfter)return;
            var packet=outbox[0];outbox.RemoveAt(0);
            if(packet.Flight!=0&&Flight(s)?.Id!=packet.Flight)return;
            Transmit(s,packet);
        }
        [HarmonyPostfix,HarmonyPatch(typeof(MapOrderReceipt),"Deliver")]
        static void ReceiptFor(Receipt __0)
        {
            if(pending==0||__0.Id!=pending)return;
            pending=0;
            // Cooldown receipts have zero requested actions. Acknowledge
            // superseding input, and retry a throttled order at most once.
            if(__0.Requested==0&&!sent.Retried)
            {
                foreach(var queued in outbox)if(queued.Group==sent.Group)return;
                sent.Retried=true;outbox.Insert(0,sent);
                sendAfter=Time.unscaledTime+.19f;
                return;
            }
            if(!Open||lease!=channel)return;
            if(__0.Accepted>0&&(sent.Op==Order.Left||sent.Op==Order.Right||sent.Op==Order.Ahead))return;
            Vcs.Notify(__0.Text);
            VcsAudio.Cue(__0.Accepted>0?2:3);
        }
        internal static void OpenReceiver(Squad s)
        {
            Close(false);
            if(!Enabled(s)||VcsLink.Index<0||VcsLink.Pending||FieldOperators.Detached(s.Members[VcsLink.Index]))return;
            if(VcsMedical.Assisting(s.Members[VcsLink.Index]))
            {Vcs.Notify("Finish helping the casualty before using the receiver");return;}
            observer=s;lease=VcsLink.Assignment(s);
            if(VcsFpv.Team(s))VcsFpvHands.Equip();
            initial=thermal=false;railWatch=true;
            oldSpeed=oldHeight=turning=0;Power=1;zoom=1;Clearance=GroundDistance=0;
            signalAt=Time.unscaledTime;
            VcsGrenades.ResetInput();VcsHands.Clear();VcsShotFX.Clear();VcsHandling.Reset();
            VcsOrders.Nearby=null;Vcs.Kick=Vcs.Aim=0;
            VcsAudio.Cue(2);
            CheckReceiver();
        }
        static void Close(bool announce)
        {
            if(Open&&VcsFpv.Team(observer))VcsFpv.Leave(observer);
            if(announce&&turning!=0&&Video)Send(Order.Ahead);
            // Respect a final patrol order followed immediately by leaving
            // the feed. A transfer of the lease cancels it in Drain().
            lease=0;observer=null;Mark=null;feed=null;turning=0;
            VcsFpvHands.Clear();
            CloseChart();
            if(announce)VcsAudio.Cue(3);
        }
        static void CheckReceiver()
        {
            if(closingStick!=0&&!VcsTactical.PadAidHeld)closingStick=0;
            if(lease==0)return;
            if(!observer||observer!=VcsLink.Local||lease!=VcsLink.Assignment(observer)||!Enabled(observer)||
                VcsTransport.Menu||Vcs.Roster||VcsDeployment.Open||VcsLink.Pending||
                !VcsRules.Eligible(observer,VcsLink.Index)||FieldOperators.Detached(observer.Members[VcsLink.Index])||
                VcsMedical.Assisting(observer.Members[VcsLink.Index]))
            {Close(false);return;}
            if(VcsFpv.Team(observer)){VcsFpvHands.CheckTrigger();return;}
            var link=Flight(observer);
            if(link==null)
            {
                if(initial)
                {
                    if(Time.unscaledTime-signalAt>1.5f||observer.Server)
                    {Close(false);Vcs.Notify("Recon signal lost   /   Returned to operator");}
                }
                else if(!observer.DroneTeam.Gone(0))
                {
                    signalAt=Time.unscaledTime;
                    if(!VcsView.InMenu&&!DynamicMap.mapMaximized)WatchCrew();
                }
                return;
            }
            signalAt=Time.unscaledTime;feed=link;
            if(!initial)
            {
                initial=true;
                azimuth=link.Heading;tilt=9;nextTrace=0;
                Vcs.Notify("Recon link established");
            }
        }
        static bool Ground(out Vector3 point)
        {
            point=default;
            if(feed==null)return false;
            var at=At(feed);
            var ray=Rotation*Vector3.forward;
            if(!Physics.Raycast(at,ray,out var hit,30000,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))return false;
            point=hit.point;return true;
        }
        static void Lock()
        {
            var eye=VcsView.Camera;
            Unit closest=null;
            float best=.052f*.052f;
            if(eye)
            {
                foreach(var c in VcsDatalink.MonitorContacts(observer.Vehicle,eye.transform.position))
                {
                    if(!c.Unit||c.Friendly||c.LastKnown||c.Unit.disabled)continue;
                    var p=eye.WorldToViewportPoint(c.Point);
                    float dx=(p.x-.5f)*eye.aspect,dy=p.y-.5f;
                    float dist=dx*dx+dy*dy;
                    if(p.z<=0||dist>=best)continue;
                    closest=c.Unit;best=dist;
                }
            }
            bool had=Mark;
            Mark=Mark==closest?null:closest;
            Vcs.Notify(Mark?"Sensor tracking   /   "+VcsDatalink.Identifier(Mark):had?"Gimbal free":"No reported contact in the gate");
        }
        static void Rate(int sign,ref int previous,ref float next,Order plus,Order minus)
        {
            if(sign!=0&&(previous!=sign||Time.unscaledTime>=next))
            {Send(sign>0?plus:minus);next=Time.unscaledTime+(previous!=sign?.55f:.32f);}
            previous=sign;
        }
        static int Step(float x)=>x>.55f?1:x<-.55f?-1:0;
        internal static bool Commands(Squad s)
        {
            // The assignment may switch in a network callback before this
            // frame's receiver tick. Never apply old input to the new team.
            if(Open&&(observer!=s||!Enabled(s)||lease!=VcsLink.Assignment(s)))
            {Close(false);return false;}
            bool keyboard=VcsKit.DronePressed;
            bool pressed=keyboard||VcsPad.CabDown;
            if(!Open)
            {
                // A held right stick is also the treatment input. Let the
                // tactical handler take it at a casualty, except for the
                // remainder of the click that just closed this receiver.
                if(!keyboard&&VcsTactical.PadAidHeld&&closingStick!=0&&closingStick==VcsLink.Assignment(s))return true;
                if(!pressed||!Enabled(s)||VcsTactical.Blocked||VcsPad.Wheel)return false;
                if(!keyboard&&VcsMedical.Nearby(s,VcsLink.Index,out _)&&!VcsMedical.Dragging(s.Members[VcsLink.Index]))return false;
                OpenReceiver(s);return true;
            }
            if(pressed||Input.GetKeyDown(KeyCode.Backspace)||TacticalInput.PlainTab(Input.GetKeyDown(KeyCode.Tab))||VcsPad.Back)
            {
                if(VcsTactical.PadAidHeld)closingStick=lease;
                Close(true);return true;
            }
            if(VcsFpv.Team(s))
            {
                if(TacticalInput.DroneThermalPressed||VcsPad.NextDown)
                {
                    thermal=!thermal&&VcsThermal.Available;
                    if(!VcsThermal.Available)Vcs.Notify("Thermal unavailable");
                }
                VcsFpv.Pilot(s);
                return true;
            }
            if(!Video)
            {
                if((Input.GetKeyDown(KeyCode.Return)||Input.GetKeyDown(KeyCode.KeypadEnter)||VcsPad.Confirm)&&
                    !Pending&&!s.DroneTeam.SettingUp&&!Waiting(s)&&!s.DroneTeam.Gone(0)){railWatch=true;Send(Order.Prepare,Vcs.Yaw);}
                else if((Input.GetKeyDown(KeyCode.X)||VcsPad.ReloadDown)&&
                    (s.DroneTeam.SettingUp||Waiting(s)))Send(Order.Abort);
                // The operator watches the rail come together before the video handshake.
                float x=Input.GetAxisRaw("Mouse X")*Vcs.LookScale+VcsPad.Look.x*2.3f;
                float y=Input.GetAxisRaw("Mouse Y")*Vcs.LookScale+VcsPad.Look.y*2.3f;
                if(x*x+y*y>.0004f)railWatch=false;
                if(Input.GetKeyDown(KeyCode.Home)||VcsPad.SprintDown)railWatch=true;
                Vcs.Yaw=Mathf.DeltaAngle(0,Vcs.Yaw+x);Vcs.Pitch=Mathf.Clamp(Vcs.Pitch+(Vcs.LookInverted?y:-y),-78,76);
                return true;
            }
            bool pointer=MouseOnMap;
            float wheel=pointer?0:Input.mouseScrollDelta.y;
            if(wheel>.01f||VcsPad.Up)Power=Mathf.Min(16,Power*2);
            if(wheel<-.01f||VcsPad.Down)Power=Mathf.Max(1,Power/2);
            if(!pointer&&Input.GetMouseButtonDown(1)||VcsPad.AimDown)Power=Power>=8?1:Power*2;
            if(TacticalInput.DroneThermalPressed||VcsPad.NextDown)
            {
                thermal=!thermal&&VcsThermal.Available;
                if(!VcsThermal.Available)Vcs.Notify("Thermal unavailable   /   Day sensor active");
            }
            if(Input.GetKeyDown(KeyCode.Home)||VcsPad.SprintDown)
            {Mark=null;azimuth=feed.Heading;tilt=12;}
            var move=((pointer?Vector2.zero:new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"))*Vcs.LookScale)+VcsPad.Look*2.3f)*(.73f/zoom);
            if(move.sqrMagnitude>.000005f)
            {
                if(move.sqrMagnitude*zoom*zoom>.15f||VcsPad.Stick.sqrMagnitude>.16f)Mark=null;
                if(!Mark)
                {
                    azimuth=Mathf.Repeat(azimuth+move.x,360);
                    tilt=Mathf.Clamp(tilt+(Vcs.LookInverted?move.y:-move.y),-8,89.8f);
                }
            }
            if(Input.GetKeyDown(KeyCode.E)||VcsPad.TrackDown)Lock();
            int key(KeyCode a)=>Input.GetKey(a)?1:0;
            int turn=Step(key(KeyCode.D)-key(KeyCode.A)+VcsPad.Move.x);
            if(turn!=turning||turn!=0&&Time.unscaledTime>=nextTurn)
            {
                Send(turn==0?Order.Ahead:turn>0?Order.Right:Order.Left);
                turning=turn;nextTurn=Time.unscaledTime+.36f;
            }
            Rate(Step(key(KeyCode.W)-key(KeyCode.S)+VcsPad.Move.y),ref oldSpeed,ref nextSpeed,Order.Faster,Order.Slower);
            Rate(Step(key(KeyCode.UpArrow)-key(KeyCode.DownArrow)+key(KeyCode.LeftShift)+key(KeyCode.RightShift)-key(KeyCode.LeftControl)-key(KeyCode.RightControl)+
                (VcsPad.Right?1:VcsPad.Left?-1:0)),ref oldHeight,ref nextHeight,Order.Higher,Order.Lower);
            if(turn==0)
            {
                if(Input.GetKeyDown(KeyCode.R)||VcsPad.ReloadDown)Send(Order.Home);
                else if(Input.GetKeyDown(KeyCode.C)||VcsPad.Confirm)Send(Order.Circle);
                else if(!pointer&&Input.GetMouseButtonDown(0)||VcsPad.FireDown)
                {
                    if(!Ground(out var point))Vcs.Notify("Point the gimbal at terrain");
                    else {var at=point.ToGlobalPosition();Send(Order.Watch,at.x,at.z);}
                }
            }
            return true;
        }
        static bool Track(Vector3 eye,out Vector3 point)
        {
            // Use the same observed report and smoke restrictions as the
            // contact symbols. Never follow a stale last-known position.
            point=default;
            var hq=observer.Vehicle.NetworkHQ;
            if(!Mark||Mark.disabled||!Mark.gameObject.activeInHierarchy||!hq||!Mark.NetworkHQ||Mark.NetworkHQ==hq||
                (Mark.TryGetComponent<Squad>(out var team)&&team.Mode==SquadMode.Carried)||
                hq.trackingDatabase==null||!hq.trackingDatabase.TryGetValue(Mark.persistentID,out var report)||
                report==null||!report.Observed()||!report.TryGetUnit(out var unit)||unit!=Mark)return false;
            point=report.GetPosition().ToLocalPosition();
            return !VcsGrenades.HasSmoke||!VcsGrenades.Blocked(eye,point);
        }
        internal static bool Camera(CameraStateManager manager)
        {
            if(Open&&observer==VcsLink.Local&&VcsFpv.Team(observer))
            {
                if(VcsFpvHands.AtEye(observer,manager.mainCamera))return false;
                return VcsFpv.Camera(observer,manager);
            }
            if(!Video||observer!=VcsLink.Local)return false;
            var at=At(feed);
            if(Mark)
            {
                if(!Track(at,out var point)){Mark=null;Vcs.Notify("Track lost   /   Gimbal free");}
                else
                {
                    var d=point-at;
                    azimuth=Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg;
                    tilt=Mathf.Clamp(-Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg,-8,89.8f);
                }
            }
            zoom=Mathf.Lerp(zoom,Power,1-Mathf.Exp(-16*Time.unscaledDeltaTime));
            var rot=Rotation;
            manager.transform.SetPositionAndRotation(at+rot*Vector3.forward*.09f,rot);
            float fov=2*Mathf.Atan(.52f/zoom)*Mathf.Rad2Deg;
            manager.SetDesiredFoV(fov,fov);
            if(Time.unscaledTime>=nextTrace)
            {
                nextTrace=Time.unscaledTime+.1f;
                Clearance=ReconDrones.Clearance(feed.Position.ToLocalPosition());
                GroundDistance=Ground(out var hit)?Vector3.Distance(at,hit):0;
            }
            return true;
        }
    }
}
