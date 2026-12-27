#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName='Install')]
param(
 [Parameter(Mandatory)][ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9.:_-]{0,127}$')][string]$Serial,
 [Parameter(Mandatory,ParameterSetName='Install')][string]$Apk,
 [Parameter(Mandatory,ParameterSetName='Install')][ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$Sha256,
 [Parameter(Mandatory,ParameterSetName='Activate')][ValidatePattern('^IS1\.[A-Za-z0-9_-]{80,110}$')][string]$License,
 [Parameter(Mandatory,ParameterSetName='Request')][switch]$Request,
 [string]$Adb='adb.exe'
)
$ErrorActionPreference='Stop'
$tool=(Get-Command -Name $Adb -CommandType Application | Select-Object -First 1).Source
if(!$tool){throw 'Android Platform Tools required.'}
function Invoke-IndieDevice {
 param([string[]]$Command)
 $lines=& $tool -s $Serial @Command
 if($LASTEXITCODE -ne 0){throw 'ADB failed. Check the selected device and authorization.'}
 return ($lines -join [Environment]::NewLine).Trim()
}
if($PSCmdlet.ParameterSetName -eq 'Install'){
 $file=Get-Item -LiteralPath $Apk
 if($file.Extension -ne '.apk' -or (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne $Sha256){throw 'APK checksum mismatch.'}
}
if((Invoke-IndieDevice @('get-state')) -ne 'device'){throw 'Device unavailable.'}
if((Invoke-IndieDevice @('shell','getprop','ro.build.version.sdk')) -ne '34'){throw 'This build requires Android TV 14.'}
if((Invoke-IndieDevice @('shell','pm','list','features')) -notmatch 'feature:android\.software\.leanback\b'){throw 'TV interface required.'}
if($PSCmdlet.ParameterSetName -eq 'Install'){
 $result=Invoke-IndieDevice @('install','-r',$file.FullName)
 if($result -notmatch '(?m)^Success\s*$'){throw 'Installation failed.'}
}
$call=@('shell','content','call','--uri','content://studio.indiesoft.tv.activation','--method')
if($PSCmdlet.ParameterSetName -eq 'Activate'){
 $result=Invoke-IndieDevice ($call+@('activate','--arg',$License))
 if($result -notmatch 'activated=true\b'){throw 'License not accepted.'}
 Write-Output 'Activated. Open Indie Soft from Apps.'
}else{
 $result=Invoke-IndieDevice ($call+@('request'))
 if($result -notmatch 'request=(IST1\.[a-f0-9]{64})\b'){throw 'No activation request returned.'}
 Write-Output $Matches[1]
}
