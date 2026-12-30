using UnityEngine;

namespace NOInfantry.Squads
{
    // Station gloves are modelled around the contact itself, in millimetres.
    // The wrist is a distinct joint, never a point guessed from the radius
    // of the box handle or cartridge. The right hand mirrors the same cut.
    internal sealed partial class VcsTailor
    {
        internal enum ServicePose { Link, Carry, Collar }
        static readonly Mesh[,] stationGloves=new Mesh[2,3];
        internal static Vector3 StationWrist(ServicePose pose)=>pose switch
        {
            ServicePose.Link=>M(-104,31,-115)*.001f,
            ServicePose.Collar=>M(-78,15,-73)*.001f,
            _=>M(-34,17,-88)*.001f
        };
        internal static Vector3 StationHeel(ServicePose pose)=>pose switch
        {
            ServicePose.Link=>M(-.655f,-.206f,-.727f),
            ServicePose.Collar=>M(-.709f,-.212f,-.666f),
            _=>M(-.423f,-.182f,-.888f)
        };
        internal static Mesh StationGlove(int side,ServicePose pose)
        {
            var cached=stationGloves[side,(int)pose];
            if(cached)return cached;
            var shut=new VcsTailor(side!=0);
            var open=new VcsTailor(side!=0,Grip.Guard,true);
            shut.ServiceHand(pose,false);open.ServiceHand(pose,true);
            var mesh=shut.Finish("Station / "+pose+" glove");
            int count=shut.VertexCount;
            var weights=new BoneWeight[count];
            var delta=new Vector3[count];var normals=new Vector3[count];
            for(int i=0;i<count;i++)
            {
                weights[i].weight0=1;
                delta[i]=(open.position[i]-shut.position[i])*.001f;
                normals[i]=open.normal[i]-shut.normal[i];
            }
            mesh.bindposes=new[]{Matrix4x4.identity};mesh.boneWeights=weights;
            mesh.AddBlendShapeFrame("Release",100,delta,normals,null);
            return stationGloves[side,(int)pose]=mesh;
        }

