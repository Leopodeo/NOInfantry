# Run the shipping rules directly, without a game session, Unity or a release DLL.
$ErrorActionPreference='Stop'
$source=Get-Content -Raw -LiteralPath "$PSScriptRoot/../Source/GrenadeRules.cs"
$checks=@'
namespace NOInfantry.Squads
{
    using Rules=VcsGrenadeRules;
    public static class SmokeChecks
    {
        static void Check(bool ok,string message)
        {
            if(!ok)throw new System.Exception(message);
        }
        public static void Run()
        {
            uint sequence=0;
            SmokeTint selection=default;
            string[] names={"Gray","Red","Green","Purple","Yellow"};
            Check((byte)SmokeTint.Gray==0&&Rules.ReportTint(1)==SmokeTint.Gray,"Legacy smoke must be gray");
            for(int i=0;i<5;i++)
            {
                Check((int)selection==i&&selection.ToString()==names[i],"Wrong Q menu order or label");
                Check(Rules.HudTint(selection)==names[i].ToUpperInvariant(),"Incorrect equipped smoke label");
                for(int power=0;power<=101;power++)
                {
                    uint request=Rules.ThrowArg(7,power,selection);
                    Check(request==(uint)((i<<16)+7*256+power),"Smoke wire format");
                    Check(Rules.TryThrow(request,7,out int charge,out var tint)&&
                        charge==power&&tint==selection,"Smoke throw");
                    Check(!Rules.TryThrow(request,6,out _,out _),"Wrong equipped slot");
                    uint frag=Rules.ThrowArg(6,power,selection);
                    Check(frag==6*256+power&&Rules.TryThrow(frag,6,out _,out var clear)&&
                        clear==SmokeTint.Gray,"Frag inherited a smoke color");
                }
                uint id=Rules.NextReport(ref sequence,selection);
                uint snapshot=BitConverter.ToUInt32(BitConverter.GetBytes(id),0);
                Check((id&0x1fffffffu)==2*i+1&&Rules.ReportTint(snapshot)==selection,"Late join smoke ID");
                Check(Rules.NextReport(ref sequence)==2*i+2,"AI inherited a player color");
                selection=Rules.NextTint(selection);
            }
            Check(selection==SmokeTint.Gray,"Q menu cycle");
            foreach(uint invalid in new uint[]{0x50700,0x1000700,0x10600,0x0766,0x07ff,0x0500,0x0800,0xffffffff})
                Check(!Rules.TryThrow(invalid,(byte)(invalid>>8),out _,out _),"Accepted malformed request");
            sequence=0x1fffffffu;
            Check(Rules.NextReport(ref sequence)==1,"Bad ID rollover");
        }
    }
}
'@
Add-Type -TypeDefinition ($source+"`n"+$checks)
[NOInfantry.Squads.SmokeChecks]::Run()
'PASS  Gray default, all five HUD labels, all 102 strengths, legacy frag and smoke, late joins, AI, malformed throws and ID rollover.'
