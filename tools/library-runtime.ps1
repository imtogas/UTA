#Requires -Version 7
$ErrorActionPreference='Stop'
$cache=Join-Path (Split-Path $PSScriptRoot) 'dist\libraries'
[void][IO.Directory]::CreateDirectory($cache)
$package=Join-Path (Split-Path $PSScriptRoot) 'dist\packages\anitomysharp.0.2.0.nupkg'
[void][IO.Directory]::CreateDirectory((Split-Path $package))
if(!(Test-Path -LiteralPath $package)){ Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/anitomysharp/0.2.0/anitomysharp.0.2.0.nupkg' -OutFile $package }
if ((Get-FileHash -LiteralPath $package).Hash -ne 'F54DA20C87FACB024BC445519710C8797437262BB37626B7C093DA76D5ADD2D2'){ throw 'Unverified AnitomySharp' }
$zip=[IO.Compression.ZipFile]::OpenRead($package)
try { [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry("lib/netcoreapp2.0/AnitomySharp.dll"),"$cache\AnitomySharp.dll",$true) }
finally { $zip.Dispose() }

