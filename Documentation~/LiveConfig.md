# LiveConfig

LiveConfig tracks changes to serialized `ScriptableObject` values in the Unity Editor. Poll `Live` from `Update`, subscribe to selected changes, or bind consumer members with attributes. LiveConfig processes queued changes before `MonoBehaviour.Update` in Play Mode and during the next processing phase of `EditorApplication.update` in Edit Mode.

Use `[LiveConfig]`, `[TrackChildren]`, and `[TrackChange]` in shared code. The compiler omits their applications from Player metadata. Wrap calls to generated methods and Editor handlers in `#if UNITY_EDITOR`. Keep Player initialization in ordinary project code. See [Architecture](Architecture.md) for event handling, ordering, lifetimes, and verification scenarios.

## Define a config

- Put `[LiveConfig]` on a top-level, non-generic partial `ScriptableObject` class.
- An inline `[Serializable]` class or struct is tracked as one field by default. Put `[TrackChildren]` on the containing field to expose typed IDs for its direct children. Apply it again to each nested field whose children you want to address.
- A serialized `AnimationCurve` or `Gradient` is tracked as one field. Editing a key in the Inspector sets its flag. A closed generic serializable struct such as `StatRange<float>` follows the same rules as an ordinary struct.
- An ordinary serialized `T[]` or `List<T>` is tracked as one field. Element edits, size changes, and reordering different values all report the collection's ID.
- A `[SerializeReference]` field is tracked as one field. This covers a single managed reference and one-dimensional arrays or `List<T>` of managed references. A change inside the serialized graph reports the field's ID.
- Bindings use case-sensitive paths such as `Aim.Spread`. Each segment is the serialized field name with leading underscores removed and its first character capitalized. For a serialized auto-property, use the property name.
- If the class supplies or inherits `OnValidate`, provide an explicit hook that preserves the existing validation and calls the generated `MarkLiveConfigDirty()`. A custom authoring tool that modifies a config's managed data directly calls `config.Live.RequestDiff()` after its write. Gameplay consumers read the config through getters.
- The generator adds `OnEnable` to capture the loaded values and start tracking automatically. If the config declares its own `OnEnable`, call `InitializeLiveConfig()` directly inside that method, after initializing its values. Missing this call is analyzer error `LCFG005`. An inherited `OnEnable` also requires an explicit hook that preserves the base initialization and calls the initializer.
- Entering Play Mode refreshes the baseline for already tracked configs, including when domain reload is disabled. Loading a config later initializes it through `OnEnable`. Initialization clears old change flags and preserves existing subscriptions; consumers do not need to access `Live` in advance.
- Validation and targeted Editor property-change events schedule a comparison, including when Undo or Redo publishes a property change for the config. Multiple requests for an instance in one processing phase compare its final values to the baseline. Unity object fields compare references.

If the config already has an `OnEnable`, keep its normal initialization and add the Editor hook:

```csharp
private void OnEnable()
{
    // Initialize the config's own values here.
#if UNITY_EDITOR
    InitializeLiveConfig();
#endif
}
```

### Track an inline class

The same class can have different tracking granularity in two fields of a config.

```csharp
using System;
using FatLarva.LiveConfig;
using UnityEngine;

[Serializable]
public sealed class AimSettings
{
    [SerializeField] private float _spread;
    public float Spread => _spread;
}

[LiveConfig]
public sealed partial class WeaponConfig : ScriptableObject
{
    [SerializeField] private AimSettings _hipFire = new AimSettings();
    [SerializeField, TrackChildren] private AimSettings _aim = new AimSettings();
}
```

Editing **Hip Fire → Spread** in the Inspector sets `WeaponConfig.Field.HipFire`. Editing **Aim → Spread** sets both `WeaponConfig.Field.Aim` and `WeaponConfig.AimField.Spread`. Pass any of these IDs to `config.Live.HasChanged` or `config.Live.Subscribe`. The corresponding `[TrackChange]` paths are `"HipFire"`, `"Aim"`, and `"Aim.Spread"`.

### Track curves, gradients and generic structs

The following config exposes the range endpoints independently. Each curve or gradient has one ID for its complete serialized value.

