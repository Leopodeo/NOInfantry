using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static readonly string[] wheelTitle={"Suppress","Assault","Defend","Spread","Cover","Medevac","Air support","Laser","Hold fire","Transport"};
        static readonly string[] wheelDetail={"Concentrate fire","Push to mark","Hold a position","Increase spacing",
            "Hold in cover","Request extraction","Call AI aircraft","Share a track","Silence squad","Request transport"};
        // Orders, equipment and rider commands each keep their own sector
        // count and input thresholds. Only the plate and lettering are shared.
        static readonly Texture2D[] wheelMasks=new Texture2D[TacticalRules.WheelSize+1];
        internal static void ClearTactical()
        {
            for(int i=0;i<wheelMasks.Length;i++)
            {
                if(wheelMasks[i])Object.Destroy(wheelMasks[i]);
                wheelMasks[i]=null;
            }
        }
        static Texture2D RadialPlate(int sectors)
        {
            if(wheelMasks[sectors])return wheelMasks[sectors];
            const int size=256;
            var t=new Texture2D(size,size,TextureFormat.RGBA32,false)
                {name=sectors==0?"VCS / command hub":"VCS / command sector",wrapMode=TextureWrapMode.Clamp,
                 filterMode=FilterMode.Bilinear,hideFlags=HideFlags.HideAndDontSave};
            var pixels=new Color32[size*size];
            float half=Mathf.PI/Mathf.Max(1,sectors),sin=Mathf.Sin(half),cos=Mathf.Cos(half);
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float dx=x-127.5f,dy=y-127.5f,r=Mathf.Sqrt(dx*dx+dy*dy);
                float edge=126-r;
                if(sectors!=0)edge=Mathf.Min(Mathf.Min(edge,r-55f),dy*sin-Mathf.Abs(dx)*cos-.52f);
                pixels[y*size+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(edge+.5f)));
            }
            t.SetPixels32(pixels);t.Apply(false,true);return wheelMasks[sectors]=t;
        }
        static Color WheelSector(int count,int i,float radius,bool selected,bool available,out Vector2 center)
        {
            var pivot=new Vector2(w*.5f,h*.5f);
            float degrees=i*(360f/count),angle=degrees*Mathf.Deg2Rad;
            center=pivot+new Vector2(Mathf.Sin(angle),-Mathf.Cos(angle))*(radius*.706f);
            var prior=GUI.matrix;
            var accent=available?Mint:Amber;
            Rotate(degrees,pivot);
            GUI.color=selected?(available?FocusRow:Color.Lerp(Ink,Amber,.18f)):Ink;
            GUI.DrawTexture(new Rect(pivot.x-radius,pivot.y-radius,2*radius,2*radius),RadialPlate(count));
            if(selected)Box(pivot.x-13,pivot.y-radius*.968f,26,2,accent);
            GUI.matrix=prior;
            return selected?accent:available?Bright:Color.Lerp(Soft,Ink,.32f);
        }
        static void WheelHub(float r,string title,string detail,Color accent,Vector2 pointer,string keys)
        {
            float x=w*.5f,y=h*.5f;
            GUI.color=Ink;
            GUI.DrawTexture(new Rect(x-r*.423f,y-r*.423f,r*.846f,r*.846f),RadialPlate(0));
            Center(x,y-11,title,accent,r<185||title.Length>13?14:16);
            Text(x-r*.365f,y+11,r*.73f,detail,Soft,12,TextAnchor.MiddleCenter);
            // Put the directional marker at the inner edge. The drawn
            // pointer cannot cover the order or the reason it is unavailable.
            if(pointer.sqrMagnitude>.0001f)
            {
                var tip=pointer.normalized*(r*.423f);
                Box(x+tip.x-4,y+tip.y-4,8,8,Ink);
                Box(x+tip.x-2.5f,y+tip.y-2.5f,5,5,accent);
            }
            if(!string.IsNullOrEmpty(keys))
            {
                float span=TypeWidth(keys,13,false)+8;
                ShadeUnder(x-span*.5f-36,y+r+2,span+72,31,.77f);
                Text(x-span*.5f,y+r+17,span,keys,Bright,13,TextAnchor.MiddleCenter);
            }
        }
        static string OrderKeys(bool pad)=>pad?"Release LB   Issue order       B   Cancel":"Release MMB   Issue order       RMB   Cancel";
        static void Segment(float x0,float y0,float x1,float y1,float thickness,Color c)
        {
            var a=new Vector2(x0,y0);var diff=new Vector2(x1-x0,y1-y0);
            var prior=GUI.matrix;
            VcsHud.Rotate(Mathf.Atan2(diff.y,diff.x)*Mathf.Rad2Deg,a);
            Box(x0,y0-thickness*.5f,diff.magnitude,thickness,c);
            GUI.matrix=prior;
        }
        static void Glyph(int index,float x,float y,Color tint)
        {
            void L(float x1,float y1,float x2,float y2)=>Segment(x+x1,y+y1,x+x2,y+y2,2,tint);
            switch(index)
            {
                case 0:
                    for(int i=-1;i<=1;i++)L(i*6-4,6,i*6+4,-6);
                    break;
                case 1:
                    for(int i=-1;i<=1;i+=2){L(0,-8,i*9,-1);L(0,-1,i*9,6);}break;
                case 2:
                    L(-8,-7,8,-7);L(-8,-7,-7,3);L(8,-7,7,3);L(-7,3,0,9);L(7,3,0,9);break;
                case 3:
                    L(-10,0,10,0);for(int i=-1;i<=1;i+=2){L(i*10,0,i*5,-5);L(i*10,0,i*5,5);}break;
                case 4:
                    L(-10,6,10,6);L(-10,6,-10,-2);L(-10,-2,-2,-2);L(-2,-2,-2,6);L(2,1,6,-6);L(6,-6,9,-2);break;
                case 5:Box(x-3,y-10,6,20,tint);Box(x-10,y-3,20,6,tint);break;
                case 6:
                    L(0,-10,0,9);L(-10,3,0,-4);L(10,3,0,-4);L(-4,9,0,7);L(4,9,0,7);break;
                case 7:
                    L(-10,0,-4,0);L(4,0,10,0);L(0,-10,0,-4);L(0,4,0,10);Box(x-1.5f,y-1.5f,3,3,tint);break;
                case 8:
                    L(-8,-4,4,-4);L(4,-4,9,0);L(9,0,4,4);L(4,4,-8,4);L(-8,4,-8,-4);
                    L(-8,9,8,-9);break;
                case 9:
                    L(-10,4,10,4);L(-10,4,-10,-6);L(-10,-6,2,-6);L(2,-6,2,4);
                    L(2,-3,6,-3);L(6,-3,10,1);L(10,1,10,4);
                    Box(x-8,y+5,4,3,tint);Box(x+4,y+5,4,3,tint);break;
                case 10:
                    L(-9,-7,-2,0);L(-2,0,-9,7);L(1,-7,8,0);L(8,0,1,7);break;
            }
        }
        static void CommandWheel(Squad s)
        {
            float r=Mathf.Min(226,Mathf.Min(w,h)*.38f);
            int selection=VcsTactical.Selected;
            bool optical=VcsKit.Optical,laser=VcsRecon.Lasing(s),evac=VcsMedicalEvac.CanCancel(s);
            string detail="Center to cancel",title="Orders";
            var accent=Bright;
            for(int i=0;i<TacticalRules.WheelSize;i++)
            {
                bool on=i==selection;
                bool can=i switch
                {
                    0=>VcsTactical.HasMark&&!s.HoldFire,
                    1=>VcsTactical.HasMark&&(!VcsTactical.AimingTarget||VcsTactical.SurfaceTarget),
                    5=>evac||VcsMedical.NeedsEvac(s),6=>optical&&(VcsTactical.StrikeCount>0||VcsTactical.HasMark&&(!VcsTactical.AimingTarget||VcsTactical.SurfaceTarget)),
                    7=>laser||optical&&VcsTactical.AimingTarget,_=>true
                };
                var color=WheelSector(TacticalRules.WheelSize,i,r,on,can,out var pos);
                string label=i==9?VcsTransport.CommandLabel(s) switch
                    {"MY RIDE"=>"My ride","TRACK RIDE"=>"Track ride",_=>wheelTitle[i]}:
                    i==8&&s.HoldFire?"Weapons free":i==7&&laser?"Laser off":i==5&&evac?"Recall":
                    i==3&&VcsSquadTactics.Find(s)?.Disperse==true?"Auto":wheelTitle[i];
                Glyph(i,pos.x,pos.y-10,color);
                Text(pos.x-54,pos.y+13,108,label,color,r<183?11:label.Length>=12?12:13,TextAnchor.MiddleCenter,on);
                if(!on)continue;
                title=label;accent=color;
                detail=i==8&&s.HoldFire?"Resume fire":i==9&&label!=wheelTitle[9]?"Manage pickup":
                    i==7&&laser?"Stop marking":i==5&&evac?"End pickup":i==3&&label=="Auto"?"Adapt to terrain":
                    i==0&&can?(VcsTactical.AimingTarget?"Contact   /   16 s":"Watch area   /   16 s"):
                    i==6&&can?(VcsTactical.StrikeCount>0?"Selected only":VcsTactical.SurfaceTarget?"Call on target":"Search area"):can?wheelDetail[i]:i>=6&&!optical?"Equip optics":i==5?"No casualty":i==0&&s.HoldFire?"Holding fire":
                    (i==1||i==6)&&VcsTactical.AimingTarget?"Surface only":i==1||i==0?"Aim at ground":"Aim at target";
            }
            WheelHub(r,title,detail,accent,VcsTactical.Cursor,OrderKeys(VcsPad.Last));
        }
        static void WoundedMarker(Member m,VcsMedical.Wound wound,Camera camera)
        {
            var delta=m.Part.transform.position-VcsLink.Feet;
            var point=camera.WorldToViewportPoint(m.Part.transform.position+Vector3.up*.92f);
            float x=point.x*w,y=(1-point.y)*h;
            // Clamp a visible patient's projected height, even at our feet.
            // Reproject only rear contacts, whose projection is reversed.
            if(point.z<=0)
            {
                var screen=new Vector2(Vector3.Dot(camera.transform.right,delta),-Vector3.Dot(camera.transform.forward,delta)).normalized;
                x=w*.5f+screen.x*w*.35f;y=h*.5f+screen.y*h*.27f;
            }
            x=Mathf.Clamp(x,58,w-58);y=Mathf.Clamp(y,110,h-165);
            var color=wound.Seconds<20?Danger:Amber;
            Box(x-10,y-10,20,20,Ink);Box(x-2,y-7,4,14,color);Box(x-7,y-2,14,4,color);
            if(delta.sqrMagnitude>4f)
            {
                ShadeUnder(x-57,y+10,114,24,.76f);
                Caption(x-46,y+22,92,$"{Mathf.CeilToInt(delta.magnitude)} m   {wound.Seconds} s",color,12,TextAnchor.MiddleCenter);
            }
        }
        static void Designator(Squad s,Unit target,Camera camera,bool laser,int strike=0)
        {
            if(!target||target.disabled||!s.Vehicle.NetworkHQ||
               !s.Vehicle.NetworkHQ.TryGetKnownPosition(target,out var point)||VcsGrenades.Blocked(camera.transform.position,point.ToLocalPosition()))return;
            var p=camera.WorldToViewportPoint(point.ToLocalPosition());
            if(p.z<=0||p.x<.05f||p.x>.95f||p.y<.10f||p.y>.90f)return;
            var c=laser?Mint:Amber;
            float x=p.x*w,y=(1-p.y)*h;
            for(int a=-1;a<=1;a+=2)for(int b=-1;b<=1;b+=2)
            {
                Box(x+a*20-(a>0?7:0),y+b*20,7,1.8f,c);
                Box(x+a*20,y+b*20-(b>0?7:0),1.8f,7,c);
            }
            Box(x-25,y-41,50,16,Ink);Center(x,y-33,strike>0?"CAS "+strike:laser?"LASER":"FOCUS",c,11);
        }
        static void SquadLine(ref float y,string line,Color c)
        {
            if(string.IsNullOrEmpty(line))return;
            int size=line.Length>36?12:13;
            float width=Mathf.Min(328,TypeWidth(line,size));
            float inset=Mathf.Max(10,width*.14f);
            ShadeUnder(Edge-inset,y-12,width+inset*2,24,.70f);
            Caption(Edge,y,width,line,c,size);
            y-=23;
        }
        internal static void Tactical(Squad s)
        {
            if(!s||VcsLink.Index<0||VcsRosterBlocked())return;
            var t=VcsSquadTactics.Find(s);float y=RadioTop;
            var me=s.Members[VcsLink.Index];
            bool aiding=VcsMedical.Assisting(me);
            if(t!=null)
            {
                // The live transport readout already owns a marked approach.
                if(t.Evac>0&&(t.Evac!=(byte)VcsMedicalEvac.Stage.Inbound||!VcsMedicalEvac.Mark(s,out _)))
                {
                    var stage=(VcsMedicalEvac.Stage)t.Evac;
                    string msg=stage switch
                    {
                        VcsMedicalEvac.Stage.Inbound=>VcsMedicalEvac.Approach(s),
                        VcsMedicalEvac.Stage.Boarding=>"BOARDING",
                        VcsMedicalEvac.Stage.Returning=>"TO AIRBASE",
                        VcsMedicalEvac.Stage.Complete=>"TREATED",
                        _=>"ABORTED"
                    };
                    if(stage==VcsMedicalEvac.Stage.Inbound&&new PersistentID{Id=t.AircraftId}.TryGetUnit(out var unit)&&unit)
                        msg+="   "+Mathf.RoundToInt(Vector3.Distance(unit.transform.position,s.transform.position))+" m";
                    SquadLine(ref y,"MEDEVAC   /   "+msg,stage==VcsMedicalEvac.Stage.Aborted?Amber:Mint);
                }
                if(t.HideVoice>Time.time&&!string.IsNullOrEmpty(t.Radio)&&
                   (s.Mode==SquadMode.Ground||t.Radio.StartsWith("MEDEVAC"))&&
                   !(aiding&&t.Radio.StartsWith("Wounded soldier")))SquadLine(ref y,t.Radio,Bright);
                if(s.Mode==SquadMode.Ground)
                {
                    if(t.Suppressing||VcsInterface.Section&&!VcsKit.Zoomed&&t.Formation!=VcsSquadTactics.Form.Auto)
                        SquadLine(ref y,t.Suppressing?(t.Target?"SUPPRESSING":"WATCHING AREA")+"   /   "+Mathf.CeilToInt(t.EndFocus-Time.time)+" s":
                            "FORMATION   /   "+t.Formation.ToString().ToUpperInvariant(),Mint);
                }
            }
            if(!VcsTransit.OnFoot(s,VcsLink.Index))return;
            if(VcsTactical.Open){CommandWheel(s);return;}
            if(s.Mode!=SquadMode.Ground)return;
            var camera=VcsView.Camera;if(!camera)return;
            var marked=VcsRecon.Marked(s);
            if(!aiding&&t!=null&&t.Active&&t.Target!=marked)Designator(s,t.Target,camera,false);
            if(!aiding&&marked)Designator(s,marked,camera,true);
            bool dragging=VcsMedical.Dragging(me);
            if(!aiding&&VcsKit.Optical&&VcsTactical.StrikeCount>0)
            {
                for(int i=0;i<VcsTactical.StrikeCount;i++)Designator(s,VcsTactical.StrikeTrack(i),camera,false,i+1);
                SquadLine(ref y,VcsTactical.StrikeCount+" SELECTED ONLY    X   CLEAR",Amber);
            }
            if(!aiding&&VcsKit.Optical&&!VcsSettings.Compact)
            {
                string beam=marked?"LASER OFF":"LASER";
                SquadLine(ref y,VcsPad.Last?"D-RIGHT   "+beam+"     Y   AIR SUPPORT":
                    "L   "+beam+"   E   SELECT   N   AIR SUPPORT",Soft);
            }
            if(VcsMedical.Count(s)==0)return;
            bool close=VcsMedical.Nearby(s,VcsLink.Index,out var nearest);
            foreach(var m in s.Members)
            {
                var wound=VcsMedical.Patient(m);
                if(wound!=null&&m!=me&&wound.Dragger!=me&&!(aiding&&wound==nearest))WoundedMarker(m,wound,camera);
            }
            if(!close)return;
            string action=dragging?(VcsPad.Last?"D-RIGHT   RELEASE":"K   RELEASE"):
                aiding?"REVIVING":VcsPad.Last?VcsKit.Optical||VcsPad.Aim?
                "HOLD RS   REVIVE":"HOLD RS   REVIVE     D-RIGHT   DRAG":"HOLD J   REVIVE     K   DRAG";
            float center=w*.5f,row=h*.69f;
            ShadeUnder(center-166,row-25,332,58,.76f);
            Center(center,row-8,action,Mint,13);
            Text(center-125,row+11,250,$"Soldier {nearest.Patient.RuntimeIndex+1:00}     /     {nearest.Seconds} s",Amber,13,TextAnchor.MiddleCenter,true);
            if(nearest.Progress>0)
            {
                Box(center-114,row+22,228,3,Line);
                Box(center-114,row+22,228*Mathf.Clamp01(nearest.Progress),3,Mint);
            }
        }
        static bool VcsRosterBlocked()=>Vcs.Roster||DynamicMap.mapMaximized||VcsPad.Wheel;
    }
}
