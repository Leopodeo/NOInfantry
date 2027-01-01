#Requires -Version 7.0
# Isolate the FPV tracking error from target motion and native gun spread.
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../../Core'
$accuracy=Get-Content -Raw -LiteralPath (Join-Path $root 'FpvAccuracy.cs')
$airframe=Get-Content -Raw -LiteralPath (Join-Path $root 'ReconDroneAirframe.cs')
# The long-body branch is a different aircraft with a compound panel mesh.
# These projections describe only the original quadcopter's two planar boxes.
$hulls=[regex]::Matches($airframe,'(?:hit|wing)\.size=Vector3\.Scale\((?:fixedWing\?new Vector3\([^)]+\):\s*)?fpv\?new Vector3\((?<size>[^)]+)\)')
if($hulls.Count -ne 2){throw 'FPV collider geometry changed. Review the projection checks.'}
$code=@'
namespace NOInfantry.Squads
{
    public static class FpvBalanceProbe
    {
        static void Check(bool success,string message)
        {
            if(!success)throw new System.Exception(message);
        }
        // Union of two overlapping boxes seen from the front, side and top.
        // The small difference in depth between their faces is ignored.
        static double Probability(float cone,double m,int axis,System.Random rng)
        {
            double[] core={CORE_DIMS}, wing={WING_DIMS};
            int u=(axis+1)%3,v=(axis+2)%3;
            double radius=m*cone;
            double analytic=(core[u]*core[v]+wing[u]*wing[v]-
                System.Math.Min(core[u],wing[u])*System.Math.Min(core[v],wing[v]))/
                (System.Math.PI*radius*radius);
            const int count=400000;
            int samples=0,hits=0;
            while(samples<count)
            {
                double x=rng.NextDouble()*2-1,y=rng.NextDouble()*2-1;
                if(x*x+y*y>1)continue;
                samples++;
                x=System.Math.Abs(x)*2*radius;
                y=System.Math.Abs(y)*2*radius;
                if(x<=core[u]&&y<=core[v]||x<=wing[u]&&y<=wing[v])hits++;
            }
            double empirical=(double)hits/count;
            double tolerance=6*System.Math.Sqrt(analytic*(1-analytic)/count)+1.0/count;
            Check(System.Math.Abs(empirical-analytic)<tolerance,"Disk sampler diverges from projected hull");
            return analytic;
        }
        public static string Run()
        {
            var output=new System.Text.StringBuilder();
            var rng=new System.Random(84379);
            float rifle=FpvAccuracy.Cone(true,.2f,1,0,"7.62mm","Infantry rifle");
            float vehicle=FpvAccuracy.Cone(false,.1f,1,0,"GUN 12.7MM",null);
            Check(vehicle>rifle&&rifle>0,"Rifle vs cannon ordering");
            foreach(string name in new[]{"23 mm AA", "GUN 25MM POD", "GUN 12.7MM", ".50 cal", "12,7 mm"})
            {
                Check(FpvAccuracy.Cone(false,.3f,1,0,name,null)==vehicle,"Vehicle "+name);
                Check(FpvAccuracy.Cone(false,1,.1f,1,null,name)==vehicle,"AA caliber "+name);
                Check(FpvAccuracy.Cone(true,1,.1f,1,name,null)==vehicle,"Heavy infantry "+name);
            }
            Check(FpvAccuracy.Cone(false,.8f,1,0,"20APHE","Emplaced20mm PIVADS APHE")==0,"PIVADS");
            Check(FpvAccuracy.Cone(false,0,1,1,"GUN 20MM","C-RAM")==0,"Anti-missile rating");
            Check(FpvAccuracy.Cone(false,.7f,.1f,0,"40mm",null)==0,"Dedicated defense");
            Check(FpvAccuracy.Cone(false,1,0,1,"125 mm",null)==0,"Incorrect 125 mm match");
            Check(FpvAccuracy.Cone(true,1,.1f,1,"7.62",null)==rifle,"Rifle on AA team");
            foreach(int m in new[]{50,100,250,500})
            {
                double peakRifle=0,peakGun=0;
                for(int axis=0;axis<3;axis++)
                {
                    double a=Probability(rifle,m,axis,rng);
                    double b=Probability(vehicle,m,axis,rng);
                    Check(a>b&&a<.031&&b<.010,"High single-shot chance at "+m);
                    Check(m<100||a<.008&&b<.0025,"Medium range probability");
                    peakRifle=System.Math.Max(a,peakRifle);
                    peakGun=System.Math.Max(b,peakGun);
                }
                output.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "{0} m, peak projected single-shot probabilities: rifle {1:0.0000}%, light cannon {2:0.0000}%\n",m,100*peakRifle,100*peakGun);
            }
            return output+"PASS: 24 projection comparisons, 9.6 million accepted samples, role and caliber checks.";
        }
    }
}
'@
$code=$code.Replace('CORE_DIMS',$hulls[0].Groups['size'].Value).Replace('WING_DIMS',$hulls[1].Groups['size'].Value)
Add-Type -TypeDefinition ($accuracy+[Environment]::NewLine+$code)
[NOInfantry.Squads.FpvBalanceProbe]::Run()
