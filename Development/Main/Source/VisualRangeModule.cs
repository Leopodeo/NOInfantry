using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        // Receiver-space centre of the recessed glass, normal -Z. Both the
        // bezel and the lit segments use this single, unrotated reference.
        internal static Vector3 RangeWindow(bool prism)=>prism?
            P(.02950f,.09788f,.1704f):P(.0524f,.09406f,.120f);
        internal static Vector2 RangeSize(bool prism)=>prism?
            new Vector2(.00922f,.00303f):new Vector2(.01332f,.0044f);

        // The entire unlit instrument, shoe, battery and lead are baked
        // into the cached optic mesh. Only the readout needs its own draw.
        static void RangeModule(MeshBuild b,bool prism)
        {
            var face=RangeWindow(prism);var size=RangeSize(prism);
            float scale=prism?1f:1.445f;
            Vector3 At(float x,float y,float z)=>face+MM(x,y,z)*scale;
            void Part(float x,float y,float z,float w,float h,float d,int paint,float cut)=>
                b.BevelBox(At(x,y,z),MM(w,h,d)*scale,paint,cut*.001f*scale);

            // The compact unit keys into the fixed ocular housing. On the
            // variable optic the two-piece cantilever is anchored beyond the
            // rotating ring, clear of the entire sweep of its throw lever.
            if(prism)
            {
                b.BevelBox(MM(23.95f,97.6f,175.45f),MM(6.7f,4.2f,9.1f),2,.00052f);
                b.BevelBox(MM(25.15f,97.7f,179.6f),MM(7.7f,5.9f,10.4f),2,.00065f);
                SocketCap(b,MM(25.5f,100.63f,181.6f),Vector3.up,.00116f);
            }
            else
            {
                b.BevelBox(MM(35.9f,93.65f,142.1f),MM(28.8f,6.4f,10.4f),2,.00115f);
                b.BevelBox(MM(48.9f,93.65f,135.42f),MM(8.15f,6.3f,21.5f),2,.00105f);
                b.BevelBox(MM(38.1f,96.9f,142),MM(20.3f,1.35f,6.3f),1,.00038f);
                for(int s=-1;s<=1;s+=2)
                    SocketCap(b,MM(38.1f+s*7.9f,97.56f,142),Vector3.up,.00152f);
            }
            Part(0,0,4.65f,10.42f,3.98f,4.55f,2,.48f);
            Part(.42f,0,6.93f,8.35f,3.59f,1.12f,1,.28f);
            Part(.42f,0,7.57f,7.06f,2.77f,.31f,2,.10f);
            // Recessed smoked glass. The opening flares toward the observer
            // so that a right-side window stays legible even under recoil.
            float rx=size.x*.5f,ry=size.y*.5f;
            var xAxis=Vector3.right*(rx+.000085f*scale);
            var yAxis=Vector3.up*(ry+.000085f*scale);
            b.Quad(face-xAxis-yAxis,face-xAxis+yAxis,face+xAxis+yAxis,face+xAxis-yAxis,15);

            // Cross-section from the inner seal to the outside of the case.
            // Each station has its own chamfer and thickness. No cap behind
            // the lip protrudes over the active part of the window.
            var profile=new (float x,float y,float cut,float z,int finish)[]{
                (0,0,.056f,.044f,15),(.135f,.096f,.105f,-.175f,2),
                (.24f,.187f,.146f,-.226f,15),(.34f,.275f,.195f,-.185f,15),
                (.385f,.32f,.23f,-.095f,1),(.438f,.372f,.263f,-.152f,2),
                (.916f,.567f,.445f,-.152f,10),(1.035f,.673f,.52f,-.032f,2),
                (1.035f,.673f,.52f,2.22f,15),(.933f,.577f,.435f,2.36f,2),
                (.933f,.577f,.435f,2.56f,2),(0,0,.06f,2.56f,15)};
            Vector3 Vertex(int i,int station)
            {
                i&=7;
                var p=profile[station];
                float sx=i<=1||i>=6?1:-1,sy=i<4?1:-1;
                bool side=i==0||i==3||i==4||i==7;
                var offset=MM(p.x-(side?0:p.cut),p.y-(side?p.cut:0),p.z)*scale;
                return face+P(sx*(rx+offset.x),sy*(ry+offset.y),offset.z);
            }
            for(int j=0;j<profile.Length;j++)
            {
                int k=(j+1)%profile.Length;
                for(int i=0;i<8;i++)
                    b.Quad(Vertex(i,j),Vertex(i+1,j),Vertex(i+1,k),Vertex(i,k),profile[j].finish);
            }
            for(int sx=-1;sx<=1;sx+=2)
            for(int sy=-1;sy<=1;sy+=2)
                SocketCap(b,At(sx*5.31f,sy*1.29f,-.145f),Vector3.back,.000238f*scale);
            Part(0,2.09f,1.27f,8.88f,.39f,2.4f,2,.12f);
            Part(5.1f,0,4.74f,.51f,2.96f,3.28f,15,.14f);
            for(int i=-1;i<=1;i++)
                Part(5.4f,0,4.74f+i*.79f,.24f,2.63f,.41f,2,.08f);

            var start=At(3.28f,-2.03f,2.07f);
            var end=RangeCell(b,prism,scale);
            RangeGland(b,start,Vector3.down,scale);
            RangeGland(b,end,Vector3.up,scale);
            RangeFlex(b,start+Vector3.down*(.00265f*scale),end+Vector3.up*(.00265f*scale),prism,scale);
        }

        static Vector3 RangeCell(MeshBuild b,bool prism,float scale)
        {
            // Keep the rear face adjacent to the foot, not over the receiver
            // plate. The front half of the shoe is captive in the side rail.
            var origin=prism?MM(21.54f,65.42f,182.4f):MM(44.5f,32.5f,157);
            Vector3 At(float x,float y,float z)=>origin+MM(x,y,z)*scale;
            void Part(float x,float y,float z,float w,float h,float d,int c,float cut)=>
                b.BevelBox(At(x,y,z),MM(w,h,d)*scale,c,cut*.001f*scale);
            if(prism)
            {
                b.BevelBox(MM(20.2f,65.5f,188),MM(5.2f,9.1f,9.9f),2,.00057f);
                SocketCap(b,MM(22.8f,65.5f,190.4f),Vector3.right,.00094f);
            }
            else
            {
                b.BevelBox(MM(32.75f,43.35f,171),MM(23.8f,7.38f,8.4f),2,.0012f);
                b.BevelBox(MM(42.4f,37.52f,166.45f),MM(7.88f,16.3f,12.58f),2,.00108f);
                b.BevelBox(MM(40.9f,33.42f,165),MM(3.4f,14.55f,14.53f),1,.00063f);
                SocketCap(b,MM(46.25f,40.5f,169),Vector3.right,.00169f);
                SocketCap(b,MM(46.25f,33.75f,169),Vector3.right,.00169f);
            }
            Part(0,0,2.25f,3.91f,10.42f,4.48f,2,.47f);
            Part(0,.15f,.09f,3.06f,8.65f,.43f,15,.13f);
            Part(0,.1f,-.11f,2.44f,6.6f,.37f,2,.12f);
            // Captive lid, gasket and pair of moulded straps.
            Part(0,4.9f,2.19f,3.98f,.54f,4.43f,15,.13f);
            Part(0,5.33f,2.19f,4.08f,.69f,4.53f,1,.21f);
            Part(0,-5.24f,2.22f,3.99f,.87f,4.35f,1,.25f);
            for(int s=-1;s<=1;s+=2)
            {
                Part(0,s*3.23f,2.15f,4.12f,1.06f,4.99f,2,.26f);
                Part(0,s*3.23f,-.35f,3.39f,.39f,.22f,1,.09f);
                Part(2.06f,s*3.23f,1.6f,.44f,1.62f,2.26f,2,.12f);
                SocketCap(b,At(2.29f,s*3.23f,1.6f),Vector3.right,.00048f*scale);
            }
            for(int j=-1;j<=1;j++)
                Part(j*.6f,0,-.276f,.29f,4.38f,.19f,15,.04f);
            return At(.85f,5.55f,.97f);
        }

        static void RangeGland(MeshBuild b,Vector3 p,Vector3 axis,float scale)
        {
            Vector3 At(float k)=>p+axis*(k*.001f*scale);
            b.Cylinder(At(-.17f),At(.53f),.00082f*scale,2,8);
            b.Cylinder(At(.49f),At(.72f),.00068f*scale,10,12);
            b.Frustum(At(.7f),At(2.8f),.0006f*scale,.000305f*scale,15,12);
            for(int i=0;i<3;i++)
            {
                float d=.9f+i*.52f;
                b.Cylinder(At(d),At(d+.23f),(.00064f-i*.000083f)*scale,2,12);
            }
        }

        // Continuous, capped-at-the-plugs insulation. Transport a radial
        // basis along the bend to avoid the visible elbows of a chain of
        // short capped cylinders. Ease the compact spring into straight ends.
        static void RangeFlex(MeshBuild b,Vector3 from,Vector3 to,bool prism,float scale)
        {
            var a=prism?MM(33.94f,87.82f,174.77f):MM(58.35f,78.8f,131.4f);
            var c=prism?MM(32.04f,81.79f,175.84f):MM(55.42f,66.58f,139.18f);
            Vector3 Curve(Vector3 w,Vector3 x,Vector3 y,Vector3 z,float t)
            {
                float u=1-t;
                return w*(u*u*u)+x*(3*u*u*t)+y*(3*u*t*t)+z*(t*t*t);
            }
            Vector3 Centre(int step)
            {
                if(step<9)return Curve(from,from+Vector3.down*(.00268f*scale),
                    a+(a-c)*.3f,a,step/9f);
                if(step>69)return Curve(c,c+(c-a)*.64f,
                    to+Vector3.up*((prism?.0018f:.00355f)*scale),to,(step-69)/13f);
                float t=(step-9)/60f;
                float theta=t*5.5f*Mathf.PI;
                float r=.00109f*scale*Mathf.SmoothStep(0,1,Mathf.Min(t,1-t)*7);
                return a+(c-a)*t+P(Mathf.Cos(theta)*r,Mathf.Sin(theta)*r*.69f,Mathf.Sin(theta)*r);
            }
            Vector3 u=Vector3.right,previous=from;
            var rim=new Vector3[8];var next=new Vector3[8];
            for(int step=0;step<=82;step++)
            {
                var point=Centre(step);
                var tangent=((step==82?point+Vector3.down*.0003f:Centre(step+1))-previous).normalized;
                u=(u-tangent*Vector3.Dot(u,tangent)).normalized;
                var v=Vector3.Cross(tangent,u);
                for(int j=0;j<8;j++)
                {
                    float theta=j*Mathf.PI*.25f;
                    next[j]=point+(u*Mathf.Cos(theta)+v*Mathf.Sin(theta))*(.000269f*scale);
                }
                if(step>0)for(int j=0;j<8;j++)
                {
                    int k=(j+1)&7;
                    b.Quad(rim[j],rim[k],next[k],next[j],2);
                }
                var swap=rim;rim=next;next=swap;previous=point;
            }
        }
    }
}
