using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Position-based rope dynamics: constrained material points, gravity,
    // inertia, ground/swept collision and non-neighbour self contact. No tail
    // endpoint is pinned to the ground or lerped into a decorative catenary.
    internal static class PhysicalRopes
    {
        internal static float Length{get{return Plugin.PhysicalRopeLength==null?25f:Mathf.Clamp(Plugin.PhysicalRopeLength.Value,10f,40f);}}
        internal static float Link{get{return Length/(Count-1);}}
        internal const float Radius=.032f;
        internal const int Count=101,PacketBytes=27+Count*12;
        private static readonly Dictionary<Aircraft,PhysicalRopePair> rigs=new Dictionary<Aircraft,PhysicalRopePair>();
        private static readonly Dictionary<uint,PhysicalRopePair> sessions=new Dictionary<uint,PhysicalRopePair>();
        private static readonly Dictionary<uint,float> retired=new Dictionary<uint,float>();
        private static uint sequence;
        internal static PhysicalRopePair Current(Aircraft a){PhysicalRopePair p;return a!=null&&rigs.TryGetValue(a,out p)&&p!=null&&p.Attached?p:null;}
        internal static bool UsesRamp(Aircraft a){var p=Current(a);return p!=null&&p.Portals.Contains(0);}
        internal static bool UsesSide(Aircraft a,int side){var p=Current(a);return p!=null&&p.Portals.Contains(side);}
        internal static bool Deployed(Aircraft a){PhysicalRopePair p;return a!=null&&rigs.TryGetValue(a,out p)&&p!=null&&p.Attached;}
        internal static PhysicalRopePair Ensure(Aircraft a)
        {
            if(a==null||a.disabled||!a.IsServer||!Transport.Supported(a.definition))return null;
            PhysicalRopePair pair;if(rigs.TryGetValue(a,out pair)&&pair!=null&&pair.Attached)return pair;
            pair=new GameObject("Ibis physical insertion ropes").AddComponent<PhysicalRopePair>();pair.Bind(a,++sequence);rigs[a]=pair;sessions[pair.Id]=pair;return pair;
        }
        internal static bool Ready(Aircraft a){var pair=Ensure(a);return pair!=null&&pair.Ready;}
        internal static bool Occupied(Aircraft a)
        {return a!=null&&Squad.Live.Any(s=>s!=null&&s.CarrierId==a.persistentID.Id&&s.Flight!=null&&s.Flight.RopeMode&&(s.Flight.Waiting>0||s.Flight.Roping>0));}
        internal static string Release(Aircraft a)
        {
            if(Occupied(a))return "Cannot release ropes while passengers are approaching or descending.";
            PhysicalRopePair pair;if(!rigs.TryGetValue(a,out pair)||pair==null)return "No attached physical insertion ropes.";
            pair.Detach();return "Ropes released from the aircraft. They will fall and settle on the ground.";
        }
        internal static void Detached(PhysicalRopePair p){PhysicalRopePair active;if(p.Carrier!=null&&rigs.TryGetValue(p.Carrier,out active)&&active==p)rigs.Remove(p.Carrier);}
        internal static void Removed(PhysicalRopePair p){Detached(p);sessions.Remove(p.Id);if(p.Authority)retired[p.Id]=Time.unscaledTime+4;}
        internal static void Reset(){var all=sessions.Values.ToArray();rigs.Clear();sessions.Clear();retired.Clear();foreach(var p in all)if(p!=null)UnityEngine.Object.Destroy(p.gameObject);}
        internal static bool Grip(Aircraft a,int side,float distance,out Vector3 point,out Vector3 tangent)
        {PhysicalRopePair p;point=tangent=Vector3.zero;return a!=null&&rigs.TryGetValue(a,out p)&&p!=null&&p.Attached&&p.Sample(side,distance,out point,out tangent);}
        internal static bool MemberGrip(Squad s,int index,out Vector3 grip,out Vector3 tangent)
        {
            grip=tangent=Vector3.zero;if(s==null||s.Flight==null||index<0||index>=s.Flight.Members.Length)return false;
            var m=s.Flight.Members[index];if(m.Phase!=FlightPhase.Roping)return false;Unit unit;
            return new PersistentID{Id=s.CarrierId}.TryGetUnit(out unit)&&Grip(unit as Aircraft,m.ExitLane,m.Age*Plugin.FastRopeDescentSpeed.Value,out grip,out tangent);
        }
        private static short Quantize(float value){return (short)Mathf.Clamp(Mathf.RoundToInt(value*100f),short.MinValue,short.MaxValue);}
        internal static byte[] Encode(PhysicalRopePair p)
        {
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream))
            {
                w.Write(p.Id);w.Write(p.CarrierId);w.Write((byte)(p.Attached?1:2));w.Write((byte)Count);w.Write((byte)p.Portals.Aggregate(0,(mask,id)=>mask|DoorRouting.Bit(id)));w.Write(p.CableLength);w.Write(p.Origin.x);w.Write(p.Origin.y);w.Write(p.Origin.z);
                p.Rebase();var origin=p.Origin.ToLocalPosition();for(int side=0;side<p.Cables.Length;side++)for(int i=0;i<Count;i++){var v=p.Cables[side].Points[i]-origin;w.Write(Quantize(v.x));w.Write(Quantize(v.y));w.Write(Quantize(v.z));}
                return stream.ToArray();
            }
        }
        internal static IEnumerable<InfantryPacket> Packets(bool full=false)
        {
            foreach(var p in sessions.Values)if(p!=null&&p.Authority&&(full||Time.unscaledTime>=p.NextPacket)){p.NextPacket=Time.unscaledTime+(p.Sleeping?3f:.2f);yield return new InfantryPacket{Kind=7,Data=Encode(p)};}
            foreach(var entry in retired.ToArray())
            {if(Time.unscaledTime>entry.Value){retired.Remove(entry.Key);continue;}var data=new byte[9];Array.Copy(BitConverter.GetBytes(entry.Key),data,4);yield return new InfantryPacket{Kind=7,Data=data};}
        }
        internal static void Receive(byte[] data)
        {
            if(data==null||(data.Length!=9&&data.Length!=27+Count*6&&data.Length!=PacketBytes&&data.Length!=27+Count*18))return;
            using(var stream=new MemoryStream(data))using(var r=new BinaryReader(stream))
            {
                uint id=r.ReadUInt32(),carrierId=r.ReadUInt32();byte state=r.ReadByte();PhysicalRopePair pair;
                if(state==0){if(sessions.TryGetValue(id,out pair)&&pair!=null&&!pair.Authority)UnityEngine.Object.Destroy(pair.gameObject);return;}
                if(state>2||r.ReadByte()!=Count)return;int mask=r.ReadByte();var portals=DoorRouting.All.Where(p=>(mask&DoorRouting.Bit(p))!=0).ToArray();if(mask<1||mask>7||data.Length!=27+portals.Length*Count*6)return;
                float cableLength=r.ReadSingle();if(float.IsNaN(cableLength)||cableLength<10f||cableLength>40f)return;
                var origin=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());if(float.IsNaN(origin.x)||float.IsNaN(origin.y)||float.IsNaN(origin.z)||Mathf.Abs(origin.x)>10000000||Mathf.Abs(origin.y)>10000000||Mathf.Abs(origin.z)>10000000)return;
                if(!sessions.TryGetValue(id,out pair)||pair==null)
                {Unit unit;if(!new PersistentID{Id=carrierId}.TryGetUnit(out unit))return;var a=unit as Aircraft;if(a==null||a.IsServer)return;pair=new GameObject("Remote physical Ibis ropes").AddComponent<PhysicalRopePair>();pair.Bind(a,id,portals);sessions[id]=pair;if(state==1)rigs[a]=pair;}
                if(pair.Authority)return;
                pair.CableLength=cableLength;pair.Origin=origin;if(state==2&&pair.Attached)pair.Detach();
                for(int side=0;side<pair.Cables.Length;side++)for(int i=0;i<Count;i++)pair.Remote[side][i]=(origin.ToLocalPosition()+new Vector3(r.ReadInt16()/100f,r.ReadInt16()/100f,r.ReadInt16()/100f)).ToGlobalPosition();pair.HasRemote=true;
            }
        }
    }
    internal sealed class PhysicalRopePair:MonoBehaviour
    {
        internal Aircraft Carrier;
        internal uint Id,CarrierId;
        internal bool Attached=true,Authority,Sleeping;
        internal float NextPacket,CableLength;
        private float CableLink{get{return CableLength/(PhysicalRopes.Count-1);}}
        internal GlobalPosition Origin;
        private bool wasOccupied;private float emptyAt=-1,detachedAt;
        internal int[] Portals;internal Cable[] Cables;
        internal GlobalPosition[][] Remote;
        internal bool HasRemote;
        private Vector3 lastOriginLocal;
        private float releasedAt=-1;
        private static Material material;
        internal bool Ready
        {
            get
            {
                if(!Attached||releasedAt<0||Time.time-releasedAt<2f)return false;
                for(int side=0;side<Cables.Length;side++)
                {float low=float.MaxValue;foreach(var p in Cables[side].Points)low=Mathf.Min(low,p.y);if(low>Cables[side].Ground.ToLocalPosition().y+.2f)return false;}
                return true;
            }
        }
        internal sealed class Cable
        {
            internal readonly Vector3[] Points=new Vector3[PhysicalRopes.Count],Previous=new Vector3[PhysicalRopes.Count];
            internal readonly Vector3[] GroundPoint=new Vector3[PhysicalRopes.Count],Normal=new Vector3[PhysicalRopes.Count],ProbeAt=new Vector3[PhysicalRopes.Count];
            internal readonly float[] NextProbe=new float[PhysicalRopes.Count];
            internal readonly bool[] Supported=new bool[PhysicalRopes.Count];
            internal readonly RaycastHit[] Hits=new RaycastHit[32];
            internal LineRenderer Line;
            internal GameObject Support;
            internal Vector3 Anchor,HeadVelocity;
            internal GlobalPosition Ground;
        }
        internal void Bind(Aircraft carrier,uint id,int[] requested=null)
        {
            Portals=requested??DoorRouting.Options(carrier,DoorOperation.Rope);Cables=Portals.Select(p=>new Cable()).ToArray();Remote=Portals.Select(p=>new GlobalPosition[PhysicalRopes.Count]).ToArray();
            CableLength=PhysicalRopes.Length;Carrier=carrier;Id=id;CarrierId=carrier.persistentID.Id;Authority=carrier.IsServer;Origin=carrier.transform.position.ToGlobalPosition();
            for(int side=0;side<Cables.Length;side++)
            {
                FastRope.Lane lane;string error;if(!FastRope.TryLane(carrier,Portals[side],out lane,out error))throw new InvalidOperationException(error);
                var c=Cables[side];c.Anchor=carrier.transform.InverseTransformPoint(lane.Top)+Vector3.up*1.55f;c.Ground=lane.Foot.ToGlobalPosition();
                var top=carrier.transform.TransformPoint(c.Anchor);
                // A packed helix contains the full 25m material from the start;
                // releasing it lets gravity unfold it, rather than growing a
                // short visual line until it happens to touch the floor.
                for(int i=0;i<PhysicalRopes.Count;i++)
                {float angle=i*Mathf.PI/3;c.Points[i]=top+carrier.transform.right*(.25f*(Mathf.Cos(angle)-1))*(side==0?-1:1)+carrier.transform.forward*(.25f*Mathf.Sin(angle))-Vector3.up*(i*.0134f);c.Previous[i]=c.Points[i];}
                var go=new GameObject("Physical Ibis rope "+side);go.transform.SetParent(transform,false);var line=go.AddComponent<LineRenderer>();c.Line=line;
                line.useWorldSpace=true;line.positionCount=PhysicalRopes.Count;line.startWidth=line.endWidth=PhysicalRopes.Radius*2;line.numCapVertices=4;line.numCornerVertices=3;line.textureMode=LineTextureMode.Tile;
                if(material==null)
                {
                    material=new Material(Shader.Find("Sprites/Default")??Shader.Find("Unlit/Texture"));var texture=new Texture2D(16,32,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Repeat};var pixels=new Color[512];
                    for(int y=0;y<32;y++)for(int x=0;x<16;x++)pixels[y*16+x]=Color.Lerp(new Color(.025f,.027f,.028f),new Color(.11f,.115f,.12f),.5f+.5f*Mathf.Cos((x/16f+y/8f)*Mathf.PI*2));texture.SetPixels(pixels);texture.Apply();material.mainTexture=texture;
                }
                line.sharedMaterial=material;line.enabled=false;
                Vector3 portal;if(DoorRouting.Frame(carrier,Portals[side],out portal))
                {
                    var mount=portal+carrier.transform.up*1.55f;var direction=top-mount;
                    var arm=GameObject.CreatePrimitive(PrimitiveType.Cylinder);arm.name="Infantry rope door-frame fairlead";arm.transform.SetParent(carrier.transform,false);arm.transform.position=(mount+top)*.5f;arm.transform.rotation=Quaternion.FromToRotation(Vector3.up,direction.normalized);arm.transform.localScale=new Vector3(.065f,direction.magnitude*.5f,.065f);
                    arm.GetComponent<Collider>().enabled=false;Destroy(arm.GetComponent<Collider>());var skin=new Material(ModelAssets.Material){color=new Color(.28f,.30f,.31f)};arm.GetComponent<Renderer>().sharedMaterial=skin;c.Support=arm;
                }
            }
            lastOriginLocal=Origin.ToLocalPosition();
        }
        internal bool Sample(int side,float distance,out Vector3 point,out Vector3 tangent)
        {
            Rebase();
            int index=Array.IndexOf(Portals,side);if(index<0){point=tangent=Vector3.zero;return false;}var c=Cables[index];float at=Mathf.Clamp(distance/CableLink,0,PhysicalRopes.Count-1.001f);int i=(int)at;
            point=Vector3.Lerp(c.Points[i],c.Points[i+1],at-i);tangent=(c.Points[i+1]-c.Points[i]).normalized;return releasedAt>=0||HasRemote;
        }
        internal void Rebase()
        {
            var current=Origin.ToLocalPosition();
            var shift=current-lastOriginLocal;
            lastOriginLocal=current;
            if(shift.sqrMagnitude<=.0001f)return;
            foreach(var cable in Cables)
                for(int i=0;i<PhysicalRopes.Count;i++)
                {
                    cable.Points[i]+=shift;
                    cable.Previous[i]+=shift;
                    cable.GroundPoint[i]+=shift;
                    cable.ProbeAt[i]+=shift;
                }
        }

        private void FixedUpdate()
        {
            Rebase();
            if(!Authority)
            {
                if(HasRemote)for(int s=0;s<Cables.Length;s++)for(int i=0;i<PhysicalRopes.Count;i++)Cables[s].Points[i]=Vector3.Lerp(Cables[s].Points[i],Remote[s][i].ToLocalPosition(),.35f);
                if(Attached&&Carrier!=null)FastRope.DoorsReady(Carrier);return;
            }
            if(Attached&&(Carrier==null||Carrier.disabled))Detach();
            if(Attached)
            {
                bool occupied=PhysicalRopes.Occupied(Carrier);wasOccupied|=occupied;
                if(wasOccupied&&!occupied){if(emptyAt<0)emptyAt=Time.time;if(Time.time-emptyAt>.7f)Detach();}else emptyAt=-1;
            }
            if(!Attached&&Time.time-detachedAt>60f){Destroy(gameObject);return;}
            if(Sleeping)return;
            if(Attached&&!FastRope.DoorsReady(Carrier))
            {for(int s=0;s<Cables.Length;s++){var c=Cables[s];var move=Carrier.transform.TransformPoint(c.Anchor)-c.Points[0];for(int i=0;i<PhysicalRopes.Count;i++){c.Points[i]+=move;c.Previous[i]+=move;}}return;}
            if(releasedAt<0)releasedAt=Time.time;
            float dt=Mathf.Min(.04f,Time.fixedDeltaTime)/2f;
            for(int s=0;s<Cables.Length;s++)
            {
                var c=Cables[s];Vector3 anchor=Attached?Carrier.transform.TransformPoint(c.Anchor):c.Points[0];if(Attached)c.HeadVelocity=Vector3.ClampMagnitude((anchor-c.Points[0])/Mathf.Max(.001f,Time.fixedDeltaTime),30f);
                for(int sub=0;sub<2;sub++)
                {
                    if(Attached)c.Points[0]=c.Previous[0]=anchor;
                    for(int i=Attached?1:0;i<PhysicalRopes.Count;i++){Vector3 p=c.Points[i],velocity=Vector3.ClampMagnitude(p-c.Previous[i],25f*dt)*.995f;c.Previous[i]=p;c.Points[i]=p+velocity+Physics.gravity*(dt*dt);}
                    for(int iteration=0;iteration<20;iteration++)
                    {
                        // Alternating sweep reduces the one-way bias of a chain solve.
                        for(int step=1;step<PhysicalRopes.Count;step++)
                        {
                            int i=iteration%2==0?step:PhysicalRopes.Count-step;var delta=c.Points[i]-c.Points[i-1];float length=delta.magnitude;if(length<.00001f)continue;
                            var correction=delta*((length-CableLink)/length);if(i==1&&Attached)c.Points[i]-=correction;else{c.Points[i]-=correction*.5f;c.Points[i-1]+=correction*.5f;}
                        }
                        if(iteration%5==4){Contacts(c,dt);if(iteration==19)SelfContact(c);}
                    }
                    if(Attached)c.Points[0]=anchor;
                }
            }
            if(!Attached&&Time.time-detachedAt>3f)
            {
                bool settled=true;foreach(var c in Cables)for(int i=0;i<PhysicalRopes.Count;i++)if(!c.Supported[i]||Vector3.Distance(c.Points[i],c.Previous[i])>.002f||Vector3.Dot(c.Points[i]-c.GroundPoint[i],c.Normal[i])>.10f)settled=false;
                if(settled)Sleeping=true;
            }
        }
        internal void Detach()
        {
            if(!Attached)return;Attached=false;detachedAt=Time.time;NextPacket=0;PhysicalRopes.Detached(this);
            foreach(var c in Cables)c.Previous[0]=c.Points[0]-c.HeadVelocity*(Mathf.Min(.04f,Time.fixedDeltaTime)*.5f);
            foreach(var c in Cables)if(c.Support!=null){var skin=c.Support.GetComponent<Renderer>().sharedMaterial;Destroy(c.Support);Destroy(skin);c.Support=null;}
            Plugin.Log.LogInfo("Ibis fast ropes released from door frames after passenger clearance; free cable physics remain active.");
        }
        private void Contacts(Cable c,float dt)
        {
            for(int i=Attached?1:0;i<PhysicalRopes.Count;i++)
            {
                var p=c.Points[i];var horizontal=p-c.ProbeAt[i];horizontal.y=0;
                if(Time.time>=c.NextProbe[i]||horizontal.sqrMagnitude>.09f)
                {
                    c.ProbeAt[i]=p;c.NextProbe[i]=Time.time+.18f+(i%7)*.005f;c.Supported[i]=false;
                    int count=Physics.RaycastNonAlloc(p+Vector3.up*.6f,Vector3.down,c.Hits,35f,WalkSurface.Mask,QueryTriggerInteraction.Ignore);float closest=float.MaxValue;
                    for(int k=0;k<count;k++){var hit=c.Hits[k];if(hit.collider==null||WalkSurface.Ignore(hit.collider,null,Attached?Carrier:null)||hit.distance>=closest)continue;closest=hit.distance;c.GroundPoint[i]=hit.point;c.Normal[i]=hit.normal;c.Supported[i]=true;}
                }
                if(c.Supported[i])
                {
                    float separation=Vector3.Dot(p-c.GroundPoint[i],c.Normal[i]);
                    if(separation<PhysicalRopes.Radius){p+=c.Normal[i]*(PhysicalRopes.Radius-separation);var velocity=Vector3.ProjectOnPlane(p-c.Previous[i],c.Normal[i])*.86f;c.Previous[i]=p-velocity;}
                }
                var travel=p-c.Previous[i];float distance=travel.magnitude;
                if(distance>.04f)
                {
                    int count=Physics.SphereCastNonAlloc(c.Previous[i],PhysicalRopes.Radius,travel/distance,c.Hits,distance,WalkSurface.Mask,QueryTriggerInteraction.Ignore);float closest=float.MaxValue;RaycastHit contact=default(RaycastHit);
                    for(int k=0;k<count;k++){var h=c.Hits[k];if(h.collider==null||h.distance<=.0001f||WalkSurface.Ignore(h.collider,null,Attached?Carrier:null)||h.distance>=closest)continue;closest=h.distance;contact=h;}
                    if(closest<float.MaxValue){p=contact.point+contact.normal*PhysicalRopes.Radius;c.Previous[i]=p;}
                }
                c.Points[i]=p;
            }
        }
        private void SelfContact(Cable c)
        {
            float diameter=PhysicalRopes.Radius*2,limit=diameter*diameter;
            for(int i=Attached?1:0;i<PhysicalRopes.Count;i++)for(int j=i+3;j<PhysicalRopes.Count;j++)
            {var delta=c.Points[i]-c.Points[j];float square=delta.sqrMagnitude;if(square>=limit||square<.000001f)continue;float distance=Mathf.Sqrt(square);var correction=delta*((diameter-distance)/distance*.5f);c.Points[i]+=correction;c.Points[j]-=correction;}
        }
        private void LateUpdate()
        {
            Rebase();
            for(int side=0;side<Cables.Length;side++){var c=Cables[side];c.Line.enabled=releasedAt>=0||HasRemote;if(c.Line.enabled)c.Line.SetPositions(c.Points);}
        }
        private void OnDestroy(){PhysicalRopes.Removed(this);foreach(var c in Cables){if(c.Line!=null)Destroy(c.Line.gameObject);if(c.Support!=null){var skin=c.Support.GetComponent<Renderer>().sharedMaterial;Destroy(c.Support);Destroy(skin);}}}
    }
}
