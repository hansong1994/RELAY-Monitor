param([string]$OutFile = (Join-Path $PSScriptRoot 'Relay.exe'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$refs = @('System','System.Core','System.Management','System.ServiceProcess','System.Drawing','System.Windows.Forms','System.Xaml','System.Xml','System.Web.Extensions','System.IO.Compression','System.IO.Compression.FileSystem','System.Net.Http')
$wpf = @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationClient','UIAutomationTypes')
$refs += @('System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime','System.Numerics','System.Numerics.Vectors')
$arguments = @('/nologo','/target:winexe','/platform:x64','/optimize+','/codepage:65001','/main:Relay.Program',"/out:$OutFile","/win32manifest:$PSScriptRoot\Relay.manifest","/win32icon:$PSScriptRoot\Relay.ico","/resource:$PSScriptRoot\Endfield.jpg,Endfield.jpg","/resource:$PSScriptRoot\Endfield.svg,Endfield.svg","/resource:$PSScriptRoot\Relay.ico,Relay.ico","/resource:$PSScriptRoot\Styles.xaml,Styles.xaml","/resource:$PSScriptRoot\ThirdParty\ExplorerTAP.dll,ExplorerTAP.dll","/resource:$PSScriptRoot\ThirdParty\LICENSE.md,LICENSE.md")
$arguments += "/resource:$PSScriptRoot\ThirdParty\GeoNames\cities.bin,GeoNames.cities.bin"
$kitDir=Join-Path ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($OutFile))) ('kit-'+[guid]::NewGuid().ToString('N'))
& "$PSScriptRoot\Service\BuildService.ps1" -Destination $kitDir
$arguments += "/resource:$kitDir\RelaySensorSetup.exe,RelaySensorSetup.exe"
$arguments += "/resource:$PSScriptRoot\ThirdParty\Atrium\LICENSE.txt,Atrium.LICENSE.txt"
foreach ($asset in Get-ChildItem -LiteralPath "$PSScriptRoot\Gallery" -File -Filter 'v1.*' | Where-Object { $_.Extension -in '.png','.jpg' }) {
    $arguments += "/resource:$($asset.FullName),Gallery.$($asset.Name)"
}
$catalogPath = Join-Path $PSScriptRoot 'Avatars\avatars.json'
$catalog = @(Get-Content -LiteralPath $catalogPath -Encoding UTF8 -Raw | ConvertFrom-Json)
if ($catalog.key -notcontains 'sweetpie') { throw 'Missing initial avatar.' }
$arguments += "/resource:$catalogPath,Avatars.avatars.json"
foreach ($entry in $catalog) {
    if ($entry.key -notmatch '^[a-z0-9_-]{1,64}$' -or $entry.file -cne "$($entry.key).png") { throw 'Invalid avatar key.' }
    $file = Join-Path "$PSScriptRoot\Avatars" $entry.file
    if ((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $entry.sha256) { throw "Avatar checksum failed: $file" }
    $arguments += "/resource:$file,Avatars.$($entry.file)"
}
foreach ($lib in $refs) { $arguments += "/reference:$framework\$lib.dll" }
foreach ($lib in $wpf) { $arguments += "/reference:$framework\WPF\$lib.dll" }
foreach ($ns in @('UI','System','Graphics','Foundation','Devices','Security','Media','Storage')) { $arguments += "/reference:$env:windir\System32\WinMetadata\Windows.$ns.winmd" }
$arguments += (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs').FullName
& $csc @arguments
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
Get-ChildItem -LiteralPath $kitDir -File | Remove-Item -Force
Remove-Item -LiteralPath $kitDir
Write-Output "Built $OutFile"
