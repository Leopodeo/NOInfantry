using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        // Several teams use the same role for two different sources of
        // ammunition. Cache the light tube separately when swapping soldiers.
        internal static bool LightTube(Member m)=>LightGuidedLauncher.Is(m.Secondary)||
            InfantryProjectiles.IsLightRocket(m.Secondary?.info);

        static float TubeLength(Member m)
        {
            if(m.Role==Role.Grenadier)return RotaryLength;
            if(m.Role==Role.Manpads)return .868f;
            if(m.Secondary is MissileLauncher)return LightTube(m)?.693f:.824f;
            return LightTube(m)?.595f:.711f;
        }

        static void LauncherFittings(MeshBuild b,Member member,float radius,float length)
        {
            if(member.Role==Role.Manpads)return;
            bool light=LightTube(member),seeker=member.Secondary is MissileLauncher;
            if(!seeker)
            {
                // Two thermally insulated cheeks with retainers. The shorter
                // carry launcher uses dark composite furniture.
                for(int s=-1;s<=1;s+=2)
                {
                    float x=s*(radius-.001f);
                    b.BevelBox(P(x,.026f,.332f),P(.012f,.056f,.302f),light?1:13,.004f);
                    for(int i=0;i<6;i++)
                        b.Box(P(x+.006f*s,.018f,.202f+i*.051f),P(.002f,.036f,.0024f),light?2:5);
                    for(int i=0;i<2;i++)
                    {
                        var pin=P(x+.005f*s,.033f,.193f+.277f*i);
                        b.Cylinder(pin,pin+P(.0025f*s,0,0),.005f,2,10);
                        b.Cylinder(pin+P(.0025f*s,0,0),pin+P(.003f*s,0,0),.003f,10,6);
                    }
                }
                b.BevelBox(P(-.046f,.041f,.204f),P(.024f,.027f,.068f),2,.003f);
                Stud(b,P(-.046f,.041f,.169f),.007f);
                b.Cylinder(P(-.05f,.012f,.316f),P(-.05f,.061f,.316f),.007f,10,12);
                b.Box(P(-.05f,.062f,.316f),P(.012f,.006f,.029f),1);
                if(!light)
                    b.Frustum(P(0,.028f,.059f),P(0,.028f,.096f),.052f,.044f,2,20);
                return;
            }

            // Guided launchers have a reinforced transport collar, a hinged
            // carrying bow, and their own padded shoulder and sight brackets.
            // These sit on the side opposite the offset eyepiece.
            void Band(float z,float r,float w,int swatch)=>
                b.Cylinder(P(0,.028f,z),P(0,.028f,z+w),r,swatch,24);
            Band(.082f,radius+.008f,.015f,1);
            Band(.100f,radius+.006f,.006f,10);
            Band(length-.057f,radius+.006f,.021f,2);
            Band(length-.047f,radius+.007f,.004f,10);
            for(int j=0;j<8;j++)
            {
                var q=Quaternion.AngleAxis(j*45,Vector3.forward);
                b.Box(P(0,.028f,.096f)+q*P(0,radius+.008f,0),P(.025f,.005f,.022f),2,q);
                if(!light)b.Box(P(0,.028f,length-.046f)+q*P(0,radius+.007f,0),P(.023f,.006f,.026f),1,q);
            }
            float h=.028f+radius;
            b.BevelBox(P(.020f,h-.001f,.192f),P(.045f,.017f,.149f),2,.005f);
            for(int j=0;j<7;j++)
                b.Box(P(.021f,h+.0075f,.138f+j*.018f),P(.034f,.003f,.006f),1);
            b.BevelBox(P(.006f,h+.002f,.458f),P(.034f,.012f,.203f),light?5:1,.003f);
            for(int i=0;i<2;i++)
            {
                float z=.381f+i*.154f;
                b.BevelBox(P(.006f,h+.019f,z),P(.026f,.039f,.022f),2,.004f);
                b.Cylinder(P(-.010f,h+.029f,z),P(.022f,h+.029f,z),.006f,10,12);
                b.Cylinder(P(-.011f,h+.029f,z),P(-.010f,h+.029f,z),.003f,15,6);
            }
            b.BevelBox(P(.006f,h+.038f,.458f),P(.023f,.016f,.169f),1,.003f);
            for(int j=0;j<8;j++)
                b.Box(P(.006f,h+.046f,.406f+j*.015f),P(.018f,.002f,.005f),2);
            b.Box(P(-.055f,.025f,.215f),P(.036f,.046f,.076f),1);
            b.BevelBox(P(-.054f,.034f,.181f),P(.041f,.024f,.029f),2,.004f);
            Stud(b,P(-.055f,.032f,.166f),.008f);
            b.BevelBox(P(-.049f,.052f,.18f),P(.019f,.006f,.022f),10,.001f);
            b.Box(P(-.049f,.0555f,.178f),P(.009f,.001f,.004f),9);
        }
    }
}
