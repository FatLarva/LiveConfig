# LiveConfig

LiveConfig tracks final serialized values on `ScriptableObject` instances from their `OnEnable`. It supports polling and subscriptions in the Unity Editor. During Play Mode it processes queued changes once per frame before `MonoBehaviour.Update`; in Edit Mode it processes them on the next Editor update. Use `[LiveConfig]`, `[TrackChildren]`, and `[TrackChange]` directly in shared code. The compiler omits their applications from Player metadata. Wrap calls to generated methods and Editor handlers in `#if UNITY_EDITOR`. Keep Player initialization in ordinary project code.

## Define a config

- Put `[LiveConfig]` on a top-level, non-generic partial `ScriptableObject` class.
- A serialized `[Serializable]` struct is tracked as one field by default. Put `[TrackChildren]` on a struct field to expose typed IDs for its children. Use the attribute on each branch that should expose its own children.
- Bindings use case-sensitive paths such as `Aim.Spread`. Each segment is the serialized field name with leading underscores removed and its first character capitalized. For a serialized auto-property, use the property name.
- If the class supplies or inherits `OnValidate`, provide an explicit hook that preserves the existing validation and calls the generated `MarkLiveConfigDirty()`. Use `config.Live.RequestDiff()` after modifying a config directly in C#.
- The generator adds `OnEnable` to capture the loaded values and start tracking automatically. If the config declares its own `OnEnable`, call `InitializeLiveConfig()` directly inside that method, after initializing its values. Missing this call is analyzer error `LCFG005`. An inherited `OnEnable` also requires an explicit hook that preserves the base initialization and calls the initializer.
- Entering Play Mode refreshes the baseline for already tracked configs, including when domain reload is disabled. Loading a config later initializes it through `OnEnable`. Initialization clears old change flags and preserves existing subscriptions; consumers do not need to access `Live` in advance.
- Undo, Redo, and validation schedule a comparison on the main thread. Multiple requests for an instance in one update compare the final value to the baseline. Unity object fields compare references. Unsupported serialized collections, reference graphs, and mutable reference types produce diagnostics and are skipped.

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

All readers see the same change set for the Play Mode frame. Reading it does not consume or reset flags, and an unchanged next frame returns `false`. `Live.Changes` returns the complete immutable snapshot, including nested views such as `Live.Changes.Aim`. `Live.GetChanges()` enumerates the changed top-level field IDs. A retained snapshot remains valid after the next frame.

Polling and callbacks use the same comparison. All generated field assignments run before callbacks, and callbacks finish before consumer `Update` methods. Changes queued after this phase, including changes made by callbacks, are processed on the next frame. While Play Mode is paused, Editor updates do not advance the change set; resume or step to process pending changes. In Edit Mode the scope is one Editor update rather than a game frame.

Direct C# writes still require `config.Live.RequestDiff()` to schedule comparison; polling reads do not perform a diff. The PlayerLoop hook is inserted into the current loop immediately before `Update.ScriptRunBehaviourUpdate`, preserving other systems. A custom loop must retain that phase for this ordering to apply.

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

`Live` is the config's single entry point for tracking. Its object is initialized by the config's `OnEnable` and reused, with lazy creation as a fallback for earlier access. Polling, subscriptions, explicit comparison requests, and generated binding helpers all live there. Access it on the Editor thread. The generated `OnValidate` only queues a comparison; it does not reset the baseline. `Live` and the rest of the generated code exist only in the Editor. Disposing a subscription removes its callback; polling continues while the config remains alive.

The root view contains changed top-level IDs, including the ID of a changed branch. A branch view contains only that branch's immediate child IDs. A `ChangeSet` can be retained after the callback. Typed IDs and change-set types remain nested in the config, such as `WeaponConfig.Field` and `WeaponConfig.ChangeSet`. Dispose manual subscription handles on the Editor thread when the subscriber is disabled or destroyed.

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
