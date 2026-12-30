using UnityEngine;

namespace NOInfantry.Squads
{
    // Low-profile powered deck loader. The carriage and scissor links move
    // together at a stop. A single driven assembly reverses down its own lane.
    internal sealed partial class DeckHand
    {
        Transform tires,bed,linkA,linkB;
        void MakeTractor()
        {
            Part("deck loader chassis",Root,Vector3.zero,b=>
            {
                b.BevelBox(P(0,.27f,-.79f),P(1.37f,.194f,3.98f),2,.046f);
                b.BevelBox(P(0,.44f,-.8f),P(1.38f,.154f,3.93f),8,.048f);
                b.BevelBox(P(0,.633f,.838f),P(1.43f,.421f,.639f),8,.074f);
                b.BevelBox(P(0,.842f,.763f),P(1.14f,.104f,.484f),8,.032f);
                b.BevelBox(P(0,.644f,1.159f),P(.76f,.206f,.046f),2,.015f);
                for(int n=-4;n<=4;n++)b.Box(P(n*.077f,.644f,1.187f),P(.027f,.18f,.012f),6);
                b.Box(P(0,.36f,1.2f),P(1.52f,.138f,.146f),2);
                b.Box(P(0,.36f,-2.8f),P(1.49f,.142f,.123f),2);
                b.BevelBox(P(0,.632f,-.048f),P(.395f,.257f,.354f),6,.021f);
                b.BevelBox(P(0,.742f,-.031f),P(.51f,.124f,.44f),2,.029f);
                b.BevelBox(P(0,.966f,-.214f),P(.48f,.456f,.095f),2,.035f);
                b.Cylinder(P(0,.56f,.635f),P(0,1.053f,.41f),.039f,2,9);
                b.BevelBox(P(0,.917f,.608f),P(.52f,.192f,.115f),2,.022f);
                for(int n=-1;n<=1;n++)b.Cylinder(P(n*.142f,.948f,.524f),P(n*.142f,.948f,.563f),.044f,n==0?4:9,10);
                Vector3 Rim(float a)=>P(.188f*Mathf.Cos(a),1.061f+.109f*Mathf.Sin(a),.412f+.149f*Mathf.Sin(a));
                for(int k=0;k<20;k++)
                {
                    float a=k*Mathf.PI/10;
                    b.Cylinder(Rim(a),Rim(a+Mathf.PI/10),.018f,2,7);
                    if(k%5==0)b.Beam(P(0,1.061f,.412f),Rim(a),.023f,2);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(P(s*.572f,.667f,1.164f),P(.174f,.112f,.035f),9,.015f);
                    b.Box(P(s*.557f,.47f,-2.78f),P(.19f,.069f,.024f),11);
                    b.BevelBox(P(s*.537f,.599f,-.097f),P(.33f,.203f,.817f),8,.033f);
                    b.Box(P(s*.537f,.704f,-.097f),P(.295f,.028f,.777f),2);
                    b.Cylinder(P(s*.444f,.621f,-.418f),P(s*.444f,1.5f,-.418f),.034f,6,9);
                    b.Beam(P(s*.444f,1.5f,-.418f),P(s*.5f,1.46f,-.22f),.028f,6);
                    b.BevelBox(P(s*.5f,1.458f,-.21f),P(.117f,.174f,.044f),2,.014f);
                    b.Box(P(s*.5f,1.458f,-.184f),P(.094f,.15f,.01f),7);
                    b.Box(P(s*.699f,.476f,-1.62f),P(.033f,.066f,1.685f),2);
                    for(int n=0;n<9;n++)
                    {
                        b.Box(P(s*.72f,.474f,-.88f-.18f*n),P(.012f,.068f,.063f),8,Quaternion.Euler(28,0,0));
                        b.Box(P(s*(.087f+n*.076f),.36f,1.277f),P(.041f,.097f,.015f),8,Quaternion.Euler(0,0,s*28));
                    }
                }
                b.Beam(P(-.46f,1.49f,-.418f),P(.46f,1.49f,-.418f),.068f,6);
                b.Cylinder(P(.429f,1.51f,-.418f),P(.429f,1.605f,-.418f),.068f,5,12);
            });
            tires=new GameObject("Rotating loader tires").transform;tires.SetParent(Root,false);
            foreach(float z in new[]{.8f,-.397f,-2.29f})
                Part("loader axle",tires,P(0,.239f,z),b=>
                {
                    for(int s=-1;s<=1;s+=2)
                    {
                        b.Cylinder(P(s*.639f,0,0),P(s*.819f,0,0),.239f,15,20);
                        b.Cylinder(P(s*.818f,0,0),P(s*.827f,0,0),.15f,6,16);
                        b.Cylinder(P(s*.828f,0,0),P(s*.852f,0,0),.068f,8,12);
                        for(int k=0;k<6;k++)
                        {
                            float a=Mathf.PI*k/3;
                            b.Box(P(s*.831f,.106f*Mathf.Sin(a),.106f*Mathf.Cos(a)),P(.013f,.029f,.029f),2);
                        }
                        b.Box(P(s*.822f,.192f,0),P(.011f,.069f,.023f),9);
                    }
                });
            Transform Link()=>Part("loader lift links",Root,Vector3.zero,b=>
            {
                for(int s=-1;s<=1;s+=2)b.Box(P(s*.411f,0,0),P(.075f,.077f,1),6);
            });
            linkA=Link();linkB=Link();
            linkB.localScale=P(.79f,1,1);
            bed=Part("loader lift pallet",Root,Vector3.zero,b=>
            {
                b.BevelBox(Vector3.zero,P(1.26f,.108f,1.989f),8,.027f);
                b.Box(P(0,.063f,0),P(1.19f,.029f,1.941f),2);
                foreach(int s in new[]{-1,1})
                {
                    b.BevelBox(P(s*.273f,.269f,0),P(.526f,.358f,1.75f),0,.027f);
                    b.Box(P(s*.273f,.405f,0),P(.532f,.036f,1.761f),2);
                    b.Box(P(s*.273f,.246f,-.877f),P(.237f,.078f,.012f),9);
                    b.Cylinder(P(s*.36f,.333f,-.902f),P(s*.186f,.333f,-.902f),.018f,6,8);
                    b.Box(P(0,.451f,s*.538f),P(1.117f,.018f,.081f),5);
                    foreach(int h in new[]{-1,1})
                    {
                        b.Box(P(h*.548f,.273f,s*.538f),P(.021f,.396f,.08f),5);
                        b.Box(P(h*.565f,.226f,s*.538f),P(.035f,.087f,.083f),6);
                    }
                }
            });
        }
        void Drive(float along,bool back,float stopped,float work,float glance)
        {
            float lift=.15f+work*.57f;
            float link=Mathf.Atan2(lift,1.44f)*Mathf.Rad2Deg;
            linkA.localPosition=linkB.localPosition=P(0,.51f+lift*.5f,-1.694f);
            linkA.localRotation=Quaternion.Euler(link,0,0);
            linkB.localRotation=Quaternion.Euler(-link,0,0);
            float length=Mathf.Sqrt(1.44f*1.44f+lift*lift);
            linkA.localScale=P(1,1,length);linkB.localScale=P(.79f,1,length);
            bed.localPosition=P(0,.51f+lift,-1.694f);
            var roll=Quaternion.Euler(Mathf.Rad2Deg*along/.239f,0,0);
            for(int i=0;i<tires.childCount;i++)tires.GetChild(i).localRotation=roll;
            float reverse=Blend(dwell-1.25f,dwell-.15f,stopped);
            float check=back?1-reverse:reverse;
            Chest.localRotation=Quaternion.Euler(9,-28*check-7*work,0);
            Head.localRotation=Quaternion.Euler(-5+work*16,-57*check+12*glance,0);
            Reach(Left,LeftWrist,-1,P(-.188f,1.061f,.412f));
            Reach(Right,RightWrist,1,Vector3.Lerp(P(.188f,1.061f,.412f),P(.357f,.939f,.066f),work));
        }
    }
}
