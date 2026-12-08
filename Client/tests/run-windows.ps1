param(
    [ValidateSet("x64", "ARM64")]
    [string]$Arch = "x64",
    [string]$Config = "Release"
)

$ErrorActionPreference = "Stop"

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$windowsDir = Resolve-Path (Join-Path $scriptDir "..\windows")
$buildDir = Join-Path $env:TEMP "sonyhub-windows-build-$Arch"

cmake -S $windowsDir -B $buildDir -A $Arch
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

cmake --build $buildDir --config $Config --parallel
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

ctest --test-dir $buildDir -C $Config --output-on-failure
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