```csharp
[System.Serializable]
public struct StatRange<T>
{
    [SerializeField] private T _min;
    [SerializeField] private T _max;
}

[LiveConfig]
public sealed partial class BeamConfig : ScriptableObject
{
    [SerializeField, TrackChildren] private StatRange<float> _intensity;
    [SerializeField] private AnimationCurve _damageFalloff = AnimationCurve.Linear(0f, 1f, 1f, 0f);
    [SerializeField] private Gradient _beamTint = new Gradient();
}
```

Changing the maximum sets both `BeamConfig.IntensityField.Max` and `BeamConfig.Field.Intensity`. Moving a curve key sets `Field.DamageFalloff`. Changing a gradient color or alpha key sets `Field.BeamTint`. A curve inside an inline struct also contributes to the enclosing field's flag, including when the struct is tracked as one field.

### Track arrays and lists

Declare a one-dimensional array or `List<T>` on the config. A getter can expose the same instance through a read-only interface.

```csharp
[SerializeField] private float[] _burstDelays = { 0.1f, 0.16f, 0.25f };
[SerializeField] private List<int> _burstSizes = new List<int> { 2, 3, 5 };

public IReadOnlyList<float> BurstDelays => _burstDelays;
public IReadOnlyList<int> BurstSizes => _burstSizes;
```

Poll `config.Live.HasChanged(WeaponConfig.Field.BurstSizes)` in `Update`, subscribe with `config.Live.Subscribe(WeaponConfig.Field.BurstSizes, OnBurstSizesChanged)`, or bind to `"BurstSizes"`. Each operation observes the whole list. Changing a value, inserting or removing an element, or swapping distinct elements marks the field. Replacing the collection with another instance containing the same ordered values leaves its flag clear.

Collections of Unity object references track slot assignments. For inline serializable elements, editing a field within an element marks the collection. `[TrackChildren]` on the collection reports `LCFG003`. The generated paths stop at the collection field. Supported collections have one level of elements and one dimension.

Polling and subscriptions also work when a base class hides the array’s element type or enclosing struct. A typed binding requires a value the generated code can read and name in C#.

### Track a managed reference

Declare the field with `[SerializeReference]`, and use a concrete `[Serializable]` class that Unity can serialize as its value.

```csharp
using System;
using FatLarva.LiveConfig;
using UnityEngine;

public interface IFirePattern
{
}

[Serializable]
public sealed class BurstPattern : IFirePattern
{
    [SerializeField] private int _shots = 3;

    public int Shots => _shots;
}

[LiveConfig]
public sealed partial class FireConfig : ScriptableObject
{
    [SerializeReference] private IFirePattern _pattern = new BurstPattern();

    public IFirePattern Pattern => _pattern;
}
```

Editing `Shots`, replacing the instance or its concrete type, or assigning `null` reports `FireConfig.Field.Pattern`. Poll and subscribe through the same API as for other fields.

```csharp
#if UNITY_EDITOR
bool patternChanged = config.Live.HasChanged(FireConfig.Field.Pattern);
var subscription = config.Live.Subscribe(FireConfig.Field.Pattern, _ =>
{
    Debug.Log("Fire pattern changed.");
});
#endif
```

Keep the returned subscription handle for the consumer's lifetime and dispose it during teardown.

Use `"Pattern"` for a `[TrackChange]` binding. `"Pattern.Shots"` is outside the generated schema, and `[TrackChildren]` on the reference produces `LCFG003`. An authoring tool that directly modifies managed data inside the graph calls `config.Live.RequestDiff()` on the owning config after its write. Applied `SerializedObject` edits use Unity's normal change notifications.

## Poll changes in Update

```csharp
#if UNITY_EDITOR
private void Update()
{
    var live = _weaponConfig.Live;
    if (!live.HasChanges)
    {
        return;
    }

    // Any tracked value inside Aim changed, including Spread or Recoil.
    if (live.HasChanged(WeaponConfig.Field.Aim))
    {
        RebuildAim(_weaponConfig.Aim);
    }

    if (live.HasChanged(WeaponConfig.AimField.Spread))
    {
        UpdateSpread(_weaponConfig.Aim.Spread);
    }
}
#endif
```

You can also call `_weaponConfig.Live.HasChanged(...)` directly. Polling needs no tracking setup, subscription handle, or consumer-side cleanup; the registry holds weak references to trackers owned by their configs. Initialize the consumer's own cached values through ordinary getter reads before its first frame, including in Player builds.

All readers see the same published change set for the Play Mode frame. An unchanged next frame returns `false` from `HasChanges`. `Live.Changes` returns the immutable set of changed IDs, including nested views such as `Live.Changes.Aim`. `Live.GetChanges()` enumerates the changed top-level IDs. A retained snapshot keeps its flags after the next frame. Read field values from the config itself.

