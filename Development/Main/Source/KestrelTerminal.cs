using UnityEngine;

namespace NOInfantry.Squads
{
    // The wing launches remotely. Its operator keeps both hands on the
    // transmitter, with no second aircraft and no competing interaction UI.
    internal static partial class VcsHands
    {
        internal sealed partial class LaunchRig
        {
            readonly Transform pressure,lamp;

            void TerminalPose(float lens,float breath,float draw,float settle,float dx,float dy,float t)
            {
                float tap=Ease(0,.044f,t)*(1-Ease(.054f,.117f,t));
                float stow=Ease(.052f,.166f,t);
                var location=new Vector3(.003f+.008f*dx+.045f*draw,
                    -.138f*lens-.28f*draw-.31f*stow+.012f*settle+.003f*breath-.005f*dy,
                    .368f-.045f*(draw+stow)-.002f*tap);
                var frame=Quaternion.Euler(18+3*dy+17*draw+26*stow+.6f*breath,
                    -3+2*dx-10*draw,-1.7f-1.6f*dx+12*draw+.31f*breath+4*stow);
                body.SetLocalPositionAndRotation(location,frame);
                pressure.localPosition=new Vector3(.075f,.008f,.005f*tap);
                // The lamp stays dark during the draw. A pending launch
                // flickers until the host either accepts or rejects it.
                var flight=VcsFpv.Find(Member.Owner);
                bool waiting=flight!=null&&flight.Pending>Time.unscaledTime;
                bool lit=draw<.32f&&(!waiting||Mathf.Repeat(Time.unscaledTime*6,1)<.58f);
                if(lamp.gameObject.activeSelf!=lit)lamp.gameObject.SetActive(lit);
                for(int s=-1;s<=1;s+=2)
                {
                    float press=s>0?tap:0;
                    var grip=new Vector3(.100f*s,-.032f,-.012f+.004f*press);
                    var angle=Quaternion.Euler(-90+3*press,-68,0);
                    (s<0?left:right).Hold(location+frame*grip,frame,angle,.035f+.15f*stow);
                }
            }
        }
    }

