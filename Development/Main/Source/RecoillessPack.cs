using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        internal static Mesh PackedRifle()
        {
            var b=new MeshBuild();
            DirectModel.PackedRifle(b,true);
            for(int i=-1;i<=1;i+=2)
                Spade(b,i,StationPalm(i),new Vector3(i*.047f,.004f,.123f));
            return CloseMesh(b,"Packed VR-96");
        }
    }

    internal sealed partial class DirectModel
    {
        // The same tube and vent as the deployed piece, carried with the
        // optics covered, foregrips folded in and the legs telescoped.
        internal static void PackedRifle(MeshBuild b,bool close)
        {
            var centre=P(0,.039f,.196f);
            void Translate(int first,Vector3 by)
            {
                for(int i=first;i<b.vertices.Count;i++)b.vertices[i]+=by;
            }
            int start=b.vertices.Count;
            Recoilless.Barrel(b,close);
            Translate(start,centre);
            start=b.vertices.Count;
            Recoilless.Vent(b,close);
            Translate(start,centre+Recoilless.Hinge);
            var glass=P(.143f,.026f,.228f);
            b.Cylinder(glass,glass+Z*.294f,.052f,1,close?26:10);
            b.Cylinder(glass,glass+Z*.041f,.058f,2,close?26:10);
            b.Cylinder(glass+Z*.263f,glass+Z*.306f,.055f,2,close?26:10);
            b.Cylinder(glass+Z*.018f,glass+Z*.029f,.059f,10,close?26:10);
            for(int i=0;i<2;i++)
            {
                var saddle=glass+Z*(.068f+i*.173f);
                b.Beam(saddle,saddle-X*.101f,.045f,1);
                b.Cylinder(saddle,saddle+Z*.023f,.057f,10,close?26:10);
            }
            if(close)
            {
                Plate(b,glass-Z*.003f,"4",.053f,.037f);
                var plate=P(0,.118f,.264f);
                b.BevelBox(plate,P(.077f,.018f,.062f),2,.004f);
                Top(b,"VR",plate+Y*.0092f-Z*.011f,.023f);
                Top(b,"96",plate+Y*.0092f+Z*.014f,.019f,9);
            }
            for(int i=-1;i<=1;i++)
            {
                var leg=P(i*.048f,-.076f,.27f);
                b.Cylinder(leg,leg+Z*.516f,.022f,1,close?12:7);
                b.Cylinder(leg+Z*.499f,leg+Z*.538f,.024f,10,close?12:7);
                b.Cylinder(leg+Z*.531f,leg+Z*.68f,.016f,1,close?12:7);
                b.BevelBox(leg+Z*.68f,P(.041f,.052f,.021f),2,.004f);
            }
            foreach(float z in new[]{.297f,.688f})
            {
                b.BevelBox(P(0,-.064f,z),P(.171f,.082f,.043f),2,.012f);
                b.BevelBox(P(0,-.063f,z),P(.172f,.076f,.019f),1,.008f);
                if(close)Bolt(b,P(-.086f,-.061f,z),-X,.008f);
            }
        }
    }
}
