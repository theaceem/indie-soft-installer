$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force dist | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /optimize+ /win32icon:IndieSoft.ico /out:dist\IndieSoftSetup.exe /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:WPF\WindowsBase.dll /reference:System.Xaml.dll /reference:WPF\PresentationCore.dll /reference:WPF\PresentationFramework.dll /lib:"$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319" /resource:Wizard.xaml,Wizard.xaml /resource:server.json,ServerRouteFixture.json Installer.cs Wizard.cs Playlist.cs AdbEasy.cs XiaomiHome.cs RoutingManifest.cs BuildEndpoint.cs
if($LASTEXITCODE){throw 'Compile failed'}
$test=Start-Process -FilePath "$PSScriptRoot\dist\IndieSoftSetup.exe" -ArgumentList '--self-test' -WindowStyle Hidden -Wait -PassThru
if($test.ExitCode){throw 'Self-test failed'}
$sum=(Get-FileHash dist/IndieSoftSetup.exe -Algorithm SHA256).Hash.ToLowerInvariant()
"$sum  IndieSoftSetup.exe" | Set-Content dist/SHA256SUMS.txt -Encoding ascii
