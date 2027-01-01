# UTA 2.1.9 for Windows 11 x64

## Install or upgrade

Download UTA-2.1.9-Setup.exe and verify its SHA-256 against SHA256SUMS.txt. This build is unsigned. If Setup requests the Microsoft Visual C++ x64 runtime, install it from [Microsoft](https://aka.ms/vc14/vc_redist.x64.exe) and run Setup again.

Upgrading from the private channel requires one manual installation. Save your replay, finish recording, and exit UTA and Capture from the system tray. Back up your profile and projects. Choose the existing installation folder. The installed profile remains in %LOCALAPPDATA%\UTA Release.

For portable use, extract the entire UTA-2.1.9-Portable.zip to a writable folder. Launch UTA.exe. Keep the UserData folder when upgrading manually.

## Start using UTA

- Open Capture to select a monitor and audio devices. Start the engine, then enable Instant Replay or select Start recording. For desktop capture, turn off Only record while gaming.
- Use Studio to adjust tracks and export clips. Save a replay before exiting Capture.
- Open a file in Player or choose Library → Add folder → Auto detect. Use Rescan folder to pick up missing files. Online artwork is optional.

## Updates

In the installed app, open Settings → General → UTA updates. Daily checks use public GitHub releases without an account. You can disable automatic checks and still use Check now. Review the release notes and approve the update when ready. For 2.1.7 and earlier, exit Capture manually. From 2.1.8 onward, installation closes Capture and restarts UTA automatically. Save your replay first if you want to keep it. Portable installations use manual updates.

Old private access tokens are no longer used. You can remove the local copy in General and revoke unused tokens in your GitHub account.

See THIRD-PARTY-NOTICES.md and UPSTREAM-SOURCES.md for component information and outstanding review items.