Polling and callbacks use the same comparison. For each batch, generated field assignments across all affected configs run before subscriber callbacks and bound methods. The batch finishes before consumer `Update` methods. Requests received after dispatch takes its batch, including requests from callbacks, wait for the next processing phase. While Play Mode is paused, the last change set stays current until Play resumes or you step a frame. Edit Mode measures the change set's lifetime in Editor updates.

When an authoring tool writes directly to managed data, `config.Live.RequestDiff()` schedules comparison; polling reads the stored result. The Play Mode hook runs immediately before `Update.ScriptRunBehaviourUpdate` in the current PlayerLoop. Retain that phase and the LiveConfig hook when customizing the loop.

## Subscribe to changes

These registrations illustrate the available filters. In a component, keep the returned `IDisposable` handles in fields and dispose them in `OnDisable`. A plain C# consumer disposes its handles when its owner releases it. The usage sample shows the complete lifecycle.

```csharp
#if UNITY_EDITOR
var all = config.Live.Subscribe(changes =>
{
    foreach (var field in changes.GetChanges())
    {
        Debug.Log(field);
    }

    if (changes.HasChanged(WeaponConfig.Field.Aim))
    {
        foreach (var aimField in changes.Aim.GetChanges())
        {
            Debug.Log(aimField);
        }
    }
});
var aim = config.Live.SubscribeAim(OnAimChanged);
var spread = config.Live.Subscribe(WeaponConfig.AimField.Spread, OnAimSpreadChanged);
var group = config.Live.Subscribe(OnWeaponChanged, WeaponConfig.Field.Damage, WeaponConfig.Field.Aim);
#endif
```

`Live` is the config's entry point for polling, subscriptions, and explicit comparison requests. The config initializes it in `OnEnable` and creates it on first access if needed earlier. Access it on the Editor thread. The generated `OnValidate` queues a comparison against the existing baseline. `Live` and the rest of the generated code exist only in the Editor. Disposing a subscription removes its callback. The config remains available for polling while it is alive.

The root view contains changed top-level IDs, including the ID of a changed branch. A branch view contains only that branch's immediate child IDs. Typed IDs and change-set types remain nested in the config, such as `WeaponConfig.Field` and `WeaponConfig.ChangeSet`. Dispose manual subscription handles on the Editor thread when the subscriber is disabled or destroyed.

## Bind consumer members

On a top-level partial consumer class, put `[TrackChange(nameof(_weaponConfig), "Aim.Spread")]` on a writable instance field of the serialized value type or a compatible read-only collection interface. Call the private generated `SetupLiveConfig()` when the consumer starts and `DisposeLiveConfig()` when it is disabled or disposed. Both calls must be direct calls from the consumer's instance members. Missing setup is error `LCFG106`, and missing disposal is error `LCFG107`. To opt out of automatic binding, remove every `[TrackChange]` and both generated calls. Setup initializes bound fields immediately, and disposal is safe to repeat.

A consumer can declare type parameters. Declare each config source with its concrete `[LiveConfig]` type so the generator can validate the tracked path and its value type.

For a MonoBehaviour, keep ordinary initialization in `OnEnable` and guard the tracking calls:

```csharp
[TrackChange(nameof(_weaponConfig), "Aim.Spread")]
private float _aimSpread;

private void OnEnable()
{
    _aimSpread = _weaponConfig.Aim.Spread;
#if UNITY_EDITOR
    SetupLiveConfig();
#endif
}

private void OnDisable()
{
#if UNITY_EDITOR
    DisposeLiveConfig();
#endif
}
```

A collection binding can use the declared type or a read-only interface to which that type has an implicit reference conversion. Supported interfaces are `IReadOnlyList<T>`, `IReadOnlyCollection<T>`, and `IReadOnlyDictionary<TKey, TValue>`. This rule applies to tracked fields, including supported `[SerializeReference]` fields. Unity's ordinary `Dictionary<TKey, TValue>` serialization limitations still apply.

```csharp
[TrackChange(nameof(_weaponConfig), "BurstDelays")]
private IReadOnlyList<float> _burstDelays;

[TrackChange(nameof(_weaponConfig), "BurstSizes")]
private void OnBurstSizesChanged(IReadOnlyList<int> sizes)
{
    RefreshBurstSelector(sizes);
}
```

