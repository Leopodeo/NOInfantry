using UnityEngine;

namespace NOInfantry.Squads
{
    // Geometry is in doorway units, with the compartment receding along local +Z.
    // These are static batches shared between hulls, only enabled when in use.
    internal static class TroopBayDetail
    {
        // The hull rear can be sloped while the seating and floor are level.
        internal static Mesh LevelCabin(string hull,float height,float slope)
        {
            return ModelAssets.Get("Rear passenger compartment 0922 "+hull,b=>
            {
                Build(b);
                float r=slope*Mathf.Deg2Rad;
                b.FloorDirection(Mathf.Sin(r)/height,Mathf.Cos(r));
            });
        }
        internal static Mesh Liner=>ModelAssets.Get("Side hinged inner liner",b=>
        {
            b.BevelBox(new Vector3(0,.5f,-.009f),new Vector3(.998f,.997f,.080f),1,.018f);
            b.Box(new Vector3(0,.498f,.033f),new Vector3(.84f,.811f,.022f),2);
            foreach(float y in new[]{.16f,.34f,.65f,.83f})
                b.Box(new Vector3(0,y,.054f),new Vector3(.76f,.038f,.027f),1);
            b.Cylinder(new Vector3(-.2f,.516f,.127f),new Vector3(.2f,.516f,.127f),.024f,10,8);
            for(int i=-1;i<=1;i+=2)
                b.Cylinder(new Vector3(i*.2f,.516f,.05f),new Vector3(i*.2f,.516f,.127f),.018f,10,7);
        });
        internal static Mesh Tread => ModelAssets.Get("Interior face of passenger ramp 0922",BuildTread);
        internal static void Build(MeshBuild b)
        {
            // Box out the inside of the hull and seal the joins to the aperture.
            b.Box(new Vector3(0,.485f,2.14f),new Vector3(1.13f,1.08f,.055f),2);
            b.Box(new Vector3(0,-.013f,1f),new Vector3(1.08f,.072f,2.16f),2);
            b.Box(new Vector3(0,.995f,1f),new Vector3(1.08f,.076f,2.16f),1);
            for(int j=0;j<12;j++)
                b.Box(new Vector3(0,.026f,.055f+j*.172f),new Vector3(.66f,.014f,.031f),10);
            for(int side=-1;side<=1;side+=2)
            {
                b.Box(new Vector3(.519f*side,.49f,1f),new Vector3(.065f,1.02f,2.16f),1);
                b.Box(new Vector3(.459f*side,.49f,.106f),new Vector3(.035f,.965f,.33f),2);
                b.Box(new Vector3(.444f*side,.49f,.10f),new Vector3(.021f,.948f,.18f),5);
                b.Box(new Vector3(.47f*side,.763f,1.12f),new Vector3(.041f,.12f,1.71f),2);
                b.Cylinder(new Vector3(.341f*side,.884f,.16f),new Vector3(.341f*side,.884f,1.94f),.016f,10,7);
                b.Box(new Vector3(.392f*side,.169f,1.13f),new Vector3(.188f,.295f,1.55f),2);
                for(int seat=0;seat<3;seat++)
                {
                    float z=.553f+seat*.505f;
                    b.BevelBox(new Vector3(.385f*side,.337f,z),new Vector3(.221f,.078f,.46f),0,.017f);
                    b.BevelBox(new Vector3(.445f*side,.566f,z),new Vector3(.079f,.34f,.425f),0,.021f);
                    b.Box(new Vector3(.398f*side,.57f,z+.104f),new Vector3(.017f,.329f,.035f),2);
                    b.Box(new Vector3(.398f*side,.57f,z-.104f),new Vector3(.017f,.329f,.035f),2);
                    b.Box(new Vector3(.39f*side,.442f,z+.104f),new Vector3(.014f,.038f,.049f),10);
                    b.Box(new Vector3(.304f*side,.169f,z),new Vector3(.027f,.19f,.382f),1);
                    b.Box(new Vector3(.286f*side,.212f,z),new Vector3(.016f,.033f,.14f),10);
                    b.Box(new Vector3(.341f*side,.92f,z),new Vector3(.026f,.09f,.04f),2);
                }
                // Visible grab handles on the jamb and one small rear service panel.
                b.Cylinder(new Vector3(.405f*side,.347f,.076f),new Vector3(.405f*side,.658f,.076f),.014f,10,8);
                foreach(float h in new[]{.347f,.658f})
                    b.Cylinder(new Vector3(.405f*side,h,.076f),new Vector3(.446f*side,h,.084f),.016f,2,7);
                b.BevelBox(new Vector3(.165f*side,.568f,2.071f),new Vector3(.277f,.48f,.08f),1,.018f);
                for(int j=0;j<4;j++)b.Box(new Vector3(.165f*side,.61f+j*.034f,2.023f),new Vector3(.204f,.016f,.014f),2);
            }
            b.Box(new Vector3(0,.927f,.681f),new Vector3(.18f,.042f,.46f),2);
            b.Box(new Vector3(0,.898f,.681f),new Vector3(.095f,.023f,.38f),6);
        }
        private static void BuildTread(MeshBuild b)
        {
            // Reverse side only. Livery, handles and windows move with the cut panel.
            b.Box(new Vector3(0,.482f,.003f),new Vector3(.982f,.972f,.045f),1);
            b.Box(new Vector3(0,.483f,.027f),new Vector3(.743f,.852f,.023f),2);
            for(int i=0;i<10;i++)
            {
                float y=.079f+i*.088f;
                b.Box(new Vector3(0,y,.048f),new Vector3(.74f,.023f,.022f),10);
            }
            foreach(int side in new[]{-1,1})
            {
                b.Box(new Vector3(side*.397f,.485f,.033f),new Vector3(.051f,.922f,.06f),5);
                b.Box(new Vector3(side*.409f,.484f,.063f),new Vector3(.014f,.88f,.011f),2);
                for(int j=0;j<4;j++)
                    b.Box(new Vector3(side*.398f,.098f+j*.252f,.074f),new Vector3(.035f,.039f,.016f),10);
            }
        }
    }
}
