using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        internal sealed partial class HowitzerBody
        {
            static void Platform(MeshBuild b)
            {
                Turn(b,Vector3.zero,Y,36,(-.364f,.317f,Iron),(-.346f,.361f,Paint),
                    (-.327f,.363f,Olive),(-.316f,.341f,Iron),(-.31f,.347f,Dark),
                    (-.291f,.341f,Olive),(-.262f,.305f,Paint),(-.239f,.291f,Paint),
                    (-.232f,.272f,Iron),(-.232f,0,Olive));
                for(int k=0;k<18;k++)
                {
                    var r=Quaternion.AngleAxis(20*k,Y)*Z;
                    Bolt(b,r*.32f-Y*.285f,Y,.013f,Steel);
                    b.Box(r*.351f-Y*.341f,P(.016f,.038f,.021f),Iron,Quaternion.AngleAxis(20*k,Y));
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var side=s*X;
                    // Triangular trunnion plate, through shaft, inspection
                    // cover and the upper shield's two angled panels.
                    var face=side*.355f;
                    Casting(b,face,s*Z,Y,.096f,.015f,Paint,Olive,
                        (-.208f,-.196f),(-.127f,-.294f),(.163f,-.288f),
                        (.229f,-.167f),(.117f,.072f),(.084f,.119f),
                        (.023f,.143f),(-.069f,.128f),(-.118f,.091f));
                    Turn(b,Vector3.zero,side,24,
                        (.181f,.062f,Dark),(.247f,.067f,Iron),(.254f,.096f,Olive),
                        (.36f,.118f,Paint),(.372f,.111f,Olive),(.38f,.085f,Iron),
                        (.385f,.072f,Dark),(.385f,0,Paint));
                    Bolt(b,side*.388f,side,.024f);
                    for(int i=0;i<8;i++)
                        Bolt(b,side*.376f+Quaternion.AngleAxis(45*i,X)*Y*.091f,side,.008f,Iron);
                    var shield=Quaternion.Euler(9,-10*s,0);
                    var r=shield*X;var u=shield*Y;var z=shield*Z;
                    var c=P(.587f*s,.1f,.274f);
                    Casting(b,c,r,u,.038f,.007f,Paint,Olive,
                        (-.297f,-.277f),(-.265f,-.396f),(.219f,-.396f),(.29f,-.277f),
                        (.29f,.253f),(.216f,.425f),(.164f,.453f),(-.178f,.453f),
                        (-.264f,.382f),(-.297f,.296f));
                    for(int j=-1;j<=1;j+=2)
                    {
                        var foot=c+r*(j*.233f);
                        b.Beam(foot-u*.29f,foot+u*.323f,.026f,Olive);
                        for(int i=-1;i<=1;i++)
                            Bolt(b,foot+u*(.275f*i)-z*.012f,-z,.011f,Iron);
                        b.Beam(c+r*(j*.175f)-u*.269f,side*.286f-Y*.164f,.039f,Paint);
                        b.Beam(c+r*(j*.175f)+u*.245f,side*.319f,.027f,Olive);
                    }
                    b.Beam(c-r*.177f+u*.427f,c+r*.177f+u*.427f,.035f,Olive);
                    b.Box(c+u*.348f-z*.006f,P(.295f,.05f,.012f),Dark,shield);
                    Stamp(b,s<0?"FG 155":"H  04 2816",c+u*.348f-z*.0124f,r,u,.024f,Ink);
                    var ring=side*.352f+P(0,-.076f,-.182f);
                    b.Cylinder(ring+Z*.206f,ring-Z*.022f,.038f,Iron,16);
                    Rim(b,ring-Z*.003f,ring+Z*.018f,.103f,.089f,Olive,Iron,26);
                    for(int j=0;j<3;j++)
                        b.Beam(ring+Z*.009f,ring+Quaternion.AngleAxis(120*j,Z)*Y*.094f+Z*.009f,.017f,Paint);
                    Bolt(b,ring-Z*.022f,-Z,.018f);
                    var arm=ring-X*(.096f*s);
                    b.Cylinder(arm+Z*.012f,arm-Z*.113f,.0095f,Steel,12);
                    Knob(b,arm-Z*.075f,Z,.103f,.016f,Dark);
                }
                // Vibration isolated terminal mount and coiled utility line.
                var armEnd=P(-.645f,.157f,-.294f);
                b.Beam(P(-.348f,.046f,.008f),P(-.541f,.027f,-.111f),.053f,Olive);
                b.Beam(P(-.541f,.027f,-.111f),armEnd,.041f,Iron);
                b.Cylinder(armEnd-X*.12f,armEnd+X*.12f,.044f,Paint,16);
                Bolt(b,armEnd-X*.119f,-X,.024f);
                Hose(b,P(-.395f,.012f,.026f),P(-.55f,-.285f,-.293f),armEnd-X*.093f,.01f);
                Hose(b,P(.359f,.017f,.008f),P(.674f,-.163f,-.167f),P(.655f,.201f,.271f),.012f);
                b.BevelBox(P(.616f,.187f,.184f),P(.295f,.236f,.139f),Olive,.024f);
                Dial(b,P(.556f,.212f,.104f),.050f,37);
                Dial(b,P(.682f,.212f,.104f),.045f,-29);
                for(int s=-1;s<=1;s+=2)
                {
                    var hub=P(.619f+s*.064f,.118f,.111f);
                    Rim(b,hub-Z*.021f,hub+Z*.01f,.023f,.014f,Iron,Dark,12);
                    b.Cylinder(hub,hub-Z*.043f,.014f,Dark,16);
                    b.Box(hub-Z*.045f,P(.004f,.02f,.003f),Ink,Quaternion.AngleAxis(36*s,Z));
                }
            }

            static void Jacket(MeshBuild b)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    var center=P(.174f*s,.151f,0);
                    Turn(b,center,Z,24,(-.362f,.029f,Dark),(-.362f,.043f,Iron),
                        (-.35f,.047f,Paint),(-.311f,.047f,Olive),(-.309f,.050f,Dark),
                        (-.272f,.05f,Paint),(-.267f,.048f,Iron),(.526f,.048f,Olive),
                        (.533f,.054f,Dark),(.576f,.054f,Paint),(.587f,.042f,Olive),
                        (.601f,.033f,Iron),(.605f,0,Dark));
                    for(int j=0;j<3;j++)
                    {
                        var rib=center+Z*(.306f*j-.185f);
                        b.Cylinder(rib-Z*.018f,rib+Z*.018f,.055f,Paint,20);
                        b.Beam(rib,rib+P(-.053f*s,-.165f,0),.043f,Olive);
                    }
                    b.Cylinder(P(.117f*s,0,0),P(.24f*s,0,0),.082f,Iron,20);
                    b.Beam(P(.159f*s,-.096f,-.353f),P(.159f*s,-.096f,.32f),.061f,Paint);
                    b.Beam(P(.174f*s,.16f,-.234f),P(.159f*s,-.096f,-.272f),.039f,Olive);
                    Hose(b,center-Z*.292f,center+P(.112f*s,-.12f,-.426f),P(.191f*s,-.071f,-.185f),.008f);
                }
                b.Beam(P(-.17f,.164f,.432f),P(.17f,.164f,.432f),.048f,Paint);
                b.Beam(P(-.17f,.164f,-.185f),P(.17f,.164f,-.185f),.039f,Olive);
                b.BevelBox(P(0,.177f,-.189f),P(.18f,.035f,.055f),Iron,.004f);
                Stamp(b,"H 155",P(0,.177f,-.217f),X,Y,.018f,Ink);
            }

            static void Console(MeshBuild b)
            {
                b.BevelBox(Z*.044f,P(.476f,.323f,.084f),Olive,.016f);
                b.BevelBox(Z*.011f,P(.458f,.311f,.020f),Dark,.006f);
                b.Box(Z*.001f,P(.369f,.246f,.003f),Black);
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(X*(.188f*s),P(.009f,.255f,.019f),Iron,.003f);
                    b.BevelBox(Y*(.127f*s),P(.378f,.01f,.019f),Iron,.003f);
                    for(int j=-2;j<=2;j++)
                    {
                        var point=P(.209f*s,.049f*j,-.006f);
                        b.BevelBox(point,P(.031f,.033f,.021f),Iron,.004f);
                        b.BevelBox(point-Z*.009f,P(.024f,.026f,.018f),Dark,.003f);
                        b.Box(point-Z*.0184f,P(.01f,.002f,.001f),Ink);
                    }
                    for(int j=-1;j<=1;j+=2)
                        Bolt(b,P(.213f*s,.134f*j,-.001f),-Z,.008f,Steel);
                    b.BevelBox(P(.227f*s,0,.058f),P(.035f,.176f,.062f),Dark,.008f);
                }
                b.BevelBox(P(0,.141f,-.009f),P(.371f,.023f,.035f),Olive,.005f);
                Stamp(b,"FIRE CONTROL",P(0,.141f,-.0268f),X,Y,.012f,Ink);
                Stamp(b,"H 155",P(-.135f,-.141f,-.0003f),X,Y,.011f,Ink);
                for(int i=0;i<5;i++)
                {
                    var p=P(.069f+.022f*i,-.141f,-.004f);
                    b.BevelBox(p,P(.016f,.012f,.013f),Iron,.002f);
                    b.Box(p-Z*.007f,P(.01f,.004f,.002f),i==0?Buff:Dark);
                }
            }
        }
    }
}
