# LiveConfig usage examples

These examples use the intended config workflow: tune assets in the Inspector, expose read-only getters, and let consumers refresh only the data affected by a change. The code has no dependency on another getter generator.

## Run the examples

1. Build the **LiveConfig** profile from the **Source Generator Setup** sample. Wait for Unity to compile before importing this sample.
2. Import **Usage Examples** from LiveConfig's **Samples** section in Package Manager.
3. Open the included scene at `Assets/Samples/LiveConfig/<version>/Usage Examples/Scenes/LiveConfigExamples.unity` and the Console. The scene uses the included wired prefab; its config references are already assigned.
4. Select the config assets in the imported sample's `Data` folder and edit their settings in the Inspector.
5. Enter Play Mode to try `PollingExample` and managed-reference collection polling. The subscription and binding examples also react in Edit Mode through their `ExecuteAlways` lifecycle.

Examples log relevant changes; the managed-reference example also logs its initial state when enabled. No example writes gameplay changes back into a config.

To restore pristine examples, first save any local changes you want to keep outside the imported sample folder, then reimport **Usage Examples** through Package Manager. A normal import is ready to run without additional asset setup.

## Source map

| Example | What it demonstrates |
| --- | --- |
| `SampleWeaponConfig` | Private serialized fields, public getters, a serialized auto-property, nested tracked structs, and an atomic struct. |
| `SamplePresentationConfig` | A second independent config used by the same consumer. |
| `PollingExample` | Whole-config flags, field and branch checks, changed-ID enumeration, and non-consuming reads in `Update`. |
| `SubscriptionExample` | Whole-config, field, branch, and grouped subscriptions with explicit handle ownership. |
| `BindingExample` | Generated field assignments and method callbacks, several config sources, setup, and disposal. |
| `PlainWeaponConsumer` / `PlainConsumerExample` | A plain C# object's constructor/disposal lifetime owned by a MonoBehaviour. |
| `SampleConfigBase` / `SampleLifecycleConfig` / `LifecycleExample` | Preserving inherited `OnEnable` and `OnValidate` behavior while calling the generated initialization and dirty hooks. |
| `SampleManagedReferenceConfig` / `ManagedReferenceExample` | Polymorphic managed references, lists, and arrays reported as atomic fields. |
| `ManagedReferenceConfigEditor` | An Inspector authoring tool that changes managed-reference types and applies changes through `SerializedObject`. |

Each example component has explicit config references, already assigned in the included prefab. If wiring a component manually, assign its references before enabling it.

## Suggested edits

| Edit | Observe |
| --- | --- |
| Weapon damage. | Damage polling, the matching manual subscriptions, and the bound cached damage field. |
| Aim spread. | The spread field and its enclosing Aim branch are changed. Generated assignments are current before the method callbacks run. |
| A recoil setting under Aim. | Nested tracked-branch flags are available independently of Spread. |
| Reload duration or magazine size. | Reload is reported as one atomic struct; its members have no separate generated field IDs. |
| Projectile speed. | `ProjectileSpeed` appears in the polling log's root IDs; whole-config subscribers also receive the change. |
| Presentation tint or scale. | The same binding consumer responds to a separate config source. |
| Lifecycle movement speed or label. | Custom validation and inherited hooks run alongside generated tracking. |
| A field within the managed effect. | Only the effect field is reported, irrespective of which serialized value changed inside it. |
| Change the effect's concrete type or select `None`. | Replacement and null transitions report the effect field. |
| Edit or reorder managed sequence/array elements in Play Mode. | The polling log reports each collection through its single owning field ID. |
| Undo and Redo an Inspector edit. | The relevant consumers respond to the restored state. |
| Disable and re-enable an example. | Its subscriptions are disposed and recreated through the demonstrated lifecycle. |

For an edit that affects several consumers, all generated field assignments for the processing batch run before subscriber callbacks and bound methods. Each consumer chooses how to rebuild its own derived state.

## Config setup choices

- Use a top-level, non-generic partial `ScriptableObject` with `[LiveConfig]`.
- Keep serialized fields private and expose getters. A private setter on a serialized auto-property also keeps consumer access read-only.
- A serialized struct is atomic by default. Put `[TrackChildren]` on each struct branch for which you need individual child IDs.
- A `[SerializeReference]` field is always atomic. Its serialized contents are compared, including nested changes, but its runtime-dependent child layout has no generated binding paths.
- If the config has no `OnEnable` or `OnValidate`, the generator supplies them. For existing or inherited hooks, follow `SampleLifecycleConfig`: preserve the base hook and call `InitializeLiveConfig()` or `MarkLiveConfigDirty()` directly where shown. Missing initialization is analyzer error `LCFG005`.
- Polling needs no consumer setup. Automatic bindings use `SetupLiveConfig()` and `DisposeLiveConfig()`. Manual subscriptions own the returned handles explicitly.

## Edit Mode, Play Mode, and Player builds

| Context | Behavior |
| --- | --- |
| Edit Mode | Inspector changes are processed on the Editor update loop. The enabled `ExecuteAlways` examples demonstrate callbacks and generated bindings. |
| Play Mode | Processing occurs before `MonoBehaviour.Update`. All polling readers share the same frame's flags; reading does not clear them. |
| Paused Play Mode | The last snapshot remains current. Resume or step a game frame to process pending edits. |
| Player build | The config values and ordinary consumer initialization remain. LiveConfig tracking, subscriptions, polling, and change dispatch do not run. |

The examples initialize values in ordinary code before calling Editor-only setup. This is necessary because binding setup is an Editor feature and does not provide Player initialization.

## Authoring tools

`ManagedReferenceConfigEditor` works through `SerializedObject` and `SerializedProperty`, then applies its edits through Unity. That preserves the normal authoring notification and Undo path. The tool does not call `RequestDiff()` for those applied property edits.

A separate visual editor that directly modifies a config's managed data can call `config.Live.RequestDiff()` once after its edit. This is an authoring-tool integration point. The gameplay examples keep their config access read-only.

## API and diagnostics reference

The package's `Documentation~/LiveConfig.md` explains subscription overloads, exact binding paths and types, and required lifecycle calls. `Documentation~/Architecture.md` describes snapshots, update phases, threading, and supported serialized data.

Unsupported declarations or missing hooks produce analyzer diagnostics. These samples contain valid examples; see the documentation before deliberately removing hooks or changing a binding to an incompatible type.
