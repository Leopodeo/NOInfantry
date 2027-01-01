#Requires -Version 7.0
# No game process required. Measure immediate pose discontinuity upon receipt
# and residual drift after releasing flight controls under lag, jitter and loss.
& "$PSScriptRoot/RateHarness.ps1" -Case Prediction -Body @'
        static void Assert(bool a,string reason){if(!a)throw new Exception(reason);}
        static float Angle(Quaternion a,Quaternion b){
            var t=Quaternion.Inverse(a)*b;
            return 2f*MathF.Atan2(new Vector3(t.x,t.y,t.z).magnitude,Math.Abs(t.w))/Mathf.Deg2Rad;
        }
        public static string Run(){
            float peakJump=0,peakWorld=0,maxDelta=0,maxRollStop=0,maxError=0;
            int tests=0,pulses=0;
            foreach(int fps in new[]{20,30,45,59,60,90,120,144,240})
            foreach(float lag in new[]{.02f,.085f,.115f})
            foreach(bool wing in new[]{false,true}){
                counter=1;
                Time.deltaTime=1f/fps;Time.unscaledTime=0;
                var client=new Squad(false);
                var host=new Squad(true);
                VcsLink.Local=client;
                var c=client.F;var h=host.F;
                c.Wing=h.Wing=wing;
                c.Rotation=h.Rotation=Quaternion.Euler(wing?-14:0,0,0);
                c.Velocity=h.Velocity=wing?FpvFlight.WingLaunch(h.Rotation):Vector3.up*5f;
                c.Motor=h.Motor=wing?12:0;
                var inbox=new List<(float,byte[])>();
                var reports=new List<(float,byte[])>();
                float sim=0;
                var random=new Random(fps);
                string tag=$"{fps}fps lag={lag} wing={wing}";
                int i=0;
                for(int frame=0;frame<7*fps;++frame){
                    float t=(float)frame/fps;
                    Time.unscaledTime=t;
                    while(sim<t){
                        for(int k=inbox.Count-1;k>=0;k--)if(inbox[k].Item1<=sim){
                            HandleRates(host,inbox[k].Item2);inbox.RemoveAt(k);
                        }
                        Integrate(h,1f/90,t-h.LastInput>.28f);h.Position+=h.Velocity/90;
                        sim+=1f/90;
                        if(i++%5==0&&random.NextDouble()>.035)
                            reports.Add((sim+lag+random.Next(-10,11)*.001f,ReportFrame(h)));
                    }
                    for(int k=reports.Count-1;k>=0;k--)if(reports[k].Item1<=t){
                        var oldPos=c.Position;var oldRot=c.Rotation;
                        Receive(reports[k].Item2);reports.RemoveAt(k);
                        peakJump=Math.Max(peakJump,Angle(oldRot,c.Rotation));peakWorld=Math.Max(peakWorld,(oldPos-c.Position).magnitude);
                        pulses++;
                    }
                    var rates=new Vector3(t>=1&&t<1.3f?70:0,t>=1.8f&&t<2.1f?-105f:0,
                        t>=2.6f&&t<2.85f?145f:t>=3.2f&&t<3.45f?-145f:frame==4*fps?204f:0);
                    NetworkManagerNuclearOption.Packet=null;
                    Submit(client,Command.Fly,new Controls{Rates=rates,Throttle=wing?1:.54f});
                    var packet=NetworkManagerNuclearOption.Packet;
                    if(packet!=null&&random.NextDouble()>.02)
                        inbox.Add((t+lag+random.Next(-10,11)*.001f,packet));
                    var previous=c.Rotation;
                    Interpolate(c);
                    maxDelta=Math.Max(maxDelta,Angle(previous,c.Rotation)*fps);
                    if(t>5.1f)maxRollStop=Math.Max(maxRollStop,Angle(previous,c.Rotation)*fps);
                }
                maxError=Math.Max(maxError,Angle(h.Rotation,c.Rotation));
                Assert(peakJump<.001f&&peakWorld<.01f,tag+" camera discontinuity");
                Assert(maxDelta<255,tag+" corrected rates too large");
                Assert(maxError<4&&maxRollStop<15,tag+" drift after input release");
                tests++;
            }
            return $"{tests} scenarios, {pulses} updates, largest correction jump {peakJump:F5} degrees and {peakWorld:F5} m, peak rotation {maxDelta:F2} dps, after inputs {maxRollStop:F2} dps, final rotation difference {maxError:F3}°";
        }
'@
