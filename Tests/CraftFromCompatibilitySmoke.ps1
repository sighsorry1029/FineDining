#requires -Version 7.0
#requires -PSEdition Core
param(
    [string] $AssemblyPath = "$(Split-Path -Parent $PSScriptRoot)/bin/Debug/FineDining.dll",
    [string] $GamePath = 'C:/Program Files (x86)/Steam/steamapps/common/Valheim'
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $GamePath 'valheim_Data/Managed'
$core = Join-Path $GamePath 'BepInEx/core'
# Match the existing desktop IL smoke test. Production still uses the game's Harmony.
$testDependencies = @(
    'harmonyx/2.16.0', 'monomod.runtimedetour/25.3.3', 'monomod.utils/25.0.11',
    'monomod.core/1.3.3', 'monomod.backports/1.1.2', 'monomod.ilhelpers/1.1.0', 'mono.cecil/0.11.6'
) | ForEach-Object { "$env:USERPROFILE/.nuget/packages/$_/lib/netstandard2.0" }
[AppDomain]::CurrentDomain.add_AssemblyResolve({
    param($sender, $eventArgs)
    $file = ([Reflection.AssemblyName]$eventArgs.Name).Name + '.dll'
    foreach ($directory in ($testDependencies + @($managed, $core, (Split-Path $AssemblyPath -Parent)))) {
        $path = Join-Path $directory $file
        if (Test-Path -LiteralPath $path) { return [Reflection.Assembly]::UnsafeLoadFrom($path) }
    }
    return $null
})
$game = [Reflection.Assembly]::UnsafeLoadFrom((Join-Path $managed 'assembly_valheim.dll'))
$null = [Reflection.Assembly]::UnsafeLoadFrom((Join-Path $testDependencies[0] '0Harmony.dll'))
$bep = [Reflection.Assembly]::UnsafeLoadFrom((Join-Path $core 'BepInEx.dll'))
$binding = [Reflection.BindingFlags]'Static,Public,NonPublic'
$bep.GetType('BepInEx.Paths').GetMethod('SetExecutablePath', $binding).Invoke($null, [object[]]@(
    [string](Join-Path ([IO.Path]::GetTempPath()) 'FineDining-craftfrom-smoke/valheim.exe'), $null, [string]$managed, [string[]]@($managed, $core)
))
$threading = $bep.GetType('BepInEx.ThreadingHelper')
$queue = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($threading)
$threading.GetField('_invokeLock', [Reflection.BindingFlags]'Instance,NonPublic').SetValue($queue, [object]::new())
$threading.GetField('<Instance>k__BackingField', $binding).SetValue($null, $queue)
$fine = [Reflection.Assembly]::UnsafeLoadFrom((Resolve-Path $AssemblyPath).Path)
$flags = [Reflection.BindingFlags]'Static,Public,NonPublic'
$adapter = $fine.GetType('FineDining.CraftFromCompatibility', $true)
$bind = $adapter.GetMethod('Bind', $flags)
$query = $adapter.GetMethod('GetStationInputs', $flags)
$fuel = $adapter.GetMethod('CountStationFuel', $flags)
$reset = $adapter.GetMethod('Shutdown', $flags)
$log = [BepInEx.Logging.ManualLogSource]::new('FineDining CraftFrom test')
$fine.GetType('FineDining.FineDiningPlugin').GetField('Log', $flags).SetValue($null, $log)

Add-Type -ReferencedAssemblies @(
    (Join-Path $managed 'assembly_valheim.dll'),
    (Join-Path $managed 'UnityEngine.CoreModule.dll'),
    (Join-Path $managed 'UnityEngine.dll'),
    (Join-Path $managed 'netstandard.dll')
) -TypeDefinition @'
using System;
using System.Collections.Generic;
using UnityEngine;
public static class StationApiFixture {
    public static int ContractVersion { get; set; } = 1;
    public static ItemDrop[] Inputs;
    public static int Fuel, Calls;
    public static bool Fail;
    public static ItemDrop[] GetStationInputs(Component station) {
        ++Calls;
        if (Fail) throw new InvalidOperationException("fixture failure");
        return Inputs;
    }
    public static int CountStationFuel(Component station) { return Fuel; }
}
public static class FoodOnlyApiFixture {
    public static int ContractVersion { get { return 1; } }
    public static ItemDrop[] GetStationInputs(Component station) { return null; }
}
public static class WrongSignatureApiFixture {
    public static int ContractVersion { get { return 1; } }
    public static ItemDrop GetStationInputs(Component station) { return null; }
}
public sealed class HoverPreviewFixture {
    public string Status { get; set; } = "ready";
    public IReadOnlyList<ItemDrop> Items { get; set; } = new ItemDrop[0];
    public IReadOnlyList<int> Available { get; set; } = new int[0];
    public IReadOnlyList<int> Planned { get; set; } = new int[0];
    public IReadOnlyList<int> Backpack { get; set; } = new int[0];
    public int NextIndex { get; set; } = -1;
    public bool FillAll { get; set; }
    public HoverPreviewFixture Copy() {
        return new HoverPreviewFixture { Status = Status, Items = Items, Available = Available,
            Planned = Planned, Backpack = Backpack, NextIndex = NextIndex, FillAll = FillAll };
    }
}
public static class HoverApiFixture {
    public static int ContractVersion { get { return 1; } }
    public static int HoverContractVersion { get; set; } = 1;
    public static ItemDrop[] Inputs;
    public static HoverPreviewFixture Preview;
    public static bool FillAll, Fail, LastFuel, LastFillAll;
    public static int Calls, LegacyCalls;
    public static ItemDrop[] GetStationInputs(Component station) { ++LegacyCalls; return Inputs; }
    public static bool IsStationFillAllRequested() { return FillAll; }
    public static HoverPreviewFixture GetStationHoverPreview(Component station, bool fuel, bool fillAll) {
        ++Calls; LastFuel = fuel; LastFillAll = fillAll;
        if (Fail) throw new InvalidOperationException("preview failure");
        if (Preview != null) Preview.FillAll = fillAll;
        return Preview;
    }
}
public static class WrongHoverSignatureApiFixture {
    public static int ContractVersion { get { return 1; } }
    public static int HoverContractVersion { get { return 1; } }
    public static ItemDrop[] GetStationInputs(Component station) { return new ItemDrop[0]; }
    public static bool IsStationFillAllRequested() { return false; }
    public static object GetStationHoverPreview(Component station, bool fuel, bool fillAll) { return null; }
}
'@

function Check([bool] $value, [string] $message) {
    if (-not $value) { throw $message }
    Write-Host "PASS $message"
}
# These objects are used only for managed type checks. No Unity method is executed.
$cooking = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($game.GetType('CookingStation'))
$smelter = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($game.GetType('Smelter'))
$fermenter = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($game.GetType('Fermenter'))
$itemA = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($game.GetType('ItemDrop'))
$itemB = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($game.GetType('ItemDrop'))

$reset.Invoke($null, @())
Check ($null -eq $query.Invoke($null, @($cooking))) 'Absent adapter allows the normal hints.'
Check ($fuel.Invoke($null, @($cooking)) -eq -1) 'Absent fuel query allows normal hints.'
$bind.Invoke($null, @([StationApiFixture]))
[StationApiFixture]::Inputs = [ItemDrop[]]@($itemB, $itemA)
foreach ($station in @($cooking, $smelter)) {
    $result = $query.Invoke($null, @($station))
    Check ([object]::ReferenceEquals($result, [StationApiFixture]::Inputs) -and
        [object]::ReferenceEquals($result[0], $itemB)) 'Provider order and original prefab identities survive.'
}
$calls = [StationApiFixture]::Calls
Check ($null -eq $query.Invoke($null, @($fermenter)) -and [StationApiFixture]::Calls -eq $calls) 'Fermenter stays with the existing provider.'
[StationApiFixture]::Inputs = [ItemDrop[]]@()
$result = $query.Invoke($null, @($cooking))
Check ($null -ne $result -and $result.Length -eq 0) 'Supported empty result remains authoritative.'
[StationApiFixture]::Inputs = $null
Check ($null -eq $query.Invoke($null, @($cooking))) 'Unavailable result permits fallback.'
[StationApiFixture]::Fuel = 4
Check ($fuel.Invoke($null, @($cooking)) -eq 4) 'Fuel availability comes from the same provider.'
[StationApiFixture]::Fail = $true
Check ($null -eq $query.Invoke($null, @($cooking))) 'Provider failure disables the optional adapter.'
$calls = [StationApiFixture]::Calls
$query.Invoke($null, @($cooking))
Check ([StationApiFixture]::Calls -eq $calls -and $fuel.Invoke($null, @($cooking)) -eq -1) 'Failed adapter is not called repeatedly.'
[StationApiFixture]::Fail = $false
$bind.Invoke($null, @([FoodOnlyApiFixture]))
Check ($fuel.Invoke($null, @($cooking)) -eq -1) 'The original food-only contract remains supported.'
$reset.Invoke($null, @())
[StationApiFixture]::ContractVersion = 2
foreach ($badType in @([StationApiFixture], [WrongSignatureApiFixture])) {
    $rejected = $false
    try { $bind.Invoke($null, @($badType)) }
    catch { $rejected = $_.Exception.GetBaseException() -is [NotSupportedException] }
    Check $rejected 'Unknown contract or wrong return signature is rejected.'
}
[StationApiFixture]::ContractVersion = 1
$bind.Invoke($null, @([StationApiFixture]))
$reset.Invoke($null, @())
Check ($null -eq $query.Invoke($null, @($cooking)) -and $fuel.Invoke($null, @($cooking)) -eq -1) 'Shutdown releases both delegates.'

$previewQuery = $adapter.GetMethod('GetStationHoverPreview', $flags)
$previewFlags = [Reflection.BindingFlags]'Instance,Public,NonPublic'
function Read-Preview($preview, [string] $name) {
    return ,($preview.GetType().GetProperty($name, $previewFlags).GetValue($preview))
}
Check ($null -eq $previewQuery.Invoke($null, @($cooking, $false))) 'Absent preview contract permits the legacy display path.'
$bind.Invoke($null, @([HoverApiFixture]))
[HoverApiFixture]::Inputs = [ItemDrop[]]@($itemA)
$data = [HoverPreviewFixture]::new()
$data.Items = [ItemDrop[]]@($itemB, $itemA)
$data.Available = [int[]]@(9, 5)
$data.Planned = [int[]]@(1, 0)
$data.Backpack = [int[]]@(2, 0)
$data.NextIndex = 0
[HoverApiFixture]::Preview = $data
$preview = $previewQuery.Invoke($null, @($smelter, $false))
$items = Read-Preview $preview 'Items'
Check ([object]::ReferenceEquals($items, $data.Items) -and [object]::ReferenceEquals($items[0], $itemB)) 'Hover DTO retains original input identities and first-occurrence order.'
Check ((Read-Preview $preview 'NextIndex') -eq 0 -and (Read-Preview $preview 'Planned')[0] -eq 1 -and
    (Read-Preview $preview 'Available')[0] -eq 9 -and (Read-Preview $preview 'Backpack')[0] -eq 2) 'Planned, available and backpack quantities stay distinct.'
$unchanged = $previewQuery.Invoke($null, @($smelter, $false))
Check ([object]::ReferenceEquals($unchanged, $preview)) 'Repeated immutable provider snapshot reuses the parsed DTO.'
[HoverApiFixture]::FillAll = $true
$data.Planned = [int[]]@(9, 2)
$preview = $previewQuery.Invoke($null, @($cooking, $true))
Check ([HoverApiFixture]::LastFuel -and [HoverApiFixture]::LastFillAll -and (Read-Preview $preview 'FillAll')) 'Fuel and live fill-all modifier reach the provider without the legacy candidate cache.'
Check (-not [object]::ReferenceEquals($unchanged, $preview)) 'Fill-all change validates a fresh parsed snapshot even for the same provider object.'
foreach ($status in @('full', 'need-fire', 'need-roof', 'exposed', 'fermenting', 'collect', 'busy')) {
    $data = $data.Copy()
    $data.Status = $status
    $data.Planned = [int[]]@(0, 0)
    $data.NextIndex = -1
    [HoverApiFixture]::Preview = $data
    $preview = $previewQuery.Invoke($null, @($cooking, $false))
    Check ((Read-Preview $preview 'Status') -eq $status -and (Read-Preview $preview 'NextIndex') -eq -1 -and
        (Read-Preview $preview 'Items').Count -eq 2) "$status keeps candidate stock without a next insertion."
}
foreach ($status in @('ready', 'unavailable', 'unsupported')) {
    $empty = [HoverPreviewFixture]::new()
    $empty.Status = $status
    [HoverApiFixture]::Preview = $empty
    $preview = $previewQuery.Invoke($null, @($cooking, $false))
    Check ($null -ne $preview -and (Read-Preview $preview 'Status') -eq $status -and
        (Read-Preview $preview 'Items').Count -eq 0) "$status empty result remains authoritative instead of requesting legacy hints."
}
[HoverApiFixture]::Preview = $data
$data.Status = 'ready'
$data.Planned = [int[]]@(1) # inconsistent lengths must not escape into rendering
$preview = $previewQuery.Invoke($null, @($cooking, $false))
Check ((Read-Preview $preview 'Status') -eq 'unavailable') 'Malformed current DTO is hidden rather than falling back to backpack hints.'
$calls = [HoverApiFixture]::Calls
$null = $previewQuery.Invoke($null, @($cooking, $false))
Check ([HoverApiFixture]::Calls -eq $calls -and [HoverApiFixture]::LegacyCalls -eq 0) 'Failed preview contract remains authoritative and is not called repeatedly.'
$bind.Invoke($null, @([HoverApiFixture]))
[HoverApiFixture]::Fail = $true
$preview = $previewQuery.Invoke($null, @($cooking, $false))
Check ((Read-Preview $preview 'Status') -eq 'unavailable') 'Provider exception is an authoritative unavailable preview.'
[HoverApiFixture]::Fail = $false
$bind.Invoke($null, @([WrongHoverSignatureApiFixture]))
Check ($null -eq $previewQuery.Invoke($null, @($cooking, $false)) -and
    $null -ne $query.Invoke($null, @($cooking))) 'Incompatible new DTO leaves the original station-input contract intact.'
[HoverApiFixture]::HoverContractVersion = 2
$bind.Invoke($null, @([HoverApiFixture]))
Check ($null -eq $previewQuery.Invoke($null, @($cooking, $false)) -and
    [object]::ReferenceEquals($query.Invoke($null, @($cooking)), [HoverApiFixture]::Inputs)) 'Unknown hover version preserves legacy integration independently.'
[HoverApiFixture]::HoverContractVersion = 1
$bind.Invoke($null, @([StationApiFixture]))
Check ($null -eq $previewQuery.Invoke($null, @($cooking, $false))) 'Original API without preview still binds normally.'
$reset.Invoke($null, @())

$production = $fine.GetType('FineDining.ProductionIntegration', $true)
$ownership = $production.GetMethod('GetStationHoverOwnership')
Check ($production.GetProperty('HoverContractVersion').GetValue($null) -eq 1) 'FineDining publishes the separate hover ownership contract.'
Check ($production.GetProperty('SupportsFermenterHoverOwnership').GetValue($null)) 'FineDining publishes the optional Fermenter ownership facet.'
Check ($ownership.Invoke($null, @($cooking, $false)) -eq 1 -and
    $ownership.Invoke($null, @($cooking, $true)) -eq 1 -and
    $ownership.Invoke($null, @($smelter, $false)) -eq 1 -and
    $ownership.Invoke($null, @($fermenter, $false)) -eq 1) 'Uninitialized supported modes clean up and remain hidden, preventing duplicate fallback.'
Check ($ownership.Invoke($null, @($smelter, $true)) -eq 0 -and
    $ownership.Invoke($null, @($fermenter, $true)) -eq 0) 'Smelter fuel and other unsupported modes allow the caller renderer.'

$autoPop = $fine.GetType('FineDining.CookingStationAutoPopSystem', $true)
$requestReady = $autoPop.GetField('_requestPatchReady', $flags)
$experienceReady = $autoPop.GetField('_experiencePatchReady', $flags)
$contract = $fine.GetType('FineDining.ProductionIntegration', $true).GetProperty('HandlesCookingExperience')
try {
    foreach ($state in @(@($false, $false), @($true, $false), @($false, $true), @($true, $true))) {
        $requestReady.SetValue($null, $state[0])
        $experienceReady.SetValue($null, $state[1])
        Check ($contract.GetValue($null) -eq ($state[0] -and $state[1])) 'Experience ownership requires both installed FineDining patches.'
    }
}
finally {
    $requestReady.SetValue($null, $false)
    $experienceReady.SetValue($null, $false)
}
Write-Host 'FineDining CraftFrom adapter checks passed. No Unity world or RPC transport was exercised.'
