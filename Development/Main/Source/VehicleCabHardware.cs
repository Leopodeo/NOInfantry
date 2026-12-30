using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // All controls share one mesh and the same sight plane as the display.
        // Six keys per side, then the parking brake and turret mode selectors.
        // The driver also gets independently sprung brake and accelerator pedals.
        const int KeyCount=12,ControlCount=30;
        static readonly Transform[] cabParts=new Transform[ControlCount];
        static readonly float[] cabDown=new float[KeyCount];
        static readonly Mesh[] cabSwitches=new Mesh[4];
        static int cabHover=-1,cabPressed=-1;
        static float releaseKey;
        // A fixed pivot and compact grips keep the whole glass clear at full
        // steering lock from both the driver's seat and the focused console.
        static readonly Vector3 CabWheelCenter=new Vector3(0,-.280f,-.109f);
        static Vector3 CabPivot(int i)=>i<KeyCount?
            new Vector3(i<6?-.229f:.229f,.08f-.032f*(i%6),-.036f):
            i<14?new Vector3(i==12?-.147f:.147f,-.1185f,-.009f):
            i<16?Quaternion.Inverse(faceTilt)*(PedalPoint(i)-faceOrigin):
            i<18?new Vector3(i==16?-.302f:.302f,.023f,-.030f):i<BankKeys?TaskPivot(i):
            i<RoadKeys?ExtraPivot(i):RoadKey(i==RoadKeys?-1:1);
        static void CabFocus(int hardwareIndex)=>cabHover=hardwareIndex;
        static void CabPress(int hardwareIndex)
        {
            if((uint)hardwareIndex>=KeyCount)return;
            cabPressed=hardwareIndex;releaseKey=Time.unscaledTime+.098f;
        }
        static void CabPark()
        {
            System.Array.Clear(cabParts,0,cabParts.Length);
            System.Array.Clear(cabDown,0,cabDown.Length);
            cabHover=cabPressed=-1;releaseKey=0;
            terminal=null;
        }
        static void CabIndicators()
        {
            if(mine==null||!cabParts[0])return;
            CabCoating.ApplyReady();
            terminal?.Update();
            if(!console||!reaching&&transition<.90f)cabHover=-1;
            if(Time.unscaledTime>=releaseKey)cabPressed=-1;
            float dt=Mathf.Min(.08f,Time.unscaledDeltaTime);
            for(int i=0;i<KeyCount;i++)
            {
                float target=cabPressed==i?.0038f:cabHover==i?.0009f:0;
                if(cabDown[i]==target)continue;
                cabDown[i]=Mathf.MoveTowards(cabDown[i],target,dt*(target>0?.19f:.071f));
                cabParts[i].localPosition=CabPivot(i)+Vector3.forward*cabDown[i];
            }
            // The thumb tabs move about fixed hinge pins. Their state follows
            // the actual vehicle controls including gamepad and remote updates.
            for(int i=12;i<14;i++)
            {
                var t=cabParts[i];
                float angle=(i==12?mine.ParkBrake:mine.Input.AutoGun)?-28:28;
                var goal=Quaternion.AngleAxis(angle,Vector3.up);
                if(Quaternion.Angle(t.localRotation,goal)>.02f)
                    t.localRotation=Quaternion.RotateTowards(t.localRotation,goal,dt*482f);
            }
            for(int i=16;i<18;i++)
            {
                var t=cabParts[i];
                var setting=DialAngle(i);
                if(Quaternion.Angle(t.localRotation,setting)>.02f)
                    t.localRotation=Quaternion.RotateTowards(t.localRotation,setting,dt*760f);
            }
            if(wheel)
            {
                for(int i=14;i<16;i++)
                {
                    float demand=i==14?(mine.Input.Brake||mine.ParkBrake?1:0):Mathf.Abs(mine.Input.Throttle);
                    var pedal=cabParts[i];
                    var angle=Quaternion.AngleAxis(16f*Mathf.Clamp01(demand),Vector3.right);
                    if(Quaternion.Angle(pedal.localRotation,angle)>.02f)
                        pedal.localRotation=Quaternion.RotateTowards(pedal.localRotation,angle,dt*165f);
                }
            }
        }
        static Mesh CabControlMesh(CabFitting fitting)
        {
            int id=(int)fitting;
            bool driver=fitting==CabFitting.Driver;
            if(cabSwitches[id])return cabSwitches[id];
            var b=new MeshBuild();
            var end=new int[ControlCount];
            var bind=new Matrix4x4[ControlCount];
            for(int i=0;i<ControlCount;i++)
            {
                var p=ActuatorPivot(i,driver);
                Vector3 A(float x,float y,float z)=>p+new Vector3(x,y,z);
                if(i<KeyCount)
                {
                    float sign=i<6?1:-1;
                    b.BevelBox(A(0,0,.0056f),new Vector3(.0204f,.0235f,.0112f),2,.0027f);
                    b.BevelBox(A(0,0,.0015f),new Vector3(.017f,.020f,.0033f),10,.00145f);
                    // An inward-facing chevron follows the adjacent software
                    // legend. Twin ridges identify the end caps by touch.
                    for(int side=-1;side<=1;side+=2)
                        b.Box(A(.00045f*sign,.00176f*side,-.00039f),new Vector3(.0067f,.00126f,.00062f),
                            14,Quaternion.AngleAxis(-35*side*sign,Vector3.forward));
                    if(i%6==0||i%6==5)
                        for(int n=0;n<2;n++)
                            b.Box(A(-sign*(.0047f+n*.0017f),0,-.00038f),new Vector3(.00083f,.011f,.00065f),2);
                    // A tiny side lamp disappears as the plunger goes in.
                    b.Box(A(sign*.0126f,0,.0111f),new Vector3(.0028f,.010f,.0062f),7);
                }
                else if(i<14)
                {
                    b.Cylinder(A(0,-.0056f,0),A(0,.0056f,0),.005f,10,12);
                    b.BevelBox(A(0,0,-.008f),new Vector3(.009f,.0095f,.016f),10,.0012f);
                    b.BevelBox(A(0,0,-.0168f),new Vector3(.0125f,.0136f,.009f),2,.0014f);
                    b.BevelBox(A(0,0,-.0206f),new Vector3(.0108f,.0118f,.0032f),i==12?9:8,.0012f);
                    for(int j=-1;j<=1;j++)
                        b.Box(A(.0025f*j,0,-.0223f),new Vector3(.001f,.0078f,.0007f),2);
                }
                else if(i<16)
                {
                    if(driver)BuildPedal(b,i);else GripCap(b,i);
                }
                else if(i<18)b.Box(A(0,.011f,0),new Vector3(.0034f,.015f,.0014f),14);
                else if(i<BankKeys)BuildTaskKey(b,i,driver);
                else if(i<RoadKeys)BuildExtraControl(b,i,fitting);
                else if(driver)BuildRoadKey(b,i==RoadKeys?-1:1);
                end[i]=b.vertices.Count;
                bind[i]=Matrix4x4.Translate(-p);
            }
            var weights=new BoneWeight[b.vertices.Count];
            int next=0;
            for(int i=0;i<ControlCount;i++)while(next<end[i])
                weights[next++]=new BoneWeight{boneIndex0=i,weight0=1f};
            var mesh=VcsFieldWeapons.CloseMesh(b,"Cab tactile controls");
            mesh.bindposes=bind;mesh.boneWeights=weights;
            mesh.UploadMeshData(true);
            return cabSwitches[id]=mesh;
        }
        static void MountCabControls(Station l,CabFitting fitting)
        {
            CabPark();
            var go=new GameObject("Crew display / controls"){hideFlags=HideFlags.DontSave};
            go.transform.SetParent(face,false);
            for(int i=0;i<ControlCount;i++)
            {
                var part=new GameObject(i<12?(i<6?"L":"R")+(i%6+1):i==12?"Parking brake":i==13?"Turret mode":
                    i==14?(fitting==CabFitting.Driver?"Brake pedal":"Sight channel"):
                    i==15?(fitting==CabFitting.Driver?"Accelerator":"Sight entry"):i==16?"Backlight":
                    i==17?"Dome light":i<DriveKeys?"Mission key "+(i-TaskKeys+1):i==DriveKeys?"Reverse picture":
                    i==DriveKeys+1?"Drive functions":i==Quadrant?"Travelling quadrant":
                    i<RoadKeys?"Channel "+(i-BankKeys+1):i==RoadKeys?"Driver map":"Driver mission");
                part.transform.SetParent(go.transform,false);
                part.transform.localPosition=ActuatorPivot(i,fitting==CabFitting.Driver);
                if(i==12||i==13)part.transform.localRotation=Quaternion.AngleAxis(
                    (i==12?l.ParkBrake:l.Input.AutoGun)?-28:28,Vector3.up);
                if(i>=16&&i<18)part.transform.localRotation=DialAngle(i);
                cabParts[i]=part.transform;
            }
            var rig=go.AddComponent<SkinnedMeshRenderer>();
            rig.sharedMesh=CabControlMesh(fitting);
            rig.rootBone=go.transform;rig.bones=cabParts;
            rig.quality=SkinQuality.Bone1;rig.skinnedMotionVectors=false;
            var bounds=rig.sharedMesh.bounds;bounds.Expand(.18f);rig.localBounds=bounds;
            rig.sharedMaterial=CabMaterial;
            rig.shadowCastingMode=ShadowCastingMode.Off;
            rig.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        }

        // The dashboard and its mounting frame are one static mesh. The yoke
        // and the small group of physical switches move independently.
        sealed partial class CabFrame
        {
            readonly MeshBuild b=new MeshBuild();
            static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
            void Plate(float x,float y,float z,float w,float h,float d,int paint,float cut=.002f)
            {
                var point=P(x,y,z);var size=P(w,h,d);
                if(cut>0)b.BevelBox(point,size,paint,cut);else b.Box(point,size,paint);
            }
            void Disk(float x,float y,float z,float radius,float depth,int paint,int sides=12)
                =>b.Cylinder(P(x,y,z),P(x,y,z-depth),radius,paint,sides);
            void Bolt(float x,float y,float z,float r=.004f)
            {
                Disk(x,y,z+.0008f,r,.00125f,15);
                Disk(x,y,z-.0004f,r*.8f,.0009f,10);
                Disk(x,y,z-.00125f,r*.38f,.00028f,15,6);
            }
            void Cable(Vector3 from,Vector3 control,Vector3 to,float radius,int paint)
            {
                var prev=from;
                for(int n=1;n<=8;n++)
                {
                    float t=n*.125f,u=1-t;
                    var point=u*u*from+2*t*u*control+t*t*to;
                    b.Cylinder(prev,point,radius,paint,7);prev=point;
                }
            }

            void SwitchSymbol(int side)
            {
                float x=.108f*side;
                const float y=-.1185f,z=-.0166f;
                Disk(x,y,-.015f,.0078f,.0011f,15,20);
                Disk(x,y,-.0161f,.0062f,.00032f,12,24);
                Disk(x,y,-.01642f,.0053f,.0002f,2,24);
                if(side<0)
                {
                    Plate(x-.0016f,y,z,.00115f,.0073f,.0007f,14,0);
                    Plate(x+.00035f,y+.003f,z,.0043f,.0011f,.0007f,14,0);
                    Plate(x+.00035f,y-.0007f,z,.0043f,.0011f,.0007f,14,0);
                    Plate(x+.002f,y+.0012f,z,.0011f,.0047f,.0007f,14,0);
                    return;
                }
                for(int n=-1;n<=1;n+=2)
                {
                    Plate(x+n*.0053f,y,z,.0052f,.001f,.0007f,14,0);
                    Plate(x,y+n*.0053f,z,.001f,.0052f,.0007f,14,0);
                }
                Disk(x,y,z,.00095f,.0004f,14,10);
            }

            // Recessed active matrix behind a continuous gasket. The raised
            // key rails and lower selector gates stay off the active glass.
            void Display()
            {
                Plate(0,0,.033f,.491f,.273f,.086f,2,.014f);
                Plate(0,0,.005f,.483f,.264f,.030f,10,.006f);
                Plate(0,0,-.010f,.455f,.239f,.007f,2);
                Plate(0,0,-.0131f,.423f,.224f,.0032f,15,.0005f);
                Plate(0,0,-.01455f,faceSize.x,faceSize.y,.0009f,15,0);

                // Recessed hood carried by the two upper bumper shoes.
                Plate(0,.132f,.005f,.494f,.021f,.090f,2,.004f);
                Plate(0,.124f,-.028f,.423f,.009f,.044f,15,.002f);
                Plate(0,.137f,-.016f,.43f,.004f,.056f,1,.001f);
                Plate(0,.1175f,-.011f,.419f,.012f,.009f,2);
                Plate(0,-.119f,-.010f,.429f,.022f,.011f,2);
                Plate(0,-.1192f,-.0162f,.104f,.0118f,.0028f,15,.0009f);
                for(int j=0;j<10;j++)
                    Plate((j-4.5f)*.0094f,-.1192f,-.0179f,.007f,.0016f,.0013f,10,0);
                for(int side=-1;side<=1;side+=2)
                {
                    // Stepped glass seal, lateral key rail and grip ribbing.
                    float x=side*.229f;
                    Plate(side*.2085f,0,-.0149f,.0046f,.218f,.0029f,2,.0007f);
                    Plate(side*.2123f,0,-.0154f,.0023f,.217f,.003f,10,.00065f);
                    Plate(side*.226f,0,-.014f,.031f,.231f,.023f,2,.003f);
                    Plate(side*.244f,0,.014f,.012f,.230f,.079f,1,.003f);
                    for(int i=0;i<6;i++)
                    {
                        float y=.080f-i*.032f;
                        Plate(x,y,-.025f,.0234f,.027f,.004f,15,.0007f);
                        Plate(x-side*.0131f,y,-.0248f,.0035f,.014f,.0034f,15,.0007f);
                        if(i!=5)
                            Plate(x+side*.002f,y-.016f,-.026f,.020f,.002f,.0037f,10,0);
                    }
                    foreach(int edge in new[]{-1,1})
                    {
                        float y=.114f*edge;
                        Plate(side*.230f,y,.009f,.040f,.041f,.076f,2,.006f);
                        Plate(side*.234f,y,-.0275f,.024f,.026f,.008f,1,.002f);
                        Bolt(x,y,-.0316f,.0053f);
                        Plate(side*.221f,y,-.0291f,.005f,.0012f,.0013f,12,0);
                        for(int j=-1;j<=1;j++)
                            Plate(side*.243f,y+.0052f*j,-.032f,.006f,.0022f,.002f,2,0);
                    }
                    // Gated parking brake and turret-mode rockers. A neutral
                    // notch, index line and two end stops stay fixed.
                    SwitchSymbol(side);
                    float gate=side*.147f;
                    Plate(gate,-.1185f,-.016f,.050f,.0181f,.003f,10,.0007f);
                    Plate(gate,-.1185f,-.0175f,.038f,.0147f,.0027f,15,.0005f);
                    for(int edge=-1;edge<=1;edge+=2)
                    {
                        Plate(gate+.0216f*edge,-.1185f,-.021f,.0042f,.0165f,.011f,2,.0014f);
                        Plate(gate+.0216f*edge,-.1185f,-.0265f,.0016f,.0064f,.0006f,edge==1?7:6,0);
                    }
                    for(int j=0;j<2;j++)
                    {
                        float sx=side*(.063f+.133f*j);
                        Bolt(sx,-.118f,-.0156f,.0036f);
                    }
                    Plate(side*.083f,-.119f,-.0159f,.023f,.009f,.0025f,15,.0005f);
                    for(int j=-1;j<=1;j++)
                        Plate(side*.083f+j*.0063f,-.119f,-.0171f,.0039f,.0041f,.0013f,j==0?7:10,0);
                }
            }
            void Dial(int side)
            {
                float x=.302f*side;
                const float y=.023f;
                Plate(x,y,.017f,.093f,.091f,.016f,2,.004f);
                Plate(x,y-.052f,.015f,.081f,.014f,.014f,1,.001f);
                Engrave(side<0?"DISPLAY":"CABIN",x,y-.052f,.0074f,.0095f);
                Disk(x,y,.010f,.040f,.004f,15,32);
                for(int n=-6;n<=6;n++)
                {
                    var q=Quaternion.AngleAxis(n*19f,Vector3.forward);
                    b.Box(P(x,y,.0058f)+q*P(0,.034f,0),P(n%3==0?.0021f:.00135f,
                        n%3==0?.0061f:.0038f,.0012f),n==6?8:6,q);
                }
                Disk(x,y,.007f,.026f,.008f,10,20);
                Disk(x,y,0,.023f,.027f,2,24);
                Disk(x,y,-.027f,.019f,.0025f,1,20);
                for(int i=0;i<16;i++)
                {
                    var q=Quaternion.AngleAxis(i*22.5f,Vector3.forward);
                    b.Box(P(x,y,-.013f)+q*P(0,.023f,0),P(.0028f,.0026f,.023f),15,q);
                }
                for(int n=0;n<3;n++)
                {
                    float tx=x+(n-1)*.025f;
                    Plate(tx,-.057f,.014f,.022f,.037f,.022f,15);
                    Plate(tx,-.057f,.001f,.017f,.03f,.009f,2,.0016f);
                    Plate(tx,-.050f,-.0046f,.010f,.004f,.003f,n==1?7:10,.00065f);
                    for(int j=0;j<2;j++)Plate(tx,-.063f-j*.003f,-.004f,.011f,.001f,.002f,6,0);
                }
            }
            void Auxiliary(int side,bool driver)
            {
                float x=.413f*side;
                Plate(x,-.004f,.019f,.103f,.15f,.027f,10,.004f);
                Plate(x,-.004f,.007f,.094f,.139f,.008f,2,.002f);
                for(int n=-1;n<=1;n+=2)
                {
                    Bolt(x+n*.041f,.058f,.003f);
                    Bolt(x+n*.041f,-.065f,.003f);
                }
                if(side==-1)
                {
                    if(LeftPanel(x))return;
                    // Louvered radio panel with strain relief and a short loom.
                    Plate(x,.018f,.002f,.074f,.069f,.006f,15,.0015f);
                    for(int i=0;i<8;i++)
                        b.Box(P(x,-.009f+i*.0077f,-.002f),P(.067f,.0035f,.008f),1,Quaternion.Euler(-22,0,0));
                    Disk(x,-.045f,.004f,.019f,.010f,10,16);
                    Disk(x,-.045f,-.006f,.014f,.012f,2,14);
                    Disk(x,-.045f,-.018f,.010f,.012f,15,12);
                    TerminateLoom(P(x,-.045f,-.03f),P(x,-.203f,-.15f),-.352f,.006f);
                    return;
                }
                MobilityCase();
            }
            void Support(int side)
            {
                float x=.506f*side;
                Plate(x,-.012f,.042f,.063f,.232f,.048f,2,.006f);
                for(int edge=-1;edge<=1;edge+=2)
                {
                    float y=-.015f+.081f*edge;
                    Plate(x,y,.014f,.048f,.044f,.017f,10,.003f);
                    Bolt(x+side*.014f,y,.005f);
                    var a=P(x,y,.011f);var c=P(x,y*.92f,-.044f);
                    b.Cylinder(a,c,.012f,1,12);
                }
                var bottom=P(x,-.091f,-.043f);var top=P(x,.062f,-.043f);
                b.Cylinder(bottom,top,.0135f,2,16);
                b.Cylinder(bottom+Vector3.up*.016f,top-Vector3.up*.016f,.0161f,15,16);
            }
            void Grip(int side)
            {
                float x=.287f*side;
                var basePoint=P(x,-.193f,-.056f);
                var palm=P(x+.017f*side,-.125f,-.117f);
                b.Cylinder(P(x,-.166f,.062f),basePoint,.032f,1,16);
                b.Cylinder(basePoint,palm,.023f,10,14);
                b.Cylinder(palm-P(0,.026f,0),palm+P(0,.065f,0),.023f,2,16);
                for(int n=0;n<5;n++)
                {
                    float y=.015f*n-.018f;
                    b.Cylinder(palm+P(0,y,0),palm+P(0,y+.004f,0),.024f,15,16);
                }
                // Canted palm swell, tactile top hat, mould parting seam,
                // guarded trigger and cloth gaiter at the control column.
                for(int n=0;n<4;n++)
                {
                    float t=n*.163f;
                    var a=Vector3.Lerp(basePoint,P(x,-.166f,.062f),1f-t);
                    var d=Vector3.Lerp(basePoint,P(x,-.166f,.062f),.914f-t);
                    float radius=.049f-n*.0047f;
                    b.Cylinder(a,d,radius,15,12);
                    b.Cylinder(d,d+P(0,-.001f,-.007f),radius-.003f,2,12);
                }
                b.BevelBox(palm+P(-side*.004f,.056f,.008f),P(.057f,.058f,.047f),2,.009f);
                b.BevelBox(palm+P(-side*.006f,.072f,0),P(.062f,.041f,.057f),1,.009f);
                b.BevelBox(palm+P(-side*.007f,.070f,-.027f),P(.052f,.031f,.007f),2,.003f);
                b.Box(palm+P(side*.016f,.073f,-.031f),P(.006f,.016f,.003f),10);
                for(int n=-1;n<=1;n++)
                    b.Box(palm+P(side*.016f,.073f+.004f*n,-.033f),P(.0061f,.001f,.001f),15);
                b.BevelBox(palm+P(0,.048f,.036f),P(.023f,.031f,.017f),10,.004f);
                b.Beam(palm+P(0,.048f,.046f),palm+P(0,.022f,.033f),.009f,2);
                for(int k=-1;k<=1;k+=2)
                    b.Beam(palm+P(.015f*k,.050f,.042f),palm+P(.015f*k,.066f,.023f),.007f,1);
                var hat=palm+P(-.017f*side,.092f,0);
                b.Cylinder(hat,hat+P(0,.009f,0),.011f,2,12);
                b.Cylinder(hat+P(0,.009f,0),hat+P(0,.010f,0),.008f,10,12);
                // Shrouded thumb switch. Two raised shoulders take knocks
                // from above, with the bottom open for a gloved thumb.
                var thumb=GripThumb(side)+P(0,0,.010f);
                Disk(thumb.x,thumb.y,thumb.z,.010f,.005f,15);

                for(int k=-1;k<=1;k+=2)
                {
                    var p=thumb+P(.0115f*k,0,-.006f);
                    b.BevelBox(p,P(.0045f,.017f,.018f),1,.0017f);
                    b.Beam(p+P(0,.006f,-.003f),thumb+P(.0065f*k,.012f,-.009f),.0045f,1);
                }
                b.BevelBox(thumb+P(0,.012f,-.005f),P(.015f,.0045f,.017f),1,.0017f);
                // Recessed legend below the switch, on a stiffened shoulder.
                b.BevelBox(P(side*GripX,GripY,GripZ+.008f),P(.051f,.019f,.014f),2,.002f);
                b.BevelBox(P(side*GripX,GripY,GripZ+.002f),P(.047f,.016f,.003f),15,.0005f);
            }
            internal Mesh Dashboard(bool driver,bool armored)
            {
                Plate(0,-.07f,.112f,1.108f,.35f,.159f,Fascia,.015f);
                Plate(0,.105f,.084f,1.139f,.031f,.112f,2,.008f);
                Plate(0,.122f,.078f,1.127f,.009f,.107f,15,.002f);
                Plate(0,-.205f,.042f,1.09f,.074f,.107f,2,.009f);
                Plate(0,-.278f,.068f,1.03f,.116f,.134f,1,.011f);
                Plate(0,-.147f,.017f,.436f,.031f,.047f,1,.005f);
                Plate(0,driver?-.250f:-.234f,.011f,.151f,driver?.208f:.177f,.106f,2,.011f);
                for(int side=-1;side<=1;side+=2)
                {
                    Plate(.363f*side,-.019f,.043f,.223f,.219f,.044f,Fascia,.005f);
                    Plate(.367f*side,-.117f,.018f,.192f,.021f,.017f,2,.003f);
                    Dial(side);Auxiliary(side,driver);Support(side);
                    if(driver)RoadCase(side);else Grip(side);
                    for(int i=0;i<3;i++)
                    {
                        float x=side*(.274f+i*.082f);
                        Bolt(x,.079f,.021f);
                        Bolt(x,-.117f,.009f);
                    }
                }
                Room(driver,armored);
                if(driver)
                {
                    // Four shallow ribs define the edge of the steering boot.
                    for(int n=0;n<4;n++)Disk(0,CabWheelCenter.y,-.032f-n*.009f,.061f-.004f*n,.013f,2,16);
                }
                Display();
                return Finish("Vehicle display and operator panel");
            }
            internal Mesh Yoke()
            {
                Disk(0,0,.107f,.029f,.115f,2,20);
                Disk(0,0,.038f,.049f,.033f,10,20);
                Plate(0,0,0,.153f,.083f,.054f,2,.011f);
                Plate(0,0,-.027f,.118f,.052f,.014f,1,.005f);
                Plate(0,.004f,-.0341f,.075f,.020f,.0028f,15,.0005f);
                for(int j=-4;j<=4;j++)
                    Plate(j*.007f,.004f,-.0357f,.0034f,j==0?.014f:.007f,.0013f,j==0?7:10,0);
                for(int side=-1;side<=1;side+=2)
                {
                    float x=side*.161f;
                    b.Beam(P(.060f*side,.012f,0),P(x,.041f,-.015f),.029f,2);
                    b.Beam(P(.058f*side,-.019f,0),P(x,-.039f,-.015f),.022f,10);
                    Bolt(.051f*side,.005f,-.034f);
                    // Molded dual handles and raised thumb rests. The steering
                    // column rotates the complete yoke, independent of the MFD.
                    b.Cylinder(P(x,-.058f,-.014f),P(x,.083f,-.014f),.023f,2,16);
                    b.Cylinder(P(x,-.041f,-.014f),P(x,.061f,-.014f),.0248f,15,16);
                    for(int n=0;n<5;n++)b.Cylinder(P(x,-.033f+n*.020f,-.014f),
                        P(x,-.029f+n*.020f,-.014f),.0255f,2,14);
                    Plate(side*.15f,.077f,-.014f,.068f,.048f,.056f,2,.010f);
                    Plate(side*.143f,.078f,-.042f,.041f,.031f,.009f,10,.002f);
                    Disk(.142f*side,.078f,-.047f,.0115f,.004f,15);
                    Disk(.142f*side,.078f,-.051f,.008f,.0021f,2);
                    Plate(.142f*side,.078f,-.0532f,.011f,.0015f,.0009f,12,0);
                    if(side==1)Plate(.142f*side,.078f,-.0532f,.0015f,.011f,.0009f,12,0);
                    b.Cylinder(P(x,.099f,-.014f),P(x,.107f,-.014f),.011f,10,16);
                    b.Cylinder(P(x,.107f,-.014f),P(x,.109f,-.014f),.009f,side==1?8:2,16);
                }
                if(CommercialWheel)RoadWheel();
                for(int i=0;i<b.vertices.Count;i++)
                    b.vertices[i]=Vector3.Scale(b.vertices[i],P(.85f,.85f,1));
                return Finish("Driver steering yoke");
            }
            Mesh Finish(string name)
            {
                var mesh=VcsFieldWeapons.CloseMesh(b,name);
                mesh.UploadMeshData(true);
                return mesh;
            }
        }

    }
}
