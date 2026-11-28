# LiveConfig

LiveConfig tracks final serialized values on subscribed `ScriptableObject` instances during the next Unity Editor update. It runs in Edit Mode and in Play Mode in the Editor. Use `[LiveConfig]`, `[TrackChildren]`, and `[TrackChange]` directly in shared code. The compiler omits their applications from Player metadata. Wrap calls to generated methods and Editor handlers in `#if UNITY_EDITOR`. Keep Player initialization in ordinary project code.

## Define a config

- Put `[LiveConfig]` on a top-level, non-generic partial `ScriptableObject` class.
- A serialized `[Serializable]` struct is tracked as one field by default. Put `[TrackChildren]` on a struct field to expose typed IDs for its children. Use the attribute on each branch that should expose its own children.
- Bindings use case-sensitive paths such as `Aim.Spread`. Each segment is the serialized field name with leading underscores removed and its first character capitalized. For a serialized auto-property, use the property name.
- If the class supplies or inherits `OnValidate`, provide an explicit hook that preserves the existing validation and calls the generated `MarkLiveConfigDirty()`. Use `config.RequestDiff()` after modifying a config directly in C#.
- The first subscription captures the baseline. Undo, Redo, and validation schedule a comparison on the main thread. Multiple requests for an instance in one update compare the final value to the baseline. Unity object fields compare references. Unsupported serialized collections, reference graphs, and mutable reference types produce diagnostics and are skipped.

## Subscribe to changes

```csharp
using var all = config.Subscribe(changes =>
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
using var aim = config.SubscribeAim(OnAimChanged);
using var spread = config.Subscribe(WeaponConfig.AimField.Spread, OnAimSpreadChanged);
using var group = config.Subscribe(OnWeaponChanged, WeaponConfig.Field.Damage, WeaponConfig.Field.Aim);
```

The root view contains changed top-level IDs, including the ID of a changed branch. A branch view contains only that branch's immediate child IDs. A `ChangeSet` can be retained after the callback. Dispose subscription handles on the Editor thread when the subscriber is disabled or destroyed.

## Bind consumer members

On a partial consumer class, put `[TrackChange(nameof(_weaponConfig), "Aim.Spread")]` on a writable instance field with the exact value type. The generated `BindConfigChanges()` initializes that field immediately and returns the handle for the consumer to dispose. Call it after `_weaponConfig` is assigned. Dispose the old handle before binding a replacement config.

Put `[TrackChange(nameof(_weaponConfig), "Aim")]` on an instance `void` method with a single `AimSettings` parameter. That method receives the branch value once per changed batch. LiveConfig updates bound fields before dispatching methods. Initialize any values needed on the first frame in your own code.

## Rebuild or try the demo

Open **Tools > Source Gen Builder** and build the **LiveConfig** profile. It installs `LiveConfig.Attributes.dll` for Editor and Player compilation and `LiveConfig.Generator.dll` as a Roslyn analyzer in `Assets/GeneratorsAndAnalyzers/`. Open `Assets/LiveConfigDemo/LiveConfigDemo.unity`, then edit `Assets/LiveConfigDemo/WeaponConfig.asset` while watching the Console.
