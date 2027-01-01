using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // A designation moves the sight mechanism only. Firing still requires
        // a separate control edge and a current host-verified shot.
        static readonly List<Unit> targets=new(12);
        static bool changingTrack;
        static bool sightBrowsing;
        static VehicleIntent gaze;
        static int SelectionCount=>targets.Count;
        static bool HasPrimary(Unit u)=>u&&mine.Order!=null&&!mine.Order.Lost&&mine.Order.Track==u;
        static bool SelectedTrack(Unit u)=>targets.Count!=0&&u&&targets.Contains(u);
        static bool HandFire=>mine!=null&&mine.Weapons&&!mine.Input.AutoGun&&CurrentMount?.Weapon;
        static float cabinFov=68,desiredFov=68;
        static void ResetStationControls()
        {
            targets.Clear();missingUntil.Clear();ForgetReceipts();ResetVolley();spaceLatched=true;padTrigger=false;
            sightBrowsing=changingTrack=false;
            cabinFov=desiredFov=68;
            previewTarget=namedUnit=null;namedLabel=namedShort=null;
            nextTrackCheck=0;
        }
        static void ClearSelection()
        {
            targets.Clear();missingUntil.Clear();ForgetReceipts();
            ResetVolley();spaceLatched=true;nextPaint=0;
        }
        static bool ChoosePrimary(Unit u,Vector2 offset,bool automatic=false)
        {
            if(++orderSerial==0)++orderSerial;
            // Keep selection membership intact while replacing just the
            // active host card. No peer can submit an unchecked target set.
            bool wasSafe=safe,space=spaceLatched;
            var holding=heldFireCard;
            changingTrack=true;
            try
            {
                if(!AcceptOrder(mine,mine.Input.Weapon,orderSerial,u?u.persistentID.Id:0,offset))return false;
            }
            finally{changingTrack=false;}
            PreserveView(mine);
            HandOver(mine);
            mine.HoldBearing=false;
            triggerKey=false;
            safe=!automatic||wasSafe;spaceLatched=!automatic||space;
            if(automatic&&holding!=0&&HeldStore)heldFireCard=mine.Order.Serial;
            nextPaint=0;mine.Next=0;
            EnsureStationary(mine);
            return true;
        }
        static void SelectMark(Unit u,Vector2 offset)
        {
            if(!ChoosePrimary(u,offset))
            {
                Vcs.Notify(u?"Contact unavailable.":"Choose a reachable ground point inside the weapon ring.");
                CabCue(denied:true);return;
            }
            ClearSelection();
            if(u)targets.Add(u);
            CabCue();
        }
        static readonly List<Unit> handover=new(12);
        static Vector2? handoverPoint;
        static void RememberCompatible(int store)
        {
            handover.Clear();handoverPoint=null;
            if(mine.Order==null||mine.Order.Lost||store<0||store>=mine.Mounts.Length)return;
            var incoming=mine.Mounts[store];
            if(!Suitable(mine,incoming))return;
            if(mine.Order.Contact==0&&PointStore(mine,incoming))
            {
                var delta=mine.Order.Mark.ToLocalPosition()-mine.Unit.transform.position;
                if(delta.sqrMagnitude<=MountRange(incoming)*MountRange(incoming))
                    handoverPoint=new Vector2(delta.x,delta.z);
                return;
            }
            foreach(var u in targets)if(u&&Report(mine,u,out _,incoming))handover.Add(u);
        }
        static void RestoreMarks()
        {
            if(handoverPoint.HasValue)
            {
                var position=handoverPoint.Value;
                handoverPoint=null;SelectMark(null,position);return;
            }
            if(handover.Count==0){CabCue();return;}
            SelectMark(handover[0],default);
            if(HasPrimary(handover[0]))
                for(int i=1;i<handover.Count;i++)targets.Add(handover[i]);
            handover.Clear();
        }
        static void CyclePrimary()
        {
            if(targets.Count<2)return;
            for(int i=1;i<targets.Count;i++)
            {
                var u=targets[i];
                if(!u||!ChoosePrimary(u,default))continue;
                for(int j=0;j<i;j++)
                {
                    var item=targets[0];targets.RemoveAt(0);targets.Add(item);
                }
                CabCue();return;
            }
            CabCue(denied:true);
        }
        static void ToggleTrack(Unit u)
        {
            if(!u||!Report(mine,u,out _)||volleyActive||mine.Order?.Salvo?.Running==true)
            {CabCue(denied:true);return;}
            if(targets.Count==0||mine.Order==null||mine.Order.Lost)
            {SelectMark(u,default);return;}
            int index=targets.IndexOf(u);
            if(index<0)
            {
                if(targets.Count>=64){Vcs.Notify("Selection full");CabCue(denied:true);return;}
                targets.Add(u);nextPaint=0;CabCue();return;
            }
            if(index==0&&targets.Count>1)
            {
                CyclePrimary();
                if(HasPrimary(u))return;
            }
            targets.Remove(u);missingUntil.Remove(u);rippleMarks.Remove(u);
            if(targets.Count==0){DropLock(mine,false);return;}
            nextPaint=0;CabCue();
        }

        static readonly Dictionary<Unit,float> missingUntil=new(12);
        static float nextTrackCheck;
        static bool MissingTrack(Station l,Unit u)
        {
            if(!MayReacquire(l,u))return true;
            if(Report(l,u,out _)){missingUntil.Remove(u);return false;}
            if(missingUntil.TryGetValue(u,out var expiry))return Time.time>=expiry;
            missingUntil[u]=Time.time+ReportGrace;return false;
        }
        static void MaintainTracks(Station l)
        {
            if(!l.Weapons||l.Input.AutoGun)
            {
                if(targets.Count!=0||volleyActive)ClearSelection();
                return;
            }
            if(l.Order==null||volleyActive)return;
            if(targets.Count==0)
            {
                if(l.Order.Lost||l.Order.Contact!=0&&(!l.Order.Track||l.Order.Track.disabled))
                    DropLock(l,true);
                return;
            }
            if(Time.time>=nextTrackCheck)
            {
                nextTrackCheck=Time.time+.16f;
                for(int i=targets.Count-1;i>=1;i--)
                {
                    var u=targets[i];
                    if(!MissingTrack(l,u))continue;
                    if(!ReferenceEquals(u,null))missingUntil.Remove(u);
                    targets.RemoveAt(i);
                }
            }
            var op=l.Order;
            if(!op.Lost&&op.Track&&!op.Track.disabled&&op.Track.NetworkHQ&&op.Track.NetworkHQ!=l.Unit.NetworkHQ)return;
            // An explicit artillery program never transfers rounds to a new mark.
            if(op.Salvo?.Running==true){EndSalvo(l,"LOST");DropLock(l,true);return;}
            targets.RemoveAt(0);
            while(targets.Count>0)
            {
                if(targets[0]&&ChoosePrimary(targets[0],default,true))return;
                targets.RemoveAt(0);
            }
            DropLock(l,true);
        }
        static void DropLock(Station l,bool lost)
        {
            if(volleyActive)HaltVolley("CANCELLED");
            PreserveView(l);
            CancelOrder(l);
            l.Rejected=0;candidate=null;nextCandidate=0;
            l.FreezeBore();
            l.Signal=VehicleSignal.Waiting;
            ResetTrigger();spaceLatched=true;
            // No remnants of a dead card may continue holding the barrel.
            if(lost)Vcs.Notify("Track lost   /   Manual control");
            else CabCue();
        }
        static Quaternion SensorRotation(Station l)=>sightBrowsing&&l==mine?
            Quaternion.Euler(gaze.Pitch,gaze.Azimuth,0):l.ViewRotation;
        static void PanSight(Station l,float horizontal,float vertical)
        {
            if(horizontal*horizontal+vertical*vertical<.000004f)return;
            if(l.Order!=null||l.Input.AutoGun)
            {
                PreserveView(l);
                gaze.Azimuth=Mathf.DeltaAngle(0,gaze.Azimuth+horizontal);
                gaze.Pitch=Mathf.Clamp(gaze.Pitch+vertical,-85f,75f);
                return;
            }
            // After a lock is cleared, leave both axes exactly where they
            // are until the player actually asks for a new aiming point.
            AimAtSight(l);
            l.Input.Azimuth=Mathf.DeltaAngle(0,l.Input.Azimuth+horizontal);
            l.Input.Pitch=Mathf.Clamp(l.Input.Pitch+vertical,-85f,75f);
        }
        const float SightGate=.067f;
        static Unit SightChoice(Camera eye)
        {
            if(!eye||mine==null||!mine.Weapons||!FireDesk(mine))return null;
            Unit choice=null;
            float best=SightGate*SightGate;
            // Compare against the actual channel, including FOV and video aspect.
            // No search through unreported units and no map range clipping.
            // The overlay deliberately culls clutter. Artillery may still designate
            // any live HQ report, including mapped fixed installations behind hills.
            if(mine.Desk==OperatorDesk.Artillery)
            {
                foreach(var unit in NativeContacts.For(mine.Unit.NetworkHQ))
                {
                    if(!Report(mine,unit,out var known))continue;
                    var screen=eye.WorldToViewportPoint(known);
                    if(screen.z<=0)continue;
                    float x=(screen.x-.5f)*eye.aspect,y=screen.y-.5f;
                    float cost=x*x+y*y;
                    if(cost<best){best=cost;choice=unit;}
                }
                return choice;
            }
            foreach(var item in VcsDatalink.MonitorContacts(mine.Unit,eye.transform.position))
            {
                if(item.Friendly||item.LastKnown||!item.Unit)continue;
                var point=eye.WorldToViewportPoint(item.Point);
                if(point.z<=0)continue;
                float dx=(point.x-.5f)*eye.aspect,dy=point.y-.5f;
                float score=dx*dx+dy*dy;
                if(score>=best||!Report(mine,item.Unit,out _))continue;
                best=score;choice=item.Unit;
            }
            return choice;
        }
        static bool PointModifier=>Held(KeyCode.LeftControl)||Held(KeyCode.RightControl);
        static bool PointStore(Station l,Mount m)=>m?.Weapon is Gun&&Suitable(l,m);
        static bool CanMarkPoint=>mine!=null&&mine.Weapons&&FireDesk(mine)&&PointStore(mine,CurrentMount);
        static void DesignateTerrain(Ray ray)
        {
            if(!CanMarkPoint)
            {Vcs.Notify("This store requires a unit track");CabCue(denied:true);return;}
            if(!Physics.Raycast(ray,out var hit,Mathf.Min(64000,Envelope+mine.Unit.maxRadius+2),
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                VcsGrenades.Blocked(ray.origin,hit.point))
            {Vcs.Notify("No visible ground in range");CabCue(denied:true);return;}
            var d=hit.point-mine.Unit.transform.position;
            SelectMark(null,new Vector2(d.x,d.z));
            nextCandidate=0;
        }
        static void SightLock()
        {
            if(!mine.Weapons||!FireDesk(mine))
            {CabCue(denied:true);return;}
            bool video=inside&&!peeking;
            Camera eye=!video?VcsView.Camera:monitor?.Source==0?monitor.LensEye:null;
            bool point=PointModifier;
            if(!eye)
            {
                if(!point&&mine.Order!=null)DropLock(mine,false);
                else {Vcs.Notify("Select the sight video first");CabCue(denied:true);}
                return;
            }
            if(point){DesignateTerrain(new Ray(eye.transform.position,eye.transform.forward));return;}
            Unit choice=SightChoice(eye);
            if(!choice||HasPrimary(choice))
            {
                if(mine.Order!=null){DropLock(mine,false);return;}
                Vcs.Notify(mine.Desk==OperatorDesk.Artillery?"No hostile datalink report under sight":"No compatible track under sight");CabCue(denied:true);return;
            }
            if(volleyActive)HaltVolley("NEW TRACK");
            // E is single-target. Explicit multi-selection is the map's job.
            SelectMark(choice,default);
            nextCandidate=0;
        }
    }
}
