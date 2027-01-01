#Requires -Version 7.0
$ErrorActionPreference='Stop'
$rules=[IO.File]::ReadAllText("$PSScriptRoot/../../Source/TacticalRules.cs")
Add-Type -TypeDefinition ($rules+@'
namespace NOInfantry.Squads
{
    public static class DeskPacketChecks
    {
        static int checks;
        static void Put(byte[] bytes,int index,int value)=>BitConverter.GetBytes(value).CopyTo(bytes,index);
        static void Check(byte[] bytes,bool expected,string reason)
        {
            if(TacticalRules.ValidOrder(bytes)!=expected)throw new Exception("Air support packet: "+reason);
            checks++;
        }
        static byte[] Frame(int tracks,int flights)
        {
            // Deliberately use the published layout, independently of the parser.
            byte[] b=new byte[41+8*tracks+20*flights];
            b[0]=1;b[4]=100;b[5]=77;b[9]=42;b[13]=45;b[18]=34;
            b[b.Length-2]=(byte)tracks;b[b.Length-1]=(byte)flights;
            for(int i=0;i<tracks;++i){Put(b,39+i*8,1+i);Put(b,43+i*8,100+i);}
            for(int i=0;i<flights;++i)
            {
                int at=39+tracks*8+i*20;
                Put(b,at,300+i);Put(b,at+4,800+i);
                Put(b,at+8,i%2==0?1000+i:0);
                Put(b,at+12,i%3==0?-1:i);Put(b,at+16,i%3==0?0:100+i);
            }
            return b;
        }
        public static int Run()
        {
            checks=0;
            Check(null,false,"no bytes");
            for(int tracks=0;tracks<=12;++tracks)
            for(int flights=0;flights<=6;++flights)
            {
                byte[] good=Frame(tracks,flights);
                Check(good,true,"ordinary desk order");
                var invalid=(byte[])good.Clone();invalid[invalid.Length-1]++;
                Check(invalid,false,"extra flight count");
                invalid=(byte[])good.Clone();invalid[invalid.Length-2]++;
                Check(invalid,false,"extra contact count");
                invalid=(byte[])good.Clone();Put(invalid,19,17);
                Check(invalid,false,"missing target net ID");
                Put(invalid,23,19);
                Check(invalid,tracks==0,"direct target and track list");
                invalid=(byte[])good.Clone();invalid[18]=32;
                Check(invalid,false,"purchase action collision");
                for(int i=0;i<flights;++i)
                {
                    int at=39+8*tracks+i*20;
                    foreach(int o in new[]{0,4})
                    {
                        invalid=(byte[])good.Clone();Put(invalid,at+o,0);
                        Check(invalid,false,"unbound aircraft");
                    }
                    invalid=(byte[])good.Clone();Put(invalid,at+12,-2);
                    Check(invalid,false,"invalid station");
                    invalid=(byte[])good.Clone();Put(invalid,at+16,i%3==0?1:0);
                    Check(invalid,false,"station and key disagree");
                    for(int j=0;j<i;++j)
                    {
                        invalid=(byte[])good.Clone();Put(invalid,at,300+j);
                        Check(invalid,false,"same aircraft selected twice");
                    }
                }
            }
            Check(Frame(13,0),false,"too many contacts");
            Check(Frame(0,7),false,"too many flights");
            for(int i=0;i<=40;i++)
            {
                var truncated=Frame(0,0);Array.Resize(ref truncated,i);
                Check(truncated,false,"missing order header or counts");
            }
            return checks;
        }
    }
}
'@)
$n=[NOInfantry.Squads.DeskPacketChecks]::Run()
Write-Output "Passed $n air support order format checks."
