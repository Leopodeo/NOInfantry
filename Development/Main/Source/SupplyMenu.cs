using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using FreightDesk=NOInfantry.Squads.VcsTransport;

namespace NOInfantry.Squads
{
    internal static partial class VcsCommand
    {
        static int supplyPage;
        static uint cargoType;
        static string supplyAircraft;
        static readonly List<int> freight=new();
        static bool pickupMark,cargoAirborne,cargoFixedWing,resumeCargo;
        static GlobalPosition freightPoint;
        static void SupplyStep(int step)
        {
            supplyPage=step;highlight=scroll=0;goal=0;hovering=inspecting=-1;
            leftFocus=false;expanded=true;ignoreHover=true;
        }
        internal static void SetCargoPoint(GlobalPosition ground)
        {
            pickupMark=true;freightPoint=ground;
        }
        internal static void ResumeCargoPicker()
        {
            if(!resumeCargo||Marking||Busy)return;
            resumeCargo=false;
            if(!Current()||!team||team.Mode!=SquadMode.Ground||VcsView.InMenu)return;
            Show();
            if(Open){section=2;SupplyStep(3);Refresh();}
        }
        static void PickCargo()
        {
            Begin(Mark.Cargo);resumeCargo=Marking;
        }
        internal static void ResetCargoMenu()
        {
            supplyPage=0;resumeCargo=false;freight.Clear();recipes.Clear();savedLoads.Clear();lineCount.Clear();pickupMark=cargoAirborne=false;
        }
        static void OpenSupplies()
        {
            if(FreightDesk.CargoActive){SupplyStep(5);return;}
            if(!FreightDesk.SupplyRequest(team))return;
            freight.Clear();cargoType=0;pickupMark=cargoAirborne=false;
            SupplyStep(1);
        }
        // Save a recipe, never an old price, flight ID or base. Resolve the
        // actual stores against the current host catalogue before every reuse.
        static string LibraryKey=>"NOInfantry.BattleSpace.Cargo."+cargoType;
        static readonly List<string> savedLoads=new();
        static readonly Dictionary<int,int> lineCount=new();
        static int removeLoad;
        static void LoadLibrary()
        {
            savedLoads.Clear();
            if(PlayerPrefs.HasKey(LibraryKey))
            {
                savedLoads.AddRange(PlayerPrefs.GetString(LibraryKey).Split(new[]{'|'},StringSplitOptions.RemoveEmptyEntries));
                return;
            }
            for(int i=0;i<4;i++)
            {
                var old=PlayerPrefs.GetString(LibraryKey+"."+i,"");
                if(old.Length!=0&&!savedLoads.Contains(old))savedLoads.Add(old);
            }
        }
        static void StoreLibrary()
        {
            PlayerPrefs.SetString(LibraryKey,string.Join("|",savedLoads));
            PlayerPrefs.Save();
        }
        static void RecordLoad()
        {
            var keys=new List<string>();
            foreach(int i in freight)
            {
                if((uint)i>=FreightDesk.SupplyRows.Count){FreightDesk.SupplyStatus="Refresh cargo flights";return;}
                keys.Add(FreightDesk.SupplyRows[i].Code.ToString("X8"));
            }
            string recipe=string.Join(",",keys);
            int iSaved=savedLoads.IndexOf(recipe);
            if(iSaved>=0){FreightDesk.SupplyStatus="Already saved as load "+(iSaved+1);return;}
            savedLoads.Add(recipe);
            StoreLibrary();
            FreightDesk.SupplyStatus="Saved "+supplyAircraft+" load "+savedLoads.Count;
        }
        static bool ResolveLoad(int slot,List<int> result,out string label)
        {
            var saved=savedLoads[slot].Split(',');
            label="Unavailable at this base";
            if(saved.Length==0||saved.Length>FreightDesk.MaxManifest)return false;
            foreach(var key in saved)
            {
                if(!uint.TryParse(key,System.Globalization.NumberStyles.HexNumber,null,out uint value))return false;
                int index=FreightDesk.SupplyRows.FindIndex(row=>row.Code==value);
                if(index<0)return false;
                result.Add(index);
            }
            label=FreightDesk.SupplyRows[result[0]].Name;
            if(result.Count>1)label+=" + "+(result.Count-1);
            return true;
        }
        sealed class SavedRecipe
        {
            internal readonly List<int> Items=new();
            internal string Title;
            internal bool Valid;
        }
        // Resolve once on opening a shelf. A command menu also refreshes on
        // a timer and must not parse every saved line on each UI refresh.
        static readonly List<SavedRecipe> recipes=new();
        static void ShowRecipes()
        {
            recipes.Clear();
            for(int i=0;i<savedLoads.Count;i++)
            {
                var recipe=new SavedRecipe();
                recipe.Valid=ResolveLoad(i,recipe.Items,out recipe.Title);
                recipes.Add(recipe);
            }
            SupplyStep(7);
        }
        static void PresetPage()
        {
            Add("Back to manifest","","Keep the current load.",()=>SupplyStep(3),keep:true);
            if(supplyPage==8)
            {
                Add("Delete load "+(removeLoad+1),"Confirm","Only this local recipe will be removed.",()=>{
                    if((uint)removeLoad<savedLoads.Count){savedLoads.RemoveAt(removeLoad);StoreLibrary();}
                    if(savedLoads.Count==0)SupplyStep(3);else ShowRecipes();
                },keep:true);
                Add("Cancel","","Keep saved loads.",()=>SupplyStep(7),keep:true);return;
            }
            for(int i=0;i<recipes.Count;i++)
            {
                int slot=i;
                var recipe=recipes[slot];
                Add("Load "+(slot+1),recipe.Title,recipe.Valid?"Replace the manifest. Review the new price before dispatch.":"Some stores are unavailable here.",
                    recipe.Valid?()=>{freight.Clear();freight.AddRange(recipe.Items);FreightDesk.SupplyStatus=null;SupplyStep(3);}:null,keep:true);
                Add("Delete load "+(slot+1),"","Manage saved recipes on this computer.",()=>{removeLoad=slot;SupplyStep(8);},keep:true);
            }
        }
        static void FillCargo(int index)
        {
            if(freight.Count>=FreightDesk.MaxManifest){Vcs.Notify("Cargo manifest full");return;}
            var row=FreightDesk.SupplyRows[index];
            foreach(int n in freight)
            {
                var old=FreightDesk.SupplyRows[n];
                if(row.Station==old.Station&&(!old.Flag||!row.Flag))
                {Vcs.Notify("Remove the load on station "+(row.Station+1)+" first");return;}
            }
            freight.Add(index);FreightDesk.SupplyStatus=null;
        }
        static void ReviewLoad()
        {
            if(FreightDesk.SupplyRequest(team,-2,freight,pickupMark,cargoAirborne,freightPoint))SupplyStep(4);
        }
        static void BuyCargo()
        {
            if(FreightDesk.SupplyRequest(team,-3))SupplyStep(0);
        }
        static string CargoPoint(GlobalPosition point)
        {
            if(!team||!team.Vehicle)return "Map mark";
            var delta=point-team.Vehicle.GlobalPosition();
            return $"{Mathf.Repeat(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg,360):000}°   {ParaFlight.Horizontal(delta).magnitude:0} m";
        }
        static bool SupplyMenu()
        {
            if(supplyPage==0)return false;
            title="Cargo Delivery";
            var rows=FreightDesk.SupplyRows;
            if(FreightDesk.CargoActive)
            {
                if(supplyPage==6&&FreightDesk.CargoRecallAvailable)
                {
                    advice="The aircraft will return. Flight and cargo charges are final at dispatch.";
                    Add("Recall aircraft","","Cargo already released will continue its descent.",FreightDesk.RequestRecall);
                    Add("Keep delivery","","Leave the flight on course.",()=>SupplyStep(5),keep:true);
                    return true;
                }
                advice=FreightDesk.CargoDetail;
                Key("Flight",FreightDesk.CargoTitle);
                Key("Status",FreightDesk.CargoState);
                Key("Drop zone",CargoPoint(FreightDesk.Destination));
                Key("Released",FreightDesk.CargoProgress);
                if(FreightDesk.CargoRecallAvailable)Add("Recall aircraft","","Cancel any cargo still aboard.",()=>SupplyStep(6),keep:true);
                Add("Back to support","","Keep this flight running.",()=>SupplyStep(0),keep:true);
                return true;
            }
            if(supplyPage==5||supplyPage==6)SupplyStep(0);
            if(supplyPage==0)return false;
            advice=FreightDesk.SupplyStatus??(supplyPage==1?"Flight fee is "+FreightDesk.DeliveryPercent+"% of aircraft value. Cargo is charged in full.":
                supplyAircraft+"   /   "+FreightDesk.CostLabel(FreightDesk.SupplyFunds)+" available");
            if(FreightDesk.CargoWaiting)
            {
                Key("","Contacting airbase…");return true;
            }
            if(supplyPage==7||supplyPage==8){PresetPage();return true;}
            if((supplyPage==3||supplyPage==4)&&freight.Exists(i=>(uint)i>=rows.Count))
            {
                Key("","Catalogue changed");
                Add("Refresh flights","","Get the latest available cargo.",OpenSupplies,keep:true);
                return true;
            }
            if(supplyPage==4)
            {
                if(FreightDesk.SupplyStatus==null&&FreightDesk.CargoQuoted)
                {
                    Key("Base",FreightDesk.CargoBase);
                    Key("Delivery",FreightDesk.CargoMode);
                    Key("Zone",CargoPoint(FreightDesk.CargoTarget));
                    if(FreightDesk.CargoFee>=0f)
                    {
                        Key(FreightDesk.CostLabel(FreightDesk.CargoFee),"Flight fee ("+FreightDesk.DeliveryPercent+"%)");
                        Key(FreightDesk.CostLabel(FreightDesk.CargoFreight),"Cargo (full price)");
                    }
                    string cost=FreightDesk.CostLabel(FreightDesk.CargoCost);
                    if(FreightDesk.CargoCost<=FreightDesk.SupplyFunds)
                        Add("Dispatch flight",cost,"Pay the total once. Recall does not refund the flight or cargo.",BuyCargo);
                    else Key(cost,"Insufficient funds","Reduce the load or select a different aircraft.");
                }
                else Key("Check load",FreightDesk.SupplyStatus??"Refresh cargo");
                Add("Edit manifest","","Change cargo or the delivery method.",()=>SupplyStep(3),keep:true);
                Add("Refresh flights","","Get current departure options.",OpenSupplies,keep:true);
                return true;
            }
            if(supplyPage==3)
            {
                if(freight.Count>0)Add("Review flight",freight.Count+" loads","Check fit, depot stock and total price.",ReviewLoad,keep:true);
                Add("Add cargo","","Choose from available stores and custom cargo.",()=>SupplyStep(2),keep:true);
                Add("Set drop zone",pickupMark?"Map":"On me","Defaults to your position. Drag the map to pan, click to mark.",PickCargo);
                if(pickupMark)Add("Use my position",CargoPoint(freightPoint),"Reset to your current position.",()=>pickupMark=false,keep:true);
                if(!cargoFixedWing)Add("Delivery method",cargoAirborne?"Air only":"Auto","Auto drops parachute cargo first, then lands for loads without chutes.",()=>cargoAirborne=!cargoAirborne,keep:true);
                if(savedLoads.Count>0)Add("Saved loads",savedLoads.Count.ToString(),"Choose a manifest saved for this aircraft.",ShowRecipes,keep:true);
                if(freight.Count!=0)
                {
                    Add("Save load","","Save this combination locally for this aircraft.",RecordLoad,keep:true);
                    Add("Clear cargo","","Remove all selected loads.",()=>freight.Clear(),keep:true);
                    lineCount.Clear();
                    foreach(int n in freight)lineCount[n]=lineCount.TryGetValue(n,out int count)?count+1:1;
                    foreach(var line in lineCount)
                    {
                        int n=line.Key;
                        var row=rows[n];
                        Add("−  "+row.Name+"  ×"+line.Value*row.Count,"Bay "+(row.Station+1),
                            "Remove one load.",()=>freight.Remove(n),keep:true);
                    }
                }
                Add("Change aircraft","","Discard the current selection.",OpenSupplies,keep:true);
                return true;
            }
            if(rows.Count==0)
            {
                Key("",FreightDesk.SupplyStatus??"No compatible loads");
                Add("Refresh","","Look for available aircraft.",OpenSupplies,keep:true);
            }
            else if(supplyPage==2)
            {
                Add("Manifest",freight.Count+" loads","Choose a location, save a load or review the total cost.",()=>SupplyStep(3),keep:true);
                Add("Change aircraft","","Discard the current selection.",OpenSupplies,keep:true);
            }
            for(int i=0;i<rows.Count;i++)
            {
                int index=i;
                var row=rows[index];
                if(supplyPage==1)
                    Add(row.Name,FreightDesk.CostLabel(row.Value),"Flight fee from "+row.Base+". Cargo costs extra.",()=>{
                        if(!FreightDesk.SupplyRequest(team,index))return;
                        supplyAircraft=row.Name;cargoType=row.Code;cargoFixedWing=row.Flag;LoadLibrary();
                        freight.Clear();SupplyStep(2);
                    },keep:true);
                else
                {
                    string label=row.Name+(row.Count>1?" ×"+row.Count:"");
                    if(row.Flag&&row.Value>0)label+=$"   {row.Value:0.##} t";
                    Add("+  "+label,(row.Landing?"Land ":"Air ")+(row.Station+1),
                        (row.Landing?"Quick landing required. ":"Air delivery. ")+row.Base+(row.Flag?"   /   Click again to add another.":"   /   Fixed load."),
                        ()=>FillCargo(index),freight.Contains(index),true);
                }
            }
            Add("Back to support","","Exit without dispatching.",()=>SupplyStep(0),keep:true);
            return true;
        }
    }

