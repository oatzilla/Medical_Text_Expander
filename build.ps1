param(
    [switch]$SyncWeb,
    [string]$OutExe = "Medical_Text_Expander.exe"
)

$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

if (!(Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

Write-Host "[Build] Compiling modular C# sources under src/..." -ForegroundColor Cyan
$cscArgs = @(
    "/target:winexe",
    "/out:$OutExe",
    "/platform:anycpu",
    "/optimize+",
    "/codepage:65001",
    "/utf8output",
    "/win32icon:medical_expander_icon.ico",
    "/r:System.Windows.Forms.dll,System.Drawing.dll,System.dll,System.Core.dll",
    "/recurse:src\*.cs"
)

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

$vi = (Get-Item $OutExe).VersionInfo
Write-Host "[Build] OK -> $OutExe (v$($vi.ProductVersion) / FileVersion $($vi.FileVersion))" -ForegroundColor Green

if ($SyncWeb) {
    Write-Host "[Sync] Copying web/ -> docs/..." -ForegroundColor Cyan
    foreach ($f in @("index.html", "app.js", "festive-login.js", "enhancements.js", "style.css", "nic_noc.js", "manifest.json", "templates.json", "appointment.html")) {
        $src = Join-Path "web" $f
        if (Test-Path $src) {
            Copy-Item $src (Join-Path "docs" $f) -Force
        }
    }
    Write-Host "[Sync] OK -> docs/ synchronized with web/" -ForegroundColor Green
}
