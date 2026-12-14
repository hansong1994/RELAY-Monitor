param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$kit = Join-Path $PSScriptRoot '..\ThirdParty\LibreHardwareMonitor\LibreHardwareMonitor.zip'
if ((Get-FileHash -Algorithm SHA256 -LiteralPath $kit).Hash -ne '086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001') { throw 'Unverified hardware monitor archive.' }
$root=(New-Item -ItemType Directory -Path $Destination).FullName
$dlls='LibreHardwareMonitorLib','BlackSharp.Core','DiskInfoToolkit','HidSharp','RAMSPDToolkit-NDD','System.Memory','System.Runtime.CompilerServices.Unsafe','System.Buffers','System.Numerics.Vectors'
$archive=[IO.Compression.ZipFile]::OpenRead($kit)
try {
    foreach($name in ($dlls | ForEach-Object { "$_.dll" }) + @('LibreHardwareMonitor.exe')){
        [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry($name),"$root\$name")
    }
} finally { $archive.Dispose() }
$entry=[Reflection.Assembly]::Load([IO.File]::ReadAllBytes("$root\LibreHardwareMonitor.exe"))
$stream=$entry.GetManifestResourceStream('LibreHardwareMonitor.Resources.PawnIO_setup.exe')
$file=[IO.File]::Open("$root\PawnIO_setup.exe",[IO.FileMode]::CreateNew)
try { $stream.CopyTo($file) } finally { $file.Dispose(); $stream.Dispose() }
if ((Get-FileHash -LiteralPath "$root\PawnIO_setup.exe").Hash -ne 'A3A46226C5E2824F4CDD42BE0EECBABFC672C86F7889710F5AB1E6AD385B47A0'){throw 'Unexpected PawnIO installer.'}
$opts=@('/nologo','/platform:x64','/target:winexe','/optimize+','/codepage:65001','/r:System.ServiceProcess.dll',"/win32icon:$PSScriptRoot\..\Relay.ico")
& $compiler @opts "/out:$root\RelaySensors.exe" "/r:$root\LibreHardwareMonitorLib.dll" "$PSScriptRoot\ProbeService.cs" "$PSScriptRoot\HardwareProbe.cs"
if($LASTEXITCODE){throw 'Service compiler error.'}
foreach($name in (@('RelaySensors.exe','PawnIO_setup.exe')+@($dlls | ForEach-Object { "$_.dll" }))){
    $opts+="/resource:$root\$name,$name"
}
& $compiler @opts "/out:$root\RelaySensorSetup.exe" "/win32manifest:$PSScriptRoot\Admin.manifest" "$PSScriptRoot\KitSetup.cs" "$PSScriptRoot\PreviousMonitor.cs"
if($LASTEXITCODE){throw 'Sensor installer compiler error.'}
