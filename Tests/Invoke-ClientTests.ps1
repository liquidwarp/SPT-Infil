#Requires -Version 7.6
param(
    [Parameter(Mandatory)][string]$SPTPath,
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot
$source = (Resolve-Path -LiteralPath $SPTPath).Path
$copy = (New-Item -ItemType Directory -Path (Join-Path $project "obj/client-$([guid]::NewGuid().ToString('N'))")).FullName
$inputs = @(
    'EscapeFromTarkov.exe','UnityPlayer.dll','GameAssembly.dll','baselib.dll','winhttp.dll','version.dll',
    'dstorage.dll','dstoragecore.dll','D3D12','doorstop_config.ini','dotnet'
    foreach ($name in 'il2cpp_data','Resources','Plugins','boot.config','app.info','globalgamemanagers',
        'globalgamemanagers.assets','level0','sharedassets0.assets','ScriptingAssemblies.json','RuntimeInitializeOnLoads.json') {
        "EscapeFromTarkov_Data\$name"
    }
    'BepInEx\core','BepInEx\interop','BepInEx\patchers','BepInEx\plugins\sptushonka',
    'BepInEx\plugins\mpstark-dynamicmaps','BepInEx\config\BepInEx.cfg'
)

function Read-ClientLog([string]$path) {
    # Both logs have live write handles while tests are running.
    $stream = [IO.File]::Open($path, "Open", "Read", "ReadWrite")
    $reader = [IO.StreamReader]::new($stream)
    try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

try {
    foreach ($relative in $inputs) {
        $parent = Split-Path (Join-Path $copy $relative)
        $null = New-Item -ItemType Directory -Path $parent -Force
        Copy-Item -LiteralPath (Join-Path $source $relative) -Destination $parent -Recurse -Force
    }
    $config = Join-Path $copy 'BepInEx\config\BepInEx.cfg'
    (Get-Content -Raw -LiteralPath $config).Replace('UpdateInteropAssemblies = true','UpdateInteropAssemblies = false') |
        Set-Content -LiteralPath $config
    $plugins = Join-Path $copy 'BepInEx\plugins'
    Copy-Item -LiteralPath "$project\bin\$Configuration\net10.0\Liquidwarp-Infil.dll" -Destination $plugins
    foreach ($name in 'Liquidwarp-Infil.Tests.dll','nunit.framework.dll','Microsoft.VisualStudio.TestPlatform.ObjectModel.dll') {
        Copy-Item -LiteralPath "$PSScriptRoot\bin\$Configuration\net10.0\$name" -Destination $plugins
    }

    $report = Join-Path $copy 'infil-tests.txt'
    $client = Start-Process "$copy\EscapeFromTarkov.exe" -WorkingDirectory $copy -WindowStyle Hidden -PassThru -ArgumentList '-batchmode','-nographics','-infil-tests','-logFile','unity.log'
    try {
        $result = ""
        $deadline = [datetime]::UtcNow.AddMinutes(1)
        do {
            Start-Sleep -Milliseconds 300
            if (Test-Path -LiteralPath $report) {
                $result = Read-ClientLog $report
            }
        } until ($client.HasExited -or $result -cmatch '(?m)^(COMPLETE|FAILED)$' -or [datetime]::UtcNow -gt $deadline)
        $result -split "`n" | Where-Object { $_ -match "^(Selected|[0-9]+ passed|Failed:|FAILED|COMPLETE)" }
        if ($result -notmatch '(?m)^COMPLETE$') { throw "Client tests failed or exited early ($($client.ExitCode))" }
        do {
            $log = Read-ClientLog "$copy\BepInEx\LogOutput.log"
            if ($log -match 'Chainloader startup complete') { break }
            Start-Sleep -Milliseconds 100
        } until ($client.HasExited -or [datetime]::UtcNow -gt $deadline)
        if ($log -notmatch 'Infil PatchManager.*Enabled 6 patches') { throw 'Missing Infil patches' }
        if ($log -match 'Native crash|During invoking native->managed trampoline|Unhandled exception, the process is ending|TMP_Text.LoadDefaultSettings|EFT\.Player\.\.ctor') {
            throw "Client error: $($Matches[0])"
        }
    } finally {
        if (!$client.HasExited) { $client.Kill(); $client.WaitForExit() }
        $client.Dispose()
    }
} catch {
    Write-Warning "Retained the failed test client in obj/$(Split-Path $copy -Leaf)"
    throw
}

$resolved = (Resolve-Path -LiteralPath $copy).Path
if ((Split-Path $resolved) -ceq (Resolve-Path -LiteralPath "$project\obj").Path -and
    (Split-Path $resolved -Leaf) -cmatch '^client-[a-f0-9]{32}$') {
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
