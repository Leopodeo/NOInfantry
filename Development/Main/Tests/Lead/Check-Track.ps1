#Requires -Version 7.0
# Compile the actual pure methods against the installed game's Unity types.
# No game launch, preferences, network or substitute tracking implementation.
param([string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option')
$ErrorActionPreference='Stop'
$core=Join-Path $GamePath 'NuclearOption_Data/Managed/UnityEngine.CoreModule.dll'
[void][Reflection.Assembly]::LoadFrom($core)
$source=Join-Path $PSScriptRoot '../../Source'
function Read-CueSource([string]$FileName,[string]$Class,[string]$Member) {
    $text=[IO.File]::ReadAllText((Join-Path $source "$FileName.cs"))
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    $model=@($tree.GetRoot().Members.Members|Where-Object {$_.Identifier.ValueText -eq $Class})
    $method=@($model.Members|Where-Object {$_.Identifier.ValueText -eq $Member})
    if($method.Count -ne 1){throw "Missing or ambiguous $Member in $FileName.cs"}
    $method[0].ToFullString()
}
$namespace='Track'+[Guid]::NewGuid().ToString('N')
$code="using System; using UnityEngine; namespace $namespace { public static class TrackingChecks {"
$code+=Read-CueSource DatalinkBearing VcsBearing Follow
$code+=Read-CueSource Reticle VcsReticle Glyph
$code+=Read-CueSource Reticle VcsReticle Ink
$code+=Read-CueSource Datalink VcsDatalink ContactPixel
$code+=Read-CueSource DeploymentBadges VcsDeployment BadgePixels
$code+=@'
    static void Check(bool success,string label)
    {
        if(!success)throw new Exception(label);
    }
    public static string Run()
    {
        int passes=0,total=0;
        foreach(float span in new[]{.04f,.112f,.20f,.30f,.39f,.48f})
        for(int angle=0;angle<360;angle+=3)
        {
            float a=angle*Mathf.Deg2Rad;
            var axis=new Vector2((float)Math.Cos(a),(float)Math.Sin(a));
            var normal=new Vector2(-axis.y,axis.x);
            bool arrived=false;
            float left=-1;
            for(int j=0;j<=32;j++)
            {
                float t=j/32f;
                var pivot=axis*(t*span)+normal*(.038f*(float)Math.Sin(j*.6));
                Check(Follow(-pivot,axis*span-pivot,1+t,ref arrived,ref left),"Handoff dropped the lead");
                total++;
            }
            Check(arrived,"Failed to acquire the solution");
            for(int j=0;j<125;j++)
            {
                var sway=normal*(.137f*(float)Math.Sin(j*.25));
                Check(Follow(sway-axis*span,sway,2+j*.02f,ref arrived,ref left),"Track lost on small sway");
                total++;
            }
            Check(Follow(axis*.04f,axis*.18f,5,ref arrived,ref left),"No grace interval");
            Check(Follow(axis*.04f,axis*.18f,5.22f,ref arrived,ref left),"Grace interval too short");
            Check(Follow(axis*.51f,axis*.01f,5.24f,ref arrived,ref left)&&left<0,"Failed to recover on lead");
            Check(Follow(Vector2.zero,axis*.19f,6,ref arrived,ref left),"No grace after recovery");
            Check(!Follow(Vector2.zero,axis*.19f,6.31f,ref arrived,ref left),"Retained airframe after leaving pip");
            Check(!Follow(Vector2.zero,axis*.29f,7,ref arrived,ref left),"Deliberate look-away held too long");
            total+=6;passes++;
        }
        foreach(Glyph g in Enum.GetValues(typeof(Glyph)))
        {
            int lit=0,ink=0;
            for(int y=0;y<64;y++)for(int x=0;x<64;x++)
            {
                float u=(x-31.5f)*12f/64f,v=(y-31.5f)*12f/64f;
                Color32 c=Ink(g,u,v);
                if(c.a>192){ink++;if(c.g>100||c.r>150)lit++;}
                if(x==0||x==63||y==0||y==63)Check(c.a==0,"Atlas bleed "+g);
                if(g==Glyph.Point||g==Glyph.Lead||g==Glyph.Diode)
                    Check(c.a==Ink(g,-v,u).a,"Nonconcentric mark "+g);
            }
            Check(lit>35&&ink>lit,"Missing bright core or outline "+g);
        }
        // The coverage test includes the coarse mip footprints used by distant contacts.
        // RGB must always remain white, including at a fully transparent edge.
        const int n=96;
        for(int variant=0;variant<4;variant++)
        {
            bool air=(variant&2)!=0,ally=(variant&1)!=0;
            int edge=0;
            for(int j=0;j<n;j++)for(int i=0;i<n;i++)
            {
                Color32 px=ContactPixel(air,ally,i,j,n);
                Check(px.r==255&&px.g==255&&px.b==255,"Unexpected black contact RGB");
                if(i<5||i>=n-5||j<5||j>=n-5||Math.Abs(i-47.5f)<8&&Math.Abs(j-47.5f)<8)
                    Check(px.a==0,"Opaque frame or center in contact "+variant);
                if(px.a>128)edge++;
            }
            Check(edge>400&&edge<2400,"Contact outline size "+variant);
            foreach(int size in new[]{12,16,24,32})
            {
                int step=n/size;
                for(int y=0;y<size;y++)for(int x=0;x<size;x++)
                {
                    if(!((x==0||x==size-1)&&(y==0||y==size-1))&&
                        !(Math.Abs(x-size*.5f+.5f)<=.51f&&Math.Abs(y-size*.5f+.5f)<=.51f))continue;
                    for(int j=y*step;j<(y+1)*step;j++)for(int i=x*step;i<(x+1)*step;i++)
                        Check(ContactPixel(air,ally,i,j,n).a==0,"Blocked mip center or corner");
                }
            }
        }
        int badges=0;
        var masks=new System.Collections.Generic.HashSet<string>();
        foreach(string role in new[]{"MBT","ART","AA","SAM","RDR","SVC","IFV","APC","LCV"})
        {
            var badge=BadgePixels(role);
            int edges=0;
            var mask=new byte[72*72];
            for(int i=0;i<mask.Length;i++)
            {
                var pixel=badge[i];int x=i%72,y=i/72;
                Check(pixel.r==255&&pixel.g==255&&pixel.b==255,"Unexpected raw black pixel "+role);
                if(y<=9||y>=62||x==0||x==71)Check(pixel.a==0,"Solid margin "+role);
                mask[i]=pixel.a;
                if(pixel.a>=128)edges++;
            }
            Check(edges>1040&&edges<2400,"Frame without a useful symbol "+role+" "+edges);
            Check(masks.Add(Convert.ToBase64String(mask)),"Repeated role badge "+role);
            badges++;
        }
        return "PASS  "+badges+" transparent vehicle badges, "+passes+" tracking paths, "+total+" updates, 6 reticle glyphs and 4 open contact masks at 12/16/24/32 px";
    }
} }
'@
$refs=@($core)+@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll'|ForEach-Object {$_.FullName})
$types=Add-Type -TypeDefinition $code -ReferencedAssemblies $refs -PassThru -IgnoreWarnings -WarningAction SilentlyContinue
$probe=$types|Where-Object Name -eq TrackingChecks
$probe::Run()
