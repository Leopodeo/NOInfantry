using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using Item=NOInfantry.Squads.VcsDeployment.Item;

public sealed partial class VcsPeerTest
{
    bool presetMode,drafts,fitReload,noCharge,badFormation,customReport,linked,held,freed;
    string formationLabel="";
    uint firstId,secondId;
    static T Field<T>(object instance,string name)=>(T)AccessTools.Field(instance.GetType(),name).GetValue(instance);
    static object Call(string method,params object[] args)=>AccessTools.Method(typeof(VcsDeployment),method).Invoke(null,args);
    static void Check(bool value,string label){if(!value)throw new Exception(label);}
    static void PresetFolder(bool stores)
    {
        string path=Path.GetFullPath((string)Call("SlotPath",stores,4));
        if(path.IndexOf(@"\.agentic\runs\",StringComparison.OrdinalIgnoreCase)<0||File.Exists(path))
            throw new Exception("Test requires a fresh isolated agentic preset folder");
    }
    void Press(string label)
    {
        Call("PrepareControls",local);
        foreach(var cell in Read<IList>("editControls"))
        {
            string caption=Field<string>(cell,"Text");
            if(caption==null||!caption.StartsWith(label,StringComparison.Ordinal)||!Field<bool>(cell,"Enabled"))continue;
            var press=Field<Action>(cell,"Press");
            if(press==null)continue;
            press();return;
        }
        throw new Exception("No available control: "+label);
    }
    void BuildPreset()
    {
        PresetFolder(false);PresetFolder(true);
        var initialPoints=Read<int>("points");preflight=local.Allocation;
        var cart=Read<List<Item>>("cart");cart.Clear();
        Set("site",friendly);Set("compact",true);Set("join",false);
        Call("SetTab",0);
        var editor=AccessTools.Field(typeof(VcsDeployment),"editor").FieldType;
        Call("SetEditor",Enum.Parse(editor,"Formation"));
        Press("Mechanized");Check(cart.Count==2&&cart.All(e=>e.Mounted),"Expected two mounted squads");
        Press("COLUMN");Press("42 m spacing");Press("Down");
        Check(Catalog.Specs[cart[0].Team].Key=="AT_SQUAD","Squad reorder was lost");
        Check((bool)Call("SaveSlot",false,4),"Saving formation failed: "+Read<string>("status"));
        Press("Airborne");
        Check(cart.Count>0&&cart.All(e=>e.Air)&&cart.Count(e=>e.Fare>0)==1&&cart.All(e=>e.Flight==0),"Incompatible airborne draft");
        if(!(bool)Call("RecallSlot",local,false,4))
        {
            string path=(string)Call("SlotPath",false,4);
            throw new Exception("Formation reload failed: "+Read<string>("status")+" / "+
                (File.Exists(path)?File.ReadAllText(path):"file missing"));
        }
        var formation=Read<object>("draft");
        drafts=cart.Count==2&&cart.All(e=>e.Mounted)&&Catalog.Specs[cart[0].Team].Key=="AT_SQUAD"&&
            Convert.ToInt32(Field<object>(formation,"Layout"))==2&&Field<byte>(formation,"Gap")==2&&
            !Field<bool>(Read<object>("directive"),"Set");
        cost=cart.Sum(e=>e.Cost(local.PlayerRank));
        Call("CompactTab",local,6);
        var list=Read<List<AircraftDefinition>>("aircraftList");
        foreach(var def in list.OrderBy(d=>d.jsonKey=="AttackHelo1"?0:d.jsonKey=="COIN"?1:2))
        {
            Set("planeRow",list.IndexOf(def));Set("package",0);Call("SetLoad",local,0);
            if(!Read<bool>("acceptable")||!Read<ushort[]>("arms").Any(i=>i>0))continue;
            var originalFit=Stores(def,Read<ushort[]>("arms"));
            Check((bool)Call("SaveSlot",true,4),"Could not save fit: "+Read<string>("status"));
            Call("SetLoad",local,1);
            Check(Read<ushort[]>("arms").All(i=>i==0),"Clean fit was not applied");
            Check((bool)Call("RecallSlot",local,true,4),"Reloading the stores failed: "+Read<string>("status"));
            fitReload=originalFit.SequenceEqual(Stores(def,Read<ushort[]>("arms")));
            fit=def.jsonKey+" / "+string.Join(",",originalFit.Where(k=>k.Length>0));break;
        }
        Call("CompactTab",local,0);
        Call("SetEditor",Enum.Parse(editor,"None"));
        Set("compact",false); // review the shared cart in ordinary Ground Forces
        noCharge=Read<uint>("pending")==0&&initialPoints==Read<int>("points")&&
            Read<List<uint>>("group").Count==0&&local.Allocation==preflight;
        Check(fitReload&&noCharge&&drafts,"Draft edit, store, or no-charge assertion failed");
    }
    void PresetAction(int n)
    {
        if(n==7)
        {
            presetMode=true;
            if(!host)BuildPreset();
            return;
        }
        if(host||!drafts)throw new Exception("Missing client draft");
        if(n==8)
        {
            uint request=MapOrderReceipt.NextId();
            var bytes=(byte[])Call("Packet",request,(ushort)(int)Call("SiteIndex",friendly),false,Read<List<Item>>("cart"));
            Check(bytes.Length==24&&bytes[17]==0xd6,"Unexpected deploy packet");
            bytes[19]=255; // deliberately unsupported formation gap, no native spawn
            MapOrderReceipt.Send(bytes);
        }
        if(n==9)
        {
            Check(badFormation,"Malformed formation was not refused");
            Call("Send");Check(Read<uint>("pending")!=0,"No deployment request");
        }
        if(n==10||n==11)
        {
            byte op=n==10?VcsDeployment.PlatoonHoldFire:VcsDeployment.PlatoonWeaponsFree;
            Check(VcsDeployment.PlatoonCommand(local,0,op),"Could not issue fire order: "+Vcs.Notice);
        }
    }
    static GroundVehicle Carrier(uint teamId)
    {
        if(!new PersistentID{Id=teamId}.TryGetUnit(out var unit)||!unit||!unit.TryGetComponent<Squad>(out var team)||
            team.Mode!=SquadMode.Carried||!new PersistentID{Id=team.CarrierId}.TryGetUnit(out var hull))return null;
        return hull as GroundVehicle;
    }
    void ObservePreset()
    {
        if(!approved||!customReport)return;
        var front=Carrier(firstId);var wing=Carrier(secondId);
        if(!front||!wing||front==wing)return;
        if(!host)
        {
            formationLabel=VcsDeployment.ShapeName+" "+VcsDeployment.Spacing+" m";
            linked=VcsDeployment.Linked&&VcsDeployment.PlatoonLead==front&&VcsDeployment.WingCount==1&&
                VcsDeployment.ShapeName=="LINE"&&VcsDeployment.Spacing==70;
            return;
        }
        var groups=Read<IList>("sections");
        if(groups.Count!=1)return;
        var g=groups[0];
        formationLabel=Field<object>(g,"Layout")+" gap "+Field<byte>(g,"Gap");
        linked=Field<bool>(g,"Staged")&&Field<Player>(g,"Player")==buyer&&Field<GroundVehicle>(g,"Lead")==front&&
            VcsDeployment.Escorting(wing)&&Field<uint>(g,"Token")==mission&&Convert.ToInt32(Field<object>(g,"Layout"))==2&&
            Field<byte>(g,"Gap")==2&&VcsVehicle.OwnsPurchase(wing,buyer)&&VcsVehicle.OwnsPurchase(front,buyer);
        var orders=Read<IDictionary>("fireOrders");
        if(orders.Contains(front)&&orders.Contains(wing))held=true;
        if(held&&!orders.Contains(front)&&!orders.Contains(wing))freed=true;
    }
}
