#Requires -Version 7.0
# Compile the production order handlers in memory. Unity supplies the vector
# math. The fixture models the command cache, clocks and message delivery, so
# this test needs no scene, local installation changes or network session.
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$SourcePath=(Join-Path $PSScriptRoot '../../Source')
)
$ErrorActionPreference='Stop'
$core=Join-Path $GamePath 'NuclearOption_Data\Managed\UnityEngine.CoreModule.dll'
[void][Reflection.Assembly]::LoadFrom($core)
$source=(Get-Item -LiteralPath $SourcePath).FullName
$namespace='OrderChecks'+[Guid]::NewGuid().ToString('N')
$code=@"
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Result=$namespace.MapOrderReceipt.Result;
using D=$namespace.VcsDeployment;
namespace $namespace {
"@
foreach($name in 'Platoon','PlatoonCommands','PlatoonFire','InfantryPlatoon','NativePlatoon','FormationDrive','Follow','FollowTempo','TacticalRules','Formation','Orders','Deployment','Link','CommandOrders','View') {
    $file=Join-Path $source "$name.cs"
    $tree=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file))
    $members=$tree.GetRoot().Members[0].Members
    if(!$members.Count){throw "No production declarations found in $file"}
    if($name -in 'Formation','Orders','Deployment','NativePlatoon','Link','CommandOrders','View'){
        $type=$members[0]
        if($name -eq 'NativePlatoon'){
            # Use the actual passenger roster, handoff and expanded order checks.
            # The scene hooks that discover native cargo are outside this fixture.
            $type=$members|Where-Object {$_.Identifier.ValueText -eq 'VcsDeployment'}
            $code+="internal static partial class VcsDeployment {"
            $keys='WingLimit','CabinFlag','Rail','AirStick','ExtendedOrder','sticks','nextStick','onboardKey','onboard',
                'Aboard','Alive','MemberPresent','CabinReport','CabinUpdate','AboardRows','AttachReleased','CabinTick'
        }elseif($name -eq 'View'){
            $code+="internal static partial class VcsView {"
            $keys='LostAircraftContext'
        }elseif($name -eq 'CommandOrders'){
            $code+="internal static partial class VcsCommand {"
            $keys='FromWheel'
        }elseif($name -eq 'Deployment'){
            $code+="internal static partial class VcsDeployment {"
            $keys='Limit','CanBuy','Receive','Tick'
        }elseif($name -eq 'Link'){
            $code+="internal static partial class VcsLink {"
            $keys='CanEnter'
        }elseif($name -eq 'Formation'){
            $code+="internal static partial class VcsDeployment {"
            $keys='deployed','ResolveAt','ResolveId','MapUnit','AddElement','Toggle'
            # Roster-only helpers can be split out of the input handler.
            $declared=@($members[0].Members | ForEach-Object {$_.Identifier.ValueText})
            foreach($helper in 'RemoveElement','ContainsUnit'){
                if($helper -in $declared){$keys+=$helper}
            }
        }else{
            $code+="internal static partial class VcsOrders {"
            $keys='Send','Forget','Receipt'
        }
        foreach($key in $keys){
            # A field declaration can contain several constants, e.g. WingLimit and OrderLimit.
            $found=@($type.Members | Where-Object {
                $_.Identifier.ValueText -eq $key -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $key -in $_.Declaration.Variables.Identifier.ValueText)
            })
            if($found.Count -ne 1){throw "Missing or ambiguous $key in $file"}
            $code+=$found[0].ToFullString()
        }
        $code+='}'
    } else {
        foreach($member in $members){$code+=$member.ToFullString()}
    }
}
$code+=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '../Follow/PaceFixtures.cs'))
$code+=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'FireChecks.cs'))
$code+=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'OrderChecks.cs'))
$code+=[IO.File]::ReadAllText((Join-Path $PSScriptRoot 'CommandChecks.cs'))+'}'
$refs=@($core)+@(Get-ChildItem "$PSHOME/ref" -Filter '*.dll'|ForEach-Object {$_.FullName})
$types=Add-Type -TypeDefinition $code -ReferencedAssemblies $refs -PassThru -IgnoreWarnings -WarningAction SilentlyContinue
$probe=$types|Where-Object Name -eq OrderChecks
$probe::Run()
