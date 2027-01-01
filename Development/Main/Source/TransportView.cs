using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        static Color Ink=>VcsInterface.P.Ink;
        static Color Dim=>VcsInterface.P.Row;
        static Color Hover=>VcsInterface.P.Select;
        static Color White=>VcsInterface.P.Text;
        static Color Grey=>VcsInterface.P.Dim;
        static Color Sea=>VcsInterface.P.Key;
        static Color Gold=>VcsInterface.P.Signal;
        static Color Rule=>VcsInterface.P.Rule;
        static GUIStyle font;
        static readonly GUIContent measure=new GUIContent();
        static string Short(string value,int max)
        {
            if(string.IsNullOrEmpty(value)||value.Length<=max)return value;
            int n=char.IsHighSurrogate(value[max-2])?max-2:max-1;
            return value.Substring(0,n)+"\u2026";
        }

        // U follows the command list's origin and typography. Only the open
        // page occupies the world view. Pointer tests share the exact row rects.
        const float W=497f;
        static float Scale=>Mathf.Min(Mathf.Max(.72f,Mathf.Min(Screen.width/1050f,Screen.height/900f)),
            Mathf.Min(Screen.width/(W+28f),Screen.height/350f));
        static float Left=>Mathf.Round(Screen.width*.034f/Scale);
        static float Top=>Mathf.Round(Screen.height*.105f/Scale);
        static int VisibleChoices=>page==Page.Home&&ReturnCount>0?4:page==Page.Crew&&!VcsJourney.Direct&&!VcsJourney.AircraftSeat?2:3;
        static float EndRows=>page==Page.Home||page==Page.InsertionPlan||page==Page.Crew?54+VisibleChoices*46:
            page==Page.Purchase||page==Page.Review?209:page==Page.Medical?236:
            card?.State==Phase.Reserved?144:card?.Kind==Task.Pickup?236:132;
        static float Footer=>EndRows+27;
        static Vector2 Cursor=>new Vector2(Input.mousePosition.x,Screen.height-Input.mousePosition.y)/Scale;
        static Rect Cell(float x,float y,float w,float h)=>new Rect(x+Left,y+Top,w,h);
        static Rect Choice(int i)=>Cell(2,54+i*46,W-4,46);
        static Rect FlightKey(bool next)=>Cell(next?265:165,100,36,26);
        static Rect Band(int i)=>Cell(2,54+i*35,W-4,35);
        static Rect XKey=>Cell(W-36,0,36,28);
        static Rect BackKey=>Cell(2,Footer,100,32);
        static Rect YesKey=>Cell(W-212,Footer,210,32);
        static Rect Less(int i)=>Cell(118,54+i*35,34,35);
        static Rect More(int i)=>Cell(W-44,54+i*35,34,35);
        static Rect TypeKey(bool flight)=>Cell(flight?305:120,55,180,33);
        static void Fill(Rect r,Color color)=>VcsInterface.Fill(r,color);
        // A small ring covers unusually long platform or pilot names. Trading
        // text for ellipses keeps live values on-screen even with custom names.
        static readonly (string value,float width,bool bold,string label)[] fitted=new (string,float,bool,string)[8];
        static int clipped;
        static string FitLongName(string value,float width,bool bold)
        {
            foreach(var entry in fitted)
                if(entry.width==width&&entry.bold==bold&&entry.value==value)return entry.label;
            int lo=1,hi=value.Length-1;
            while(lo<hi)
            {
                int mid=(lo+hi+1)/2;
                measure.text=Short(value,mid);
                if(font.CalcSize(measure).x>width)hi=mid-1;else lo=mid;
            }
            string label=lo<=1?"…":Short(value,lo);
            fitted[clipped++&7]=(value,width,bold,label);
            return label;
        }
        static void Text(Rect r,string value,Color color,int size=14,bool strong=false,TextAnchor anchor=TextAnchor.MiddleLeft)
        {
            if(string.IsNullOrEmpty(value))return;
            font??=new GUIStyle{padding=new RectOffset(),wordWrap=false,clipping=TextClipping.Clip,richText=false};
            font.font=VcsInterface.ListFace;
            font.fontSize=size;font.alignment=anchor;font.fontStyle=strong?FontStyle.Bold:FontStyle.Normal;
            font.normal.textColor=color;GUI.color=Color.white;
            measure.text=value;
            if(value.Length*size*1.12f>r.width)
                while(font.CalcSize(measure).x>r.width)
                {
                    if(font.fontSize>11){font.fontSize--;continue;}
                    measure.text=FitLongName(value,r.width,strong);break;
                }
            GUI.Label(r,measure,font);
        }
        static void Key(Rect r,string label,bool active=false,bool usable=true)
        {
            bool over=r.Contains(Cursor)&&usable;
            if(over)Fill(r,Hover);
            if(active&&usable)Fill(new Rect(r.x+5,r.yMax-2,r.width-10,1),Sea);
            Text(r,label,!usable?Grey:active||over?Sea:White,13,active||over,TextAnchor.MiddleCenter);
        }
        static void Caption(float x,float y,float width,string label,Color color,int size=13,bool bold=false,
            TextAnchor align=TextAnchor.MiddleLeft)=>Text(Cell(x,y-11,width,22),label,color,size,bold,align);
        static string Range(float metres)=>metres<1000f?$"{metres:0} m":$"{metres/1000f:0.0} km";
        internal static string CostLabel(float price)=>price>=1?$"$ {price:0.###} M":$"$ {price*1000f:0.#} K";
        static void Pointer()
        {
            Vector2 mouse=Cursor;
            if(XKey.Contains(mouse)){Close();return;}
            if(BackKey.Contains(mouse)){Back();return;}
            if(pending!=0)return;
            if(page==Page.Home||page==Page.Crew||page==Page.InsertionPlan)
            {
                if((page==Page.Crew||page==Page.InsertionPlan)&&YesKey.Contains(mouse)){Choose();return;}
                if(YesKey.Contains(mouse)&&Time.unscaledTime>=actionAt)
                {quote=0;choices.Clear();info=null;Order(Op.Query);return;}
                if(page==Page.Home&&CanPickPilot)
                {
                    if(FlightKey(false).Contains(mouse)){PickPilot(-1);return;}
                    if(FlightKey(true).Contains(mouse)||Cell(201,100,64,26).Contains(mouse)){PickPilot(1);return;}
                }
                for(int i=0;i<VisibleChoices;i++)
                    if(Choice(i).Contains(mouse)){line=i;Choose();return;}
                return;
            }
            if(page==Page.Purchase)
            {
                for(int i=0;i<3;i++)
                {
                    if(!Band(i).Contains(mouse))continue;
                    line=i;
                    if(i==0)
                    {
                        if(TypeKey(false).Contains(mouse))Mode(false);
                        if(TypeKey(true).Contains(mouse))Mode(true);
                    }
                    else if(CanCycle(i==2))
                    {
                        if(Less(i).Contains(mouse))Cycle(i,-1);
                        else if(More(i).Contains(mouse))Cycle(i,1);
                    }
                    return;
                }
            }
            if(YesKey.Contains(mouse))Choose();
        }

        static void ChoiceRow(int i,string title,string detail,string action,bool live)
        {
            var r=Choice(i);
            bool selected=i==line&&live,over=r.Contains(Cursor)&&live;
            if(selected||over)Fill(r,over?Hover:Dim);
            if(selected)Fill(new Rect(r.x,r.y+4,2,r.height-8),Sea);
            float y=54+i*46;
            if(i!=0)Fill(Cell(12,y,W-24,1),Rule);
            Caption(14,y+13,310,title,selected||over?Sea:live?White:Grey,14,true);
            Caption(329,y+13,154,action,live?Sea:Gold,13,live,TextAnchor.MiddleRight);
            Caption(14,y+32,W-28,detail,Grey,12);
        }
        static string ConfirmKey=>VcsPad.Last?"A     ":"Enter     ";
        static void Home()
        {
            for(int i=0;i<3;i++)
            {
                bool purchase=i==2;
                int index=purchase?Mathf.Max(FirstPackage(false),FirstPackage(true)):i==1?DisplayedFlight:FindNearest(false);
                string title=purchase?"Purchase transport":i==1?(CanPickPilot?"Air transport":"Nearest air transport"):"Nearest ground transport";
                if(index<0)
                {
                    bool waiting=pending!=0;
                    ChoiceRow(i,title,waiting?"Checking availability…":purchase?"No eligible vehicles at a friendly base.":
                        i==1?"No available aircraft can carry the squad.":"No available vehicle can carry the squad.",
                        waiting?null:"Unavailable",false);
                    continue;
                }
                var row=choices[index];
                ChoiceRow(i,title,purchase?"Choose a vehicle and loadout at a friendly base.":
                    Short(row.Name,32)+"     "+row.Seats+(row.Seats==1?" free seat":" free seats")+
                    (row.Player?"     "+Short(row.Pilot,22):"     AI crew"),
                    purchase?"Browse   ›":Range(row.Distance)+(row.Player?"     Ask crew   ›":"     Request   ›"),pending==0);
                if(i==1&&CanPickPilot)
                {
                    Key(FlightKey(false),"‹",false,pending==0);
                    Caption(201,113,64,$"{selectedFlight+1} / {flightChoices.Count}",Sea,12,true,TextAnchor.MiddleCenter);
                    Key(FlightKey(true),"›",false,pending==0);
                }
            }
            if(ReturnCount>0)
                ChoiceRow(3,"Purchased transports","Review your fleet and return empty vehicles for a refund.",
                    ReturningCount>0?ReturningCount+" returning   ›":ReturnCount+" in service   ›",pending==0);
            Key(YesKey,"R     Refresh",false,pending==0);
        }

        static bool CanCycle(bool fit)
        {
            if(item<0||item>=choices.Count)return false;
            for(int i=0;i<choices.Count;i++)
            {
                var row=choices[i];
                if(i!=item&&row.Air==air&&row.Buy&&(row.Family==choices[item].Family)==fit)return true;
            }
            return false;
        }
        static void Market()
        {
            if(item<0||item>=choices.Count)return;
            var row=choices[item];
            bool confirm=page==Page.Review;
            for(int i=0;i<3;i++)
            {
                var rect=Band(i);bool focus=!confirm&&line==i;
                float y=71+i*35;
                if(focus){Fill(rect,Dim);Fill(new Rect(rect.x,rect.y+4,2,27),Sea);}
                if(i!=0)Fill(Cell(12,y-17,W-24,1),Rule);
                Caption(14,y,98,i==0?"Transport":i==1?"Vehicle":"Loadout",focus?Sea:Grey,13,focus);
                if(i==0&&!confirm)
                {
                    Key(TypeKey(false),"Ground",!air,FirstPackage(false)>=0);
                    Key(TypeKey(true),"Air",air,FirstPackage(true)>=0);
                    continue;
                }
                bool alternatives=!confirm&&CanCycle(i==2);
                if(alternatives){Key(Less(i),"‹");Key(More(i),"›");}
                string value=i==0?air?"Air transport":"Ground transport":i==1?row.Name:row.Package;
                Caption(alternatives?153:120,y,alternatives?298:364,Short(value,44),White,14,true,TextAnchor.MiddleCenter);
            }
            bool affordable=budget>=row.Cost;
            Fill(Cell(12,159,W-24,1),Rule);
            Caption(14,171,109,"Seats",Grey,12);
            Caption(128,171,217,"Departure     "+Range(row.Distance),Grey,12);
            Caption(350,171,133,"Price",Grey,12,false,TextAnchor.MiddleRight);
            Caption(14,191,109,customer.AliveCount+" / "+row.Seats,White,14,true);
            Caption(128,191,217,Short(row.Origin,30),White,14,true);
            Caption(350,191,133,CostLabel(row.Cost),affordable?White:Gold,14,true,TextAnchor.MiddleRight);
            Key(YesKey,!affordable?"Insufficient funds":ConfirmKey+(confirm?"Buy for "+CostLabel(row.Cost):"Review purchase"),
                true,affordable&&pending==0&&(!confirm||Time.unscaledTime>=actionAt));
        }

        static void InsertionOptions()
        {
            for(int i=0;i<3;i++)
            {
                string reason=VcsJourney.InsertionBlock(PlanMode(i));
                string title=i==0?"HAHO   /   High opening":i==1?"HALO   /   Low opening":"Straight parachute";
                string help=i==0?"Open early and steer to the marked area.":
                    i==1?"Delay opening for a shorter glide to the landing zone.":"Open automatically and drift with the wind.";
                ChoiceRow(i,title,reason??help,reason!=null?"Unavailable":VcsJourney.OtherPilot?"Request   ›":"Map   ›",PlanOption(i));
            }
            Key(YesKey,ConfirmKey+"Choose site",true,PlanOption(line));
        }
        static void Crew()
        {
            bool direct=VcsJourney.Direct,human=VcsJourney.OtherPilot,ready=VcsJourney.Ready;
            bool helicopter=VcsJourney.AircraftSeat,rest=VcsJourney.AtRest;
            var pilot=human?VcsJourney.PilotName:null;
            ChoiceRow(0,!string.IsNullOrEmpty(pilot)?"Set LZ    /    "+pilot:helicopter?"Set LZ":"Set drop-off",
                direct?"Cancel the current stop before choosing another.":helicopter?"Mark the destination, then choose how to deploy.":
                "Mark clear ground on the tactical map.",CabinAction(0)?"Map   ›":"Unavailable",CabinAction(0));
            ChoiceRow(1,ready?VcsJourney.ExitLabel:direct?"Stand by":rest?(human&&!helicopter?"Disembark":"Open doors"):
                helicopter?(human?"Request landing":"Land nearby"):human?"Wait for stop":"Stop and open",
                ready?"Lead the squad through the ready exit.":direct?VcsJourney.Phase:
                rest?"The transport must remain stationary.":human?"The crew keeps control of the transport.":
                "The crew will prepare the nearest safe exit.",CabinAction(1)?"E":"Waiting",CabinAction(1));
            if(VisibleChoices>2)
                ChoiceRow(2,direct?"Cancel stop":human?"Request fast rope":"Fast rope",
                    direct?"Cancel preparation and return to your seat.":"Requires a helicopter in flight and a clear rope exit.",
                    CabinAction(2)?direct?"Backspace":"Shift + E":"Unavailable",CabinAction(2));
            Key(YesKey,ConfirmKey+"Select",true,CabinAction(line));
        }
        static float UndoTime(Card c)=>Mathf.Clamp(c.Deadline-Time.unscaledTime,0f,UndoSeconds);
        static readonly string[] countdown={"STAGING","1 s","2 s","3 s","4 s"};
        static string TimeLeft(float remaining)=>countdown[Mathf.Clamp(Mathf.CeilToInt(remaining),0,countdown.Length-1)];
        static void CountdownBar(Rect area,float remaining)
        {
            Fill(area,Rule);area.width*=remaining/UndoSeconds;
            if(area.width>.2f)Fill(area,remaining>1?Sea:Gold);
        }
        // No real vehicle exists until the undo window ends. Show the real
        // origin and amount here, then switch to the live tracker on spawn.
        static void ReservationDesk(Card c)
        {
            float remaining=UndoTime(c);
            Caption(14,68,295,c.Name,White,15,true);
            Caption(320,68,163,c.Detail,White,15,true,TextAnchor.MiddleRight);
            Caption(14,89,320,Short(c.Package,46),Grey,13);
            Caption(342,89,141,"Refund available",Gold,12,true,TextAnchor.MiddleRight);
            Caption(14,114,355,Short(c.Sender,37)+"     "+c.Count+(c.Count==1?" passenger":" passengers"),Grey,12);
            Caption(372,114,111,TimeLeft(remaining),Sea,13,true,TextAnchor.MiddleRight);
            CountdownBar(Cell(14,134,W-28,2),remaining);
        }
        // Keep the text over the solid interior of the backing and feather
        // only its outer edge. The bright sky can wash out even a white label.
        static void Backing(Rect r)
        {
            float pad=8f+r.width*.112f;
            VcsHud.ShadeUnder(r.x-pad,r.y-7,r.width+2f*pad,r.height+14,.77f);
        }
        static void ReservationHud(Card c,float w)
        {
            float remaining=UndoTime(c);
            bool map=DynamicMap.mapMaximized;
            float x=w-292,y=map?105:76;
            Backing(new Rect(x,y,268,67));
            Text(new Rect(x,y,192,20),c.Name,White,14,true);
            Text(new Rect(x+196,y,72,20),TimeLeft(remaining),Sea,14,true,TextAnchor.MiddleRight);
            Text(new Rect(x,y+19,144,20),"Purchase reserved",Grey,13);
            Text(new Rect(x+145,y+19,123,20),c.Detail,White,13,true,TextAnchor.MiddleRight);
            CountdownBar(new Rect(x,y+41,268,2),remaining);
            Text(new Rect(x,y+46,268,20),map?"Close map, then U to cancel for a refund":"U     Cancel for a full refund",Gold,13,true);
        }
        static void Ride()
        {
            if(card==null)return;
            if(card.State==Phase.Reserved)ReservationDesk(card);
            else if(card.Kind==Task.Pickup)StatusDesk(card);
            else
            {
                Caption(14,69,250,card.Name,White,15,true);
                Caption(269,69,214,card.Status,Sea,13,true,TextAnchor.MiddleRight);
                Caption(14,92,266,"Crew     "+Short(card.Sender,26),Grey,13);
                Caption(283,92,200,VectorLabel(card.Point,VcsLink.Feet),White,14,true,TextAnchor.MiddleRight);
                Caption(14,115,272,card.Count+(card.Count==1?" passenger":" passengers"),Grey,13);
                Caption(290,115,193,VcsJourney.Ready?"Exit ready":VcsJourney.Phase,VcsJourney.Ready?Sea:Grey,13,true,TextAnchor.MiddleRight);
            }
            Key(YesKey,card.State==Phase.Boarding?"Close":
                card.Refundable?page==Page.Cancel?"Confirm full refund":"Cancel for refund   ›":
                PurchasedRide(card)?page==Page.Cancel?"Confirm return":"Return for refund   ›":
                page==Page.Cancel?"Confirm cancellation":"Cancel request   ›",
                page==Page.Cancel,pending==0&&Time.unscaledTime>=actionAt);
        }
        static string DeskHint()
        {
            if(pending!=0)return "Waiting for host confirmation…";
            if(!string.IsNullOrEmpty(info)&&info!="Transport list ready")return info;
            switch(page)
            {
                case Page.Home:return CanPickPilot&&line==1?"‹  ›   Choose a flight by distance or pilot. Select the row to request it.":
                    "Your pickup point will be marked near the squad.";
                case Page.Crew:return VcsJourney.Tracking?VcsJourney.Phase:VcsJourney.OtherPilot?
                    "The crew can accept or decline a request.":"Your squad unloads automatically at the destination.";
                case Page.InsertionPlan:return VcsJourney.OtherPilot?
                    "Choose a jump and a map point. The pilot can accept or decline.":"Mark the site on the map. Right-click to keep current orders.";
                case Page.Medical:return "Only casualties board. Cancel from "+VcsInterface.KeyText+"   ›   Support.";
                case Page.Purchase:return "The price includes the selected loadout.";
                case Page.Review:return "Undo in 4 s or return the empty transport to base for a refund.";
                case Page.Cancel:return card!=null&&card.Refundable?
                    "Confirm before dispatch to return your funds.":PurchasedRide(card)?
                    "Refund on safe arrival at base. A lost vehicle pays nothing.":"The crew will receive your cancellation.";
                case Page.Ride:
                    if(card==null)return null;
                    if(card.Refundable)return "Cancel before dispatch for a full refund.";
                    if(card.Kind!=Task.Pickup)return VcsJourney.Ready?"Close this menu and press E to disembark.":
                        "At a safe stop, press E from your seat to prepare the exit.";
                    if(card.State==Phase.Waiting)return card.Status=="MOVE SQUAD TO PICKUP"?
                        "Move your squad closer to the pickup.":"Keep the entrance clear. The crew will retry.";
                    if(card.State==Phase.Boarding)return "Keep the entrance clear until boarding finishes.";
                    if(card.State==Phase.Offered)return "Waiting for the crew to accept the pickup.";
                    return "Stay near the pickup marker. ETA appears on approach.";
                default:return null;
            }
        }
        static void Desk()
        {
            float height=Footer+34;
            Fill(Cell(1,2,W,height),new Color(0,0,0,.24f));
            VcsInterface.Surface(Cell(0,0,W,height),.98f);
            Fill(Cell(0,0,W,28),new Color(1,1,1,.065f));
            string title=page==Page.InsertionPlan?"Insertion method":page==Page.Crew?"Passenger controls":page==Page.Home?"Request transport":
                page==Page.Purchase?"Select transport":page==Page.Review?"Review purchase":page==Page.Medical?"MEDEVAC":
                page==Page.Ride?"Transport status":card!=null&&card.Refundable?"Cancel and refund?":PurchasedRide(card)?"Return to base?":"Cancel request?";
            Caption(13,14,290,title,Sea,15,true);
            Fill(Cell(12,27,90,1),Sea);
            Key(XKey,"×");
            Caption(14,41,302,Short(customer.Spec.Name,32)+"     "+customer.AliveCount+(customer.AliveCount==1?" soldier":" soldiers"),Grey,12);
            if(page==Page.Home||page==Page.Purchase||page==Page.Review)
                Caption(318,41,165,quote!=0?"Funds     "+CostLabel(budget):"Funds     —",White,12,false,TextAnchor.MiddleRight);
            Fill(Cell(12,53,W-24,1),Rule);
            if(page==Page.Home)Home();
            else if(page==Page.Crew)Crew();
            else if(page==Page.InsertionPlan)InsertionOptions();
            else if(page==Page.Medical)
            {
                if(medical!=null)StatusDesk(medical);
                Key(YesKey,DynamicMap.i?"Open tactical map":"Close",true);
            }
            else if(page==Page.Ride||page==Page.Cancel)Ride();
            else Market();
            bool warn=page==Page.Review||page==Page.Cancel||page==Page.Ride&&card?.State==Phase.Waiting||
                pending==0&&!string.IsNullOrEmpty(info)&&info!="Transport list ready";
            Caption(14,EndRows+13,W-28,DeskHint(),warn?Gold:Grey,12);
            Fill(Cell(12,Footer-1,W-24,1),Rule);
            Key(BackKey,page==Page.Home||page==Page.Ride||page==Page.Crew||page==Page.Medical?"Close":"‹    Back");
            if(VcsInterface.Tips&&page==Page.Home)
                Caption(107,Footer+16,184,VcsPad.Last?"D-pad    Move      A    Select":"↑ ↓    Move     Enter    Select",Grey,12);
            else if(VcsInterface.Tips&&page==Page.Purchase)
                Caption(107,Footer+16,184,VcsPad.Last?"D-pad    Edit":"↑ ↓    Row     ‹ ›    Change",Grey,12);
        }

        static string VectorLabel(GlobalPosition mark,Vector3 start)
        {
            var d=mark.ToLocalPosition()-start;
            var metres=ParaFlight.Horizontal(d).magnitude;
            if(metres<3f)return "ON SITE";
            int heading=TacticalRules.Bearing(Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
            return $"{heading:000}\u00b0    "+Range(metres);
        }
        static bool Project(GlobalPosition point,out Vector2 pixel,float height=.24f)
        {
            pixel=default;
            Vector3 screen;
            if(DynamicMap.mapMaximized)
            {
                var map=DynamicMap.i;
                if(!map||!map.mapImage||map.mapDimension<=0)return false;
                var image=map.mapImage.transform;
                screen=image.position+new Vector3(point.x,point.z,0)*(900f*image.lossyScale.x/map.mapDimension);
            }
            else
            {
                var manager=CameraStateManager.i;
                if(!manager||!manager.mainCamera)return false;
                screen=manager.mainCamera.WorldToScreenPoint(point.ToLocalPosition()+Vector3.up*height);
                if(screen.z<1)return false;
            }
            pixel=new Vector2(screen.x,Screen.height-screen.y)/Scale;
            return pixel.x>=24&&pixel.y>=44&&pixel.x<Screen.width/Scale-24&&pixel.y<Screen.height/Scale-56;
        }
        static void Marker(GlobalPosition point,string name,Color accent)
        {
            if(Project(point,out var anchor))Marker(anchor,name,accent,null);
        }
        static void Marker(Vector2 q,string name,Color accent,Vector2? vehicle)
        {
            // Keep the pickup on the surface, even when looking through
            // that point at the approaching vehicle. Separate only the tag.
            float y=q.y+17f;
            bool shared=false;
            if(vehicle.HasValue)
            {
                var v=vehicle.Value;
                float gap=Mathf.Abs(v.x-q.x);
                shared=gap<29f&&Mathf.Abs(v.y-q.y)<23f;
                if(gap<211f&&y<v.y+20f&&y+26f>v.y-49f)y=v.y+20f;
            }
            if(y>q.y+21f)
            {
                Stroke(q+Vector2.up*6f,new Vector2(q.x,y),Ink,3f);
                Stroke(q+Vector2.up*6f,new Vector2(q.x,y),accent);
            }
            Pin(q,accent,shared?4:9);
            var label=new Rect(Mathf.Clamp(q.x-48,4,Screen.width/Scale-100),y,96,19);
            Backing(label);Text(label,name,accent,12,true,TextAnchor.MiddleCenter);
        }
        static void Telemetry(float x,float y,float width,string text,Color color,int size=13,bool right=true)
        {
            if(string.IsNullOrEmpty(text))return;
            var anchor=right?TextAnchor.MiddleRight:TextAnchor.MiddleLeft;
            Text(new Rect(x,y,width,20),text,color,size,true,anchor);
        }
        static string RequestDetail(Card c)
        {
            string name=c.Name;
            if(c.Crew&&c.Team!=0&&new PersistentID{Id=c.Team}.TryGetUnit(out var unit)&&unit&&
               unit.TryGetComponent<Squad>(out var team)&&team&&team.Initialized&&team.Spec!=null)
                name=team.Spec.Name;
            return string.IsNullOrEmpty(c.Sender)?name:Short(c.Sender,17)+"   /   "+Short(name,20);
        }
        static void Guidance(Card c,float w)
        {
            var carrier=Carrier(c);
            if(c.Crew&&(!carrier||!(carrier==VcsVehicle.Local||carrier is Aircraft a&&GameManager.IsLocalAircraft(a))))return;
            if(!c.Crew&&c.Kind!=Task.Handoff&&!CurrentRide(VcsLink.Local))return;
            bool med=c.Kind==Task.Medical,answer=c.Answer,boarding=c.State==Phase.Boarding;
            string label=med?c.State==Phase.Returning?"BASE":"MEDEVAC":
                c.Kind==Task.Pickup?"PICKUP":c.Kind==Task.Rope?"FAST ROPE":c.Kind==Task.Haho?"HAHO":
                c.Kind==Task.Halo?"HALO":c.Kind==Task.Straight?"AIRDROP":"DROP-OFF";
            var origin=c.Crew&&carrier?carrier.transform.position:VcsLink.Feet;
            if(c.State==Phase.Reserved){ReservationHud(c,w);return;}
            if(!c.Crew&&c.Kind==Task.Pickup){PickupHud(c,carrier,origin,w);return;}
            if(!c.Crew&&c.Kind!=Task.Handoff&&c.Kind!=Task.Pickup&&VcsJourney.Tracking&&!DynamicMap.mapMaximized)return;
            if(c.Kind!=Task.Handoff&&(!boarding||med&&DynamicMap.mapMaximized))
            {
                Marker(c.Point,label,med?Gold:Sea);
            }
            bool map=DynamicMap.mapMaximized;
            float x=w-292,y=map?104:76;
            bool controls=answer||c.Crew&&CanDecline(c)||!c.Crew&&!boarding;
            // Keep incoming requests actionable. A tracked route needs no permanent control card.
            string right=c.State==Phase.Offered?Mathf.CeilToInt(Mathf.Max(0,c.Deadline-Time.time))+" s":null;
            c.Detail??=RequestDetail(c);
            if(c.Vector==null||Time.unscaledTime>=c.NextVector)
            {
                c.NextVector=Time.unscaledTime+.12f;
                c.Vector=c.Count+(med?" injured":c.Count==1?" soldier":" soldiers")+
                    (c.Kind==Task.Handoff?"   /   Pilot keeps flight controls":"   /   "+VectorLabel(c.Point,origin));
            }
            bool multiple=c.Crew&&inbox.Count>1;
            bool detail=answer||med||map||c.Kind==Task.Handoff||c.Crew&&!string.IsNullOrEmpty(c.Sender);
            bool action=answer||controls&&(detail||VcsInterface.Section)&&(c.Crew||!map||c.Kind==Task.Handoff);
            if(!detail&&!answer&&VcsInterface.Quiet&&(VcsKit.Zoomed||VcsVehicle.Active))return;
            var accent=answer||med?Gold:Sea;
            float box=(detail?59:40)+(action?23:0)+(multiple?20:0);
            Backing(new Rect(x,y,268,box));
            if(answer)Fill(new Rect(x-7,y+3,2,box-6),Gold);
            Telemetry(x,y,right==null?268:203,c.Status,accent,13,right==null);
            if(right!=null)Telemetry(x+207,y,61,right,White);
            if(detail){y+=19;Telemetry(x,y,268,c.Detail,White,13,!answer);}
            Text(new Rect(x,y+19,268,20),c.Vector,Grey,13,false,answer?TextAnchor.MiddleLeft:TextAnchor.MiddleRight);
            if(multiple)
            {
                string chooser=(IndexOf(c.Id)+1)+" / "+inbox.Count+"       Alt + ← / →    Crew requests";
                Telemetry(x,y+(action?61:40),268,chooser,Grey,12);
            }
            if(!action)return;
            if(answer)
            {
                Fill(new Rect(x,y+40,268,1),Rule);
                Telemetry(x,y+42,148,"Alt + Y    Accept",Sea,13,false);
                Telemetry(x+149,y+42,119,"Alt + N    Decline",White,13);
            }
            else Telemetry(x,y+41,268,c.Crew?"Alt + N    Withdraw":
                c.Kind==Task.Handoff?Vcs.ReturnKey+"    Cancel request":"U    Transport status",White,12);
        }
        // The ride card and the infantry overlay use different reference resolutions.
        // Return a physical bottom edge so simultaneous dispatches never share a row.
        internal static float ReservedNoticeBottom
        {
            get
            {
                if(card==null)return MedicalFlight(VcsLink.Local)==null?0f:151f*Scale;
                if(card.State==Phase.Reserved||!card.Crew&&card.Kind==Task.Pickup)return 159f*Scale;
                return (card.Crew&&inbox.Count>1?194f:174f)*Scale;
            }
        }
        internal static void Draw()
        {
            if(Event.current.type!=EventType.Repaint||
                VcsDeath.Blocked||VcsDeployment.Open||VcsCommand.Open||
                VcsView.InMenu||Vcs.Roster||VcsTactical.Open||VcsFirePanel.Open)return;
            var med=card==null?MedicalFlight(VcsLink.Local):null;
            if(pings.Count==0&&!CargoOnMap&&!Menu&&card==null&&med==null&&Time.unscaledTime>=closeNotice)return;
            var matrix=GUI.matrix;var tint=GUI.color;int depth=GUI.depth;
            float scale=Scale,w=Screen.width/scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));GUI.depth=-42;
            try
            {
                if(Menu&&customer){Desk();return;}
                if(CargoOnMap)DrawCargoMarkers();
                if(pings.Count!=0)DrawPings();
                if(DynamicMap.mapMaximized&&inbox.Count>1)
                    foreach(var other in inbox)
                        if(other!=card&&other.Crew&&other.Kind!=Task.Handoff&&PilotUnit(other.UnitId,other.Net))
                            Marker(other.Point,Short(other.Sender,14),other.Answer?Gold:Grey);
                if(card!=null)Guidance(card,w);
                else if(med!=null)PickupHud(med,Carrier(med),VcsLink.Feet,w);
                if(Time.unscaledTime<closeNotice&&notice!=null)
                {
                    float width=Mathf.Min(w*.42f,Mathf.Clamp(notice.Length*8.6f,118,472));
                    var top=new Rect((w-width)*.5f,69,width,24);
                    Backing(top);Text(top,notice,White,13,true,TextAnchor.MiddleCenter);
                }
            }
            finally{GUI.matrix=matrix;GUI.color=tint;GUI.depth=depth;}
        }
    }
}
