<#
.SYNOPSIS
  Installs the software a Windows build machine needs for this repository's CI and release jobs.

.DESCRIPTION
  Installs, when they are not already there:
    - Visual Studio Build Tools with the "Desktop development with C++" workload (the MSVC compiler and the Windows SDK, for native AOT builds)
    - Git for Windows
    - the GitHub CLI (gh), used by the release jobs
    - Inno Setup 6, which builds the Windows installer

  It does not install the .NET SDK (actions/setup-dotnet installs the version global.json asks for on every run) or the GitHub Actions
  runners (each is set up by hand with its own folder; see the README, "The build machines").

  Run it from an elevated Windows PowerShell (Run as administrator). It can be run again: what is already installed is left alone.
  The installers are downloaded from their publishers' own sites over HTTPS, and the Visual Studio bootstrapper's signature is checked.

.PARAMETER CheckOnly
  Reports what is installed and what is missing, and changes nothing. Does not need administrator rights.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\install-windows.ps1

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File .\install-windows.ps1 -CheckOnly
#>
[CmdletBinding()]
param([switch]$CheckOnly)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # makes Invoke-WebRequest much faster in Windows PowerShell 5.1
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$script:RebootNeeded = $false
$work = Join-Path $env:TEMP 'build-machine-setup'

function Write-Step($text) { Write-Host ""; Write-Host "== $text" -ForegroundColor Cyan }

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    (New-Object Security.Principal.WindowsPrincipal $id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

# A freshly installed program is not on this session's PATH yet: read the machine and user PATH again.
function Update-SessionPath {
    $machine = [Environment]::GetEnvironmentVariable('Path', 'Machine')
    $user = [Environment]::GetEnvironmentVariable('Path', 'User')
    $env:Path = (@($machine, $user) | Where-Object { $_ }) -join ';'
}

function Find-Tool($name, $candidates) {
    $cmd = Get-Command $name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}

function Find-Git { Find-Tool 'git' @("$env:ProgramFiles\Git\cmd\git.exe") }
function Find-GitHubCli { Find-Tool 'gh' @("$env:ProgramFiles\GitHub CLI\gh.exe") }
function Find-InnoSetup {
    # The same places the release workflow looks in.
    Find-Tool 'iscc' @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")
}

function Find-VsInstall {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere)) { return $null }
    $path = & $vswhere -products '*' -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath 2>$null
    if ($path) { return ($path | Select-Object -First 1) }
    return $null
}

function Find-WindowsSdk {
    $include = "${env:ProgramFiles(x86)}\Windows Kits\10\Include"
    if (-not (Test-Path $include)) { return $null }
    Get-ChildItem $include -Directory | Where-Object { $_.Name -match '^10\.' } | Sort-Object Name | Select-Object -Last 1 -ExpandProperty Name
}

function Get-Download($url, $fileName) {
    New-Item -ItemType Directory -Force -Path $work | Out-Null
    $dest = Join-Path $work $fileName
    Write-Host "   downloading $url"
    Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing
    $dest
}

function Get-LatestGitHubAsset($repo, $pattern) {
    $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$repo/releases/latest" -Headers @{ 'User-Agent' = 'build-machine-setup' } -UseBasicParsing
    $asset = $release.assets | Where-Object { $_.name -match $pattern } | Select-Object -First 1
    if (-not $asset) { throw "No file matching '$pattern' in the latest release of $repo." }
    $asset
}

function Invoke-Installer($path, $arguments, $what) {
    Write-Host "   installing $what (this can take a while)"
    $p = Start-Process -FilePath $path -ArgumentList $arguments -Wait -PassThru
    if ($p.ExitCode -eq 3010) { $script:RebootNeeded = $true }
    elseif ($p.ExitCode -ne 0) { throw "$what failed (exit code $($p.ExitCode))." }
}

function Install-VisualStudioBuildTools {
    $installer = Get-Download 'https://aka.ms/vs/17/release/vs_BuildTools.exe' 'vs_BuildTools.exe'
    $signature = Get-AuthenticodeSignature $installer
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike '*Microsoft Corporation*') {
        throw "The Visual Studio installer is not signed by Microsoft (signature: $($signature.Status)). Not running it."
    }
    # VCTools is "Desktop development with C++" without the full IDE; the recommended parts include the Windows SDK.
    Invoke-Installer $installer '--quiet --wait --norestart --nocache --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended' 'Visual Studio Build Tools (C++)'
}

function Install-Git {
    $asset = Get-LatestGitHubAsset 'git-for-windows/git' '^Git-[\d.]+-64-bit\.exe$'
    $installer = Get-Download $asset.browser_download_url $asset.name
    Invoke-Installer $installer '/VERYSILENT /NORESTART /NOCANCEL /SP- /SUPPRESSMSGBOXES /o:PathOption=Cmd' 'Git for Windows'
}

