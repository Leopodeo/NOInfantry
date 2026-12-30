using UnityEngine;
using UnityEngine.InputSystem;

namespace NOInfantry.Squads
{
    internal static partial class VcsMotorcycle
    {
        // The normal dismounted wheel includes aid and fire support. The
        // four ride-safe commands here use the same squad order handlers.
        static uint orderToken;
        static bool stickOrder;
        static Vector2 direction;
        static int sector=-1;
        internal static int Selection=>sector;
        internal static Vector2 Pointer=>direction;
        internal static bool StickOrder=>stickOrder;
        internal static bool Ordering=>orderToken!=0&&Active&&orderToken==VcsLink.Assignment(VcsLink.Local);
        static void CloseOrders(){orderToken=0;direction=Vector2.zero;sector=-1;}
        static bool Orders(Squad s)
        {
            if(!Ordering)
            {
                CloseOrders();
                if(VcsLink.Pending||!Input.GetMouseButtonDown(2)&&!VcsPad.TrackDown)return false;
                orderToken=VcsLink.Assignment(s);
                stickOrder=VcsPad.TrackDown;
            }
            if(Input.GetMouseButtonDown(1)||Input.GetKeyDown(KeyCode.Escape)||VcsPad.Back||
               VcsLink.Pending||stickOrder&&Gamepad.current==null)
            {CloseOrders();return true;}
            bool held=stickOrder?Gamepad.current.leftShoulder.isPressed:Input.GetMouseButton(2);
            if(held)
            {
                direction=stickOrder?new Vector2(VcsPad.Stick.x,-VcsPad.Stick.y):
                    Vector2.ClampMagnitude(direction+new Vector2(Input.GetAxisRaw("Mouse X"),-Input.GetAxisRaw("Mouse Y"))*.16f,1);
                int next=direction.sqrMagnitude<.10f?-1:
                    (Mathf.RoundToInt(Mathf.Atan2(direction.x,-direction.y)*2/Mathf.PI)+4)%4;
                if(next!=sector&&next!=-1)VcsAudio.Cue(2);
                sector=next;
                return true;
            }
            int pick=sector;
            CloseOrders();
            switch(pick)
            {
                case 0:VcsOrders.Point(s);break;
                case 1:VcsFollow.Toggle(s);break;
                case 2:VcsOrders.Hold(s);break;
                case 3:
                    VcsOrders.Send(MapOrderReceipt.Ground(MapOrderReceipt.NextId(),(byte)(s.HoldFire?16:15),
                        new[]{s.Vehicle.persistentID.Id}),s.HoldFire?"Weapons free":"Hold fire");
                    break;
            }
            return true;
        }
    }

    internal static partial class VcsHud
    {
        static void RiderOrders(Squad s)
        {
            float r=Mathf.Min(188,Mathf.Min(w,h)*.365f);
            int selection=VcsMotorcycle.Selection;
            for(int i=0;i<4;i++)
            {
                bool on=selection==i;
                var color=WheelSector(4,i,r,on,true,out var center);
                Glyph(i==0?1:i==1?10:i==2?2:8,center.x,center.y-10,color);
                string title=i switch
                {
                    0=>"Move",
                    1=>VcsFollow.Active(s)?"End follow":"Follow me",
                    2=>"Hold",
                    _=>s.HoldFire?"Weapons free":"Hold fire"
                };
                Text(center.x-48,center.y+13,96,title,color,13,TextAnchor.MiddleCenter,on);
            }
            WheelHub(r,"Riders",selection<0?"Center to cancel":"Release to send",selection<0?Bright:Mint,
                VcsMotorcycle.Pointer,OrderKeys(VcsMotorcycle.StickOrder));
        }
    }
}
