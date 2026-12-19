#Requires -Version 7
param(
    [string]$Kairos = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Kairos\current'),
    [string]$Obs,
    [switch]$Release,
    [string]$PackageSource = 'https://api.nuget.org/v3/index.json'
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot
$dest = Join-Path $repo $(if($Release){'dist\release-work\runtime'}else{'dist\UTA-Dev'})
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_CLI_HOME = Join-Path $repo 'dist\dev'
$env:NUGET_PACKAGES = Join-Path $repo 'dist\packages'
$cli = Join-Path $repo 'dist\sdk\dotnet.exe'
if (!(Test-Path -LiteralPath $cli)) { $cli = 'dotnet' }
if (Get-Process -Name UTA -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq "$dest\UTA.exe" }) {
    throw 'Close only the application at the build destination.'
}
# Remove only retired distribution files from this workspace's Dev output.
foreach ($relative in 'PresentMon.exe', 'licenses\PresentMon.txt') {
    $obsolete = Join-Path $dest $relative
    if (Test-Path -LiteralPath $obsolete -PathType Leaf) {
        foreach ($node in @($dest, (Split-Path -Parent $obsolete), $obsolete)) {
            if ((Get-Item -LiteralPath $node).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Unexpected link in the Dev distribution path: $node"
            }
        }
        Remove-Item -LiteralPath $obsolete
    }
}
[void][IO.Directory]::CreateDirectory($dest)
if($Release -and !(Test-Path -LiteralPath "$dest\libmpv-2.dll") -and (Test-Path -LiteralPath "$repo\dist\UTA-Dev\libmpv-2.dll")){
    Copy-Item -LiteralPath "$repo\dist\UTA-Dev\libmpv-2.dll" -Destination "$dest\libmpv-2.dll"
}
& "$PSScriptRoot\library-runtime.ps1"
& "$PSScriptRoot\player-runtime.ps1" -Destination $dest
& $cli publish "$repo\src\UTA" -c Release -r win-x64 --self-contained true -m:2 -o $dest --source $PackageSource -p:KairosDevTools=false "-p:UtaRelease=$($Release.IsPresent.ToString().ToLowerInvariant())" -p:DebugType=None -p:DebugSymbols=false --nologo
if ($LASTEXITCODE) { throw 'UTA publish failed.' }
if ($Obs) {
    if ((Get-Item -LiteralPath "$Obs\bin\64bit\obs.dll").VersionInfo.ProductVersion -notlike '32.2.2*') {
        throw 'Expected OBS Studio 32.2.2.'
    }
    & "$PSScriptRoot\stage-runtime.ps1" -Dest $dest -Obs $Obs
    if ($LASTEXITCODE) { throw 'OBS staging failed.' }
} else {
    & "$PSScriptRoot\uta-runtime.ps1" -Destination $dest -Source $Kairos
}
Copy-Item -LiteralPath "$repo\licenses" -Destination $dest -Recurse -Force
foreach ($pack in 'microsoft.netcore.app.runtime.win-x64', 'microsoft.windowsdesktop.app.runtime.win-x64') {
    $folder = Get-ChildItem -LiteralPath "$env:NUGET_PACKAGES\$pack" -Directory | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
    Get-ChildItem -LiteralPath $folder.FullName -File | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES|ThirdPartyNotices)' | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination "$dest\licenses\$pack-$($_.Name)" -Force
    }
}
if (Get-ChildItem -Path $dest -File -Recurse -Include '*.gguf','Kairos.exe','Kairos.dll') {
    throw 'Unexpected stale assets. Use a fresh dist\UTA folder.'
}
$voiceModels = @('embedding_model.onnx','melspectrogram.onnx','silero_vad.onnx')
if (@(Get-ChildItem -LiteralPath $dest -Recurse -File -Filter '*.onnx').Count -ne $voiceModels.Count) { throw 'Unexpected model count.' }
foreach ($name in $voiceModels) {
    if ((Get-FileHash -LiteralPath "$repo\src\UTA\Models\$name").Hash -ne (Get-FileHash -LiteralPath "$dest\models\$name").Hash) { throw "Bad Smart Save model $name" }
}
$bytes = (Get-ChildItem -LiteralPath $dest -Recurse -File | Measure-Object Length -Sum).Sum
Write-Output ("$dest\UTA.exe  ({0:N1} MiB)" -f ($bytes / 1MB))
