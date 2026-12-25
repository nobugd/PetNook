$ErrorActionPreference = 'Stop'

& (Join-Path $PSScriptRoot 'build.ps1')
$exe = Join-Path $PSScriptRoot 'dist\PetNook.exe'
Start-Process -FilePath $exe -WorkingDirectory (Split-Path -Parent $exe)
