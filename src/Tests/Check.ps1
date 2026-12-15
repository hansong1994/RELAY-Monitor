[CmdletBinding()]
param([string]$ContractDir, [string]$Destination = $env:TEMP)
$ErrorActionPreference = 'Stop'
$work = Join-Path ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Destination)) ('relay-compat-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$tool = Join-Path $work 'CheckCompatibility.exe'
& "$PSScriptRoot\..\Build.ps1" -OutFile $tool -CompatibilityCheck -ContractDir $ContractDir
Push-Location -LiteralPath $work
try {
    & $tool
    if ($LASTEXITCODE) { throw "Compatibility checks failed. See $work." }
} finally { Pop-Location }
Write-Output "Compatibility checks passed. Test-only WPF renders: $work"
