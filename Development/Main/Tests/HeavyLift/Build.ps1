#Requires -Version 7.0
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$TransportPath="$PSScriptRoot/../Transport",
    [switch]$CheckOnly
)
$ErrorActionPreference='Stop'
# Compile a private variant of the current transport probe. The regular
# aircraft, pilot, cargo, menu and boarding checks stay in the shared file.
$source=Get-Content -LiteralPath "$TransportPath/VcsPeerTest.cs" -Raw
function Replace-HeavyLiftProbeText([string]$old,[string]$new) {
    $index=$script:source.IndexOf($old,[StringComparison]::Ordinal)
    if($index -lt 0 -or $index -ne $script:source.LastIndexOf($old,[StringComparison]::Ordinal)){
        throw "Expected one shared probe marker: $old"
    }
    $script:source=$script:source.Replace($old,$new)
}
Replace-HeavyLiftProbeText 'First(d=>d&&Transport.IsIbis(d))' 'First(d=>d&&d.jsonKey=="QuadVTOL1")'
Replace-HeavyLiftProbeText '"Ibis Two"' '"Tarantula Two"'
Replace-HeavyLiftProbeText 'throw new InvalidOperationException("Air requires a claimed host team");' @'
throw new InvalidOperationException("HeavyLift requires a claimed host team");
                if(!relief)SpawnRelief();
'@
Replace-HeavyLiftProbeText 'SingleOrDefault(x=>x&&x.definition&&Transport.IsIbis(x.definition)&&' 'SingleOrDefault(x=>x&&x.definition&&x.definition.jsonKey=="QuadVTOL1"&&'
Replace-HeavyLiftProbeText 'bool trackingArrival;' @'
bool trackingArrival;
    Vector3 arrivalRight;
    float departure,lateral,elapsed=-1f;
'@
Replace-HeavyLiftProbeText 'arrivalSite=plan.Site;' @'
arrivalSite=plan.Site;
            if(a!=relief||a.definition.jsonKey!="QuadVTOL1")
                throw new InvalidOperationException("Expected the requested AI Tarantula");
            if(!trackingArrival)departure=Time.time;
            arrivalRight=Vector3.Cross(Vector3.up,ParaFlight.Horizontal(arrivalSite-a.GlobalPosition()).normalized);
'@
Replace-HeavyLiftProbeText 'if(d<=600f&&at600<0)at600=h;' @'
lateral=Mathf.Max(lateral,Mathf.Abs(Vector3.Dot(a.GlobalPosition()-arrivalSite,arrivalRight)));
        if(d<=600f&&at600<0)at600=h;
'@
Replace-HeavyLiftProbeText 'touchdown=d;' 'touchdown=d;elapsed=Time.time-departure;'
Replace-HeavyLiftProbeText '{"coordinated",CoordinatedArrival()}' '{"coordinated",CoordinatedArrival()},{"seconds",elapsed},{"offset",lateral},{"straight",elapsed>0f&&lateral<30f}'
# Independently exercise a stock authored delivery without using or modifying
# the pickup catalogue. Step 116 still requests the original empty aircraft.
Replace-HeavyLiftProbeText 'case 116:' @'
case 119:
                if(!host||mixed||relief)throw new InvalidOperationException("Expected private host delivery");
                SpawnRelief();break;
            case 116:
'@
Replace-HeavyLiftProbeText 'var load=new Loadout(Enumerable.Repeat(Loadout.Mount.Empty,sets.Length).ToList());' @'
var load=new Loadout(Enumerable.Repeat(Loadout.Mount.Empty,sets.Length).ToList());
        if(action==119)
        {
            var cargo=Catalog.MountFor(Array.FindIndex(Catalog.Specs,s=>s.Key=="RIFLE_SQUAD"),false);
            int slot=Array.FindIndex(sets,set=>set.weaponOptions!=null&&set.weaponOptions.Contains(cargo));
            if(slot<0)throw new InvalidOperationException("No rifle squad hardpoint");
            load.WeaponSlots()[slot]=cargo;
        }
'@
Replace-HeavyLiftProbeText 'try{Observe();}' 'try{Observe();if(action==119)ObserveDelivery();}'
Replace-HeavyLiftProbeText 'bool listed=player.HQ.factionUnits.Contains(a.persistentID);' @'
CaptureAirframe(a);
        bool listed=player.HQ.factionUnits.Contains(a.persistentID);
