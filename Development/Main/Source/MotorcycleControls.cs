using System.IO;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsMotorcycle
    {
        static float lookYaw,lookPitch,stalledSince=-1;
        internal static bool Obstructed=>stalledSince>=0&&Time.time-stalledSince>.95f;
        static uint looking;
        static bool hidden,started;
        internal static bool Near(Squad s)
        {
            if(!Manual(s)||s.BikeRiding||(uint)VcsLink.Index>=s.Members.Length)return false;
            return BikeRange(s.Members[VcsLink.Index],out _)<=MountRange;
        }
        internal static void Request(Key key)
        {
            var s=VcsLink.Local;
            if(!Ground(s)||VcsLink.Pending||VcsDeath.Blocked||(uint)VcsLink.Index>=s.Members.Length)return;
            using var stream=new MemoryStream(19);
            using var w=new BinaryWriter(stream);
            w.Write(MapOrderReceipt.NextId());w.Write(Action);w.Write(VcsLink.Assignment(s));
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write((byte)VcsLink.Index);w.Write((byte)key);
            VcsOrders.Send(stream.ToArray(),key switch
            {
                Key.Mount=>"Mount motorcycle",Key.Dismount=>"Dismount",Key.Stop=>"Engine off",_=>"Start motorcycle"
            });
        }
        internal static bool Commands(Squad s)
        {
            if(!Manual(s)||VcsTactical.Blocked||VcsPad.Wheel)return false;
            bool use=Input.GetKeyDown(KeyCode.E)||VcsPad.InteractDown;
            if(!s.BikeRiding)
            {
                if(!use||VcsKit.Optical||!Near(s)||VcsGrenades.Charging||Vcs.Current.Aim||Vcs.Aim>.1f||
                    (VcsOrders.Nearby||VcsKit.Nearby)&&!Input.GetKey(KeyCode.LeftAlt)&&
                    !(VcsPad.InteractDown&&VcsPad.ConfirmHeld))return false;
                Request(Key.Mount);
                return true;
            }
            if(Orders(s))return true;
            if(use)Request(Key.Dismount);
            else if(Input.GetKeyDown(KeyCode.R)||VcsPad.ReloadDown||Input.GetMouseButtonDown(0)&&KeyHot)
            {
                var r=Local;
                if(r!=null&&r.Phase!=Ignition.Starting)
                    Request(r.Phase==Ignition.Running?Key.Stop:Key.Start);
            }
            else if(Input.GetKeyDown(KeyCode.G)||VcsPad.FollowDown)VcsFollow.Toggle(s);
            else if(Input.GetKeyDown(KeyCode.H)||VcsPad.HoldDown)VcsOrders.Hold(s);
            else if(VcsPad.PointDown)VcsOrders.Point(s);
            return true;
        }
        // Free look is relative to the frame. It never feeds back into the
        // steering input or changes the direction of the rest of the squad.
        internal static VcsInput ReadInput(bool map)
        {
            var x=new VcsInput{Yaw=Vcs.Yaw,Pitch=Vcs.Pitch,Slot=VcsKit.Slot};
            var r=Local;
            if(r==null||r.Token==0)return x;
            // The map and order wheel can both consume steering controls.
            // Hold the brakes until the road is visible again.
            if(map||Ordering){stalledSince=-1;x.Sprint=true;return x;}
            if(looking!=r.Token)
            {
                looking=r.Token;lookYaw=0;started=r.Phase==Ignition.Running;lookPitch=started?8:27;
            }
            var mouse=new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"))*Vcs.LookScale+VcsPad.Look*2.3f;
            lookYaw=Mathf.Clamp(lookYaw+mouse.x,-112,112);
            lookPitch=Mathf.Clamp(lookPitch+(Vcs.LookInverted?1:-1)*mouse.y,-48,76);
            if(Input.GetMouseButton(1)||VcsPad.Aim||!started&&r.Phase==Ignition.Running&&mouse.sqrMagnitude<.002f)
            {
                float t=1-Mathf.Exp(-11*Time.deltaTime);
                lookYaw=Mathf.Lerp(lookYaw,0,t);lookPitch=Mathf.Lerp(lookPitch,8,t);
            }
            else if(r.Phase==Ignition.Running&&mouse.sqrMagnitude>=.002f)started=true;
            if(r.Phase==Ignition.Running&&Mathf.Abs(lookPitch-8)<.4f)started=true;
            if(r.Phase==Ignition.Locked)started=false;
            x.Yaw=Vcs.Yaw=Mathf.Repeat(r.Yaw+lookYaw,360);
            x.Pitch=Vcs.Pitch=lookPitch;
            float Held(KeyCode k)=>Input.GetKey(k)?1:0;
            x.X=Held(KeyCode.D)-Held(KeyCode.A);x.Y=Held(KeyCode.W)-Held(KeyCode.S);
            if(VcsPad.Move.sqrMagnitude>.001f){x.X=VcsPad.Move.x;x.Y=VcsPad.Move.y;}
            x.Sprint=Input.GetKey(KeyCode.Space)||VcsPad.Fire;
            // Do not announce a blocked path during the normal delay before
            // reverse, small stick drift or a deliberate brake application.
            if(x.Sprint||Mathf.Abs(x.Y)<.4f||Mathf.Abs(r.Speed)>.1f||r.Phase!=Ignition.Running)stalledSince=-1;
            else if(stalledSince<0)stalledSince=Time.time;
            return x;
        }
        internal static void HideWeapons()
        {
            if(hidden)return;
            hidden=true;
            VcsHands.Clear();VcsShotFX.Clear();VcsGrenades.ResetInput();VcsHandling.Reset();VcsLean.Clear();VcsOrders.Nearby=null;
        }
    }

    internal static partial class VcsHud
    {
        // Keep road speed and the actual motorcycle heading visible when
        // looking away from the instruments, including during free look.
        static void RoadInstruments(VcsMotorcycle.Ride r,bool on,bool starting)
        {
            if(VcsSettings.Compact)return;
            float edge=w-Edge,y=h-Edge-23;
            int kph=r.Kph;
            bool blocked=on&&VcsMotorcycle.Obstructed;
            bool braking=on&&(Vcs.Current.Sprint||kph*Vcs.Current.Y<-.5f);
            string state=starting?"":!on?"Ignition off":blocked?"Path blocked":
                braking?"Braking":kph<0?"Reverse":"";
            bool gear=on&&!VcsInterface.Quiet;
            bool second=gear||state.Length>0;
            if(!second)y+=12;
            ShadeUnder(edge-205,y-24,231,second?61:44,.72f);
            Caption(edge-184,y-1,58,Mathf.Abs(kph).ToString("00"),Bright,28,TextAnchor.MiddleRight);
            Caption(edge-120,y+2,43,"km/h",Soft,13);
            Box(edge-67,y-7,1,16,VcsInterface.P.Rule);
            Caption(edge-58,y,58,TacticalRules.Bearing(r.Yaw).ToString("000")+"°",Bright,16,TextAnchor.MiddleRight);
            if(state.Length>0)Caption(edge-171,y+21,111,state,blocked||!on?Amber:Bright,12);
            if(gear)Caption(edge-68,y+21,68,"Gear  "+r.Gear,Mint,12,TextAnchor.MiddleRight);
        }
        static void StarterHint(Vector2 key,bool brake,bool on)
        {
            // Keep the entire label above and to the right of the gauge.
            // Fine cross markers leave the actual key and its gold tip visible.
            float x=key.x,y=key.y,tx=x+54,ty=y-84;
            var accent=brake?Amber:Mint;
            Segment(x+8,y-8,tx-9,ty,3,Ink);
            Segment(x+8,y-8,tx-9,ty,1,accent);
            Box(tx-10,ty-1,10,2,accent);
            Box(x-11,y-1,6,2,accent);Box(x+5,y-1,6,2,accent);
            Box(x-1,y-11,2,6,accent);Box(x-1,y+5,2,6,accent);
            VcsInterface.Surface(new Rect(tx,ty-14,140,28),.97f);
            string input=brake?(VcsPad.Last?"RT":"Space"):VcsPad.Last?"X":"LMB";
            Text(tx+1,ty,46,input,accent,12,TextAnchor.MiddleCenter,true);
            Box(tx+47,ty-7,1,14,VcsInterface.P.Rule);
            Text(tx+56,ty,81,brake?"Brake first":on?"Cut ignition":"Turn key",Bright,13,TextAnchor.MiddleLeft,true);
        }
        static void MotorcycleHud(Squad s)
        {
            if(Vcs.Roster)return;
            var saved=GUI.matrix;
            try{GUI.matrix=Matrix4x4.identity;VcsDatalink.Draw(s);}
            finally{GUI.matrix=saved;}
            var order=Order(s,out var dest);
            StatusLine(s,order,dest,true);
            var r=VcsMotorcycle.Local;
            if(r==null)return;
            if(Vcs.Hurt>0)
            {
                var c=Danger;c.a=Vcs.Hurt*.8f;
                Box(0,0,w,5,c);Box(0,h-5,w,5,c);Box(0,0,5,h,c);Box(w-5,0,5,h,c);
            }
            if(VcsMotorcycle.Ordering){RiderOrders(s);return;}
            bool on=r.Phase==VcsMotorcycle.Ignition.Running;
            bool starting=r.Phase==VcsMotorcycle.Ignition.Starting;
            RoadInstruments(r,on,starting);
            float x=w*.5f;
            if(!starting&&VcsMotorcycle.ProjectKey(out var key))
                StarterHint(key,on&&Mathf.Abs(r.Speed)>1.1f,on);
            float span=Mathf.Min(440,w-600);
            if(span>225&&(!on||starting||Mathf.Abs(r.Speed)<1.1f||VcsInterface.Section))
            {
                string hint=starting?"Starting engine":VcsPad.Last?
                    (on?"RT   Brake    X   Key    Hold X   Park    LB   Orders":"X   Turn key      Hold X   Dismount"):
                    (!on?"R   Turn key        E   Dismount":Mathf.Abs(r.Speed)<1.1f?
                    "W S   Drive    R   Off    E   Dismount    MMB   Orders":
                    "A D   Steer     SPACE   Brake     MMB   Orders     RMB   Center");
                Prompt(hint,x,h-(VcsInterface.LiveControls?85:41),span);
                if(starting)
                {
                    Box(x-42,h-(VcsInterface.LiveControls?76:32),84,2,Line);
                    Box(x-42,h-(VcsInterface.LiveControls?76:32),84*r.Turn,2,Mint);
                }
            }
        }
        static void MotorcycleHint(Squad s)
        {
            if(!Motorbikes.Is(s.Spec)||s.Mode!=SquadMode.Ground||s.GroundPickupCarrier||s.F7PickupAircraft||Vcs.Aim>.1f||VcsTactical.Open||VcsPad.Wheel)return;
            float range=VcsMotorcycle.BikeRange(s.Members[VcsLink.Index],out var spot);
            if(range==float.MaxValue)return;
            bool near=range<=VcsMotorcycle.MountRange;
            bool shared=VcsOrders.Nearby||VcsKit.Nearby;
            string hotkey=VcsPad.Last?(shared?"A + HOLD X":"HOLD X"):shared?"ALT + E":"E";
            var feet=VcsLink.Feet;
            string hint=near?hotkey+"   Mount motorcycle":"Bike     "+Mathf.RoundToInt(range)+" m   "+
                TacticalRules.Bearing(Mathf.Atan2(spot.x-feet.x,spot.z-feet.z)*Mathf.Rad2Deg).ToString("000")+"°";
            if(w>820&&(near||VcsInterface.Section))Prompt(hint,w*.5f,h-(VcsInterface.LiveControls?118:24));
        }
    }
}
