using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        internal sealed partial class HowitzerBody
        {
            static void Ordnance(MeshBuild b)
            {
                // A hollow turned jacket, stepped obturator seat and dark
                // liner. The ammunition enters the same aperture seen by the
                // player, never a disc pasted to a solid end face.
                Turn(b,Vector3.zero,Z,44,
                    (-.174f,.080f,Black),(-.515f,.080f,Black),(-.619f,.082f,Dark),
                    (-.647f,.083f,Iron),(-.661f,.086f,Steel),(-.669f,.091f,Iron),
                    (-.671f,.102f,Steel),(-.668f,.108f,Iron),(-.666f,.117f,Dark),
                    (-.665f,.155f,Iron),(-.653f,.165f,Paint),(-.637f,.167f,Olive),
                    (-.627f,.164f,Iron),(-.607f,.164f,Dark),(-.598f,.178f,Olive),
                    (-.543f,.182f,Paint),(-.432f,.172f,Paint),(-.415f,.168f,Olive),
                    (-.411f,.154f,Dark),(-.390f,.149f,Iron),(-.065f,.143f,Olive),
                    (.142f,.143f,Olive),(.162f,.133f,Iron),(.186f,.133f,Dark),
                    (.198f,.127f,Iron),(.386f,.127f,Paint),(.402f,.12f,Olive),
                    (.416f,.115f,Iron),(.592f,.113f,Iron),(1.283f,.101f,Olive),
                    (1.292f,.106f,Dark),(1.343f,.106f,Paint),(1.352f,.101f,Iron),
                    (3.085f,.089f,Olive),(3.102f,.094f,Iron),(3.16f,.094f,Dark),
                    (3.16f,.077f,Steel),(2.943f,.077f,Black));
                b.Cylinder(Z*(-.089f),Z*(-.085f),.083f,Black,36);
                for(int i=0;i<16;i++)
                {
                    var q=Quaternion.AngleAxis(i*22.5f,Z);
                    var axis=q*Y;
                    b.Box(axis*.0798f-Z*.586f,P(.003f,.006f,.124f),Iron,q);
                    b.Box(axis*.132f-Z*.664f,P(.015f,.029f,.007f),Dark,q);
                    if(i%2==0)Bolt(b,axis*.149f-Z*.665f,-Z,.0068f,Steel);
                }
                // Broad forged side flats and the two moving recoil rods.
                for(int s=-1;s<=1;s+=2)
                {
                    var r=X*s;
                    Casting(b,P(.162f*s,.004f,-.656f),X,Y,.239f,.013f,Paint,Olive,
                        (-.039f,-.075f),(-.021f,-.129f),(.014f,-.119f),(.045f,-.071f),
                        (.045f,.073f),(.021f,.118f),(-.024f,.126f),(-.039f,.069f));
                    var rod=P(.174f*s,.151f,-.465f);
                    b.Beam(P(.159f*s,.065f,-.534f),rod,.072f,Olive);
                    Turn(b,rod,Z,18,(-.088f,0,Dark),(-.088f,.031f,Iron),(-.078f,.043f,Paint),
                        (-.035f,.043f,Olive),(-.019f,.031f,Iron),(-.012f,.026f,Dark),
                        (.511f,.026f,Steel),(.514f,.021f,Dark));
                    Bolt(b,rod-Z*.089f,-Z,.018f);
                    for(int i=-1;i<=1;i++)
                        Bolt(b,P(.172f*s,.059f*i,-.656f),-Z,.009f,Iron);
                    b.BevelBox(P(.186f*s,.082f,-.662f),P(.044f,.017f,.012f),Dark,.003f);
                    b.Box(P(.186f*s,.082f,-.6685f),P(.025f,.004f,.0015f),s>0?Red:Ink);
                    b.Cylinder(r*.149f+P(0,.044f,-.593f),r*.219f+P(0,.044f,-.593f),.035f,Paint,12);
                    Bolt(b,r*.219f+P(0,.044f,-.593f),r,.019f);
                }
                // Fixed knuckles on the left cheek surround the moving pivot.
                foreach(float t in new[]{-.116f,.116f})
                {
                    var p=hinge+Y*t;
                    b.Beam(p+Z*.094f,p,.043f,Olive);
                    b.Cylinder(p-Y*.027f,p+Y*.027f,.032f,Paint,18);
                    b.Cylinder(p-Y*.028f,p+Y*.028f,.025f,Iron,18);
                    Bolt(b,p+Y*.028f,Y,.015f);
                }
                b.Cylinder(hinge-Y*.15f,hinge+Y*.15f,.017f,Steel,16);
                b.BevelBox(P(0,.166f,-.534f),P(.199f,.043f,.133f),Olive,.009f);
                b.BevelBox(P(0,.164f,-.604f),P(.173f,.035f,.011f),Iron,.004f);
                Stamp(b,"H 155   0714",P(0,.164f,-.61f),X,Y,.014f,Ink);
                for(int s=-1;s<=1;s+=2)Bolt(b,P(s*.079f,.164f,-.61f),-Z,.0032f);
                // Open baffle windows around the native muzzle. Two lateral
                // ports per side with the bridge across the top and bottom.
                Rim(b,Z*3.144f,Z*3.215f,.126f,.077f,Iron,Black,28);
                Rim(b,Z*3.358f,Z*3.419f,.142f,.078f,Paint,Dark,28);
                Rim(b,Z*3.6f,Z*3.67f,.142f,.078f,Iron,Dark,28);
                Rim(b,Z*3.662f,Z*3.699f,.109f,.077f,Dark,Black,28);
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(P(0,s*.105f,3.407f),P(.138f,.054f,.507f),Olive,.014f);
                    b.Box(P(0,s*.133f,3.407f),P(.072f,.006f,.367f),Dark);
                }
            }

            static void Plug(MeshBuild b)
            {
                var c=P(.177f,.008f,0);
                Turn(b,c,Z,40,(-.027f,0,Iron),(-.027f,.042f,Dark),(-.024f,.053f,Iron),
                    (-.022f,.086f,Paint),(-.026f,.089f,Olive),(-.026f,.128f,Paint),
                    (-.019f,.142f,Olive),(-.008f,.148f,Iron),(.012f,.148f,Paint),
                    (.023f,.141f,Iron),(.028f,.115f,Dark),(.029f,.104f,Steel),
                    (.036f,.1f,Iron),(.038f,.09f,Brass),(.040f,.081f,Iron),
                    (.044f,.079f,Steel),(.048f,.072f,Iron),(.048f,.058f,Dark),
                    (.052f,.05f,Steel),(.052f,.021f,Iron),(.049f,.019f,Dark),(.049f,0,Black));
                for(int i=0;i<12;i++)
                {
                    var q=Quaternion.AngleAxis(30*i,Z);
                    var axis=q*Y;
                    Bolt(b,c+axis*.112f-Z*.026f,-Z,.0085f,Iron);
                    b.Box(c+axis*.124f+Z*.028f,P(.044f,.025f,.011f),Steel,q);
                    if(i%3==0)Bolt(b,c+axis*.042f+Z*.052f,Z,.006f);
                }
                b.Cylinder(-Y*.081f,Y*.081f,.029f,Paint,22);
                for(int s=-1;s<=1;s+=2)
                {
                    b.Cylinder(Y*(s*.064f),Y*(s*.086f),.031f,Iron,18);
                    b.Beam(Y*(s*.053f),c-X*.055f+Y*(s*.056f),.033f,Paint);
                    b.BevelBox(P(.037f,s*.052f,-.014f),P(.087f,.028f,.019f),Olive,.005f);
                    Bolt(b,P(.042f,s*.052f,-.025f),-Z,.0065f);
                }
                var eye=P(.04f,.092f,-.044f);
                b.Beam(P(.037f,.054f,-.009f),eye-Y*.015f,.008f,Iron);
                Rim(b,eye-Z*.005f,eye+Z*.005f,.017f,.0095f,Steel,Iron,18);
                b.BevelBox(c+P(0,.072f,-.027f),P(.108f,.026f,.008f),Dark,.003f);
                Stamp(b,"155 MM",c+P(0,.072f,-.0315f),X,Y,.014f,Ink);
                b.BevelBox(c+P(0,-.074f,-.027f),P(.102f,.022f,.008f),Olive,.002f);
                Stamp(b,"04 2816",c+P(0,-.074f,-.0315f),X,Y,.011f,Ink);
                for(int k=0;k<8;k++)
                {
                    var q=Quaternion.AngleAxis(9*k+58,Z);
                    b.Box(c+q*P(0,.058f,-.024f),P(.0028f,k%3==0?.015f:.009f,.003f),k==0?Red:Ink,q);
                }
            }

            static void HandleMesh(MeshBuild b)
            {
                Turn(b,Vector3.zero,Z,20,(-.032f,0,Steel),(-.032f,.018f,Iron),
                    (-.024f,.039f,Dark),(-.013f,.047f,Olive),(.004f,.047f,Paint),
                    (.005f,.05f,Iron),(.012f,.049f,Dark));
                Bolt(b,-Z*.032f,-Z,.012f,Steel);
                Casting(b,P(0,0,-.035f),X,Y,.022f,.004f,Paint,Olive,
                    (.011f,-.018f),(.182f,-.009f),(.191f,.017f),(.167f,.034f),(.020f,.019f));
                b.Box(P(.077f,.006f,-.0355f),P(.069f,.007f,.002f),Dark);
                b.Box(P(.042f,.001f,-.036f),P(.013f,.026f,.002f),Red);
                var elbow=P(.181f,.011f,-.127f);
                b.Cylinder(P(.181f,.011f,-.018f),elbow,.014f,Iron,14);
                b.Cylinder(P(.181f,.011f,-.039f),P(.181f,.011f,-.077f),.017f,Paint,14);
                b.Cylinder(elbow-Z*.019f,elbow+Z*.019f,.018f,Dark,12);
                Bolt(b,elbow-Z*.019f,-Z,.008f,Steel);
                Knob(b,grip,X,.118f,.0195f,Dark);
                b.Cylinder(grip-X*.064f,grip-X*.057f,.014f,Steel,14);
                b.Cylinder(grip-X*.065f,grip-X*.062f,.009f,Red,12);
            }

            static void Seal(MeshBuild b)
            {
                Turn(b,Vector3.zero,Z,24,(-.002f,0,Black),(-.002f,.007f,Dark),
                    (-.003f,.009f,Steel),(-.003f,.017f,Brass),(.002f,.018f,Brass),
                    (.004f,.013f,Iron),(.035f,.011f,Brass),(.035f,.009f,Dark),(.008f,.008f,Black),(.008f,0,Black));
            }
        }
    }
}
