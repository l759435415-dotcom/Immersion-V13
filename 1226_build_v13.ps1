param([string]$Output = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Install .NET Framework 4.8 on x64 Windows.' }
[void][IO.Directory]::CreateDirectory($Output)
$target = Join-Path $Output '1226_Immersion_v13.exe'
$options = @('/nologo','/target:winexe','/optimize+','/platform:x64','/codepage:65001','/utf8output',"/out:$target")
$options += "/win32manifest:$PSScriptRoot\assets\1226_Immersion_v13.manifest"
$options += "/win32icon:$PSScriptRoot\assets\1226_DesktopIcon_v13.ico"
$options += "/resource:$PSScriptRoot\assets\1226_DesktopIcon_v13.ico,Immersion.Desktop.ico"
foreach ($lib in 'WindowsBase','PresentationCore','PresentationFramework') {
    $options += "/reference:$fw\WPF\$lib.dll"
}
$options += '/reference:System.Xaml.dll','/reference:System.Drawing.dll','/reference:System.Core.dll','/reference:Accessibility.dll','/reference:System.Windows.Forms.dll','/reference:Microsoft.CSharp.dll'
$options += '/reference:System.Web.Extensions.dll','/reference:System.Net.Http.dll'
$options += '/reference:System.Management.dll'
foreach($lib in 'Windows.Media','Windows.Foundation','Windows.Storage','Windows.Graphics','Windows.Devices','Windows.Networking') {
    $options+="/reference:$env:windir\System32\WinMetadata\$lib.winmd"
}
foreach($lib in 'System.Runtime','System.Runtime.WindowsRuntime','System.Runtime.InteropServices.WindowsRuntime','System.Collections','System.Threading.Tasks') {
    $options+="/reference:$fw\$lib.dll"
}
foreach($lib in 'UIAutomationClient','UIAutomationTypes') { $options+="/reference:$fw\WPF\$lib.dll" }
foreach ($i in 1..8) {
    $options += "/resource:$PSScriptRoot\assets\1226_scene$($i)_v1.jpg,scene$i"
}
$photos = @('雪山落日','挪威极光','纳米比亚沙丘','老挝云海')
for($i=0;$i -lt $photos.Count;$i++){
    $options += "/resource:$PSScriptRoot\assets\1226_$($photos[$i])_v1.jpg,scene$($i+9)"
}
$sources = (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs' -File).FullName
& $csc @options @sources
if ($LASTEXITCODE -ne 0) {throw 'Build failed.'}
Write-Output $target
