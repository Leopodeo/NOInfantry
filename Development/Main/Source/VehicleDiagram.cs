using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Top-down crew schematic. All linework uses the same pooled geometry
        // as the navigation map. No extra camera or per-hull texture is needed.
        static void SystemDiagram()
        {
            var s=systems;
            var hull=s.Series;
            bool tracked=hull==CabSeries.Spearhead||hull==CabSeries.Type12||hull==CabSeries.Linebreaker||
                hull==CabSeries.AirDefense||hull==CabSeries.Armor;
            int axles=hull switch
            {
                CabSeries.AFV8 or CabSeries.HeavyTruck=>4,
                CabSeries.SixWheel or CabSeries.Truck=>3,_=>2
            };
            bool carrier=s.Seats>0;
            var muzzle=FeedSeat(mine).Selected?.Muzzle;
            bool gun=muzzle;
            const float cx=293,cy=205;
            const float nose=108,tail=324;
            var wash=new Color32(46,64,43,255);
            var border=new Color32(129,153,119,255);
            void Bar(float x,float y,float w,float h,Color inkColor)=>Tile(cx+x-w*.5f,y-h*.5f,w,h,inkColor);
            void Rim(float x,float y,float w,float h,Color tint)
            {
                Bar(x,y,w,h,tint);Bar(x,y,w-4,h-4,plotBack);
            }
            void Link(float x1,float y1,float x2,float y2,float stroke,Color tint)=>
                ink.Stroke(new Vector2(cx+x1,y1),new Vector2(cx+x2,y2),stroke,tint);
            void Circle(float x,float y,float r,Color tint,int count=24)
            {
                var point=new Vector2(cx+x,y)+Vector2.up*r;
                for(int i=1;i<=count;i++)
                {
                    float a=2*Mathf.PI*i/count;
                    var edge=new Vector2(cx+x+Mathf.Sin(a)*r,y+Mathf.Cos(a)*r);
                    ink.Stroke(point,edge,2,tint);point=edge;
                }
            }
            for(int i=0;i<9;i++)
            {
                float j=145+i*37;
                for(int k=0;k<8;k++)Tile(j,86+37*k,2,2,plotLine);
            }
            CenterAt(cx,62,302,s.Role+"   /   "+Bearing(Heading(mine.Unit.transform.forward)),phosphor,17);
            Link(-9,92,0,85,3,phosphor);Link(0,85,9,92,3,phosphor);
            Bar(0,221,115,204,wash);
            Bar(0,nose+5,84,12,wash);
            Link(-58,124,-43,nose,2,border);Link(58,124,43,nose,2,border);
            Bar(0,nose,87,2,border);Bar(0,tail,116,2,border);
            foreach(int side in sideSigns)
            {
                Bar(side*58,224,2,201,border);
                if(tracked)
                {
                    Rim(side*70,217,20,208,border);
                    for(int i=0;i<19;i++)Bar(side*70,125+i*10,13,2,plotLine);
                }
                else for(int i=0;i<axles;i++)
                {
                    float y=axles==2?148+136*i:axles==3?143+(i==0?0:44+54*i):142+51*i;
                    Rim(side*65,y,18,40,border);
                    for(int k=0;k<4;k++)Bar(side*65,y-11+k*7,10,2,plotLine);
                }
            }
            var owner=mine.Role;
            void SeatLamp(int x,VehicleSeat place,string label)
            {
                bool here=owner==place;
                var shade=here?phosphor:Crewed(mine.Unit,place)?deckOrange:deckGrey;
                Rim(x,143,26,28,shade);
                if(here)Bar(x,143,21,23,shade);
                CenterAt(cx+x,143,24,label,here?deckInk:shade,14);
            }
            SeatLamp(gun?-32:0,VehicleSeat.Driver,"D");
            if(gun)
            {
                SeatLamp(0,VehicleSeat.Commander,"C");SeatLamp(32,VehicleSeat.Gunner,"G");
            }
            if(carrier)
            {
                Rim(0,278,96,79,border);
                int cols=s.Seats>12?4:3;
                int rows=Mathf.Max(1,Mathf.CeilToInt(s.Seats/(float)cols));
                for(int j=0;j<s.Seats;j++)
                {
                    float px=(j%cols-(cols-1)*.5f)*(76f/cols);
                    float py=278+(j/cols-(rows-1)*.5f)*(64f/rows);
                    Bar(px,py,54f/cols,41f/rows,s.Riders>j?deckGreen:plotLine);
                }
                Bar(0,329+13*s.Ramp,96,6,s.Interlock?deckOrange:phosphor);
            }
            else if(s.Sensor||s.Role=="RADAR"||s.Role=="FIRE CONTROL")
            {
                var color=s.Scanning?phosphor:deckGrey;
                for(int j=1;j<=3;j++)Circle(0,276,j*12,color);
                Bar(0,276,88,2,plotLine);Bar(0,276,2,87,plotLine);
                Bar(0,276,6,6,color);
            }
            else if(!gun)
            {
                Rim(0,238,93,145,border);
                if(s.Role=="TANKER")
                {
                    Circle(0,198,20,border);Circle(0,275,20,border);
                    for(int j=0;j<3;j++)Bar(0,228+j*9,88,3,plotLine);
                }
                else for(int i=0;i<6;i++)Bar(0,181+i*22,81,12,wash);
            }
            else
            {
                for(int j=0;j<6;j++)Bar(0,264+j*8,83,4,plotLine);
            }
            if(gun)
            {
                Circle(0,cy,32,border);Circle(0,cy,18,phosphor,12);
                Bar(0,cy,9,9,deckGreen);
                float bore=Heading(muzzle.forward);
                Needle(new Vector2(cx,cy),Mathf.DeltaAngle(Heading(mine.Unit.transform.forward),bore),94,5,deckGreen);
                CenterAt(cx-122,207,75,"BORE",deckGrey,13);
                CenterAt(cx-122,230,75,Bearing(bore),phosphor,17);
            }
            CenterAt(cx+122,207,76,"DRIVE",deckGrey,13);
            CenterAt(cx+122,230,81,mine.ParkBrake?"PARK":mine.Manual?"MAN":CanRoute?"AI":"CREW",
                mine.ParkBrake?deckOrange:phosphor,16);
            CenterAt(cx,365,320,carrier?s.Riders+"   /   "+s.Seats+"     "+s.Transfer:
                gun?TurretOwner():s.Role+"    /    "+Speed(mine).ToString("0")+" KM/H",plotText,16);
        }

        static readonly int[] sideSigns={-1,1};
    }
}
