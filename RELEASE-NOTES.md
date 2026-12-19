# UTA 2.0.0

Windows 11 x64 · Capture & Studio, Media Player, and Media Library

- Capture can try another graphics adapter if D3D11 initialization fails. The monitor list is available before Capture starts.
- Library rescans now recover missing movies in nested folders while preserving viewing progress.
- The installed app checks for public releases without a GitHub account. Read the release notes and choose when to install.

**Upgrading from 1.8.x** requires a one-time manual installation. Save your replay, finish recording and exit UTA including the Capture tray icon. Run UTA-2.0.0-Setup.exe in the existing installation folder. Portable users should extract the portable archive separately.

The installer is unsigned. Check SHA256SUMS.txt before installation. If needed, install [Microsoft Visual C++ x64](https://aka.ms/vc14/vc_redist.x64.exe). The source package includes additional upstream archives. See UPSTREAM-SOURCES.md for open review items.

Capture & Studio based on Kairos by BasilForge & contributors.