The field and callback receive the collection reference, so later in-place edits are visible through it. Replacing the source with an equal sequence leaves a bound field pointing to its last delivered instance until the collection contents change or setup runs again. Read the config getter to obtain the current instance after an equal-content replacement. Copy the elements if you need historical values.

The analyzer reports missing lifecycle calls and explains when to make them. It checks for calls in the consumer's instance code. The caller remains responsible for executing those hooks at the correct time.

Put `[TrackChange(nameof(_weaponConfig), "Aim")]` on an instance `void` method with a single `AimSettings` parameter. That method receives the branch value once per changed batch. LiveConfig updates bound fields before dispatching methods. Initialize any values needed on the first frame in your own code.

A parameterless instance `void` method can listen to several paths on the same config. For example, a reticle can depend on both aim spread and projectile speed.

```csharp
[TrackChange(nameof(_weaponConfig), "Aim.Spread", "ProjectileSpeed")]
private void RebuildReticle()
{
    _reticle.SetTrajectory(_weaponConfig.Aim.Spread, _weaponConfig.ProjectileSpeed);
}
```

If either path changes, the method runs once after bound fields have been updated. Changing both in one batch still produces one call. A parameterless method can also listen to a single path. Use a single path for a field or a method that takes a value.

### Replace or clear a config source

An active Unity consumer follows Inspector assignments to its config references, including Undo and Redo. Dropping a different asset into `_weaponConfig` disconnects the previous instance and initializes bound fields from the new one. Clearing that slot sets its bound fields to `default` and leaves bindings to other configs active. An empty slot is valid during the initial setup as well. Bound methods run on config value changes. Setup, assignment and clearing update bound fields without invoking those methods.

After assigning a source directly in C#, call `SetupLiveConfig()` to apply it immediately. Plain C# consumers also use this call after replacing a source. A config's own reference to another `ScriptableObject` tracks assignment by identity. To observe edits inside that asset, subscribe to the referenced config's `Live` separately.

Bindings read accessible fields and corresponding properties directly. Other paths use readers on `Live` named after the field path. When the config is in a referenced assembly, exported path metadata on `Live` supplies the change bit and reader method. Within one compilation, both generated parts use the source schema, so generation order does not affect binding.

### Diagnose a binding path

Paths are case-sensitive. `LCFG104` identifies the first segment the generator cannot resolve. Fix that segment before checking the remainder.

| Binding path | What to check |
| --- | --- |
| `Aim.Reciol.Kick` | With children exposed on `Aim`, correct `Reciol` to the suggested sibling `Recoil`. |
| `Reload.DurationSeconds` | To bind the child, put `[TrackChildren]` on the serialized `_reload` field. Bind to `Reload` to receive changes to the whole branch. |
| `BurstSizes[0]` or `BurstDelays.Length` | Bind to the collection field. Its one change flag covers edits to elements, size and order. |
| `Pattern.Shots` on a `[SerializeReference]` field | Bind to `Pattern`. Its field flag covers changes anywhere in the serialized managed reference. |

## Build and try the samples

Import **Source Generator Setup** from LiveConfig's **Samples** section in Package Manager, then follow its [setup instructions](../Samples~/SourceGeneratorSetup/README.md). Open **Tools > Source Gen Builder** and build the **LiveConfig** profile. It installs `LiveConfig.Attributes.dll` for Editor and Player compilation and `LiveConfig.Generator.dll` as a Roslyn analyzer in `Assets/GeneratorsAndAnalyzers/`.

After Unity finishes compiling, import **Usage Examples** and open `Assets/Samples/LiveConfig/<version>/Usage Examples/Scenes/LiveConfigExamples.unity`. The included prefab already references the sample configs in the adjacent `Data` folder. Edit those assets in the Inspector while watching the Console. Enter Play Mode for polling; the enabled `ExecuteAlways` examples also demonstrate subscriptions and bindings in Edit Mode. Follow the sample's [usage guide](../Samples~/UsageExamples/README.md) for inline classes, nested branches, atomic structs, serialized auto-properties, multiple configs, inherited lifecycle hooks, plain C# consumers, and managed references.

The sample ships ready to run. To restore pristine examples, first save any local changes you want to keep outside the imported sample folder, then reimport **Usage Examples** through Package Manager. Rebuild the Source Gen Builder profile after changing or updating generator source.
