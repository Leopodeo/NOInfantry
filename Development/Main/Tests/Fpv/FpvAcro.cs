using System;
using NOInfantry.Squads;
using UnityEngine;
using UnityEngine.Rendering;

// Probe 40 watches the host integrate a remote pilot's real Mirage input.
// Probe 41 flies through the ordinary mouse and key paths. No test writes
// the aircraft, flight input, camera, attitude or multiplayer lease.
public sealed partial class VcsPeerTest
{
    sealed class MotionCheck
    {
        internal uint Id,Hull,Lease;
        internal bool Powered,Tilted,Right,Left,Coast,CameraRight,CameraLeft,CameraCoast;
        internal bool SawD,SawA,HaveCameraD,HaveCameraA,Released;
        internal float D,A,ViewD,ViewA,Drift,Disturbance,Level,At,RetiredAt,UpSpeed,ReleaseYaw;
        internal Quaternion StartD,StartA,Held;
        internal GlobalPosition WorldD,WorldA,Position;
        internal Quaternion LastCamera,LastBody;
        internal float StartTime,SteadyTime,SteadyDegrees,PeakAngle,PeakExcess,Still,MaxStill;
        double lastTime,lastWall;
        internal float BodyDegrees,BodyPeak,BodyExcess;
        internal string Source="unmeasured";
        internal int Frames,Gaps;
        internal bool Pass=>Powered&&Tilted&&Right&&Left&&Coast&&Disturbance>.08f;
        internal bool CameraPass=>CameraRight&&CameraLeft&&CameraCoast&&Paired==Frames&&Frames>0;
        internal string Detail=>$"#{Id} hull {Hull} power {Powered} tilted {Tilted} D {D:F1} A {A:F1} view D {ViewD:F1} A {ViewA:F1} tilt {Level:F1} axis change {Disturbance:F2} drift {Drift:F2} coast {Coast}";
        internal bool Smooth=>Frames>=3&&SteadyTime>.18f&&SteadyDegrees>SteadyTime*55f&&
            SteadyDegrees<SteadyTime*200f&&MaxStill<.19f&&PeakExcess<12f&&Gaps==0;
        internal string Stats=>$"{Source} {Frames} intervals over {SteadyTime:F3}s, turn {SteadyDegrees:F1} deg, mean "+
            $"{SteadyDegrees/Mathf.Max(.001f,SteadyTime):F1} deg/s, peak {PeakAngle:F2} deg/frame, "+
            $"peak beyond 125 deg/s {PeakExcess:F2} deg, frozen {MaxStill:F3}s, gaps {Gaps}, "+
            $"body turn {BodyDegrees:F1} peak {BodyPeak:F2} excess {BodyExcess:F2} deg | "+Timing;
        internal string Timing=>$"paired {Paired}/{Frames}, missed {Missed}, max lens error {maxError:F4} deg, "+
            $"max camera offset {maxPosition:F4} m, max outside 0.05 deg {maxOutside*1000:F2} ms, "+
            $"peak signed error +{PeakExcess:F3}/-{maxShortfall:F3} deg, peak-equivalent excess {PeakExcess*8:F2} ms, "+
            $"max step {maxDt*1000:F2} ms, max wall {maxWall*1000:F2} ms, "+
            $"max early excess {maxEarlyExcess:F3} deg, early vs prior lens {maxEarlyLag:F4} deg, "+
            $"max body delta to same-frame lens {maxDebtAngle:F3} deg, max update-to-render body change {maxBodyDelta:F4} deg";

        struct FrameSample
        {
            internal int frame;
            internal float dt,wall,age,debt,body,lens,camera,excess,poseError,positionError,early,earlyLag,bodyDelta;
        }
        readonly System.Collections.Generic.List<FrameSample> trace=new System.Collections.Generic.List<FrameSample>(256);
        internal int Paired,Missed,Prepared=-1,Rendered=-1;
        internal Quaternion Early,PreparedBody,PreparedLens;
        Quaternion lastLens,lastEarly;
        float maxError,maxPosition,maxOutside,outside,maxShortfall,maxDt,maxWall,maxEarlyExcess,maxEarlyLag,maxDebtAngle,maxBodyDelta;

        // Quaternion.Angle clamps tiny differences to zero. Use the actual
        // relative quaternion to retain small mismatches in diagnostic data.
        static float Distance(Quaternion a,Quaternion b)
        {
            var delta=Quaternion.Inverse(a)*b;
            return 2f*Mathf.Rad2Deg*Mathf.Atan2(new Vector3(delta.x,delta.y,delta.z).magnitude,Mathf.Abs(delta.w));
        }

