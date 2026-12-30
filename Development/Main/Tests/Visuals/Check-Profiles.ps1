#Requires -Version 7.0
# Inspect the actual staged binaries and mission, without loading Unity or writing game files.
param(
    [string]$GamePath='C:\Program Files (x86)\Steam\steamapps\common\Nuclear Option',
    [string]$ExpansionPath="$PSScriptRoot/../../Build/Expansion"
)
$ErrorActionPreference='Stop'
Add-Type -Path "$GamePath/BepInEx/core/Mono.Cecil.dll"
function Read-ConstInteger($Op) {
    switch -Regex ($Op.OpCode.Name) {
        '^ldc\.i4\.([0-8])$' { return [int]$Matches[1] }
        '^ldc\.i4(\.s)?$'    { return [int]$Op.Operand }
        default { throw "Expected an integer instruction, received $Op" }
    }
}
function Read-Table($Type,$Name) {
    $ins=($Type.Methods | Where-Object Name -eq '.cctor').Body.Instructions
    $store=$ins | Where-Object { $_.OpCode.Name -eq 'stsfld' -and $_.Operand.Name -eq $Name }
    $bytes=$store.Previous.Previous.Operand.InitialValue
    if(!$bytes -or $bytes.Length%4){ throw "No int array in $($Type.Name).$Name" }
    for($i=0;$i -lt $bytes.Length;$i+=4) { [BitConverter]::ToInt32($bytes,$i) }
}
function Read-MethodStrings($Assembly,[string]$Class,[string]$Method) {
    $type=$Assembly.MainModule.GetType("NOInfantry.Squads.$Class")
    $body=($type.Methods | Where-Object Name -ceq $Method).Body
    if(!$body){ throw "No method in $Class.$Method" }
    $body.Instructions | Where-Object { $_.OpCode.Name -eq 'ldstr' } | ForEach-Object Operand
}
$base=(Resolve-Path -LiteralPath $ExpansionPath).Path
$core=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$base/NOInfantry.dll")
try {
    $addon=[Mono.Cecil.AssemblyDefinition]::ReadAssembly("$base/VCSInfantry.dll")
    if(Test-Path -LiteralPath "$base/VcsPeerTest.dll"){ throw 'The test probe must stay outside the release folder.' }
    $roles=@($core.MainModule.GetType('NOInfantry.Squads.Role').Fields | Where-Object IsLiteral)
    $catalog=$core.MainModule.GetType('NOInfantry.Squads.Catalog')
    $ins=($catalog.Methods | Where-Object Name -eq '.cctor').Body.Instructions
    $constructors=@($ins | Where-Object { $_.OpCode.Name -eq 'newobj' -and $_.Operand.DeclaringType.Name -eq 'TeamSpec' })
    $keys=@{}
    foreach($instr in $constructors) {
        $op=$instr.Previous
        while($op -and $op.OpCode.Name -ne 'newarr') { $op=$op.Previous }
        if($op.Operand.Name -ne 'Role'){ throw "Unexpected profile construction at $instr" }
        $keyOp=$op.Previous.Previous.Previous.Previous
        $key=[string]$keyOp.Operand
        if(!$key -or $keys.ContainsKey($key)){ throw "Missing or duplicate team key '$key'" }
        $index=Read-ConstInteger $keyOp.Previous
        if($index -ne $keys.Count){ throw "Out-of-order team index for $key" }
        $keys[$key]=$index
        if(!$key.StartsWith('SOLO_')){ continue }
        if((Read-ConstInteger $op.Previous) -ne 1){ throw "$key must contain one soldier" }
        $value=if($instr.Previous.OpCode.Name -eq 'newarr'){0}else{Read-ConstInteger $instr.Previous.Previous}
        $role=$roles | Where-Object { $_.Constant -eq $value }
        if(!$role -or "SOLO_$($role.Name.ToUpperInvariant())" -cne $key){ throw "Unexpected role $value in $key" }
    }
    foreach($role in $roles) {
        $expected="SOLO_$($role.Name.ToUpperInvariant())"
        if(!$keys.ContainsKey($expected)){ throw "Deployment profile missing for $expected" }
    }
    foreach($table in 'Economy.Prices','CombatBalance.Prices','CombatBalance.Draft051Prices') {
        $type,$field=$table.Split('.')
        $prices=@(Read-Table $core.MainModule.GetType("NOInfantry.Squads.$type") $field)
        if($prices.Count -ne $keys.Count -or @($prices | Where-Object { $_ -le 0 }).Count){throw "Check prices in $table"}
    }
    $rows=@(Read-Table $core.MainModule.GetType('NOInfantry.Squads.CargoRosterOrder') 'Indices')
    if(($rows | Sort-Object -Unique).Count -ne $rows.Count){throw 'Duplicate cargo row'}
    foreach($index in $rows) {
        if($index -lt 0 -or $index -ge $keys.Count){ throw "Invalid cargo row $index" }
    }
    if($keys['FIELD_SPOTTER'] -notin $rows){throw 'Field spotters missing from cargo screen'}
    $coreKeys=Read-MethodStrings $core PrecisionWeapons Twenty
    $addonKeys=Read-MethodStrings $addon VcsVisualMotion Heavy
    foreach($key in 'SNIPER_TEAM','SOLO_SNIPER') {
        if(!$keys.ContainsKey($key) -or $key -cnotin $coreKeys -or $key -cnotin $addonKeys){ throw "Heavy profile mismatch for $key" }
    }
    foreach($category in 'Visuals','StationControls') {
        $scenario=Get-Content -LiteralPath "$PSScriptRoot/$category.scenario.jsonc" -Raw | ConvertFrom-Json
        $mission=Get-Content -LiteralPath "$PSScriptRoot/$($scenario.mission)" -Raw | ConvertFrom-Json
        $selected=@($scenario.steps | Where-Object { $_.wait.path -eq 'mods.leo.vcs.visuals.selected' } | ForEach-Object { $_.wait.eq })
        foreach($key in $selected) {
            if(!$keys.ContainsKey($key) -or "LEO_INF_$key" -cnotin $mission.vehicles.type){throw "Missing test subject $key"}
        }
        $captures=@($scenario.steps | Where-Object screenshot | ForEach-Object { $_.screenshot.name })
        if($selected.Count -ne 3 -or @($captures | Sort-Object -Unique).Count -ne 8) { throw "Incomplete $category scenario." }
        foreach($key in 'F8','F9') {
            if(@($scenario.steps | Where-Object { $_.input.key -eq $key }).Count -ne $selected.Count){ throw "Check $key event count" }
        }
        Write-Output "PASS  $category selects $($selected.Count) mission subjects and captures $($captures.Count) views."
    }
    Write-Output "PASS  $($keys.Count) native profiles, $($roles.Count) solo roles, three price tables, $($rows.Count) cargo rows."
    Write-Output "PASS  Team and solo 20 mm keys match in both binaries."
    Write-Output "Offline checks only. No game launched."
} finally {
    if($addon){$addon.Dispose()}
    $core.Dispose()
}
