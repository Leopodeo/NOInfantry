using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static readonly string[] howitzerActions={
            "OPEN BREECH","ALIGN PROJECTILE","SEAT PROJECTILE","ALIGN CHARGE","SEAT CHARGE","LOCK BREECH","HANDS CLEAR"
        };
        static void HowitzerHud(float scale)
        {
            int k=Mathf.Clamp(VcsHowitzer.Step,0,6);
            bool pad=VcsHowitzer.Gamepad;
            if(VcsHowitzer.Focused)
                ReloadGesture(scale,VcsHowitzer.Control,VcsHowitzer.To,VcsHowitzer.Pointer,VcsHowitzer.Dragging,pad);
            ReloadStrip("155 mm   HE",howitzerActions[k],VcsHowitzer.Offered?"Handoff":"Case",
                k,6,VcsHowitzer.Progress,pad,k>=6?"Clearing breech":null,true);
        }
    }
}