        internal void SampleMotion(Camera eye,VcsFpv.Flight f)
        {
            // Headless pilots have the genuine predicted lens, but no
            // rendered camera. Keep these records explicitly distinct.
            Source=eye?"camera":f.Owner.Server?"host lens":"predicted lens";
            var rotation=eye?eye.transform.rotation:f.Lens;
            double now=Time.timeAsDouble,wall=Time.realtimeSinceStartupAsDouble;
            float dt=(float)(now-lastTime),elapsed=(float)(wall-lastWall);
            var lens=f.Lens;
            // Skip the initial motor response. Include network corrections
            // and compare to the unfiltered body pose in the same frame.
            if(lastTime>0&&now-StartTime>.14f&&dt>0)
            {
                float step=Distance(LastCamera,rotation);
                float bodyStep=Distance(LastBody,f.Rotation);
                float lensStep=Distance(lastLens,lens);
                float poseError=eye?Distance(lens,rotation):0f;
                float positionError=eye?Vector3.Distance(eye.transform.position,
                    f.Position.ToLocalPosition()+f.Velocity*f.EyeDelta+f.EyePose*new Vector3(0,.01f,.154f)):0f;
                float earlyStep=eye?Distance(lastEarly,Early):0f;
                float earlyLag=eye?Distance(lastLens,Early):0f;
                float bodyDelta=eye?Distance(PreparedBody,f.Rotation):0f;
                if(!eye||Prepared==Time.frameCount&&bodyDelta<.001f&&Distance(PreparedLens,lens)<.001f)Paired++;
                maxError=Mathf.Max(maxError,poseError);
                maxPosition=Mathf.Max(maxPosition,positionError);
                outside=poseError>.05f?outside+dt:0f;
                maxOutside=Mathf.Max(maxOutside,outside);
                maxEarlyExcess=Mathf.Max(maxEarlyExcess,earlyStep-dt*125f);
                maxEarlyLag=Mathf.Max(maxEarlyLag,earlyLag);
                maxBodyDelta=Mathf.Max(maxBodyDelta,bodyDelta);
                maxDebtAngle=Mathf.Max(maxDebtAngle,Distance(f.Rotation,f.EyePose));
                maxShortfall=Mathf.Max(maxShortfall,dt*125f-step);
                maxDt=Mathf.Max(maxDt,dt);
                maxWall=Mathf.Max(maxWall,elapsed);
                trace.Add(new FrameSample{frame=Time.frameCount,dt=dt,wall=elapsed,age=f.Age,debt=f.EyeDelta,
                    body=bodyStep,lens=lensStep,camera=step,excess=step-125f*dt,poseError=poseError,positionError=positionError,
                    early=earlyStep,earlyLag=earlyLag,bodyDelta=bodyDelta});
                BodyDegrees+=bodyStep;
                BodyPeak=Mathf.Max(BodyPeak,bodyStep);
                BodyExcess=Mathf.Max(BodyExcess,bodyStep-dt*125f);
                SteadyTime+=dt;SteadyDegrees+=step;Frames++;
                PeakAngle=Mathf.Max(PeakAngle,step);
                PeakExcess=Mathf.Max(PeakExcess,step-dt*125f);
                Still=step<.05f?Still+dt:0f;
                MaxStill=Mathf.Max(MaxStill,Still);
                if(dt>.35f)Gaps++;
            }
            lastTime=now;lastWall=wall;LastCamera=rotation;LastBody=f.Rotation;lastLens=lens;lastEarly=Early;
        }

        internal void Dump(BepInEx.Logging.ManualLogSource log)
        {
            // Write buffered observations after the turn to avoid adding
            // logging costs to the intervals being measured.
            log.LogInfo($"FPV frames #{Id} {Source}: frame dt_ms wall_ms age_s eyeDebt_ms body_deg lens_deg observed_deg signedExcess_deg mismatch_deg offset_m earlyStep_deg earlyVsPreviousLens_deg bodyChange_deg");
            foreach(var r in trace)
                log.LogInfo(FormattableString.Invariant($"FPV frame #{Id} {r.frame} {r.dt*1000:F3} {r.wall*1000:F3} {r.age:F5} {r.debt*1000:F3} {r.body:F4} {r.lens:F4} {r.camera:F4} {r.excess:F4} {r.poseError:F5} {r.positionError:F5} {r.early:F4} {r.earlyLag:F4} {r.bodyDelta:F5}"));
        }
    }

