[CmdletBinding()]
param([string]$Destination, [switch]$Test)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Destination) { $Destination = Join-Path $root 'artifacts' }
$dest = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)
if (-not (Test-Path -LiteralPath (Join-Path $root '.git'))) {
    throw 'Run this script from a Git checkout. For ZIP builds see docs/build.md.'
}
$changes = git -C $root status --porcelain -- src
if ($LASTEXITCODE -ne 0 -or $changes) {
    throw 'Commit changes under src before packaging so that the bundled source matches the build.'
}
$commit = git -C $root rev-parse --verify HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve HEAD.' }
$dest = Join-Path $dest ('2.18.0-' + $commit.Substring(0,8) + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss'))
if (Test-Path -LiteralPath $dest) { throw "Output directory already exists: $dest" }
[void][IO.Directory]::CreateDirectory($dest)
$archive = Join-Path $dest 'Relay-Source.zip'
git -C $root archive --format=zip --prefix=Relay-Source/ "--output=$archive" "$($commit):src"
if ($LASTEXITCODE -ne 0) { throw 'Source archive failed.' }
Expand-Archive -LiteralPath $archive -DestinationPath $dest
$src = Join-Path $dest 'Relay-Source'
$app = Join-Path $dest 'Relay.exe'
$setup = Join-Path $dest 'Relay-Setup-2.18.0-x64.exe'
& (Join-Path $src 'Build.ps1') -OutFile $app
$arguments = @{
    AppPath = $app
    ReadmePath = Join-Path $src 'README.md'
    LicensePath = Join-Path $src 'LICENSE.md'
    SourcePath = $archive
    OutFile = $setup
}
& (Join-Path $src 'Installer\BuildInstaller.ps1') @arguments
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash
[IO.File]::WriteAllText("$setup.sha256.txt", "$hash  " + [IO.Path]::GetFileName($setup) + [Environment]::NewLine, [Text.Encoding]::ASCII)
if ($Test) {
    & (Join-Path $src 'Tests\Check.ps1') -Destination (Join-Path $dest 'checks')
    & (Join-Path $src 'Installer\TestPackage.ps1') -InstallerPath $setup -SandboxPath (Join-Path $dest 'checks')
}
Write-Output "Package: $setup"
