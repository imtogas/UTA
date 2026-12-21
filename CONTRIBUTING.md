# Contributing to UTA

Fork the repository, create a topic branch and open a pull request describing the change and the checks you ran. Keep recordings, account data, credentials and personal logs out of commits and reports.

## Building on Windows 11 x64

Use PowerShell 7, the .NET 10 SDK and the matching native dependencies listed in [the source inventory](docs/UPSTREAM-SOURCES.md). Use the release source asset for the additional upstream archives. GitHub's automatic ZIP does not include them.

With OBS Studio 32.2.2 and the player dependencies staged, run the following from the repository root.

```powershell
./tools/build-uta.ps1 -Release -Obs 'C:\Program Files\obs-studio'
dotnet run --project tests/UTA.Tests -c Release
```

For packaging, use Inno Setup and the matching release tag. The packaging script expects the local tag uta-2.1.1-share to point to v2.1.1, the pinned archives listed in docs/release-172.sha256 and the runtime inventory in tools/beta-files.txt. Review tools/package-release.ps1 for staging paths.
