using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Object=UnityEngine.Object;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    // A placed charge is passive until its owner transmits. The case uses the
    // core mesh, but no live Missile, timer or rigidbody runs while it waits.
    // On command the server hands the contact to the native demolition fuse.
    internal static class VcsCharges
    {
        internal const byte Report=150;
        const float Reach=3.2f;
        const int PacketSize=45;
        sealed class Radio
        {
            internal uint Last;
            internal float Next;
        }
        sealed class Case
        {
            internal uint Id,UnitId,Net;
            internal MissileDefinition Payload;
            internal int Part=-1;
            internal Player Owner;
            internal INetworkPlayer Peer;
            internal FactionHQ Side;
            internal bool Mine;
            internal Unit Unit;
            internal UnitPart Mount;
            internal Transform Parent;
            internal GlobalPosition Ground;
            internal Vector3 Offset;
            internal Quaternion Rotation;
            internal GameObject Model;
            internal HashSet<INetworkPlayer> Observers;
            internal byte[] Add,Remove;
            internal bool Attached=>UnitId!=0;
            internal bool Valid=>!Attached||Unit&&!Unit.disabled&&Parent&&Unit.NetId==Net&&Unit.persistentID.Id==UnitId&&
                (Part<0||Mount&&Mount.parentUnit==Unit&&!Mount.IsDetached());
            internal Vector3 Point=>Attached?Parent.TransformPoint(Offset):Ground.ToLocalPosition();
            internal Quaternion Facing=>Attached?Parent.rotation*Rotation:Rotation;
            internal bool HeldBy(Player player,INetworkPlayer peer)=>Owner==player&&Peer==peer&&player&&player.HQ==Side;
        }

        static readonly List<Case> placed=new();
        static readonly RaycastHit[] hits=new RaycastHit[64];
        static ConditionalWeakTable<object,Radio> radios=new();
        static uint sequence;
        static float nextCheck;
        static readonly bool canTrigger=AccessTools.Field(typeof(DemolitionFuse),"expires")!=null;
        static readonly System.Reflection.MethodInfo setNormal=AccessTools.Method(typeof(DemolitionFuse),"SetSurfaceNormal");
        static bool Render=>!GameManager.IsHeadless&&SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
        internal static int Count{get;private set;}
        internal static int Total=>placed.Count;

        // Both views ignore only this squad's own collider. An intervening
        // person, invalid prop or water surface must never permit a plant behind it.
        internal static bool Contact(Squad s,Vector3 eye,Vector3 axis,out RaycastHit contact,out Unit unit,out UnitPart part)
        {
            contact=default;unit=null;part=null;
            int n=Physics.RaycastNonAlloc(eye,axis,hits,Reach,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
            // A crowded vehicle can fill the buffer with overlapping hitboxes.
            // NonAlloc need not return the nearest hit when the array is full.
            var contacts=hits;
            if(n==hits.Length)
            {
                contacts=Physics.RaycastAll(eye,axis,Reach,ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore);
                n=contacts.Length;
            }
            float best=float.MaxValue;
            for(int i=0;i<n;++i)
            {
                var hit=contacts[i];if(!hit.collider||hit.distance>=best)continue;
                var parent=WalkSurface.Owner(hit.collider);
                if(parent&&parent==s.Vehicle)continue;
                contact=hit;unit=parent;best=hit.distance;
            }
            if(!contact.collider||contact.normal.sqrMagnitude<.9f||
               (PhysicsLayers.WaterMask&(1<<contact.collider.gameObject.layer))!=0||
               contact.point.y<Datum.LocalSeaY-.06f)return false;
            part=contact.collider.GetComponentInParent<UnitPart>();
            // A detached panel can still point at its old vehicle. It no
            // longer supplies a contact on that vehicle's moving frame.
            if(part&&part.IsDetached())return false;
            if(!unit)return !contact.collider.attachedRigidbody||contact.collider.attachedRigidbody.isKinematic;
            return !unit.disabled&&unit.persistentID.Id!=0&&unit.NetId!=0&&
                (unit is Building||unit is Aircraft||unit is Ship||unit is GroundVehicle&&!unit.TryGetComponent<Squad>(out _));
        }

        internal static bool Preview(Squad s,bool timed,out uint unitId,out string label)
        {
            unitId=0;label="NO SURFACE";
            var cam=VcsView.Camera;
            if(!s||!cam||!Contact(s,cam.transform.position,cam.transform.forward,out _,out var unit,out _))return false;
            if(timed)
            {
                if(!(unit is Building)||unit.HQ.Value==s.Vehicle.HQ.Value)
                {label="ENEMY WALL";return false;}
                int i=VcsLink.Index;
                if(s.Members==null||(uint)i>=s.Members.Length||
                   s.Members[i]?.Secondary is not DemolitionWeapon demo||!BuildingDamage.CanDamage(demo,unit))
                {label="NO EFFECT";return false;}
            }
            if(unit)unitId=unit.persistentID.Id;
            label=unit is Building?"BUILDING":unit?"VEHICLE":"GROUND";
            return true;
        }

        internal static Result Apply(Player player,INetworkPlayer peer,Squad s,DemolitionWeapon demo,
            bool trigger,uint intended,Vector3 eye,Vector3 axis,Result result)
        {
            // VcsTools already checked the authenticated lease, member, kit and
            // assignment token. Never trust a client supplied owner or blast point.
            if(!s||!s.Server||!player||!demo||player.HQ!=s.Vehicle.HQ.Value||result.Id==0||!VcsEquipmentSync.Current(true))return result;
            var radio=radios.GetOrCreateValue(peer??(object)player);
            if(radio.Last!=0&&unchecked((int)(result.Id-radio.Last))<=0)
            {result.Text="Duplicate charge command";return result;}
            radio.Last=result.Id;
            var definition=demo.Projectile;
            if(!canTrigger||!definition||!definition.unitPrefab||!definition.unitPrefab.GetComponent<DemolitionFuse>()||!Spawner.i)
            {result.Text="Demolition fuse unavailable";return result;}
            if(trigger)return Detonate(player,peer,s,result);
            if(demo.Special&&!Crockett.Allowed){result.Text=Crockett.Locked;return result;}
            if(demo.ammo<=0){result.Text="No charges remaining";return result;}
            if(Time.time<radio.Next){result.Text="Preparing charge";return result;}
            if(!Contact(s,eye,axis,out var hit,out var unit,out var part)||(unit?unit.persistentID.Id:0)!=intended||
                peer!=null&&unit&&!SquadNet.VisibleTo(peer,unit))
            {result.Text="Aim at a clear surface within 3 m";return result;}
            var c=new Case{Payload=definition,Owner=player,Peer=peer,Side=player.HQ,Mine=peer==null,Unit=unit};
            if(++sequence==0)++sequence;
            c.Id=sequence;
            var facing=Quaternion.LookRotation(hit.normal,Mathf.Abs(hit.normal.y)>.9f?Vector3.forward:Vector3.up);
            var point=hit.point+hit.normal*.056f;
            if(unit)
            {
                c.UnitId=unit.persistentID.Id;c.Net=unit.NetId;c.Parent=unit.transform;
                if(part&&part.parentUnit==unit)
                {
                    c.Part=unit.GetAllParts().IndexOf(part);
                    if(c.Part>=0){c.Mount=part;c.Parent=part.transform;}
                }
                c.Offset=c.Parent.InverseTransformPoint(point);
                c.Rotation=Quaternion.Inverse(c.Parent.rotation)*facing;
            }
            else {c.Ground=point.ToGlobalPosition();c.Rotation=facing;}
            demo.ammo--;
            var station=F.Get<WeaponStation>(demo,"weaponStation");
            station?.AccountAmmo();station?.Updated();
            s.PushWeaponState=true;SquadNet.Dirty=true;
            radio.Next=Time.time+1.4f;
            placed.Add(c);if(c.Mine)Count++;
            Present(c);
            if(SquadNet.HasRemotePeers)SquadNet.ForConnected(Share);
            result.Accepted=1;
            result.Text=(demo.Special?"Green Light armed   /   ":"Remote armed   /   ")+Owned(player,peer)+" deployed";
            return result;
        }

        static int Owned(Player player,INetworkPlayer peer)
        {
            int n=0;
            foreach(var c in placed)if(c.HeldBy(player,peer))n++;
            return n;
        }
        static Result Detonate(Player player,INetworkPlayer peer,Squad s,Result result)
        {
            int fired=0,failed=0,locked=0;
            for(int i=placed.Count-1;i>=0;--i)
            {
                var c=placed[i];
                if(!c.HeldBy(player,peer))continue;
                if(!c.Valid){Remove(i);continue;}
                if(c.Payload==InfantryProjectiles.GreenPack&&!Crockett.Allowed){locked++;continue;}
                var position=c.Point;var facing=c.Facing;
                // This is the same NOInfantry munition as a timed wall charge.
                // Mirage spawns it and replicates the detonation and damage.
                var round=Spawner.i.SpawnMissile(c.Payload,position,facing,Vector3.zero,c.Unit,s.Vehicle);
                if(!round){++failed;continue;}
                Remove(i);
                VcsCredit.Charge(player,s.Vehicle.persistentID,round);
                var fuse=round.GetComponent<DemolitionFuse>();
                fuse.StartFuse();
                setNormal?.Invoke(fuse,new object[]{facing*Vector3.forward});
                F.Set(fuse,"expires",Time.time);
                ++fired;
            }
            result.Accepted=fired>0?1:0;
            result.Text=locked>0?fired+" triggered / SADM held / "+Crockett.Locked:failed>0?fired+" triggered   /   "+failed+" still armed":
                fired==0?"No remote charges deployed":fired==1?"Charge triggered":fired+" charges triggered";
            return result;
        }

        static void Present(Case c)
        {
            if(!Render||c.Model||!c.Valid)return;
            var prefab=InfantryProjectiles.Charge?.unitPrefab;
            var template=prefab?prefab.transform.Find("Charge case"):null;
            if(!template)return;
            // Keep the visual out of the parent unit hierarchy. A vehicle
            // renderer refresh must not pick up our mesh as its own body part.
            c.Model=Object.Instantiate(template.gameObject,Datum.origin,false);
            c.Model.name="VCS / deployed charge";
            c.Model.transform.SetPositionAndRotation(c.Point,c.Facing);
            c.Model.SetActive(true);
        }
        static void Remove(int index)
        {
            var c=placed[index];placed.RemoveAt(index);
            if(c.Model)Object.Destroy(c.Model);
            if(c.Mine)--Count;
            if(c.Observers==null)return;
            foreach(var peer in c.Observers)
                SquadNet.SendAuthenticated(peer,Report,c.Remove??=BitConverter.GetBytes(c.Id));
        }
        static byte[] Packet(Case c,bool mine)
        {
            using var stream=new MemoryStream(PacketSize);using var w=new BinaryWriter(stream);
            w.Write(c.Id);w.Write(mine);w.Write(c.UnitId);w.Write(c.Net);w.Write(c.Part);
            if(c.Attached){w.Write(c.Offset.x);w.Write(c.Offset.y);w.Write(c.Offset.z);}
            else {w.Write(c.Ground.x);w.Write(c.Ground.y);w.Write(c.Ground.z);}
            w.Write(c.Rotation.x);w.Write(c.Rotation.y);w.Write(c.Rotation.z);w.Write(c.Rotation.w);
            return stream.ToArray();
        }
        internal static void Forget(INetworkPlayer peer)
        {
            radios.Remove(peer);
            for(int i=placed.Count-1;i>=0;--i)
            {
                var c=placed[i];c.Observers?.Remove(peer);
                if(c.Peer==peer)Remove(i);
            }
        }
        static void Share(INetworkPlayer peer,Player player)=>Share(peer,player,false);
        internal static void Refresh(INetworkPlayer peer,Player player)=>Share(peer,player,true);
        static void Share(INetworkPlayer peer,Player player,bool refresh)
        {
            if(!VcsEquipmentSync.Compatible(peer))return;
            foreach(var c in placed)
            {
                if(!c.Valid||!c.Owner||c.Owner.HQ!=c.Side)continue;
                bool mine=c.HeldBy(player,peer);
                // Never reveal an unobserved moving unit to another peer.
                // Its owner retains a radio count even if the unit leaves view.
                if(!mine&&c.Attached&&!SquadNet.VisibleTo(peer,c.Unit))
                {
                    if(c.Observers?.Remove(peer)==true)
                        SquadNet.SendAuthenticated(peer,Report,c.Remove??=BitConverter.GetBytes(c.Id));
                    continue;
                }
                c.Observers??=new HashSet<INetworkPlayer>();
                if(c.Observers.Add(peer)||refresh)
                    SquadNet.SendAuthenticated(peer,Report,mine?Packet(c,true):(c.Add??=Packet(c,false)));
            }
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||data.Length!=4&&data.Length!=PacketSize||!VcsEquipmentSync.Current(false))return;
            uint id=BitConverter.ToUInt32(data,0);if(id==0)return;
            for(int i=placed.Count-1;i>=0;--i)if(placed[i].Id==id)
            {
                if(data.Length==4)Remove(i);
                return;
            }
            if(data.Length==4)return;
            using var reader=new BinaryReader(new MemoryStream(data));
            var c=new Case{Id=reader.ReadUInt32(),Mine=reader.ReadBoolean(),
                UnitId=reader.ReadUInt32(),Net=reader.ReadUInt32(),Part=reader.ReadInt32()};
            var offset=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            c.Rotation=new Quaternion(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            if(!(offset.sqrMagnitude<1e14f&&Mathf.Abs(Quaternion.Dot(c.Rotation,c.Rotation)-1)<.01f)||
               (c.UnitId==0)!=(c.Net==0)||c.Part< -1)return;
            if(c.Attached)c.Offset=offset;
            else c.Ground=new GlobalPosition(offset.x,offset.y,offset.z);
            placed.Add(c);if(c.Mine)Count++;
            Resolve(c);
        }
        static void Resolve(Case c)
        {
            if(c.Attached&&!c.Valid)
            {
                if(c.Model){Object.Destroy(c.Model);c.Model=null;}
                c.Parent=null;c.Mount=null;c.Unit=null;
                if(!new PersistentID{Id=c.UnitId}.TryGetUnit(out var unit)||!unit||unit.disabled||unit.NetId!=c.Net)return;
                if(c.Part<0)c.Parent=unit.transform;
                else
                {
                    var parts=unit.GetAllParts();
                    if(c.Part>=parts.Count||!parts[c.Part]||parts[c.Part].parentUnit!=unit||parts[c.Part].IsDetached())return;
                    c.Mount=parts[c.Part];c.Parent=c.Mount.transform;
                }
                c.Unit=unit;
            }
            Present(c);
        }
        static bool Gone(INetworkPlayer peer)=>!SquadNet.peers.Contains(peer);
        internal static void Tick()
        {
            if(placed.Count==0)return;
            bool server=NetworkManagerNuclearOption.i.Server.Active;
            bool check=Time.unscaledTime>=nextCheck;
            if(check)nextCheck=Time.unscaledTime+.55f;
            for(int i=placed.Count-1;i>=0;--i)
            {
                var c=placed[i];
                bool valid=c.Valid;
                if(server)
                {
                    if(!valid||!c.Owner||c.Owner.HQ!=c.Side||check&&c.Peer!=null&&
                       (Gone(c.Peer)||SquadNet.ResolvePlayer(c.Peer)!=c.Owner))
                    {Remove(i);continue;}
                    if(check)c.Observers?.RemoveWhere(Gone);
                }
                else if(!valid)
                {
                    // Hide an orphaned model immediately. Retain the owner's
                    // count until the host removes it or the unit streams back.
                    if(check||c.Model)Resolve(c);
                    continue;
                }
                if(check&&!c.Model&&Render)Present(c);
                if(c.Attached&&c.Model)c.Model.transform.SetPositionAndRotation(c.Point,c.Facing);
            }
            if(check&&server&&SquadNet.HasRemotePeers)SquadNet.ForConnected(Share);
        }
        internal static void Clear()
        {
            foreach(var c in placed)if(c.Model)Object.Destroy(c.Model);
            placed.Clear();Count=0;nextCheck=0;radios=new ConditionalWeakTable<object,Radio>();
        }
    }
}