    internal static partial class VcsTransport
    {
        internal const int MaxManifest=480;
        internal readonly struct SupplyLine
        {
            internal readonly string Name,Base;
            internal readonly uint Code;
            internal readonly float Value;
            internal readonly ushort Station,Count;
            internal readonly bool Flag,Landing;
            internal SupplyLine(BinaryReader r)
            {Name=r.ReadString();Base=r.ReadString();Code=r.ReadUInt32();Value=r.ReadSingle();Station=r.ReadUInt16();Count=r.ReadUInt16();byte flags=r.ReadByte();Flag=(flags&1)!=0;Landing=(flags&2)!=0;}
        }
        // Local preset identifiers only. Hosts always recheck the full manifest.
        static uint FreightKey(string value)
        {
            uint result=2166136261;
            foreach(char c in value)result=unchecked((result^c)*16777619);
            return result;
        }
        internal static readonly List<SupplyLine> SupplyRows=new();
        internal static string SupplyStatus,CargoMode,CargoBase;
        internal static float SupplyFunds,CargoCost,CargoFee,CargoFreight;
        internal static GlobalPosition CargoTarget;
        internal static bool CargoQuoted;
        internal static bool CargoWaiting
        {
            get{if(supplyQuery!=0&&Time.unscaledTime>supplyWait)SupplyFailure("Flight reply expired. Refresh flights.");return supplyQuery!=0;}
        }
        static uint supplyQuery,supplyQuote;
        static float supplyWait;
        internal static bool SupplyRequest(Squad s,int row=-1,List<int> manifest=null,bool marked=false,bool airborne=false,GlobalPosition mark=default)
        {
            if(!s||s!=VcsLink.Local||!s.Vehicle)return false;
            if(supplyQuery!=0&&Time.unscaledTime>supplyWait)supplyQuery=0;
            if(pending!=0||supplyQuery!=0){Feedback("Waiting for dispatch confirmation");return false;}
            if(row!=-1&&(row>=SupplyRows.Count||supplyQuote==0)){Feedback("Refresh cargo flights");return false;}
            var op=row==-1?Op.SupplyList:row==-3?Op.SupplyBuy:Op.SupplyLoad;
            uint id=MapOrderReceipt.NextId();
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(id);w.Write(Action);w.Write((byte)op);
            w.Write(VcsLink.Assignment(s));w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            if(row!=-1)
            {
                w.Write(supplyQuote);
                if(row==-3)w.Write((byte)0);
                else if(row>=0)w.Write((ushort)row);
                else
                {
                    w.Write((ushort)manifest.Count);w.Write((byte)((marked?1:0)|(airborne?2:0)));
                    w.Write(mark.x);w.Write(mark.y);w.Write(mark.z);
                    foreach(int n in manifest)w.Write((ushort)n);
                }
            }
            if(row>=-1){supplyQuote=0;SupplyRows.Clear();}
            supplyQuery=row==-3?0:id;CargoQuoted=false;
            SupplyStatus="Contacting airbase…";supplyWait=Time.unscaledTime+9;
            StartRequest(id,op,stream.ToArray());
            return true;
        }
        static void SupplyFailure(string text){supplyQuery=0;SupplyStatus=text;}
        // The three wire amounts are separate binary32 values. Mono can
        // retain a wider intermediate sum on the receiving peer. Permit only
        // the rounding of one binary32 addition. The server still rechecks
        // each original component exactly before charging.
        internal static bool MatchesCargoTotal(float total,float flight,float payload)=>
            Finite(total)&&total>0&&flight>0&&payload>=0&&
            Math.Abs((double)total-flight-payload)<=total*6e-8d;
        static void ReadSupply(BinaryReader r)
        {
            uint ticket=r.ReadUInt32();
            if(ticket==0){ReadCargoState(r);return;}
            if(supplyQuery==0||ticket!=supplyQuery)return;
            byte stage=r.ReadByte();SupplyFunds=r.ReadSingle();
            if(stage==2)
            {
                CargoCost=r.ReadSingle();CargoBase=r.ReadString();CargoMode=r.ReadString();
                CargoTarget=new GlobalPosition(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
                // Older hosts send the total only. Never infer a discounted
                // price from the local definition when a host quotes a flight.
                CargoFee=CargoFreight=-1;
                if(r.BaseStream.Length-r.BaseStream.Position>=8)
                {
                    CargoFee=r.ReadSingle();CargoFreight=r.ReadSingle();
                    if(!MatchesCargoTotal(CargoCost,CargoFee,CargoFreight))
                    {
                        Plugin.Log.LogWarning($"Invalid cargo quote: flight={CargoFee:R} cargo={CargoFreight:R} total={CargoCost:R}");
                        SupplyFailure("Invalid price breakdown. Refresh flights.");return;
                    }
                }
                if(!(CargoCost>0)||!Finite(CargoCost))
                {SupplyFailure("Invalid quote. Refresh flights.");return;}
                CargoQuoted=true;
            }
            else
            {
                int total=r.ReadUInt16(),first=r.ReadUInt16();
                if(first!=SupplyRows.Count||first>=total){SupplyRows.Clear();SupplyFailure("Catalogue interrupted. Refresh flights.");return;}
                for(int i=first;i<Math.Min(total,first+80);i++)SupplyRows.Add(new SupplyLine(r));
                if(SupplyRows.Count<total)return;
            }
            supplyQuote=supplyQuery;supplyQuery=0;SupplyStatus=null;
        }
    }
}
