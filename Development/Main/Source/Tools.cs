using System;
using System.IO;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;
namespace NOInfantry.Squads
{
    internal static partial class VcsTools
    {
        internal const byte Action=40;
        enum Kind:byte { Crew, Point, End, Charge, Works, Report, Load, Support, Throw, TrackOne, TrackTwo, TrackThree, TrackFour, TrackFive, TrackSix, Prepare, TrackMany, RemotePlant, RemoteFire, Port1, Port2, Port3 }
        static Squad observer;
        static uint pending;
        static bool pendingPrepare;
        static float expires;
        internal static GlobalPosition Mark{get;private set;}
        internal static bool Marked=>observer&&expires>Time.time;
        internal static void Change(Squad s)
        {
            if(observer!=s)Clear();
            observer=s;
        }
        internal static void Clear(){observer=null;expires=0;pending=0;}
        internal static void ClearMark(){expires=0;Vcs.Notify("Optical mark cleared");}
        internal static bool Sight(float limit,out GlobalPosition point,out float range)
            =>SightSurface(limit,out point,out range,out _);
        internal static bool SightSurface(float limit,out GlobalPosition point,out float range,out Collider surface)
        {
            var c=VcsView.Camera;range=0;point=default;surface=null;
            if(!c||!Physics.Raycast(c.transform.position,c.transform.forward,out var hit,limit,
                ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore)||VcsGrenades.Blocked(c.transform.position,hit.point))return false;
            surface=hit.collider;range=hit.distance;point=hit.point.ToGlobalPosition();return true;
        }
        internal static bool RangeAtSight(out float distance)
        {
            if(VcsDatalink.TryFocus(out _,out _,out distance))return true;
            return Sight(30000,out _,out distance);
        }
        internal static void Spot(Squad s)
        {
            bool track=VcsDatalink.TryFocus(out var unit,out var position,out var range);
            if(!track&&!Sight(30000,out position,out range)){Vcs.Notify("No return   /   Aim at terrain or a contact");return;}
            Mark=position;expires=Time.time+120;
            Vcs.Notify($"Marked   /   {range:0} m");VcsAudio.Cue(2);
            if(track&&unit&&NativeContacts.KnownEnemy(s.Vehicle.HQ.Value,unit))
                Send(s,Kind.Report,unit.persistentID.Id,position);
        }
        internal static void Fire(Squad s,bool pinned,int rounds=1)
        {
            var point=Mark;
            if(pinned?!Marked:!Sight(30000,out point,out _))
            {Vcs.Notify(pinned?"Use binoculars to mark first":"Aim at terrain or use Shift + LMB on your mark");return;}
            Order(s,point,rounds);
        }
        internal static void CannonPlot(Squad s,GlobalPosition point)=>Send(s,Kind.Point,0,point);
        internal static void Order(Squad s,GlobalPosition point,int rounds)
        {
            if(rounds>=1&&rounds<=byte.MaxValue)Send(s,Kind.Point,(uint)rounds,point);
        }
        internal static void Track(Squad s,Unit target,GlobalPosition point,int count)
        {
            if(!target||count<1||count>byte.MaxValue)return;
            // Preserve the original wire values for 1..6. The host resolves
            // a track by ID, so the extension can use the unused X for count.
            if(count<=6)Send(s,(Kind)((int)Kind.TrackOne+count-1),target.persistentID.Id,point);
            else Send(s,Kind.TrackMany,target.persistentID.Id,new GlobalPosition(count,0,0));
        }
        internal static void Load(Squad s)=>Send(s,Kind.Load);
        internal static void Cancel(Squad s)=>Send(s,Kind.End);
        internal static void Plant(Squad s)=>Send(s,Kind.Charge);
        internal static void PlantRemote(Squad s,uint surface)=>Send(s,Kind.RemotePlant,surface);
        internal static void Trigger(Squad s)=>Send(s,Kind.RemoteFire);
        // 0.9.24 added the surface normal. Keep both supported core signatures.
        static bool Place(DemolitionWeapon demo,Squad s,Building wall,RaycastHit hit)
        {
            var plant=HarmonyLib.AccessTools.Method(typeof(DemolitionWeapon),"Plant",
                new[]{typeof(Squad),typeof(Building),typeof(Vector3),typeof(Vector3)});
            if(plant!=null)return (bool)plant.Invoke(demo,new object[]{s,wall,hit.point,hit.normal});
            plant=HarmonyLib.AccessTools.Method(typeof(DemolitionWeapon),"Plant",
                new[]{typeof(Squad),typeof(Building),typeof(Vector3)});
            return plant!=null&&(bool)plant.Invoke(demo,new object[]{s,wall,hit.point});
        }
        internal static void Prepare(Squad s)=>Send(s,Kind.Prepare);
        internal static void Build(Squad s,int recipe)
        {
            if(VcsRepairs.Project(s,out var task)){Vcs.Notify(task.Label);return;}
            if(!SightSurface(500,out var point,out _,out var surface)){Vcs.Notify("Aim at a site or friendly unit within 500 m");return;}
            var target=VcsRepairs.Friendly(s,surface);
            if(target){VcsRepairs.Start(s,target);return;}
            if(VcsRepairs.Recent(s)){Vcs.Notify("Repair target moved. Aim again.");return;}
            // The input edge precedes the next camera tick. Use the site shown
            // on the most recent frame, with a fresh host check on receipt.
            if(owner==s&&selected==recipe&&shownFrame>=Time.frameCount-1&&resample>0&&
                (point-requested).sqrMagnitude<1f)point=requested;
            Send(s,Kind.Works,(uint)recipe,point);
        }
        internal static void SelectPort(Squad s,FieldWeapon field,int index)
        {
            if((uint)index<3&&VcsFortification.Is(field))
                Send(s,(Kind)((int)Kind.Port1+index),field.Vehicle.persistentID.Id);
        }
        internal static void Station(Squad s,Member member,FieldWeapon nearby)
        {
            var gun=FieldOperators.For(member)?.Field??nearby;
            if(!gun||!gun.Vehicle){Vcs.Notify("Move within 8 m of a friendly gun or firing position");return;}
            Send(s,Kind.Crew,gun.Vehicle.persistentID.Id);
        }
        internal static void Throw(Squad s,byte slot,int strength)=>Send(s,Kind.Throw,VcsGrenadeRules.ThrowArg(slot,strength,VcsGrenades.Tint));
        static bool ReadyFor(Squad s,int index,Kind kind)=>s.Mode==SquadMode.Ground||
            (kind==Kind.Throw||kind==Kind.Report||kind==Kind.Support)&&VcsTransit.OnFoot(s,index);
        static void Send(Squad s,Kind kind,uint arg=0,GlobalPosition point=default)
        {
            if(!s||s!=VcsLink.Local||VcsLink.Index<0||VcsLink.Pending||!ReadyFor(s,VcsLink.Index,kind))return;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            pending=MapOrderReceipt.NextId();pendingPrepare=kind==Kind.Prepare;
            w.Write(pending);w.Write(Action);w.Write(VcsLink.Assignment(s));
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write((byte)VcsLink.Index);w.Write((byte)kind);w.Write(arg);
            w.Write(point.x);w.Write(point.y);w.Write(point.z);
            MapOrderReceipt.Send(stream.ToArray());
        }
        internal static bool Receipt(Result r)
        {
            if(pending==0||r.Id!=pending)return false;
            pending=0;
            if(pendingPrepare){pendingPrepare=false;VcsTube.PrepareReceipt(r.Accepted>0);}
            else VcsFirePanel.Receipt(r.Accepted>0);
            Vcs.Notify(r.Text);VcsAudio.Cue(r.Accepted>0?2:3);
            return true;
        }
        internal static Result Apply(Player p,INetworkPlayer peer,byte[] b,Result r)
        {
            r.Requested=1;r.Text="Equipment unavailable";
            if(b==null||b.Length!=35||b[4]!=Action||p?.HQ==null||
                !new PersistentID{Id=BitConverter.ToUInt32(b,9)}.TryGetUnit(out var unit)||!unit||unit.disabled||
                unit.NetId!=BitConverter.ToUInt32(b,13)||unit.HQ.Value!=p.HQ||!unit.TryGetComponent<Squad>(out var s)||
                !s.Server||!ReadyFor(s,b[17],(Kind)b[18])||!VcsLink.Controls(p,s)||VcsLink.Assignment(s)!=BitConverter.ToUInt32(b,5)||
                peer!=null&&!SquadNet.VisibleTo(peer,unit)||!VcsMotor.Eligible(s,b[17])||!VcsLink.Active(s,b[17]))return r;
            var m=s.Members[b[17]];
            var d=VcsMotor.Driver(m);
            if(d==null||!VcsKit.Available(m,d.Slot))return r;
            var kind=(Kind)b[18];
            uint arg=BitConverter.ToUInt32(b,19);
            if(kind==Kind.Port1||kind==Kind.Port2||kind==Kind.Port3)
            {
                r.Text=VcsFortification.Choose(d,arg,(int)kind-(int)Kind.Port1,out bool selected);
                r.Accepted=selected?1:0;return r;
            }
            if(kind==Kind.Crew)
            {
                r.Text=VcsStation.Assign(p,s,m,arg,out bool done);r.Accepted=done?1:0;return r;
            }
            if(kind==Kind.Prepare)
            {
                // A slot selection and setup can arrive in the same frame.
                // Validate the issued station on the server, not the last input slot.
                if(FieldOperators.Detached(m)||(!VcsTube.Portable(m)&&!VcsCannon.Is(m)&&
                   !VcsDirect.Resolve(m,2,out _,out _)))return r;
                if(!VcsFollow.HoldForTask(s)){r.Text="Team unavailable during another task";return r;}
                r.Accepted=1;r.Text="Squad holding   /   Deploying";return r;
            }
            if(Time.time<d.ReadyAt){r.Text="Equipment still deploying";return r;}
            var point=new GlobalPosition(BitConverter.ToSingle(b,23),BitConverter.ToSingle(b,27),BitConverter.ToSingle(b,31));
            var eye=m.Part.transform.position+Vector3.up*(1.62f-.48f*d.Low);
            eye+=VcsLean.Offset(eye,d.Input.Yaw,d.Input.Lean);
            var axis=Quaternion.Euler(d.Input.Pitch,d.Input.Yaw,0)*Vector3.forward;
            if(kind==Kind.Point||kind==Kind.Works||kind==Kind.Report)
                if(!((point.ToLocalPosition()-eye).sqrMagnitude<=30100f*30100f))return r;
            if(kind==Kind.Throw&&VcsGrenadeRules.TryThrow(arg,d.Slot,out int power,out var tint))
            {
                r.Text=VcsGrenades.Launch(p,m,d,power,tint,out int sent);r.Accepted=sent;
                return r;
            }
            if(kind==Kind.Support&&d.Slot==3)
                return CallSupport(p,s,eye,axis,arg,point,r);
            if(kind==Kind.Report&&(d.Slot==3||d.Slot==4))
            {
                r.Accepted=1;r.Text="Marked   /   Local reference";
                if(new PersistentID{Id=arg}.TryGetUnit(out var target)&&target&&NativeContacts.KnownEnemy(unit.HQ.Value,target))
                {
                    var aim=RocketFireControl.TargetPoint(target);
                    if((aim-eye).sqrMagnitude<=5000f*5000f&&Vector3.Angle(aim-eye,axis)<4&&
                        !VcsGrenades.Blocked(eye,aim)&&ShotPath.Segment(eye,aim,unit,target)&&unit.NetworkHQ)
                    {unit.NetworkHQ.RpcUpdateTrackingInfo(target.persistentID);r.Text="Marked   /   Contact confirmed";}
                }
            }
            if(kind==Kind.Works&&d.Slot==5&&arg<EngineerRecipes.Names.Length)
            {
                if(!VcsFollow.TaskAvailable(s)){r.Text="Engineers unavailable during another task";return r;}
                var work=s.GetComponent<EngineeringWork>();
                bool idle=work&&!work.ordered;
                r.Text=EngineeringWork.OrderBuild(s,(int)arg,point,p);
                // The native build can issue its own route to the site. Preserve it.
                if(idle&&work.ordered){VcsFollow.EndForTask(s);r.Accepted=1;}
            }
            if((kind==Kind.RemotePlant||kind==Kind.RemoteFire)&&d.Slot==1&&m.Secondary is DemolitionWeapon remote)
                return VcsCharges.Apply(p,peer,s,remote,kind==Kind.RemoteFire,arg,eye,axis,r);
            if(kind==Kind.Charge&&d.Slot==1&&m.Secondary is DemolitionWeapon demo)
            {
                if(demo.Special&&!Crockett.Allowed){r.Text=Crockett.Locked;return r;}
                r.Text="Aim at a hostile building within 3 m";
                if(demo.ammo<=0){r.Text="No charges remaining";return r;}
                if(VcsCharges.Contact(s,eye,axis,out var hit,out var targetWall,out _)&&
                    targetWall is Building wall&&wall.HQ.Value!=p.HQ&&
                    Place(demo,s,wall,hit))
                {r.Text=demo.Special?"Green Light armed   /   Withdraw "+Mathf.CeilToInt(demo.Withdrawal)+" m":"Charge armed   /   Withdraw the squad";r.Accepted=1;}
            }
            int trackedCount=(int)kind-(int)Kind.TrackOne+1;
            bool tracked=trackedCount>=1&&trackedCount<=6;
            if(kind==Kind.TrackMany)
            {
                if(!(point.x>=7&&point.x<=byte.MaxValue&&point.x==(int)point.x&&point.y==0&&point.z==0))return r;
                tracked=true;trackedCount=(int)point.x;
            }
            if((kind==Kind.Point||kind==Kind.End||kind==Kind.Load||tracked)&&d.Slot==2&&VcsKit.Indirect(m))
            {
                var a=FieldOperators.For(m);
                if(a!=null&&(!a.Ready||a.Slot!=0||a.Returning||!a.Field||a.Field.Kind!=3||
                    a.Field.Vehicle.HQ.Value!=p.HQ)){r.Text="Gunner position required";return r;}
                if(kind==Kind.End)
                {
                    VcsCannon.Point(m,false);VcsIndirect.Cancel(m);
                    if(a!=null)IndirectFire.CancelField(a.Field);else MortarOrders.Clear(s);
                    r.Text="Cease fire   /   Rounds in flight continue";r.Accepted=1;return r;
                }
                if(s.HoldFire||a!=null&&!a.Field.CanFire){r.Text="Check crew and fire permissions";return r;}
                if(a==null&&(s.HasDestination||!s.DugIn||Time.time<d.SteadyAt))
                {r.Text="Weapon deploying";return r;}
                int accepted;
                if(a==null&&CannonRules.IsGun(m.Weapon))
                {
                    if(kind!=Kind.Point)return r;
                    if(!VcsCannon.PointReady(m)){r.Text="Check breech and ammunition";return r;}
                    if(arg==0)
                    {
                        if(!SquadCommandUI.TryMapGround(point,out var here)||!CombatSafety.FriendlyImpactClear(s,here))
                        {r.Text="Choose clear ground away from friendly units";return r;}
                        // The guided 155 has no configured gun spread. Use the heavy
                        // mortar's ballistic baseline and widen it by 20 percent.
                        float distance=ParaFlight.Horizontal(here-s.Vehicle.GlobalPosition()).magnitude;
                        Vector2 miss=UnityEngine.Random.insideUnitCircle*(.003f*1.2f*distance);
                        point=here+new Vector3(miss.x,0,miss.y);
                    }
                    var cycle=VcsCannon.For(m);
                    cycle.Plot=arg==0;cycle.PlotPoint=point;
                    try{r.Text=IndirectFire.Apply(p,IndirectFire.EncodeUnits(new Unit[]{s.Vehicle},point,0),out accepted);}
                    finally{cycle.Plot=false;}
                    if(accepted==1)
                    {
                        var id=s.Vehicle.persistentID.Id;
                        var mission=IndirectFire.missions.FindLast(x=>x.TargetId==0&&x.HQ==p.HQ&&x.Crews.Contains(id));
                        if(mission==null||mission.Crews.Count!=1){r.Text="Fire mission unavailable";return r;}
                        mission.Remaining=1;
                        IndirectFire.Publish();
                        cycle.Plot=arg==0;cycle.PlotPoint=point;VcsCannon.Point(m,true);
                        r.Text="120 MM    /    1 round on selected point";
                    }
                }
                else if(tracked)
                {
                    if(arg==0||!new PersistentID{Id=arg}.TryGetUnit(out var marked)||!marked||
                        !IndirectFire.IsTarget(p.HQ,marked)){r.Text="Track lost";return r;}
                    r.Text=VcsIndirect.Order(p,m,marked.transform.position.ToGlobalPosition(),trackedCount,out accepted,arg);
                }
                else if(kind==Kind.Load)r.Text=VcsIndirect.StartLoad(m,out accepted);
                else if(arg>=1&&arg<=byte.MaxValue)r.Text=VcsIndirect.Order(p,m,point,(int)arg,out accepted);
                else return r;
                r.Accepted=accepted;
            }
            return r;
        }
    }
}
