param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$cache = Split-Path $Destination
function Get-PlayerPackage([string]$name, [string]$url, [string]$digest) {
    $file = Join-Path $cache $name
    if (!(Test-Path -LiteralPath $file)) { Invoke-WebRequest $url -OutFile $file }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $digest) { throw "Checksum mismatch for $name" }
    return $file
}
$dll=Join-Path $Destination 'libmpv-2.dll'
if (!(Test-Path -LiteralPath $dll)) {
    $file=Get-PlayerPackage 'libmpv.7z' 'https://github.com/shinchiro/mpv-winbuild-cmake/releases/download/20261210/mpv-dev-x86_64-20261210-git-afd386480c.7z' '9f7cb0c52e4e1297aa5ab2e33fe59273b81646a8d93b9361042d8d4c875d3af5'
    & "$env:ProgramFiles\7-Zip\7z.exe" e $file libmpv-2.dll "-o$Destination" -aos
    if ($LASTEXITCODE) { throw 'Cannot extract libmpv' }
}
if ((Get-FileHash -LiteralPath $dll).Hash -ne '0CDEA144D82472C0FA7B74E6184D30CBEA123D2BCAD9F4F8DEC9BDED4FCCB62A') { throw 'Unexpected libmpv binary' }
$archive=Get-PlayerPackage 'Anime4K.zip' 'https://github.com/bloc97/Anime4K/releases/download/v4.0.1/Anime4K_v4.0.zip' '139CD282086457C5ADC79CAF7B75B8B825091D71C9B54958C18745FEA62D7ED7'
Expand-Archive -LiteralPath $archive -DestinationPath "$Destination\Shaders" -Force
