# Help build the next stretch of track

You do not need to write code to help OpenRailed. A clear bug report, a controller test or a useful explanation can make the next release better for everyone.

## Choose your route

| Contribution | Where to start |
| --- | --- |
| Something broke | [Report a bug](https://github.com/TheClozy/OpenRailed/issues/new?template=bug_report.yml) |
| You have an idea | [Suggest an improvement](https://github.com/TheClozy/OpenRailed/issues/new?template=feature_request.yml) |
| You need help or want to compare setups | [Discussions](https://github.com/TheClozy/OpenRailed/discussions) |
| You want to change code | [Build guide](docs/BUILDING.md), then a small pull request |

## Useful device reports

Include your phone model, Android version, OpenRailed version, input mode, resolution and graphics quality. Describe the shortest steps that reproduce the problem, what you expected, and what happened instead. For multiplayer, say who hosted, whether it was LAN or online, and whether devices shared a network.

FPS depends on the scene, resolution, quality, heat and device. Compare the same scene and settings, and distinguish rendering FPS from gameplay speed. Screenshots help; remove notifications, personal information and private server addresses first.

Never upload the original game installation, adapted game assemblies, proprietary SDK files, signing keys, credentials or private saves.

## Small, reviewable changes

1. Check existing issues and discuss larger changes before starting.
2. Create a branch with one concrete purpose.
3. Keep code, identifiers and UI text in English. Do not add code comments or docstrings.
4. Run the relevant checks from the build guide. Explain what you actually verified and what still needs a device test.
5. Open a pull request describing the problem, resulting behavior and validation.

Use independently written code and assets you have permission to share. Do not paste recovered original game implementation into the repository. Contributions to independently written project sources are accepted under Apache-2.0. Adaptation distribution permissions remain under review; see [project status](docs/PROJECT_STATUS.md).

## Keep the community welcoming

Be patient with new contributors, explain disagreements with evidence, and respect other people's time and privacy. We value reproducible reports and careful fixes over large promises. See the [community guidelines](CODE_OF_CONDUCT.md).

Explain concurrency, protocol and security decisions in the pull request or a design document. The project owner currently requires code without comments or docstrings.