        void ServiceHand(ServicePose pose,bool open)
        {
            bool link=pose==ServicePose.Link,collar=pose==ServicePose.Collar;
            var wrist=StationWrist(pose)*1000;
            var heel=StationHeel(pose);
            var across=link?M(.753f,0,-.658f):collar?M(.207f,0,-.978f):Vector3.right;
            var knuckle=link?M(-43,44,-49):collar?M(-18,29,1):M(0,30,0);
            var span=new[]{wrist+heel*32,wrist+heel*21,wrist+heel*9,wrist,
                wrist-heel*16,wrist-heel*32,Vector3.Lerp(wrist,knuckle,.64f)+Vector3.up*4,
                Vector3.Lerp(wrist,knuckle,.84f)+Vector3.up*3,knuckle,
                knuckle-heel*8,knuckle-heel*13};
            var width=new[]{.5f,18,27,29,33,38,41,42,38,25,.5f};
            var thick=new[]{.5f,17,22,23,24,23,21,19,15,9,.5f};
            var cuff=Vector3.Cross(Vector3.up,-heel).normalized;
            var palm=Grid(40,38,Leather,(u,t)=>{
                var dir=Vector3.Slerp(cuff,across,Ease(.27f,.85f,t)).normalized;
                float a=(u-.5f)*Tau,ca=Rounded(Mathf.Cos(a),.83f),sa=Rounded(Mathf.Sin(a),.89f);
                float body=Curve(thick,t)*(1+.12f*Rise(t,.51f,.21f)*Rise(u,.315f,.19f));
                float fold=1-.042f*Rise(t+.026f*Mathf.Sin(3*a),.37f,.051f);
                return Curve(span,t)+Vector3.up*(ca*body*fold)-dir*(sa*Curve(width,t)*fold);
            },true,.97f,.92f,true);
            var back=Panel(palm,Backing,.304f,.225f,.705f,.857f,1.51f,22,23,-.008f,.253f,.19f);
            var stay=Panel(palm,11,.137f,.234f,.33f,.657f,1.31f,11,15,.01f,.263f);
            Stitches(stay,Thread,.173f,.17f,.141f,.825f,11,.27f,.12f);
            Stitches(stay,Thread,.819f,.182f,.836f,.80f,11,.27f,.12f);
            var seam=Panel(palm,2,.136f,.203f,.857f,.332f,1.97f,34,8,0,.074f);
            Welt(seam,11,.05f,.621f,.948f,.623f,.57f,32,.18f);
            Stitches(seam,Thread,.061f,.65f,.939f,.65f,23,.294f,.67f);
            for(int s=0;s<2;s++)
            {
                float x=s==0?.163f:.837f;
                Welt(back,11,x,.12f,x,.859f,.69f,17,.15f);
                Stitches(back,Thread,x+(s==0?.055f:-.055f),.142f,x,.837f,15);
            }
            var keeper=Panel(back,11,.27f,.106f,.731f,.29f,1.16f,10,5,-.025f,.24f);
            for(int i=0;i<3;i++)Panel(keeper,6,.22f+i*.212f,.215f,.32f+i*.212f,.83f,.49f,4,4,.036f);
            for(int i=0;i<4;i++)
            {
                float x=.212f+i*.192f,y=.673f-.028f*Mathf.Abs(1-i);
                var pad=Panel(back,2,x-.091f,y-.135f,x+.091f,y+.135f,3.8f,9,10,0,.32f,.46f);
                for(int j=0;j<3;j++)
                {
                    float d=.203f+j*.212f;
                    Panel(pad,6,.155f,d,.845f,d+.106f,1.07f,7,4,.02f);
                }
                var basePoint=knuckle+across*(30.5f-i*20.4f);
                ServiceFinger(ServicePath(pose,i,basePoint,open),i==0?10.3f:i==1?10.6f:i==2?10.15f:9.25f,false);
            }
            float relax=open?1:0;
            // Thumb follows the primer rim on the belt and opposes the
            // fingers below the grip on the rigid controls.
            var thumb=link?
                new[]{M(-73,35,-97),M(-53,32,-91),M(-36,27,-85),M(-21,22,-78),
                    M(-7,17,-69),M(4+relax*8,11,-61-relax*8),M(6+relax*13,5,-54-relax*13),M(4+relax*15,2,-50-relax*15)}:
                collar?new[]{M(-62,20,-55),M(-43,15,-51),M(-30,7,-46),M(-24,-5,-42),
                    M(-20-relax*6,-14,-35),M(-17-relax*13,-21,-28),M(-14-relax*18,-24,-21)}:
                new[]{M(-13,19,-64),M(7,13,-59),M(23,9,-51),M(34,2,-44),
                    M(40+relax*5,-8,-36-relax*5),M(39+relax*11,-17,-30-relax*9),
                    M(31+relax*16,-21,-24-relax*12),M(23+relax*22,-24,-22-relax*14)};
            ServiceFinger(thumb,12.4f,true);
        }

        static Vector3[] ServicePath(ServicePose pose,int i,Vector3 start,bool open)
        {
            float shortness=i==0?3:i==1?0:i==2?5:12;
            float relax=open?1:0;
            if(pose==ServicePose.Link)
            {
                // Reach from behind the stream of links. The index turns
                // over the brass, the other three fingers ride the steel.
                var tip=i switch
                {
                    0=>M(11,2,-17),
                    1=>M(-9,14,-10),
                    2=>M(-28,15,-9),
                    _=>M(-46,16,-14)
                };
                var curl=i==0?M(22,21,-24):tip+M(1,11,-7);
                return new[]{start-M(10,2,9),start,start+M(12,2,10),
                    Vector3.Lerp(start,curl,.63f)+M(4,4+relax*3,0),
                    curl+M(1,5+relax*8,0),curl+M(relax*5,relax*12,relax*5),
                    Vector3.Lerp(curl,tip,.62f)+M(2+relax*9,relax*17,relax*13),
                    tip+M(relax*14,relax*22,relax*20)};
            }
            bool axial=pose==ServicePose.Collar;
            var forward=axial?Vector3.right:Vector3.forward;
            var axis=axial?Vector3.forward:Vector3.right;
            float side=Vector3.Dot(axis,start);
            float h=axial?27:24;
            Vector3 At(float distance,float height,float u)
            {
                float spread=(1.5f-i)*relax*u*2;
                float length=distance+relax*(u*u*54)-u*.3f*shortness;
                return axis*(side+spread)+forward*length+Vector3.up*(height+u*u*33*relax);
            }
            return new[]{start-forward*14,start,At(10,h,.13f),At(h*.82f,h*.58f,.26f),
                At(h,1,.41f),At(h*.87f,-h*.54f,.56f),At(h*.57f,-h*.83f,.71f),
                At(5+shortness*.63f,-h+.096f*shortness,.86f),
                At(-6+shortness,-h+shortness*.21f,1)};
        }

