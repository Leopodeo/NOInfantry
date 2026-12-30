using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Each assembly has one mechanical datum for the glass, gasket, key
        // wells, moving caps and pick ray. Values in metres, origin at the eye.
        const int TaskKeys=18,DriveKeys=22;
        const float ScopeGlassZ=-.0445f,ScopeKeyZ=-.0635f,ScopeMiddle=.024f;
        const float PodX=.413f,PodY=.026f,PodGlassZ=-.0048f,PodKeyZ=-.019f;
        static Vector3 ScopeRack=>new Vector3(-.541f,.012f,.724f);
        static Quaternion ScopeAngle=>Quaternion.Euler(0,-29,0);
        static Quaternion KeyAngle=>Quaternion.Inverse(faceTilt)*ScopeAngle;
        static Vector3 ScopeKey(int i)=>new Vector3((i-1.5f)*.057f,-.119f,ScopeKeyZ);
        static Vector3 DriveKey(int i)=>new Vector3(PodX+(i-.5f)*.042f,-.024f,PodKeyZ);
        static Vector3 TaskPivot(int i)=>i>=DriveKeys?DriveKey(i-DriveKeys):
            Quaternion.Inverse(faceTilt)*(ScopeRack-faceOrigin+ScopeAngle*ScopeKey(i-TaskKeys));

        // Part of the existing single skinned hardware mesh. A pin, a deep
        // key skirt and a softer, knurled inset are visible at grazing angles.
        static void BuildTaskKey(MeshBuild b,int i,bool driver)
        {
            bool small=i>=DriveKeys;
            if(driver&&!small)return;
            var at=TaskPivot(i);
            var tilt=small?Quaternion.identity:KeyAngle;
            int first=b.vertices.Count;
            float w=small?.033f:.045f,h=small?.024f:.031f;
            b.BevelBox(new Vector3(0,0,.009f),new Vector3(w,h,.017f),2,.0033f);
            b.BevelBox(new Vector3(0,0,.0007f),new Vector3(w-.006f,h-.005f,.0047f),10,.002f);
            b.BevelBox(new Vector3(0,0,-.0016f),new Vector3(w-.010f,h-.009f,.0018f),2,.0007f);
            for(int j=0;j<2;j++)
            {
                b.Box(new Vector3(0,-h*(.12f+.105f*j),-.00265f),new Vector3(w*.51f,.00125f,.0009f),1);
                var turn=Quaternion.AngleAxis(j==0?31:-31,Vector3.forward);
                b.Box(new Vector3(j==0?-.0031f:.0031f,h*.117f,-.0028f),new Vector3(.0081f,.002f,.0009f),
                    small&&i==DriveKeys?8:14,turn);
            }
            for(int n=first;n<b.vertices.Count;n++)b.vertices[n]=at+tilt*b.vertices[n];
        }

        sealed partial class CabFrame
        {
            // Single-line legends cut into the same textured surfaces as the
            // case. They need no extra material, canvas, font or render pass.
            void Engrave(string label,float x,float y,float z,float height,int finish=14)
            {
                float pitch=height*.91f;
                x-=pitch*(label.Length-1)*.5f;
                foreach(char ch in label)
                {
                    string strokes=ch switch
                    {
                        'A'=>"MDBFO GI",'B'=>"MABFHG HILNM",'C'=>"CBDJNO",
                        'D'=>"MABFLNM",'E'=>"CAMO GI",'F'=>"CAM GI",
                        'G'=>"CBDJNOIH",'H'=>"AM CO GI",'I'=>"AC BN MO",
                        'J'=>"CLNMJ",'K'=>"AM CGO",'L'=>"AMO",'M'=>"MAHCO",
                        'N'=>"MAOC",'O'=>"BDJNLFB",'P'=>"MABFHG",
                        'Q'=>"BDJNLFB HO",'R'=>"MABFHG HO",'S'=>"CBDGILNM",
                        'T'=>"AC BN",'U'=>"AJNLC",'V'=>"ANC",'W'=>"AMHOC",
                        'X'=>"AO CM",'Y'=>"AHC HN",'Z'=>"ACMO",'-'=>"GI",
                        '/'=>"MC",_=>string.Empty
                    };
                    bool begin=true;
                    float a=0,c=0;
                    foreach(char vertex in strokes)
                    {
                        if(vertex==' '){begin=true;continue;}
                        int index=vertex-'A';
                        float u=x+(index%3-1)*height*.287f,v=y+(.5f-index/3*.25f)*height;
                        if(!begin)Inlay(a,c,u,v,z,height*.14f,finish);
                        a=u;c=v;begin=false;
                    }
                    x+=pitch;
                }
            }

            // Shock-isolated instrument on the port sight rail. The rear leg
            // terminates at the armoured bulkhead; even the deepest inboard
            // corner stops short of the optic keypad and its perspective cone.
            void MissionCase()
            {
                int start=b.vertices.Count;
                bool air=Equipment is Outfit.Optical or Outfit.Search or Outfit.Director or
                    Outfit.Feed or Outfit.Cooling or Outfit.Array;
                bool fire=Equipment is Outfit.Gun or Outfit.Rockets or Outfit.Link;
                int rim=series==CabSeries.Type12?1:10;
                int paint=air?7:fire?8:14;
                Plate(0,0,.045f,.267f,.329f,.123f,Fascia,.010f);
                Plate(0,0,-.012f,.266f,.320f,.033f,15,.010f);
                Plate(0,0,-.026f,.262f,.318f,.024f,rim,.008f);
                Plate(0,.023f,-.038f,.245f,.240f,.008f,2,.003f);
                Plate(0,ScopeMiddle,-.042f,.236f,.229f,.003f,15,.001f);
                // Sunshield, tapered cheeks, vibration boots and captive bolts.
                Plate(0,.146f,-.053f,.257f,.012f,.044f,2,.003f);
                Plate(0,.151f,-.057f,.205f,.004f,.035f,Fascia,.0013f);
                for(int s=-1;s<=1;s+=2)
                {
                    Plate(.123f*s,.023f,-.042f,.010f,.228f,.015f,1);
                    Plate(.117f*s,.025f,-.042f,.003f,.226f,.006f,15,.0005f);
                    Plate(.125f*s,.121f,-.049f,.011f,.057f,.024f,2,.003f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        Plate(.122f*s,.139f*j,-.036f,.026f,.043f,.020f,2,.004f);
                        Bolt(.122f*s,.140f*j,-.047f,.007f);
                        Disk(.122f*s,.140f*j,-.0485f,.0033f,.0006f,6,6);
                    }
                    for(int j=0;j<(fire?4:6);j++)
                        Panel(.132f*s,.073f-j*.022f,.016f,.009f,.010f,.073f,2);
                }
                Plate(0,-.116f,-.041f,.234f,.052f,.012f,2,.002f);
                for(int i=0;i<4;i++)
                {
                    var p=ScopeKey(i);
                    Plate(p.x,p.y,-.047f,.051f,.038f,.006f,15,.001f);
                    Plate(p.x,p.y+.024f,-.047f,.016f,.0025f,.0014f,i==0?paint:14,0);
                    if(i==0)continue;
                    Plate(p.x-.0285f,p.y,-.047f,.004f,.037f,.022f,10,.001f);
                }
                // Inset identification strip with an oblique caution band.
                Plate(0,-.149f,-.039f,.207f,.015f,.004f,2,.0014f);
                string task=air?"AIR PICTURE":fire?"FIRE DATA":Turret?"GUN CONTROL":"MISSION DATA";
                Engrave(task,0,-.149f,-.0415f,.0085f);
                for(int s=-1;s<=1;s+=2)
                {
                    Bolt(.096f*s,-.149f,-.041f,.004f);
                    for(int j=0;j<3;j++)
                    {
                        float x=(.069f+j*.005f)*s;
                        Inlay(x,-.1527f,x+.003f,-.1453f,-.0416f,.0026f,paint);
                    }
                }
                var center=ScopeRack;var tilt=ScopeAngle;
                for(int n=start;n<b.vertices.Count;n++)b.vertices[n]=center+tilt*b.vertices[n];

                // A rubber-sheathed lead and its strain relief are attached
                // behind the hood, never draped across either display.
                var jack=ScopeRack+ScopeAngle*P(-.080f,.164f,.042f);
                Rail(jack,jack+P(0,.024f,0),.014f,10);
                Cable(jack+P(0,.018f,0),P(-.607f,.288f,.617f),P(-.736f,.172f,.530f),.008f,15);
                for(int j=0;j<3;j++)Rail(jack+P(0,.005f*j+.012f,0),jack+P(0,.005f*j+.015f,0),.015f,2);
                Rail(P(-.736f,.172f,.530f),P(-.826f,.172f,.530f),.014f,1);
            }

            // A common drive repeater below the right sight rail. Its keyboard
            // is above the arc swept by either the driver's wheel or handgrip.
            void MobilityCase()
            {
                Plate(PodX,PodY,-.00025f,.088f,.063f,.0063f,15,.0019f);
                Plate(PodX,PodY,-.003f,.084f,.059f,.0016f,1,.0006f);
                Plate(PodX,PodY+.032f,-.003f,.088f,.004f,.016f,2,.001f);
                Plate(PodX,-.024f,-.001f,.085f,.035f,.008f,15,.002f);
                for(int j=0;j<2;j++)
                {
                    var p=DriveKey(j);
                    Plate(p.x,p.y,-.005f,.037f,.027f,.004f,1,.001f);
                    Plate(p.x,-.0083f,-.005f,.015f,.0023f,.002f,j==0?8:14,0);
                }
                for(int j=-1;j<=1;j++)Plate(PodX+j*.042f,-.024f,-.005f,.004f,.033f,.021f,2,.001f);
                // High on the case, clear of the commander's right grip.
                Plate(PodX,.073f,.011f,.069f,.017f,.024f,2,.002f);
                Engrave("DRIVE",PodX,.073f,-.00165f,.0105f);
                for(int n=-4;n<=4;n++)
                    Plate(PodX+n*.008f,-.055f,.002f,.004f,.013f,.004f,15,.0005f);
            }
        }
    }
}
