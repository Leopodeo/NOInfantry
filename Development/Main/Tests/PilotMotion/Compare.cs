namespace NOInfantry.Squads
{
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    public static class Compare
    {
        const float h=1f/60f;
        const int steps=60*108,start=60*12,n=(steps-start)/6;
        static readonly uint[] seeds={1,8,17,25,33,1245,2,3,4,5,6,7};
        struct Stat
        {
            public double repeat,steady,longest,speedMin,speedMax,speedSigma,peakJump,bank,pace,frameNoise;
            public long allocated;
            public int runs;
        }
        static double Recurrence(double[] series)
        {
            // Strongest reappearance of the same sweep between 4 and 30 s
            // at 0.1 s intervals. Each pair is centered on its own overlap.
            double best=0;
            for(int lag=40;lag<=300;lag++)
            {
                double sx=0,sy=0,xx=0,xy=0,yy=0;
                for(int i=lag;i<n;i++)
                {
                    var x=series[i-lag];var y=series[i];
                    sx+=x;sy+=y;xx+=x*x;xy+=x*y;yy+=y*y;
                }
                double k=n-lag;
                var r=(xy-sx*sy/k)/Math.Sqrt((xx-sx*sx/k)*(yy-sy*sy/k));
                best=Math.Max(r,best);
            }
            return best;
        }
        static Stat Measure(bool baseline,bool wing,uint seed,TextWriter trace)
        {
            var old=new BaselinePilot();
            var proposed=new FpvPilot();
            var at=new Vector3(0,2.4f,0);var goal=new Vector3(0,1,7000);
            old.Begin(wing,BaselinePilot.Facing(wing,goal-at),seed);
            proposed.Begin(wing,FpvPilot.Facing(wing,goal-at),seed);
            var lateral=new double[n];var banks=new double[n];var speeds=new double[n];
            var stat=new Stat{speedMin=double.PositiveInfinity};
            double previous=0d,previousJump=0d;
            int tick=0;
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            for(int i=1;i<=steps;i++)
            {
                at+=baseline?old.Move(at,goal,0,h):proposed.Move(at,goal,0,h);
                var pose=baseline?old.Pose:proposed.Pose;
                var velocity=baseline?old.Velocity:proposed.Velocity;
                double bank=Math.Atan2((pose*new Vector3(1,0,0)).y,(pose*Vector3.up).y)*180/Math.PI;
                double delta=bank-previous;
                if(i>start)
                {
                    stat.peakJump=Math.Max(stat.peakJump,Math.Abs(delta));
                    stat.frameNoise+=(delta-previousJump)*(delta-previousJump);
                    if(i%6==0)
                    {
                        lateral[tick]=Vector3.Dot(velocity,Vector3.Cross(Vector3.up,goal-at).normalized);
                        banks[tick]=bank;
                        speeds[tick]=velocity.magnitude;
                        tick++;
                    }
                }
                previous=bank;previousJump=delta;
            }
            stat.allocated=GC.GetAllocatedBytesForCurrentThread()-bytes;
            stat.frameNoise=Math.Sqrt(stat.frameNoise/(steps-start));
            stat.repeat=Recurrence(lateral);
            stat.pace=speeds.Average();
            stat.speedSigma=Math.Sqrt(speeds.Average(x=>(x-stat.pace)*(x-stat.pace)));
            stat.speedMin=speeds.Min();
            stat.speedMax=speeds.Max();
            stat.bank=Math.Sqrt(banks.Average(x=>x*x));
            int quiet=0;
            for(int i=0;i<n;i++)
            {
                if(Math.Abs(banks[i])<2&&Math.Abs(banks[i]-banks[Math.Max(0,i-1)])<.2)quiet++;
                else quiet=0;
                if(quiet==10){stat.steady+=10;stat.runs++;}
                else if(quiet>10)stat.steady++;
                stat.longest=Math.Max(stat.longest,.1*quiet);
                if(trace!=null)trace.WriteLine($"{(wing?"wing":"quad")},{(baseline?"earlier":"0.16.0")},{seed},{12.1+.1*i:F1},{lateral[i]:F5},{banks[i]:F5},{speeds[i]:F5}");
            }
            stat.steady/=n;
            return stat;
        }
        static double Time(bool baseline,bool wing,uint seed,float range)
        {
            var old=new BaselinePilot();var proposed=new FpvPilot();
            var at=new Vector3(0,2.4f,0);var goal=new Vector3(0,1,range);
            old.Begin(wing,BaselinePilot.Facing(wing,goal-at),seed);
            proposed.Begin(wing,FpvPilot.Facing(wing,goal-at),seed);
            for(int i=0;i<60*300;i++)
            {
                var m=baseline?old.Move(at,goal,0,h):proposed.Move(at,goal,0,h);
                float fraction=Mathf.Clamp01(Vector3.Dot(goal-at,m)/m.sqrMagnitude);
                if((at+m*fraction-goal).magnitude<.65f)return (i+fraction)*h;
                at+=m;
            }
            throw new Exception("Stalled during relative pace check");
        }
        public static string Run(string dir)
        {
            var saved=CultureInfo.CurrentCulture;
            try{
                CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
                using var trace=new StreamWriter(Path.Combine(dir,"example.csv"));
                trace.WriteLine("airframe,version,seed,sec,lateral,bank,speed");
                using var perSeed=new StreamWriter(Path.Combine(dir,"metrics.csv"));
                perSeed.WriteLine("airframe,version,seed,repeat,steady_fraction,steady_periods,longest_steady,bank_rms,frame_jump_max,rms_frame_delta_change,min_speed,max_speed,mean_speed,speed_stddev,alloc_bytes");
                var output=new System.Text.StringBuilder();
                foreach(bool wing in new[]{false,true})
                {
                    string airframe=wing?"wing":"quad";
                    foreach(bool baseline in new[]{true,false})
                    {
                        string version=baseline?"earlier":"0.16.0";
                        Measure(baseline,wing,1,null); // warm
                        var all=new List<Stat>();
                        foreach(uint seed in seeds)
                        {
                            var s=Measure(baseline,wing,seed,seed==1?trace:null);
                            all.Add(s);
                            perSeed.WriteLine($"{airframe},{version},{seed},{s.repeat:F4},{s.steady:F4},{s.runs},{s.longest:F1},{s.bank:F4},{s.peakJump:F4},{s.frameNoise:F7},{s.speedMin:F3},{s.speedMax:F3},{s.pace:F3},{s.speedSigma:F3},{s.allocated}");
                        }
                        var verify=Measure(baseline,wing,1,null);
                        if(!all[0].Equals(verify))throw new Exception("Non-repeatable trace or allocations for seed 1");
                        output.AppendLine($"{airframe} {version}: repetition {all.Average(x=>x.repeat):F3}, steady {100*all.Average(x=>x.steady):F1}%, longest avg {all.Average(x=>x.longest):F2}s, RMS bank {all.Average(x=>x.bank):F2}°, max jump {all.Max(x=>x.peakJump):F3}°/frame, second diff RMS {all.Average(x=>x.frameNoise):F5}°");
                        output.AppendLine($"  speed {all.Min(x=>x.speedMin):F2}..{all.Max(x=>x.speedMax):F2}, mean {all.Average(x=>x.pace):F2}, avg SD {all.Average(x=>x.speedSigma):F3}, allocations {all.Sum(x=>x.allocated)} bytes");
                    }
                    var drift=new List<double>();
                    foreach(uint seed in seeds)
                        foreach(float range in new[]{65,120,300,800,1350,7000})
                            drift.Add(Math.Abs(Time(false,wing,seed,range)/Time(true,wing,seed,range)-1));
                    output.AppendLine($"  {drift.Count} matched route times at 60 Hz. Maximum change {100*drift.Max():F3}%, mean absolute change {100*drift.Average():F3}%.");
                }
                return output.ToString();
            }finally{CultureInfo.CurrentCulture=saved;}
        }
    }
}
