using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsTransport
    {
        // The authenticated ticket identifies a specific network incarnation.
        // Locate just that unit in the native replicated index. No new world
        // searches, sensor broadcasts or per-frame string building.
        sealed class Track
        {
            internal bool Valid,HasEta;
            internal GlobalPosition Position;
            internal float Next,Sample,Closing,Heading,Still,Speed;
            internal string Operator,Vehicle,Pickup,Journey,Motion,Rate,Direction,Arrival,Crew,Caption,Label,Reference,EtaLine,Summary,Reading;
        }
        static Unit Carrier(Card c)=>c.UnitId!=0&&new PersistentID{Id=c.UnitId}.TryGetUnit(out var unit)&&unit&&!unit.disabled&&
            unit.NetId==c.Net?unit:null;

        // Remote rigidbodies may be kinematic. Prefer physics velocity when
        // present, otherwise use replicated displacement across world rebases.
        internal static Vector3 TrackVelocity(bool remote,Vector3 body,GlobalPosition current,
            GlobalPosition previous,float elapsed)
        {
            if(!remote||body.sqrMagnitude>=.25f||elapsed<=.001f||elapsed>=1.5f)return body;
            Vector3 change=current.ToLocalPosition()-previous.ToLocalPosition();
            return change.sqrMagnitude<22500f*elapsed*elapsed?change/elapsed:body;
        }

        static Track Sample(Card c,Unit carrier,Vector3 observer)
        {
            var t=c.Track??=new Track();
            float now=Time.unscaledTime;
            if(now<t.Next&&t.Valid==(bool)carrier)return t;
            t.Next=now+.15f;
            t.Pickup=VectorLabel(c.Point,observer);
            if(t.Crew==null||t.Operator!=c.Sender)
            {
                t.Operator=c.Sender;
                t.Crew=c.Kind==Task.Medical?"Casualty pickup":
                    (string.IsNullOrEmpty(c.Sender)?"AI crew":"Crew   "+Short(c.Sender,19))+"     "+c.Count+
                    (c.Count==1?" passenger":" passengers");
            }
            if(!carrier)
            {
                t.Valid=t.HasEta=false;
                t.Reference="NO LINK";t.EtaLine="";
                t.Motion="AWAITING VEHICLE LINK";
                t.Vehicle=t.Journey=t.Rate=t.Direction=t.Arrival="--";
                t.Label="VEHICLE   /   NO LINK";
                t.Caption="Awaiting vehicle telemetry";
                t.Summary=t.Caption;t.Reading=Short(string.IsNullOrEmpty(c.Sender)?c.Name:c.Sender,20);
                return t;
            }
            var p=carrier.transform.position.ToGlobalPosition();
            var velocity=carrier.rb?carrier.rb.linearVelocity:Vector3.zero;
            float dt=Time.time-t.Sample;
            bool steady=t.Valid&&dt>.001f&&dt<1.5f;
            if(steady)velocity=TrackVelocity(!carrier.IsServer,velocity,p,t.Position,dt);
            var horizontal=ParaFlight.Horizontal(velocity);
            float speed=horizontal.magnitude;
            t.Speed=steady?Mathf.Lerp(t.Speed,speed,1f-Mathf.Exp(-dt*3f)):speed;
            var dest=ParaFlight.Horizontal(c.Point.ToLocalPosition()-p.ToLocalPosition());
            float metres=dest.magnitude;
            float closing=Vector3.Dot(dest.normalized,horizontal);
            t.Closing=steady?Mathf.Lerp(t.Closing,closing,1f-Mathf.Exp(-dt*1.35f)):closing;
            bool landed=!(carrier is Aircraft a)||a.IsLanded();
            bool close=metres<(landed?23f:35f);
            bool moving=speed>.55f&&t.Speed>.55f;
            if(!t.Valid||moving)t.Still=Time.time;
            t.Valid=true;t.Position=p;t.Sample=Time.time;
            t.Heading=carrier.transform.eulerAngles.y;
            t.Vehicle=VectorLabel(p,observer);
            if(!landed&&t.Vehicle=="ON SITE")t.Vehicle="OVERHEAD";
            t.Journey=metres<3f?landed?"ON SITE":"OVER PICKUP":Range(metres);
            t.Rate=(moving?Mathf.Max(1,Mathf.RoundToInt(t.Speed*3.6f)):0)+" km/h";
            t.Direction=TacticalRules.Bearing(t.Heading).ToString("000")+"\u00b0";
            t.Motion=c.State==Phase.Offered?"AWAITING CREW":
                c.State==Phase.Boarding?"BOARDING":
                c.State==Phase.Waiting?c.Status=="MOVE SQUAD TO PICKUP"?"MOVE SQUAD TO PICKUP":"ENTRANCE BLOCKED":
                c.State==Phase.Starting?"PREPARING DISPATCH":
                c.Status=="REROUTING"?"CHECKING ROUTE":
                close&&!landed?velocity.y<-.65f?"DESCENDING":"OVER PICKUP":
                close?moving?"ARRIVING":"ON SITE":
                !landed&&velocity.y>1.5f&&speed<7f?"CLIMBING":
                !moving?Time.time-t.Still<3f?"STANDING BY":"STATIONARY":
                closing>.45f*speed?"APPROACHING":
                carrier.rb&&Mathf.Abs(carrier.rb.angularVelocity.y)>.08f?"TURNING":"ON ROUTE";
            // Radial speed gives a useful estimate only during an approach.
            // A stopped, departing or circling carrier never gets a countdown.
            t.HasEta=c.State==Phase.Inbound&&!close&&moving&&closing>.7f&&closing>.3f*speed&&t.Closing>.8f;
            if(t.HasEta)
            {
                int sec=Mathf.CeilToInt(metres/t.Closing);
                t.Arrival=sec<60?$"~{sec} s":sec<600?$"~{sec/60}m {sec%60:00}s":$"~{Mathf.CeilToInt(sec/60f)} min";
            }
            else t.Arrival=close&&landed&&!moving?"ON SITE":"--";
            t.EtaLine=t.HasEta?"ETA   "+t.Arrival:"";
            t.Caption=!landed&&carrier is Aircraft flight&&flight.radarAlt>2f?
                t.Motion+"   /   "+Mathf.RoundToInt(flight.radarAlt)+" m AGL":t.Motion;
            t.Label=Short(c.Name,18)+"    "+t.Vehicle;
            t.Reference="HDG  "+t.Direction;
            t.Summary=t.Motion+"     "+t.Rate+(t.HasEta?"     ETA "+t.Arrival:"");
            t.Reading=Short(string.IsNullOrEmpty(c.Sender)?c.Name:c.Sender,20);
            return t;
        }

        static Vector2 Pos(GlobalPosition position,Vector3 origin)
        {
            Vector3 p=position.ToLocalPosition()-origin;
            return new Vector2(p.x,-p.z);
        }
        static void Stroke(Vector2 a,Vector2 b,Color color,float weight=1f)
        {
            var d=b-a;
            if(d.sqrMagnitude<.8f)return;
            var matrix=GUI.matrix;
            VcsHud.Rotate(Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg,a);
            Fill(new Rect(a.x,a.y-weight*.5f,d.magnitude,weight),color);
            GUI.matrix=matrix;
        }
        static void Pin(Vector2 v,Color color,float size)
        {
            var matrix=GUI.matrix;
            VcsHud.Rotate(45,v);
            Fill(new Rect(v.x-size,v.y-size,size*2,size*2),Ink);
            for(int i=0;i<4;i++)
            {
                Fill(new Rect(v.x-size,v.y-size,size*2,2),color);
                VcsHud.Rotate(90,v);
            }
            GUI.matrix=matrix;
            Fill(new Rect(v.x-1,v.y-1,2,2),White);
        }
        static void Nose(Vector2 v,float direction,float size)
        {
            var matrix=GUI.matrix;
            VcsHud.Rotate(direction,v);
            var point=v+Vector2.down*size;
            var left=v+new Vector2(-size*.74f,size*.76f);
            var right=v+new Vector2(size*.74f,size*.76f);
            Stroke(left,point,Ink,5);Stroke(point,right,Ink,5);
            Stroke(left,point,Sea,2);Stroke(point,right,Sea,2);
            Stroke(v+Vector2.up*size*.4f,v+Vector2.down*size*.69f,Sea,2);
            GUI.matrix=matrix;
        }
        static void Plot(Card c,Track t,Vector3 observer)
        {
            Rect b=Cell(12,101,179,132);
            Fill(b,Dim);
            for(int i=1;i<6;i++)Fill(new Rect(b.x+i*b.width/6f,b.y+23,1,b.height-46),Rule);
            for(int i=1;i<4;i++)Fill(new Rect(b.x+5,b.y+23+i*(b.height-46)/4f,b.width-10,1),Rule);
            var dest=Pos(c.Point,observer);
            var vehicle=t.Valid?Pos(t.Position,observer):Vector2.zero;
            var min=Vector2.Min(Vector2.zero,Vector2.Min(dest,vehicle));
            var max=Vector2.Max(Vector2.zero,Vector2.Max(dest,vehicle));
            var span=max-min;
            float scale=Mathf.Min(1.7f,Mathf.Min((b.width-28)/Mathf.Max(span.x,1f),(b.height-68)/Mathf.Max(span.y,1f)));
            var you=b.center-(min+max)*(.5f*scale);
            dest=you+dest*scale;vehicle=you+vehicle*scale;
            if(t.Valid)Stroke(vehicle,dest,Sea,1.3f);
            Pin(dest,Gold,6);
            Fill(new Rect(you.x-3,you.y-3,7,7),Ink);
            Fill(new Rect(you.x-2,you.y-2,5,5),White);
            if(t.Valid)Nose(vehicle,t.Heading,8);
            Caption(19,113,47,"N  ↑",Grey,11,true);
            Caption(73,113,111,t.Reference??"NO LINK",t.Valid?Sea:Gold,11,true,TextAnchor.MiddleRight);
            Fill(Cell(20,219,5,5),White);
            Caption(30,221,24,"You",White,11);
            Pin(Cell(64,220,2,2).center,Gold,3.8f);
            Caption(74,221,46,"Pickup",Gold,11);
            Nose(Cell(126,220,2,2).center,0,5);
            Caption(136,221,50,"Vehicle",Sea,11);
        }
        static void StatusDesk(Card c)
        {
            var origin=VcsLink.Feet;
            var t=Sample(c,Carrier(c),origin);
            bool alert=c.State==Phase.Waiting||!t.Valid;
            Caption(14,68,227,Short(c.Name,31),White,15,true);
            Caption(14,87,227,t.Crew,Grey,12);
            Caption(247,68,236,c.Status,alert?Gold:Sea,13,true,TextAnchor.MiddleRight);
            if(t.Caption!=c.Status)Caption(247,87,236,t.Caption,White,12,false,TextAnchor.MiddleRight);
            Plot(c,t,origin);
            Caption(205,113,149,"Vehicle from you",Sea,12);
            Caption(357,113,126,"Ground speed",Grey,12,false,TextAnchor.MiddleRight);
            Caption(205,133,149,t.Vehicle,White,15,true);
            Caption(357,133,126,t.Rate,White,15,true,TextAnchor.MiddleRight);
            Fill(Cell(205,146,278,1),Rule);
            Caption(205,159,149,"Vehicle to pickup",Grey,12);
            Caption(357,159,126,"ETA",Grey,12,false,TextAnchor.MiddleRight);
            Caption(205,179,149,t.Journey,White,15,true);
            Caption(357,179,126,t.Arrival,t.HasEta?Sea:Grey,15,true,TextAnchor.MiddleRight);
            Fill(Cell(205,193,278,1),Rule);
            Caption(205,213,120,"Pickup from you",Gold,12);
            Caption(326,213,157,t.Pickup,White,14,true,TextAnchor.MiddleRight);
        }

        static void VehicleMarker(Vector2 q,Track t)
        {
            float x=q.x,y=q.y;
            if(DynamicMap.mapMaximized)Nose(q,t.Heading,14);
            else for(int i=0;i<2;i++)
            {
                float side=i==0?-1:1;
                float px=x+side*16;
                Fill(new Rect(px-2,y-9,4,18),Ink);
                Fill(new Rect(px-1,y-9,2,18),Sea);
                for(int k=0;k<2;k++)
                {
                    float py=y+(k==0?-9:9);
                    Fill(new Rect(px-(i==0?2:8),py-2,10,4),Ink);
                    Fill(new Rect(px-(i==0?1:7),py-1,8,2),Sea);
                }
            }
            // Vehicle label above the unit, pickup label below its pin.
            // Their anchors stay fixed even when they converge on the map.
            float width=Mathf.Clamp(t.Label.Length*7.6f,102f,225f);
            var r=new Rect(Mathf.Clamp(x-width*.5f,4,Screen.width/Scale-width-4),y-42,width,21);
            Backing(r);
            Text(r,t.Label,Sea,12,true,TextAnchor.MiddleCenter);
        }

        // North-up on the map, relative to the person's own view in the field.
        // Leave the world markers in place even when both positions coincide.
        static void VehicleBearing(float x,float y,Vector3 observer,Unit carrier,bool map)
        {
            if(!carrier)return;
            var offset=carrier.transform.position-observer;
            if(offset.x*offset.x+offset.z*offset.z<9f)return;
            float bearing=Mathf.Atan2(offset.x,offset.z)*Mathf.Rad2Deg;
            var m=CameraStateManager.i;
            if(!map&&m&&m.mainCamera)bearing-=m.mainCamera.transform.eulerAngles.y;
            Nose(new Vector2(x,y),bearing,7);
        }

        static void PickupHud(Card c,Unit carrier,Vector3 observer,float w)
        {
            var t=Sample(c,carrier,observer);
            bool boarding=c.State==Phase.Boarding;
            if(!boarding||DynamicMap.mapMaximized)
            {
                Vector2 marker=default;
                bool onScreen=carrier&&t.Valid&&Project(carrier.transform.position.ToGlobalPosition(),out marker,
                    carrier is Aircraft ? .65f : .4f);
                if(Project(c.Point,out var pickup))Marker(pickup,c.Kind==Task.Medical?"MEDEVAC":"PICKUP",Gold,
                    onScreen?(Vector2?)marker:null);
                if(onScreen)VehicleMarker(marker,t);
            }
            if(!DynamicMap.mapMaximized)
            {
                // Keep physical markers and the map view. The shared mission
                // strip owns only the matching requester's on-foot readout.
                if(MissionStrip.HandlesPickup(c.Kind==Task.Medical))return;
                bool immediate=boarding||c.State==Phase.Waiting||c.State==Phase.Offered||c.Kind==Task.Medical;
                if(!immediate&&VcsKit.Zoomed)return;
                float px=w-292,py=76;
                bool oneLine=VcsInterface.Quiet&&!immediate;
                bool hint=!boarding&&(immediate||VcsInterface.Section&&VcsInterface.Tips);
                Backing(new Rect(px,py,268,oneLine?21:hint?59:40));
                if(t.Valid)VehicleBearing(px+8,py+10,observer,carrier,false);
                Telemetry(px+22,py,133,t.Reading,White,14,false);
                Telemetry(px+157,py,111,t.Valid?t.Vehicle:t.Reference,t.Valid?White:Gold,14);
                if(!oneLine)
                    Telemetry(px,py+19,268,t.Summary,immediate||!t.Valid?Gold:Sea,13);
                if(hint)
                    Text(new Rect(px,py+38,268,20),c.Kind==Task.Medical?"U    Medical flight":
                        c.State==Phase.Offered?"Waiting for crew approval":"U    Transport status",White,12,false,TextAnchor.MiddleRight);
                return;
            }
            float x=w-292,y=105;
            Backing(new Rect(x,y,268,85));
            Text(new Rect(x,y,177,20),string.IsNullOrEmpty(c.Sender)?c.Name:Short(c.Name,13)+"   /   "+Short(c.Sender,14),White,14,true);
            Text(new Rect(x+181,y,87,20),c.Kind==Task.Medical?"MEDEVAC":c.State==Phase.Offered?"REQUESTED":
                boarding?"BOARDING":c.State==Phase.Waiting?"WAITING":
                c.State==Phase.Starting?"STAGING":c.Status,c.State==Phase.Waiting?Gold:Sea,12,true,TextAnchor.MiddleRight);
            if(t.Valid)VehicleBearing(x+8,y+30,observer,carrier,true);
            Text(new Rect(x+20,y+20,146,20),t.Vehicle,Sea,14,true);
            Text(new Rect(x+168,y+20,100,20),t.Rate,White,14,true,TextAnchor.MiddleRight);
            Text(new Rect(x,y+40,164,20),boarding&&t.Valid?"Keep the entrance clear":t.Motion,c.State==Phase.Waiting||!t.Valid?Gold:Grey,12);
            Text(new Rect(x+166,y+40,102,20),t.EtaLine,Sea,13,true,TextAnchor.MiddleRight);
            Fill(new Rect(x,y+61,268,1),Rule);
            Text(new Rect(x,y+64,137,20),"Vehicle to pickup",Gold,12);
            Text(new Rect(x+140,y+64,128,20),t.Journey,White,13,true,TextAnchor.MiddleRight);
        }
    }
}
