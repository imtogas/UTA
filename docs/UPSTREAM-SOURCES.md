# UTA 2.1.1 · dependency review

2.1.1 reads public releases without a GitHub token. The change adds no runtime packages. The open items below still apply. The official source asset includes the additional archives, which GitHub's automatic repository archives omit.

The optional New Genesis artwork was generated for this theme. UTA is an independent fan project, unaffiliated with One Piece or its rights holders. Character and artwork rights have not been cleared for redistribution.

The evidence below covers the 1.7.4 baseline. The private 1.8.0 build adds an opt-in updater using .NET and Windows account protection. No new third-party package was introduced. Source review remains open. The 1.8.0 installer and live update path need separate validation.

Source revision uta-1.7.4-share. For the SHA-256 inventory of 38 additional archives see docs/release-172.sha256 inside the source zip. The archives themselves are in corresponding-upstream. An archive hash identifies a file, not the exact contents of a linked DLL.

## Evidence from the Windows x64 files

- OBS 32.2.2 CMakePresets.json selects obs-deps 2026-07-15. Its FFmpeg script pins 38b88335 (8.1.2). The x264 DLL reports 0.164.3106 eaa68fa. The SRT, libpng, libvpx, LAME and Theora archives match the recipe checksums. The librist archive is pinned to 809390b3. Included the libdshowcapture submodule at 88786383, AMF headers checked as Git blobs against afed28d, and notices from obs-deps.
- The shinchiro release 20261210 asset digest matches tools/player-runtime.ps1. libmpv-2.dll matches the pinned DLL digest and reports mpv afd386480 with a separate FFmpeg N-129782-ga08586ab6. The bundle includes both FFmpeg sources. Embedded identifiers also indicate libplacebo bd81996, Opus 2afd661, VPX ae5ba64a, AOM d273e34f and SDL 0000a4b0.
- The winbuild recipes enable GPL and version3 in FFmpeg but use floating repository revisions for multiple dependencies. The public build log endpoint returned HTTP 403 and the rolling log now represents another date. No complete pinned build manifest was verified for e.g. x265, libass or Rubber Band. No claim of complete corresponding source.
- AnitomySharp 0.2.0 is accompanied by MPL 2.0 and a source snapshot from 2018-04-26 (06dd74a). The NuGet metadata does not specify an exact commit. Check equivalence before redistribution.
- Keep all upstream notices. The Gaming illustration includes third-party Riot artwork described in THIRD-PARTY-NOTICES.md. Check applicability of https://www.riotgames.com/en/legal to this fork, along with original audio and other supplied assets.
- Visual C++ Redistributable installer excluded. Download from Microsoft if required. UTA binaries are unsigned.

## Local evidence for 1.7.4 and 1.8.0-dev.1

The 1.7.4 installer (SHA-256 `2AAAE178D7AC389A5BAC3C4D3A3F8DE9F24650593451B18FAA6CA8F57D880505`) detected the missing prerequisite in Windows Sandbox build 26100. After installing the Microsoft runtime in the guest, installation, version verification, Home startup with libmpv unloaded, and uninstall retaining the test database succeeded. The guest log is local to the build machine at `dist/qa/clean174/result/result.txt`. No 1.8 installer was tested.

Compared the 1.7.4 Portable archive to Dev build aa20a45 by SHA-256. Of 724 shared files, 721 matched. Only UTA.exe, UTA.dll and UTA.deps.json differed. Six additional Portable entries were the two profile markers, three documentation files and the OBS dependency notices. Keep those notices in the distribution.

The [NuGet inventory](nuget-1.8.0-dev.1.csv) lists 17 packages and runtime packs from the Dev dependency manifest. The SHA-256 column covers the complete local package archive. LicenseOrFile is the license expression, URL or file name declared by the package. The repository revision column comes from the package metadata and is absent for WebView2 and AnitomySharp. The AnitomySharp DLL matches the netcoreapp2.0 file in the 0.2.0 package byte for byte. This does not resolve the source snapshot question above. The NuGet inventory does not cover native dependencies linked inside libmpv or OBS.

| Observed Windows x64 runtime | Local evidence and outstanding checks |
|---|---|
| Kairos 1.2.4 / UTA | GPL-2.0-or-later. Preserve BasilForge and contributor copyright, modified source history and build scripts. See [original notices](../THIRD-PARTY-NOTICES.md). |
| OBS 32.2.2 and plug-ins | obs.dll reports 32.2.2. Notices identify GPL-2.0-or-later. Match exact OBS dependency builds and patches to shipped DLLs. |
| FFmpeg n8.1.2 | avcodec-62.dll reports GPL version 3 or later through avcodec_license(). Configuration includes --enable-version3, --enable-gpl, libx264, libaom, libsvtav1, libtheora, libmp3lame, libopus, libvorbis, libvpx, librist and libsrt. Review these exact builds together. [FFmpeg guidance](https://ffmpeg.org/legal.html). |
| libmpv v0.42.0-269-gafd386480 | Embedded shinchiro build. Default GPL-2.0-or-later in [mpv notice](../licenses/mpv-Copyright.txt). Do not assume an LGPL-only build. Verify embedded FFmpeg and other static dependencies separately. |
| Other components | [Managed dependencies](../src/UTA/UTA.csproj), [runtime notices](../THIRD_PARTY_LICENSES.md), [original list](../THIRD-PARTY-NOTICES.md), [license files](../licenses/). AnitomySharp 0.2.0, MPL-2.0. No new UI runtime. |

GPLv2 is in LICENSE and the GPLv3 text is also present as licenses/FSRCNNX.txt. Verify license compatibility for the combined binaries, attribution and source obligations, including build and installation scripts, before approval. The 1.7.4 archive inspection and Sandbox run are complete. Signing and source review remain open. See [GNU GPLv3, section 6](https://www.gnu.org/licenses/gpl-3.0.html#section6).

The self-contained .NET runtime and SDK files have separate notices. The shaders are supplied in source form in the runtime. The UTA tree includes FSRCNNX and the pinned Anime4K retrieval script.

Sources: [libmpv Windows release](https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261210), [mpv source](https://github.com/mpv-player/mpv/tree/afd386480c), [OBS Studio release](https://github.com/obsproject/obs-studio/releases/tag/32.2.2), [GNU GPL v3 section 6](https://www.gnu.org/licenses/gpl-3.0.html#section6), [Microsoft VC++ redistribution guidance](https://learn.microsoft.com/en-us/cpp/windows/redistributing-visual-cpp-files).
