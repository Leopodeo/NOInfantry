using UnityEngine;

namespace NOInfantry.Squads
{
    // All parts are renderer-only. They never add a collider below a moving
    // carriage, or alter the transforms that the native turret uses to fire.
    internal static class StationFurniture
    {
        private static readonly Vector3 U=Vector3.up,F=Vector3.forward,R=Vector3.right;
        private static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);

        internal static void TractorSeat(MeshBuild m)
        {
            // Suspended pan, low back pad, two tread plates and stirrups.
            m.Beam(P(0,.35f,.48f),P(0,.366f,-.1f),.077f,1);
            m.Cylinder(U*.356f,U*.493f,.059f,2);
            m.Cylinder(U*.422f,U*.505f,.04f,6);
            m.Box(P(0,.50f,-.036f),P(.415f,.052f,.374f),1);
            m.Box(P(0,.529f,-.028f),P(.377f,.041f,.349f),2);
            m.Box(P(0,.674f,-.224f),P(.323f,.231f,.054f),1,Quaternion.Euler(-9,0,0));
            m.Box(P(0,.677f,-.189f),P(.31f,.193f,.033f),2,Quaternion.Euler(-9,0,0));
            for(int sign=-1;sign<=1;sign+=2)
            {
                float x=.139f*sign;
                m.Beam(P(x,.351f,0),P(x,.462f,-.202f),.031f,10);
                m.Beam(P(x,.429f,-.2f),P(x,.764f,-.25f),.032f,1);
                m.Cylinder(P(x,.514f,-.218f)-R*.024f,P(x,.514f,-.218f)+R*.024f,.023f,6,9);
                m.Beam(P(0,.35f,.18f),P(x,.125f,.27f),.033f,1);
                m.Box(P(x,.106f,.333f),P(.171f,.022f,.296f),2);
                for(int j=0;j<7;j++)m.Box(P(x,.119f,.212f+j*.039f),P(.164f,.009f,.012f),10);
                m.Box(P(x,.143f,.475f),P(.159f,.075f,.014f),1);
            }
        }

        internal static void Yoke(MeshBuild m,bool feed,bool large)=>BuildYoke(m,feed,large,false);
        internal static void PortableYoke(MeshBuild m)=>BuildYoke(m,false,false,true);
        static void BuildYoke(MeshBuild m,bool feed,bool large,bool portable)
        {
            float h=large?1.154f:1.034f,z=large?.418f:.405f;
            var hub=P(0,h,z);
            var col=P(0,.42f,z+.127f);
            m.Cylinder(col,col+U*(h-.52f),.042f,1,10);
            m.Cylinder(col+U*(h-.63f),col+U*(h-.392f),.032f,10,10);
            m.Beam(col+U*(h-.422f),hub,.051f,2);
            m.Beam(P(0,.421f,z+.13f),P(0,.421f,z+.35f),.055f,1);
            if(feed&&large)
            {
                // A manual wheel and level instead of the autocannon belt.
                var axle=hub+F*.083f;
                EquipmentGeometry.Ring(m,axle,axle+F*.029f,.17f,.144f,1,2,24);
                for(int i=0;i<5;i++)
                {
                    var v=Quaternion.AngleAxis(i*72,Vector3.forward)*R;
                    m.Beam(axle,axle+v*.152f,.019f,1);
                }
                m.Cylinder(axle-F*.036f,axle+F*.112f,.035f,10,12);
                m.Box(hub+P(0,-.124f,.162f),P(.316f,.096f,.16f),1);
                m.Box(hub+P(0,-.086f,.093f),P(.186f,.043f,.049f),2);
                for(int i=-3;i<=3;i++)
                    m.Box(hub+P(i*.022f,-.082f,.067f),P(.004f,i==0?.019f:.013f,.004f),13);
            }
            else if(feed)
            {
                m.Box(hub+P(0,-.074f,.064f),P(.39f,.128f,.265f),1);
                m.Box(hub+P(0,-.003f,.075f),P(.399f,.02f,.278f),2);
                for(int j=-4;j<=4;j++)
                {
                    var p=hub+P(j*.039f,.018f,.068f);
                    m.Cylinder(p-F*.088f,p+F*.058f,.016f,8,7);
                    m.Frustum(p+F*.052f,p+F*.094f,.015f,.005f,10,7);
                }
            }
            else if(portable)MortarConsoleArt.Build(m);
            else
            {
                var screen=hub+P(0,.094f,.106f);
                m.Box(screen,P(.224f,.159f,.087f),1,Quaternion.Euler(-13f,0,0));
                m.Box(screen-F*.044f,P(.208f,.133f,.012f),15,Quaternion.Euler(-13f,0,0));
                m.Box(screen-F*.051f,P(.178f,.111f,.012f),4,Quaternion.Euler(-13f,0,0));
                m.Box(screen-F*.061f,P(.109f,.004f,.007f),5);
                m.Box(screen-F*.062f,P(.004f,.065f,.007f),5,Quaternion.Euler(-13f,0,0));
                for(int i=0;i<5;i++)
                    m.Box(hub+P(-.072f+i*.036f,.009f,.019f),P(.021f,.012f,.02f),i==0?9:10);
            }
            m.Cylinder(hub-R*.158f-U*.075f,hub+R*.158f-U*.075f,.016f,2);
            for(int s=-1;s<=1;s+=2)
            {
                var grip=hub+R*(.137f*s);
                m.Cylinder(grip-U*.075f,grip+U*.065f,.019f,2,10);
                m.Cylinder(grip+U*.061f,grip+U*.075f,.021f,10,10);
                m.Box(grip+P(0,.056f,-.018f),P(.022f,.013f,.009f),s<0?8:9);
            }
        }

        internal static void Cradle(MeshBuild m)
        {
            foreach(float sign in new[]{-1f,1f})
            {
                var at=P(.121f*sign,.99f,.389f);
                m.Beam(P(.231f*sign,.275f,.436f),at,.035f,1);
                m.Beam(at,P(.16f*sign,.568f,1.35f),.058f,1);
                m.Beam(at-F*.251f,at+F*.626f,.038f,10);
                for(int j=0;j<6;j++)
                {
                    var p=at+F*(j*.159f-.176f);
                    m.Cylinder(p+U*.044f,p+U*.075f,.024f,2,10);
                }
            }
            m.Box(P(0,.98f,.54f),P(.272f,.049f,.875f),1);
            m.Box(P(0,1.018f,.54f),P(.175f,.029f,.862f),2);
        }

        internal static void DummyRound(MeshBuild m)
        {
            m.Cylinder(F*-.27f,F*.154f,.077f,1,16);
            m.Frustum(F*.151f,F*.291f,.077f,.03f,0,16);
            m.Frustum(F*.291f,F*.341f,.03f,.012f,6,14);
            m.Cylinder(F*-.24f,F*-.21f,.081f,8,16);
            m.Cylinder(F*.124f,F*.14f,.079f,9,16);
            m.Cylinder(-F*.275f,-F*.27f,.071f,10,16);
        }
    }
}