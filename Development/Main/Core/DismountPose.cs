using System;
using System.IO;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class Dismount
    {
        // Separate observer-only supplement to protocol 76. The normal
        // deployment record still drives everyone in the cabin and its ramp.
        internal const byte ExitPoseKind=57;
        private sealed class ExitFrame
        {
            internal readonly GlobalPosition[] Feet=new GlobalPosition[Catalog.MaxMembers];
            internal readonly float[] Yaw=new float[Catalog.MaxMembers];
            internal float At;
        }
        private ExitFrame replica;
        private float nextExitPose;
        private int lastMask;

        private void SyncExit(Squad s)
        {
            if(!s.Server||!SquadNet.HasRemotePeers||Time.unscaledTime<nextExitPose)return;
            int mask=manual|grounded;
            if(mask==0&&lastMask==0)return;
            lastMask=mask;nextExitPose=Time.unscaledTime+.10f;
            byte[] data;
            using(var stream=new MemoryStream(21+s.Members.Length*14))
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(s.Vehicle.persistentID.Id);writer.Write(s.Vehicle.NetId);
                writer.Write(s.CarrierId);writer.Write(BatchId);writer.Write((byte)s.Members.Length);
                writer.Write((ushort)grounded);writer.Write((ushort)manual);
                for(int i=0;i<s.Members.Length;i++)
                {
                    if((mask&(1<<i))==0)continue;
                    var body=s.Members[i].Part.transform;
                    var foot=body.position.ToGlobalPosition();
                    writer.Write(foot.x);writer.Write(foot.y);writer.Write(foot.z);
                    writer.Write((ushort)Mathf.RoundToInt(body.eulerAngles.y*100f));
                }
                data=stream.ToArray();
            }
            SquadNet.ForConnected((peer,player)=>
            {
                if(SquadNet.VisibleTo(peer,s.Vehicle))SquadNet.SendAuthenticated(peer,ExitPoseKind,data);
            });
        }

        internal static void ReceiveExit(byte[] data)
        {
            if(data==null||data.Length<21||data.Length>21+14*Catalog.MaxMembers)return;
            uint id=BitConverter.ToUInt32(data,0),net=BitConverter.ToUInt32(data,4);
            int count=data[16],feet=BitConverter.ToUInt16(data,17),hands=BitConverter.ToUInt16(data,19);
            int mask=feet|hands;
            if(id==0||net==0||count<1||count>Catalog.MaxMembers||mask>>count!=0||(feet&hands)!=0||
               !new PersistentID{Id=id}.TryGetUnit(out var unit)||unit==null||unit.disabled||unit.NetId!=net||
               !unit.TryGetComponent<Squad>(out var s)||s.Server||!s.Initialized||s.Mode!=SquadMode.Deploying||
               s.Members==null||s.Members.Length!=count||s.CarrierId!=BitConverter.ToUInt32(data,8)||
               s.Deployment==null||s.Deployment.BatchId!=BitConverter.ToUInt32(data,12))return;
            int at=21;
            for(int i=0;i<count;i++)
            {
                if((mask&(1<<i))==0)continue;
                if(at+14>data.Length||BitConverter.ToUInt16(data,at+12)>36000)return;
                for(int axis=0;axis<12;axis+=4)
                    if(!(Mathf.Abs(BitConverter.ToSingle(data,at+axis))<10000000f))return;
                at+=14;
            }
            if(at!=data.Length)return;
            var d=s.Deployment;
            var pose=d.replica??(d.replica=new ExitFrame());
            at=21;
            for(int i=0;i<count;i++)
            {
                if((mask&(1<<i))==0)continue;
                pose.Feet[i]=new GlobalPosition(BitConverter.ToSingle(data,at),BitConverter.ToSingle(data,at+4),
                    BitConverter.ToSingle(data,at+8));
                pose.Yaw[i]=BitConverter.ToUInt16(data,at+12)*.01f;
                at+=14;
            }
            pose.At=Time.unscaledTime;
            d.grounded=feet;d.manual=hands;
        }

        private bool ShowReplica(Squad s,int i,bool animate)
        {
            if(replica==null||!Grounded(i)&&!Manual(i))return false;
            var member=s.Members[i];
            bool outside=Grounded(i);
            Visibility(member,outside||!GroundCarrier&&!KarTransport.Carries(s.CarrierId));
            member.Hitbox.enabled=outside;
            if(!outside)CombatSafety.ReleaseTrigger(member.Weapon);
            member.Weapon.enabled=outside;member.Turret.SetStowed(!outside);
            if(!outside&&manualUntil!=null&&Time.time<manualUntil[i])return true;
            var body=member.Part.transform;
            var next=replica.Feet[i].ToLocalPosition();
            float t=Mathf.Clamp01((Time.unscaledTime-replica.At)/.10f);
            var prior=body.position;
            body.SetPositionAndRotation(Vector3.Lerp(prior,next,t),
                Quaternion.Slerp(body.rotation,Quaternion.Euler(0,replica.Yaw[i],0),t));
            if(animate)
            {
                float speed=ParaFlight.Horizontal(body.position-prior).magnitude/Mathf.Max(.001f,Time.deltaTime);
                SoldierModel.Animate(member.Model,Time.time*6f+i*.65f,Mathf.Clamp01(speed),false,false);
            }
            return true;
        }
    }
}
