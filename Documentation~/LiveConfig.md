# LiveConfig

LiveConfig tracks changes to serialized `ScriptableObject` values in the Unity Editor. Poll `Live` from `Update`, subscribe to selected changes, or bind consumer members with attributes. LiveConfig processes queued changes before `MonoBehaviour.Update` in Play Mode and during the next processing phase of `EditorApplication.update` in Edit Mode.

Use `[LiveConfig]`, `[TrackChildren]`, and `[TrackChange]` in shared code. The compiler omits their applications from Player metadata. Wrap calls to generated methods and Editor handlers in `#if UNITY_EDITOR`. Keep Player initialization in ordinary project code. See [Architecture](Architecture.md) for event handling, ordering, lifetimes, and verification scenarios.

## Define a config

- Put `[LiveConfig]` on a top-level, non-generic partial `ScriptableObject` class.
- A serialized `[Serializable]` struct is tracked as one field by default. Put `[TrackChildren]` on a struct field to expose typed IDs for its children. Use the attribute on each branch that should expose its own children.
- A `[SerializeReference]` field is tracked as one field. This covers a single managed reference and one-dimensional arrays or `List<T>` of managed references. A change inside the serialized graph reports the field's ID.
- Bindings use case-sensitive paths such as `Aim.Spread`. Each segment is the serialized field name with leading underscores removed and its first character capitalized. For a serialized auto-property, use the property name.
- If the class supplies or inherits `OnValidate`, provide an explicit hook that preserves the existing validation and calls the generated `MarkLiveConfigDirty()`. Use `config.Live.RequestDiff()` after modifying a config directly in C#.
- The generator adds `OnEnable` to capture the loaded values and start tracking automatically. If the config declares its own `OnEnable`, call `InitializeLiveConfig()` directly inside that method, after initializing its values. Missing this call is analyzer error `LCFG005`. An inherited `OnEnable` also requires an explicit hook that preserves the base initialization and calls the initializer.
- Entering Play Mode refreshes the baseline for already tracked configs, including when domain reload is disabled. Loading a config later initializes it through `OnEnable`. Initialization clears old change flags and preserves existing subscriptions; consumers do not need to access `Live` in advance.
- Validation and targeted Editor property-change events schedule a comparison, including when Undo or Redo publishes a property change for the config. Multiple requests for an instance in one processing phase compare its final values to the baseline. Unity object fields compare references. Ordinary serialized collections and inline mutable classes outside a managed-reference graph remain unsupported.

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
    public int Shots = 3;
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
using var subscription = config.Live.Subscribe(FireConfig.Field.Pattern, _ =>
{
    Debug.Log("Fire pattern changed.");
});
#endif
```

Use `"Pattern"` for a `[TrackChange]` binding. `"Pattern.Shots"` is outside the generated schema, and `[TrackChildren]` on the reference produces `LCFG003`. For a direct C# mutation inside the graph, call `config.Live.RequestDiff()` on the owning config after the write.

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

You can also call `_weaponConfig.Live.HasChanged(...)` directly. Polling needs no consumer initialization, subscription handle, or consumer-side cleanup; the registry holds weak references to trackers owned by their configs.

All readers see the same published change set for the Play Mode frame. An unchanged next frame returns `false` from `HasChanges`. `Live.Changes` returns the immutable set of changed IDs, including nested views such as `Live.Changes.Aim`. `Live.GetChanges()` enumerates the changed top-level IDs. A retained snapshot keeps its flags after the next frame. Read field values from the config itself.

Polling and callbacks use the same comparison. For each batch, generated field assignments across all affected configs run before subscriber callbacks and bound methods. The batch finishes before consumer `Update` methods. Requests received after dispatch takes its batch, including requests from callbacks, wait for the next processing phase. While Play Mode is paused, the last change set stays current until Play resumes or you step a frame. Edit Mode measures the change set's lifetime in Editor updates.

After a direct C# write, call `config.Live.RequestDiff()` to schedule comparison. Polling reads the stored result. The Play Mode hook runs immediately before `Update.ScriptRunBehaviourUpdate` in the current PlayerLoop. Retain that phase and the LiveConfig hook when customizing the loop.

## Subscribe to changes

```csharp
using var all = config.Live.Subscribe(changes =>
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
using var aim = config.Live.SubscribeAim(OnAimChanged);
using var spread = config.Live.Subscribe(WeaponConfig.AimField.Spread, OnAimSpreadChanged);
using var group = config.Live.Subscribe(OnWeaponChanged, WeaponConfig.Field.Damage, WeaponConfig.Field.Aim);
```

`Live` is the config's entry point for polling, subscriptions, and explicit comparison requests. The config initializes it in `OnEnable` and creates it on first access if needed earlier. Access it on the Editor thread. The generated `OnValidate` queues a comparison against the existing baseline. `Live` and the rest of the generated code exist only in the Editor. Disposing a subscription removes its callback. The config remains available for polling while it is alive.

The root view contains changed top-level IDs, including the ID of a changed branch. A branch view contains only that branch's immediate child IDs. Typed IDs and change-set types remain nested in the config, such as `WeaponConfig.Field` and `WeaponConfig.ChangeSet`. Dispose manual subscription handles on the Editor thread when the subscriber is disabled or destroyed.

## Bind consumer members

On a partial consumer class, put `[TrackChange(nameof(_weaponConfig), "Aim.Spread")]` on a writable instance field with the exact value type. Call the generated `SetupLiveConfig()` after assigning the configs and `DisposeLiveConfig()` when the consumer is disabled or disposed. The generated code owns the subscriptions for every config named in the consumer's attributes. Setup initializes bound fields immediately. Calling setup again replaces the existing subscriptions, and disposal is safe to repeat.

For a MonoBehaviour, use the following lifecycle hooks inside `#if UNITY_EDITOR`.

```csharp
private void OnEnable()
{
    SetupLiveConfig();
}

private void OnDisable()
{
    DisposeLiveConfig();
}
```

The analyzer reports missing lifecycle calls and explains when to make them. It checks for calls in the consumer's instance code. The caller remains responsible for executing those hooks at the correct time.

Put `[TrackChange(nameof(_weaponConfig), "Aim")]` on an instance `void` method with a single `AimSettings` parameter. That method receives the branch value once per changed batch. LiveConfig updates bound fields before dispatching methods. Initialize any values needed on the first frame in your own code.

Bindings read accessible fields and corresponding properties directly. Other paths use readers on `Live` named after the field path. When the config is in a referenced assembly, exported path metadata on `Live` supplies the change bit and reader method. Within one compilation, both generated parts use the source schema, so generation order does not affect binding.

## Rebuild or try the demo

Open **Tools > Source Gen Builder** and build the **LiveConfig** profile. It installs `LiveConfig.Attributes.dll` for Editor and Player compilation and `LiveConfig.Generator.dll` as a Roslyn analyzer in `Assets/GeneratorsAndAnalyzers/`. Open `Assets/LiveConfigDemo/LiveConfigDemo.unity`, then edit `Assets/LiveConfigDemo/WeaponConfig.asset` while watching the Console. The demo uses generated bindings and callbacks for `Aim`. During Play Mode it also polls the whole `HipFire` branch and its `Spread` field in `Update`.
