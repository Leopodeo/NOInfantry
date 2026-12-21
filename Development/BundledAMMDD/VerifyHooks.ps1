param([string]$GamePath)
$ErrorActionPreference='Stop'
Add-Type -Path (Join-Path $GamePath 'BepInEx\core\Mono.Cecil.dll')
$a=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $GamePath 'NuclearOption_Data\Managed\Assembly-CSharp.dll'))
try {
    function FindMethod($type,$name,$count) {
        $t=$a.MainModule.GetType($type)
        $methods=@($t.Methods|Where-Object {$_.Name -ceq $name -and $_.Parameters.Count -eq $count})
        if($methods.Count -ne 1){throw "Missing or ambiguous native entry point: $type.$name"}
        $methods[0]
    }
    function Calls($method,$part) {
        @($method.Body.Instructions|Where-Object {$_.Operand -and $_.Operand.ToString().Contains($part)}).Count -gt 0
    }
    $key='NuclearOption.SavedMission.MissionKey'
    $picker=FindMethod 'MissionPicker' 'SelectMission' 1
    $confirm=FindMethod 'MissionPicker' 'ConfirmPressed' 0
    $hide=FindMethod 'MissionPicker' 'HidePicker' 0
    if(!(Calls $confirm '::OnMissionConfirmed') -or !(Calls $hide 'GameObject::SetActive')) {throw 'Mission picker modal lock anchors changed.'}
    'Verified mission picker selection, confirmation and close entry points.'
    $pickerFields=$a.MainModule.GetType('MissionPicker').Fields
    foreach($field in @('confirmButton','closeFailed','missionDescription','confirmText','failedOverlay')) {
       if(!($pickerFields | Where-Object Name -ceq $field)){throw "Missing native installer style anchor: MissionPicker.$field"}
    }
    'Verified native installer button, text and modal style anchors.'
    $editor=FindMethod 'NuclearOption.MissionEditorScripts.MissionEditorLoadMenuV2' 'LoadMission' 1
    $upload=FindMethod 'NuclearOption.ModScripts.Impl.MissionMod' 'GetUploadFiles' 2
    $stage=FindMethod 'NuclearOption.ModScripts.WorkshopUploadItem' 'CreateStaging' 0
    $local=FindMethod 'NuclearOption.SavedMission.MissionGroup/UserGroup' 'TryGetFilePath' 2
    $workshop=FindMethod 'NuclearOption.SavedMission.MissionGroup/WorkshopGroup' 'TryGetFilePath' 2
    foreach($m in @($picker,$editor)) {
        if($m.Parameters[0].ParameterType.FullName -cne $key -or !(Calls $m 'MissionKey::TryLoad(')) {
            throw "Unexpected mission entry point $m"
        }
    }
    if($upload.Parameters[0].ParameterType.FullName -cne 'System.Collections.Generic.List`1<System.String>' -or
       $upload.Parameters[1].ParameterType.FullName -cne 'NuclearOption.ModScripts.WorkshopUploadItem' -or
       !(Calls $upload '::Add(!0)') -or !(Calls $stage 'GetUploadFiles(') -or !(Calls $stage 'WorkshopStaging::CopyFile(')) {
        throw 'Workshop staging no longer uses the expected file list'
    }
    if(!(Calls $local 'UserGroup::GetJsonPath(') -or !(Calls $workshop 'MissionKey::Key')) {
        throw 'Mission paths no longer resolve as expected'
    }
    $promote=FindMethod 'NuclearOption.SavedMission.EditorMissionGroup' 'CreateUserKey' 1
    if(!$promote.IsPublic -or !$promote.IsStatic -or !(Calls $promote 'MissionGroup::get_User()') -or !(Calls $promote 'MissionKey::Name')){
        throw 'Editor-to-main mission key does not match the game save system'
    }
    $params=FindMethod 'NuclearOption.MissionEditorScripts.MissionSettingTabManager' 'OpenParameters' 0
    if(!(Calls $params '::parametersTab') -or !(Calls $params '::SetActive')) {throw 'Mission Parameters no longer uses the expected tab.'}
    $parametersTab=$a.MainModule.GetType('NuclearOption.MissionEditorScripts.MissionSettingsTab')
    if(!($parametersTab.Fields | ? Name -eq 'summaryInput') -or !($parametersTab.Fields | ? Name -eq 'setCameraFromCurrentButton')){throw 'Parameters anchors missing'}
    'Verified Mission Parameters button anchor against installed game assembly.'
    'Verified picker, editor, Workshop upload staging, and mission path API against game assembly.'
    # Audit the deserialization fallback and all reflected member contracts used by the installer.
    $load=FindMethod 'NuclearOption.SavedMission.MissionSaveLoad' 'TryReadJson' 4
    $signature=@($load.Parameters|ForEach-Object {$_.ParameterType.FullName}) -join '|'
    if(!$load.IsStatic -or $load.ReturnType.FullName -cne 'System.Boolean' -or $signature -cne 'NuclearOption.SavedMission.MissionKey|System.String|NuclearOption.SavedMission.Mission&|System.String&'){throw "Unexpected deserialization fallback: $load"}
    function AssertField($type,$name,$expected) {
        $members=@($a.MainModule.GetType($type).Fields|Where-Object Name -ceq $name)
        if($members.Count -ne 1 -or $members[0].FieldType.FullName -cne $expected){throw "Reflection field missing/changed: $type.$name ($expected)"}
    }
    AssertField 'MissionPicker' 'confirmButton' 'UnityEngine.UI.Button'
    AssertField 'MissionPicker' 'closeFailed' 'UnityEngine.UI.Button'
    AssertField 'MissionPicker' 'missionDescription' 'TMPro.TextMeshProUGUI'
    AssertField 'MissionPicker' 'confirmText' 'TMPro.TextMeshProUGUI'
    AssertField 'MissionPicker' 'failedOverlay' 'UnityEngine.GameObject'
    AssertField 'SinglePlayerMenu' 'picker' 'MissionPicker'
    AssertField 'NuclearOption.ModScripts.WorkshopUploadItem' 'Folder' 'System.String'
    AssertField 'NuclearOption.ModScripts.WorkshopUploadItem' 'DisplayName' 'System.String'
    AssertField 'NuclearOption.MissionEditorScripts.MissionSettingTabManager' 'parametersTab' 'NuclearOption.MissionEditorScripts.MissionSettingsTab'
    AssertField 'NuclearOption.MissionEditorScripts.MissionSettingsTab' 'summaryInput' 'TMPro.TMP_InputField'
    AssertField 'NuclearOption.MissionEditorScripts.MissionSettingsTab' 'setCameraFromCurrentButton' 'UnityEngine.UI.Button'
    $state=$a.MainModule.GetType('MainMenu').Properties|Where-Object Name -ceq State
    $loaded=$a.MainModule.GetType('MainMenu/LoadingState').Fields|Where-Object Name -ceq Loaded
    if(!$state.GetMethod.IsStatic -or $state.PropertyType.FullName -cne 'MainMenu/LoadingState' -or $loaded.Constant -ne 2){throw 'Menu loaded state changed.'}
    'Verified deserialization fallback, 11 reflected field types and main-menu Loaded=2.'
} finally {$a.Dispose()}