        // Use the axis of the previous section as the starting orientation
        // of the next. This also keeps the fabric seam on top of straight
        // fingers when a handle is parallel to the camera.
        void ServiceFinger(Vector3[] path,float radius,bool thumb)
        {
            int steps=thumb?38:29,sides=thumb?24:18;
            float last=-1,side=0,crown=0;
            Vector3 tangent=default,radial=Vector3.up,across=default,center=default;
            var surface=Grid(sides,steps,Leather,(u,t)=>{
                if(t!=last)
                {
                    last=t;center=Curve(path,t);
                    tangent=(Curve(path,t+.016f)-Curve(path,t-.016f)).normalized;
                    radial=Vector3.ProjectOnPlane(radial,tangent).normalized;
                    if(radial.sqrMagnitude<.01f)radial=Vector3.ProjectOnPlane(Vector3.right,tangent).normalized;
                    across=Vector3.Cross(tangent,radial).normalized;
                    float knuckle=thumb?.57f:.434f;
                    float swell=1+.088f*Rise(t,knuckle,.135f)+.05f*Rise(t,.745f,.092f)-
                        .034f*Rise(t,knuckle+.112f,.035f)-.025f*Rise(t,.827f,.035f);
                    if(thumb)swell+=.47f*(1-Ease(.13f,.46f,t));
                    float tip=Unit((t-.882f)/.119f);
                    float r=radius*(1.053f-t*.17f)*Mathf.Sqrt(Mathf.Max(.0005f,1-tip*tip))*swell*(.49f+.51f*Ease(0,.1f,t));
                    side=r*(thumb?.96f:1.027f);
                    crown=r*(1.02f-.14f*Ease(.68f,.96f,t));
                }
                float a=(u-.5f)*Tau,cu=Rounded(Mathf.Cos(a),.89f),su=Rounded(Mathf.Sin(a),.93f);
                return center+radial*(crown*cu*(cu<0?.846f:1))+across*(side*su);
            },true,.51f,.83f,true);
            var saddle=Panel(surface,Backing,.277f,.114f,.725f,.775f,1.03f,10,14,.002f,.22f);
            int cap=thumb?9:7;
            Grid(sides,cap,11,(u,t)=>surface.Sample(u,1-(1-t)*cap/steps,
                .23f+.18f*Ease(0,.37f,t)),true,.53f,.202f,true);
            Welt(surface,2,.142f,.759f,.858f,.759f,.39f,18,.53f);
            Panel(surface,11,.044f,.26f,.228f,.722f,.56f,5,11,.003f,.18f);
            Panel(surface,11,.772f,.26f,.956f,.722f,.56f,5,11,-.003f,.18f);
            Welt(surface,2,.268f,.13f,.255f,.937f,.51f,18,.05f);
            Welt(surface,2,.733f,.13f,.745f,.937f,.51f,18,.05f);
            var shell=Panel(saddle,2,.166f,thumb?.28f:.19f,.835f,thumb?.85f:.724f,1.47f,9,9,0,.31f);
            for(int j=0;j<3;j++)
            {
                float t=.19f+.23f*j;
                Panel(shell,6,.16f,t,.84f,t+.117f,.71f,6,4,.023f);
            }
            if(!thumb)return;
            var patch=Panel(surface,11,.20f,.102f,.823f,.313f,1.96f,17,9,.018f,.12f);
            for(int j=0;j<2;j++)
            {
                float d=.29f+j*.269f;
                Panel(patch,6,.235f,d,.747f,d+.13f,.72f,10,4,0,.052f);
            }
            Stitches(surface,Thread,.305f,.174f,.302f,.751f,13,.258f,.76f);
            Stitches(surface,Thread,.695f,.174f,.698f,.751f,13,.258f,.76f);
            Welt(surface,11,.326f,.813f,.674f,.813f,.50f,10,.79f);
        }
    }
}
