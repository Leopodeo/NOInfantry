using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        const float GripX=.301f,GripY=-.083f,GripZ=-.1407f;
        static Vector3 GripThumb(int side)=>new(side*.288f,-.056f,-.155f);

        // Drivers have pedals. At the weapon station the same two channels
        // animate the guarded switches, leaving the skin and draw count intact.
        static Vector3 ActuatorPivot(int i,bool driver)=>
            !driver&&(i==14||i==15)?GripThumb(i==14?-1:1):CabPivot(i);

        static void GripCap(MeshBuild b,int i)
        {
            Vector3 p=ActuatorPivot(i,false),axis=Vector3.forward;
            b.Cylinder(p+axis*.0064f,p+axis*.002f,.008f,10,14);
            b.Cylinder(p+axis*.002f,p,.0065f,i==14?7:8,14);
        }

        sealed partial class CabTerminal
        {
            readonly CabLCD grips;
            readonly float[] switchesDown=new float[2];
            int gripMask=-1;
            float lastChannel=-1;

            static int GripIndex(UnityEngine.Ray ray)
            {
                var origin=face.InverseTransformPoint(ray.origin);
                var dir=face.InverseTransformDirection(ray.direction);
                if(dir.z<.08f)return -1;
                float t=(GripThumb(1).z-origin.z)/dir.z;
                if(t<=0)return -1;
                var hit=origin+dir*t;
                int side=hit.x>0?1:-1;
                return (hit-GripThumb(side)).sqrMagnitude<.016f*.016f?(side<0?12:13):-1;
            }

            // One transparent world canvas for both engraved windows. The
            // gap between the grips never paints over the lower console.
            void TickGrips(bool live,Camera eye)
            {
                if(grips==null)return;
                int mask=lens?.Thermal==true?4:0;
                for(int n=0;n<2;n++)
                {
                    bool down=press==12+n,over=hover==12+n;
                    float target=down?.0035f:over?.0009f:0;
                    if(over||down)mask|=1<<n;
                    if(switchesDown[n]==target)continue;
                    float rate=down?.16f:.055f;
                    switchesDown[n]=Mathf.MoveTowards(switchesDown[n],target,Time.unscaledDeltaTime*rate);
                    cabParts[n+14].localPosition=GripThumb(n*2-1)+Vector3.forward*switchesDown[n];
                }
                if(!grips.Illuminate(eye,live&&transition<.80f)){gripMask=-1;return;}
                if(mask==gripMask)return;
                gripMask=mask;
                grips.Begin(default);
                for(int n=0;n<2;n++)
                {
                    float x=660+(2*n-1)*GripX*2000-44;
                    Color32 tint=n==0?screenGreen:amber;
                    bool lit=(mask&(1<<n))!=0;
                    grips.Plot.RectAt(x,2,88,28,lit?tint:black);
                    grips.Label(x,16,88,n==0?((mask&4)==0?"IR":"DAY"):"SIGHT",22,lit?black:tint);
                }
                grips.End();
            }

            void PressGrip(int index)
            {
                if(grips==null||!grips.On||!reaching||lens==null||Pending||!inside||peeking)return;
                if(index==13)
                {
                    if(ProgramActive){Deny("Sight unavailable while this station is busy.");return;}
                    EnterOptic();
                    return;
                }
                if(Time.unscaledTime-lastChannel<.20f)return;
                if(monitor==null||!monitor.SelectBore()){Deny("Switch on the sight display first.");return;}
                lastChannel=Time.unscaledTime;
                SensorKey(6);
            }

            // The scope control is a view change only. Apply the same trigger
            // interlock as entering the station, including the 200 ms debounce.
            // A held click stays latched until the player releases it.
            static void EnterOptic()
            {
                if(lens==null||Pending||mine.Role==VehicleSeat.Driver)return;
                lastSeat=Time.unscaledTime;
                ChooseView(Sensor);
            }
        }
    }
}
