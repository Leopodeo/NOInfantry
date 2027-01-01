using System;
using HarmonyLib;
using Mirage;
using NuclearOption.Networking;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;
namespace NOInfantry.Squads
{
    // Use NOInfantry's authenticated peer set, rate limits, delivery and request IDs.
    // The stock receipt is a value type. The two optional cabin IDs are scoped to
    // synchronous dispatch, and never written onto the core's objects.
    [HarmonyPatch]
    internal static class VcsReceipt
    {
        struct Context
        {
            internal INetworkPlayer Peer;
            internal uint Request,Unit,Net;
        }
        [ThreadStatic] static Context context;
        internal static ref uint Passenger(Result r)=>ref context.Unit;
        internal static ref uint PassengerNet(Result r)=>ref context.Net;

        [HarmonyPrefix,HarmonyPatch(typeof(NetworkManagerNuclearOption),"OnServerDisconnect")]
        static void Forget(INetworkPlayer __0)
        {
            VcsEquipmentSync.Forget(__0);
            VcsLink.Forget(__0);
        }

        [HarmonyPrefix,HarmonyPatch(typeof(SquadNet),"Tick")]
        static void Session()
        {
            if(!NetworkManagerNuclearOption.IsLoaded)return;
            var net=NetworkManagerNuclearOption.i;
            if(net.Server.Active?net.Server.MessageHandler!=SquadNet.serverHandler:
                net.Client.Active&&net.Client.MessageHandler!=SquadNet.clientHandler)VcsLink.Clear();
        }
        [HarmonyPrefix,HarmonyPatch(typeof(SquadNet),"ServerMessage")]
        static bool Server(INetworkPlayer __0,InfantryPacket __1,out Context __state)
        {
            __state=context;
            context=new Context{Peer=__0};
            if(__1.Kind==VcsFpv.Control)
            {
                if(__0!=null&&SquadNet.peers.Contains(__0))VcsFpv.Handle(__0,__1.Data);
                return false;
            }
            if(__1.Kind==VcsEquipmentSync.Request)
            {
                if(__0!=null&&__1.Data!=null&&SquadNet.peers.Contains(__0))
                    VcsEquipmentSync.Refresh(__0,__1.Data);
                return false;
            }
            if(!VcsLink.IsRequest(__1.Kind))return true;
            if(__0!=null&&SquadNet.peers.Contains(__0)&&__1.Data!=null)VcsLink.ServerMessage(__0,__1);
            return false;
        }
        [HarmonyFinalizer,HarmonyPatch(typeof(SquadNet),"ServerMessage")]
        static void EndRequest(Context __state)=>context=__state;

        [HarmonyPrefix,HarmonyPatch(typeof(SquadNet),"ClientMessage")]
        static bool Client(InfantryPacket __1)
        {
            if(NetworkManagerNuclearOption.i.Server.Active)return true;
            if(VcsLink.ClientMessage(__1))return false;
            if(__1.Kind==VcsEquipmentSync.Request){VcsEquipmentSync.Confirm(__1.Data);return false;}
            if(__1.Kind==VcsMotorcycle.ParkReport){VcsMotorcycle.ReceivePark(__1.Data);return false;}
            if(__1.Kind==VcsMedicalEvac.Report){VcsMedicalEvac.Receive(__1.Data);return false;}
            if(__1.Kind==VcsTransport.Report){VcsTransport.Receive(__1.Data);return false;}
            if(__1.Kind==VcsShellTracks.Report){VcsShellTracks.Receive(__1.Data);return false;}
            if(__1.Kind==VcsSupply.Report){VcsSupply.Receive(__1.Data);return false;}
            if(__1.Kind==VcsCharges.Report){VcsCharges.Receive(__1.Data);return false;}
            if(__1.Kind==VcsGrenades.Report){VcsGrenades.Receive(__1.Data);return false;}
            if(__1.Kind==VcsFpv.Report){VcsFpv.Receive(__1.Data);return false;}
            if(__1.Kind==VcsScout.Report){VcsScout.Receive(__1.Data);return false;}
            if(__1.Kind==VcsDeployment.PlatoonReport){VcsDeployment.SectionUpdate(__1.Data);return false;}
            if(__1.Kind==VcsFollow.Report){VcsFollow.Receive(__1.Data);return false;}
            if(VcsTactical.Receive(__1.Kind,__1.Data))return false;
            if(VcsDeployment.Receive(__1.Kind,__1.Data))return false;
            if(VcsFeedback.Receive(__1.Kind,__1.Data))return false;
            if(__1.Kind!=VcsJourney.Report)return true;
            VcsJourney.Receive(__1.Data);return false;
        }

