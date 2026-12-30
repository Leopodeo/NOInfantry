using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        static void Station(MeshBuild b)
        {
            // Fixed pedestals meet the existing native pivot and the shield
            // tie points. A low fork leaves room for the gunner's centre view.
            for(int s=-1;s<=1;s+=2)
            {
                var side=X*s;
                var journal=P(0,.908f,0);
                Casting(b,side*.287f,Z*s,Y,.06f,.007f,Paint,Olive,
                    (-.116f*s,.602f),(.117f*s,.602f),(.131f*s,.628f),(.096f*s,.71f),
                    (.062f*s,.901f),(.037f*s,.946f),(-.045f*s,.944f),(-.071f*s,.902f),
                    (-.076f*s,.751f),(-.135f*s,.647f));
                b.BevelBox(P(.26f*s,.613f,0),P(.126f,.036f,.27f),Paint,.008f);
                b.Beam(P(.248f*s,.624f,-.103f),P(.264f*s,.868f,-.026f),.034f,Iron);
                for(int j=0;j<2;j++)
                    Bolt(b,P(.3f*s,.632f,-.108f+j*.212f),Y,.012f,Iron);
                Turn(b,journal,side,24,(.236f,.078f,Paint),(.25f,.088f,Dark),(.282f,.088f,Paint),
                    (.295f,.085f,Olive),(.295f,.068f,Iron),(.302f,.065f,Iron),
                    (.311f,.061f,Dark),(.314f,.047f,Olive),(.314f,0,Paint));
                Bolt(b,journal+.314f*side,side,.024f);
                for(int i=0;i<6;i++)Bolt(b,journal+.296f*side+Quaternion.AngleAxis(i*60,X)*Y*.076f,side,.008f,Dark);
                var stay=P(.263f*s,.676f,0);
                var end=P(.448f*s,.834f,.297f);
                b.Cylinder(stay,end,.022f,Paint,14);
                b.Cylinder(Vector3.Lerp(stay,end,.54f),Vector3.Lerp(stay,end,.67f),.026f,Dark,12);
                Bolt(b,stay-.112f*Z,-Z,.014f,Iron);
                var rise=P(.287f*s,.732f,.024f);
                var knee=P(.273f*s,1.121f,.224f);
                var head=P(.297f*s,1.123f,.319f);
                b.Cylinder(rise,knee,.014f,Olive,12);
                b.Cylinder(knee,head,.014f,Paint,12);
                b.Cylinder(knee-side*.023f,knee+side*.023f,.019f,Iron,12);
                Bolt(b,knee+side*.023f,side,.011f,Steel);
                b.BevelBox(head-.029f*Z,P(.057f,.072f,.028f),Paint,.006f);
                Bolt(b,head-.043f*Z,-Z,.01f,Steel);
                var lo=Vector3.Lerp(rise,knee,.59f);
                var hi=Vector3.Lerp(rise,knee,.77f);
                b.Cylinder(lo,hi,.018f,Iron,12);
                b.Cylinder(hi,Vector3.Lerp(rise,knee,.81f),.02f,Dark,8);
            }
            Handwheel(b);
            Telescope(b);
        }

        static void Handwheel(MeshBuild b)
        {
            var hub=P(-.364f,.884f,-.257f);
            // Cast gearbox below the pivot, with a dress ring and index.
            Casting(b,-.12f*Z,X,Y,.202f,.009f,Paint,Olive,(-.423f,.695f),(-.327f,.695f),
                (-.27f,.751f),(-.262f,.856f),(-.309f,.934f),(-.398f,.959f),
                (-.437f,.921f),(-.448f,.798f));
            b.BevelBox(P(-.365f,.755f,-.121f),P(.082f,.043f,.007f),Dark,.003f);
            Stamp(b,"A-4",P(-.365f,.755f,-.125f),X,Y,.018f,Fawn);
            Turn(b,hub,Z,28,(.002f,.021f,Dark),(.03f,.031f,Iron),(.043f,.039f,Dark),
                (.052f,.05f,Paint),(.07f,.062f,Olive),(.076f,.068f,Dark),(.097f,.068f,Iron),
                (.107f,.065f,Dark),(.119f,.071f,Paint),(.146f,.077f,Paint),(.162f,.077f,Iron));
            // Rounded rim, dished spokes and the assistant's steadying grip.
            Turn(b,hub,Z,36,(-.008f,.093f,Dark),(-.012f,.097f,Iron),
                (-.012f,.106f,Dark),(-.008f,.111f,Dark),(.004f,.112f,Paint),
                (.011f,.109f,Dark),(.013f,.103f,Dark),(.011f,.096f,Iron),
                (.004f,.092f,Iron),(-.008f,.093f,Paint));
            for(int i=0;i<3;i++)
            {
                var q=Quaternion.AngleAxis(i*120+30,Z);
                Casting(b,hub-Z*.004f,q*X,q*Y,.018f,.002f,Paint,Iron,
                    (-.016f,.017f),(.016f,.019f),(.01f,.067f),(.017f,.101f),
                    (-.011f,.101f),(-.009f,.077f));
            }
            Turn(b,hub,Z,20,(-.022f,0,Dark),(-.022f,.023f,Iron),(-.016f,.03f,Dark),
                (-.006f,.034f,Paint),(.01f,.034f,Paint),(.016f,.027f,Iron),(.026f,.024f,Iron));
            Bolt(b,hub-Z*.022f,-Z,.015f,Steel);
            var pin=hub+P(-.05f,.0866f,0);
            b.Cylinder(pin,pin-Z*.112f,.011f,Steel,12);
            Knob(b,pin-Z*.062f,Z,.079f,.016f,Dark);
            for(int i=-7;i<=7;i++)
            {
                var tick=Quaternion.AngleAxis(i*7,Z)*Y;
                var p=hub-.0127f*Z;
                b.Beam(p+tick*.109f,p+tick*(i%3==0?.096f:.102f),.0025f,i==0?Red:Ink);
            }

            // This loop stays on the carriage when the operating arm moves.
            var mount=P(-.395f,.758f,-.076f);
            b.BevelBox(mount,P(.077f,.093f,.076f),Olive,.008f);
            foreach(float y in new[]{.7f,.85f})
            {
                var start=P(-.395f,.758f+(y-.775f)*.39f,-.107f);
                var end=P(-.627f,y,-.43f);
                Cable(b,.016f,Paint,start,P(-.457f,y,-.222f),P(-.602f,y,-.43f),end);
                Bolt(b,start-X*.027f-Z*.008f,-Z,.007f);
                b.Ellipsoid(end,P(.017f,.017f,.017f),Iron,12,6);
            }
            b.Cylinder(P(-.627f,.699f,-.43f),P(-.627f,.851f,-.43f),.014f,Iron,14);
            Knob(b,P(-.627f,.775f,-.43f),Y,.106f,.021f,Dark);
        }

        static void Telescope(MeshBuild b)
        {
            // A compact optical head mounted above the laying wheel. The
            // centre sight line remains to its right, at x=-.292.
            var post=P(-.422f,1f,0);
            Turn(b,post,Y,20,(-.132f,.041f,Paint),(-.08f,.041f,Iron),(-.062f,.044f,Paint),
                (-.052f,.046f,Dark),(-.044f,.054f,Iron),(-.027f,.054f,Paint),
                (-.023f,.047f,Iron),(-.018f,.045f,Dark),(.016f,.045f,Paint),
                (.022f,.042f,Iron),(.032f,.037f,Paint),(.063f,.037f,Olive),(.075f,.031f,Dark),
                (.12f,.031f,Iron));
            for(int i=0;i<18;i++)
            {
                var q=Quaternion.AngleAxis(i*10,Y);
                b.Box(post+q*P(-.045f,.004f,0),P(.002f,i%3==0?.014f:.007f,.002f),Ink,q);
            }
            var crown=P(-.422f,1.149f,0);
            Turn(b,crown,Z,28,(-.18f,.016f,Black),(-.201f,.028f,Dark),(-.212f,.034f,Black),
                (-.213f,.042f,Dark),(-.21f,.047f,Dark),(-.198f,.045f,Dark),(-.174f,.033f,Black),
                (-.158f,.031f,Dark),(-.154f,.038f,Iron),(-.126f,.038f,Paint),
                (-.114f,.041f,Dark),(-.096f,.041f,Iron),(-.09f,.047f,Paint),(-.072f,.054f,Olive),
                (.015f,.054f,Paint),(.032f,.047f,Iron),(.038f,.051f,Dark),(.093f,.051f,Paint),
                (.097f,.05f,Iron),(.097f,.046f,Iron),(.075f,.046f,Black));
            b.Cylinder(crown-Z*.18f,crown-Z*.177f,.021f,Blue,26);
            b.Cylinder(crown-Z*.181f,crown-Z*.18f,.014f,Glass,24);
            b.Cylinder(crown+Z*.069f,crown+Z*.077f,.047f,Blue,20);
            for(int i=0;i<18;i++)
            {
                var q=Quaternion.AngleAxis(i*20,Z);
                b.Box(crown+q*P(0,.038f,-.14f),P(.005f,.003f,.019f),Dark,q);
            }
            b.Cylinder(post+P(0,.065f,0),post+P(0,.065f,-.081f),.029f,Iron,18);
            Dial(b,post+P(0,.065f,-.104f),.036f,36);
            b.Cylinder(post+P(-.034f,.046f,0),post+P(-.101f,.046f,0),.017f,Iron,16);
            Knob(b,post+P(-.086f,.046f,0),X,.046f,.024f,Dark);
            Cable(b,.007f,Dark,post+P(-.032f,.042f,.018f),P(-.586f,1.032f,.074f),
                P(-.531f,.847f,.056f),P(-.354f,.815f,.046f));
            Cable(b,.005f,Iron,post+P(-.032f,.047f,.018f),P(-.578f,1.021f,.076f),
                P(-.512f,.868f,.074f),P(-.356f,.808f,.04f));
        }

        static void Guide(MeshBuild b)
        {
            // Fixed catch pouch in the left shadow of the breech. Its canvas
            // has a pressed oval rim and narrows into a sewn, weighted bottom.
            // There are no shelves or frames between the hands and the port.
            var c=P(-.162f,.020f,-.351f);
            var p=P(-.146f,-.036f,.027f);
            for(int s=-1;s<=1;s+=2)
            {
                var tie=c+P(.099f*s,-.013f,.06f);
                Cable(b,.008f,Paint,p,p+P(.04f*s,-.056f,-.097f),tie+P(0,-.015f,.081f),tie);
                b.Cylinder(tie-Y*.022f,tie+Y*.006f,.011f,Iron,10);
            }
            const int n=28;
            Vector3 Fold(int j,float depth,float sz=1)
            {
                float a=j*(Mathf.PI*2/n),wave=Mathf.Sin(a*5+depth*3),pull=Mathf.Sin(a*2);
                float size=sz*(1-.28f*depth+.072f*depth*wave);
                return c+P(.108f*size*Mathf.Cos(a)-.017f*depth,
                    -.179f*depth+pull*.004f-.003f*wave*depth,.133f*size*Mathf.Sin(a)+.038f*depth);
            }
            for(int j=0;j<n;j++)
            {
                for(int h=0;h<4;h++)
                {
                    float lo=h*.25f,hi=lo+.25f;
                    var a=Fold(j,lo);var q=Fold(j+1,lo);
                    var d=Fold(j,hi);var e=Fold(j+1,hi);
                    b.Quad(a,q,e,d,j%7==0?Web:Canvas);
                    b.Quad(q,a,d,e,Dark);
                }
                b.Quad(Fold(j,0,1.038f),Fold(j+1,0,1.038f),Fold(j+1,.125f,1.043f),Fold(j,.125f,1.043f),Web);
                b.Quad(Fold(j,0,.955f),Fold(j+1,0,.955f),Fold(j+1,0,1.043f),Fold(j,0,1.043f),Cloth);
                for(float h=.14f;h<.95f;h+=.8f)
                    b.Quad(Fold(j,h,1.027f),Fold(j+1,h,1.027f),Fold(j+1,h+.015f,1.027f),Fold(j,h+.015f,1.027f),Cloth);
            }
            // Close the lining exactly against the last sewn loop.
            var floor=c+P(-.017f,-.185f,.038f);
            for(int j=0;j<n;j++)
            {
                var a=Fold(j,1);var d=Fold(j+1,1);
                b.Tri(floor,d,a,Black);b.Tri(floor,a,d,Web);
                var edge=Fold(j,0);var next=Fold(j+1,0);
                b.Cylinder(edge,next,.0045f,Web,7);
            }
        }

        static void BaseCap(MeshBuild b,float head,bool spent)
        {
            var a=Z*head;
            int metal=spent?Buff:Brass;
            Turn(b,a,Z,32,(.006f,0,Black),(.006f,.009f,Dark),(.002f,.011f,Steel),
                (.001f,.014f,Iron),(.001f,.019f,metal),(.003f,.019f,Dark),
                (.003f,.021f,Dark),(.001f,.023f,Buff),(.001f,.046f,metal),
                (.0025f,.048f,Dark),(.0025f,.05f,Dark),(0,.052f,Buff),
                (0,.06f,metal),(.002f,.062f,Buff),(.009f,.062f,metal),
                (.012f,.056f,Buff),(.013f,.052f,Dark),(.017f,.052f,Iron),
                (.018f,.056f,Buff),(.02f,.057f,metal),(.027f,.057f,metal));
            b.Cylinder(a+Z*.003f,a+Z*.007f,.009f,spent?Black:Iron,18);
            if(!spent)b.Cylinder(a+Z*.0027f,a+Z*.0032f,.005f,Steel,16);
            Stamp(b,"120",a+Y*.033f,X,Y,.011f,Dark);
            Stamp(b,"28",a-Y*.034f,-X,-Y,.009f,Dark);
            for(int i=-1;i<=1;i+=2)
            {
                var p=a+X*(i*.036f);
                b.Cylinder(p-Z*.00025f,p+Z*.0016f,.004f,Dark,12);
                b.Cylinder(p-Z*.00042f,p,.002f,Buff,8);
            }
        }

        static void Spent(MeshBuild b)
        {
            BaseCap(b,0,true);
            Turn(b,Vector3.zero,Z,32,(.026f,.057f,Buff),(.036f,.057f,Buff),
                (.056f,.055f,Buff),(.074f,.055f,Iron),(.086f,.054f,Dark),(.095f,.055f,Dark),
                (.099f,.053f,Iron),(.099f,.049f,Iron),(.071f,.049f,Black),
                (.027f,.048f,Black),(.027f,0,Dark));
            for(int i=0;i<7;i++)
            {
                var q=Quaternion.AngleAxis(i*51.43f,Z);
                b.Box(q*P(0,.055f,.077f),P(.004f,.0014f,.02f),Dark,q);
            }
        }

        static void Shell(MeshBuild b)
        {
            BaseCap(b,-Half,false);
            // Drawn case, neck, machined bands and curved painted ogive.
            // The body and its data markings turn together in the hands.
            Turn(b,Vector3.zero,Z,36,(-.24f,.057f,Buff),(-.231f,.057f,Buff),(-.226f,.0564f,Brass),
                (-.209f,.0564f,Brass),(-.206f,.056f,Buff),(-.068f,.055f,Buff),(-.057f,.055f,Brass),
                (-.048f,.054f,Buff),(-.038f,.051f,Brass),(-.019f,.051f,Buff),(-.016f,.052f,Brass),
                (-.011f,.052f,Brass),(-.008f,.05f,Dark),(-.002f,.05f,Iron),(.002f,.053f,Iron),
                (.009f,.053f,Buff),(.013f,.052f,Dark),(.023f,.052f,Paint),(.106f,.052f,Paint),
                (.113f,.0516f,Olive),(.124f,.051f,Brass),(.137f,.0505f,Paint),
                (.156f,.049f,Paint),(.177f,.0464f,Paint),(.194f,.042f,Paint),
                (.215f,.0345f,Paint),(.229f,.028f,Paint),(.23f,.025f,Dark),
                (.234f,.025f,Iron),(.245f,.0215f,Iron),(.249f,.0195f,Steel),
                (.255f,.015f,Iron),(.262f,.009f,Iron),(Half,.005f,Dark),(Half,0,Dark));
            for(int i=0;i<3;i++)
            {
                var q=Quaternion.AngleAxis(37+i*120,Z);
                var n=q*Y;
                Stamp(b,"120 HE",n*.0526f+Z*.067f,-Z,q*X,.017f,Ink,.0526f);
                Stamp(b,"LOT 28",n*.0564f-Z*.127f,-Z,q*X,.012f,Dark,.056f);
            }
        }

        static void Guided(MeshBuild b)
        {
            BaseCap(b,-Half,false);
            Turn(b,Vector3.zero,Z,36,(-.24f,.057f,Iron),(-.216f,.057f,Iron),
                (-.21f,.054f,Dark),(-.154f,.054f,Paint),(-.152f,.055f,Iron),
                (-.142f,.055f,Iron),(-.14f,.053f,Dark),(-.015f,.053f,Dark),
                (-.012f,.055f,Iron),(.004f,.055f,Iron),(.008f,.054f,Dark),
                (.036f,.054f,Olive),(.045f,.054f,Buff),(.054f,.054f,Iron),
                (.136f,.054f,Paint),(.14f,.054f,Red),(.144f,.054f,Dark),
                (.163f,.053f,Olive),(.196f,.048f,Olive),(.221f,.042f,Paint),(.237f,.035f,Paint),
                (.244f,.029f,Dark),(.246f,.027f,Iron),(.249f,.026f,Iron),(.25f,.024f,Dark),
                (.256f,.022f,Blue),(.262f,.015f,Blue),(Half,.004f,Glass),(Half,0,Glass));
            for(int i=0;i<4;i++)
            {
                var q=Quaternion.AngleAxis(i*90,Z);
                b.Box(q*P(0,.053f,-.077f),P(.015f,.004f,.112f),Iron,q);
                b.Box(q*P(0,.055f,-.077f),P(.006f,.002f,.102f),Paint,q);
            }
            for(int i=0;i<3;i++)
            {
                var q=Quaternion.AngleAxis(37+i*120,Z);
                Stamp(b,"AT 145",q*Y*.0547f+Z*.097f,-Z,q*X,.016f,Ink,.0547f);
            }
        }
    }
}
