using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class FieldLoadout
    {
        internal const byte ConsumedKind=43;
        [Serializable]private sealed class Row{public string Aircraft;public int InternalMask;}
        [Serializable]private sealed class Profile{public List<Row> Rows=new List<Row>();}
        private static ConfigEntry<string> settings;
        private static Profile profile;
        private static uint revision;
        private sealed class Selection
        {
            // A saved local selection may predate optional content registration.
            private int[] counts;
            internal int[] Counts
            {
                get
                {
                    int n=FieldVariants.CargoRows;
                    if(counts==null||counts.Length!=n)Array.Resize(ref counts,n);
                    return counts;
                }
                set=>counts=value;
            }
            internal int InternalMask;
            internal uint Revision;
            internal bool Consumed;
        }
        private static readonly Dictionary<string,Selection> local=new Dictionary<string,Selection>();
        private static readonly Dictionary<Player,Dictionary<string,Selection>> server=new Dictionary<Player,Dictionary<string,Selection>>();
        private static Profile Saved
        {
            get
            {
                if(profile!=null)return profile;
                settings=Plugin.Instance.Config.Bind("Emplacements","SpawnSelections","{\"Rows\":[]}","Carry modes for the Emplacements cargo page. Quantities apply to the next departure only.");
                try{profile=JsonUtility.FromJson<Profile>(settings.Value);}catch(ArgumentException){profile=null;}
                if(profile==null)profile=new Profile();
                if(profile.Rows==null)profile.Rows=new List<Row>();
                return profile;
            }
        }

        internal static int[] Counts(Aircraft aircraft) =>
            aircraft!=null&&local.TryGetValue(aircraft.definition.jsonKey,out var value)?(int[])value.Counts.Clone():new int[FieldVariants.CargoRows];

        internal static int Count(Aircraft aircraft,int kind=0)=>aircraft!=null&&kind>=0&&kind<FieldVariants.CargoRows&&
            local.TryGetValue(aircraft.definition.jsonKey,out var value)?value.Counts[kind]:0;
        internal static void Set(Aircraft aircraft,int count,int kind=0)
        {
            if(aircraft==null||kind<0||kind>=FieldVariants.CargoRows)return;
            var key=aircraft.definition.jsonKey;
            if(!local.TryGetValue(key,out var selection))local[key]=selection=new Selection();
            selection.Counts[kind]=Mathf.Clamp(count,0,4-selection.Counts.Where((n,i)=>i!=kind).Sum());
            selection.Revision=++revision;
            Sync(aircraft);
        }

        internal static int InternalMask(Aircraft aircraft) =>
            aircraft==null?0:(Saved.Rows.FirstOrDefault(row=>row!=null&&row.Aircraft==aircraft.definition.jsonKey)?.InternalMask??0)&((1<<FieldVariants.CargoRows)-1);

        internal static void SetInternal(Aircraft aircraft,int kind,bool carry)
        {
            if(aircraft==null||kind<0||kind>=FieldVariants.CargoRows)return;
            var key=aircraft.definition.jsonKey;
            var row=Saved.Rows.FirstOrDefault(value=>value!=null&&value.Aircraft==key);
            if(row==null){row=new Row{Aircraft=key};Saved.Rows.Add(row);}
            row.InternalMask=carry?row.InternalMask | 1<<kind:row.InternalMask & ~(1<<kind);
            if(local.TryGetValue(key,out var selection))selection.Revision=++revision;
            settings.Value=JsonUtility.ToJson(Saved);
            Sync(aircraft);
        }

        internal static void Sync(Aircraft aircraft)
        {
            if(aircraft==null||!NetworkManagerNuclearOption.IsLoaded)return;
            var key=aircraft.definition.jsonKey;
            local.TryGetValue(key,out var selection);
            byte[] data;
            using(var stream=new MemoryStream())
            using(var writer=new BinaryWriter(stream))
            {
                writer.Write(key);
                writer.Write(selection?.Revision??0u);
                foreach(int count in selection?.Counts??new int[FieldVariants.CargoRows])writer.Write((byte)count);
                writer.Write((byte)InternalMask(aircraft));
                data=stream.ToArray();
            }
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active)
            {
                if(GameManager.GetLocalPlayer<Player>(out var player))Apply(player,data);
            }
            else if(net.Client.Active)net.Client.Send(new InfantryPacket{Kind=34,Data=data},Channel.Reliable);
        }

        internal static void Apply(Player player,byte[] data)
        {
            if(player?.HQ==null||data==null||data.Length<10||data.Length>160)return;
            try
            {
                using(var stream=new MemoryStream(data))
                using(var reader=new BinaryReader(stream))
                {
                    string key=reader.ReadString();
                    uint version=reader.ReadUInt32();
                    // Accept the original four-row packet with a zeroed extra slot.
                    // Never let an unregistered kind or a truncated mask through.
                    int rowsOnWire=(int)(stream.Length-stream.Position)-1;
                    if(rowsOnWire!=4&&rowsOnWire!=FieldVariants.CargoRows)return;
                    var counts=new int[FieldVariants.CargoRows];
                    for(int i=0;i<rowsOnWire;i++)counts[i]=reader.ReadByte();
                    int mode=reader.ReadByte();
                    if(mode>=(1<<rowsOnWire)||stream.Position!=stream.Length||key.Length>128||counts.Sum()>4||
                        !Encyclopedia.i.aircraft.Any(d=>d.jsonKey==key&&Transport.Supported(d)))return;
                    if(!server.TryGetValue(player,out var rows))server[player]=rows=new Dictionary<string,Selection>();
                    if(counts.Sum()==0)
                    {
                        if(rows.TryGetValue(key,out var current)&&!current.Consumed)rows.Remove(key);
                        return;
                    }
                    if(rows.TryGetValue(key,out var prior)&&prior.Consumed&&prior.Revision==version)return;
                    rows[key]=new Selection{Counts=counts,InternalMask=mode,Revision=version};
                }
            }
            catch(IOException){}
            catch(FormatException){}
        }

        internal static int[] RequestedAll(Player player,AircraftDefinition definition)
        {
            var selected=RequestedSelection(player,definition);
            return selected==null?new int[FieldVariants.CargoRows]:(int[])selected.Counts.Clone();
        }

        private static Selection RequestedSelection(Player player,AircraftDefinition definition) =>
            player!=null&&definition!=null&&server.TryGetValue(player,out var rows)&&rows.TryGetValue(definition.jsonKey,out var selected)&&!selected.Consumed?selected:null;

        internal static int Requested(Player player,AircraftDefinition definition,int kind=0)=>
            kind>=0&&kind<FieldVariants.CargoRows?RequestedAll(player,definition)[kind]:0;

        private static Selection Consume(Player player,AircraftDefinition definition)
        {
            var selection=RequestedSelection(player,definition);
            if(selection==null)return null;
            var key=definition.jsonKey;
            server[player][key]=new Selection{Consumed=true,Revision=selection.Revision};
            if(GameManager.GetLocalPlayer<Player>(out var own)&&own==player)
                ResetLocal(key,selection.Revision);
            else if(player.Owner!=null)
            {
                using(var stream=new MemoryStream())
                using(var writer=new BinaryWriter(stream))
                {
                    writer.Write(key);
                    writer.Write(selection.Revision);
                    player.Owner.Send(new InfantryPacket{Kind=ConsumedKind,Data=stream.ToArray()},Channel.Reliable);
                }
            }
            return selection;
        }

        private static void ResetLocal(string key,uint version)
        {
            if(local.TryGetValue(key,out var choice)&&choice.Revision==version)local.Remove(key);
        }

        internal static void ConfirmConsumed(byte[] data)
        {
            if(data==null||data.Length<5||data.Length>160)return;
            try
            {
                using(var stream=new MemoryStream(data))
                using(var reader=new BinaryReader(stream))
                {
                    string key=reader.ReadString();
                    uint version=reader.ReadUInt32();
                    if(stream.Position==stream.Length)ResetLocal(key,version);
                }
            }
            catch(IOException){}
            catch(FormatException){}
        }

        internal static int Place(Aircraft aircraft,FactionHQ hq,Vector3 pad,int count)=>Place(aircraft,hq,pad,new[]{count,0,0,0});
        internal static int Place(Aircraft aircraft,FactionHQ hq,Vector3 pad,int[] counts,Player sortieOwner=null)
        {
            if(aircraft==null||hq==null||!aircraft.IsServer||FieldEmplacements.Definition==null)return 0;
            if(counts==null||(counts.Length!=4&&counts.Length!=FieldVariants.CargoRows)||counts.Any(n=>n<0||n>4)||counts.Sum()>4)return 0;
            var kinds=Enumerable.Range(0,counts.Length).SelectMany(row=>Enumerable.Repeat(FieldVariants.CargoKind(row),counts[row])).ToArray();var reserved=new List<Vector3>();int placed=0;
            for(int n=0;n<kinds.Length;n++)
            {
                int kind=kinds[n];
                Vector3 site=Vector3.zero;bool found=false;
                foreach(float radius in new[]{22f,30f,40f,52f})
                {
                    for(int k=0;k<16;k++)
                    {
                        float angle=(k+n*4)*Mathf.PI/8;var p=pad+new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle))*radius;GlobalPosition ground;
                        if(!SquadCommandUI.TryMapGround(p.ToGlobalPosition(),out ground))continue;p=ground.ToLocalPosition()-Vector3.up*Plugin.GroundHeight.Value;
                        if((p-aircraft.transform.position).sqrMagnitude<18f*18f||reserved.Any(previous=>(previous-p).sqrMagnitude<25))continue;
                        bool clear=true;foreach(var c in Physics.OverlapSphere(p+Vector3.up*.8f,2f,Physics.AllLayers,QueryTriggerInteraction.Ignore)){var owner=WalkSurface.Owner(c);if(owner!=null&&!(owner is Missile)){clear=false;break;}}
                        if(!clear)continue;
                        foreach(var delta in new[]{Vector3.left*1.4f,Vector3.right*1.4f,Vector3.forward*1.4f,Vector3.back*1.4f}){GlobalPosition edge;if(!SquadCommandUI.TryMapGround((p+delta).ToGlobalPosition(),out edge)||Mathf.Abs(edge.ToLocalPosition().y-Plugin.GroundHeight.Value-p.y)>.65f){clear=false;break;}}
                        if(clear){site=p;found=true;break;}
                    }
                    if(found)break;
                }
                if(!found){TransportUI.Notice("No clear emplacement site beside the departure pad.");break;}
                var gun=FieldEmplacements.Spawn(kind,hq,site,aircraft.transform.rotation,sortieOwner??aircraft.Player);if(gun==null)break;reserved.Add(site);Physics.SyncTransforms();placed++;
            }
            if(placed>0)TransportUI.Notice(placed+" uncrewed emplacement(s) placed beside the pad. Use the sling hook to transport.");return placed;
        }
        [HarmonyPatch(typeof(Spawner),"SpawnAircraft")]
        private static class SpawnWithAircraft
        {
            private static void Postfix(Aircraft __result,Player __0,Hangar __8)
            {
                if(__result==null||__0==null||__8==null||!__result.IsServer)return;
                if(__result.disabled)return;
                var selection=Consume(__0,__result.definition as AircraftDefinition);if(selection==null)return;
                var task=__result.gameObject.AddComponent<FieldDeparturePlacement>();task.Aircraft=__result;task.HQ=__0.HQ;task.Owner=__0;task.Counts=(int[])selection.Counts.Clone();task.InternalMask=selection.InternalMask;
                var unit=F.Get<Unit>(__8,"attachedUnit");task.Pad=unit==null?__8.transform.position.ToGlobalPosition():unit.transform.position.ToGlobalPosition();
            }
        }
    }
    internal sealed class FieldDeparturePlacement:MonoBehaviour
    {
        internal Aircraft Aircraft;internal FactionHQ HQ;internal Player Owner;internal int[] Counts;internal int InternalMask;internal GlobalPosition Pad;private float after;
        private void Start(){after=Time.time+.5f;}
        private void Update()
        {
            if(Time.time<after)return;
            var aircraft=Aircraft;
            if(aircraft==null||aircraft.disabled){Destroy(this);return;}
            if(FieldCargoFit.Plan(aircraft,CargoBayOccupancy.NativeLoadout(aircraft,aircraft.loadout),
                Transport.SeatsUsed(aircraft),Counts,InternalMask,out var plan,out var reserve,out var reason))
            {
                if(plan.Length>0)
                {
                    if(Transport.Fresh(aircraft).Any(c=>Motorbikes.Is(c.definition.unitPrefab.GetComponent<Squad>()?.Spec)))
                        TransportUI.NoticeFor(aircraft,"Motorbikes require a clear ramp. Internal guns were not loaded.");
                    else FieldCabin.Embark(aircraft,HQ,plan,reserve,Owner);
                }
            }
            else TransportUI.NoticeFor(aircraft,"Internal guns were not loaded. "+reason);
            for(int kind=0;kind<Counts.Length;kind++)if((InternalMask&(1<<kind))!=0)Counts[kind]=0;
            if(Counts.Sum()>0)FieldLoadout.Place(aircraft,HQ,Pad.ToLocalPosition(),Counts,Owner);
            Destroy(this);
        }
    }
}
