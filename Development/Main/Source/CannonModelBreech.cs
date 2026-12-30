using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        const int Olive=0,Paint=1,Dark=2,Canvas=3,Blue=4,Buff=5,Steel=6,
            Glass=7,Brass=8,Red=9,Iron=10,Web=11,Fawn=12,Cloth=13,Ink=14,Black=15;
        static void Rim(MeshBuild b,Vector3 start,Vector3 end,float outer,float inner,
            int coat,int bore=Black,int steps=20)
            =>EquipmentGeometry.Ring(b,start,end,outer,inner,coat,bore,steps);

        static void Bolt(MeshBuild b,Vector3 p,Vector3 n,float r=.007f,int color=Steel)
        {
            b.Cylinder(p,p+n*(.28f*r),r*1.25f,Dark,10);
            b.Cylinder(p+n*(.23f*r),p+n*(.79f*r),r,color,6);
            b.Cylinder(p+n*(.75f*r),p+n*(.84f*r),r*.45f,Dark,6);
        }

        static void Knob(MeshBuild b,Vector3 center,Vector3 axis,float length,float width,int color)
        {
            float h=length*.5f;
            Turn(b,center,axis,18,(-h-.003f,0,Iron),(-h-.003f,width*.79f,Iron),(-h,width,Iron),
                (-h*.87f,width,Dark),(-h*.83f,width*.90f,Dark),(-h*.68f,width*.93f,color),
                (0,width*1.025f,color),(h*.68f,width*.93f,color),(h*.83f,width*.90f,Dark),
                (h*.87f,width,Dark),(h,width,Dark),(h+.003f,width*.8f,Iron),(h+.003f,0,Iron));
            for(int i=-2;i<=2;i++)
            {
                float c=i*h*.20f,r=width*(1.027f-.021f*Mathf.Abs(i));
                Turn(b,center,axis,16,(c-.0013f,r-.001f,Dark),(c,r+.0008f,Dark),(c+.0013f,r-.001f,Dark));
            }
        }

        static void Hose(MeshBuild b,Vector3 a,Vector3 control,Vector3 end,float radius)
        {
            Cable(b,radius,Dark,a,Vector3.Lerp(a,control,.72f),Vector3.Lerp(end,control,.72f),end);
            b.Cylinder(a,a+(control-a).normalized*.022f,radius*1.35f,Iron,8);
            b.Cylinder(end,end+(control-end).normalized*.022f,radius*1.35f,Iron,8);
        }

        // Continuous sections blend the circular jacket into the broader
        // forged shoulders surrounding the wedge instead of a box housing.
        static void Forging(MeshBuild b)
        {
            var profile=new (float z,float w,float h,float exponent,int mat)[]
            {
                (-.34f,.113f,.113f,1,Iron),(-.341f,.121f,.121f,1,Iron),
                (-.338f,.132f,.132f,.88f,Paint),(-.332f,.15f,.145f,.75f,Paint),
                (-.319f,.161f,.153f,.61f,Olive),(-.298f,.166f,.157f,.56f,Paint),
                (-.254f,.166f,.157f,.57f,Paint),(-.192f,.17f,.158f,.67f,Paint),
                (-.122f,.165f,.153f,.74f,Paint),(-.096f,.16f,.151f,.84f,Paint),
                (-.046f,.132f,.134f,.95f,Paint),(-.029f,.129f,.131f,1,Iron),
                (-.016f,.123f,.123f,1,Dark)
            };
            float Curve(float a,float exponent)=>Mathf.Abs(a)<.00001f?0:Mathf.Sign(a)*Mathf.Pow(Mathf.Abs(a),exponent);
            Vector3 Section(int i,int j)
            {
                var item=profile[i];
                float angle=j*(2*Mathf.PI/36);
                return P(item.w*Curve(Mathf.Cos(angle),item.exponent),
                    item.h*Curve(Mathf.Sin(angle),item.exponent),item.z);
            }
            for(int i=1;i<profile.Length;i++)
                for(int j=0;j<36;j++)
                    b.Quad(Section(i-1,j),Section(i-1,j+1),Section(i,j+1),Section(i,j),profile[i].mat);
        }

        static readonly Vector3 lanyardEye=P(-.166f,.057f,-.469f);
        static void Receiver(MeshBuild b)
        {
            var pin=lanyardEye;
            b.Cylinder(pin+Z*.038f,pin+Z*.009f,.0095f,Iron,10);
            Rim(b,pin-X*.004f,pin+X*.004f,.014f,.007f,Steel,Iron,14);
            // Tapered barrel and short slotted end jacket. Both retain the
            // length and trunnion centre of the game's deployed field gun.
            Turn(b,Vector3.zero,Z,32,(-.042f,0,Black),(-.042f,.119f,Black),(-.012f,.125f,Dark),
                (.036f,.125f,Dark),(.061f,.12f,Paint),(.156f,.112f,Paint),(.349f,.086f,Paint),
                (.374f,.085f,Iron),(.394f,.085f,Dark),(.401f,.088f,Iron),(.426f,.088f,Iron),
                (.44f,.083f,Dark),(.724f,.078f,Paint),(.772f,.074f,Paint),(1.39f,.066f,Paint),
                (1.624f,.063f,Paint),(1.641f,.064f,Iron),(1.681f,.064f,Dark),
                (1.692f,.08f,Iron),(1.717f,.086f,Iron),(1.741f,.086f,Dark),(1.753f,.08f,Iron),
                (1.85f,.08f,Iron),(1.856f,.086f,Dark),(1.875f,.086f,Dark),(1.884f,.083f,Iron),
                (1.884f,.056f,Iron),(1.881f,.054f,Steel),(1.628f,.054f,Black),(1.625f,0,Black));
            for(int i=0;i<8;i++)
            {
                var q=Quaternion.AngleAxis(i*45,Z);
                b.Box(q*P(0,.08f,1.803f),P(.018f,.002f,.068f),Black,q);
            }
            Forging(b);
            // Machined edge, recessed annular groove, black throat and two
            // opposing extractor pads. The open centre remains unobstructed.
            Turn(b,Vector3.zero,Z,44,(-.058f,.066f,Black),(-.291f,.066f,Black),
                (-.325f,.066f,Dark),(-.333f,.068f,Iron),(-.336f,.071f,Steel),
                (-.342f,.071f,Iron),(-.346f,.074f,Steel),(-.346f,.083f,Steel),
                (-.343f,.085f,Iron),(-.343f,.091f,Dark),(-.348f,.092f,Iron),
                (-.348f,.105f,Iron),(-.345f,.109f,Steel),(-.345f,.116f,Dark),
                (-.339f,.12f,Iron),(-.334f,.12f,Paint));
            Rim(b,-.335f*Z,-.333f*Z,.072f,.067f,Dark,Iron,34);
            for(int s=-1;s<=1;s+=2)
            {
                var side=X*s;
                for(int i=0;i<3;i++)
                    Bolt(b,Quaternion.AngleAxis(s*(i*40+24),Z)*Y*.099f-.348f*Z,-Z,.0054f,Dark);
                Casting(b,Z*(-.35f),side,Y*s,.019f,.002f,Steel,Iron,
                    (.074f,-.036f),(.082f,-.026f),(.082f,.025f),(.074f,.034f),(.065f,.021f),(.064f,-.021f));
                b.Box(P(s*.079f,0,-.3504f),P(.007f,.019f,.001f),Dark);

                // Cast guide ears, external retainers and replaceable runners.
                Casting(b,Z*(-.438f),side,Y*s,.146f,.006f,Paint,Olive,
                    (.113f,-.18f*s),(.12f,-.211f*s),(.149f,-.211f*s),(.169f,-.182f*s),
                    (.171f,-.102f*s),(.183f,-.069f*s),(.183f,.056f*s),(.165f,.103f*s),
                    (.139f,.134f*s),(.119f,.13f*s),(.113f,.097f*s));
                Casting(b,Z*(-.446f),side,Y*s,.015f,.0024f,Iron,Steel,
                    (.13f,-.147f*s),(.147f,-.147f*s),(.158f,-.128f*s),(.158f,.064f*s),
                    (.142f,.099f*s),(.13f,.099f*s));
                b.BevelBox(P(.117f*s,-.053f,-.401f),P(.01f,.292f,.09f),Steel,.002f);
                b.Box(P(.124f*s,-.052f,-.442f),P(.003f,.269f,.004f),Dark);
                for(int i=0;i<3;i++)Bolt(b,P(s*.143f,.075f-i*.099f,-.446f),-Z,.0075f,Dark);
                b.Box(P(s*.16f,.033f,-.439f),P(.026f,.006f,.002f),Red);
                b.Box(P(s*.16f,.009f,-.439f),P(.024f,.003f,.002f),Ink);

                // Long tapered strengthening ribs run into the trunnion journal.
                Casting(b,side*.174f,Z*s,Y,.033f,.006f,Olive,Paint,
                    (-.033f*s,-.039f),(-.085f*s,-.071f),(-.295f*s,-.058f),(-.323f*s,-.03f),
                    (-.282f*s,.063f),(-.093f*s,.074f),(-.033f*s,.036f));
                b.Cylinder(P(.14f*s,.012f,-.183f),P(.18f*s,.012f,-.183f),.044f,Paint,24);
                Bolt(b,P(.18f*s,.012f,-.183f),side,.017f,Iron);
                var upper=P(.134f*s,.115f,-.236f);
                b.Cylinder(upper-Y*.013f,upper+Y*.037f,.014f,Iron,12);
                Bolt(b,upper+Y*.037f,Y,.011f,Steel);
                Cable(b,.006f,Dark,upper+Y*.021f,upper+P(.051f*s,.032f,-.037f),
                    P(.194f*s,.114f,-.364f),P(.158f*s,.09f,-.357f));
                // Captive pin for the bag stay.
                b.Cylinder(P(.118f*s,-.113f,-.432f),P(.174f*s,-.113f,-.432f),.018f,Iron,14);
                Bolt(b,P(.174f*s,-.113f,-.432f),side,.01f,Steel);
            }
            // Shoulder around the moving return piston and identification plate.
            Casting(b,-.37f*Z,X,Y,.122f,.008f,Paint,Iron,
                (-.134f,.111f),(-.078f,.111f),(-.035f,.124f),(.035f,.124f),(.078f,.111f),
                (.134f,.111f),(.13f,.149f),(.091f,.171f),(.052f,.188f),(-.052f,.188f),
                (-.091f,.171f),(-.13f,.149f));
            b.BevelBox(P(0,.148f,-.371f),P(.143f,.039f,.006f),Dark,.002f);
            Stamp(b,"FG-120",P(0,.148f,-.3748f),X,Y,.024f,Ink);
            for(int s=-1;s<=1;s+=2)
            {
                Bolt(b,P(.086f*s,.142f,-.371f),-Z,.008f,Steel);
                b.BevelBox(P(.078f*s,.153f,-.187f),P(.038f,.029f,.142f),Olive,.007f);
                for(int j=0;j<2;j++)Bolt(b,P(.078f*s,.1675f,-.229f+j*.084f),Y,.009f,Iron);
            }
            var piston=Y*.192f;
            Turn(b,piston,Z,26,(-.339f,0,Dark),(-.339f,.026f,Iron),(-.333f,.035f,Iron),
                (-.32f,.039f,Dark),(-.308f,.049f,Paint),(-.275f,.052f,Olive),
                (-.223f,.048f,Paint),(-.201f,.038f,Iron),(-.179f,.033f,Dark),
                (-.17f,.026f,Steel),(.226f,.026f,Steel));
            Bolt(b,piston-Z*.339f,-Z,.017f,Dark);
            b.Cylinder(crankPivot+X*.028f,crankPivot-X*.005f,.036f,Dark,22);
        }

        static void Buffers(MeshBuild b)
        {
            // Fixed gland and perforated bands around the long recoil jacket.
            // The silver moving rod in Receiver passes through this gland.
            var stem=Y*.192f;
            Turn(b,stem,Z,28,(-.119f,.026f,Black),(-.119f,.034f,Dark),(-.114f,.041f,Iron),
                (-.109f,.043f,Iron),(-.087f,.043f,Dark),(-.081f,.049f,Paint),
                (-.066f,.052f,Paint),(-.054f,.045f,Dark),(.061f,.045f,Paint),
                (.068f,.047f,Iron),(.101f,.047f,Paint),(.106f,.043f,Dark),
                (.414f,.043f,Olive),(.445f,.042f,Paint),(.458f,.043f,Iron),
                (.467f,.04f,Paint),(.479f,.031f,Dark),(.644f,.029f,Iron),
                (.676f,.022f,Paint),(.68f,0,Dark));
            for(int j=0;j<2;j++)
            {
                var saddle=stem+Z*(.141f+.231f*j);
                ClippedBand(b,saddle,Z,.049f,.024f,Iron);
                Casting(b,saddle-Z*.01f,X,Y,.025f,.003f,Paint,Olive,
                    (-.072f,-.12f),(.072f,-.12f),(.055f,-.048f),(.04f,0),(-.04f,0),(-.055f,-.048f));
                b.BevelBox(saddle+Y*.045f,P(.035f,.018f,.035f),Iron,.004f);
                Bolt(b,saddle+Y*.054f,Y,.008f,Dark);
            }
            for(int s=-1;s<=1;s+=2)
            {
                var side=X*s;
                Turn(b,Y*.008f,side,24,(.117f,.059f,Paint),(.188f,.068f,Iron),
                    (.199f,.076f,Dark),(.208f,.081f,Paint),(.242f,.08f,Paint),
                    (.249f,.073f,Iron),(.25f,0,Dark));
                Casting(b,-.067f*Z,side,Y*s,.152f,.007f,Paint,Olive,
                    (.157f,-.024f*s),(.226f,-.029f*s),(.239f,.045f*s),
                    (.232f,.127f*s),(.218f,.155f*s),(.17f,.155f*s),(.147f,.112f*s));
                var c=P(.188f*s,.129f,0);
                Turn(b,c,Z,22,(-.101f,0,Dark),(-.101f,.024f,Iron),(-.096f,.032f,Iron),
                    (-.087f,.04f,Dark),(-.075f,.045f,Paint),(-.04f,.045f,Paint),
                    (-.035f,.046f,Iron),(-.022f,.046f,Iron),(-.014f,.039f,Dark),
                    (.129f,.039f,Olive),(.149f,.033f,Paint),(.177f,.027f,Iron),(.177f,0,Paint));
                Bolt(b,c-Z*.101f,-Z,.017f,Dark);
                for(int j=0;j<4;j++)
                    Bolt(b,c+Quaternion.AngleAxis(j*90+45,Z)*X*.036f-Z*.09f,-Z,.005f,Iron);
                b.Cylinder(c+Y*.036f,c+Y*.054f,.014f,Iron,8);
                b.Cylinder(c+Y*.049f,c+Y*.067f,.011f,Steel,12);
                b.Cylinder(P(.029f*s,.209f,.083f),P(.065f*s,.209f,.083f),.014f,Iron,8);
                Cable(b,.008f,Dark,c+Y*.064f,c+Y*.146f,
                    P(.108f*s,.209f,.083f),P(.059f*s,.209f,.083f));
                b.Cylinder(P(.169f*s,.062f,-.066f),P(.169f*s,.062f,-.093f),.013f,Steel,8);
                Cable(b,.007f,Paint,P(.169f*s,.062f,-.089f),P(.209f*s,.026f,-.206f),
                    P(.265f*s,.052f,-.131f),P(.232f*s,.069f,0));
            }
            // Small asymmetric pressure indicator in a supported shroud.
            var gauge=P(.253f,.122f,-.078f);
            b.Cylinder(gauge+Z*.038f,gauge+Z*.038f-X*.054f,.017f,Iron,14);
            Dial(b,gauge,.045f,-29);
        }

        static void Dial(MeshBuild b,Vector3 c,float r,float needle)
        {
            Turn(b,c,Z,28,(-.018f,.86f*r,Dark),(-.018f,.96f*r,Iron),(-.014f,r,Paint),
                (.037f,r,Paint),(.042f,.86f*r,Iron),(.042f,0,Dark));
            b.Cylinder(c-Z*.016f,c-Z*.012f,r*.89f,Black,28);
            for(int i=-10;i<=10;i++)
            {
                var d=Quaternion.AngleAxis(i*12,Z)*Y;
                var p=c-Z*.0166f;
                b.Beam(p+d*r*(i%5==0?.58f:.7f),p+d*r*.84f,r*.032f,i< -7?Red:Ink);
            }
            var v=Quaternion.AngleAxis(needle,Z)*Y;
            b.Beam(c-Z*.0175f-v*r*.22f,c-Z*.0175f+v*r*.64f,r*.047f,Ink);
            b.Cylinder(c-Z*.021f,c-Z*.016f,r*.09f,Brass,12);
        }

        static void Wedge(MeshBuild b)
        {
            // An interrupted outer contour and a recessed off-centre cam
            // distinguish the moving steel wedge from the surrounding casting.
            Casting(b,-Z*.441f,X,Y,.086f,.006f,Iron,Steel,
                (-.109f,-.083f),(-.093f,-.104f),(.084f,-.104f),(.11f,-.079f),
                (.11f,.075f),(.092f,.098f),(.071f,.102f),(-.079f,.102f),(-.109f,.083f));
            Casting(b,-Z*.454f,X,Y,.019f,.004f,Paint,Dark,
                (-.091f,-.055f),(-.056f,-.083f),(.049f,-.083f),(.095f,-.048f),
                (.095f,.04f),(.048f,.072f),(-.057f,.072f),(-.091f,.048f));
            var boss=P(-.019f,-.011f,0);
            Turn(b,boss,Z,24,(-.48f,0,Paint),(-.48f,.024f,Dark),(-.477f,.032f,Iron),
                (-.47f,.034f,Iron),(-.467f,.041f,Dark),(-.46f,.047f,Iron),
                (-.455f,.049f,Paint),(-.449f,.053f,Paint));
            var p=boss-Z*.48f;
            b.Cylinder(p-.002f*Z,p,.018f,Iron,16);
            Bolt(b,p-.002f*Z,-Z,.012f,Dark);
            b.Box(p-Z*.0125f,P(.014f,.003f,.002f),Steel,Quaternion.AngleAxis(-35,Z));
            Casting(b,-Z*.474f,X,Y,.021f,.003f,Olive,Iron,
                (-.001f,.012f),(.031f,-.056f),(.074f,-.048f),(.082f,-.016f),
                (.053f,.009f),(.019f,.023f));
            Bolt(b,P(.06f,-.027f,-.474f),-Z,.01f,Dark);
            b.Cylinder(P(.038f,.037f,-.462f),P(.038f,.037f,-.454f),.012f,Black,16);
            b.Cylinder(P(.038f,.037f,-.464f),P(.038f,.037f,-.462f),.008f,Red,16);
            b.Box(P(-.018f,.048f,-.455f),P(.067f,.023f,.003f),Dark);
            Stamp(b,"B 04",P(-.018f,.048f,-.4572f),X,Y,.015f,Fawn);
            for(int s=-1;s<=1;s+=2)
            {
                Bolt(b,P(s*.081f,.034f,-.454f),-Z,.008f,Steel);
                Bolt(b,P(s*.071f,-.057f,-.454f),-Z,.007f,Dark);
                b.Box(P(s*.104f,.033f,-.442f),P(.011f,.006f,.003f),Red);
                b.Box(P(s*.102f,-.016f,-.442f),P(.002f,.074f,.002f),Steel);
            }
            b.Cylinder(P(-.201f,-.076f,-.401f),P(-.103f,-.076f,-.401f),.015f,Iron,16);
            Bolt(b,P(-.201f,-.076f,-.401f),-X,.01f);
        }

        static void LeverMesh(MeshBuild b)
        {
            // Offset forged arm and oval rubber palm grip. Its pivot and
            // grasp centre are identical to the interaction ray's anchors.
            Casting(b,-X*.027f,-Z,Y,.026f,.003f,Paint,Iron,
                (-.071f,-.031f),(-.042f,-.031f),(.034f,-.006f),(.151f,.058f),
                (.188f,.068f),(.196f,.087f),(.184f,.107f),(.161f,.104f),
                (.133f,.081f),(.018f,.037f),(-.058f,.005f),(-.074f,-.009f));
            b.Beam(P(-.027f,.017f,-.018f),P(-.027f,.077f,-.161f),.008f,Olive);
            Turn(b,Vector3.zero,X,20,(-.041f,0,Dark),(-.041f,.024f,Iron),(-.033f,.031f,Iron),
                (-.024f,.034f,Dark),(-.006f,.034f,Paint),(.004f,.03f,Dark));
            Bolt(b,-X*.042f,-X,.017f,Steel);
            b.Cylinder(P(-.036f,-.018f,.063f),P(0,-.018f,.063f),.015f,Iron,14);
            Bolt(b,P(-.036f,-.018f,.063f),-X,.01f);
            b.Cylinder(crankGrip-X*.06f,crankGrip+X*.07f,.015f,Iron,18);
            Knob(b,crankGrip,X,.091f,.022f,Black);
            ClippedBand(b,crankGrip-X*.048f,X,.024f,.01f,Red);
            ClippedBand(b,crankGrip+X*.048f,X,.024f,.009f,Iron);
            Bolt(b,crankGrip-X*.06f,-X,.01f);
        }

        static void Link(MeshBuild b)
        {
            b.BevelBox(Z*.5f,P(.023f,.015f,1),Iron,.004f);
            b.Box(Z*.5f-X*.012f,P(.002f,.005f,.71f),Dark);
        }
    }
}
