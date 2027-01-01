using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        internal sealed class ReturnEntry
        {
            internal uint Id,Net;
            internal bool Inbound;
            internal string Name,Site,Price,Distance;
            internal float Until;
        }
        internal static readonly List<ReturnEntry> purchases=new();
        static float nextExpiry,returnUntil;
        static string returnNote;
        internal static int ReturnCount=>purchases.Count;
        internal static int ReturningCount
        {
            get{int n=0;foreach(var e in purchases)if(e.Inbound)n++;return n;}
        }
        internal static string ReturnNotice=>Time.unscaledTime<returnUntil?returnNote:null;
        static void ReturnReceipt(string text)
        {
            returnNote=text;returnUntil=Time.unscaledTime+4f;
        }
        internal static void OpenReturns()
        {
            if(purchases.Count==0){Feedback("No purchased transports");return;}
            returnNote=null;
            VcsCommand.ShowPurchases();
        }
        internal static ReturnEntry PaidEntry(uint id)
        {
            foreach(var e in purchases)if(e.Id==id)return e;
            return null;
        }
        static bool PurchasedRide(Card c)=>c!=null&&!c.Crew&&c.Kind==Task.Pickup&&
            PaidEntry(c.Id) is ReturnEntry e&&e.Net==c.Net&&!e.Inbound;
        internal static void SendHome(uint id)
        {
            var e=PaidEntry(id);
            if(e==null||e.Inbound||Time.unscaledTime>=e.Until)
            {ReturnReceipt("Transport is no longer available");return;}
            if(pending!=0||Time.unscaledTime<actionAt)
            {ReturnReceipt("Waiting for the previous request");return;}
            ReturnReceipt("Contacting crew");
            Order(Op.SendHome,id);
        }
        static void ReportBill(Bill b,bool close=false)
        {
            if(!Reachable(b.Buyer)||b.Buyer.HQ!=b.Side)return;
            b.NextReport=Time.unscaledTime+(b.Requested?1.5f:9f);
            using var stream=new MemoryStream(96);
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.PurchaseStatus);w.Write(b.Id);w.Write(b.Net);w.Write(close);
            if(!close)
            {
                w.Write(b.Requested);w.Write(b.Sale.Definition.unitName??"Transport");
                string field=b.Sale.BaseName;
                if(b.Requested&&b.Field&&b.Field!=b.Sale.Origin.Airbase&&MissionManager.CurrentMission?.airbases!=null)
                    foreach(var site in MissionManager.CurrentMission.airbases)
                        if(site!=null&&site.Airbase==b.Field){field=site.DisplayName??site.UniqueName??field;break;}
                w.Write(field);
                w.Write(b.Sale.Price);
                w.Write(b.Requested?VcsFerry.Range(b.Unit,b.Home):0f);
            }
            SendTo(b.Buyer,stream.ToArray());
        }
        static void ReadReturn(BinaryReader r)
        {
            uint id=r.ReadUInt32(),net=r.ReadUInt32();bool close=r.ReadBoolean();
            if(id==0||net==0)return;
            var e=PaidEntry(id);
            if(e!=null&&net!=e.Net)return;
            if(close)
            {
                if(e!=null&&r.BaseStream.Position==r.BaseStream.Length)purchases.Remove(e);
                return;
            }
            bool inbound=r.ReadBoolean();
            string name=r.ReadString(),site=r.ReadString();
            float price=r.ReadSingle(),distance=r.ReadSingle();
            if(r.BaseStream.Position!=r.BaseStream.Length||!(price>0f&&price<1e6f&&distance>=0&&distance<1e7f))return;
            if(e==null)
            {
                e=new ReturnEntry{Id=id,Net=net};
                purchases.Add(e);
                if(Menu&&page==Page.Cancel&&card?.Id==id){page=Page.Ride;actionAt=Time.unscaledTime+.32f;}
            }
            e.Inbound=inbound;e.Name=Short(name,20);e.Site=Short(site,28);
            e.Price=CostLabel(price);e.Until=Time.unscaledTime+28f;
            e.Distance=distance>=1000?($"{distance/1000f:0.0} km"):$"{distance:0} m";
        }
        static void ExpireReturns()
        {
            if(purchases.Count==0||Time.unscaledTime<nextExpiry)return;
            nextExpiry=Time.unscaledTime+1f;
            for(int i=purchases.Count-1;i>=0;i--)
                if(Time.unscaledTime>=purchases[i].Until)purchases.RemoveAt(i);
        }
    }

    internal static partial class VcsCommand
    {
        static uint returnChoice;
        internal static void ShowPurchases()
        {
            returnChoice=0;
            if(!Open)Show(Sheet.Returns);else Change(Sheet.Returns);
            if(Open){expanded=true;leftFocus=false;ignoreHover=true;}
        }
        static void PurchasesPage()
        {
            Group("Transport fleet",VcsTransport.ReturnCount.ToString(),"Only your own purchases can be returned.");
            var choice=VcsTransport.PaidEntry(returnChoice);
            advice=VcsTransport.ReturnNotice??"Return an empty vehicle. The full refund is paid on safe arrival.";
            if(choice!=null&&!choice.Inbound)
            {
                var id=choice.Id;
                Key("Owned",choice.Name+"  #"+id,"Purchased at "+choice.Site);
                Add("Confirm return",choice.Price,"Cancel pickup and send the empty vehicle home. Loss in transit voids the refund.",
                    ()=>{VcsTransport.SendHome(id);returnChoice=0;},keep:true);
                Add("Keep in service","","Return to the list.",()=>returnChoice=0,keep:true);
                return;
            }
            returnChoice=0;
            foreach(var e in VcsTransport.purchases)
            {
                uint id=e.Id;
                if(e.Inbound)Key(e.Distance,e.Name+"  /  RTB","Refund on safe arrival   "+e.Price);
                else Add(e.Name+"  #"+id,e.Price,"Return for refund. Purchased at "+e.Site,()=>returnChoice=id,keep:true);
            }
            if(VcsTransport.ReturnCount==0)Key("","No active purchases");
            Add("Back to orders","","Show the command menu.",()=>Change(Sheet.Actions),keep:true);
        }
    }
}
