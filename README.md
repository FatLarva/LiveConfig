# LiveConfig

**Edit configs. Update only what changed.**

Live-edit Unity `ScriptableObject` configs with typed change tracking, subscriptions, and automatic bindings powered by source generators.

Tune serialized settings in the Inspector and expose read-only getters to gameplay code. LiveConfig compares the final values and tells each consumer which fields or branches changed. Tracking runs in the Unity Editor, including Play Mode. Player builds use the config's ordinary values and initialization code.

## Features

- Poll the current frame with `Live.HasChanges`, `HasChanged`, `Changes`, and `GetChanges()`.
- Subscribe to a whole config, one field, a nested branch, or a group of fields.
- Bind consumer fields and methods with `[TrackChange]`. A parameterless method can listen to several paths on one config and run once per batch.
- Replace or clear a config reference on an active Unity consumer in the Inspector. Bound fields refresh and other config sources stay subscribed.
- Track `AnimationCurve`, `Gradient`, and inline `[Serializable]` classes and structs, including closed generic structs. Use `[TrackChildren]` on an inline class or struct to expose its child IDs.
- Track a serialized `T[]` or `List<T>` as one field. Editing, adding, removing, or reordering elements sets its flag. Consumers can bind either collection to `IReadOnlyList<T>`.
- Track `[SerializeReference]` objects, lists, and arrays as atomic fields, including edits inside their serialized graphs.
- Initialize tracking from config `OnEnable` and check custom lifecycle hooks with analyzers.
- React to Inspector edits and Undo/Redo in Edit Mode and Play Mode.

## Requirements

- Unity 6000.6 or newer. Development and verification use Unity 6000.6.8f1.
- [Source Gen Builder](https://github.com/FatLarva/unity-sourcegen-builder) to build and install the generator profile.
- A .NET SDK, either bundled with Unity or installed separately. The initial generator build also needs access to its NuGet dependencies.

The package contains generator source. Build the supplied profile before importing the usage examples or adding `[LiveConfig]` to project scripts.

## Install and configure

1. In **Window > Package Manager**, add Source Gen Builder from its Git URL:

   ```text
   https://github.com/FatLarva/unity-sourcegen-builder.git
   ```

2. Add LiveConfig from its Git URL:

   ```text
   https://github.com/FatLarva/LiveConfig.git
   ```

3. Select **LiveConfig** in Package Manager and import the **Source Generator Setup** sample.
4. Create a Source Gen Builder **Settings** asset through **Assets > Create > Source Gen Builder > Settings**, or use the project's existing settings. Add the imported **LiveConfig** profile to its profiles list.
5. Open **Tools > Source Gen Builder**, assign those settings, and run **Build All**. Wait for Unity to finish compiling. Reuse an existing LiveConfig profile if the project already has one.
6. Import **Usage Examples** and open **Window > LiveConfig > Target Lab**. Tune the example assets and watch the target preview react. For the scene with focused API examples, see the [sample guide](Samples~/UsageExamples/README.md).

The profile resolves generator source from `Packages/com.fatlarva.liveconfig/Generator~`. It installs the authoring attributes and Roslyn generator into `Assets/GeneratorsAndAnalyzers`. Source Gen Builder configures their Unity import settings.

To restore pristine examples, first save any local changes you want to keep outside the imported sample folder, then reimport **Usage Examples** through Package Manager.

## Declare a read-only config

```csharp
using FatLarva.LiveConfig;
using UnityEngine;

[CreateAssetMenu(menuName = "Game/Weapon Config")]
[LiveConfig]
public sealed partial class WeaponConfig : ScriptableObject
{
    [SerializeField] private int _damage = 10;

    public int Damage => _damage;
}
```

The generated config API lives under `config.Live`. Polling requires no subscription or consumer setup:

```csharp
#if UNITY_EDITOR
private void Update()
{
    if (_weaponConfig.Live.HasChanged(WeaponConfig.Field.Damage))
    {
        RefreshDamageDisplay(_weaponConfig.Damage);
    }
}
#endif
```

For automatic binding, annotate a writable field on a partial consumer. A method can receive a changed value, or listen to one or more paths and read the values it needs.

```csharp
[TrackChange(nameof(_weaponConfig), "Damage")]
private int _cachedDamage;
```

Initialize the cached value from `_weaponConfig.Damage` in ordinary code so it also works in a Player. In Editor code, call the private generated `SetupLiveConfig()` when the consumer starts and `DisposeLiveConfig()` when it is disabled or disposed. Each missing call is a compile error. The generated methods own their subscription handles. The usage sample includes MonoBehaviour and plain C# lifetimes.

## Behavior

In Play Mode, queued changes are compared before `MonoBehaviour.Update`. Polling and subscriptions share the resulting change set for that frame. Reads do not consume flags. In Edit Mode, comparison and dispatch run from the Editor update loop. Paused Play Mode retains its last snapshot until another game frame runs, including a single-frame step.

Config changes normally come from the Inspector. Custom authoring tools can use `SerializedObject` and apply property changes through Unity. A tool that directly mutates managed data must request a comparison with `config.Live.RequestDiff()` after its write. Gameplay consumers keep read-only access to the config.

## Documentation and samples

| Resource | Contents |
| --- | --- |
| [Usage guide](Documentation~/LiveConfig.md) | Config declarations, polling, subscriptions, binding paths, and lifecycle requirements. |
| [Architecture](Documentation~/Architecture.md) | Notification sources, snapshots, phase ordering, lifetime, threading, and limitations. |
| [Source Generator Setup](Samples~/SourceGeneratorSetup/README.md) | Build profile, installation paths, and setup troubleshooting. |
| [Usage Examples](Samples~/UsageExamples/README.md) | Runnable examples with read-only configs, nested branches, managed references, and custom authoring UI. |

## Run the tests

1. Build the **LiveConfig** profile to install the generator and its attributes.
2. With Unity Test Framework installed, add `FATLARVA_LIVECONFIG_TESTS` to **Player Settings > Scripting Define Symbols** for the active build target. This opts into tests that compile against the generated API. Embedded packages can then be opened and built from a fresh checkout before enabling the tests.
3. For a package installed via Git or a registry, also add `"com.fatlarva.liveconfig"` to the existing top-level `testables` array in `Packages/manifest.json`, creating the array if needed. Unity discovers tests in embedded packages automatically.
4. Open **Window > General > Test Runner**. Run `FatLarva.LiveConfig.Tests.Editor` under **EditMode** and `FatLarva.LiveConfig.Tests.PlayMode` under **PlayMode** in the Editor. The Undo/Redo test creates a temporary config asset and deletes it during teardown.

From a package checkout, run the Roslyn generator diagnostics with:

```sh
dotnet test Generator~/Tests/LiveConfig.Generator.Tests.csproj
```

## License

[MIT](LICENSE).
