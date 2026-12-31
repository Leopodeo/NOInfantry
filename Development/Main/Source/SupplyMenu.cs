using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        static int supplyPage,supplyItem;
        static string supplyAircraft;
        static void SupplyStep(int step)
        {
            supplyPage=step;highlight=scroll=0;goal=0;hovering=inspecting=-1;
            leftFocus=false;ignoreHover=true;
        }
        static void OpenSupplies()
        {
            if(VcsTransport.SupplyRequest(team))SupplyStep(1);
        }
        static bool SupplyMenu()
        {
            if(supplyPage==0)return false;
            var rows=VcsTransport.SupplyRows;
            advice=supplyPage==1?"Select a delivery aircraft. Cargo choices depend on the aircraft and its base.":
                supplyAircraft+"   /   "+VcsTransport.CostLabel(VcsTransport.SupplyFunds)+" available";
            if(supplyPage==3&&supplyItem<rows.Count)
            {
                var item=rows[supplyItem];
                Key("Cargo",item.Name,"Dispatch to your current position. The cost includes the aircraft.");
                Key("Base",item.Base,"Departure airbase");
                if(item.Price<=VcsTransport.SupplyFunds)
                    Add("Buy and dispatch",VcsTransport.CostLabel(item.Price),"Confirm this purchase. The drop point is fixed when you order.",
                        ()=>{if(VcsTransport.SupplyRequest(team,supplyItem,true))SupplyStep(0);},keep:true);
                else Key(VcsTransport.CostLabel(item.Price),"Insufficient funds","Reduce the cost by choosing another aircraft or load.");
                Add("Back to cargo","","Review the other loads.",()=>SupplyStep(2),keep:true);
                return true;
            }
            if(rows.Count==0)
            {
                Key("",VcsTransport.SupplyStatus,"Only aircraft with a compatible payload and an available hangar are listed.");
                Add("Refresh","","Look for available aircraft.",OpenSupplies,keep:true);
            }
            for(int i=0;i<rows.Count;i++)
            {
                int index=i;
                var row=rows[index];
                if(supplyPage==1)
                    Add(row.Name,"›","Select cargo for "+row.Name+" at "+row.Base+".",()=>{
                        if(VcsTransport.SupplyRequest(team,index)){supplyAircraft=row.Name;SupplyStep(2);}
                    },keep:true);
                else Add(row.Name,VcsTransport.CostLabel(row.Price),"Review flight and cargo cost before ordering.",()=>{
                        supplyItem=index;SupplyStep(3);
                    },keep:true);
            }
            if(supplyPage==2)Add("Change aircraft","","Return to aircraft selection.",OpenSupplies,keep:true);
            Add("Back to support","","Exit without buying.",()=>SupplyStep(0),keep:true);
            return true;
        }
    }

    internal static partial class VcsTransport
    {
        internal readonly struct SupplyLine
        {
            internal readonly string Name,Base;
            internal readonly float Price;
            internal SupplyLine(BinaryReader r){Name=r.ReadString();Base=r.ReadString();Price=r.ReadSingle();}
        }
        internal static readonly List<SupplyLine> SupplyRows=new();
        internal static string SupplyStatus;
        internal static float SupplyFunds;
        static uint supplyQuery,supplyQuote;
        static float supplyWait;
        internal static bool SupplyRequest(Squad s,int row=-1,bool buy=false)
        {
            if(!s||s!=VcsLink.Local||!s.Vehicle)return false;
            if(pending!=0){Feedback("Waiting for dispatch confirmation");return false;}
            if(row>=0&&(row>=SupplyRows.Count||supplyQuote==0)){Feedback("Refresh the supplies list");return false;}
            var op=row<0?Op.SupplyList:buy?Op.SupplyBuy:Op.SupplyLoad;
            uint id=MapOrderReceipt.NextId();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(id);w.Write(Action);w.Write((byte)op);
            w.Write(VcsLink.Assignment(s));w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            if(row>=0){w.Write(supplyQuote);w.Write((byte)row);}
            supplyQuery=buy?0:id;supplyQuote=0;SupplyRows.Clear();
            SupplyStatus="Contacting airbase…";supplyWait=Time.unscaledTime+9;
            StartRequest(id,op,stream.ToArray());
            return true;
        }
        static void SupplyFailure(string text){supplyQuery=0;SupplyStatus=text;}
        static void ReadSupply(BinaryReader r)
        {
            if(supplyQuery==0||r.ReadUInt32()!=supplyQuery)return;
            var funds=r.ReadSingle();
            int count=r.ReadByte();
            var lines=new List<SupplyLine>(count);
            for(int i=0;i<count;i++)lines.Add(new SupplyLine(r));
            SupplyRows.Clear();SupplyRows.AddRange(lines);SupplyFunds=funds;
            supplyQuote=supplyQuery;supplyQuery=0;SupplyStatus="No compatible flights at this time";
        }
    }
}
