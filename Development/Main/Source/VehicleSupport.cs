using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static void SystemRing(Vector2 origin,float radius,Color32 tint)
        {
            if(radius<2||radius>130)return;
            var a=origin+Vector2.right*radius;
            const int steps=64;
            for(int i=1;i<=steps;i++)
            {
                float angle=i*(2*Mathf.PI/steps);
                var b=origin+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                ink.Stroke(a,b,1.3f,tint);a=b;
            }
        }
        // Screen-only plot. Hostiles must have a current report from the
        // seated faction. No transform lookup, lock or AI orders from here.
        static void SupportDetail()
        {
            var s=systems;
            bool hostile=DetailTitle=="TRACKS";
            var hq=mine.Unit.NetworkHQ;
            float radius=ScopeMetres;
            var origin=new Vector2(300,215);
            TypeAt(138,59,214,hostile?TrackLayer+" CONTACTS":"FRIENDLY UNITS",phosphor,16,TextAnchor.MiddleLeft,true);
            TypeAt(347,59,112,ScopeRangeLabel,plotText,16,TextAnchor.MiddleRight,true);
            for(int i=1;i<=3;i++)SystemRing(origin,40*i,i==3?inactive:plotLine);
            Tile(180,214,240,1,plotLine);Tile(299,95,1,240,plotLine);
            CenterAt(300,84,38,"N",phosphor,14);
            CenterAt(437,215,23,"E",deckGrey,13);
            CenterAt(163,215,23,"W",deckGrey,13);
            CenterAt(300,346,26,"S",deckGrey,13);
            Tile(296,211,8,8,plotText);
            Needle(origin,Heading(mine.Unit.transform.forward),17,3,phosphor);
            int visible=0;
            Unit selected=null;
            Vector3 offset=default;
            bool radar=false;
            for(int i=s.Nearby.Count-1;i>=0;i--)
            {
                bool focused=i==rosterPage;
                if(i>=48&&!focused)continue;
                var hit=s.Nearby[i];var u=hit.Unit;
                if(!u||u.disabled||!hq||(hostile?!NativeContacts.KnownEnemy(hq,u):u.NetworkHQ!=hq)||
                    !hq.TryGetKnownPosition(u,out var position))continue;
                Vector3 v=position.ToLocalPosition()-mine.Unit.transform.position;
                var point=new Vector2(v.x,-v.z)*120/radius;
                if(point.sqrMagnitude>14400)continue;
                var p=origin+point;
                var tint=hostile?hit.Local?deckOrange:deckRed:deckGreen;
                if(u is Missile)
                {
                    var dx=Vector2.right*4;
                    var dy=Vector2.up*5;
                    ink.Stroke(p-dy,p+dx,2,tint);ink.Stroke(p+dx,p+dy,2,tint);
                    ink.Stroke(p+dy,p-dx,2,tint);ink.Stroke(p-dx,p-dy,2,tint);
                }
                else if(u is Aircraft)
                {
                    ink.Stroke(p+new Vector2(-4,3),p+new Vector2(0,-4),2,tint);
                    ink.Stroke(p+new Vector2(4,3),p+new Vector2(0,-4),2,tint);
                    Tile(p.x-4,p.y+2,8,2,tint);
                }
                else Tile(p.x-3,p.y-3,6,6,tint);
                if(focused)
                {
                    selected=u;offset=v;radar=hit.Local;
                    SystemRing(p,10,plotText);
                }
                visible++;
            }
            CenterAt(300,370,319,visible==0?"NO CONTACTS IN RANGE":(rosterPage+1).ToString("00")+"    /    "+s.Nearby.Count.ToString("00")+
                (hostile?"    "+TrackLayer:"    FRIENDLY"),visible==0?deckGrey:plotText,14);
            if(hostile)
            {
                DataRow(0,"RADAR",s.Sensor&&s.Sensor.IsJammed()?"JAMMED":s.RadarState,s.Scanning?phosphor:deckOrange,16);
                DataRow(1,"DATALINK",hq?"CONNECTED":"OFF LINE",hq?phosphor:deckOrange,16);
                DataRow(2,"SOURCE",selected?radar?"SENSOR":"DATALINK":"--",plotText,16);
            }
            else
            {
                DataRow(0,"PARTS   /   INTACT",s.Parts==0?"--":(s.Parts-s.Broken)+"   /   "+s.Parts,s.Broken>0?deckOrange:phosphor,18);
                DataRow(1,"ROLE",s.Role,phosphor,16);
                DataRow(2,s.Strategic?"PAYLOAD":"DESTINATION",s.Strategic?"NATIVE CONTROL":s.Route,plotText,15);
            }
            DataRow(3,"CONTACT",selected?Fit(TrackName(selected),17):"--",selected?plotText:inactive,15);
            DataRow(4,"RANGE   /   BEARING",selected?Distance(offset.magnitude)+"   "+Bearing(Heading(offset)):"--",phosphor,16);
            DataRow(5,"RELATIVE ALTITUDE",selected?offset.y.ToString("+0;-0;0")+" M":"--",plotText,17);
        }
    }
}
