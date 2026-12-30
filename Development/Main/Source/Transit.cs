using System.Collections.Generic;
using System.IO;
using NuclearOption.Networking;
using System;
using UnityEngine;
using HarmonyLib;

namespace NOInfantry.Squads
{
    // Keep the add-on loadable on releases without per-passenger movement.
    [HarmonyPatch]
    internal static partial class VcsTransit
    {
        internal delegate bool CheckFoot(Squad s,int index);
        internal delegate bool HoldExit(Dismount d,Squad s,int index,bool hold);
        internal delegate bool LandExit(Dismount d,Squad s,int index,Vector3 position);
        internal delegate bool HasExit(Dismount d,int index);
        static readonly CheckFoot Released=Bind<CheckFoot>(typeof(Dismount),"OnFoot");
        static readonly HoldExit SetExit=Bind<HoldExit>(typeof(Dismount),"SetManual");
        static readonly LandExit StepOut=Bind<LandExit>(typeof(Dismount),"TryGroundMember");
        static readonly HasExit OwnExit=Bind<HasExit>(typeof(Dismount),"Manual");
        static T Bind<T>(Type type,string method) where T:class
        {
            var m=AccessTools.Method(type,method);
            return m==null?null:Delegate.CreateDelegate(typeof(T),m,false) as T;
        }
        internal static bool OnFoot(Squad s,int index) => s!=null &&
            (s.Mode==SquadMode.Ground || (Released!=null && Released(s,index)));
        delegate bool TakeEntry(Embark b,Squad s,int i,bool take);
        delegate bool EntryPath(Embark b,Squad s,int i,out Vector3 inside,out Vector3 lip,out Vector3 step);
        delegate Vector3 PortalPoint(Dismount d,int i);
        static readonly TakeEntry SetEntry=Bind<TakeEntry>(typeof(Embark),"Steer");
        static readonly EntryPath GetEntry=Bind<EntryPath>(typeof(Embark),"Door");
        static readonly PortalPoint Entry=Bind<PortalPoint>(typeof(Dismount),"EntryFor"),Lip=Bind<PortalPoint>(typeof(Dismount),"ExitFor");
        internal static bool Supported => Released!=null&&SetExit!=null&&StepOut!=null&&SetEntry!=null&&GetEntry!=null&&Entry!=null&&Lip!=null;
        enum Leg:byte { Approach=1,Threshold,Inside,ToSeat }
        static readonly Dictionary<Squad,Walker> moving=new Dictionary<Squad,Walker>();
        static readonly Dictionary<Squad,float> requireLift=new Dictionary<Squad,float>();
        static bool Occupied(Squad s,int i,out Walker w)
        {
            w=null;
            return s && s.CarrierId!=0 && moving.TryGetValue(s,out w) && w.Index==i && w.Id==s.CarrierId && w.Carrier &&
                !w.Carrier.disabled && !OnFoot(s,i) && TransportMode(s) &&
                (s.Server || Time.unscaledTime-w.Received<.55f);
        }
        static bool TransportMode(Squad s)=>s.Mode==SquadMode.Carried||s.Mode==SquadMode.Boarding||s.Mode==SquadMode.Deploying;
        internal static bool Walking(Squad s,int i)=>Occupied(s,i,out _);
        internal static bool Cabin(Squad s,int i)=>Occupied(s,i,out var w)&&w.State>=Leg.Inside;
        internal static bool SeatedView(Squad s,int i)=>Occupied(s,i,out var w)&&w.State>=Leg.Threshold;
        internal static bool TowardsSeat(Squad s,int i)=>Occupied(s,i,out var w)&&w.State==Leg.ToSeat;
        internal static bool Aisle(Squad s,int i,out Vector3 position,out float height)
        {
            if(Occupied(s,i,out var w))
            {
                position=w.World(s.Server);height=w.Head;
                return true;
            }
            position=default;height=0;return false;
        }
        internal static void Read(Squad s,ref VcsInput input,bool map)
        {
            if(!Supported||!TransportMode(s))return;
            if(map){input.X=input.Y=0;return;}
            // The camera is ship-relative when seated. Send its true direction
            // while retaining a relative mouse accumulator on the local machine.
            if(VcsView.Camera && VcsView.Seated)input.Yaw=VcsView.Camera.transform.eulerAngles.y;
            input.Reload=Input.GetKeyDown(KeyCode.F)||VcsPad.ReloadDown;
        }
        internal static void Release(Squad s,int i)
        {
            if(ReferenceEquals(s,null))return;
            requireLift.Remove(s);
            if(moving.TryGetValue(s,out var w)&&w.Index==i)Stop(s,w,false);
        }
        static void Stop(Squad s,Walker w,bool lift)
        {
            moving.Remove(s);
            if(!s)return;
            if(lift)requireLift[s]=Time.time;
            if(s.Deployment!=null&&w.Session==s.Deployment)SetExit(s.Deployment,s,w.Index,false);
            if(s.Server&&s.Boarding!=null&&w.Session==s.Boarding)SetEntry(s.Boarding,s,w.Index,false);
        }
        internal static void Step(Squad s,int i,ref VcsInput input,float dt)
        {
            if(!Supported)return;
            if(!TransportMode(s)||OnFoot(s,i)||s.CarrierId==0||VcsMedical.Assisting(s.Members[i]))
            { Release(s,i);return; }
            bool press=input.Reload;
            input.Reload=false;input.Fire=false;input.Aim=false;input.Sprint=false;
            bool walking=input.X*input.X+input.Y*input.Y>.025f;
            if(!moving.TryGetValue(s,out var w))
            {
                if(!walking)requireLift.Remove(s);
                if(!walking&&!press||!press&&requireLift.ContainsKey(s))return;
                if(!new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)||!unit||unit.disabled||
                    !(unit is GroundVehicle||unit is Aircraft)||FieldOperators.Detached(s.Members[i]))return;
                w=new Walker(s,i,unit);
                if(!w.Begin(s))return;
                moving.Add(s,w);
                press=false;
            }
            if(w.Id!=s.CarrierId||w.Index!=i||!w.Carrier||w.Carrier.disabled)
            {Stop(s,w,false);return;}
            if(!w.Walk(s,input,walking,press,dt))
            {Stop(s,w,true);return;}
            w.Pose(s);
        }
        // Client inputs contain direction and a sit/stand pulse only. The server
        // builds the actual route. Publish its carrier-local pose so turning,
        // floating-origin changes and late joins cannot shear the cabin.
        internal static bool Write(Squad s,int i,BinaryWriter writer)
        {
            if(!Occupied(s,i,out var w))return false;
            writer.Write((byte)w.State);writer.Write(w.Id);
            writer.Write(w.Local.x);writer.Write(w.Local.y);writer.Write(w.Local.z);
            return true;
        }
        internal static void Receive(Squad s,int i,byte[] b,float yaw)
        {
            if(!Supported||s.Server)return;
            if(b.Length!=86||b[69]<1||b[69]>4||OnFoot(s,i)||!TransportMode(s)||s.CarrierId==0||
                BitConverter.ToUInt32(b,70)!=s.CarrierId)
            {Release(s,i);return;}
            var local=new Vector3(BitConverter.ToSingle(b,74),BitConverter.ToSingle(b,78),BitConverter.ToSingle(b,82));
            if(!(local.sqrMagnitude<160f*160f))return;
            if(!moving.TryGetValue(s,out var w)||w.Index!=i||w.Id!=s.CarrierId||!w.Carrier)
            {
                Release(s,i);
                if(!new PersistentID{Id=s.CarrierId}.TryGetUnit(out var carrier)||!carrier||carrier.disabled)return;
                moving.Add(s,w=new Walker(s,i,carrier));
            }
            w.Previous=w.Received>0&&(w.Local-local).sqrMagnitude<6.25f?w.Display:local;
            w.Local=local;w.State=(Leg)b[69];w.Received=Time.unscaledTime;w.Yaw=yaw;
            if(s.Deployment!=null&&s.Mode==SquadMode.Deploying)
            {
                w.Session=s.Deployment;SetExit(s.Deployment,s,i,true);
            }
            w.Pose(s);
        }
        [HarmonyPostfix,HarmonyPatch(typeof(Squad),"FollowCarrier")]
        static void OnCarrier(Squad __instance)=>Refresh(__instance);
        [HarmonyPostfix,HarmonyPatch(typeof(Embark),"Render")]
        static void OnBoarding(Squad __0)=>Refresh(__0);
        [HarmonyPostfix,HarmonyPatch(typeof(Dismount),"Tick")]
        static void Leaving(Squad __0)=>Refresh(__0);
        static void Refresh(Squad s)
        {
            if(moving.Count==0||!s||!moving.TryGetValue(s,out var w)||!Occupied(s,w.Index,out _))return;
            w.Pose(s);
        }
    }
}