'@
Replace-HeavyLiftProbeText 'if(!host||action!=13||!a||!a.rb||a.Player||touchdown>=0)return;' 'if(!host||(action!=13&&action!=119)||!a||!a.rb||a.Player||touchdown>=0)return;'
Replace-HeavyLiftProbeText 'void InspectRelief()' @'
bool orderIssued;
    string heavyEvidence="";
    void CaptureAirframe(Aircraft a)
    {
        if(heavyEvidence.Length!=0||!a||!a.definition||!a.autopilot||!team||a.weaponStations==null)return;
        var pilot=a.pilots?.FirstOrDefault(p=>p);
        heavyEvidence=$"{a.definition.jsonKey} autopilot={a.autopilot.GetType().Name} pilot={pilot?.currentState?.GetType().Name} "+
            $"helo={a.autopilot is AutopilotHelo} filter={a.GetControlsFilter()?.GetType().Name} fixedWing={AIAircraftPolicy.FixedWing(a)} "+
            $"hq={a.NetworkHQ==player.HQ} landed={a.IsLanded()} supports={Transport.Supported(a.definition)} "+
            $"compatible={CompactAirTransport.Usable(a,team.Spec)} release={AIAircraftPolicy.AllowsRelease(a)} clear={AIAircraftPolicy.CanApproach(a)} "+
            $"pickup={DoorRouting.Mask(a,DoorOperation.Pickup)} ground={DoorRouting.Mask(a,DoorOperation.Ground)} "+
            $"stations={a.weaponStations.Count} fresh={Transport.Fresh(a).Length} capacity={Transport.Capacity(a)} "+
            $"room={AircraftBoardingOrder.HasSeats(team,a)} seat={(action==116?Transport.ReturnSeat(a,team):-1)}";
        Logger.LogInfo("VL-49 setup "+heavyEvidence);
    }
    void ObserveDelivery()
    {
        if(!relief||relief.disabled)throw new InvalidOperationException("Lost the AI Tarantula");
        if(Time.time<reliefAt)return;
        CaptureAirframe(relief);
        if(!orderIssued)
        {
            if(Transport.Fresh(relief).Length!=1)return;
            for(int i=0;i<5;i++)
            {
                var guess=new GlobalPosition(27899,139,-19355-i*28).ToLocalPosition();
                if(!AIAircraftPolicy.TryLandSurface(guess,relief,out var mark)||
                    !AIAircraftPolicy.GroundFootprint(relief,mark))continue;
                AircraftLandingZones.AttachSpawnOrder(relief,new AircraftLandingZones.Order{
                    Point=mark.ToGlobalPosition(),Mode=EditorInsertion.Ground});
                AIAircraftPolicy.RefreshAuthoredOrder(relief);
                orderIssued=true;
                break;
            }
            if(!orderIssued)throw new InvalidOperationException("No safe delivery footprint");
        }
        if(VcsAirPolicy.Trip(relief,out var trip,out _,out _)&&trip.Authored)
            SampleArrival(relief);
    }
    void InspectRelief()
'@
Replace-HeavyLiftProbeText '{"straight",elapsed>0f&&lateral<30f}' '{"straight",elapsed>0f&&lateral<30f},{"insertion",orderIssued&&trackingArrival},{"landed",elapsed>0f},{"sampled",heavyEvidence.Length>0},{"airframe",heavyEvidence}'
$source=$source.Replace("mission's AI Ibis","AI Tarantula").Replace('authored Ibis','requested Tarantula')
if($CheckOnly){
    . "$PSScriptRoot/../../Build-Addon.ps1" -GamePath $GamePath -CheckOnly
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@($refs+$compile.ToMetadataReference())
}else{
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
    Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
    . "$PSScriptRoot/../../Reference.ps1"
    $refs=[Microsoft.CodeAnalysis.MetadataReference[]]@(
        foreach($file in Get-ChildItem -LiteralPath "$GamePath/NuclearOption_Data/Managed" -Filter '*.dll'){
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($file.FullName)
        }
        foreach($name in 'BepInEx.dll','0Harmony.dll'){
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$GamePath/BepInEx/core/$name")
        }
        New-InfantryReference $GamePath "$PSScriptRoot/../../Build/Expansion/NOInfantry.dll"
        [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile("$PSScriptRoot/../../Build/Expansion/VCSInfantry.dll")
    )
}
$trees=[Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$PSScriptRoot/../../Source/AssemblyInfo.cs"))
)
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithDeterministic($true)
$compile=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('VcsPeerTest',$trees,$refs,$options)
$stream=[IO.MemoryStream]::new()
try{
    $result=$compile.Emit($stream)
    $result.Diagnostics|Where-Object Severity -eq Error|ForEach-Object{$_.ToString()}
    if(!$result.Success){throw 'HeavyLift probe compile failed'}
    if($CheckOnly){Write-Output 'HeavyLift probe compile passed';return}
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot/Probe")
    [IO.File]::WriteAllBytes("$PSScriptRoot/Probe/VcsPeerTest.dll",$stream.ToArray())
    Write-Output "Built $PSScriptRoot/Probe/VcsPeerTest.dll"
}finally{$stream.Dispose()}
