using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    // A bunker has three guns on one traverse. A pillbox has independent
    // left and right traverses. Never use FieldWeapon.Gun for all of them.
    internal static class VcsFortification
    {
        const byte Observer=255;
        static readonly ConditionalWeakTable<FieldWeapon,Site> sites=new();
        static readonly ConditionalWeakTable<Member,Seat> mirrors=new();
        static readonly Dictionary<Turret,Site> reserved=new();
        static readonly Dictionary<Gun,Seat> triggering=new();
        internal static bool Is(FieldWeapon f)=>f&&(f.Kind==4||f.Kind==5)&&f.Vehicle is Building;
        static Site Station(FieldWeapon f)=>sites.GetValue(f,Build);
        static Site Build(FieldWeapon f)=>new Site(f);

        internal sealed class Port
        {
            internal readonly Turret Turret;
            internal readonly Gun Gun;
            internal readonly Transform Axis,Muzzle;
            internal readonly WeaponStation Feed;
            internal readonly string Name;
            internal readonly float Limit,Top,Bottom;
            internal readonly int Rank;
            internal MeshRenderer Rack;
            internal Port(Turret turret,Gun gun,WeaponStation feed,Transform muzzle,bool bunker)
            {
                Turret=turret;Gun=gun;Feed=feed;Muzzle=muzzle;
                Axis=F.Get<Transform>(turret,"elevationTransform");
                if(!Axis)Axis=gun.transform;
                Limit=Mathf.Max(0,F.Get<float>(turret,"traverseRange")-.5f);
                Top=Mathf.Clamp(F.Get<float>(turret,"maxElevation")-.2f,0,10);
                Bottom=Mathf.Clamp(-F.Get<float>(turret,"minElevation")-.2f,0,10);
                if(bunker)
                {
                    var n=gun.name.ToLowerInvariant();
                    Rank=n.Contains("lightat")?2:n.Contains("nade")||n.Contains("mgl")?1:0;
                    Name=Rank==0?"BUNKER  /  LMG":Rank==1?"BUNKER  /  GL":"BUNKER  /  LIGHT AT";
                }
                else
                {
                    Rank=turret.transform.parent.localPosition.x<0||turret.name.ToLowerInvariant().Contains("left")?0:1;
                    Name=Rank==0?"PILLBOX  /  LEFT":"PILLBOX  /  RIGHT";
                }
            }
            internal bool Valid=>Gun&&Muzzle&&Axis&&Turret&&Feed!=null;
            internal void Clamp(FieldWeapon field,ref float yaw,ref float pitch)
            {
                float zero=Turret.transform.parent.eulerAngles.y;
                float relative=Mathf.Clamp(Mathf.DeltaAngle(zero,yaw),-Limit,Limit);
                float hull=field.transform.eulerAngles.y,range=field.Kind==4?44:70;
                relative=Mathf.Clamp(Mathf.DeltaAngle(hull,zero+relative),-range,range);
                yaw=Mathf.Repeat(hull+relative,360f);
                // The upper corners of a recessed embrasure close in toward
                // the edges. Keep the requested point visible through it.
                float cap=Mathf.Lerp(10,7,Mathf.InverseLerp(.6f,1f,Mathf.Abs(relative)/range));
                pitch=Mathf.Clamp(pitch,-Mathf.Min(cap,Top),Mathf.Min(cap,Bottom));
            }
        }

        internal sealed class Site
        {
            internal readonly FieldWeapon Field;
            internal readonly Port[] Ports;
            internal readonly Turret[] Turrets;
            internal readonly Seat[] Occupants;
            internal Site(FieldWeapon field)
            {
                Field=field;
                Turrets=field.GetComponentsInChildren<Turret>(true);
                Occupants=new Seat[Turrets.Length];
                var list=new List<Port>(3);
                foreach(var t in Turrets)
                {
                    var feeds=F.Get<WeaponStation[]>(t,"weaponStations");
                    if(feeds==null)continue;
                    foreach(var feed in feeds)
                    {
                        if(feed?.Weapons==null)continue;
                        foreach(var w in feed.Weapons)
                        {
                            if(!(w is Gun gun)||!gun||gun.attachedUnit!=field.Vehicle)continue;
                            var sockets=F.Get<Transform[]>(gun,"muzzles");
                            if(sockets==null||sockets.Length==0||!sockets[0]||list.Exists(p=>p.Gun==gun))continue;
                            list.Add(new Port(t,gun,feed,sockets[0],field.Kind==4));
                        }
                    }
                }
                list.Sort((a,b)=>a.Rank.CompareTo(b.Rank));
                Ports=list.ToArray();
            }
            internal int Slot(Port port)=>Array.IndexOf(Turrets,port.Turret);
            internal void Reserve()
            {
                if(reserved.ContainsKey(Field.Turret))return;
                foreach(var turret in Turrets)if(turret)
                {
                    reserved[turret]=this;
                    F.Set<Unit>(turret,"target",null);
                }
                foreach(var p in Ports)if(p.Gun)
                {
                    CombatSafety.ReleaseTrigger(p.Gun);
                    p.Gun.SetTarget(null);
                }
                Field.nextAcquire=Time.time+.2f;
            }
            internal void Return()
            {
                foreach(var occupant in Occupants)if(occupant!=null)return;
                foreach(var t in Turrets)if(!ReferenceEquals(t,null))reserved.Remove(t);
                if(Field)Field.nextAcquire=0;
            }
        }

        internal sealed class Seat
        {
            internal Member Member;
            internal uint Token;
            internal Site Site;
            internal VcsMotor.Drive Driver;
            internal byte Index=Observer;
            internal bool Initialized;
            internal float Reload;
            internal Quaternion Orientation;
            Quaternion previous;
            float received;
            internal Quaternion View=>Quaternion.Slerp(previous,Orientation,Mathf.Clamp01((Time.unscaledTime-received)/.045f));
            internal void Receive(float pitch,float yaw)
            {
                // A pose is sent every 50 ms. Blend successive physical poses
                // only on that mount, never across a change of firing port.
                var next=Quaternion.Euler(pitch,yaw,0);
                previous=received>0&&Time.unscaledTime-received<.18f?View:next;
                Orientation=next;received=Time.unscaledTime;
                Apply(next);
            }
            internal void Apply(Quaternion rotation)
            {
                var p=Selected;
                var e=rotation.eulerAngles;
                p.Turret.transform.localRotation=Quaternion.Euler(0,Mathf.DeltaAngle(p.Turret.transform.parent.eulerAngles.y,e.y),0);
                p.Axis.localRotation=Quaternion.Euler(e.x,0,0);
            }
            internal Port Selected=>Index<Site.Ports.Length?Site.Ports[Index]:null;
            internal bool Valid=>Site.Field&&Site.Field.Vehicle&&!Site.Field.Vehicle.disabled&&
                Member?.Owner&&Token!=0&&Token==VcsLink.Assignment(Member.Owner)&&
                FieldOperators.For(Member) is FieldOperators.Assignment a&&a.Field==Site.Field&&a.Ready&&!a.Returning;
            internal void Leave()
            {
                var old=Selected;
                if(old==null)return;
                if(old.Rack)old.Rack.gameObject.SetActive(false);
                Index=Observer;
                if(Driver==null)return;
                if(old.Gun)CombatSafety.ReleaseTrigger(old.Gun);
                triggering.Remove(old.Gun);
                int slot=Site.Slot(old);
                if(slot>=0&&Site.Occupants[slot]==this)Site.Occupants[slot]=null;
                Driver.PressUntil=0;Driver.Held=Driver.ReloadHeld=false;
            }
            internal bool Select(byte index)
            {
                if(index>=Site.Ports.Length)return false;
                var p=Site.Ports[index];
                if(!p.Valid)return false;
                if(Index==index)
                {
                    if(p.Rack&&!p.Rack.gameObject.activeSelf)p.Rack.gameObject.SetActive(true);
                    return true;
                }
                int slot=Site.Slot(p);
                if(slot<0)return false;
                if(Driver!=null&&Site.Occupants[slot]!=null&&Site.Occupants[slot]!=this)return false;
                bool reset=Selected?.Turret!=p.Turret;
                Leave();
                Index=index;
                if(reset){Initialized=false;received=0;}
                if(Driver!=null)
                {
                    Site.Reserve();
                    Site.Occupants[slot]=this;
                    triggering[p.Gun]=this;
                    F.Set(p.Gun,"weaponStation",p.Feed);
                    p.Feed.AssessAmmo();
                    Driver.ReadyAt=Time.time+.22f;
                }
                Orientation=p.Muzzle.rotation;
                if(Site.Field.Kind==4)
                {
                    if(!p.Rack)p.Rack=VcsPortModel.Fit(p);
                    if(p.Rack)p.Rack.gameObject.SetActive(true);
                }
                return true;
            }
        }

        static Seat For(Member m)
        {
            if(m==null||!FieldOperators.Detached(m))return null;
            var seat=VcsMotor.Driver(m)?.Fort;
            if(seat==null&&!mirrors.TryGetValue(m,out seat))return null;
            return seat.Valid?seat:null;
        }
        internal static void Forget(Member m)
        {
            if(m!=null&&mirrors.TryGetValue(m,out var peer)){peer.Leave();mirrors.Remove(m);}
        }
        internal static void Release(VcsMotor.Drive d)
        {
            var seat=d.Fort;
            if(seat==null)return;
            seat.Leave();seat.Site.Return();
            d.Fort=null;d.Mount=null;
        }
        internal static Gun Selected(Member m)=>For(m)?.Selected?.Gun;
        internal static string Name(Member m)=>For(m)?.Selected?.Name??"FIRING PORT";
        internal static bool Owned(Turret t)=>reserved.Count!=0&&t&&reserved.ContainsKey(t);
        internal static VcsMotor.Drive Driver(Gun g)=>triggering.Count!=0&&triggering.TryGetValue(g,out var s)?s.Driver:null;
        internal static Gun At(FieldWeapon f,int index)
        {
            if(!Is(f))return index==0&&f?f.Gun:null;
            var ports=Station(f).Ports;
            return (uint)index<ports.Length?ports[index].Gun:null;
        }
        internal static int Number(FieldWeapon f,Gun g)
        {
            if(!Is(f))return f&&f.Gun==g?0:-1;
            var ports=Station(f).Ports;
            for(int i=0;i<ports.Length;i++)if(ports[i].Gun==g)return i;
            return -1;
        }
        internal static bool Manual(Turret t,out Vector3 direction)
        {
            direction=default;
            if(reserved.Count==0||!reserved.TryGetValue(t,out var site))return false;
            var seat=site.Occupants[Array.IndexOf(site.Turrets,t)];
            if(seat!=null&&seat.Valid&&site.Field.CanFire)
                direction=Quaternion.Euler(seat.Driver.Input.Pitch,seat.Driver.Input.Yaw,0)*Vector3.forward;
            return true;
        }

        internal static void Tick(Member m,VcsMotor.Drive d,FieldOperators.Assignment a)
        {
            var field=a.Field;
            if((d.Fort!=null&&(!d.Fort.Valid||d.Fort.Site.Field!=field))||(d.Mount&&d.Mount!=field))
                VcsStation.Release(d);
            if(!a.Ready||a.Returning||!field.Vehicle||field.Vehicle.disabled||!field.Vehicle.IsServer||
               field.Vehicle.HQ.Value!=m.Owner.Vehicle.HQ.Value||d.Slot!=2)
            {Release(d);return;}
            if(d.Fort==null)
            {
                d.Mount=field;
                d.Fort=new Seat{Member=m,Token=VcsLink.Assignment(m.Owner),Site=Station(field),Driver=d};
            }
            var seat=d.Fort;
            if(seat.Selected==null&&seat.Site.Ports.Length!=0)
            {
                byte first=(byte)(field.Kind==5&&a.Slot==1?1:0);
                if(!seat.Select(first)&&field.Kind==5)seat.Select((byte)(1-first));
            }
            var p=seat.Selected;
            if(p==null)return;
            if(!p.Valid){Release(d);return;}
            var gun=p.Gun;
            var input=d.Input;
            p.Clamp(field,ref input.Yaw,ref input.Pitch);
            d.Input=input;
            bool available=field.CanFire&&!m.Owner.HoldFire&&Time.time>=d.ReadyAt&&Time.deltaTime>0;
            int loaded=gun.GetAmmoLoaded();
            bool early=available&&input.Reload&&!d.ReloadHeld&&loaded>0&&loaded<F.Get<int>(gun,"magazineCapacity")&&
                F.Get<int>(gun,"magazines")>0&&gun.GetReloadProgress()<=0;
            d.ReloadHeld=input.Reload;
            if(early)
            {
                CombatSafety.ReleaseTrigger(gun);
                F.Set(gun,"weaponStation",p.Feed);
                F.Set(gun,"bulletsLoaded",0);
                gun.ammo=SquadSupply.GunAmmo(gun);
                p.Feed.AssessAmmo();
                gun.enabled=true;
                m.Owner.PushWeaponState=true;
            }
            bool ready=available&&!early&&loaded>0&&gun.GetReloadProgress()<=0;
            if(ready&&input.Fire&&!d.Held)d.PressUntil=Time.time+.085f;
            d.Held=input.Fire;
            if(!ready)d.PressUntil=0;
            if(!ready||!input.Fire&&Time.time>=d.PressUntil)
            {CombatSafety.ReleaseTrigger(gun);return;}
            // The camera is on the physical mount. Fire along its actual bore,
            // even while traversing. Never converge on an off-screen aim point.
            gun.Safety=false;
            gun.Fire(field.Vehicle,null,Vector3.zero,p.Feed,default);
        }
        internal static string Choose(VcsMotor.Drive d,uint id,int port,out bool done)
        {
            var seat=d.Fort;
            done=false;
            if(seat==null||!seat.Valid||seat.Site.Field.Vehicle.persistentID.Id!=id||
               (uint)port>=seat.Site.Ports.Length||d.Slot!=2)return "Firing port unavailable";
            done=seat.Select((byte)port);
            return done?seat.Selected.Name:"Another operator is at that port";
        }
        internal static bool Commands(Member m)
        {
            var a=FieldOperators.For(m);
            if(a==null||!Is(a.Field))return false;
            if(Input.GetKeyDown(KeyCode.F)||VcsPad.InteractDown)
            {VcsTools.Station(m.Owner,m,null);return true;}
            int next=Input.GetKeyDown(KeyCode.Alpha1)?0:Input.GetKeyDown(KeyCode.Alpha2)?1:Input.GetKeyDown(KeyCode.Alpha3)?2:-1;
            var seat=For(m);
            if(VcsPad.NextDown&&seat!=null&&seat.Site.Ports.Length>0)next=(seat.Index+1)%seat.Site.Ports.Length;
            if(next<0)return false;
            if(seat==null||next>=seat.Site.Ports.Length)Vcs.Notify("Firing port unavailable");
            else VcsTools.SelectPort(m.Owner,a.Field,next);
            return true;
        }
        internal static void Filter(Member m,ref VcsInput input)
        {
            var seat=For(m);
            var p=seat?.Selected;
            if(p==null||!p.Valid)return;
            if(!seat.Initialized)
            {
                var start=seat.Driver==null?seat.Orientation:p.Muzzle.rotation;
                input.Yaw=start.eulerAngles.y;input.Pitch=Mathf.DeltaAngle(0,start.eulerAngles.x);
                seat.Initialized=true;
            }
            p.Clamp(seat.Site.Field,ref input.Yaw,ref input.Pitch);
            Vcs.Yaw=input.Yaw;Vcs.Pitch=input.Pitch;input.Lean=0;
        }
        internal static bool Visual(Member m,out Vector3 origin,out Vector3 forward)
        {
            origin=forward=default;
            var p=For(m)?.Selected;
            if(p==null||!p.Valid)return false;
            origin=p.Muzzle.position;forward=p.Muzzle.forward;return true;
        }
        internal static bool Camera(Member m,Transform camera,ref float fov,float ads)
        {
            var seat=For(m);var p=seat?.Selected;
            if(p==null||!p.Valid)return false;
            var rotation=seat.Driver==null?seat.View:p.Muzzle.rotation;
            if(seat.Driver==null)seat.Apply(rotation);
            bool light=seat.Site.Field.Kind==4;
            float eye=light?.125f:.173f;
            // Keep the hip eye inside the pillbox aperture, above the offset feed box.
            var at=p.Axis.position+rotation*new Vector3(light?Mathf.Lerp(-.06f,0,ads):0,Mathf.Lerp(eye+.028f,eye,ads),
                light?Mathf.Lerp(-.53f,-.45f,ads):Mathf.Lerp(-.23f,-.21f,ads));
            camera.SetPositionAndRotation(at,rotation);
            fov=Mathf.Lerp(69,light?35:29,ads);return true;
        }
        internal static float Progress(Member m,Gun g)
        {
            var seat=For(m);
            return seat!=null&&seat.Driver==null?seat.Reload:Mathf.Clamp01(g.GetReloadProgress());
        }
        internal static string Hint(Member m,FieldOperators.Assignment a)
        {
            if(a.Returning)return "Leaving position";
            string leave=VcsPad.Last?"Hold X   Leave":"F   Leave";
            if(!a.Ready)return "Entering position     "+leave;
            if(m.Owner.HoldFire||a.Field.HoldFire)return "Hold fire     "+leave;
            if(!a.Field.Operating)return $"Waiting for crew  {a.Field.ReadyCrew}/{a.Field.RequiredCrew}     "+leave;
            if(!Selected(m))return "Assisting gunner     "+leave;
            if(VcsPad.Last)return "Y   Next port     LT   Sight     RT   Fire     X   Reload     "+leave;
            return (a.Field.Kind==4?"1   LMG     2   GL     3   AT":"1   Left MG     2   Right MG")+"     RMB   Sight     R   Reload     "+leave;
        }
        // Pose extension. All authority, including fire and ammunition, stays
        // on the server. Clients receive the actual traverse, not mouse intent.
        internal static bool Write(BinaryWriter w,Member m)
        {
            var seat=VcsMotor.Driver(m)?.Fort;
            if(seat==null||!seat.Valid)return false;
            var p=seat.Selected;
            var angles=p!=null&&p.Valid?p.Muzzle.eulerAngles:Vector3.zero;
            w.Write((sbyte)0);w.Write(seat.Site.Field.Vehicle.persistentID.Id);w.Write(seat.Site.Field.Vehicle.NetId);
            w.Write(seat.Index);w.Write((short)Mathf.RoundToInt(Mathf.DeltaAngle(0,angles.y)*100));
            w.Write((short)Mathf.RoundToInt(Mathf.DeltaAngle(0,angles.x)*100));
            w.Write((byte)(p!=null&&p.Valid?Mathf.RoundToInt(Mathf.Clamp01(p.Gun.GetReloadProgress())*255):0));return true;
        }
        internal static void Sync(Member m,uint token,byte[] b)
        {
            if(!mirrors.TryGetValue(m,out var peer)&&b.Length!=84)return;
            var a=FieldOperators.For(m);
            if(b.Length!=84||a==null||!a.Ready||a.Returning||!Is(a.Field)||a.Field.Vehicle.IsServer||
               a.Field.Vehicle.persistentID.Id!=BitConverter.ToUInt32(b,70)||a.Field.Vehicle.NetId!=BitConverter.ToUInt32(b,74))
            {Forget(m);return;}
            if(peer!=null&&(peer.Token!=token||peer.Site.Field!=a.Field)){Forget(m);peer=null;}
            if(peer==null)
            {
                peer=new Seat{Member=m,Token=token,Site=Station(a.Field)};
                mirrors.Add(m,peer);
            }
            if(b[78]==Observer||!peer.Select(b[78])){peer.Leave();return;}
            float yaw=BitConverter.ToInt16(b,79)*.01f,pitch=BitConverter.ToInt16(b,81)*.01f;
            peer.Reload=b[83]/255f;
            peer.Receive(pitch,yaw);
        }
    }
}