    // Reuse the local equipment mesh cache, paint atlas and engraved type.
    // Dimensions below are in millimetres on the transmitter's front panel.
    internal sealed partial class CannonModel
    {
        static Material readyLamp;
        static Vector3 Mm(float x,float y,float z)=>new Vector3(x,y,z)*.001f;
        internal static Transform KestrelTerminal(Transform view,out Transform pressure,out Transform lamp)
        {
            var shell=Part(view,"Kestrel field transmitter",Transmitter);
            shell.name="Kestrel / control unit";
            var stick=Part(shell,"Kestrel gimbal",Stick,Mm(-75,8,0));
            stick.name="Kestrel / left stick";
            pressure=Part(shell,"Kestrel gimbal",Stick,Mm(75,8,0));
            pressure.name="Kestrel / right stick";
            lamp=Part(shell,"Kestrel carrier lamp",m=>m.BevelBox(Mm(0,0,0),Mm(18,3,1),14,.0003f),Mm(0,14,-24));
            lamp.name="Kestrel / link lamp";
            if(!readyLamp)
            {
                readyLamp=VcsRifleGlass.CreateUnlit();
                if(readyLamp)
                {
                    readyLamp.name="Kestrel / receiver green";
                    var glow=new Color(.39f,1f,.19f,1);
                    if(readyLamp.HasProperty("_BaseColor"))readyLamp.SetColor("_BaseColor",glow);
                    if(readyLamp.HasProperty("_Color"))readyLamp.SetColor("_Color",glow);
                }
            }
            if(readyLamp)lamp.GetComponent<Renderer>().sharedMaterial=readyLamp;
            return shell;
        }
        static void Transmitter(MeshBuild m)
        {
            void Panel(float x,float y,float z,float w,float h,float d,int paint,float cut=1.5f)
                =>m.BevelBox(Mm(x,y,z),Mm(w,h,d),paint,cut*.001f);
            void Disc(float x,float y,float back,float front,float r,int paint,int n=24)
                =>m.Cylinder(Mm(x,y,back),Mm(x,y,front),r*.001f,paint,n);
            // Replaceable rubber corner covers, a recessed face and a
            // narrow waterproof joint between the two case mouldings.
            Panel(0,0,1,228,104,34,2,9);
            Panel(0,0,1,229,105,4,15);
            Panel(0,1,-14,219,98,10,1,3);
            Panel(0,33,-19,94,23,5,15);
            Panel(0,33,-21,89,19,3,2);
            Stamp(m,"KESTREL",Mm(0,33,-22.9f),X,Y,.013f,14);
            Panel(0,14,-21,27,6,5,15);
            Panel(0,-14,-19,62,38,5,2);
            for(int i=0;i<6;i++)Panel(0,-1-5*i,-21.6f,45,2.1f,1.3f,15,.4f);
            Panel(0,-40,-19,38,7,5,10);
            Panel(0,-40,-21.4f,29,3,1,15,.3f);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*75;
                Panel(s*101,-13,0,32,89,40,15,8);
                for(int j=0;j<7;j++)Panel(111*s,-42+j*9,-3,15,4,32,2);
                Panel(103*s,37,0,27,31,37,2,5);
                foreach(int y in new[]{-41,41})
                {
                    Disc(101*s,y,-18,-21,4,15,12);
                    Disc(101*s,y,-21,-22,2.7f,10,10);
                    Disc(101*s,y,-22,-22.4f,1.5f,15,6);
                }
                // Nested circular collars and a concertina boot around each stick.
                Disc(x,8,-17,-22,30,2,40);
                Disc(x,8,-22,-23,27,10,40);
                Disc(x,8,-23,-24,24.5f,15,40);
                Disc(x,8,-24,-25,19,2,32);
                Disc(x,8,-25,-26,15,15,32);
                Disc(x,8,-26,-27,11,2,24);
                for(int k=0;k<4;k++)
                {
                    float a=k*Mathf.PI*.5f;
                    m.Box(Mm(x+26*Mathf.Sin(a),8+26*Mathf.Cos(a),-23.2f),
                        Mm(1.7f,2.6f,.7f),14,Quaternion.Euler(0,0,-k*90));
                }
                Panel(63*s,-36,-18,31,9,5,2);
                for(int j=-2;j<=2;j++)Panel(63*s+5*j,-36,-21,2.4f,5,2,10,.4f);
                // Hinged blade antennas with a moulded foot and a bright index band.
                Panel(73*s,52,2,23,15,20,15,3);
                Disc(73*s,53,-7,-13,6,10,16);
                Disc(73*s,53,-13,-13.6f,3,15,6);
                var axis=Quaternion.Euler(5,0,-s*13);
                void Blade(float height,float width,float length,float depth,int paint)
                    =>m.Box(Mm(73*s,53,2)+axis*Mm(0,height,0),Mm(width,length,depth),paint,axis);
                Blade(10,12,17,11,10);
                Blade(46,14,62,8,2);
                Blade(23,14.4f,4,8.4f,12);
                Blade(50,9,42,8.4f,15);
                Blade(77,12,3,7,15);
            }
        }
        static void Stick(MeshBuild m)
        {
            void Layer(float a,float b,float r,int paint)
                =>m.Cylinder(Mm(0,0,a),Mm(0,0,b),r*.001f,paint,20);
            Layer(-19,-38,3.8f,6);
            Layer(-30,-34,5.2f,10);
            Layer(-35,-38,8,2);
            Layer(-38,-43,10.5f,15);
            Layer(-43,-44,8,2);
            for(int i=0;i<16;i++)
            {
                var axis=Quaternion.Euler(0,0,22.5f*i);
                m.Box(axis*Mm(9,0,-42),Mm(2.4f,1.5f,4.7f),2,axis);
            }
        }
    }
}
