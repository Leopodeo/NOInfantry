#Requires -Version 7.0
# Pure arithmetic and feed transition checks. No Unity runtime or game launch.
param([string]$Source="$PSScriptRoot/../Source/StationFeedRules.cs")
$ErrorActionPreference='Stop'
$rules=[IO.File]::ReadAllText((Resolve-Path -LiteralPath $Source).Path)
$harness=@'
namespace NOInfantry.Squads
{
    public static class StationChecks
    {
        public static string Verify()
        {
            int tested=0;
            foreach(int cap in new[]{1,20,50,100,200,500})
            foreach(int max in new[]{1,4,6,25,36})
            for(int loaded=0;loaded<=cap;loaded++)
            foreach(bool reload in new[]{false,true})
            {
                if(reload&&loaded>0)continue;
                int full=cap*max;
                int min=loaded+(reload?1:0);
                if(min>full)continue;
                for(int total=min;total<=full;total+=max<=6?1:7)
                {
                    int boxes,missing;
                    VcsFeedRules.Split(cap,loaded,total,reload,out boxes,out missing);
                    int reserve=boxes+(reload?1:0);
                    if(boxes<0||missing<0||missing>=cap||reserve*cap+loaded-missing!=total)
                        throw new System.Exception("Inventory mismatch "+cap+" / "+loaded+" / "+total);
                    int spent=loaded;
                    while(reserve>0)spent+=--reserve==0?cap-missing:cap;
                    if(spent!=total)throw new System.Exception("Final belt did not conserve rounds");
                    tested++;
                }
            }
            if(VcsFeedRules.NeedsService(false,0,45,50,false,false)||
               VcsFeedRules.NeedsService(false,2,45,43,false,false)||
               VcsFeedRules.NeedsService(true,0,4,6,false,false)||
              !VcsFeedRules.NeedsService(false,1,1,0,true,false)||
              !VcsFeedRules.NeedsService(false,3,3,50,false,false)||
              !VcsFeedRules.NeedsService(false,0,0,50,false,true)||
              !VcsFeedRules.NeedsService(true,1,3,2,false,false)||
              !VcsFeedRules.NeedsService(true,0,0,1,false,true))
                throw new System.Exception("Service transition mismatch");
            return "PASS "+tested+" split and depletion cases, 8 service transitions";
        }
    }
}
'@
Add-Type -TypeDefinition ($rules+[Environment]::NewLine+$harness)
[NOInfantry.Squads.StationChecks]::Verify()
