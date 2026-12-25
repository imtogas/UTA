#Requires -Version 7
param(
    [string]$Iscc,
    [ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version = '2.1.3',
    [switch]$InstallerOnly
)
$ErrorActionPreference='Stop'
[Diagnostics.Process]::GetCurrentProcess().PriorityClass='BelowNormal'
$repo=Split-Path $PSScriptRoot
$stage=Join-Path $repo 'dist\release-work\runtime'
$out=Join-Path $repo "dist\Release\UTA-$Version-Share"
if(!$Iscc){$Iscc=Join-Path $repo 'dist\release-tools\Inno\ISCC.exe'}
[void][IO.Directory]::CreateDirectory($out)
$commit=git -C $repo rev-parse "uta-$Version-share"
if($LASTEXITCODE){throw "Tag uta-$Version-share must identify the release source"}
$exe=Get-Item -LiteralPath "$stage\UTA.exe"
if($exe.VersionInfo.ProductVersion -ne "$Version+$commit"){throw 'Publish the tagged release before packaging'}
$inputs=foreach($line in Get-Content "$repo\docs\release-172.sha256"){
    if($line -notmatch '^([0-9A-F]{64})  ((?:review-172|upstream)/[A-Za-z0-9._-]+\.(?:tar\.gz|zip))$'){throw "Invalid upstream manifest"}
    $expected=$Matches[1]
    $file=Get-Item -LiteralPath "$repo\dist\release-work\$($Matches[2])"
    if((Get-FileHash -LiteralPath $file.FullName).Hash -ne $expected){throw "Source mismatch $file"}
    $file
}
if(!$inputs){throw 'Missing upstream sources'}
Copy-Item -LiteralPath "$repo\licenses\OBS-Dependency-Notices.txt" -Destination "$stage\licenses" -Force
$names=@(Get-Content "$PSScriptRoot\beta-files.txt")
$extras=@('licenses/OBS-Dependency-Notices.txt','UTA.release','START-HERE.md','RELEASE-NOTES.md','UPSTREAM-SOURCES.md')
[IO.File]::WriteAllText("$stage\UTA.release","UTA Release $Version")
Copy-Item -LiteralPath "$repo\RELEASE-GUIDE.md" -Destination "$stage\START-HERE.md" -Force
Copy-Item -LiteralPath "$repo\RELEASE-NOTES.md","$repo\docs\UPSTREAM-SOURCES.md" -Destination $stage -Force
$files=Get-ChildItem -LiteralPath $stage -File -Recurse -Force
$paths=$files|ForEach-Object{[IO.Path]::GetRelativePath($stage,$_.FullName).Replace('\','/')}
$diff=Compare-Object ($names+$extras) $paths
if($diff){$diff|Select-Object -First 25;throw 'Release runtime inventory changed'}
foreach($f in $files){
    if($f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw 'Do not include junctions or linked runtime entries'}
    if($f.Extension -eq '.wav'){
        $origin=if($f.Directory.Name -eq 'sounds'){'Sounds'}else{'TrophyTheme'}
        if((Get-FileHash -LiteralPath $f.FullName).Hash -ne (Get-FileHash -LiteralPath "$repo\src\UTA\Assets\$origin\$($f.Name)").Hash){throw 'Unexpected audio file'}
    }
}
$assembly=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$stage\UTA.dll"))
if($assembly -match 'RunCheck|CheckBeta3|CheckPolish|LibraryCheck'){throw 'Development tests are present in the binary'}

if (!$InstallerOnly) {
    $portable=Join-Path $out "UTA-$Version-Portable.zip"
    $temporary="$portable.part"
    if(Test-Path -LiteralPath $temporary){throw "Incomplete archive exists: $temporary"}
    $z=[IO.Compression.ZipFile]::Open($temporary,[IO.Compression.ZipArchiveMode]::Create)
    try{
        foreach($f in $files){
            $name=[IO.Path]::GetRelativePath($stage,$f.FullName).Replace('\','/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$f.FullName,$name,[IO.Compression.CompressionLevel]::Fastest)
        }
        $marker=$z.CreateEntry('UTA.portable')
        $writer=[IO.StreamWriter]::new($marker.Open())
        try{$writer.WriteLine('UTA portable profile')}finally{$writer.Dispose()}
    }finally{$z.Dispose()}
    [IO.File]::Move($temporary,$portable,$true)
}

& $Iscc "/DUtaVersion=$Version" "/DUtaRuntime=$stage" "/DOutDir=$out" "$repo\installer\UTA.iss"
if($LASTEXITCODE){throw 'Inno Setup failed'}

$source=Join-Path $out "UTA-$Version-Source.zip"
git -C $repo -c core.autocrlf=false -c core.eol=lf archive --format=zip -1 "--output=$source" $commit
if($LASTEXITCODE){throw 'Source export failed'}
$z=[IO.Compression.ZipFile]::Open($source,[IO.Compression.ZipArchiveMode]::Update)
try{
    foreach($f in $inputs){
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$f.FullName,"corresponding-upstream/$($f.Name)",[IO.Compression.CompressionLevel]::NoCompression)
    }
}finally{$z.Dispose()}
Copy-Item -LiteralPath "$repo\LICENSE","$repo\THIRD-PARTY-NOTICES.md","$repo\THIRD_PARTY_LICENSES.md","$repo\README.md","$repo\RELEASE-NOTES.md","$repo\RELEASE-GUIDE.md","$repo\docs\UPSTREAM-SOURCES.md" -Destination $out -Force
Get-ChildItem -LiteralPath $out -File | Where-Object Extension -in '.exe','.zip' | Sort-Object Name | Get-FileHash |
    ForEach-Object {"$($_.Hash)  $([IO.Path]::GetFileName($_.Path))"} | Set-Content -LiteralPath "$out\SHA256SUMS.txt" -Encoding ascii
Get-ChildItem -LiteralPath $out -File | Select-Object Name,Length