    MotionCheck acro;
    uint previousHull;
    float stickStart;
    static bool mousePulse;
    static bool Click(int button)=>mousePulse&&button==0;
    static bool AcroHandsVisible=>VcsFpvHands.Visible;
    bool AcroHandsReady=>seen==2&&Own&&VcsScout.Open&&F?.Active!=true&&VcsView.Camera&&
        Time.unscaledTime-trigger>.75f&&AcroHandsVisible&&VcsFpvHands.CanLaunch;
    bool AcroDay=>(seen==44||seen==46)&&Own&&F?.Active==true&&Time.time-stickStart>.65f&&
        !VcsScout.Infrared&&CameraAligned(F,VcsView.Camera)&&VcsView.Camera.transform.forward.y<-.05f;
    void ClickLaunch()
    {
        mousePulse=true;
        try{Key(KeyCode.None);}
        finally{mousePulse=false;}
    }
    void BeginAcro()
    {
        if(acro!=null)previousHull=acro.Hull;
        acro=new MotionCheck{Id=seen==41&&team.Server?2u:1u};
        stickStart=Time.time;
        if(seen==41&&!GameManager.IsHeadless)RenderPipelineManager.beginCameraRendering+=OnAcroRender;
    }

    void StopRenderProbe()=>RenderPipelineManager.beginCameraRendering-=OnAcroRender;

    // CameraStateManager runs its camera state in LateUpdate at order +2.
    // The test's default-order LateUpdate only snapshots simulation and the
    // old transform. The owned camera is measured just before it renders.
    void ObserveAcro(VcsFpv.Flight f)
    {
        if(seen==40||GameManager.IsHeadless||f==null||!f.Active){AcroFrame(f);return;}
        var m=acro;
        if(m.Prepared!=m.Rendered&&m.SawD&&!m.SawA)m.Missed++;
        m.Prepared=Time.frameCount;
        m.PreparedBody=f.Rotation;
        m.PreparedLens=f.Lens;
        m.Early=VcsView.Camera?VcsView.Camera.transform.rotation:Quaternion.identity;
    }

    void OnAcroRender(ScriptableRenderContext context,Camera eye)
    {
        if(!self||errors>0||seen!=41||acro==null||!eye||eye!=VcsView.Camera||
           acro.Rendered==Time.frameCount||acro.Prepared!=Time.frameCount)return;
        acro.Rendered=Time.frameCount;
        try{AcroFrame(F);}
        catch(Exception e){errors++;reason=e.GetBaseException().Message;Logger.LogError(e);}
    }

    bool AcroHeld(KeyCode key)
    {
        float t=Time.time-stickStart;
        if(key==KeyCode.W)return t<2.10f;
        if(key==KeyCode.D)return t>=.62f&&t<1.46f;
        if(key==KeyCode.A)return t>=1.69f&&t<2.10f;
        return false;
    }
    float AcroAxis(string name)
    {
        if(Time.time-stickStart>=.27f)return 0;
        float rate=name=="Mouse X"?108f:name=="Mouse Y"?(Vcs.LookInverted?1:-1)*77f:0;
        return rate*Mathf.Clamp(Time.deltaTime,.001f,.10f)/Vcs.LookScale;
    }
    float ViewAxis(string name)
    {
        if(name!="Mouse Y"||Time.time-stickStart>=.24f)return 0;
        return (Vcs.LookInverted?1f:-1f)*100f*Mathf.Clamp(Time.deltaTime,.001f,.10f)/Vcs.LookScale;
    }

    bool AcroRetired=>acro!=null&&acro.RetiredAt>0f&&Time.time-acro.RetiredAt>1f;
    static float LocalYaw(Quaternion start,Quaternion pose)
    {
        var nose=Quaternion.Inverse(start)*(pose*Vector3.forward);
        return Mathf.Atan2(nose.x,nose.z)*Mathf.Rad2Deg;
    }

    // Measure the direction to the SAME world point through the live camera.
    // Picking a distant point limits parallax from ordinary translation.
    static bool CameraAligned(VcsFpv.Flight f,Camera eye)=>
        eye&&VcsScout.Open&&Vector3.Distance(eye.transform.position,f.Position.ToLocalPosition())<6f&&
        Quaternion.Angle(eye.transform.rotation,f.Lens)<13f;
    static GlobalPosition SightPoint(Camera eye)=>(eye.transform.position+eye.transform.forward*2500f).ToGlobalPosition();
    static float OffAxis(Camera eye,GlobalPosition world)=>
        Vector3.Angle(eye.transform.forward,world.ToLocalPosition()-eye.transform.position);

