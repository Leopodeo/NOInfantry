using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        // A shared draft is rendered by the native hangar canvas, the tactical
        // map shop and the compact reinforcement panel. No planner button buys.
        enum Editor { None, Formation, Stores, Active }
        static Editor editor;
        static int editRow,editVersion,drawVersion,drawRank,drawBalance;
        static bool overwrite,trackerOnly;
        static readonly List<PlannerControl> editControls=new(54);
        const int EditorWidth=746,EditorHeight=504;
        sealed class PlannerControl
        {
            internal Rect Box;
            internal Action Press;
            internal string Text;
            internal int Size;
            internal bool Enabled,Selected;
            internal Color Ink;
        }
        static void SetEditor(Editor page)
        {
            editor=page;editVersion++;blockUntil=Time.frameCount+2;overwrite=false;status=null;
            editRow=Mathf.Clamp(editRow,0,Math.Max(0,cart.Count-1));
            if(page==Editor.None)editControls.Clear();
        }
        static void DraftClose()
        {
            if(trackerOnly){Close();return;}
            var note=status;SetEditor(Editor.None);status=note;
        }
        static void EditorInput(Player p)
        {
            if(Time.frameCount<blockUntil||pending!=0)return;
            if(Input.GetKeyDown(KeyCode.Backspace)||Input.GetKeyDown(KeyCode.Escape)||Input.GetKeyDown(KeyCode.I)||VcsPad.Back)
            {DraftClose();return;}
            int d=Input.mouseScrollDelta.y>0||Input.GetKeyDown(KeyCode.UpArrow)||VcsPad.Up?-1:
                Input.mouseScrollDelta.y<0||Input.GetKeyDown(KeyCode.DownArrow)||VcsPad.Down?1:0;
            if(d!=0)
            {
                if(editor==Editor.Active)ChangeTicket(d);
                else if(editor==Editor.Formation&&cart.Count>0)editRow=(editRow+cart.Count+d)%cart.Count;
                else if(editor==Editor.Stores)fitSlot=(fitSlot+slotNames.Length+d)%slotNames.Length;
                overwrite=false;editVersion++;
            }
            if(!Embedded&&Input.GetMouseButtonDown(0))EditorLayout(p,true);
        }
        static void EditorLayout(Player p,bool input)
        {
            float x=(Screen.width/VcsDismount.Scale-EditorWidth)*.5f,y=(Screen.height/VcsDismount.Scale-EditorHeight)*.48f;
            if(!input)
            {
                Fill(new Rect(x,y,EditorWidth,EditorHeight),Wash(Glass,.982f));
                Fill(new Rect(x,y,3,44),Sea);Fill(new Rect(x+16,y+46,EditorWidth-32,1),Border);
                Fill(new Rect(x+16,y+411,EditorWidth-32,1),Border);
            }
            PrepareControls(p);
            foreach(var cell in editControls)
            {
                var rect=cell.Box;rect.position+=new Vector2(x,y);
                if(cell.Press==null)
                {if(!input)Caption(rect,cell.Text,cell.Ink,cell.Size,cell.Size>15);continue;}
                if(Button(rect,cell.Text,cell.Selected,input,cell.Enabled)){cell.Press();return;}
            }
        }
        static void PrepareControls(Player p)
        {
            if(drawVersion==editVersion&&drawRank==p.PlayerRank&&drawBalance==points&&editControls.Count>0)return;
            drawVersion=editVersion;drawRank=p.PlayerRank;drawBalance=points;
            editControls.Clear();
            void Readout(float x,float y,float w,string value,Color color,int size=14)
            {
                editControls.Add(new PlannerControl{Box=new Rect(x,y,w,26),Text=value,Ink=color,Size=size,Enabled=true});
            }
            void Key(float x,float y,float w,float h,string text,Action click,bool lit=false,bool active=true,bool confirm=false)
            {
                editControls.Add(new PlannerControl{Box=new Rect(x,y,w,h),Text=text,Size=14,Selected=lit,Enabled=active,
                    Press=()=>
                    {
                        if(!active||pending!=0)return;
                        if(!confirm)overwrite=false;
                        status=null;editVersion++;
                        click();
                    }});
            }
            Readout(17,9,390,editor==Editor.Active?"Active deployments":editor==Editor.Stores?"Aircraft loadouts":"Formation planner",Heading,19);
            Key(695,9,35,27,"×",DraftClose);
            if(editor==Editor.Active)
            {
                var current=CurrentTicket;
                Readout(431,10,242,tickets.Count+" active",Sea);
                if(current==null)Readout(18,76,697,"No active deployments or support aircraft",Faint,16);
                else
                {
                    int top=Mathf.Clamp(ticketIndex-3,0,Math.Max(0,tickets.Count-6));
                    for(int i=top;i<Math.Min(top+6,tickets.Count);i++)
                    {
                        int n=i;var item=tickets[n];float y=64+(i-top)*38;
                        Key(18,y,708,34,(n+1).ToString("00")+"    "+item.Title+"    /    "+item.Summary,
                            ()=>{ticketIndex=n;RefreshTicket();},current==item);
                    }
                    Readout(18,306,701,current.Detail,Heading,16);
                    Readout(18,333,706,current.Support?"Priority support    /    Use binoculars and N to direct this aircraft":
                        destinations[(int)current.Plan.Method]+"   /   "+instructions[(int)current.Plan.Post]+"   /   "+current.State,Sea);
                    if(!current.Support)
                    {
                        Key(18,367,211,32,"Redirect LZ",()=>PickOrders(current),true,current.Movable);
                        Readout(247,370,475,current.Movable?"Applies to active, boarded transports":"Available while squads are aboard",Faint);
                    }
                    else Readout(18,371,705,"The pilot will handle other combat tasks until you make a request",Faint);
                }
                Readout(18,420,710,status??"Wheel   Change mission     /     The tactical map marks the selected route or aircraft",Faint,13);
                Key(18,456,216,32,"New request",()=>{if(trackerOnly){Close();Reinforce();}else SetEditor(Editor.None);},false,CanBuy(p));
                Key(530,456,196,32,trackerOnly?"Close":"Back",DraftClose,true);
                return;
            }
            bool flight=editor==Editor.Stores;
            if(!flight)
            {
                Readout(436,10,242,cart.Count+" / "+Limit+" units    "+cart.Sum(e=>e.Cost(p.PlayerRank))+" / "+points+" DP",Sea);
                Key(18,58,143,32,"Mechanized",()=>QuickDraft(p,false));
                Key(167,58,135,32,"Airborne",()=>QuickDraft(p,true));
                Key(310,58,210,32,shapeNames[(int)draft.Layout]+"   ›",()=>{draft.Layout=(Shape)(((int)draft.Layout+1)%shapeNames.Length);draft.Changed=true;},true);
                Key(526,58,200,32,gaps[draft.Gap]+" m spacing   ›",()=>{draft.Gap=(byte)((draft.Gap+1)%gaps.Length);draft.Changed=true;},true);
                Readout(18,96,330,"ELEMENTS   /   "+(join?"Join Alpha":"AI only"),Faint,13);
                for(int i=0;i<Limit;i++)
                {
                    int n=i;float y=124+37*i;
                    if(i>=cart.Count){Readout(22,y+3,315,labels[i]+"     /     Available",Faint,13);continue;}
                    var e=cart[n];
                    Key(18,y,307,32,labels[i]+"    "+(e.Solo?Catalog.Specs[e.Index].Name:e.Name),()=>editRow=n,n==editRow);
                }
                if(cart.Count>0)
                {
                    int index=Mathf.Clamp(editRow,0,cart.Count-1);
                    var e=cart[index];
                    Readout(346,96,199,labels[index]+"   /   "+e.Cost(p.PlayerRank)+" DP",Sea,13);
                    if(e.Issued)Readout(549,96,175,"Chutes issued",Sea,13);
                    else if(e.CanPack)Key(549,94,177,28,e.Chutes?"Chutes    /    ½ ammo":"+ Parachutes",()=>ToggleChutes(index),e.Chutes);
                    Key(346,124,32,32,"‹",()=>EditRide(p,index,-1));
                    Readout(393,127,275,e.Armor?e.Name:e.Position?PositionName(e.Carrier):
                        e.Air?e.Type.unitName+"   /   "+e.Seats+" seats":e.Mounted?Chassis(e.Carrier).unitName:RideLabel(e),Heading);
                    Key(694,124,32,32,"›",()=>EditRide(p,index,1));
                    if(!e.Armor)
                    {
                        var spec=Catalog.Specs[e.Team];
                        Key(346,161,32,32,"‹",()=>EditRole(p,index,-1),false,spec.Members.Length>1);
                        Readout(393,164,203,(e.Seat+1)+"   "+SeatName(spec,e.Seat,e.Carrier,e.Solo),Heading);
                        Key(599,161,32,32,"›",()=>EditRole(p,index,1),false,spec.Members.Length>1);
                        Key(637,161,89,32,e.Solo?"Solo":"Squad",()=>EditRole(p,index,0),e.Solo,!e.Position);
                    }
                    else Readout(346,164,373,e.Group.Station+"    /    "+e.Group.Name,Faint);
                    Key(346,198,84,32,"Up",()=>Reorder(p,index,-1),false,index>0);
                    Key(436,198,84,32,"Down",()=>Reorder(p,index,1),false,index<cart.Count-1);
                    Key(526,198,96,32,"Copy",()=>Reorder(p,index,0),false,cart.Count<Limit&&!e.Fly);
                    Key(628,198,98,32,"Remove",()=>{RemoveAt(index);editRow=Math.Max(0,Math.Min(index,cart.Count-1));});
                    if(types.Count>0)
                    {
                        var replacement=Choice;
                        Key(346,235,380,32,"Replace with    "+replacement.Name,()=>
                        {
                            var list=new List<Item>(cart);list[index]=replacement;ReplaceDraft(p,list);
                        },false,replacement.Valid());
                    }
                }
                else Readout(346,129,379,"Start with a quick pick or load a saved plan",Heading);
                Key(18,276,160,29,directive.Set?"Edit LZ":"Set LZ",()=>
                {
                    SetEditor(Editor.None);PickOrders();
                },directive.Set,cart.Count>0&&cart.Any(e=>!e.Fly&&!e.Position));
                Key(184,276,141,29,DirectiveLabel+"   ›",()=>
                    directive.Post=(OnArrival)(((int)directive.Post+1)%instructions.Length),true);
                bool transport=cart.Any(e=>e.Air);
                Key(346,276,159,29,transport?destinations[(int)directive.Method]+"   ›":"Ground move",()=>
                    directive.Method=(Delivery)(((int)directive.Method+1)%destinations.Length),false,transport);
                Readout(521,277,204,"LZ   /   "+(directive.Set?"Selected":"Not set"),Faint,13);
            }
            else
            {
                Readout(18,60,705,PilotChoice?PilotChoice.unitName+"    /    "+fitName:"No aircraft selected",Sea,17);
                Readout(18,88,705,"Saved fits include the aircraft and its stores. Hangar and stock checks run again when loaded.",Faint);
                if(PilotChoice&&arms!=null)
                {
                    var sets=PilotChoice.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
                    int count=0;
                    for(int i=0;i<arms.Length&&count<10;i++)
                    {
                        if(arms[i]==0)continue;
                        var m=sets[i].weaponOptions[arms[i]-1];
                        Readout(18+354*(count/5),126+29*(count%5),343,(i+1).ToString("00")+"    "+m.info.shortName,Heading);
                        count++;
                    }
                    if(count==0)Readout(18,126,618,"Clean configuration",Faint);
                    Readout(18,277,686,acceptable?"Full fuel   /   "+VcsTransport.CostLabel(estimate):"Check store availability",Sea);
                }
            }
            int slot=flight?fitSlot:planSlot;
            Readout(18,315,356,flight?"LOCAL LOADOUTS":"LOCAL FORMATIONS",Faint,13);
            for(int i=0;i<slotNames.Length;i++)
            {
                int n=i;
                Key(18+143*i,341,136,30,slotNames[i],()=>{if(flight)fitSlot=n;else planSlot=n;},i==slot);
            }
            var saved=ReadSlot(flight,slot,out var problem);
            string summary=problem;
            if(saved!=null)
                summary=flight?saved.Aircraft+"   /   "+saved.Stores.Count(s=>!string.IsNullOrEmpty(s))+" fitted stations":
                    saved.Elements.Length+" elements   /   "+shapeNames[saved.Layout]+"   /   "+gaps[saved.Spacing]+" m    "+
                    string.Join(", ",saved.Elements.Select(e=>!string.IsNullOrEmpty(e.Hull)?e.Hull:e.Team).Select(t=>(t??"").Replace('_',' ')));
            Readout(18,376,700,summary,Heading);
            Readout(18,418,711,status??"Saves are local. Load a draft, check its destination and deploy from the previous screen.",status!=null?Mark:Faint,13);
            Key(18,454,191,34,overwrite?"Confirm overwrite":"Save   /   "+slotNames[slot],()=>
            {
                if(!overwrite&&File.Exists(SlotPath(flight,slot))){overwrite=true;status="Select Confirm overwrite to replace "+slotNames[slot];return;}
                overwrite=false;SaveSlot(flight,slot);
            },overwrite,flight?PilotChoice&&acceptable:cart.Count>0,true);
            Key(215,454,194,34,"Load   /   "+slotNames[slot],()=>RecallSlot(p,flight,slot),false,saved!=null);
            Key(508,454,218,34,flight?"Back to aircraft":"Back to deployment",DraftClose,true);
        }
        static void Reorder(Player p,int row,int direction)
        {
            var list=new List<Item>(cart);
            if(direction==0)list.Insert(row+1,list[row]);
            else (list[row],list[row+direction])=(list[row+direction],list[row]);
            if(ReplaceDraft(p,list))editRow=row+direction;
        }
        static void EditRole(Player p,int n,int delta)
        {
            var list=new List<Item>(cart);var e=list[n];int size=Catalog.Specs[e.Team].Members.Length;
            if(delta==0)e.Solo=!e.Solo;else e.Seat=(byte)((e.Seat+delta+size)%size);
            list[n]=e;ReplaceDraft(p,list);
        }
        static void EditRide(Player p,int n,int delta)
        {
            var current=cart[n];var options=new List<Item>();
            if(current.Armor)
            {
                for(int i=0;i<pool.Length;i++)
                {
                    if(pool[i].Group!=current.Group)continue;
                    var choice=current;choice.Seat=(byte)i;
                    if(choice.Valid())options.Add(choice);
                }
            }
            else
            {
                int first=current.Position?PositionFirst:0,end=current.Position?PositionLast:PositionFirst-1;
                for(int i=first;i<=end;i++)
                {
                    var choice=current;choice.Section=0;choice.Type=null;choice.Seats=choice.Fare=choice.Flight=0;choice.Carrier=(byte)i;
                    if(choice.Valid()&&(!choice.Fly||LiftFor(p,site,choice)))options.Add(choice);
                }
                if(!current.Position)foreach(var def in VcsTransport.DeploymentLifts(p,site,Catalog.Specs[current.Index]))
                {
                    var choice=current;choice.Section=0;choice.Type=def;choice.Seats=VcsTransport.LiftSeats(def);choice.Carrier=AirLift;
                    if(choice.Valid())options.Add(choice);
                }
            }
            if(options.Count==0){status="No eligible transport options";return;}
            int index=options.FindIndex(o=>o.Seat==current.Seat&&o.Carrier==current.Carrier&&(!o.Air||o.Type==current.Type));
            int next=index<0?0:(index+delta+options.Count)%options.Count;
            if(next==index){status="Only one compatible option at this base";return;}
            var list=new List<Item>(cart);list[n]=options[next];
            ReplaceDraft(p,list);
        }
    }
}
