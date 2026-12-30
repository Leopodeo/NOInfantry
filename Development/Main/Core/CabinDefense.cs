using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    // One coordinator per transport. A cargo preview is never spawned, fired or
    // converted into a second squad just to man an opening.
    internal sealed partial class CabinDefense
    {
        // A live player keeps their squad in its assigned seats. Other
        // passengers may still cover a door while the gear is down.
        internal static Func<Squad,bool> PlayerSquad=null;
        internal static bool Controlled(Squad team)=>PlayerSquad?.Invoke(team)==true;
        private static readonly Dictionary<Aircraft,CabinDefense> watches=new Dictionary<Aircraft,CabinDefense>();
        private static readonly List<Aircraft> retired=new List<Aircraft>();
        private static readonly List<CabinDefense> step=new List<CabinDefense>();
        private bool failed;
        private static float scan;
        private readonly Aircraft a;
        private readonly List<Passenger> people=new List<Passenger>();
        private readonly Post[] posts={new Post(-1),new Post(1),new Post(0),new Post(0)};
        private float alertUntil,checkAt,rosterAt,began,receivedUntil;
        internal int Bullets,Rockets;
        internal int Count=>posts.Count(p=>p.Seat>=0);
        internal float Rise=>Mathf.Clamp01((Time.time-began)/DeploymentTempo.Duration(.8f));
        private bool active;
        private float transitionUntil;
        internal static bool Standing(Aircraft a)=>a&&watches.TryGetValue(a,out var w)&&
            (w.active&&w.Rise>=.99f||Time.time<w.transitionUntil);
        internal static Post Station(Member member)
        {
            if(member==null||!member.Owner||member.Owner.CarrierId==0)return null;
            if(!(new PersistentID{Id=member.Owner.CarrierId}.TryGetUnit(out var unit))||!(unit is Aircraft carrier))return null;
            var w=For(carrier);if(w==null)return null;
            foreach(var p in w.posts)if(p.Seat>=0&&p.Move>0&&p.Person?.Soldier==member&&!Controlled(member.Owner))return p;
            return null;
        }
        private CabinDefense(Aircraft aircraft){a=aircraft;}
        internal static CabinDefense For(Aircraft a)=>a&&watches.TryGetValue(a,out var w)&&w.active?w:null;
        private static bool Supported(Aircraft a)=>a&&a.definition&&
            ((Transport.IsIbis(a.definition)&&!HelicopterTransport.Super(a.definition))||CompactAirTransport.Available(a.definition)||
             (a.definition.unitName??"").IndexOf("Tarantula",StringComparison.OrdinalIgnoreCase)>=0);
        private static CabinDefense Get(Aircraft a)
        {
            if(!watches.TryGetValue(a,out var w))watches.Add(a,w=new CabinDefense(a));
            return w;
        }
        internal static void Alert(Aircraft a,Unit attacker)
        {
            if(Supported(a)&&a.IsServer&&!a.disabled&&attacker&&attacker.HQ.Value!=null&&
               a.HQ.Value!=null&&attacker.HQ.Value!=a.HQ.Value)Get(a).alertUntil=Time.time+8f;
        }
        internal static void Reset(){watches.Clear();retired.Clear();step.Clear();scan=0;}
        internal static void Tick()
        {
            var net=NetworkManagerNuclearOption.i;
            if(net==null)return;
            if(net.Server.Active&&Time.time>=scan&&Plugin.CabinDefenseEnabled.Value)
            {
                scan=Time.time+.45f;
                foreach(var u in UnitRegistry.allUnits)
                    if(u is Aircraft carrier&&carrier&&!carrier.disabled&&carrier.IsServer&&carrier.gearDeployed&&Supported(carrier))
                        Get(carrier);
            }
            retired.Clear();
            // Native damage callbacks can wake another aircraft during emission.
            step.Clear();step.AddRange(watches.Values);
            foreach(var w in step)
            {
                if(!w.a||w.a.disabled){retired.Add(w.a);continue;}
                if(w.failed)continue;
                try
                {
                if(w.a.IsServer)
                {
                    if(!w.a.gearDeployed||!Plugin.CabinDefenseEnabled.Value)
                    {
                        w.Stop();
                        if(Time.time>=w.alertUntil)retired.Add(w.a);
                        continue;
                    }
                    if(Time.time>=w.checkAt)w.Evaluate();
                }
                else if(Time.time>=w.receivedUntil){retired.Add(w.a);continue;}
                if(w.active)w.UpdatePositions();
                }
                catch(Exception error)
                {
                    w.failed=true;w.Stop();
                    Plugin.Log.LogError("Door gunners paused for "+w.a.name+" after an error: "+error);
                }
            }
            foreach(var dead in retired)
            {
                var old=watches[dead];
                foreach(var post in old.posts)if(post.Sight)UnityEngine.Object.Destroy(post.Sight.gameObject);
                if(old.emitter)UnityEngine.Object.Destroy(old.emitter.gameObject);
                watches.Remove(dead);
            }
        }
        private void Stop()
        {
            if(!active)return;
            if(!failed&&Rise>=.99f&&a.gearDeployed&&Busy())transitionUntil=Time.time+.75f;
            active=false;people.Clear();rosterAt=0;
            foreach(var p in posts)p.Release();
        }
        private bool Busy()
        {
            if(FieldCabin.RampBusy(a)||PhysicalRopes.Deployed(a))return true;
            foreach(var s in Squad.Live)
                if(s&&s.CarrierId==a.persistentID.Id&&
                   (s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Deploying&&
                    (s.Deployment==null||!s.Deployment.AirframeClear)||s.Mode==SquadMode.Paradropping&&
                    s.Flight!=null&&(s.Flight.Waiting>0||s.Flight.Roping>0)))return true;
            foreach(var passenger in CSAR.Passengers)
                if(passenger.Carrier==a&&passenger.Phase!=3&&passenger.Phase!=4)return true;
            return false;
        }
        private static bool Hostile(Aircraft a,Unit u)
        {
            if(!u||u.disabled||!(u is GroundVehicle||u is Aircraft)||!NativeContacts.KnownEnemy(a.HQ.Value,u))return false;
            return !u.TryGetComponent<Squad>(out var s)||s.Initialized&&s.Exposed&&s.Mode!=SquadMode.Carried&&s.AliveCount>0;
        }
        private void Evaluate()
        {
            checkAt=Time.time+(active?.095f:.35f);
            if(a.HQ.Value==null||!a.rb||!a.weaponManager||a.weaponStations==null||Busy()){Stop();return;}
            var enemies=NativeContacts.For(a.HQ.Value);
            float radius=Plugin.CabinDefenseRadius.Value;
            foreach(var u in enemies)
                if(u&&(u.transform.position-a.transform.position).sqrMagnitude<=radius*radius&&Hostile(a,u))
                {alertUntil=Mathf.Max(alertUntil,Time.time+4f);break;}
            if(Time.time>=alertUntil){Stop();return;}
            if(Time.time>=rosterAt)
            {
                rosterAt=Time.time+.55f;
                SelectPosts(enemies);
            }
            bool any=false;
            foreach(var p in posts)
            {
                if(p.Seat<0)continue;
                if(!p.Person.Valid(a)||p.Side==0&&Transport.RampDenied(a)){p.Release();rosterAt=0;continue;}
                any=true;
            }
            if(!any){Stop();return;}
            if(!active)
            {
                active=true;began=Time.time-TransportReadiness.Progress(a)*DeploymentTempo.Duration(.8f);
                checkAt=Time.time+.10f;
            }
            foreach(var p in posts)
                if(p.Seat>=0&&p.Move>=.99f&&p.Open)Engage(p,enemies);
        }

        // If VCS is present, yield the entire aircraft to a human door station.
        private static MethodInfo occupied;
        private static object left,right;
        private static bool looked;
        private bool ManualStation()
        {
            if(!looked)
            {
                looked=true;
                foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    var type=assembly.GetType("NOInfantry.Squads.VcsVehicle");
                    if(type==null)continue;
                    var m=type.GetMethod("Occupied",BindingFlags.NonPublic|BindingFlags.Static);
                    if(m==null||m.GetParameters().Length!=3)continue;
                    var seat=m.GetParameters()[1].ParameterType;
                    if(!seat.IsEnum||!Enum.IsDefined(seat,"Port")||!Enum.IsDefined(seat,"Starboard"))continue;
                    left=Enum.Parse(seat,"Port");right=Enum.Parse(seat,"Starboard");occupied=m;break;
                }
            }
            if(occupied==null)return false;
            try{return (bool)occupied.Invoke(null,new object[]{a,left,null})||(bool)occupied.Invoke(null,new object[]{a,right,null});}
            catch(Exception){return true;}
        }
        internal sealed class Passenger
        {
            internal Member Soldier;
            internal MountedUnit Mount;
            internal Squad Team;
            internal int Seat,Index;
            internal bool Valid(Aircraft a)
            {
                if(!ReferenceEquals(Mount,null))return Mount&&Mount.attachedUnit==a&&Mount.ammo>0&&!F.Get<bool>(Mount,"fired");
                return Team&&!Controlled(Team)&&Team.Mode==SquadMode.Carried&&Team.CarrierId==a.persistentID.Id&&Team.Vehicle&&
                    !Team.Vehicle.disabled&&Team.Vehicle.HQ.Value==a.HQ.Value&&!Team.HoldFire&&Soldier.Part&&
                    Soldier.Part.hitPoints>0&&!Soldier.Model.Dead&&!FieldOperators.Detached(Soldier);
            }
        }
        private void Add(Squad s,MountedUnit mount,int start)
        {
            if(!s||start<0||s.Members==null||Motorbikes.Is(s.Spec))return;
            int rank=mount?s.Members.Length:s.AliveCount;
            for(int i=0;i<s.Members.Length;i++)
            {
                var m=s.Members[i];
                if(m==null||!mount&&(!m.Part||m.Part.hitPoints<=0||m.Model.Dead))continue;
                int seat=start+--rank;
                if(!(m.Weapon is Gun)||Emplacements.CrewServed(s,m))continue;
                var person=new Passenger{Soldier=m,Team=s,Mount=mount,Seat=seat,Index=i};
                if(person.Valid(a)&&(Rounds(person,false)>0||Rounds(person,true)>0))people.Add(person);
            }
        }
        private void SelectPosts(Unit[] contacts)
        {
            people.Clear();
            if(!ManualStation())
            {
                foreach(var m in Transport.Fresh(a))Add(m.definition.unitPrefab.GetComponent<Squad>(),m,Transport.RailSeat(a,m));
                foreach(var s in Transport.Carried(a))Add(s,null,s.SeatOffset);
            }
            if(people.Count==0){foreach(var post in posts)post.Release();return;}
            int allowed=CargoBayOccupancy.Doors(a);
            if(Transport.RampDenied(a)||FieldCabin.BlocksTroopRamp(a)||CompactAirTransport.Is(a.definition))allowed&=6;
            // Allocate a first gunner at each relevant opening before filling a
            // wider ramp. Prefer the threatened side for a short-handed team.
            foreach(var p in posts)
            {
                p.Weight=0;
                p.Available=(allowed&DoorRouting.Bit(p.Side))!=0&&DoorRouting.Frame(a,p.Side,out _);
                if(!p.Available){p.Release();continue;}
                foreach(var target in contacts)
                {
                    if(!target||target.disabled)continue;
                    var d=target.transform.position-a.transform.position;
                    if(d.sqrMagnitude>Plugin.CabinDefenseRadius.Value*Plugin.CabinDefenseRadius.Value)continue;
                    float score=Vector3.Dot(d.normalized,Out(p.Side));
                    if(score>.34f&&Hostile(a,target))p.Weight=Mathf.Max(p.Weight,score+(target is GroundVehicle&&!target.GetComponent<Squad>()?1:0));
                }
            }
            var ordered=posts.Take(3).OrderByDescending(p=>p.Weight).Concat(posts.Skip(3));
            foreach(var p in ordered)
            {
                if(!p.Available)continue;
                Passenger best=null;float low=float.MaxValue;
                DoorRouting.Frame(a,p.Side,out var portal);
                var center=a.transform.InverseTransformPoint(portal);
                foreach(var person in people)
                {
                    var seat=Cabin.Seat(a,person.Seat);
                    if(CompactAirTransport.Vandal(a.definition)&&(seat.x<0?-1:1)!=p.Side)continue;
                    float score=Vector3.Distance(seat,center);
                    if(p.Seat==person.Seat)score-=3f;
                    if(p.Weight>1&&Rounds(person,true)>0)score-=12f;
                    if(score<low){low=score;best=person;}
                }
                if(best==null){p.Release();continue;}
                people.Remove(best);
                if(p.Seat!=best.Seat){p.Release();p.Seat=best.Seat;}
                p.Person=best;
            }
        }
        private Vector3 Out(int side)=>side==0?-a.transform.forward:a.transform.right*side;
        internal sealed class Post
        {
            internal readonly int Side;
            internal Passenger Person;
            internal int Seat=-1;
            internal bool Open,Available;
            internal Vector3 Foot,Axis;
            internal float Move,NextShot,Weight,Flash=-1;
            internal int Burst; internal Recording Sound;
            internal Gun Source;
            internal BulletSim Sim;
            internal Transform Sight;
            internal bool Raising;
            internal bool Shoulder=>Raising||Time.time-Flash<.7f&&Sound==Recording.Launcher;
            internal string Clip=>Move<.97f?"Walk":Shoulder?"Shoulder":Time.time-Flash<.13f?"Fire":"Aim";
            internal void Aim(WeaponAimPose pose){if(Sight)pose.DoorAim(Sight,Shoulder,Flash);}
            internal Post(int side){Side=side;}
            internal void Release(){Person=null;Seat=-1;Move=0;Raising=false;Flash=-1;Axis=Vector3.zero;Open=false;Source=null;Sim=null;Burst=0;}
        }
        private void UpdatePositions()
        {
            bool ramp=false;
            foreach(var p in posts)
            {
                if(p.Seat<0)continue;
                if(p.Side==0&&!ramp){Transport.PrepareDropRamp(a);ramp=true;}
                if(!DoorRouting.Frame(a,p.Side,out var world)){p.Open=false;continue;}
                p.Open=DoorRouting.Ready(a,p.Side);
                var end=a.transform.InverseTransformPoint(world);
                if(p.Side==0)
                {
                    end.z+=.24f;
                    if(posts[3].Seat>=0)end.x+=p==posts[2]?-.34f:.34f;
                }
                else end.x-=p.Side*(CompactAirTransport.Is(a.definition)?.22f:.33f);
                end.y=Cabin.For(a).Floor;
                p.Foot=end;
                if(!GameManager.IsHeadless)
                {
                    if(!p.Sight)
                    {
                        p.Sight=new GameObject("Passenger sight").transform;
                        p.Sight.SetParent(a.transform,false);
                    }
                    var axis=p.Axis.sqrMagnitude>.1f?a.transform.TransformDirection(p.Axis):Out(p.Side);
                    p.Sight.SetPositionAndRotation(Eye(p)+Out(p.Side)*.38f+axis*.53f,Quaternion.LookRotation(axis,a.transform.up));
                }
                if(Rise>=.95f)p.Move=Mathf.MoveTowards(p.Move,1f,Time.deltaTime*2.35f/Mathf.Max(1f,(end-Cabin.Seat(a,p.Seat)).magnitude));
            }
        }
        internal Post Place(int seat,ref Vector3 foot,ref float yaw,Animation clip)
        {
            foreach(var p in posts)
            {
                if(p.Seat!=seat||p.Move<=0)continue;
                var d=p.Foot-foot;
                float progress=Mathf.SmoothStep(0,1,p.Move);
                foot+=progress*d;
                var local=p.Axis.sqrMagnitude>.1f?p.Axis:(p.Side==0?Vector3.back:Vector3.right*p.Side);
                float turn=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
                yaw=Mathf.LerpAngle(yaw,turn,Mathf.Min(1,progress*3f));
                if(!clip)return p;
                string key=p.Clip;
                if(clip[key]==null)key="Idle";
                if(clip[key]==null)return p;
                clip.Play(key);float oldSpeed=clip[key].speed;clip[key].speed=0;
                clip[key].normalizedTime=key=="Walk"?Mathf.Repeat(p.Move*Mathf.Max(1,d.magnitude),1):
                    key=="Fire"?Mathf.Clamp01((Time.time-p.Flash)/.13f):.45f;
                clip.Sample();clip.Stop();clip[key].speed=oldSpeed;return p;
            }
            return null;
        }
    }
}

