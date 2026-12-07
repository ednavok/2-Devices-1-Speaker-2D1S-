$ErrorActionPreference = "Stop"

$ProjectRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$SrcDir = Join-Path $ProjectRoot "src"
$DistDir = Join-Path $ProjectRoot "dist"
$OutExe = Join-Path $DistDir "iPadAudioBridge.exe"

$CscPath = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$FxDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$WinMetaDir = "C:\Windows\System32\WinMetadata"

if (-not (Test-Path $CscPath)) {
    throw "Could not find C# compiler at $CscPath"
}

if (-not (Test-Path $DistDir)) {
    New-Item -ItemType Directory -Path $DistDir | Out-Null
}

$Sources = @(
    (Join-Path $SrcDir "Program.cs"),
    (Join-Path $SrcDir "SettingsStore.cs"),
    (Join-Path $SrcDir "AudioBridgeManager.cs"),
    (Join-Path $SrcDir "IconFactory.cs"),
    (Join-Path $SrcDir "MainForm.cs")
)

$Manifest = Join-Path $SrcDir "app.manifest"

$ArgsList = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/out:$OutExe",
    "/win32manifest:$Manifest",
    "/reference:$FxDir\System.dll",
    "/reference:$FxDir\System.Core.dll",
    "/reference:$FxDir\System.Drawing.dll",
    "/reference:$FxDir\System.Windows.Forms.dll",
    "/reference:$FxDir\System.Runtime.dll",
    "/reference:$FxDir\System.Threading.Tasks.dll",
    "/reference:$FxDir\System.Runtime.WindowsRuntime.dll",
    "/reference:$FxDir\System.Runtime.InteropServices.WindowsRuntime.dll",
    "/reference:$WinMetaDir\Windows.Foundation.winmd",
    "/reference:$WinMetaDir\Windows.Devices.winmd",
    "/reference:$WinMetaDir\Windows.Media.winmd"
) + $Sources

Write-Host "Building iPadAudioBridge.exe..."
& $CscPath @ArgsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $OutExe"
Get-Item $OutExe | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
