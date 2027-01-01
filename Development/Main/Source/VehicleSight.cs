using System;
using UnityEngine;
using NuclearOption.Networking;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static float nextCandidate,leadUntil;
        static int homeHintDegrees;
        static string homeEdge,homeHint;
        static Unit candidate,leadSubject;
        static Weapon leadWeapon;
        static AimSolver leadSolver;
        static Vector3 cue;
        static Unit ConfirmedTrack()
        {
            var op=mine.Order;
            if(op!=null)return !op.Lost&&op.Track&&Report(mine,op.Track,out _)?op.Track:null;
            if(!mine.HoldBearing&&CurrentMount?.Missile==true&&mine.Input.Aim&&mine.Target&&Report(mine,mine.Target,out _))
                return mine.Target;
            return null;
        }
        static Unit PickReported(Vector2 focus,float radius,bool fireControl)
        {
            var camera=VcsView.Camera;
            if(!camera||!mine.Unit.NetworkHQ)return null;
            float best=radius*radius;
            Unit winner=null;
            float scale=VcsDismount.Scale;
            var contacts=VcsDatalink.MonitorContacts(mine.Unit,camera.transform.position);
            float height=Screen.height;
            foreach(var report in contacts)
            {
                var target=report.Unit;
                if(report.Friendly||report.LastKnown||!(target is GroundVehicle||target is Building||report.Air))continue;
                var screen=camera.WorldToScreenPoint(report.Point);
                if(screen.z<.1f)continue;
                var pix=new Vector2(screen.x,height-screen.y)/scale;
                var score=(pix-focus).sqrMagnitude;
                if(score>=best)continue;
                // The closest *eligible* contact wins. Validate against the
                // live faction report at the moment a mark is requested.
                if((fireControl||report.Missile||target is Building)&&!Report(mine,target,out _))continue;
                best=score;winner=target;
            }
            return winner;
        }
        static Unit OverlayTarget()
        {
            var u=ConfirmedTrack();
            if(u)return u;
            if(Time.unscaledTime>=nextCandidate)
            {
                nextCandidate=Time.unscaledTime+.095f;
                // The scoped AD "E" prompt must describe exactly what E
                // can pick, including sensor compatibility and video aspect.
                candidate=OpticActive&&(AirDesk||ArtilleryDesk)&&mine.Weapons?SightChoice(VcsView.Camera):
                    PickReported(new Vector2(Screen.width,Screen.height)*(.5f/VcsDismount.Scale),AirDesk?137:90,false);
            }
            return candidate;
        }
        static bool PlotVector(Vector3 point,float w,float h,out Vector2 pixel)
        {
            var p=VcsView.Camera.WorldToViewportPoint(point);
            pixel=new Vector2(w*p.x,h*(1-p.y));
            if(p.z<=0||pixel.x<=36||pixel.y<=52||pixel.x>=w-36||pixel.y>=h-46)return false;
            if(!OpticActive)return true;
            if(overlayPointer&&((pixel.x>w-ledge-320&&pixel.y>h-ledge-437)||
                (pixel.y<129&&Mathf.Abs(pixel.x-w*.5f)<333)))return false;
            // Keep the bracket off both instrument tapes and status plates.
            // Use the bearing on the ribbon and off-screen direction instead.
            if(Mathf.Abs(pixel.y-h*.5f)<TapeReach(h)+24&&(pixel.x<w*.025f+136||pixel.x>w*.975f-136))return false;
            if(pixel.y<118&&(pixel.x<325||Mathf.Abs(pixel.x-w*.5f)<242))return false;
            if(pixel.y>h*.55f)
            {
                var map=SightMap(w,h);
                if(pixel.x<map.xMax+16&&pixel.y>map.y-16)return false;
                if(pixel.y>map.yMax-151&&(pixel.x>w-map.x-StoreWidth-184||Mathf.Abs(pixel.x-w*.5f)<65))return false;
                if(pixel.y>map.yMax-55&&pixel.x<map.xMax+218)return false;
            }
            return true;
        }
        static void CueFor(Unit u,Vector3 position,float w,float h,Vector2 contact)
        {
            var m=CurrentMount;
            if(mine.Order!=null||m==null||!m.Muzzle||!(m.Weapon is Gun)||!mine.Weapons||mine.Input.AutoGun||
                ArtilleryDesk||TargetActive||ChaseLook||!Report(mine,u,out _)||!m.Weapon.info)return;
            var muzzle=m.Muzzle.position;
            var distance=(position-muzzle).magnitude;
            if(distance<18||distance>Envelope&&Envelope>0)return;
            if(u!=leadSubject||leadWeapon!=m.Weapon)
            {
                leadSubject=u;leadWeapon=m.Weapon;
                leadSolver=new AimSolver();leadSolver.SetTarget(mine.Unit,u,m.Muzzle,m.Weapon.info);
                leadUntil=0;cue=default;
            }
            if(Time.unscaledTime>=leadUntil)
            {
                leadUntil=Time.unscaledTime+.045f;
                cue=leadSolver.GetAimVector(out var observed);
                if(!(observed>0&&cue.sqrMagnitude>1&&cue.sqrMagnitude<1e11f))cue=default;
            }
            if(cue==default)return;
            // An elevated bore already accounts for this part of the lead cue.
            Vector3 direction=cue.normalized;
            if(HasZero)
            {
                direction=Quaternion.AngleAxis(-zeroAzimuth,Vector3.up)*direction;
                direction=Quaternion.AngleAxis(zeroElevation,VcsView.Camera.transform.right)*direction;
            }
            if(!PlotVector(muzzle+direction*distance,w,h,out var pin))return;
            var delta=pin-contact;
            if(delta.sqrMagnitude<64)return;
            if(delta.sqrMagnitude>42*42)
            {
                var dir=delta.normalized;
                BeamLine(contact+dir*22,pin-dir*10,1,fieldRule);
            }
            CircleGlyph(ref leadRing,pin,5,aqua,false);
            Tile(pin.x-1,pin.y-1,2,2,deckGreen);
        }
        static float GateTop(float h)=>overlayPointer?132:h*.044f+(VcsDatalink.ClosestThreat?92:61);
        static void TrackGate(float w,float h)
        {
            Unit selected=ConfirmedTrack(),u=TargetActive?ViewTarget:selected;
            bool explicitMark=u;
            if(!u&&mine.Order==null&&mine.Weapons&&!mine.Input.AutoGun)u=OverlayTarget();
            if(OpticActive)
                for(int i=1;i<targets.Count;i++)
                    if(Report(mine,targets[i],out var additional)&&PlotVector(additional,w,h,out var pin))
                    {
                        Corners(pin,16,16,6,fieldDark,2.7f);
                        Corners(pin,16,16,6,deckOrange,1.3f);
                    }
            if(!u)
            {
                if(mine.Order!=null&&!mine.Order.Lost&&mine.Order.Contact==0)
                {
                    if(PlotVector(mine.Order.Mark.ToLocalPosition(),w,h,out var p))
                    {
                        Corners(p,16,16,7,fieldDark,3.3f);
                        Corners(p,16,16,7,deckOrange);
                    }
                    if(OpticActive)
                    {
                        float y=GateTop(h);
                        Tile(w*.5f-121,y,242,30,darkGlass);
                        var offset=mine.Order.Mark.ToLocalPosition()-mine.Unit.transform.position;
                        CenterAt(w*.5f,y+15,236,"POINT   /   "+Distance(offset.magnitude),alert,16);
                    }
                }
                return;
            }
            Vector3 at;
            if(!(u is Missile?Report(mine,u,out at):Contact(u,out at)))return;
            float range=Vector3.Distance(at,mine.Unit.transform.position);
            bool firingLock=u==selected&&mine.Signal==VehicleSignal.Ready;
            if(PlotVector(at,w,h,out var pixel))
            {
                if(explicitMark)
                {
                    int r=TargetActive?28:OpticActive?27:18;
                    Corners(pixel,r,r,8,fieldDark,3.3f);
                    Corners(pixel,r,r,8,firingLock?deckGreen:deckOrange,1.55f);
                }
                CueFor(u,at,w,h,pixel);
            }
            else if(explicitMark&&OpticActive&&sightBrowsing)
            {
                var eye=VcsView.Camera.transform;
                var local=eye.InverseTransformDirection(at-eye.position);
                float az=Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg;
                float el=Mathf.Atan2(local.y,Mathf.Sqrt(local.x*local.x+local.z*local.z))*Mathf.Rad2Deg;
                string edge=Mathf.Abs(az)>=Mathf.Abs(el)?(az<0?"LEFT":"RIGHT"):(el<0?"DOWN":"UP");
                int degrees=Mathf.RoundToInt(Mathf.Max(Mathf.Abs(az),Mathf.Abs(el)));
                if(homeHintDegrees!=degrees||homeEdge!=edge)
                {
                    homeHintDegrees=degrees;homeEdge=edge;
                    homeHint=edge+"  "+degrees+"°     /     HOME   RE-CENTER";
                }
                float band=GateTop(h)+35;
                Tile(w*.5f-142,band,284,24,darkGlass);
                CenterAt(w*.5f,band+12,278,homeHint,alert,14);
            }
            if(!explicitMark)
            {
                if(!AirDesk&&!ArtilleryDesk||!OpticActive||!Report(mine,u,out _))return;
                float r=h*SightGate;
                if((pixel-new Vector2(w*.5f,h*.5f)).sqrMagnitude>r*r)return;
            }
            // A lock remains a lock through a reload. Availability belongs to
            // the store readout, while the gate keeps the selected name.
            string state=TargetActive?"OBS":!explicitMark?VcsPad.Last?"LB":"E":
                mine.Order==null?firingLock?"SEEK +":"SEEK":mine.Order.Lost?"LOST":
                firingLock&&CurrentMount?.Missile==true?"LOCK":"TRACK";
            string name=MarkedName(u);
            Color flag=OpticActive?explicitMark?firingLock?lit:alert:muted:explicitMark?firingLock?deckGreen:deckOrange:deckGrey;
            if(OpticActive&&targets.Count>1)name+="  +"+(targets.Count-1);
            float width=Mathf.Clamp(name.Length*10+176,276,455);
            float top=OpticActive?GateTop(h):overlayPointer?95:52;
            float left=(w-width)*.5f;
            Tile(left,top,width,30,OpticActive?darkGlass:fieldBack);
            Tile(left,top,64,30,flag);
            CenterAt(left+32,top+15,62,state,deckInk,15);
            TypeAt(left+74,top+15,width-164,Fit(name,26),OpticActive?OptInk:ice,16,TextAnchor.MiddleLeft,true);
            TypeAt(left+width-89,top+15,80,Distance(range),flag,15,TextAnchor.MiddleRight,true);
        }
        static void SightStroke(float x,float y,float a,float b,Color c)
        {
            Tile(x-1,y-1,a+2,b+2,fieldDark);
            Tile(x,y,a,b,c);
        }
        // RANGE follows the centre ray. ZERO stays on the last successful
        // operator pulse for this station, even if a later pulse fails.
        const float ReticleRadius=170;
        static void LiveReadout(float x,float y,float metres)
        {
            x-=ReticleRadius+67;
            CenterOpt(x,y-20,122,"RANGE",OptInk,16);
            CenterOpt(x,y+1,122,metres>0?$"{metres:0} M":"-- M",OptInk,22);
        }
        static void ZeroReadout(float x,float y)
        {
            bool failed=Time.time<zeroFailedUntil;
            int metres=SavedZeroMetres(mine);
            if(metres<=0&&!failed)return;
            x+=ReticleRadius+67;
            if(failed)CenterOpt(x,metres>0?y+24:y,122,"LRF FAIL",alert,16);
            if(metres<=0)return;
            CenterOpt(x,y-20,122,"ZERO",OptInk,16);
            CenterOpt(x,y+1,122,metres+" M",OptInk,22);
        }
        static void SightMarks(float w,float h)
        {
            float x=w*.5f,y=h*.5f;
            Vector2 mid=new(x,y);
            if(TargetActive||ChaseLook)return;
            float distance=OpticActive?SightRange():0;
            if(OpticActive)LiveReadout(x,y,distance);
            if(!mine.Weapons||mine.Input.AutoGun||CurrentMount==null)return;
            bool precision=OpticActive,air=AirDesk,missile=CurrentMount.Missile;
            float length=precision?ReticleRadius-10:18;
            Color tint=precision?OptInk:deckWhite;
            if(air)
            {
                float r=precision?54:22;
                if(precision)CircleGlyph(ref largeArc,mid,54,ice,true);
                else CircleGlyph(ref smallArc,mid,22,ice,true);
                for(int s=-1;s<2;s+=2)
                {
                    SightStroke(x+s*(r+13)-10,y-.7f,20,1.4f,tint);
                    SightStroke(x-.7f,y+s*(r+7)-6,1.4f,12,tint);
                    SightStroke(x+s*12-4,y-.6f,8,1.2f,tint);
                }
            }
            else if(missile)
            {
                float r=precision?68:31;
                Corners(mid,r,r*.75f,14,fieldDark,4);
                Corners(mid,r,r*.75f,14,tint,1.5f);
                SightStroke(x-13,y-.65f,9,1.3f,tint);SightStroke(x+4,y-.65f,9,1.3f,tint);
            }
            else
            {
                bool mbt=systems.Role=="MBT";
                for(int s=-1;s<=1;s+=2)
                {
                    SightStroke(s<0?x-10-length:x+10,y-.7f,length,1.4f,tint);
                    if(!precision)
                    {
                        if(!mbt||s>0)SightStroke(x-.7f,s<0?y-24:y+9,1.4f,15,tint);
                        continue;
                    }
                    // Long numbered divisions and fine half divisions remain
                    // clear of the aiming point and the tracking brackets.
                    float step=ReticleRadius/5.5f;
                    for(int i=1;i<=10;i++)
                    {
                        float tick=i%4==0?11:i%2==0?6:3;
                        float dx=s*step*i*.5f;
                        SightStroke(x+dx-.65f,y-tick,1.3f,tick*2,tint);
                        if(i%4==0)CenterOpt(x+dx,y-24,24,(i/2).ToString(),tint,16);
                    }
                }
                if(precision)
                {
                    SightStroke(x-.7f,y+10,1.4f,28,tint);
                    SightStroke(x-.7f,y-111,1.4f,mbt?64:101,tint);
                    for(int i=1;i<=(ArtilleryDesk?8:4);i++)
                    {
                        float half=i%2==0?17:7;
                        SightStroke(x-half,y+38+i*22,2*half,1.35f,tint);
                    }
                }
            }
            SightStroke(x-1.15f,y-1.15f,2.3f,2.3f,mine.Signal==VehicleSignal.Ready?deckGreen:tint);
            if(precision)ZeroReadout(x,y);
            var muzzle=CurrentMount.Muzzle;
            if(!muzzle)return;
            if(!precision)distance=SightRange();
            if(!missile)
            {
                var axis=HasZero?Quaternion.AngleAxis(zeroElevation,VcsView.Camera.transform.right)*muzzle.forward:muzzle.forward;
                var p=muzzle.position+axis*(distance>8?Mathf.Clamp(distance,20,10000):350f);
                if(PlotVector(p,w,h,out var bore))
                {
                    if((bore-mid).sqrMagnitude>100)
                    {
                        CircleGlyph(ref boreRing,bore,7,deckOrange,false);
                    }
                }
                else
                {
                    var d=VcsView.Camera.transform.InverseTransformDirection(muzzle.forward);
                    var dir=new Vector2(d.x,-d.y).normalized;
                    if(dir.sqrMagnitude>.8f)
                    {
                        var arrow=mid+dir*(precision&&!missile&&!air?ReticleRadius+13:94);
                        BeamLine(arrow,arrow-dir*10+new Vector2(-dir.y,dir.x)*5,2,deckOrange);
                        BeamLine(arrow,arrow-dir*10+new Vector2(dir.y,-dir.x)*5,2,deckOrange);
                    }
                }
            }
        }
    }
}
