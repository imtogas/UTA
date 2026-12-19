#Requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [switch]$UploadDraft
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dir=Join-Path $root "dist/Release/UTA-$Version-Share"
$tag="uta-$Version-share"
$commit=git -C $root rev-parse --verify "refs/tags/$tag^{commit}"
if($LASTEXITCODE){throw 'No matching UTA release tag.'}
$names=@("UTA-$Version-Setup.exe","UTA-$Version-Source.zip","UTA-$Version-Portable.zip")
$sums=Join-Path $dir 'SHA256SUMS.txt'
$lines=@(Get-Content -LiteralPath $sums)
if($lines.Count -ne 3){throw 'Expected exactly three release hashes.'}
foreach($name in $names){
    $hash=(Get-FileHash -LiteralPath (Join-Path $dir $name) -Algorithm SHA256).Hash
    if("$hash  $name" -cnotin $lines){throw "Checksum mismatch for $name"}
}
$archive=[IO.Compression.ZipFile]::OpenRead((Join-Path $dir $names[1]))
try{
    if(!$archive.GetEntry('src/UTA/UTA.csproj') -or !$archive.GetEntry('LICENSE')){throw 'Missing source or license.'}
    foreach($line in Get-Content -LiteralPath "$root/docs/release-172.sha256"){
        $digest,$relative=$line -split '  ',2
        $entry=$archive.GetEntry("corresponding-upstream/$([IO.Path]::GetFileName($relative))")
        if(!$entry){throw "Missing $relative"}
        $stream=$entry.Open()
        try{if((Get-FileHash -InputStream $stream).Hash -ne $digest){throw "Invalid $relative"}}
        finally{$stream.Dispose()}
    }
}finally{$archive.Dispose()}
$files=foreach($name in ($names+@('SHA256SUMS.txt','LICENSE','RELEASE-GUIDE.md','THIRD-PARTY-NOTICES.md','THIRD_PARTY_LICENSES.md','UPSTREAM-SOURCES.md'))){
    $f=Get-Item -LiteralPath (Join-Path $dir $name)
    if($f.PSIsContainer -or $f.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Unexpected release entry $name"}
    $f.FullName
}
"Local checks complete for $tag ($commit). No license clearance implied."
if(!$UploadDraft){return}
# Never use the working tree's upstream remote. Upload individual allowlisted files only.
$repo='imtogas/UTA'
$owner=gh api user --jq .login
if($LASTEXITCODE -or $owner -cne 'imtogas'){throw 'Authenticate GitHub CLI as the UTA owner.'}
$target=gh api "repos/$repo" | ConvertFrom-Json
if($LASTEXITCODE -or $target.id -ne 1503416863 -or $target.private -ne $false -or $target.full_name -ine $repo){throw 'Expected the official public UTA repository.'}
gh release create "v$Version" @files --repo $repo --draft --title "UTA $Version" --notes "Windows x64 · UTA $Version · source revision $commit"
if($LASTEXITCODE){throw 'Draft creation failed. Check for a partial draft before retrying.'}