function Install-GitHubCli {
    $asset = Get-LatestGitHubAsset 'cli/cli' '^gh_[\d.]+_windows_amd64\.msi$'
    $installer = Get-Download $asset.browser_download_url $asset.name
    Invoke-Installer 'msiexec.exe' "/i `"$installer`" /qn /norestart" 'the GitHub CLI'
}

function Install-InnoSetup {
    # The installers are attached to the releases of jrsoftware/issrc (the page jrsoftware.org/isdl.php links there). The workflow
    # needs Inno Setup 6, so take the newest 6 that is not a pre-release, whatever comes after it.
    $releases = Invoke-RestMethod -Uri 'https://api.github.com/repos/jrsoftware/issrc/releases?per_page=30' -Headers @{ 'User-Agent' = 'build-machine-setup' } -UseBasicParsing
    $asset = $releases | Where-Object { -not $_.prerelease -and -not $_.draft -and $_.tag_name -match '^is-6_' } |
        ForEach-Object { $_.assets } | Where-Object { $_.name -match '^innosetup-6[\d.]+\.exe$' } | Select-Object -First 1
    if (-not $asset) { throw 'No Inno Setup 6 installer found in the jrsoftware/issrc releases.' }
    $installer = Get-Download $asset.browser_download_url $asset.name
    Invoke-Installer $installer '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-' 'Inno Setup 6'
}

if (-not $CheckOnly -and -not (Test-Admin)) {
    throw 'Run this from an elevated PowerShell (right-click, Run as administrator), or use -CheckOnly to just see what is installed.'
}

Write-Host "Windows build machine: $env:COMPUTERNAME ($([Environment]::OSVersion.VersionString), PowerShell $($PSVersionTable.PSVersion))"
if ($CheckOnly) { Write-Host 'Check only: nothing will be installed.' -ForegroundColor Yellow }

# name, how to find it, how to install it
$tools = @(
    @{ Name = 'Visual Studio Build Tools (C++)'; Find = { Find-VsInstall };    Install = { Install-VisualStudioBuildTools } },
    @{ Name = 'Git';                             Find = { Find-Git };          Install = { Install-Git } },
    @{ Name = 'GitHub CLI (gh)';                 Find = { Find-GitHubCli };    Install = { Install-GitHubCli } },
    @{ Name = 'Inno Setup 6';                    Find = { Find-InnoSetup };    Install = { Install-InnoSetup } }
)

$missing = @()
foreach ($tool in $tools) {
    Write-Step $tool.Name
    $found = & $tool.Find
    if ($found) { Write-Host "   already installed: $found"; continue }
    if ($CheckOnly) { Write-Host '   MISSING' -ForegroundColor Red; $missing += $tool.Name; continue }
    & $tool.Install
    Update-SessionPath
    if (-not (& $tool.Find)) {
        # The Visual Studio installer can ask for a restart before its tools are visible.
        if ($script:RebootNeeded) { Write-Host '   installed; a restart is needed before it is complete' -ForegroundColor Yellow }
        else { throw "$($tool.Name) was installed but cannot be found afterwards." }
    }
}

Write-Step 'Summary'
Update-SessionPath
$vs = Find-VsInstall
$sdk = Find-WindowsSdk
$git = Find-Git
$gh = Find-GitHubCli
$iscc = Find-InnoSetup
function Show($label, $value) { '{0,-34} {1}' -f $label, $(if ($value) { $value } else { 'NOT FOUND' }) }
Show 'Visual Studio Build Tools (C++)' $vs
Show 'Windows SDK' $sdk
Show 'Git' $(if ($git) { (& $git --version) })
Show 'GitHub CLI' $(if ($gh) { (& $gh --version | Select-Object -First 1) })
# ISCC.exe has no version resource; its banner says which Inno Setup it is.
Show 'Inno Setup 6' $(if ($iscc) { try { ([string](& $iscc '/?' 2>&1 | Select-Object -First 1)).Trim() } catch { $iscc } })
Show 'Windows PowerShell' $PSVersionTable.PSVersion.ToString()

$allFound = $vs -and $sdk -and $git -and $gh -and $iscc
if ($CheckOnly) {
    if ($missing.Count -gt 0) { Write-Host ""; Write-Host "Missing: $($missing -join ', ')" -ForegroundColor Red; exit 1 }
    exit 0
}

if (Test-Path $work) { Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue }

Write-Host ""
if ($script:RebootNeeded) { Write-Host 'Restart Windows now, then run this script again with -CheckOnly to confirm.' -ForegroundColor Yellow }
if (-not $allFound -and -not $script:RebootNeeded) { throw 'Something is still missing: see the summary above.' }
Write-Host 'Next: install the GitHub Actions runners by hand (README, "The build machines"), and stop Windows restarting by itself during builds.'
