<#
.SYNOPSIS
    Make the Windows installer: publish\windows\MqttPad-<version>-<runtime>.msi

.DESCRIPTION
    Publishes MqttPad.exe as one file with the .NET runtime included, then builds the MSI with WiX.
    WiX only runs on Windows; it's downloaded from NuGet during the build, so only the .NET 10 SDK is needed.

.PARAMETER Runtime
    win-x64 (the default) for 64-bit Windows, or win-arm64 for Windows on ARM.

.EXAMPLE
    .\installer-windows.ps1
    .\installer-windows.ps1 -Runtime win-arm64

    If Windows PowerShell refuses to run scripts:
    powershell -ExecutionPolicy Bypass -File .\installer-windows.ps1
#>
param(
    [ValidateSet("win-x64", "win-arm64")]
    [string]$Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"

# Runs dotnet with these arguments, each passed as it is, and stops the script when it fails.
function Invoke-Dotnet([string[]]$Arguments) {
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments[0]) failed with exit code $LASTEXITCODE."
    }
}

Push-Location $PSScriptRoot
try {
    $ProjectFile = "src\Bergdahl.MqttPad.App\Bergdahl.MqttPad.App.csproj"
    $InstallerProject = "installer\windows\MqttPad.Installer.wixproj"
    $OutputDir = "publish\windows"
    $Configuration = "Release"
    if ($Runtime -eq "win-arm64") { $Platform = "arm64" } else { $Platform = "x64" }

    $Version = (& dotnet msbuild $ProjectFile "-getProperty:Version" | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or -not $Version) { throw "Couldn't read the version from $ProjectFile." }

    $TargetDir = Join-Path $OutputDir $Runtime
    $BuildDir = Join-Path $OutputDir "msi-$Runtime"
    $MsiFile = Join-Path $OutputDir "MqttPad-$Version-$Runtime.msi"

    Write-Host "Publishing MqttPad $Version for Windows ($Runtime)..."
    Invoke-Dotnet @("clean", $ProjectFile, "-c", $Configuration)
    if (Test-Path $TargetDir) { Remove-Item $TargetDir -Recurse -Force }

    # One exe, with the .NET runtime included so nothing else needs to be installed
    Invoke-Dotnet @(
        "publish", $ProjectFile,
        "-c", $Configuration,
        "-r", $Runtime,
        "--self-contained", "true",
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "-p:EnableCompressionInSingleFile=true",
        "-p:DebugType=none",
        "-o", $TargetDir
    )

    # Debug symbols that come with SkiaSharp and HarfBuzz
    Remove-Item (Join-Path $TargetDir "*.pdb") -Force -ErrorAction SilentlyContinue

    Write-Host ""
    Write-Host "Making the MSI for $Runtime..."
    if (Test-Path $BuildDir) { Remove-Item $BuildDir -Recurse -Force }
    Invoke-Dotnet @(
        "build", $InstallerProject,
        "-c", $Configuration,
        "-p:MqttPadVersion=$Version",
        "-p:MqttPadRuntime=$Runtime",
        "-p:InstallerPlatform=$Platform",
        "-o", $BuildDir
    )

    # WiX may put the MSI in a folder per language; keep only the MSI
    $Msi = Get-ChildItem $BuildDir -Recurse -Filter "*.msi" | Select-Object -First 1
    if (-not $Msi) { throw "WiX didn't make an MSI in $BuildDir." }
    Move-Item $Msi.FullName $MsiFile -Force
    Remove-Item $BuildDir -Recurse -Force

    Write-Host ""
    Write-Host "Installer complete!"
    Write-Host "MSI: $MsiFile"
    Write-Host "To install: double-click it, or run msiexec /i $(Split-Path $MsiFile -Leaf)"
}
finally {
    Pop-Location
}
