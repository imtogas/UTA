# UTA  ·  Third-party software

UTA is a modified local fork of [Kairos 1.2.4 by BasilForge and contributors](https://github.com/BasilForge/Kairos/tree/b2b2a58d90565db9d9410cf8fb94f64d0597c35d), licensed under GPL-2.0-or-later. The modifications dated 2026-12-15 cover identity, first launch and import, data isolation, capture startup, optional captions, safety prompts and testing. See [LICENSE](LICENSE), [original notices](THIRD-PARTY-NOTICES.md) and [license texts](licenses/).

The original notices describe upstream releases. UTA uses the same OBS 32.2.2 runtime and FFmpeg build, Vortice, SharpGen, QRCoder, WebView2 SDK, ReShade build, fonts, stickers, icons and sounds. Its self-contained Windows package includes .NET runtime license and notice files under licenses.

Smart Save uses the original local openWakeWord feature models (Apache-2.0) and Silero VAD (MIT) with ONNX Runtime. See the original notices and bundled licenses for attribution. Optional editor caption downloads remain available on request.

## UTA Player

- [mpv](https://github.com/mpv-player/mpv/tree/afd386480c) is embedded via the client API. The Windows x64 libmpv-2.dll comes from the [shinchiro 20261210 build](https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261210). See [mpv Copyright](licenses/mpv-Copyright.txt) and [GPL](LICENSE). The runtime contains its own multimedia dependencies. Verify all corresponding build sources, options and dependency licenses before any distribution.
- The [Anime4K v4.0.1 GLSL pack](https://github.com/bloc97/Anime4K/releases/tag/v4.0.1) is by bloc97 under the [MIT license](licenses/Anime4K-MIT.txt).
- [FSRCNNX x2 8-0-4-1](https://github.com/igv/FSRCNN-TensorFlow/releases/tag/1.1) by igv is included as a GLSL file. The file header specifies LGPL 3.0 or later. See [LGPL](licenses/FSRCNNX-LGPL-3.0.txt) and the upstream [GPL](licenses/FSRCNNX.txt). No training tools are included.
- The UTA logo was traced from the supplied project artwork. The phrase is “Every moment has a rhythm.” These branding assets are separate from the upstream Kairos artwork.

UTA 1.7.2 changes through 2026-12-18 include workspace navigation, media library, player, capture controls and packaging. Additional OBS component notices are in licenses/OBS-Dependency-Notices.txt. See UPSTREAM-SOURCES.md for the scope of the source review.
