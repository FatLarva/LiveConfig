# LiveConfig

LiveConfig tracks final serialized values on subscribed `ScriptableObject` instances during the next Unity Editor update. It runs in Edit Mode and in Play Mode in the Editor. Use `[LiveConfig]`, `[TrackChildren]`, and `[TrackChange]` directly in shared code. The compiler omits their applications from Player metadata. Wrap calls to generated methods and Editor handlers in `#if UNITY_EDITOR`. Keep Player initialization in ordinary project code.

## Define a config

- Put `[LiveConfig]` on a top-level, non-generic partial `ScriptableObject` class.
- A serialized `[Serializable]` struct is tracked as one field by default. Put `[TrackChildren]` on a struct field to expose typed IDs for its children. Use the attribute on each branch that should expose its own children.
- Bindings use case-sensitive paths such as `Aim.Spread`. Each segment is the serialized field name with leading underscores removed and its first character capitalized. For a serialized auto-property, use the property name.
- If the class supplies or inherits `OnValidate`, provide an explicit hook that preserves the existing validation and calls the generated `MarkLiveConfigDirty()`. Use `config.Live.RequestDiff()` after modifying a config directly in C#.
- The first subscription captures the baseline. Undo, Redo, and validation schedule a comparison on the main thread. Multiple requests for an instance in one update compare the final value to the baseline. Unity object fields compare references. Unsupported serialized collections, reference graphs, and mutable reference types produce diagnostics and are skipped.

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

`Live` is the config's single entry point for tracking. Its object is created on first access and reused. Subscriptions, explicit comparison requests, and generated binding helpers all live there. Access it on the Editor thread. The generated `OnValidate` queues a comparison directly, without creating this object. `Live` and the rest of the generated code exist only in the Editor.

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

Open **Tools > Source Gen Builder** and build the **LiveConfig** profile. It installs `LiveConfig.Attributes.dll` for Editor and Player compilation and `LiveConfig.Generator.dll` as a Roslyn analyzer in `Assets/GeneratorsAndAnalyzers/`. Open `Assets/LiveConfigDemo/LiveConfigDemo.unity`, then edit `Assets/LiveConfigDemo/WeaponConfig.asset` while watching the Console.
