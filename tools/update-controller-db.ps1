# Refreshes the built-in controller database (SDL_GameControllerDB, zlib licence) from its project.
# Run from anywhere:  pwsh tools/update-controller-db.ps1   then build, run the tests and commit the two files it changes.
$ErrorActionPreference = 'Stop'
$dir = Join-Path $PSScriptRoot '..\src\RommFrontend.Core\Controllers\Data'
$base = 'https://raw.githubusercontent.com/mdqinc/SDL_GameControllerDB/master'
Invoke-WebRequest "$base/gamecontrollerdb.txt" -OutFile (Join-Path $dir 'gamecontrollerdb.txt')
Invoke-WebRequest "$base/LICENSE" -OutFile (Join-Path $dir 'SDL_GameControllerDB-LICENSE.txt')
$lines = (Get-Content (Join-Path $dir 'gamecontrollerdb.txt') | Where-Object { $_ -and -not $_.StartsWith('#') }).Count
Write-Host "Updated: $lines controller entries."
