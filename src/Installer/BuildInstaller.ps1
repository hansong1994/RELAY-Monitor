[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$AppPath,
    [Parameter(Mandatory=$true)][string]$ReadmePath,
    [Parameter(Mandatory=$true)][string]$LicensePath,
    [Parameter(Mandatory=$true)][string]$OutFile,
    [string]$SourcePath
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$dest = [IO.Path]::GetFullPath($OutFile)
if ([IO.Path]::GetExtension($dest) -ne '.exe') { throw 'OutFile must be a Windows EXE.' }
$payload = [ordered]@{ 'Relay.exe'=$AppPath; 'README.md'=$ReadmePath; 'LICENSE.md'=$LicensePath }
if ($SourcePath) { $payload['Relay-Source.zip'] = $SourcePath }
foreach ($key in @($payload.Keys)) {
    $file = Get-Item -LiteralPath $payload[$key] -ErrorAction Stop
    if ($file.PSIsContainer -or !$file.Length -or $file.FullName -eq $dest) { throw "Invalid input file for $key." }
    $payload[$key] = $file.FullName
}
$folder = [IO.Path]::GetDirectoryName($dest)
[void][IO.Directory]::CreateDirectory($folder)
$temp = Join-Path $folder ('.relay-build-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($temp)
$baseArgs = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001',
    "/resource:$PSScriptRoot\..\Endfield.svg,Endfield.svg","/win32icon:$PSScriptRoot\..\Relay.ico","/win32manifest:$PSScriptRoot\Setup.manifest")
foreach ($lib in @('System','System.Core','System.Xaml','System.Xml','System.Windows.Forms','Microsoft.CSharp')) {
    $baseArgs += "/r:$framework\$lib.dll"
}
foreach ($lib in @('WindowsBase','PresentationCore','PresentationFramework')) {
    $baseArgs += "/r:$framework\WPF\$lib.dll"
}
$code = @("$PSScriptRoot\..\PlatformSupport.cs","$PSScriptRoot\Deploy.cs","$PSScriptRoot\InstallPath.cs","$PSScriptRoot\Links.cs","$PSScriptRoot\Shell.cs","$PSScriptRoot\Wizard.cs")
try {
    # Stage inputs under fixed ASCII names. CSC uses commas in its resource syntax.
    foreach ($key in $payload.Keys) {
        [IO.File]::Copy($payload[$key], (Join-Path $temp $key), $false)
    }
    Push-Location -LiteralPath $temp
    try {
        & $csc @baseArgs '/define:REMOVE' '/out:Uninstall.exe' @code
        if ($LASTEXITCODE) { throw 'Uninstaller compilation failed.' }
        $payload['Uninstall.exe'] = 'Uninstall.exe'
        $lines = @()
        $assets = @()
        foreach ($key in $payload.Keys) {
            $file = Get-Item -LiteralPath (Join-Path $temp $key)
            $hash = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
            $lines += $key + '|' + $file.Length + '|' + $hash
            $assets += "/resource:$key,Payload.$key"
        }
        [IO.File]::WriteAllLines((Join-Path $temp 'Contents.txt'), [string[]]$lines, [Text.Encoding]::ASCII)
        & $csc @baseArgs '/out:Setup.exe' '/resource:Contents.txt,Payload.List' @assets @code
        if ($LASTEXITCODE) { throw 'Setup compilation failed.' }
    } finally { Pop-Location }
    [IO.File]::Copy((Join-Path $temp 'Setup.exe'), $dest, $true)
    Write-Output "Built $dest"
    Write-Output ('SHA256  ' + (Get-FileHash -LiteralPath $dest -Algorithm SHA256).Hash)
} finally {
    foreach ($key in @($payload.Keys) + @('Contents.txt','Setup.exe','Uninstall.exe')) {
        [IO.File]::Delete((Join-Path $temp $key))
    }
    [IO.Directory]::Delete($temp, $false)
}
