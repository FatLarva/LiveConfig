# Source Generator Setup

This sample supplies a **LiveConfig** build profile for [Source Gen Builder](https://github.com/FatLarva/unity-sourcegen-builder). Complete setup before importing the **Usage Examples** sample, because its scripts use the installed authoring attributes and generated APIs.

## Build the profile

1. Install Source Gen Builder through Package Manager using `https://github.com/FatLarva/unity-sourcegen-builder.git`.
2. Import this sample from LiveConfig's **Samples** section in Package Manager.
3. Use the project's Source Gen Builder settings, or create them with **Assets > Create > Source Gen Builder > Settings**.
4. Add the imported **LiveConfig** profile to the settings' **Profiles** list. If LiveConfig is already configured, reuse that profile and avoid duplicate entries targeting the same DLLs.
5. Open **Tools > Source Gen Builder**, select the settings asset, and click **Build All**.
6. Wait for the successful build and Unity compilation. You can now import **Usage Examples** and use `[LiveConfig]` in your own scripts. Open the included scene at `Assets/Samples/LiveConfig/<version>/Usage Examples/Scenes/LiveConfigExamples.unity` to try the examples.

The usage sample includes its config assets and wired prefab. Open its included scene after import; no additional asset setup is needed.

## What the profile builds

The source root is `Packages/com.fatlarva.liveconfig/Generator~`. Source Gen Builder resolves this logical package path for Git, embedded, and local package installations.

| Target | Project relative to source root | Installed file | Import role |
| --- | --- | --- | --- |
| Authoring attributes | `Attributes/LiveConfig.Attributes.csproj` | `Assets/GeneratorsAndAnalyzers/LiveConfig.Attributes.dll` | Runtime library, available to Editor and Player compilation. |
| Generator and analyzers | `Generator/LiveConfig.Generator.csproj` | `Assets/GeneratorsAndAnalyzers/LiveConfig.Generator.dll` | Roslyn analyzer. |

Build the profile again after changing or updating generator source. The builder manages the DLL importer configuration; no hand-written `.meta` changes are needed.

## If setup is incomplete

| Symptom | Check |
| --- | --- |
| Missing Source Gen Builder script on the profile asset. | Install Source Gen Builder before using the profile. |
| `[LiveConfig]`, `[TrackChildren]`, or `[TrackChange]` cannot be resolved. | Confirm the attributes DLL was installed successfully and is enabled for the relevant compilation. |
| The attributes compile but `.Live` or `SetupLiveConfig()` is missing. | Confirm the generator DLL was built and installed as an analyzer, wait for compilation, and inspect generator diagnostics. |
| SDK or package restore failure. | Read the builder log. It reports the selected SDK and restore errors. The first build needs the NuGet dependencies. |

The build log is under `Library/SourceGenBuilder/build.log` in the Unity project. Keep custom settings in your project's settings asset; the imported profile only describes the LiveConfig build and install targets.
