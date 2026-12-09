# Third-party dependencies

Dependency packages are restored by the .NET SDK and are not vendored in this source snapshot. Review their exact package contents, notices and licenses before distributing binaries.

| Component | Use | Source or package |
| --- | --- | --- |
| FNA.NET and its native dependencies | Game framework and SDL/FNA3D/FAudio/MojoShader/Ogg-Vorbis-Theora backend | FNA.NET 2.2.11.2602, restored from NuGet (notices in `third_party/licenses/`) |
| ICSharpCode.Decompiler | Local adaptation of user-provided assemblies | ICSharpCode.Decompiler 9.1.0.7988 |
| Mono.Cecil | Managed assembly inspection and adaptation | Mono.Cecil 0.11.6 |
| Roslyn | On-device C# compilation | Microsoft.CodeAnalysis.CSharp 4.14.0 |
| .NET reference assemblies | Compilation references | Microsoft reference packages, copied with their license notices |
| xUnit and Microsoft.NET.Test.Sdk | Development tests | Refer to the test project package declarations |
| Octicons | GitHub icon | License included in third_party/octicons/LICENSE |
| FMOD Android SDK | Native audio playback | Build input supplied separately; excluded from source. The private preview APK contains the owner-supplied native audio libraries; this repository grants no SDK license |
| Original game installation | Externally supplied game implementation and content | Must be supplied by the user; not included or licensed by this repository |

No Photon SDK, Photon App ID, Steam service credentials, or official PC matchmaking integration is included. An original imported splash screen can display the original game's vendor marks; that is imported content, not evidence of a bundled SDK or service connection.

The locomotive app icon was generated using the built-in image generation tool and selected by the project owner. The gallery contains unmodified Android captures supplied by the project owner, including imported original-game visuals; those images do not grant rights to the game assets.

The independent project code is Apache-2.0; see [LICENSE](LICENSE) and [NOTICE](NOTICE). These do not replace any dependency license. The launcher exposes packaged license texts under About > Licenses and notices. Texts are collected under `third_party/licenses`; Octicons keeps its original notice.

Native transitive dependency notices and FMOD redistribution eligibility still require a final release review. A license screen is not a grant of proprietary SDK rights. FMOD licensing: https://www.fmod.com/licensing.

The startup FMOD mark is an unmodified official logo from [FMOD's logo pack](https://www.fmod.com/assets/FMOD_LOGOS.zip), used for SDK attribution. It is not covered by Apache-2.0. The app shows it at process startup before launcher interaction and includes the required FMOD Studio / Firelight Technologies credit. See [FMOD attribution](https://www.fmod.com/attribution). This does not establish SDK redistribution eligibility.
