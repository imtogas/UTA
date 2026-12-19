# Reuse only the matching OBS distribution, never Kairos binaries or per-user data.
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$Source = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Kairos\current')
)
$ErrorActionPreference = 'Stop'
if ((Get-Content -LiteralPath "$Source\libobs-version.txt" -Raw).Trim() -ne '32.2.2') {
    throw 'Expected the OBS 32.2.2 runtime from Kairos 1.2.4. For standalone OBS use stage-runtime.ps1.'
}
$root = (Resolve-Path -LiteralPath $Source).Path
$dest = (Resolve-Path -LiteralPath $Destination).Path
if ($dest.StartsWith($root,[StringComparison]::OrdinalIgnoreCase)) { throw 'Choose a separate destination.' }
$native = @(
    'avcodec-62.dll','avdevice-62.dll','avfilter-11.dll','avformat-62.dll','avutil-60.dll',
    'libcurl.dll','libobs-d3d11.dll','libobs-winrt.dll','librist.dll','libx264-164.dll',
    'obs-amf-test.exe','obs-ffmpeg-mux.exe','obs-nvenc-test.exe','obs-qsv-test.exe','obs.dll',
    'srt.dll','swresample-6.dll','swscale-9.dll','w32-pthreads.dll','zlib.dll'
)
$files = @($native | ForEach-Object { Get-Item -LiteralPath (Join-Path $root $_) })
$files += @(Get-ChildItem -LiteralPath "$root\data","$root\obs-plugins" -Recurse -File)
foreach ($file in $files) {
    if ($file.Extension -in '.dll','.exe') {
        $sig = Get-AuthenticodeSignature -LiteralPath $file.FullName
        if ($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notmatch '\bOBS Project\b') {
            throw "Invalid OBS signature for $file"
        }
    }
}
foreach ($file in $files) {
    $target = Join-Path $dest ($file.FullName.Substring($root.Length + 1))
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
    Copy-Item -LiteralPath $file.FullName -Destination $target -Force
}
Copy-Item -LiteralPath "$root\libobs-version.txt" -Destination $dest
"Staged OBS 32.2.2 ($($files.Count) files)"