    void AcroFrame(VcsFpv.Flight f)
    {
        var m=acro;
        if(f==null||!f.Active)
        {
            if(m.Hull!=0&&m.RetiredAt==0f&&(!new PersistentID{Id=m.Hull}.TryGetUnit(out var unit)||!unit))
                m.RetiredAt=Time.time;
            return;
        }
        if(m.Hull==0&&f.AirframeId!=0)
        {
            m.Hull=f.AirframeId;m.Lease=f.Lease;
            if(m.Hull==previousHull)throw new Exception("Reused expired native airframe");
        }
        if(f.FlightId!=m.Id||f.AirframeId!=m.Hull||f.Lease!=m.Lease||f.Lease==0||
            f.Lease!=VcsLink.Assignment(team)||f.Wing||seen==40&&(!team.Server||Own)||seen==41&&!Own)
            throw new Exception("FPV flight ID, hull, operator or lease changed while spinning");
        Vector3 rates=f.Input.Rates;
        var eye=Own&&!GameManager.IsHeadless?VcsView.Camera:null;
        bool aligned=CameraAligned(f,eye);
        float tilt=Vector3.Angle(f.Rotation*Vector3.up,Vector3.up);
        m.Powered|=f.Motor>16&&f.Input.Throttle>.8f&&f.Velocity.magnitude>7;
        if(!m.SawD)
        {
            m.Tilted|=m.Powered&&Mathf.Abs(f.Roll)>8f&&Mathf.Abs((f.Rotation*Vector3.forward).y)>.08f;
            if(aligned){m.WorldD=SightPoint(eye);m.HaveCameraD=true;}
            if(rates.y>15f)
            {
                m.SawD=true;m.StartD=f.Rotation;m.StartTime=Time.time;
            }
        }
        if(m.SawD&&!m.SawA)
        {
            float turn=LocalYaw(m.StartD,f.Rotation);
            if((eye||GameManager.IsHeadless||!Own)&&rates.y>100f)m.SampleMotion(eye,f);
            float rotorShift=Vector3.Angle(m.StartD*Vector3.up,f.Rotation*Vector3.up);
            m.D=Mathf.Max(m.D,turn);
            // A world-up orbit of a tilted drone swings its rotor axis widely.
            // A frozen spin would leave that axis perfectly fixed. The native
            // rate model should have small but measurable physical motion.
            if(turn>30f)m.Disturbance=Mathf.Max(m.Disturbance,rotorShift);
            m.Right|=turn>40f&&tilt>11f&&rotorShift<10f&&f.Motor>12f;
            if(m.HaveCameraD&&aligned)
            {
                m.ViewD=Mathf.Max(m.ViewD,OffAxis(eye,m.WorldD));
                m.CameraRight|=m.ViewD>32f;
            }
            if(aligned){m.WorldA=SightPoint(eye);m.HaveCameraA=true;}
            if(rates.y< -15f)
            {
                m.SawA=true;m.StartA=f.Rotation;
            }
        }
        if(!m.SawA||m.Coast)return;
        m.A=Mathf.Max(m.A,-LocalYaw(m.StartA,f.Rotation));
        m.Left|=m.A>15f&&tilt>10f;
        if(m.HaveCameraA&&aligned)
        {
            m.ViewA=Mathf.Max(m.ViewA,OffAxis(eye,m.WorldA));
            m.CameraLeft|=m.ViewA>13f;
        }
        if(rates.sqrMagnitude>4f||Mathf.Abs(f.Input.Throttle)>.01f)return;
        if(!m.Released){m.Released=true;m.ReleaseYaw=LocalYaw(m.StartD,f.Rotation);}
        if(Mathf.Abs(f.Motor)>1f||f.AngularVelocity.magnitude>5f)return;
        if(m.At==0f)
        {
            m.At=Time.time;m.Position=f.Position;m.Held=f.Rotation;m.UpSpeed=f.Velocity.y;
        }
        m.Drift=Mathf.Max(m.Drift,Quaternion.Angle(m.Held,f.Rotation));m.Level=tilt;
        if(Time.time-m.At<.62f)return;
        if(m.Drift<.07f||m.Drift>5f||m.Level<10f||Quaternion.Angle(m.StartD,f.Rotation)<14f||
            Mathf.Abs(Mathf.DeltaAngle(m.ReleaseYaw,LocalYaw(m.StartD,f.Rotation)))>24f)
            throw new Exception("Release snapped toward the old pose or self-leveled. "+m.Detail);
        m.Coast=(f.Position-m.Position).sqrMagnitude>9f&&f.Velocity.magnitude>3f&&
            f.Velocity.y<m.UpSpeed-1f&&f.Left==4-(int)m.Id;
        m.CameraCoast=m.Coast&&aligned&&Quaternion.Angle(eye.transform.rotation,f.Lens)<4f;
        if(m.Coast)
        {
            Logger.LogInfo("FPV acro "+(team.Server?"host ":"client ")+m.Detail+" | "+m.Stats);
            m.Dump(Logger);
        }
    }
}
