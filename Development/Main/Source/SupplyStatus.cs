using System;
using System.IO;
using UnityEngine;
using NuclearOption.Networking;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        static uint cargoTicket;
        static float cargoSample;
        static GlobalPosition cargoAircraft;
        internal static GlobalPosition Destination;
        internal static string CargoTitle,CargoState,CargoDetail,CargoProgress,CargoManifest;
        internal static bool CargoActive=>cargoTicket!=0&&Time.unscaledTime-cargoSample<12;
        internal static uint MissionCargo=>CargoActive?cargoTicket:0;
        internal static bool CargoRecallAvailable;
        static bool CargoOnMap=>DynamicMap.mapMaximized&&CargoActive;
        static void ClearCargoState()
        {
            cargoTicket=0;CargoRecallAvailable=false;CargoTitle=CargoState=CargoDetail=CargoProgress=CargoManifest=null;
            MissionStrip.Remove("cargo");
        }
        static void DrawCargoMarkers()
        {
            Vector2? flight=null;
            if(Project(cargoAircraft,out var aircraft))
            {
                flight=aircraft;
                Marker(aircraft,"CARGO",Sea,null);
            }
            if(Project(Destination,out var zone))Marker(zone,"DROP ZONE",Gold,flight);
        }
        static Result CancelCargo(Player p,uint ticket,Result r)
        {
            Aircraft cancel=null;
            foreach(var pair in supplyJobs)
                if(pair.Value.Customer==p&&pair.Value.ID==ticket)
                {cancel=pair.Key;break;}
            if(!cancel||!supplyJobs.TryGetValue(cancel,out var flight)||flight.Return||
                flight.Side!=p.HQ||flight.Loaded!=0&&flight.Remaining==0)
                return Reject(r,"Cargo already released or unavailable");
            CloseCargo(cancel,flight,"Aircraft recalled");
            return OK(r,"Cargo flight recalled");
        }
        internal static void RequestRecall()
        {
            if(!CargoActive||pending!=0)return;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            uint id=MapOrderReceipt.NextId();
            w.Write(id);w.Write(Action);w.Write((byte)Op.SupplyBuy);w.Write(cargoTicket);
            StartRequest(id,Op.SupplyBuy,stream.ToArray());
        }
        static void SendCargoState(Aircraft a,SupplyFlight job,string state,bool final)
        {
            if(!final&&job.LastState==state&&Time.unscaledTime<job.ReportAt)return;
            job.LastState=state;job.ReportAt=Time.unscaledTime+1;
            var at=a?a.GlobalPosition():job.Point;
            float speed=a&&a.rb?ParaFlight.Horizontal(a.rb.linearVelocity).magnitude:0f;
            float distance=ParaFlight.Horizontal(job.Point-at).magnitude;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Supplies);w.Write(0u);w.Write(job.ID);w.Write(final);
            w.Write(SupplyText(job.Fit.Type.unitName));w.Write(state);
            w.Write(at.x);w.Write(at.y);w.Write(at.z);
            w.Write(job.Point.x);w.Write(job.Point.y);w.Write(job.Point.z);
            w.Write(speed);w.Write(distance);
            w.Write(job.Loaded-job.Remaining);w.Write(job.Loaded);
            w.Write(job.Delivered);w.Write(job.Lost);w.Write(job.Fit.Summary??string.Empty);
            SendTo(job.Customer,stream.ToArray());
        }
        static void ReadCargoState(BinaryReader r)
        {
            uint id=r.ReadUInt32();bool final=r.ReadBoolean();
            string type=r.ReadString(),state=r.ReadString();
            var pos=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            var target=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            float speed=r.ReadSingle(),distance=r.ReadSingle();
            int released=r.ReadInt32(),loaded=r.ReadInt32(),delivered=r.ReadInt32(),lost=r.ReadInt32();
            if(id==0||!Finite(speed)||!Finite(distance)||!Finite(pos.x)||!Finite(pos.z)||!Finite(target.x)||!Finite(target.z))return;
            if(final)
            {
                if(cargoTicket==id)ClearCargoState();
                Feedback(type+"   /   "+state);return;
            }
            cargoTicket=id;cargoSample=Time.unscaledTime;Destination=target;cargoAircraft=pos;
            CargoManifest=r.BaseStream.Position<r.BaseStream.Length?r.ReadString():null;
            CargoTitle=type;CargoState=state;CargoRecallAvailable=loaded<=0||released<loaded;
            CargoProgress=loaded<=0?"Preparing":released+" / "+loaded;
            string detail=Range(distance)+"   "+Mathf.RoundToInt(speed*3.6f)+" km/h";
            if(loaded>0&&released>=loaded)detail=CargoProgress+" released   "+delivered+" delivered"+(lost>0?"   "+lost+" lost":"");
            else if(released>0)detail+="   "+CargoProgress+" released";
            else if(speed>4&&distance>100)
            {
                int eta=Mathf.CeilToInt(distance/speed);
                detail+="   ETA "+(eta/60)+":"+(eta%60).ToString("00");
            }
            CargoDetail=detail;MissionStrip.Report("cargo","Cargo · "+type,state,detail,summary:CargoManifest);
        }
    }
}
