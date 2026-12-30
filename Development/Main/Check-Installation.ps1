#Requires -Version 7.0
<#
.SYNOPSIS
  Report the BattleSpace/NOInfantry pair and local model files without starting the game.
.DESCRIPTION
  Compares installed files by content. Does not install, execute or modify plug-ins.
  Run on each PC before a multiplayer game and compare the reported versions and
  hashes. A match does not guarantee that another mod or a setting hasn't affected
  loading at runtime. Run this script outside BepInEx in a fresh pwsh process.
#>
[CmdletBinding()]
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$PluginPath=(Join-Path $GamePath 'BepInEx/plugins')
)
$ErrorActionPreference='Stop'
$root=(Get-Item -LiteralPath $PluginPath).FullName
$meta=Join-Path $GamePath 'BepInEx/core/Mono.Cecil.dll'
if(!(Test-Path -LiteralPath $meta -PathType Leaf)){throw 'Cannot find BepInEx/core/Mono.Cecil.dll in the specified game.'}
Add-Type -LiteralPath $meta
$report=[System.Collections.Generic.List[string]]::new()
$issues=[System.Collections.Generic.List[string]]::new()
function Show-VcsPairFile($title,$path){
    $hash=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    $report.Add("$title  $hash")
    return $hash
}
function Get-VcsRelativeName($path){
    return [IO.Path]::GetRelativePath($root,$path)
}
$plugins=[System.Collections.Generic.List[object]]::new()
$guids=@('leo.vcs.infantry','leo.no.infantry','com.nikkorap.blueprinter')
foreach($file in Get-ChildItem -LiteralPath $root -File -Filter '*.dll' -Recurse -Force){
    $asm=$null
    try {
        # Read attributes, even in a renamed copy. Do not load its game code.
        $asm=[Mono.Cecil.AssemblyDefinition]::ReadAssembly($file.FullName)
        foreach($type in $asm.MainModule.Types){
            if(!$type.HasCustomAttributes){ continue }
            foreach($attr in $type.CustomAttributes){
                if($attr.AttributeType.FullName -ne 'BepInEx.BepInPlugin'){continue}
                $key=[string]$attr.ConstructorArguments[0].Value
                if($key -notin $guids){continue}
                $art=($type.Fields|Where-Object Name -eq 'VisualsVersion'|Select-Object -First 1).Constant
                $plugins.Add([pscustomobject]@{
                    Key=$key
                    Version=[string]$attr.ConstructorArguments[2].Value
                    File=$file
                    Visuals=[string]$art
                })
            }
        }
    } catch [System.BadImageFormatException] {
        # BepInEx plugin directories can also contain native support libraries.
        if($file.Name -in 'VCSInfantry.dll','NOInfantry.BattleSpace.dll','NOInfantry.dll','Blueprinter.dll'){
            $issues.Add("Unreadable assembly $(Get-VcsRelativeName $file.FullName)")
        }
    } catch {
        $issues.Add("Unable to inspect $(Get-VcsRelativeName $file.FullName)")
    } finally { if($asm){$asm.Dispose()} }
}
$labels=@('NOInfantry: BattleSpace','NOInfantry','Blueprinter')
for($i=0;$i -lt $guids.Length;$i++){
    $found=@($plugins|Where-Object Key -eq $guids[$i])
    if(!$found.Count -and $i -lt 2){$issues.Add("Missing $($labels[$i]) plug-in")}
    if($found.Count -gt 1){$issues.Add("Found $($found.Count) copies of $($labels[$i]). Keep one active copy.")}
    foreach($row in $found){
        $path=$row.File.FullName
        $digest=Show-VcsPairFile "$($labels[$i]) $($row.Version)" $path
        if($found.Count -gt 1){$report.Add("    $(Get-VcsRelativeName $path)")}
        if($i -eq 0){
            $sums=Join-Path $PSScriptRoot 'SHA256SUMS.txt'
            if(Test-Path -LiteralPath $sums -PathType Leaf){
                $published=@(Get-Content -LiteralPath $sums|Where-Object {$_ -match '^[A-Fa-f0-9]{64}\s+NOInfantry\.BattleSpace\.dll$'})
                if($published.Count -eq 1 -and $published[0].Substring(0,64) -ne $digest){
                    $issues.Add('The active BattleSpace file differs from the DLL listed with this guide. Check intended versions on both PCs.')
                }
            }
        }
    }
}
foreach($entry in $plugins|Where-Object Key -eq 'leo.no.infantry'){
    if($entry.Visuals -notmatch '^\d+(\.\d+){1,3}$'){
        $issues.Add('Could not identify the expected model pack from the core. Check your core version.')
        continue
    }
    $folder=$entry.File.DirectoryName
    $stem="NOInfantryVisuals_$($entry.Visuals)"
    $pack=Join-Path $folder "$stem.nobp"
    $bundle=Join-Path $folder "$stem.bundle"
    $artHash=$null
    if((Test-Path -LiteralPath $pack -PathType Leaf) -and $plugins.Key -contains 'com.nikkorap.blueprinter'){
        $artHash=Show-VcsPairFile "$stem.nobp" $pack
        $packs=@(Get-ChildItem -LiteralPath $root -Filter "$stem.nobp" -Recurse -File)
        if($packs.Count -gt 1){
            $issues.Add("Duplicate $stem.nobp packs in plugins. Mixed files can prevent the model cache loading.")
            foreach($item in $packs){$report.Add("    $(Get-VcsRelativeName $item.FullName)")}
        }
    } elseif(Test-Path -LiteralPath $bundle -PathType Leaf){
        $null=Show-VcsPairFile "$stem.bundle" $bundle
    } elseif(Test-Path -LiteralPath $pack -PathType Leaf){
        $issues.Add('The model pack is present but Blueprinter was not found. The core can fall back to older models.')
    } else {
        $issues.Add("No $stem.nobp or $stem.bundle beside NOInfantry.dll. Copy the core assets as well as the DLL.")
    }
    $cache=Join-Path $folder 'VisualBake_0.9.10'
    $path=Join-Path $cache 'index.json'
    if(!$artHash -or !(Test-Path -LiteralPath $path -PathType Leaf)){
        $report.Add('No indexed visual cache for this pack. Fresh model preparation may take longer.')
        continue
    }
    if((Get-Item -LiteralPath $cache).LinkType -or (Get-Item -LiteralPath $path).LinkType){
        $report.Add('Optional linked cache skipped.')
        continue
    }
    $index=Get-Content -LiteralPath $path -Raw|ConvertFrom-Json
    if($index.format -ne 'NOINF0910-ART1' -or $index.source_pack_sha256 -ne $artHash){
        $issues.Add('The optional visual cache does not match the active model pack. Check the original core package.')
        continue
    }
    $n=0
    foreach($row in $index.entries){
        if($row.file -notmatch '^[a-zA-Z0-9_-]+\.bin\.gz$' -or $row.sha256 -notmatch '^[0-9a-f]{64}$'){
            $issues.Add('Unexpected cache entry name or checksum.');continue
        }
        $item=Join-Path $cache $row.file
        if(!(Test-Path -LiteralPath $item -PathType Leaf) -or (Get-Item -LiteralPath $item).LinkType -or
           (Get-FileHash -LiteralPath $item -Algorithm SHA256).Hash -ne $row.sha256){
            $issues.Add("Missing or different cache file $($row.file)");continue
        }
        $n++
    }
    $null=Show-VcsPairFile "Visual cache index ($n of $(@($index.entries).Count) files matched)" $path
}
Write-Output 'NOInfantry: BattleSpace multiplayer file comparison     SHA-256'
$report | Write-Output
if($issues.Count){
    foreach($issue in $issues){Write-Warning $issue}
    throw "$($issues.Count) file checks need attention. No files have been changed."
}
Write-Output 'PASS  One BattleSpace and one NOInfantry installation, with matching local model inputs. Compare the hashes between players.'
