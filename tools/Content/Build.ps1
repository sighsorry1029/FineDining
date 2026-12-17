# Regenerate the standalone content. Normal plugin builds consume the checked-in bundle.
[CmdletBinding()]
param(
    [string]$Project = "$env:LOCALAPPDATA\FineDining\Unity6000.0.85f2",
    [string]$Template = "$HOME\Documents\vunity\ValheimTemplate",
    [string]$Reference = "$HOME\Documents\vunity\Valheim-1.0.32-b27032906",
    [string]$Managed = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim\valheim_Data\Managed',
    [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.0.85f2\Editor\Unity.exe',
    [string]$Blender = 'C:\Program Files\Blender Foundation\Blender 5.3\blender.exe',
    [switch]$ModelOnly,
    [switch]$ReuseModel,
    [switch]$PrepareOnly
)
$ErrorActionPreference = 'Stop'
$Project = [IO.Path]::GetFullPath($Project)
$Template = [IO.Path]::GetFullPath($Template)
if (!(Test-Path -LiteralPath $Project)) {
    New-Item -ItemType Directory -Path $Project | Out-Null
    foreach ($folder in 'Assets','Packages','ProjectSettings') {
        Copy-Item -LiteralPath "$Template\$folder" -Destination $Project -Recurse
    }
    Set-Content -LiteralPath "$Project\.finedining" -Value '1.0.32' -Encoding ascii
}
if (!(Test-Path -LiteralPath "$Project\.finedining") -or
    !(Select-String -LiteralPath "$Project\ProjectSettings\ProjectVersion.txt" -Pattern '^m_EditorVersion: 6000\.0\.85f2$')) {
    throw 'Expected a FineDining Unity 6000.0.85f2 working project.'
}
$lock = "$Project\Temp\UnityLockfile"
if (Test-Path -LiteralPath $lock) {
    try { [IO.File]::Open($lock, 'Open', 'Read', 'None').Dispose() }
    catch { throw "Unity project in use: $Project" }
}
$lease = [IO.File]::Open("$Project\.build-lock", 'OpenOrCreate', 'Write', 'None')
try {
    $source = "$Project\Art"
    $target = "$Project\Assets\FineDining"
    New-Item -ItemType Directory -Path "$target\Editor",$source -Force | Out-Null
    $editorRefs = "$Project\Assets\_Template\Assemblies"
    foreach ($assembly in 'assembly_valheim','assembly_utils','assembly_guiutils') {
        if ((Get-FileHash -LiteralPath "$Managed\$assembly.dll").Hash -ne
            (Get-FileHash -LiteralPath "$editorRefs\$assembly.dll").Hash) {
            throw "Use a matching original game assembly in the local project: $assembly.dll"
        }
    }
    if (!$PrepareOnly -and !$ReuseModel) {
        $arguments = @('--background','--factory-startup','--python-exit-code','1','--python',
            ('"{0}\Model.py"' -f $PSScriptRoot),'--',('"{0}"' -f $source),
            ('"{0}\Assets\Mesh\ironchest.asset"' -f $Reference))
        $proc = Start-Process -FilePath $Blender -WindowStyle Hidden -PassThru -ArgumentList $arguments -RedirectStandardOutput "$source\model.log" -RedirectStandardError "$source\errors.log"
        $proc.WaitForExit()
        if ($proc.ExitCode) { throw "Blender failed. See $source\model.log and errors.log" }
        Write-Output "Models and icons in $source"
    }
    if ($ModelOnly) { return }
    $arguments = @('-batchmode','-nographics','-quit','-disable-assembly-updater','-projectPath',('"{0}"' -f $Project),'-logFile',('"{0}\unity.log"' -f $source))
    if (!$PrepareOnly) {
        foreach ($name in 'Icebox','RottenProduce','RottenFood') {
            Copy-Item -LiteralPath "$source\$name.fbx","$source\$name.png","$source\$name-Icon.png" -Destination $target
        }
        Copy-Item -LiteralPath "$PSScriptRoot\BuildContent.cs","$PSScriptRoot\FineDining.Content.Editor.asmdef" -Destination "$target\Editor"
        Copy-Item -LiteralPath "$PSScriptRoot\ColdStore.shader","$PSScriptRoot\Snow.shader","$PSScriptRoot\Glint.shader","$PSScriptRoot\ColdMist.shader" -Destination $target
        $arguments += @('-executeMethod','BuildContent.Run')
    }
    $proc = Start-Process -FilePath $Unity -WindowStyle Hidden -PassThru -ArgumentList $arguments
    $proc.WaitForExit()
    if ($proc.ExitCode) { throw "Unity failed. See $source\unity.log" }
    if ($PrepareOnly) { return }
    $bundle = "$Project\Output\fd_content"
    if (!(Test-Path -LiteralPath $bundle -PathType Leaf) -or
        !(Select-String -LiteralPath "$source\unity.log" -SimpleMatch 'Verified FineDining content')) {
        throw "Bundle verification failed. See $source\unity.log"
    }
    $dest = New-Item -ItemType Directory -Path "$PSScriptRoot\..\..\assets" -Force
    Copy-Item -LiteralPath $bundle -Destination $dest.FullName -Force
    Get-FileHash -LiteralPath "$($dest.FullName)\fd_content" -Algorithm SHA256
}
finally { $lease.Dispose() }
