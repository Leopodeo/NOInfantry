using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class VcsTailor
    {
        internal enum RescueItem { Pouch,Dressing,Handle }
        internal static Mesh RescueGear(RescueItem shape)
        {
            var cloth=new VcsTailor(false);
            switch(shape)
            {
                case RescueItem.Handle:cloth.Handle();break;
                case RescueItem.Dressing:cloth.Dressing();break;
                default:cloth.Pouch();break;
            }
            var result=cloth.Finish("Rescue / "+shape);
            result.UploadMeshData(true);
            return result;
        }

        // Local +z runs away from the wearer. Pressed seams roll away into
        // the pouch at the edges of the woven flap and identification patch.
        void Pouch()
        {
            float[] z={-28,-27,-25,-22,-19,-15,-9,4,14,20,24,26,27};
            float[] size={.04f,.59f,.86f,.95f,.976f,1,.98f,1,.98f,.95f,.88f,.66f,.04f};
            var bag=Grid(64,36,3,(u,v)=>{
                float a=Tau*u;
                float r=Curve(size,v)*(1+.012f*Mathf.Sin(9*a+3*v)+.008f*Mathf.Sin(17*a-6*v));
                return M(69*r*Rounded(Mathf.Cos(a),.48f),49*r*Rounded(Mathf.Sin(a),.48f),
                    Curve(z,v)+1.2f*Mathf.Cos(5*a)*Mathf.Sin(Mathf.PI*v));
            },true,.97f,.92f,true);
            var zipper=Panel(bag,11,.011f,.487f,.989f,.707f,1.73f,88,9,0,.01f);
            Welt(zipper,2,.006f,.52f,.994f,.52f,1.26f,116,.27f);
            Stitches(zipper,7,.009f,.50f,.991f,.50f,108,.84f,1.32f);
            Stitches(zipper,4,.008f,.19f,.99f,.19f,81,.24f,.21f);
            var flap=Grid(32,26,7,(u,v)=>{
                float a=2*u-1,b=2*v-1,edge=Mathf.Max(Mathf.Abs(a),Mathf.Abs(b));
                return M(65*a*(1-.15f*Ease(.68f,1,Mathf.Abs(b))),
                    -45*b*(1-.19f*Ease(.68f,1,Mathf.Abs(a))),
                    -33+13.5f*Ease(.83f,1,edge)+.69f*Mathf.Sin(a*10+b*7)*edge+.57f*b);
            },false,.96f,.71f);
            var surround=Panel(flap,11,.026f,.035f,.962f,.952f,1.41f,31,26,.004f,.064f);
            var field=Panel(surround,3,.023f,.037f,.969f,.958f,1.37f,29,25,0,.054f);
            for(int i=0;i<2;i++)
            {
                float y=i==0?.081f:.917f;
                Stitches(field,4,.102f,y,.884f,y,25,.33f,.21f);
                float left=i==0?.114f:.779f;
                var loop=Panel(field,11,left,.075f,left+.104f,.915f,2.1f,9,16,.007f,.048f);
                Panel(loop,1,.148f,.087f,.824f,.876f,1.05f,5,11);
                Stitches(loop,7,.145f,.186f,.837f,.186f,4,.31f,1.03f);
                Stitches(loop,7,.145f,.821f,.837f,.821f,4,.31f,1.03f);
            }
            var patch=Panel(field,2,.256f,.144f,.758f,.851f,2.16f,25,23,0,.16f,.138f);
            var red=Panel(patch,9,.057f,.058f,.943f,.942f,1.10f,19,17,0,.129f,.14f);
            Panel(red,12,.402f,.144f,.601f,.859f,1.08f,8,15,0,.038f);
            Panel(red,12,.177f,.376f,.826f,.626f,1.33f,16,7,0,.031f);
            for(int i=0;i<2;i++)
            {
                float edge=i==0?.079f:.924f;
                Stitches(red,5,edge,.158f,edge,.843f,10,.25f,.28f);
                Stitches(red,5,.157f,edge,.844f,edge,11,.25f,.28f);
            }
        }

        void Dressing()
        {
            // Wrapped packet with folded ends and two cloth retention bands.
            float[] y={-55,-54,-52,-48,-44,-31,0,31,44,48,52,54,55};
            float[] r={1,16,21,24,24.5f,24,23,24,24.5f,24,21,16,1};
            var roll=Grid(40,40,12,(u,v)=>{
                float a=u*Tau;
                float tube=Curve(r,v)*(1+.012f*Mathf.Sin(9*a+2*v)+.007f*Mathf.Cos(5*a-13*v));
                return M(Mathf.Cos(a)*tube,Curve(y,v),-Mathf.Sin(a)*tube);
            },true,.96f,.81f,true);
            for(int i=0;i<2;i++)
            {
                float b=i==0?.179f:.704f;
                var wrap=Panel(roll,11,.008f,b,.992f,b+.116f,.96f,52,10,0,.007f);
                Panel(wrap,7,.014f,.19f,.981f,.811f,.70f,52,6,0,.012f);
                Stitches(wrap,4,.025f,.51f,.98f,.51f,43,.32f,.89f);
                for(int j=0;j<3;j++)
                {
                    float d=.057f+j*.031f;
                    if(i==1)d=1-d;
                    Welt(roll,4,.01f,d,.99f,d,.46f,52,.16f);
                }
            }
            var tab=Panel(roll,9,.137f,.38f,.381f,.581f,1.15f,14,12,.017f,.089f);
            Panel(tab,12,.117f,.402f,.862f,.602f,.65f,10,4);
        }

        void Handle()
        {
            // A padded recovery handle carries two stitched lengths of
            // webbing. The free ends stay below the camera's lower edge.
            float[] x={-151,-150,-145,-136,-118,-94,-52,-24,0,24,52,94,118,136,145,150,151};
            float[] r={1,16,21,22,22,22.9f,22.5f,22,22.5f,22,22.5f,22.9f,22,22,21,16,1};
            var bar=Grid(32,58,11,(u,v)=>{
                float a=Tau*u;
                float k=Curve(r,v);
                return M(Curve(x,v),k*Mathf.Cos(a),k*Mathf.Sin(a));
            },true,.87f,.98f,true);
            var strip=Panel(bar,1,.015f,.147f,.991f,.853f,1.33f,42,38,0,.012f);
            Stitches(strip,4,.737f,.034f,.737f,.966f,61,.38f,.13f);
            Stitches(strip,4,.764f,.034f,.764f,.966f,61,.38f,.13f);
            for(int j=-1;j<=1;j++)
            {
                float v=.5f+j*.041f;
                var band=Panel(strip,j==0?9:2,.005f,v-.016f,.995f,v+.016f,1.31f,42,6,0,.006f);
                Welt(band,11,.005f,.347f,.994f,.347f,.46f,40,.35f);
            }
            for(int side=-1;side<=1;side+=2)
            {
                float v=side<0?.117f:.883f;
                var retention=Panel(bar,2,.01f,v-.063f,.99f,v+.063f,2.87f,40,9,0,.032f);
                Stitches(retention,7,.01f,.31f,.99f,.31f,34,.53f,.36f);
                var strap=Grid(28,27,7,(u,t)=>{
                    float a=Tau*u;
                    float pull=t*t;
                    return M(side*(137+58*pull)+15*Rounded(Mathf.Cos(a),.52f),
                        -14-243*t,-10-174*t+5*Rounded(Mathf.Sin(a),.76f));
                },true,.44f,.98f,true);
                Welt(strap,11,.636f,.022f,.636f,.942f,.77f,30,.19f);
                Welt(strap,11,.867f,.022f,.867f,.942f,.77f,30,.19f);
                Stitches(strap,4,.669f,.05f,.669f,.91f,62,.42f,.27f);
                Stitches(strap,4,.831f,.05f,.831f,.91f,62,.42f,.27f);
            }
        }
    }
}
