// Offline bevel/roughness bake for the molded eye seal and its six switches.
// Fully procedural, no source photos or borrowed textures.
using System;
public static class VcsRubber
{
    static double Sat(double x)=>x<0?0:x>1?1:x;
    static double Sq(double x)=>x*x;
    static double Band(double d,double c,double w)=>Math.Max(0,1-Math.Abs(d-c)/w);
    static double Soft(double d,double c,double w)=>Sat(.5+(d-c)/w);
    static double Round(double x,double y,double w,double h,double r)
    {
        x=Math.Abs(x)-w+r;y=Math.Abs(y)-h+r;
        return Math.Min(Math.Max(x,y),0)+Math.Sqrt(Sq(Math.Max(x,0))+Sq(Math.Max(y,0)))-r;
    }
    static double Hash(int x,int y)
    {
        unchecked{
            uint h=(uint)x*123123121u+(uint)y*170513u;h=(h^(h>>13))*196613u;
            return ((h^(h>>15))&65535)/65535.0-.5;
        }
    }
    static double Height(double d)
    {
        if(d<=2)return 0;
        double v=4*Soft(d,6,6)+6*Soft(d,16,11)+2*Soft(d,26,5);
        for(int i=0;i<3;i++)v+=Math.Pow(Band(d,34+i*9,4),.62)*2.1;
        v+=7*Soft(d,68,14)-8*Soft(d,82,13)+3.6*Soft(d,91,5);
        return v;
    }
    static double Shell(double x,double y,double d,double light)
    {
        double g=(Height(d+.5)-Height(d-.5));
        double lum=16+g*light*13+2*light;
        lum+=-10*Band(d,2,3)+8*Band(d,11,1.3)-7*Band(d,13,1.9);
        lum+=-6*Band(d,23,2)+2*Band(d,29,1.1)-5*Band(d,58,4)-10*Band(d,87,2);
        lum+=Band(d,67,14)*(6+7*light);
        lum*=1-.88*Soft(d,92,28);
        double tube=Math.Pow(Math.Pow(Math.Abs(x)/793,3.8)+Math.Pow(Math.Abs(y)/511,3.8),.263158);
        lum*=1-Soft(tube,.984,.046);
        return Math.Max(0,lum);
    }
    static double Switch(double x,double y,double d,double light,double lum)
    {
        if(d>22)return lum;
        double blend=Soft(d,20,5);
        double inner=20+light*5;
        inner+=11*Band(d,15,2)-16*Band(d,10,5)+13*light*Band(d,13,2);
        inner+=-9*Band(d,5,4)-14*light*Band(d,3,3);
        if(d<1)
        {
            inner=35-12*y/45-4*x/45+light*26*Band(d,-5,7)+7*Band(d,-7,4)-8*Band(d,0,3);
            inner+=4*Band(d,-10,.9)-6*Band(d,-11.5,.9);
            if(Math.Abs(x)<16)for(int i=0;i<3;i++)
                inner+=Band(y,22.5+i*2.7,.98)*(-9+light*3);
        }
        return inner+(lum-inner)*blend;
    }
    static double Screw(double x,double y,double l)
    {
        double d=Math.Sqrt(x*x+y*y);
        if(d>16)return l;
        var k=-(x*.55+y*.85)/Math.Max(1,d);
        l=9+18*Band(d,13,2)+k*18*Band(d,12,2);
        if(d<9)
        {
            l=42+k*22+28*Band(d,7,1);
            double a=Math.Atan2(y,x);
            if(d*(.93+.09*Math.Cos(6*a))<4)l=5+k*3;
        }
        return l;
    }
    public static byte[] Bake(int w,int h)
    {
        var data=new byte[w*h*4];
        for(int i=0;i<w*h;i++)
        {
            double x=(i%w+.5)*1600/w-800,y=(i/w+.5)*1000/h-500;
            double d=Round(x,y,615,403,84);
            if(d<-.8)continue;
            double dx=Round(x+.4,y,615,403,84)-d,dy=Round(x,y+.4,615,403,84)-d;
            double lum=Shell(x,y,d,-1.1*dx-2.25*dy);
            double xx=Math.Abs(x)-701;
            if(Math.Abs(xx)<68&&Math.Abs(y)<258)
            {
                double yy=y-168*Math.Round(y/168);
                double edge=Round(xx,yy,39,39,14);
                double lit=((edge-Round(xx+.4*Math.Sign(x),yy,39,39,14))*.52+
                    (edge-Round(xx,yy+.4,39,39,14))*.86)*2.5;
                lum=Switch(xx,yy,edge,lit,lum);
            }
            if(Math.Abs(Math.Abs(y)-328)<20&&Math.Abs(Math.Abs(x)-662)<20)
                lum=Screw(x-662*Math.Sign(x),y-328*Math.Sign(y),lum);
            double grit=Hash(i%w,i/w)*9+Hash(i%w/3,i/w/3)*3;
            lum+=grit*Sat((lum-3)*.10);
            int k=i*4;
            data[k]=(byte)Math.Round(255*Sat(lum*1.065/255));
            data[k+1]=(byte)Math.Round(255*Sat(lum*1.025/255));
            data[k+2]=(byte)Math.Round(255*Sat(lum*.953/255));
            data[k+3]=(byte)Math.Round(255*Soft(d,0,1.2));
        }
        return data;
    }
}
