using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        internal const float HoloEye=.093f,HoloPlane=.197f;
        internal static float Barrel(Member m,byte slot)
        {
            if((slot==1||slot==2)&&CannonRules.IsGun(m.Weapon))return 1.411f;
            if(slot==2)return m.Owner.Spec.Key=="MG_TEAM"?.84f:.81f;
            if(slot==1)return TubeLength(m);
            if(m.Role==Role.Sniper)return VcsVisualMotion.Heavy(m)?1.05f:.87f;
            return m.Role==Role.Rifle||m.Role==Role.Recon||m.Role==Role.MachineGun||
                m.Role==Role.LightMachineGun?.67f:.57f;
        }
        internal static Vector3 SightLine(Member m,byte slot,bool iron)
        {
            if(slot==1&&CannonRules.IsGun(m.Weapon))return P(0,.152f,0);
            if(slot==1&&m.Secondary is MissileLauncher)return P(-.105f,.084f,0);
            if(slot==1&&m.Secondary is not DemolitionWeapon)return P(0,.122f,0);
            if(slot==2&&m.Owner.Spec.Key!="MG_TEAM")return P(0,.152f,0);
            if(m.Role==Role.Sniper)return P(0,.087f,0);
            return P(0,iron?.079f:HoloEye,0);
        }

        // Give the close-up meshes a constant physical texel density. The stock
        // swatch coordinates fit a whole vehicle, with only a few texels across
        // the eye piece. No UV crosses the edge into the next material.
        internal static Mesh CloseMesh(MeshBuild b,string name)
        {
            var uv=b.uvs;var point=b.vertices;
            for(int i=0;i<point.Count;i+=3)
            {
                var a=point[i];var c=point[i+1];var d=point[i+2];
                int plane=EquipmentFinish.Plane(a,c,d);
                int paint=Mathf.Clamp((int)(uv[i].x*16),0,15);
                int u=plane==0?2:0,v=plane==1?2:1;
                float loX=Mathf.Min(a[u],Mathf.Min(c[u],d[u])),loY=Mathf.Min(a[v],Mathf.Min(c[v],d[v]));
                float hiX=Mathf.Max(a[u],Mathf.Max(c[u],d[u])),hiY=Mathf.Max(a[v],Mathf.Max(c[v],d[v]));
                float scale=.82f/Mathf.Max(.145f,Mathf.Max(hiX-loX,hiY-loY));
                float sx=Mathf.Clamp(.5f-Mathf.Round((loX+hiX)*.5f*scale),.064f-loX*scale,.936f-hiX*scale);
                float sy=Mathf.Clamp(.5f-Mathf.Round((loY+hiY)*.5f*scale),.064f-loY*scale,.936f-hiY*scale);
                for(int j=i;j<i+3;j++)uv[j]=new Vector2((paint+sx+point[j][u]*scale)/16,sy+point[j][v]*scale);
            }
            // Source vertices are deliberately split at hard edges, including
            // the rig's grip seams. A high-detail mesh can exceed 16-bit indices.
            var result=new Mesh{name="VCS / "+name,hideFlags=HideFlags.DontSave,
                indexFormat=point.Count>65534?IndexFormat.UInt32:IndexFormat.UInt16};
            result.SetVertices(point);result.SetUVs(0,uv);result.SetTriangles(b.triangles,0);
            result.RecalculateNormals();result.RecalculateBounds();ArtSurface.SmoothMesh(result);
            return result;
        }

        static void Knurled(MeshBuild b,Vector3 centre,Vector3 axis,float radius,float depth,int n)
        {
            var a=centre-axis*depth*.5f;
            b.Cylinder(a,centre+axis*depth*.5f,radius,2,n*2);
            var u=Vector3.Cross(axis,Vector3.forward).normalized;
            for(int j=0;j<n;j++)
            {
                var v=Quaternion.AngleAxis(j*360f/n,axis)*u;
                b.Box(centre+v*radius,P(.0016f,.0016f,depth*.94f),j%5==0?10:1,Quaternion.LookRotation(axis));
            }
        }
        static void Retainer(MeshBuild b,Vector3 location,float size)
        {
            b.Cylinder(location+Vector3.forward*.002f,location,size,10,14);
            b.Cylinder(location,location+Vector3.back*.00035f,size*.58f,15,6);
        }
        static void Upper(MeshBuild b,Body style,float length,bool wide,bool team)
        {
            bool mg=style==Body.Belt||style==Body.Light;
            float width=mg?.0365f:style==Body.Heavy?.0335f:.0295f;
            // Captive rear latch, recessed screws, cheek riser and rail index.
            b.BevelBox(P(0,.024f,.143f),P(.044f,.017f,.027f),1,.003f);
            Housing(b,mg,wide);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*width;
                b.Box(P(x*.79f,.031f,.246f),P(.0028f,.004f,.154f),10);
                b.Box(P(x*.69f,.0385f,.248f),P(.0023f,.0015f,.156f),1);
                b.Box(P(x*.70f,.029f,.156f),P(.014f,.019f,.012f),1);
                b.Box(P(x*.85f,.022f,.152f),P(.016f,.007f,.021f),2);
                for(int j=0;j<5;j++)b.Box(P(x*.82f,.022f,.142f+j*.003f),P(.017f,.008f,.0013f),10);
                Retainer(b,P(x*.66f,.028f,.1495f),.0042f);
                for(int j=0;j<3;j++)
                {
                    float z=.181f+.061f*j;
                    b.Cylinder(P(x,.021f,z),P(x+side*.002f,.021f,z),.0042f,10,10);
                    b.Cylinder(P(x+side*.002f,.021f,z),P(x+side*.0024f,.021f,z),.0025f,15,6);
                }
                for(int i=0;i<7;i++)b.Box(P(side*.013f,.0459f,.169f+i*.016f),P(.004f,.0006f,.0016f),i%4==0?12:6);
                b.Box(P(side*.0245f,.005f,.068f),P(.003f,.015f,.075f),1);
                for(int i=0;i<7;i++)b.Box(P(side*.0257f,.004f,.039f+.0095f*i),P(.002f,.01f,.003f),2);
            }
            b.Box(P(0,.031f,.108f),P(.03f,.002f,.017f),1);
            b.Box(P(-.03f,-.027f,.201f),P(.009f,.01f,.029f),10,Quaternion.Euler(25,0,0));
            b.Cylinder(P(-.029f,-.022f,.212f),P(-.035f,-.022f,.212f),.006f,2,12);
            if(team||wide)
            {
                // Matte heat shield with vent inserts. Both the stationary team
                // position and the 20 mm receiver have their own silhouettes.
                float start=wide?.646f:.563f,end=length-(wide?.105f:.064f);
                b.Cylinder(P(0,0,start),P(0,0,end),wide?.028f:.026f,1,24);
                for(int j=0;j<9;j++)
                {
                    float z=Mathf.Lerp(start+.015f,end-.016f,j/8f);
                    for(int k=0;k<6;k++)
                    {
                        var q=Quaternion.AngleAxis(60*k,Vector3.forward);
                        b.Box(q*P(0,wide?.0278f:.0258f,z),P(.009f,.0015f,.013f),15,q);
                    }
                }
                b.Cylinder(P(0,0,end-.014f),P(0,0,end),.031f,10,18);
                b.Cylinder(P(0,0,end),P(0,0,length-.008f),.021f,2,18);
                if(wide)
                {
                    // Preserve the actual spaces between the three baffles of
                    // the world gun. The rear bevel is visible along the bore.
                    b.Frustum(P(0,0,length-.104f),P(0,0,length-.089f),.022f,.028f,2,24);
                    for(int j=0;j<3;j++)
                    {
                        float at=length-.085f+j*.029f;
                        b.BevelBox(P(0,0,at),P(.078f,.057f,.0115f),2,.0045f);
                        for(int side=-1;side<=1;side+=2)
                            b.BevelBox(P(.033f*side,0,at-.006f),P(.006f,.038f,.003f),10,.001f);
                    }
                    for(int s=-1;s<=1;s+=2)
                        b.BevelBox(P(0,s*.026f,length-.055f),P(.043f,.007f,.074f),1,.002f);
                    b.Cylinder(P(0,0,length-.005f),P(0,0,length+.001f),.022f,2,20);
                    b.Cylinder(P(0,0,length+.001f),P(0,0,length+.002f),.012f,15,20);
                }
            }
        }

        // Sight axis is shared with the ADS transform; the top of the post,
        // rear aperture and native camera ray coincide at full shoulder.
        static void Irons(MeshBuild b,float length)
        {
            const float y=.079f,z=.192f;
            float fore=Mathf.Min(.612f,length-.121f);
            b.BevelBox(P(0,.049f,z),P(.041f,.014f,.04f),1,.0025f);
            b.BevelBox(P(0,.060f,z),P(.032f,.018f,.021f),2,.0025f);
            EquipmentGeometry.Ring(b,P(0,y,z-.007f),P(0,y,z+.006f),.0165f,.012f,2,15,32);
            EquipmentGeometry.Ring(b,P(0,y,z-.0074f),P(0,y,z-.0071f),.0154f,.0144f,10,2,32);
            b.Cylinder(P(-.023f,.057f,z),P(.023f,.057f,z),.0065f,10,14);
            Knurled(b,P(.023f,.057f,z),Vector3.right,.009f,.008f,12);
            WindageScale(b,P(0,.0587f,z-.0117f),.029f);
            b.BevelBox(P(0,.048f,fore),P(.038f,.013f,.032f),2,.002f);
            b.Frustum(P(0,.052f,fore),P(0,.064f,fore),.008f,.005f,10,12);
            b.Box(P(0,.0715f,fore),P(.0025f,.015f,.005f),2);
            b.Box(P(0,.076f,fore-.00265f),P(.0016f,.004f,.00045f),14);
            for(int side=-1;side<=1;side+=2)
            {
                b.Box(P(.015f*side,.066f,fore),P(.003f,.031f,.018f),2,Quaternion.Euler(0,0,-12*side));
                b.Box(P(.0195f*side,.085f,fore),P(.003f,.012f,.018f),2,Quaternion.Euler(0,0,-25*side));
                b.Box(P(.013f*side,.060f,z-.011f),P(.005f,.001f,.001f),12);
            }
        }

        static void Sight(MeshBuild b,float rise=0f)
        {
            const float z=.259f;
            float y=.095f+rise;
            Vector3 At(float x,float h,float f)=>P(x,y+h,z+f);
            b.BevelBox(At(0,-.044f-rise*.5f,0),P(.047f,.016f+rise,.083f),1,.003f);
            b.BevelBox(At(0,-.034f,-.004f),P(.052f,.014f,.067f),2,.003f);
            b.BevelBox(At(0,-.029f,-.021f),P(.044f,.009f,.039f),1,.002f);
            WindageScale(b,At(0,-.029f,-.041f),.042f);
            for(int j=0;j<3;j++)
            {
                b.BevelBox(At(0,-.044f+j*.002f,-.042f),P(.035f,.001f,.0028f),2,.00032f);
            }
            // A rounded rectangular window made from concentric swept strips
            // avoids opaque glass and keeps a stable open view at all FOVs.
            Vector3 Corner(int n,int radius,float forward)
            {
                int quadrant=(n/7)&3;
                float angle=(quadrant*90+(n%7)*15)*Mathf.Deg2Rad;
                float r=.005f+radius*.001f;
                return At((quadrant==1||quadrant==2?-.0155f:.0155f)+Mathf.Cos(angle)*r,
                    (quadrant>=2?-.019f:.016f)+Mathf.Sin(angle)*r,forward);
            }
            for(int n=0;n<28;n++)
            {
                Vector3 Point(int i,int r,float f)=>Corner(i%28,r,f);
                void Strip(int r0,float f0,int r1,float f1,int material)=>b.Quad(
                    Point(n,r0,f0),Point(n+1,r0,f0),Point(n+1,r1,f1),Point(n,r1,f1),material);
                Strip(5,-.016f,5,.013f,2);
                Strip(5,.013f,0,.013f,1);
                Strip(0,.013f,0,-.015f,15);
                Strip(0,-.015f,1,-.016f,10);
                Strip(1,-.016f,2,-.016f,1);
                Strip(2,-.016f,4,-.016f,2);
                Strip(4,-.016f,5,-.016f,10);
            }
            for(int side=-1;side<=1;side+=2)
            {
                Retainer(b,At(side*.018f,-.034f,-.038f),.0032f);
                Knurled(b,At(.027f*side,-.013f,0),Vector3.right,.0085f,.008f,12);
                b.Box(At(.0224f*side,0,-.0164f),P(.0016f,.001f,.0007f),12);
                b.Box(At(.023f*side,-.026f,-.005f),P(.006f,.013f,.037f),1);
            }
        }

        // The native receiver mesh includes its third-person glass and
        // housing. Remove those triangles before fitting a first-person
        // sight. The rail crest ends at .04561; the two legacy mounts also
        // have a downward-facing mounting sole sunk below the rail crest.
        static void StripIntegratedSight(MeshBuild b,bool sniper)
        {
            var v=b.vertices;var uv=b.uvs;int dst=0;
            float sole=sniper?.042f:.0435f;
            for(int i=0;i<v.Count;i+=3)
            {
                bool above=false,bottom=true;
                for(int j=0;j<3;j++)
                {
                    var p=v[i+j];
                    bool span=p.z>.100f&&p.z<.450f;
                    above|=span&&p.y>.046f;
                    bottom&=span&&Mathf.Abs(p.y-sole)<.00001f;
                }
                if(above||bottom)continue;
                // MeshBuild.Tri emits exactly three independent vertices and
                // sequential indices. Compact before the close-up normal pass.
                if(dst!=i)for(int j=0;j<3;j++){v[dst+j]=v[i+j];uv[dst+j]=uv[i+j];}
                dst+=3;
            }
            int removed=v.Count-dst;
            v.RemoveRange(dst,removed);uv.RemoveRange(dst,removed);b.triangles.RemoveRange(dst,removed);
        }

        internal static Mesh BuildHands(Member m,byte slot,int part,bool iron)
        {
            var role=m.Role;
            bool wide=VcsVisualMotion.Heavy(m),team=slot==2&&m.Owner.Spec.Key=="MG_TEAM";
            Body style=role==Role.LightMachineGun?Body.Light:role==Role.MachineGun?Body.Belt:
                role==Role.Sniper?(wide?Body.Heavy:Body.Marksman):role==Role.Recon?Body.Patrol:role==Role.Rifle?Body.Rifle:Body.Carbine;
            var b=new MeshBuild();
            if(part==0)
            {
                float length=Barrel(m,slot);
                if(team)StationGun(b,length);else Model(b,style,length);
                if(!team)StripIntegratedSight(b,role==Role.Sniper);
                // The prismatic and variable optics are cached once each
                // and attached by VcsOptic to this same moving receiver.
                if(!(slot==0&&role==Role.Sniper)&&!VcsKit.CombatScope(m,slot,iron))
                {
                    if(iron)Irons(b,length);else Holo(b);
                }
                Upper(b,style,length,wide,team);
                if(style==Body.Rifle||style==Body.Patrol)PatrolLight(b,style==Body.Patrol);
                if(style==Body.Marksman)SideRail(b,-1,.495f,.008f,2);
            }
            else if(part==1)
            {
                if(team)StationFeed(b);else Feed(b,style);
                if(wide)
                {
                    b.BevelBox(P(0,-.137f,.305f),P(.047f,.065f,.094f),2,.004f);
                    b.Box(P(0,-.17f,.305f),P(.051f,.009f,.098f),10);
                }
            }
            else if(part==2)Slide(b,style);
            return CloseMesh(b,role+" / "+part);
        }
        internal static Material HandMaterial=>Finish;
    }
}
