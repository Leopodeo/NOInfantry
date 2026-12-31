using System.IO;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    [HarmonyPatch]
    internal static class GlideOrders
    {
        internal const byte Action=161;
        static int mapFrame=-1;
        internal static bool Flying(Squad s,int i)
        {
            if(!s||s.Mode!=SquadMode.Paradropping||!s.Vehicle||s.Vehicle.disabled)return false;
            var f=s.Flight;
            if(f?.Members==null||f.RopeMode||f.VerticalSpawnDescent||f.Gathering||(f.JumpMode!=1&&f.JumpMode!=2)||
                (uint)i>=f.Members.Length)return false;
            var m=f.Members[i];
            return m!=null&&!m.Landed&&(m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute);
        }
        internal static bool Active=>Flying(VcsLink.Local,VcsLink.Index);
        internal static void Look()
        {
            var c=VcsView.Camera;
            if(!c||!Physics.Raycast(c.transform.position,c.transform.forward,out var hit,30000,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
            {Vcs.Notify("Look at clear ground and mark the LZ again");return;}
            Send(hit.point.ToGlobalPosition());
        }
        internal static void Send(GlobalPosition at)
        {
            var s=VcsLink.Local;
            if(!Active||VcsLink.Pending)return;
            if(!ParachutePlan.LandingZone(at,out var ground)){Vcs.Notify("Choose clear, walkable land");return;}
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(MapOrderReceipt.NextId());w.Write(Action);w.Write(VcsLink.Assignment(s));
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);w.Write((byte)VcsLink.Index);
            w.Write(ground.x);w.Write(ground.y);w.Write(ground.z);
            VcsOrders.Send(stream.ToArray(),"Redirect squad LZ");
        }
        [HarmonyPrefix,HarmonyPriority(Priority.First+150),HarmonyPatch(typeof(DynamicMap),"MapControls")]
        static bool MapClick(DynamicMap __instance)
        {
            if(mapFrame==Time.frameCount)return false;
            if(!DynamicMap.mapMaximized||!Active||VcsCommand.Busy||Vcs.Roster||VcsView.InMenu||
                NativeInfantryPage.HasActiveTool||NativeInfantryPage.TextEntryFocused||VcsTransport.Menu||
                VcsDeployment.Open||SupplyGlidePicker.Active||!(Input.GetMouseButtonDown(1)||VcsPad.PointDown)||
                NativeInfantryPage.BlocksScreenPoint(Input.mousePosition))return true;
            var selected=NativeInfantryPage.Selection(__instance);
            if(selected.Length>1||selected.Length==1&&selected[0]!=VcsLink.Local||VcsVehicle.Selected())return true;
            if(!__instance.TryGetCursorCoordinates(out var at))return true;
            mapFrame=Time.frameCount;Send(at);return false;
        }
        internal static Result Apply(Player p,INetworkPlayer peer,byte[] data,Result r)
        {
            r.Requested=1;r.Text="Jump no longer available";
            if(data.Length!=30||!p||!p.HQ||peer!=null&&(!SquadNet.peers.Contains(peer)||SquadNet.ResolvePlayer(peer)!=p))return r;
            using var reader=new BinaryReader(new MemoryStream(data,5,data.Length-5,false));
            uint token=reader.ReadUInt32(),id=reader.ReadUInt32(),net=reader.ReadUInt32();
            int index=reader.ReadByte();
            if(!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.NetId!=net||unit.NetworkHQ!=p.HQ||
                !unit.TryGetComponent<Squad>(out var s)||!s.Server||!Flying(s,index)||!VcsLink.Controls(p,s)||
                VcsLink.Assignment(s)!=token||!VcsLink.Active(s,index)||!SquadOwnership.CanCommand(s,p))return r;
            var mark=new GlobalPosition(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            r.Text="Choose clear land within 30 km";
            if(!(ParaFlight.Horizontal(mark-s.Vehicle.GlobalPosition()).sqrMagnitude<=900000000f)||
                !ParachutePlan.LandingZone(mark,out var zone))return r;
            var flight=s.Flight;
            flight.LZ=zone;flight.HasLZ=true;
            // Keep each jumper's velocity and current heading. Discard only the old
            // approach geometry so the native solver turns and re-surveys each slot.
            foreach(var m in flight.Members)
            {
                if(m==null||m.Landed||m.Phase==FlightPhase.Dead)continue;
                m.HasGlideAim=m.GlideFinal=m.ApproachGateChosen=m.HasApproachGate=false;
                m.NextGlideProbe=0;m.AvoidHeading=Vector3.zero;
            }
            SquadNet.Dirty=true;
            r.Accepted=1;r.Text="Squad LZ updated";return r;
        }
    }
}
