$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$assetsOut = Join-Path $dist 'Assets'
$petsOut = Join-Path $assetsOut 'Pets'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path $csc)) {
    throw '.NET Framework 4.x compiler (csc.exe) was not found. Windows 10/11 is required.'
}

$fx = Split-Path -Parent $csc
$wpf = Join-Path $fx 'WPF'
$references = @(
    (Join-Path $fx 'System.dll'),
    (Join-Path $fx 'System.Core.dll'),
    (Join-Path $fx 'System.Drawing.dll'),
    (Join-Path $fx 'System.Windows.Forms.dll'),
    (Join-Path $fx 'System.Web.Extensions.dll'),
    (Join-Path $fx 'System.Xaml.dll'),
    (Join-Path $wpf 'PresentationCore.dll'),
    (Join-Path $wpf 'PresentationFramework.dll'),
    (Join-Path $wpf 'WindowsBase.dll')
)
foreach ($ref in $references) {
    if (-not (Test-Path $ref)) {
        throw "Missing reference assembly: $ref"
    }
}

$icon = Join-Path $root 'assets\app.ico'
if (-not (Test-Path $icon)) {
    throw 'assets\app.ico is missing. Run tools\make-icon.ps1 first.'
}
$manifest = Join-Path $root 'src\app.manifest'

if (-not (Test-Path $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
if (-not (Test-Path $petsOut)) { New-Item -ItemType Directory -Path $petsOut -Force | Out-Null }

$sources = @(Get-ChildItem -Path (Join-Path $root 'src') -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName })
if ($sources.Count -eq 0) {
    throw 'No C# source files found under src\.'
}

$outExe = Join-Path $dist 'PetNook.exe'
$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/debug-',
    '/codepage:65001',
    '/utf8output',
    "/out:$outExe",
    "/win32icon:$icon",
    "/win32manifest:$manifest"
)
foreach ($ref in $references) {
    $cscArgs += "/reference:$ref"
}
$cscArgs += $sources

& $csc @cscArgs
if ($LASTEXITCODE -ne 0) {
    throw "Build failed (csc exit code $LASTEXITCODE)."
}

# Refresh generated & built-in pet sprite folders while preserving user-provided folders under dist\Assets\Pets.
Copy-Item -Path $icon -Destination (Join-Path $assetsOut 'app.ico') -Force
$petsReadme = Join-Path $root 'assets\Pets\README.md'
if (Test-Path $petsReadme) {
    Copy-Item -Path $petsReadme -Destination (Join-Path $petsOut 'README.md') -Force
}
foreach ($builtinPet in @('butter-bear', 'squidward', 'capybara')) {
    $srcPetDir = Join-Path $root ("assets\Pets\" + $builtinPet)
    if (Test-Path $srcPetDir) {
        $dstPetDir = Join-Path $petsOut $builtinPet
        if (-not (Test-Path $dstPetDir)) { New-Item -ItemType Directory -Path $dstPetDir -Force | Out-Null }
        Copy-Item -Path (Join-Path $srcPetDir '*.png') -Destination $dstPetDir -Force
    }
}

$size = [math]::Round((Get-Item $outExe).Length / 1KB, 1)
Write-Host "Built dist\PetNook.exe ($size KB)"
