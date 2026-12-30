param([string]$GameDir=(Split-Path $PSScriptRoot -Parent),[switch]$Install)
$ErrorActionPreference='Stop'
$GameDir=(Resolve-Path -LiteralPath $GameDir).Path
$loader=if(Test-Path -LiteralPath "$GameDir/cmmdx256/core"){"$GameDir/cmmdx256"}else{"$GameDir/BepInEx"}
if(!(Test-Path -LiteralPath "$loader/interop/Assembly-CSharp.dll")){throw 'Start Granny 1.3.5 with BepInEx first.'}
dotnet build "$PSScriptRoot/Orphans.csproj" -c Release "-p:GameDir=$GameDir" --nologo
if($LASTEXITCODE){throw 'Build failed'}
if($Install){
    if(Get-Process Granny -ErrorAction SilentlyContinue){throw 'Close Granny before installing.'}
    Copy-Item -LiteralPath "$PSScriptRoot/bin/Release/net6.0/Orphans.dll" -Destination "$loader/plugins/Orphans.dll" -Force
}
