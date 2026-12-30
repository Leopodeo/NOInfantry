using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DirectModel
    {
        internal Quaternion RifleSightRotation=>tube.rotation;

        // Movable vent, spent tube, fresh round and latch have the same
        // geometry coordinates as the stroke prompts and glove contacts.
        sealed class Recoilless : Rig
        {
            static readonly Vector3 pivot=P(-.102f,0,-.286f),handle=P(.205f,.046f,-.132f);
            static readonly Vector3 rack=P(.332f,-.222f,-.643f),ready=P(0,0,-.745f),seat=P(0,0,-.279f);
            static readonly Vector3 shellLift=P(0,0,.104f),shellBase=P(0,0,-.008f);
            readonly Transform rear,bolt,round,spent,spare,band,barrel;
            internal static Quaternion Spin(float f)=>Quaternion.Euler(0,94f*f,0);
            internal static Vector3 Hinge=>pivot;
            internal static Vector3 Spare=>rack+P(.104f,0,.009f);
            static Vector3 Up(float t)=>Vector3.Lerp(rack,ready,t)+P(.026f,.082f,-.071f)*Mathf.Sin(Mathf.PI*t);
            internal Recoilless(Transform root,Transform tube,bool field)
            {
                Stages=new[]{"SWING VENT OPEN","LIFT HEAT ROUND","SEAT ROUND","LOCK VENT"};
                Eye=VcsRecoilless.Seat;Look=VcsRecoilless.Aperture+Z*1.504f;
                Sight=VcsRecoilless.Aperture;Grips=VcsRecoilless.Handles;
                Width=VcsRecoilless.GripWidth;End=Z*VcsRecoilless.Length;
                var side=P(.124f,.406f,-.869f);
                Eyes=new[]{side,P(.185f,.353f,-1.021f),P(.171f,.421f,-.987f),side};
                Part(root,field?"VR-96 carriage":"VR-96 tripod",b=>Stand(b,field,true));
                Part(root,"VR-96 hand controls",b=>Controls(b,Grips,Width,P(-.091f,-.18f,0),true));
                barrel=Part(tube,"VR-96 gun tube and sleeve",b=>Barrel(b,true));
                Part(tube,"VR-96 4x sight",b=>SightHead(b,true));
                Part(tube,"VR-96 stowage",b=>Rack(b,true));
                rear=Part(tube,"VR-96 venturi",b=>Vent(b,true),pivot);
                bolt=Part(rear,"VR-96 interlock",b=>{
                    var a=P(.215f,.02f,-.066f);
                    b.Cylinder(a-Z*.031f,a+Z*.046f,.008f,6,16);
                    b.BevelBox(a-Z*.02f,P(.023f,.034f,.028f),10,.006f);
                    Bolt(b,a+X*.012f,X,.006f);
                    b.Box(a+Y*.018f,P(.015f,.002f,.011f),9);
                });
                band=Part(tube,"VR-96 chamber flag",b=>{
                    b.Cylinder(-Y*.015f,Y*.006f,.0095f,6,12);
                    b.Cylinder(Y*.006f,Y*.017f,.0105f,9,12);
                    b.Cylinder(Y*.017f,Y*.019f,.009f,2,12);
                },P(.042f,.086f,-.202f));
                round=Part(tube,"VR-96 HEAT round",b=>Round(b,true));
                spare=Part(tube,"VR-96 HEAT round",b=>Round(b,true),Spare);
                spent=Part(tube,"VR-96 empty case",b=>Round(b,false));
            }
            internal override bool UseLeft(int step)=>false;
            internal override Vector3 Point(int step,float t)=>step switch
            {
                1=>Up(t)+shellLift,
                2=>Vector3.Lerp(ready,seat,t)+shellBase,
                _=>pivot+Spin(step==0?t:1-t)*handle
            };
            internal override Vector3 Focus(int step)=>step switch
            {
                1=>P(.151f,-.065f,-.567f),
                2=>P(0,0,-.499f),
                _=>P(-.027f,.032f,-.421f)
            };
            internal override void Move(float phase,float recoil,int loaded,int reserve,float advance,int shot)
            {
                float open=Stroke(phase,0)-Stroke(phase,3);
                rear.localRotation=Spin(open);
                bolt.localPosition=-Z*.035f*Ease(0,.14f,open);
                barrel.localPosition=-Z*(.003f*advance);
                band.localPosition=P(.042f,.077f+(loaded==0||open>.01f?.018f:0),-.202f);
                Present(phase,loaded,reserve,round,spare,spent);
            }
            // The same physical path drives the detailed gun and the compact
            // observer meshes. No cosmetic part can alter the ammunition state.
            internal static void Present(float phase,int loaded,int reserve,Transform round,Transform spare,Transform spent)
            {
                float slide=Stroke(phase,2);
                round.localPosition=slide>0?Vector3.Lerp(ready,seat,slide):Up(Stroke(phase,1));
                // The short perforated sleeve clears itself as the vent opens.
                // Keep its entire path outside the incoming round's lift path.
                float eject=Ease(.68f,1.31f,phase);
                spent.localPosition=seat+P(.137f*eject*eject,-.38f*eject*eject*eject,-.49f*eject);
                spent.localRotation=Quaternion.Euler(70f*eject*eject,10f*eject,-63f*eject);
                Show(spent,phase>0&&eject<1);
                Show(round,reserve>0||phase>0&&loaded>0);
                Show(spare,reserve>(slide>.97f?0:1));
            }
            internal static Vector3 WorkHand(Transform tube,float phase,Vector3 handleAtRest)
            {
                if(phase<=0||phase>=4)return handleAtRest;
                float open=Stroke(phase,0)-Stroke(phase,3);
                var latch=pivot+Spin(open)*handle;
                var shell=Vector3.Lerp(Up(Stroke(phase,1))+shellLift,
                    Vector3.Lerp(ready,seat,Stroke(phase,2))+shellBase,Ease(1.86f,2.1f,phase));
                var touch=Vector3.Lerp(latch,shell,Ease(.85f,1.12f,phase)-Ease(2.92f,3.16f,phase));
                return Vector3.Lerp(handleAtRest,tube.TransformPoint(touch),
                    Ease(0,.17f,phase)-Ease(3.82f,4f,phase));
            }

            internal static void Stand(MeshBuild b,bool field,bool fine)
            {
                if(fine&&field)Pedestal(b,.512f,.241f,.129f);
                else
                {
                    b.Cylinder(Y*(field?-.51f:-.4f),Y*(-.139f),.083f,1,12);
                    b.Cylinder(-Y*.24f,-Y*.16f,.127f,2,16);
                    b.Cylinder(-Y*.172f,-Y*.137f,.124f,0,16);
                    for(int i=-1;i<=1;i+=2)
                    {
                        b.BevelBox(P(i*.109f,-.087f,.015f),P(.046f,.225f,.119f),1,.009f);
                        b.Cylinder(X*(i*.071f),X*(i*.141f),.042f,10,12);
                        if(fine)Bearing(b,X*(i*.142f),X*i,.053f);
                    }
                    if(field)b.Cylinder(-Y*.514f,-Y*.469f,.24f,1,16);
                }
                if(!field)
                {
                    b.Cylinder(-Y*.435f,-Y*.38f,.115f,2,12);
                    for(int i=0;i<3;i++)
                    {
                        var d=Quaternion.AngleAxis(60+i*120f,Y)*Z;
                        var top=d*.09f-Y*.399f;
                        var foot=d*.515f-Y*1.287f;
                        b.Cylinder(top,foot,.022f,1,9);
                        b.Cylinder(top,Vector3.Lerp(top,foot,.55f),.032f,0,10);
                        b.Box(foot,P(.089f,.024f,.074f),2);
                        if(fine)
                        {
                            var v=Vector3.Lerp(top,foot,.55f);
                            b.Cylinder(v,v-Y*.043f+d*.021f,.038f,10,14);
                            Bolt(b,v+d*.032f,d,.009f);
                            b.Beam(Vector3.Lerp(top,foot,.26f),-Y*.322f,.014f,2);
                            b.Cylinder(foot+d*.013f,foot+Y*.083f-d*.029f,.029f,2,9);
                        }
                    }
                }
                if(!fine)
                {
                    var g=VcsRecoilless.Handles;var dx=X*VcsRecoilless.GripWidth;
                    b.Beam(g-dx,g+dx,.025f,1);b.Beam(g,P(0,-.206f,0),.035f,1);
                    for(int i=-1;i<=1;i+=2)b.Cylinder(g+dx*i-Y*.071f,g+dx*i+Y*.071f,.021f,2,8);
                }
            }

            internal static void Barrel(MeshBuild b,bool fine)
            {
                int n=fine?32:12;
                // The bore goes through to the open rear. Tubes have both
                // inside walls and annular end faces at the real hinge line.
                Ring(b,Z*(-.28f),Z*.076f,.085f,.049f,1,15,n);
                Ring(b,Z*.076f,Z*.836f,.068f,.048f,0,15,n);
                Ring(b,Z*.836f,Z*1.127f,.058f,.048f,1,15,n);
                Ring(b,Z*1.127f,Z*1.162f,.063f,.048f,10,15,n);
                Ring(b,Z*(-.283f),Z*(-.233f),.105f,.0495f,10,15,n);
                Ring(b,Z*(-.232f),Z*(-.18f),.094f,.050f,0,15,n);
                Ring(b,Z*(-.057f),Z*.047f,.092f,.051f,2,15,n);
                Ring(b,Z*.77f,Z*.802f,.076f,.056f,2,15,n);
                b.BevelBox(P(-.102f,0,-.25f),P(.036f,.1f,.068f),10,.007f);
                b.Cylinder(pivot-Y*.062f,pivot+Y*.062f,.015f,6,12);
                b.BevelBox(P(.099f,0,-.243f),P(.031f,.076f,.055f),10,.006f);
                if(!fine)return;
                for(int i=0;i<10;i++)
                {
                    var q=Quaternion.AngleAxis(i*36,Z);
                    b.Box(q*P(0,.070f,.377f),P(.018f,.012f,.486f),1,q);
                }
                foreach(float z in new[]{.127f,.625f})
                {
                    Ring(b,Z*z,Z*(z+.026f),.081f,.067f,10,15,28);
                    b.BevelBox(P(.066f,.041f,z+.014f),P(.047f,.022f,.026f),1,.004f);
                    Bolt(b,P(.079f,.052f,z+.014f),Y,.006f);
                }
                for(int i=0;i<8;i++)
                {
                    var q=Quaternion.AngleAxis(22.5f+i*45f,Z);
                    b.Box(q*P(0,.103f,-.258f),P(.035f,.011f,.039f),2,q);
                    Bolt(b,q*P(0,.11f,-.258f),q*Y,.008f);
                }
                Ring(b,Z*(-.285f),Z*(-.2829f),.096f,.0495f,6,2,32);
                Ring(b,Z*(-.2855f),Z*(-.285f),.065f,.050f,2,10,32);
                for(int i=0;i<12;i++)
                {
                    var q=Quaternion.AngleAxis(15f+30f*i,Z);
                    b.Box(q*P(0,.08f,-.2855f),P(.012f,.021f,.0011f),2,q);
                }
                Bolt(b,pivot+Y*.062f,Y,.013f);
                b.Cylinder(Z*(-.101f)+Y*.111f,Z*.103f+Y*.111f,.012f,2,14);
                b.Cylinder(Z*(-.095f)+Y*.074f,Z*(-.095f)+Y*.111f,.012f,10,12);
                b.Cylinder(Z*.098f+Y*.065f,Z*.098f+Y*.111f,.012f,10,12);
                for(int i=0;i<12;i++)b.Cylinder(Y*.111f+Z*(-.08f+i*.0145f),Y*.111f+Z*(-.072f+i*.0145f),.014f,1,12);
                b.BevelBox(P(.019f,.091f,-.204f),P(.085f,.031f,.044f),2,.006f);
                b.Cylinder(P(.042f,.104f,-.202f),P(.042f,.107f,-.202f),.015f,10,16);
                Top(b,"96",P(0,.107f,-.205f),.022f);
                Ring(b,Z*1.108f,Z*1.124f,.06f,.054f,6,2,28);
                b.BevelBox(P(0,.078f,.747f),P(.015f,.042f,.029f),2,.004f);
                b.Cylinder(P(0,.098f,.732f),P(0,.098f,.762f),.0045f,9,10);
            }

            internal static void Vent(MeshBuild b,bool fine)
            {
                var c=P(.102f,0,0);
                CannonModel.Profile(b,c,Z,fine?36:14,(-.268f,.115f,2),(-.249f,.115f,10),
                    (-.238f,.109f,1),(-.165f,.076f,1),(-.144f,.068f,1),(-.127f,.068f,10),
                    (-.113f,.076f,10),(-.079f,.076f,0),(-.064f,.095f,0),(-.036f,.101f,2),
                    (-.006f,.101f,10),(-.003f,.098f,10),(-.003f,.039f,15),
                    (-.055f,.036f,15),(-.142f,.048f,15),(-.259f,.097f,15),
                    (-.268f,.102f,2),(-.268f,.115f,10));
                b.BevelBox(P(.027f,0,-.044f),P(.084f,.08f,.057f),1,.012f);
                b.Cylinder(-Y*.039f,Y*.039f,.023f,10,12);
                b.Beam(P(.183f,.01f,-.042f),P(.205f,.046f,-.092f),.032f,10);
                b.BevelBox(P(.201f,.012f,-.045f),P(.035f,.069f,.046f),1,.008f);
                if(fine)
                {
                    Grip(b,handle,Z,.119f,.015f,9);
                    Bolt(b,P(.221f,.032f,-.044f),X,.009f);
                    for(int i=0;i<8;i++)
                    {
                        var q=Quaternion.AngleAxis(i*45+22.5f,Z);
                        b.Beam(c+q*P(0,.065f,-.154f),c+q*P(0,.107f,-.242f),.009f,10);
                        b.Box(c+q*P(0,.093f,-.057f),P(.021f,.017f,.029f),1,q);
                        Bolt(b,c+q*P(0,.101f,-.053f),q*Y,.008f);
                    }
                    Ring(b,c-Z*.2685f,c-Z*.268f,.112f,.106f,6,2,36);
                    b.BevelBox(P(.105f,.095f,-.048f),P(.071f,.026f,.039f),1,.005f);
                    b.Box(P(.105f,.1085f,-.048f),P(.039f,.001f,.011f),14);
                    b.Box(P(.105f,.1091f,-.048f),P(.019f,.001f,.012f),9);
                }
                else b.Cylinder(handle-Z*.058f,handle+Z*.058f,.016f,9,10);
            }

            internal static void Rack(MeshBuild b,bool fine)
            {
                var p=P(.384f,-.283f,-.423f);
                b.BevelBox(p,P(.244f,.026f,.477f),1,.01f);
                b.Beam(P(.079f,-.026f,-.142f),p+P(-.089f,0,.183f),.033f,1);
                b.Beam(P(.07f,.003f,.1f),p+P(.067f,0,.199f),.031f,0);
                b.Beam(P(.08f,-.045f,-.21f),p+P(-.089f,0,-.092f),.026f,1);
                var rail=P(.558f,-.226f,-.423f);
                b.Cylinder(rail-Z*.16f,rail+Z*.16f,.014f,2,fine?12:7);
                for(int s=-1;s<=1;s+=2)
                {
                    var q=rail+Z*(.151f*s);
                    b.Cylinder(q-X*.061f,q,.013f,10,9);
                    if(fine)
                    {
                        b.Cylinder(q-Z*(.125f*s),q-Z*(.018f*s),.0165f,1,16);
                        Bolt(b,q+Z*(.01f*s),Z*s,.007f);
                    }
                }
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(p+X*(s*.118f)+Y*.037f,P(.012f,.081f,.482f),0,.005f);
                    if(!fine)continue;
                    for(int j=0;j<3;j++)
                    {
                        var c=p+P(s*.121f,.033f,-.201f+.185f*j);
                        b.BevelBox(c,P(.014f,.081f,.041f),1,.005f);
                        Bolt(b,c+X*(s*.008f),X*s,.008f);
                    }
                }
                if(!fine)return;
                for(int j=-1;j<=1;j++)
                {
                    var c=p+X*(j*.099f)+Y*.02f;
                    b.BevelBox(c,P(.012f,.035f,.445f),2,.004f);
                    b.BevelBox(c-Z*.222f,P(.018f,.042f,.025f),10,.006f);
                }
                b.BevelBox(p-Z*.228f-Y*.015f,P(.215f,.049f,.024f),0,.006f);
                Plate(b,p-Z*.239f-Y*.014f,"VR-96",.148f,.039f);
                b.BevelBox(p+Z*.227f+Y*.037f,P(.231f,.075f,.024f),2,.008f);
            }

            internal static void SightHead(MeshBuild b,bool fine)
            {
                // Both the rubber rim and the exposed eyepiece retain a
                // physical aperture. The normal HUD remains on its sight axis.
                // Clear the hinge through its full swing. Keep the hardware
                // outside the lens cone, even with the gun at full elevation.
                var c=VcsRecoilless.Aperture+Z*.105f;
                var shoe=c+P(0,-.061f,.177f);
                b.Beam(P(-.068f,.026f,-.185f),shoe+Z*.037f,.033f,1);
                b.Beam(P(-.069f,.023f,-.113f),shoe+Z*.037f,.023f,2);
                b.Beam(P(-.064f,.048f,-.217f),shoe-Z*.026f,.022f,10);
                b.BevelBox(shoe,P(.077f,.029f,.189f),1,.008f);
                if(!fine)
                {
                    b.Cylinder(c,c+Z*.291f,.044f,1,14);
                    b.Cylinder(c-Z*.01f,c+Z*.064f,.054f,2,14);
                    b.Cylinder(c+Z*.278f,c+Z*.292f,.035f,4,12);
                    return;
                }
                // A short, wide exit pupil keeps the edge of the eyecup
                // distinct without masking the gunner's outer reticle marks.
                Ring(b,c-Z*.036f,c+Z*.041f,.058f,.045f,2,15,40);
                Ring(b,c-Z*.044f,c-Z*.034f,.064f,.047f,2,15,40);
                Ring(b,c-Z*.035f,c-Z*.031f,.056f,.044f,10,2,36);
                Ring(b,c+Z*.041f,c+Z*.237f,.053f,.043f,1,15,36);
                Ring(b,c+Z*.237f,c+Z*.273f,.054f,.044f,2,15,36);
                Ring(b,c+Z*.273f,c+Z*.289f,.06f,.048f,10,2,36);
                for(int i=0;i<5;i++)
                {
                    var p=c+Z*(.002f+.009f*i);
                    Ring(b,p,p+Z*.004f,.059f,.056f,2,2,28);
                }
                for(int j=0;j<4;j++)
                {
                    var q=Quaternion.AngleAxis(j*90,Z);
                    b.Box(c+q*Y*.0385f+Z*.234f,P(.0019f,.011f,.003f),j==2?9:14,q);
                }
                Graticule(b,c+Z*.232f);
                var turret=c+Z*.159f+Y*.054f;
                b.Cylinder(turret-Y*.01f,turret+Y*.015f,.027f,1,20);
                b.Cylinder(turret+Y*.011f,turret+Y*.032f,.029f,2,24);
                for(int i=0;i<20;i++)
                {
                    var q=Quaternion.AngleAxis(i*18,Y);
                    b.Box(turret+q*X*.029f+Y*.023f,P(.003f,.018f,.005f),10,q);
                }
                b.Box(turret+Y*.032f,P(.003f,.001f,.044f),14);
                b.Cylinder(c-X*.046f+Z*.159f,c-X*.069f+Z*.159f,.022f,2,16);
                b.Box(c+P(0,.054f,.102f),P(.038f,.005f,.053f),2);
                Top(b,"4",c+P(0,.057f,.102f),.02f);
                Bolt(b,shoe-X*.037f-Z*.007f,-X,.008f);
                Plate(b,shoe-Y*.001f-Z*.095f,"96",.075f,.023f);
            }

            // A thin etched plane behind the objective. Label full metres
            // using the deployed gun's projectile. FOV scales the etching.
            static void Graticule(MeshBuild b,Vector3 c)
            {
                float projection=c.z-VcsRecoilless.Aperture.z;
                void Ink(float x,float y,float width,float height,int paint=15,float z=0)
                {
                    var p=c+P(x,y,z);
                    var dx=X*(width*.5f);var dy=Y*(height*.5f);
                    b.Quad(p-dx+dy,p+dx+dy,p+dx-dy,p-dx-dy,paint);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    Ink(s*.0202f,0,.0278f,.00027f);
                    Ink(s*.031f,0,.0063f,.00088f);
                    for(int i=1;i<=5;i++)
                        Ink(s*(.005f*i+.005f),0,.00022f,i%2==1?.0018f:.001f);
                    Ink(s*.004f,0,.0036f,.00021f);
                }
                Ink(0,.0057f,.00021f,.0062f);
                float unit=Mathf.Abs(Physics.gravity.y)*100f/(VcsRecoilless.Velocity*VcsRecoilless.Velocity);
                for(int i=2;i<=18;i+=2)
                {
                    float y=-projection*Mathf.Tan(.5f*Mathf.Asin(Mathf.Clamp01(unit*i)));
                    bool label=i%4==0;
                    Ink(0,y,label?.0068f:.0025f,.00023f);
                    Ink(0,y-.00038f,.00021f,.00074f);
                    if(!label)continue;
                    var center=c+P(.0077f,y,0);
                    Text(b,(i*100).ToString(),center,.00199f,15);
                }
            }

            static void Round(MeshBuild b,bool live)
            {
                CannonModel.Profile(b,Vector3.zero,Z,24,(0,0,8),(0,.045f,8),(.007f,.045f,8),
                    (.009f,.041f,5),(.018f,.041f,5),(.022f,.043f,8),(.183f,.041f,5),
                    (.194f,.04f,10),(.201f,.038f,10),(.201f,.034f,10),(.18f,.035f,2),(.18f,0,15));
                b.Cylinder(-Z*.001f,Z*.0001f,.031f,5,20);
                b.Cylinder(-Z*.002f,Vector3.zero,.012f,2,16);
                b.Cylinder(-Z*.0023f,-Z*.002f,.009f,live?6:15,12);
                for(int i=0;i<12;i++)
                {
                    var q=Quaternion.AngleAxis(i*30,Z);
                    b.Cylinder(q*Y*.022f-Z*.0011f,q*Y*.022f-Z*.0017f,.0038f,2,8);
                    for(int j=0;j<6;j++)
                    {
                        float z=.035f+.024f*j;
                        var p=q*P(0,.0434f-.002f*(z-.022f)/.161f,z);
                        b.Cylinder(p-q*Y*.0019f,p,.0069f,2,8);
                    }
                }
                if(!live)return;
                CannonModel.Profile(b,Vector3.zero,Z,24,(.183f,.036f,1),(.202f,.038f,10),
                    (.212f,.042f,8),(.223f,.042f,8),(.23f,.043f,0),(.318f,.043f,0),
                    (.334f,.041f,9),(.344f,.04f,9),(.386f,.028f,0),(.424f,.012f,0),
                    (.433f,.009f,10),(.438f,.009f,6),(.441f,0,6));
                Top(b,"HEAT",P(0,.0433f,.272f),.015f);
                Top(b,"96",P(0,.0433f,.25f),.013f,9);
            }
        }
    }
}
