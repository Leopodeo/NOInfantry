using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class EquipmentGeometry
    {
        // A hollow exterior surface for model apertures and wheel rims.
        internal static void Ring(MeshBuild mesh,Vector3 back,Vector3 front,float outer,float inner,int paint,int inside,int segments=20)
        {
            var axis=(front-back).normalized;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
            var v=Vector3.Cross(axis,u);
            for(int i=0;i<segments;i++)
            {
                float angle=2f*Mathf.PI*i/segments,next=2f*Mathf.PI*(i+1)/segments;
                var a=u*Mathf.Cos(angle)+v*Mathf.Sin(angle);
                var b=u*Mathf.Cos(next)+v*Mathf.Sin(next);
                mesh.Quad(back+a*outer,back+b*outer,front+b*outer,front+a*outer,paint);
                mesh.Quad(back+b*inner,back+a*inner,front+a*inner,front+b*inner,inside);
                mesh.Quad(front+a*inner,front+a*outer,front+b*outer,front+b*inner,paint);
                mesh.Quad(back+a*outer,back+a*inner,back+b*inner,back+b*outer,paint);
            }
        }

        // Wheel axis is X. The existing animation rotates the same pivot.
        internal static void Wheel(MeshBuild mesh,Vector3 center,float radius,float halfWidth,bool motorcycle)
        {
            int rubber=2,sidewall=15,metal=motorcycle?10:1,hub=2;
            float rim=radius*(motorcycle?.71f:.58f);
            float shoulder=radius*.94f;
            Ring(mesh,center+Vector3.left*halfWidth,center+Vector3.right*halfWidth,shoulder,rim,rubber,sidewall,motorcycle?40:24);
            Ring(mesh,center+Vector3.left*halfWidth*.76f,center+Vector3.right*halfWidth*.76f,radius*.98f,rim,sidewall,rubber,motorcycle?40:24);
            Ring(mesh,center+Vector3.left*halfWidth*1.01f,center+Vector3.right*halfWidth*1.01f,rim,rim*.85f,metal,hub,motorcycle?32:20);
            mesh.Cylinder(center+Vector3.left*halfWidth*1.25f,center+Vector3.right*halfWidth*1.25f,radius*.21f,hub,16);
            mesh.Cylinder(center+Vector3.left*halfWidth*1.3f,center+Vector3.right*halfWidth*1.3f,radius*.12f,metal,12);
            if(!motorcycle)
            {
                // A dished steel wheel, recessed vents and studs on both faces.
                foreach(float sign in new[]{-1f,1f})
                {
                    Vector3 outboard=Vector3.right*sign;
                    var shoulderAt=center+outboard*(halfWidth*.68f);
                    mesh.Frustum(shoulderAt,shoulderAt+outboard*(halfWidth*.37f),rim*.93f,rim*.44f,metal,20);
                    mesh.Cylinder(shoulderAt+outboard*halfWidth*.36f,shoulderAt+outboard*halfWidth*.45f,rim*.46f,0,20);
                    Ring(mesh,center+outboard*halfWidth,center+outboard*(halfWidth*1.04f),rim*1.035f,rim*.96f,10,hub,20);
                    Fasteners(mesh,shoulderAt+outboard*halfWidth*.45f,outboard,rim*.398f,rim*.046f,6,10);
                    for(int i=0;i<8;i++)
                    {
                        var v=Quaternion.AngleAxis(i*45f,Vector3.right)*Vector3.up;
                        var p=shoulderAt+v*(rim*.685f);
                        mesh.Cylinder(p+outboard*(halfWidth*.08f),p+outboard*(halfWidth*.222f),rim*.105f,15,7);
                    }
                }
            }
            int spokes=motorcycle?12:0;
            for(int i=0;i<spokes;i++)
            {
                float angle=2*Mathf.PI*i/spokes;
                var outwards=new Vector3(0,Mathf.Cos(angle),Mathf.Sin(angle));
                foreach(float side in new[]{-1f,1f})
                {
                    var face=center+Vector3.right*(side*halfWidth*.81f);
                    mesh.Beam(face+outwards*(radius*.18f),face+outwards*(rim*.89f),motorcycle?.008f:.027f*radius/.34f,metal);
                }
            }
            const int treads=22;
            for(int i=0;i<treads;i++)
            {
                float degrees=360f*i/treads;
                var local=Quaternion.AngleAxis(degrees,Vector3.right);
                var shape=local*Quaternion.AngleAxis(i%2==0?15f:-15f,Vector3.up);
                Vector3 at=center+local*(Vector3.up*radius*.977f);
                if(motorcycle)
                    mesh.Box(at,new Vector3(halfWidth*1.79f,radius*.046f,radius*.135f),rubber,shape);
                else for(int side=-1;side<=1;side+=2)
                    mesh.Box(at+Vector3.right*(side*.476f*halfWidth),new Vector3(halfWidth*.97f,radius*.046f,radius*.129f),
                        rubber,local*Quaternion.AngleAxis(side*22f,Vector3.up));
            }
        }

        internal static void Fasteners(MeshBuild mesh,Vector3 center,Vector3 axis,float pattern,float radius,int count,int color)
        {
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
            var v=Vector3.Cross(axis,u);
            for(int i=0;i<count;i++)
            {
                float angle=2f*Mathf.PI*i/count;
                var p=center+(u*Mathf.Cos(angle)+v*Mathf.Sin(angle))*pattern;
                mesh.Cylinder(p,p+axis*radius*.68f,radius,color,6);
            }
        }
    }
}
