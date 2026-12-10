<#
.SYNOPSIS
  Publishes ComTcpBridge to GitHub: git init + first commit, create the repository, push,
  and optionally build and publish a release.

.DESCRIPTION
  Requirements: Git for Windows and the GitHub CLI (gh), logged in with "gh auth login".
  For -Release also the .NET SDK. Run it from anywhere; it always works in the folder it lives in.

.EXAMPLE
  .\publish-github.ps1
  Creates the PUBLIC repository pe5jw/ComTcpBridge and pushes the code.

.EXAMPLE
  .\publish-github.ps1 -Release
  Same, and also builds the app and publishes it as release v1.0.0.

.EXAMPLE
  .\publish-github.ps1 -Private -Yes
  Creates a private repository without asking for confirmation.
#>
[CmdletBinding()]
param(
    [string]$Owner = 'pe5jw',
    [string]$Name = 'ComTcpBridge',
    [switch]$Private,
    [string]$Version = '1.0.0',
    [switch]$Release,
    [switch]$Yes
)

$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot

function Step($msg) { Write-Host "==> $msg" -ForegroundColor Cyan }
function Fail($msg) { Write-Host "ERROR: $msg" -ForegroundColor Red; exit 1 }

function Need($cmd, $hint) {
    if (-not (Get-Command $cmd -ErrorAction SilentlyContinue)) { Fail "'$cmd' was not found. $hint" }
}

# Runs a native command and stops the script when it fails.
function Run {
    param([string]$Exe, [string[]]$Arguments)
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { Fail "$Exe $($Arguments -join ' ') failed (exit code $LASTEXITCODE)" }
}

$full = "$Owner/$Name"
$visibility = if ($Private) { 'private' } else { 'public' }
$description = 'Windows tray app that connects a virtual COM port (com0com) to a remote TCP address.'

# ---------------------------------------------------------------- checks
Step 'Checking prerequisites'
Need 'git' 'Install Git for Windows: https://git-scm.com/download/win'
Need 'gh'  'Install the GitHub CLI (winget install GitHub.cli) and run: gh auth login'

gh auth status *> $null
if ($LASTEXITCODE -ne 0) { Fail 'Not logged in to GitHub. Run: gh auth login' }

if (Select-String -Path 'LICENSE' -Pattern '\[COPYRIGHT HOLDER\]' -Quiet) {
    Fail 'LICENSE still contains the [COPYRIGHT HOLDER] placeholder.'
}

$gitName = git config user.name
$gitEmail = git config user.email
if (-not $gitName -or -not $gitEmail) {
    Fail 'Git identity not set. Run: git config --global user.name "Your Name"  and  git config --global user.email "you@example.com"'
}

Write-Host ''
Write-Host "  Repository : https://github.com/$full ($visibility)"
Write-Host "  Folder     : $PSScriptRoot"
Write-Host "  Committer  : $gitName <$gitEmail>"
Write-Host "  Release    : $(if ($Release) { "yes, v$Version" } else { 'no' })"
Write-Host ''
if (-not $Yes) {
    $answer = Read-Host 'Create/update this repository and push? (y/N)'
    if ($answer -notmatch '^[yY]') { Write-Host 'Cancelled.'; exit 0 }
}

# ---------------------------------------------------------------- README clone URL
$readmePath = Join-Path $PSScriptRoot 'README.md'
if (Test-Path $readmePath) {
    $readme = [IO.File]::ReadAllText($readmePath)
    if ($readme.Contains('<this repository>')) {
        Step 'Filling in the clone URL in README.md'
        $readme = $readme.Replace('<this repository>', "https://github.com/$full.git")
        [IO.File]::WriteAllText($readmePath, $readme, (New-Object System.Text.UTF8Encoding($false)))
    }
}

# ---------------------------------------------------------------- git
Step 'Preparing the local git repository'
if (-not (Test-Path (Join-Path $PSScriptRoot '.git'))) {
    Run git @('init', '-b', 'main')
}
Run git @('add', '-A')

git rev-parse --verify HEAD *> $null
$hasCommits = ($LASTEXITCODE -eq 0)
$pending = git status --porcelain
if ($pending) {
    $message = if ($hasCommits) { 'Update' } else { 'Initial commit: ComTcpBridge' }
    Run git @('commit', '-m', $message)
}
else {
    Write-Host 'Nothing new to commit.'
}
Run git @('branch', '-M', 'main')

# ---------------------------------------------------------------- GitHub repository
Step "Preparing GitHub repository $full"
gh repo view $full *> $null
$exists = ($LASTEXITCODE -eq 0)

if (-not $exists) {
    Run gh @('repo', 'create', $full, "--$visibility", '--description', $description, '--source', '.', '--remote', 'origin')
}
else {
    Write-Host "Repository $full already exists; pushing to it."
    $remotes = git remote
    if ($remotes -notcontains 'origin') {
        Run git @('remote', 'add', 'origin', "https://github.com/$full.git")
    }
}

Step 'Pushing'
Run git @('push', '-u', 'origin', 'main')

# topics are cosmetic: do not fail the script if this does not work
gh repo edit $full --add-topic 'ham-radio,com0com,virtual-com-port,serial-over-tcp,windows,dotnet,csharp,winforms' *> $null

# ---------------------------------------------------------------- release
if ($Release) {
    Step "Building release v$Version"
    Need 'dotnet' 'Install the .NET SDK: https://dotnet.microsoft.com/download'

    if (Get-Process -Name 'ComTcpBridge' -ErrorAction SilentlyContinue) {
        Fail 'ComTcpBridge is still running. Exit it from the tray menu and run this script again.'
    }

    Run dotnet @('publish', '-c', 'Release', '-r', 'win-x64', '--self-contained', 'false',
                 '-p:PublishSingleFile=true', '-o', 'publish')

    $exe = Join-Path $PSScriptRoot 'publish\ComTcpBridge.exe'
    if (-not (Test-Path $exe)) { Fail "Build output not found: $exe" }
    $hash = (Get-FileHash -Path $exe -Algorithm SHA256).Hash
    $tag = "v$Version"

    $notes = @"
ComTcpBridge $Version

Windows tray app that connects a virtual COM port (created with com0com) to a remote TCP address.

**Requirements**
- Windows 10/11 x64
- com0com installed (see the README for download links)
- .NET 8 Desktop Runtime
- The app asks for administrator rights (UAC) when it starts

**Notes**
- The executable is not code-signed, so Windows SmartScreen may show a warning.
- SHA-256 of ComTcpBridge.exe: $hash

See the README for usage and configuration.
"@
    $notesFile = Join-Path ([IO.Path]::GetTempPath()) 'ComTcpBridge-release-notes.md'
    [IO.File]::WriteAllText($notesFile, $notes, (New-Object System.Text.UTF8Encoding($false)))

    Step "Publishing release $tag"
    try {
        Run gh @('release', 'create', $tag, $exe, '--repo', $full, '--title', "ComTcpBridge $Version", '--notes-file', $notesFile)
    }
    finally {
        Remove-Item -LiteralPath $notesFile -ErrorAction SilentlyContinue
    }
}

Write-Host ''
Write-Host "Done: https://github.com/$full" -ForegroundColor Green
if ($Release) { Write-Host "Release: https://github.com/$full/releases/tag/v$Version" -ForegroundColor Green }
