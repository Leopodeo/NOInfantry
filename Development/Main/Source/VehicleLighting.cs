using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The rheostats are local viewing preferences. They do not change
        // vehicle electrics, target visibility or another crew member's view.
        static int brightness=6,illumination=4;
        static Material cabinet;
        static Light lamp;
        static float GlassIntensity=>.46f+.09f*brightness;
        static Quaternion DialAngle(int i)=>Quaternion.AngleAxis(
            -38f*((i==16?brightness:illumination)-3),Vector3.forward);
        static Material CabMaterial
        {
            get
            {
                if(cabinet)return cabinet;
                cabinet=new Material(VcsFieldWeapons.HandMaterial){name="VCS / cab interior",hideFlags=HideFlags.DontSave};
                // Use the equipment atlas until the dedicated matte interior
                // is ready. Both paths use this one material and one crew light.
                if(cabinet.HasProperty("_EmissionMap")&&cabinet.HasProperty("_EmissionColor"))
                {
                    cabinet.SetTexture("_EmissionMap",cabinet.mainTexture);
                    cabinet.EnableKeyword("_EMISSION");
                }
                return cabinet;
            }
        }
        static void ApplyCabLight()
        {
            float level=illumination/6f;
            if(lamp)
            {
                lamp.enabled=illumination!=0;
                lamp.intensity=level*1.60f;
            }
            if(!cabinet)return;
            if(cabinet.HasProperty("_EmissionMap")&&cabinet.HasProperty("_EmissionColor"))
                cabinet.SetColor("_EmissionColor",new Color(1f,.972f,.905f)*(.014f+level*.202f));
            var tint=new Color(1+.15f*level,1+.15f*level,1+.15f*level,1);
            if(cabinet.HasProperty("_BaseColor"))cabinet.SetColor("_BaseColor",tint);
            else if(cabinet.HasProperty("_Color"))cabinet.SetColor("_Color",tint);
        }
        static void TurnDial(bool display,float scroll)
        {
            int before=display?brightness:illumination;
            int value=Mathf.Abs(scroll)>.01f?Mathf.Clamp(before+(scroll>0?1:-1),0,6):(before+1)%7;
            if(value==before)return;
            if(display)
            {
                brightness=value;
                if(workGlass)workGlass.GetComponent<CanvasGroup>().alpha=GlassIntensity;
            }
            else
            {
                illumination=value;
                ApplyCabLight();
            }
            nextPaint=0;
            CabCue("VehicleKnob");
        }
    }
}
