using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        internal sealed partial class HowitzerBody
        {
            // Centre pivots are shared with the glove and handoff poses.
            static void ShellMesh(MeshBuild b)
            {
                Turn(b,Vector3.zero,Z,40,
                    (-.336f,0,Iron),(-.336f,.034f,Dark),(-.334f,.041f,Steel),
                    (-.334f,.058f,Olive),(-.332f,.063f,Iron),(-.286f,.073f,Olive),
                    (-.271f,.073f,Paint),(-.269f,.076f,Brass),(-.254f,.076f,Brass),
                    (-.252f,.075f,Olive),(-.246f,.075f,Olive),(-.245f,.076f,Brass),
                    (-.23f,.076f,Brass),(-.228f,.074f,Olive),(-.188f,.0745f,Paint),
                    (-.181f,.0745f,Olive),(-.179f,.073f,Dark),(-.172f,.073f,Iron),
                    (-.169f,.075f,Olive),(.083f,.075f,Olive),(.096f,.0746f,Buff),
                    (.106f,.074f,Olive),(.11f,.0738f,Buff),(.132f,.0716f,Olive),
                    (.155f,.068f,Olive),(.178f,.063f,Olive),(.196f,.0585f,Olive),
                    (.213f,.0536f,Olive),(.235f,.0459f,Olive),(.255f,.038f,Olive),
                    (.267f,.033f,Dark),(.27f,.033f,Steel),(.276f,.032f,Iron),
                    (.281f,.029f,Steel),(.301f,.024f,Iron),(.302f,.0235f,Dark),
                    (.305f,.0235f,Steel),(.324f,.018f,Iron),(.332f,.0128f,Glass),
                    (.335f,.008f,Dark),(.336f,0,Glass));
                for(int i=0;i<4;i++)
                {
                    var q=Quaternion.AngleAxis(i*90,Z);
                    b.Box(q*P(0,.031f,.271f),P(.019f,.004f,.007f),Dark,q);
                    b.Box(q*P(0,.063f,-.322f),P(.014f,.004f,.011f),Iron,q);
                    Bolt(b,q*Y*.047f-Z*.335f,-Z,.0033f,Iron);
                }
                Stamp(b,"HE",P(0,0,-.3364f),X,Y,.023f,Ink);
                for(int i=0;i<3;i++)
                {
                    var q=Quaternion.AngleAxis(i*120,Z);
                    Stamp(b,"155 MM   HE",q*Y*.0756f-Z*.051f,-Z,q*X,.022f,Buff,.0756f);
                    Stamp(b,"HE    04 2816",q*P(-.0253f,.0713f,-.043f),-Z,q*Quaternion.AngleAxis(19.5f,Z)*X,
                        .012f,Ink,.0756f);
                    b.Box(q*P(0,.0752f,.064f),P(.021f,.0009f,.004f),Buff,q);
                }
            }

            static void ChargeMesh(MeshBuild b)
            {
                // Three softly stepped modules within a bound textile jacket.
                // Colour and profile distinguish this item even at low light.
                for(int i=-1;i<=1;i++)
                {
                    var c=Z*(.096f*i);
                    Turn(b,c,Z,32,(-.048f,0,Fawn),(-.048f,.047f,Fawn),
                        (-.046f,.059f,Canvas),(-.042f,.066f,Cloth),(-.034f,.07f,Fawn),
                        (-.017f,.072f,Fawn),(.008f,.0725f,Fawn),(.027f,.0716f,Fawn),
                        (.038f,.069f,Cloth),(.044f,.064f,Fawn),(.048f,.056f,Canvas),(.048f,0,Cloth));
                    Turn(b,c,Z,30,(-.024f,.0705f,Web),(-.022f,.0726f,Web),
                        (-.011f,.0731f,Canvas),(-.009f,.071f,Web));
                    Turn(b,c,Z,30,(.02f,.071f,Cloth),(.022f,.0731f,Cloth),
                        (.027f,.073f,Canvas),(.029f,.071f,Web));
                    for(int j=0;j<4;j++)
                    {
                        var q=Quaternion.AngleAxis(j*90,Z);
                        b.Box(q*Y*.0722f+c,P(.014f,.002f,.096f),Web,q);
                        b.Box(q*Y*.0735f+c-Z*.016f,P(.017f,.0015f,.012f),Canvas,q);
                        b.Box(q*Y*.0735f+c,P(.001f,.001f,.084f),Fawn,q);
                    }
                }
                for(int i=0;i<4;i++)
                {
                    var q=Quaternion.AngleAxis(45+90*i,Z);
                    Stamp(b,"155   M",q*Y*.0734f,-Z,q*X,.019f,Dark,.0734f);
                }
                b.Cylinder(-Z*.141f,-Z*.145f,.043f,Web,26);
                b.Cylinder(-Z*.144f,-Z*.146f,.035f,Fawn,26);
                Stamp(b,"155",P(0,0,-.1466f),X,Y,.015f,Iron);
            }

            static void OpenCase(MeshBuild b)
            {
                // An open shipping case on the ground, with the carrier
                // rails under the round. No lid or latch blocks the hand.
                b.BevelBox(P(0,-.213f,0),P(.367f,.198f,.805f),Olive,.018f);
                b.BevelBox(P(0,-.102f,0),P(.373f,.023f,.813f),Paint,.007f);
                b.Box(P(0,-.091f,0),P(.331f,.009f,.776f),Black);
                for(int s=-1;s<=1;s+=2)
                {
                    var side=s*X;
                    b.BevelBox(P(.174f*s,-.056f,0),P(.023f,.099f,.802f),Olive,.005f);
                    b.Box(P(.174f*s,-.008f,0),P(.027f,.01f,.804f),Iron);
                    b.BevelBox(P(0,-.06f,.39f*s),P(.351f,.096f,.026f),Olive,.005f);
                    b.Box(P(0,-.012f,.39f*s),P(.358f,.01f,.032f),Iron);
                    b.BevelBox(P(0,-.323f,.298f*s),P(.354f,.041f,.068f),Iron,.009f);
                    b.Box(P(.167f*s,-.218f,0),P(.032f,.181f,.765f),Paint);
                    for(int a=-1;a<=1;a+=2)
                    {
                        var rib=P(.182f*s,-.165f,.306f*a);
                        b.BevelBox(rib,P(.019f,.306f,.045f),Iron,.004f);
                        Bolt(b,rib+side*.01f+Y*.114f,side,.007f);
                        Bolt(b,rib+side*.01f-Y*.116f,side,.007f);
                        b.Box(P(.054f*s,-.068f,.191f*a),P(.058f,.029f,.081f),Dark,
                            Quaternion.AngleAxis(s*31,Z));
                    }
                }
                b.BevelBox(P(0,-.209f,-.405f),P(.287f,.101f,.008f),Paint,.003f);
                Stamp(b,"155   HE",P(0,-.195f,-.410f),X,Y,.028f,Ink);
                Stamp(b,"LOT 04 2816",P(0,-.233f,-.410f),X,Y,.013f,Buff);
            }
        }
    }
}
