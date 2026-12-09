# Building from source

## Requirements

- Windows and PowerShell 7.
- .NET SDKs 9 and 10, with the .NET Android workload for .NET 9.
- Android SDK platform and build tools 35.
- JDK 17.
- A supported Windows game installation that you own.
- A matching FMOD Android SDK, obtained separately under its applicable terms. The reference test configuration used FMOD 2.00.02 ARM64.

The game installation and FMOD binaries are not included in this repository.

## Build the Android launcher

```powershell
./tools/Build-LoaderTest.ps1 -InstallationDirectory 'D:/Games/Unrailed' -FmodSdkDirectory 'D:/SDKs/fmod-android' -AndroidSdkDirectory 'D:/Android/sdk' -JavaSdkDirectory 'D:/Java/jdk-17'
```

The tracked `.gitignore` excludes normal build outputs. Optional machine-specific exclusions can be added to `.git/info/exclude` or configured with `./tools/Configure-LocalExcludes.ps1`. Replace the example paths with your own. The script restores packages, prepares compiler references, generates a private game API reference from your installation, runs package tests and builds the APK. Generated artifacts are stored in ignored directories. The API reference is removed from the APK; the game implementation is supplied externally at runtime.

Do not distribute generated game references, adapted game assemblies or content archives. See [project status](PROJECT_STATUS.md) before distributing any build.

## Run source checks

```powershell
dotnet test tests/OpenRailed.Loader.Tests/OpenRailed.Loader.Tests.csproj
dotnet test tests/OpenRailed.Relay.Tests/OpenRailed.Relay.Tests.csproj
dotnet build tools/Unrailed.AssemblyTools/Unrailed.AssemblyTools.csproj
dotnet publish relay/OpenRailed.Relay.csproj -c Release
```

The Android build requires the private inputs listed above. Passing the source tests alone does not verify device rendering, physical controller behavior, Internet connectivity or publication permissions.

## Run the relay

The relay is a separate .NET application. See [relay deployment](../relay/README.md) for local and Render Free hosting instructions. Docker was not available for the recorded source snapshot verification.

## Before opening a pull request

Keep original game code and content, SDK archives, prepared runtimes, APKs, saves, keys and private reports outside the source tree. Review staged files rather than committing the whole development workspace. Explain the changed behavior and the checks you actually ran.

## Optional CI services

Source checks run without private game or SDK inputs. The Android workflow is manual and disabled unless `PRIVATE_ANDROID_RUNNER_ENABLED=true`; it requires a trusted, isolated Windows runner labeled `openrailed-android`, the Android workload, SDK/JDK, and repository variables `PRIVATE_GAME_INSTALLATION` and `PRIVATE_FMOD_SDK`. It does not upload private inputs or APKs and never runs on pull requests. No runner has been provisioned by this change.

CodeQL is manual and disabled unless `SECURITY_ANALYSIS_ENABLED=true`. Verify GitHub Code Security availability for your repository before enabling it. Adding the workflow does not enable a paid service or mean a CodeQL scan has run.

Dependabot checks NuGet packages, Actions and relay Docker pins weekly. Relay formatting is verified with `dotnet format whitespace --verify-no-changes`.

## Release signing

`Build-LoaderTest.ps1` produces a local test APK using the development signing identity. Public releases use a separate release signing key; no key or password is part of this repository.

To sign a new candidate, set `OPENRAILED_SIGNING_PASSWORD` only in the current process, then run `tools/Sign-Release.ps1` with `-InputApk`, a new `-OutputApk`, and the private `-KeyStore`. Clear the environment variable afterward. The script refuses to overwrite an existing APK and verifies its signature and ZIP alignment. Keep an encrypted offline backup of the key and password in a secure location outside the repository.

The v0.1 preview uses an Android Debug certificate. A release-key candidate cannot update that installed package directly. Export saves first, uninstall the preview, install the release-key build, then import saves. Changing the release key after public installation requires a planned signing migration; it is not a routine update.