        [HarmonyPrefix,HarmonyPatch(typeof(MapOrderReceipt),"Apply")]
        static bool Order(Player __0,byte[] __1,ref Result __result)
        {
            context.Request=context.Unit=context.Net=0;
            if(__1==null||__1.Length<5||__0?.HQ==null||!MissionManager.IsRunning)return true;
            byte action=__1[4];
            var r=new Result{Id=BitConverter.ToUInt32(__1,0),Text="Order unavailable."};
            if(r.Id==0)return true;
            if(action==VcsJourney.Destination||VcsJourney.IsExit(action))
                __result=VcsJourney.Apply(__0,context.Peer,__1,r);
            else if(action==GlideOrders.Action)__result=GlideOrders.Apply(__0,context.Peer,__1,r);
            else if(action==VcsTransport.Action)__result=VcsTransport.Apply(__0,context.Peer,__1,r);
            else if(action==VcsMotorcycle.Action)__result=VcsMotorcycle.Apply(__0,context.Peer,__1,r);
            else if(action==VcsScout.Action)__result=VcsScout.Apply(__0,context.Peer,__1,r);
            else if(action==VcsFollow.Action)__result=VcsFollow.Apply(__0,context.Peer,__1,r);
            else if(action==VcsTactical.Action)__result=VcsTactical.Apply(__0,context.Peer,__1,r);
            else if(action==VcsDeployment.PlatoonAction)__result=VcsDeployment.ApplyPlatoon(__0,context.Peer,__1,r);
            else if(action==VcsDeployment.GroupOrder)__result=VcsDeployment.ApplyGroup(__0,context.Peer,__1,r);
            else if(action==VcsDeployment.Action)__result=VcsDeployment.Apply(__0,context.Peer,__1,r);
            else if(action==VcsTools.Action)__result=VcsTools.Apply(__0,context.Peer,__1,r);
            else if(action==VcsManifest.Activation)
            {
                context.Request=r.Id;
                __result=VcsManifest.Apply(__0,context.Peer,__1,r);
            }
            else if(action==VcsOrders.AirEntry||action==VcsOrders.AirExit)
                __result=VcsOrders.AirRequest(__0,__1,r);
            else return true;
            return false;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(MapOrderReceipt),"Snapshot")]
        static void Append(Result __0,ref byte[] __result)
        {
            if(context.Unit==0||context.Request!=__0.Id)return;
            int n=__result.Length;
            Array.Resize(ref __result,n+8);
            BitConverter.GetBytes(context.Unit).CopyTo(__result,n);
            BitConverter.GetBytes(context.Net).CopyTo(__result,n+4);
        }
        [HarmonyPostfix,HarmonyPatch(typeof(MapOrderReceipt),"Decode")]
        static void ReadIds(byte[] __0,ref Result __1,ref bool __result)
        {
            context.Request=context.Unit=context.Net=0;
            if(__result||__0==null||__0.Length<15||__0.Length>1024||__1.Id==0||
                __1.Accepted!=1||__1.Requested!=1||__1.Text!="Team ready.")return;
            int n=__0.Length-8;
            var original=MapOrderReceipt.Snapshot(__1);
            if(original.Length!=n)return;
            for(int i=0;i<n;++i)if(__0[i]!=original[i])return;
            context.Request=__1.Id;
            context.Unit=BitConverter.ToUInt32(__0,n);
            context.Net=BitConverter.ToUInt32(__0,n+4);
            __result=context.Unit!=0&&context.Net!=0;
        }
        [HarmonyPrefix,HarmonyPatch(typeof(MapOrderReceipt),"Deliver")]
        static void Deliver(Result __0)
        {
            if(context.Request!=__0.Id)context.Unit=context.Net=0;
            try{if(!VcsTransport.Receipt(__0)&&!VcsDeployment.Receipt(__0)&&!VcsTools.Receipt(__0))VcsOrders.Receipt(__0);}
            finally{context.Request=context.Unit=context.Net=0;}
        }
    }
}
