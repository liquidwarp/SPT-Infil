param(
    [string]$SPTPath,

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$InstallMod,

    [switch]$HotReload,

    [switch]$PackageRelease,

    [switch]$Test,

    [switch]$TestClient
)

$ErrorActionPreference = 'Stop'

if (-not $PSBoundParameters.ContainsKey('SPTPath')) {
    $SPTPath = dotnet msbuild "$PSScriptRoot\Directory.Build.props" -getProperty:SPTPath
    if ($LASTEXITCODE -ne 0) { throw "Could not read SPTPath from MSBuild. $SPTPath" }
}
if (-not $SPTPath) { throw 'Pass -SPTPath or define SPTPath in SPT.5.0.local.props above the repository.' }

if (-not (Test-Path "$SPTPath\BepInEx\interop\Assembly-CSharp.dll")) {
    throw "SPT 5.0 client interop assemblies not found at '$SPTPath'"
}
$SPTPath = (Resolve-Path -LiteralPath $SPTPath).Path

if ($HotReload -and -not $InstallMod) {
    throw "-HotReload requires -InstallMod"
}

$buildArgs = @(
    "$PSScriptRoot\Infil.slnx"
    "-c", $Configuration
    "-p:SPTPath=$SPTPath"
    "-p:InstallMod=$($InstallMod.IsPresent)"
    "-p:HotReload=$($HotReload.IsPresent)"
    "-p:PackageRelease=$($PackageRelease.IsPresent)"
    "-p:CheckLoadSafety=true"
    "-tlp:verbosity=detailed"
)
dotnet build @buildArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed ($LASTEXITCODE)" }

if ($Test -or $TestClient) {
    # The solution build above already compiled and checked the plugin.
    dotnet test "$PSScriptRoot\Tests\Infil.Tests.csproj" -c $Configuration "-p:SPTPath=$SPTPath" -p:BuildProjectReferences=false --filter "TestCategory!=Client"
    if ($LASTEXITCODE -ne 0) { throw "Infil tests failed ($LASTEXITCODE)" }
}

if ($TestClient) {
    & "$PSScriptRoot\Tests\Invoke-ClientTests.ps1" -SPTPath $SPTPath -Configuration $Configuration
}
