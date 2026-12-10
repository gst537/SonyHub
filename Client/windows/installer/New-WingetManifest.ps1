# Writes winget manifests (x64 + arm64 installers) for release $Tag into $OutDir.
# Usage: New-WingetManifest.ps1 -Tag v1.2.3 -OutDir out -X64 <setup.exe> -Arm64 <setup.exe>
param([Parameter(Mandatory)][string]$Tag, [Parameter(Mandatory)][string]$OutDir,
      [Parameter(Mandatory)][string]$X64, [Parameter(Mandatory)][string]$Arm64)
$ErrorActionPreference = 'Stop'
$ver = $Tag.TrimStart('v')
$id = 'gst537.SonyHub'
$base = "https://github.com/gst537/SonyHub/releases/download/$Tag"
$hx = (Get-FileHash $X64 -Algorithm SHA256).Hash
$ha = (Get-FileHash $Arm64 -Algorithm SHA256).Hash
New-Item -ItemType Directory -Force $OutDir | Out-Null
$sv = '1.6.0'
@"
PackageIdentifier: $id
PackageVersion: $ver
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $sv
"@ | Set-Content "$OutDir/$id.yaml"
@"
PackageIdentifier: $id
PackageVersion: $ver
PackageLocale: en-US
Publisher: Sony Hub
PackageName: Sony Hub
License: MIT
ShortDescription: Control Sony WH-1000X headphones from the desktop: noise control, EQ, multipoint.
PackageUrl: https://github.com/gst537/SonyHub
ManifestType: defaultLocale
ManifestVersion: $sv
"@ | Set-Content "$OutDir/$id.locale.en-US.yaml"
@"
PackageIdentifier: $id
PackageVersion: $ver
InstallerType: inno
Scope: user
MinimumOSVersion: 10.0.17763.0
Installers:
- Architecture: x64
  InstallerUrl: $base/$(Split-Path $X64 -Leaf)
  InstallerSha256: $hx
- Architecture: arm64
  InstallerUrl: $base/$(Split-Path $Arm64 -Leaf)
  InstallerSha256: $ha
ManifestType: installer
ManifestVersion: $sv
"@ | Set-Content "$OutDir/$id.installer.yaml"
