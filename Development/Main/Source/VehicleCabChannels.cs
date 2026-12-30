using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // A service panel, a driver, a three-channel store selector or a
        // mechanical travelling quadrant. The four control rigs are shared
        // across the fleet. Only the occupied seat has a live instance.
        enum CabFitting { Standard, Driver, Selectors, Quadrant }
        const int BankKeys=24,Quadrant=27;
        static Vector3 BankRack=>new Vector3(.540f,.012f,.724f);
        static Quaternion BankYaw=>Quaternion.Euler(0,29,0);
        static Quaternion BankAngle=>Quaternion.Inverse(faceTilt)*BankYaw;
        static Vector3 BankKey(int row)=>new Vector3(-.087f,.082f*(1-row),-.071f);
        static Quaternion QuadrantAngle=>Quaternion.Inverse(faceTilt)*Quaternion.Euler(0,7,0);
        static Vector3 ExtraPivot(int i)
        {
            if(i<Quadrant)return Quaternion.Inverse(faceTilt)*(BankRack-faceOrigin+BankYaw*BankKey(i-BankKeys));
            return Quaternion.Inverse(faceTilt)*(new Vector3(.547f,.012f,.702f)-faceOrigin)+
                QuadrantAngle*new Vector3(-.018f,.040f,-.101f);
        }

        static void BuildExtraControl(MeshBuild b,int i,CabFitting fitting)
        {
            var p=ExtraPivot(i);
            if(i==Quadrant)
            {
                if(fitting!=CabFitting.Quadrant)return;
                b.Box(p+QuadrantAngle*new Vector3(0,.036f,0),new Vector3(.004f,.055f,.004f),14,QuadrantAngle);
                b.Box(p+QuadrantAngle*new Vector3(0,.059f,-.002f),new Vector3(.006f,.012f,.003f),8,QuadrantAngle);
                return;
            }
            if(fitting!=CabFitting.Selectors)return;
            int first=b.vertices.Count;
            b.BevelBox(new Vector3(0,0,.011f),new Vector3(.043f,.051f,.024f),2,.005f);
            b.BevelBox(new Vector3(0,0,-.0002f),new Vector3(.036f,.043f,.006f),10,.002f);
            b.BevelBox(new Vector3(0,0,-.003f),new Vector3(.031f,.037f,.002f),2,.001f);
            for(int j=0;j<3;j++)
            {
                float y=(j-1)*.0085f;
                b.Box(new Vector3(0,y,-.0045f),new Vector3(.019f,.0029f,.002f),j==1?14:1);
            }
            for(int n=first;n<b.vertices.Count;n++)b.vertices[n]=p+BankAngle*b.vertices[n];
        }

        sealed partial class CabFrame
        {
            internal CabFitting Fitting=>role==VehicleSeat.Driver?CabFitting.Driver:
                Equipment==Outfit.Gun?CabFitting.Quadrant:
                Equipment==Outfit.Standard?CabFitting.Selectors:CabFitting.Standard;

            // Three hard-mounted electroluminescent windows on a common
            // carrier. The stamped dividers separate the actual channel rows.
            void ChannelBlock()
            {
                int start=b.vertices.Count;
                bool legacy=series==CabSeries.Type12||series==CabSeries.SixWheel||series==CabSeries.Patrol;
                bool tracked=series==CabSeries.Linebreaker;
                int body=legacy?1:tracked?Fascia:10;
                Plate(0,0,.043f,.268f,.330f,.124f,Fascia,.011f);
                Plate(0,0,-.015f,.262f,.320f,.032f,15,.010f);
                Plate(0,0,-.026f,.257f,.315f,.026f,body,.007f);
                Plate(.026f,0,-.040f,.174f,.244f,.010f,2,.003f);
                Plate(.026f,0,-.045f,.166f,.238f,.005f,15,.0015f);
                for(int s=-1;s<=1;s+=2)
                {
                    Plate(.026f,.041f*s,-.048f,.170f,.012f,.010f,body,.001f);
                    Plate(.026f,.123f*s,-.046f,.178f,.009f,.018f,1,.002f);
                    for(int t=-1;t<=1;t+=2)
                    {
                        Plate(.113f*s,.139f*t,-.041f,.029f,.038f,.017f,2,.004f);
                        Bolt(.113f*s,.139f*t,-.050f,.007f);
                    }
                    if(legacy)
                    {
                        Plate(.128f*s,0,-.035f,.008f,.252f,.018f,1,.001f);
                        for(int j=-7;j<=7;j++)
                            Panel(.128f*s,j*.016f,-.045f,.0085f,.007f,.009f,10);
                    }
                    else
                    {
                        var basePos=P(.124f*s,0,-.043f);
                        Rail(basePos-P(0,.112f,0),basePos+P(0,.112f,0),.006f,15);
                        for(int k=-1;k<=1;k+=2)
                            Rail(basePos+P(0,k*.105f,0),basePos+P(0,k*.122f,0),.0085f,10);
                    }
                }
                Plate(0,.140f,-.039f,.186f,.021f,.005f,2,.001f);
                Engrave(legacy?"STORE SELECT":tracked?"WEAPON BUS":"ARMAMENT",0,.140f,-.042f,.012f);
                for(int i=0;i<3;i++)
                {
                    var p=BankKey(i);
                    Plate(p.x,p.y,-.042f,.055f,.064f,.012f,1,.003f);
                    Plate(p.x,p.y,-.048f,.048f,.057f,.009f,15,.003f);
                    for(int t=-1;t<=1;t+=2)
                        Plate(p.x,p.y+.033f*t,-.050f,.052f,.005f,.023f,body,.001f);
                    if(legacy)
                    {
                        // Removable retaining bars on the older installation.
                        Plate(.026f,p.y+.033f,-.051f,.163f,.004f,.008f,10,.001f);
                        Plate(.026f,p.y-.033f,-.051f,.163f,.004f,.008f,10,.001f);
                    }
                }
                Plate(0,-.141f,-.039f,.182f,.020f,.007f,1,.001f);
                for(int j=-7;j<=7;j++)Panel(j*.0115f,-.141f,-.043f,.0065f,.012f,.003f,15);
                var center=BankRack;var tilt=BankYaw;
                for(int n=start;n<b.vertices.Count;n++)b.vertices[n]=center+tilt*b.vertices[n];
                // Two protected cable entries on the rear of the unit.
                for(int n=0;n<2;n++)
                {
                    var socket=BankRack+BankYaw*P(.052f+.037f*n,.164f,.018f);
                    Rail(socket,socket+P(0,.020f,0),.014f,10);
                    Cable(socket+P(0,.019f,0),P(.674f,.261f,.633f),
                        P(.813f,.152f,.541f+n*.04f),.009f,n==0?2:15);
                }
            }
        }

        sealed partial class CabTerminal
        {
            // A gunner selects the numbered mounted channel. The commander's
            // mirrored controls are inspection-only whenever a gunner owns it.
            // No private counts are inferred from the commander's remote pose.
            const int BankMore=-1,BankList=-2,BankOptic=-3,BankMode=-4,BankHull=-5;
            readonly int[] displayed={BankList,BankList,BankList};
            readonly CabLCD bank;
            readonly bool quadrant;
            int block;
            float nextBank;
            int priorSlot=-1;
            bool priorAuthority;

            int Slot(int row)
            {
                int count=mine.Mounts.Length;
                if(count>3)
                {
                    if(row==2)return BankMore;
                    row+=block*2;
                    return row<count?row:BankList;
                }
                if(row<count)return row;
                if(row==2)return ManualStation?BankMode:BankList;
                return mine.Weapons&&CurrentMount?.Muzzle?BankOptic:BankHull;
            }

            void TickBank(bool live,Camera eye,float now)
            {
                if(quadrant)
                {
                    // The seven-degree starboard tray and this shaft share
                    // one bearing. The arm is independent of head movement.
                    var axis=DisplayAxis(FeedSeat(mine));
                    float elev=axis.sqrMagnitude>.5f?Elevation(axis):0;
                    var needle=cabParts[Quadrant];
                    var rotation=Quaternion.AngleAxis(-Mathf.Clamp(elev,-75,75),QuadrantAngle*Vector3.forward);
                    if(Quaternion.Angle(needle.localRotation,rotation)>.035f)needle.localRotation=rotation;
                }
                if(bank==null)return;
                if(!bank.Illuminate(eye,live&&transition<.80f)){nextBank=0;return;}
                if(now<nextBank&&priorSlot==mine.Input.Weapon&&priorAuthority==mine.Weapons)return;
                var gun=FeedSeat(mine);
                if(priorSlot!=mine.Input.Weapon&&mine.Mounts.Length>3)block=mine.Input.Weapon/2;
                priorSlot=mine.Input.Weapon;priorAuthority=mine.Weapons;
                bank.Begin(black);
                for(int row=0;row<3;row++)
                {
                    int item=displayed[row]=Slot(row);
                    float y=72+row*164;
                    bool on=item>=0&&item==gun.Input.Weapon&&gun.Weapons;
                    bool hot=hover==row+6||press==row+6;
                    bool writable=mine.Weapons&&gun==mine;
                    var plot=bank.Plot;
                    var tint=hot?chalk:on?screenGreen:grey;
                    plot.RectAt(0,y-58,316,116,hot?rule:on?faint:window);
                    if(item<0)
                    {
                        string action=item switch
                        {
                            BankMore=>"NEXT BANK",BankMode=>"TURRET",BankHull=>"CHASSIS",
                            BankOptic=>"OBSERVATION",_=>"INVENTORY"
                        };
                        string value=item switch
                        {
                            BankMore=>(block+1)+" / "+((mine.Mounts.Length+1)/2),
                            BankMode=>mine.Input.AutoGun?"SET MANUAL":"SET AUTO",
                            BankHull=>"HULL STATUS",BankOptic=>"ENTER SIGHT",_=>"VIEW STORES"
                        };
                        plot.RectAt(2,y-54,5,108,rule);
                        bank.Label(20,y-21,277,action,24,grey,L);
                        bank.Label(20,y+19,277,value,28,chalk,L);
                        continue;
                    }
                    var mount=mine.Mounts[item];
                    var w=mount.Weapon;
                    string amount;
                    int total=0;
                    bool sync=on&&writable&&SupplyCurrent;
                    if(!w)amount="OFFLINE";
                    else if(w is Laser)amount=sync?LaserState(mine):"BEAM";
                    else if(!writable)amount=on?"GUNNER":"INSPECT";
                    else
                    {
                        total=sync?mine.Loaded+mine.Reserve:w.GetAmmoTotal();
                        int loaded=sync?mine.Loaded:w.GetAmmoLoaded();
                        amount=loaded+" / "+Mathf.Max(0,total-loaded);
                    }
                    float charge=w&&writable&&w is not Laser?Mathf.Clamp01((float)total/Mathf.Max(1,w.GetFullAmmo())):0;
                    string note=on?Mode(gun):"";
                    if(on&&ReloadProgress(gun,out float fraction,out float seconds))
                    {charge=fraction;note=CycleLabel(seconds);tint=amber;}
                    if(!w||writable&&w is not Laser&&total<=0)tint=amber;
                    plot.RectAt(1,y-53,6,106,on?tint:rule);
                    plot.RectAt(15,y-44,40,37,on?tint:rule);
                    bank.Label(15,y-26,40,(item+1).ToString("00"),23,on?black:chalk);
                    bank.Label(64,y-26,238,mount.Label,25,on?chalk:grey,L);
                    bank.Label(17,y+14,171,amount,30,tint,L);
                    bank.Label(188,y+14,112,note,22,tint,R);
                    if(w&&writable&&w is not Laser)
                    {
                        plot.RectAt(17,y+39,282,7,rule);
                        plot.RectAt(17,y+39,282*charge,7,tint);
                    }
                }
                bank.End();nextBank=now+.145f;
            }

            int BankIndex(UnityEngine.Ray ray)
            {
                var inv=Quaternion.Inverse(BankYaw);
                var from=inv*(desk.transform.InverseTransformPoint(ray.origin)-BankRack);
                var axis=inv*desk.transform.InverseTransformDirection(ray.direction);
                if(axis.z<.08f||from.z>=BankKey(0).z)return -1;
                var at=from+axis*((BankKey(0).z-from.z)/axis.z);
                for(int row=0;row<3;row++)
                {
                    var delta=at-BankKey(row);
                    if(Mathf.Abs(delta.x)<.026f&&Mathf.Abs(delta.y)<.029f)return row+6;
                }
                return -1;
            }

            void PressBank(int row)
            {
                if(bank==null||!bank.On)return;
                int slot=Slot(row);
                nextBank=nextPanel=0;
                if(Pending||slot!=displayed[row]||priorAuthority!=mine.Weapons)
                {Deny("Store assignment changed.");return;}
                if(slot==BankMore)
                {block=(block+1)%((mine.Mounts.Length+1)/2);CabCue();return;}
                if(ProgramActive){Deny("Complete or stop the active programme.");return;}
                if(slot==BankMode){ToggleWeapons();return;}
                if(slot==BankHull){Main(0);return;}
                if(slot==BankOptic){EnterOptic();return;}
                if(slot==BankList||!mine.Weapons||slot==mine.Input.Weapon||LaserStation(mine))
                {
                    if(Main(2,"STORES")&&slot>=0)rosterPage=slot;
                    return;
                }
                if(!mine.Mounts[slot].Weapon){Deny("Store offline.");return;}
                SwitchMount(slot);
            }
        }
    }
}
