[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$InstallerPath,
    [Parameter(Mandatory=$true)][string]$SandboxPath
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$setup = (Get-Item -LiteralPath $InstallerPath -ErrorAction Stop).FullName
$work = Join-Path ([IO.Path]::GetFullPath($SandboxPath)) ('verify-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
$verify = Join-Path $work 'VerifyPackage.exe'
$options = @('/nologo','/target:exe','/platform:x64','/codepage:65001',"/out:$verify",'/r:System.Xaml.dll')
foreach ($lib in @('WindowsBase','PresentationCore','PresentationFramework')) {
    $options += "/r:$framework\WPF\$lib.dll"
}
& "$framework\csc.exe" @options '/r:Microsoft.CSharp.dll' "/win32manifest:$PSScriptRoot\Setup.manifest" "$PSScriptRoot\..\PlatformSupport.cs" "$PSScriptRoot\InstallPath.cs" "$PSScriptRoot\Deploy.cs" "$PSScriptRoot\Links.cs" "$PSScriptRoot\Verify.cs"
if ($LASTEXITCODE) { throw 'Verification tool compilation failed.' }
& $verify $setup $work
if ($LASTEXITCODE) { throw "Verification failed. See $work." }
Write-Output "Checks passed. Sandbox: $work"
