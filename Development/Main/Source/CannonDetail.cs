using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        // Surface of revolution. The last paint in each pair covers the
        // preceding interval. Reversing the axial run creates the inside lip.
        // Equal stem lengths are intentional annular steps, never hidden caps.
        static void Turn(MeshBuild b,Vector3 pivot,Vector3 axis,int sides,
            params (float z,float r,int paint)[] shape)
        {
            axis.Normalize();
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?X:Y).normalized;
            var v=Vector3.Cross(axis,u);
            var prior=u;
            for(int j=1;j<=sides;j++)
            {
                float angle=j*(2*Mathf.PI/sides);
                var radial=j==sides?u:Mathf.Cos(angle)*u+Mathf.Sin(angle)*v;
                for(int i=1;i<shape.Length;i++)
                {
                    var p=shape[i-1];var q=shape[i];
                    var a=pivot+axis*p.z;var c=pivot+axis*q.z;
                    var l=a+prior*p.r;var r=a+radial*p.r;
                    var s=c+radial*q.r;var t=c+prior*q.r;
                    if(p.r==0)b.Tri(a,s,t,q.paint);
                    else if(q.r==0)b.Tri(l,r,c,q.paint);
                    else b.Quad(l,r,s,t,q.paint);
                }
                prior=radial;
            }
        }

        // Chamfer a casting along its drawn outline. Coordinates are in the
        // face plane. Both left and right forgings use the same section.
        static void Casting(MeshBuild b,Vector3 face,Vector3 right,Vector3 up,
            float depth,float lip,int paint,int edge,params (float u,float v)[] outline)
        {
            var axis=Vector3.Cross(right,up).normalized;
            var middle=Vector3.zero;
            float winding=0;
            int n=outline.Length;
            var ring=new Vector3[n];
            for(int i=0;i<n;i++)
            {
                var a=outline[i];var c=outline[(i+1)%n];
                winding+=a.u*c.v-c.u*a.v;
                ring[i]=face+right*a.u+up*a.v;
                middle+=ring[i]/n;
            }
            if(winding<0)System.Array.Reverse(ring);
            var edgePoint=new Vector3[n];
            for(int i=0;i<n;i++)
            {
                var left=(ring[i]-ring[(i+n-1)%n]).normalized;
                var next=(ring[(i+1)%n]-ring[i]).normalized;
                var offset=Vector3.Cross(axis,left+next).normalized;
                edgePoint[i]=ring[i]+offset*lip/Mathf.Max(.60f,Vector3.Dot(offset,Vector3.Cross(axis,next)));
            }
            for(int i=0;i<n;i++)
            {
                int j=(i+1)%n;
                var a=ring[i]+axis*lip;var c=ring[j]+axis*lip;
                var d=ring[j]+axis*depth;var e=ring[i]+axis*depth;
                b.Tri(middle,edgePoint[j],edgePoint[i],paint);
                b.Quad(edgePoint[i],edgePoint[j],c,a,edge);
                b.Quad(a,c,d,e,paint);
                b.Tri(middle+axis*depth,e,d,paint);
            }
        }

        static void Cable(MeshBuild b,float radius,int color,Vector3 a,Vector3 h1,Vector3 h2,Vector3 d)
        {
            var last=new Vector3[8];
            var left=Vector3.zero;
            for(int i=0;i<=12;i++)
            {
                float t=i/12f,k=1-t;
                var center=k*k*k*a+3*k*k*t*h1+3*k*t*t*h2+t*t*t*d;
                var axis=((h1-a)*k*k+2*k*t*(h2-h1)+(d-h2)*t*t).normalized;
                left=i==0?Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?X:Y).normalized:
                    Vector3.ProjectOnPlane(left,axis).normalized;
                var up=Vector3.Cross(axis,left);
                var first=last[0];
                var before=first;
                var p=center+radius*left;
                for(int j=1;j<=8;j++)
                {
                    var following=j==8?first:last[j];
                    float angle=j*(Mathf.PI/4f);
                    var q=center+radius*(left*Mathf.Cos(angle)+up*Mathf.Sin(angle));
                    if(i!=0)b.Quad(before,following,q,p,color);
                    last[j-1]=p;
                    p=q;before=following;
                }
            }
        }

        // Compact 5 x 7 equipment lettering. A single quad covers each
        // continuous horizontal stroke. Optional cylindrical projection wraps
        // the inscriptions round a case, away from its flat tangent plane.
        static ulong Glyph(char c)=>c switch
        {
            '0'=>0x0E11111111110EUL,'1'=>0x040C040404040EUL,
            '2'=>0x0E11010204081FUL,'3'=>0x1E01010E01011EUL,
            '4'=>0x02060A121F0202UL,'5'=>0x1F10101E01011EUL,
            '6'=>0x0E10101E11110EUL,'7'=>0x1F010204080808UL,
            '8'=>0x0E11110E11110EUL,'9'=>0x0E11110F01010EUL,
            'A'=>0x0E11111F111111UL,'B'=>0x1E11111E11111EUL,
            'C'=>0x0F10101010100FUL,'D'=>0x1E11111111111EUL,
            'E'=>0x1F10101E10101FUL,'F'=>0x1F10101E101010UL,
            'G'=>0x0E11101711110EUL,'H'=>0x1111111F111111UL,
            'I'=>0x0E04040404040EUL,'K'=>0x11121418141211UL,
            'L'=>0x1010101010101FUL,'M'=>0x111B1515111111UL,
            'N'=>0x11191515131111UL,'O'=>0x0E11111111110EUL,
            'P'=>0x1E11111E101010UL,'R'=>0x1E11111E141211UL,
            'S'=>0x0F10100E01011EUL,'T'=>0x1F040404040404UL,
            'U'=>0x1111111111110EUL,'V'=>0x11111111110A04UL,
            '-'=>0x0000001F000000UL,'/'=>0x01010204081010UL,
            _=>0UL
        };
        static void Stamp(MeshBuild b,string text,Vector3 center,Vector3 right,Vector3 up,
            float height,int paint,float radius=0)
        {
            var normal=Vector3.Cross(up,right);
            float dy=height/7f,dx=.88f*dy;
            Vector3 Face(float x,float y)
            {
                var p=center+right*(x*dx);
                float y0=y*dy;
                return radius<=0?p+up*y0:p+radius*(up*Mathf.Sin(y0/radius)+normal*(Mathf.Cos(y0/radius)-1));
            }
            for(int i=0;i<text.Length;i++)
            {
                var bits=Glyph(text[i]);if(bits==0)continue;
                float start=6*i-(text.Length*6-1)*.5f;
                for(int r=0;r<7;r++)
                {
                    var row=(int)((bits>>(8*(6-r)))&31UL);
                    for(int j=0;j<5;j++)
                    {
                        if((row&(16>>j))==0)continue;
                        int k=j;
                        while(j<4&&(row&(8>>j))!=0)j++;
                        float a=start+k,c=start+j+1,y=3.5f-r;
                        b.Quad(Face(a,y),Face(c,y),Face(c,y-1),Face(a,y-1),paint);
                    }
                }
            }
        }
        // Keep the older stencil helper available for variants of the local
        // gun that also stamp the transport equipment.
        static void Stencil(MeshBuild b,Vector3 p,float unit,int color)
            =>Stamp(b,"120",p,X,Y,unit*4.4f,color);

        static void ClippedBand(MeshBuild b,Vector3 p,Vector3 axis,float r,float width,int color)
        {
            float h=width*.5f;
            Turn(b,p,axis,24,(-h,r-.004f,color),(-h+.002f,r,color),
                (h-.002f,r,color),(h,r-.004f,color));
        }
    }
}
