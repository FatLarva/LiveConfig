# LiveConfig usage examples

The Usage Examples scene turns the same sample configs into an interactive gallery. Target Lab is the companion Editor window for editing Weapon and Presentation with a live preview.

## Play the gallery

1. Build the **LiveConfig** profile from the **Source Generator Setup** sample and wait for Unity to compile.
2. Import **Usage Examples** from LiveConfig's **Samples** section in Package Manager.
3. Open `Scenes/LiveConfigExamples.unity` inside the imported sample and enter Play Mode.
4. Click inside **Target range** to fire. **Reload** refills the magazine after its configured delay. **Reset** restores the target and clears the hit history.
5. Switch tabs to see magazine capacity through polling, the latest subscription batch, a plain C# consumer's cached values, a moving lifecycle marker, and Burst or Pulse managed effects.

Edit Weapon and Presentation in the Inspector or in Target Lab while the scene runs. Damage changes target integrity, spread and recoil move the reticle and impact points, projectile speed changes travel time, and presentation changes the target's tint and size. Edit Lifecycle and ManagedReference in the Inspector for their tabs. The gallery reads the sample assets while you play.

## Open Target Lab

1. Build the **LiveConfig** profile from the **Source Generator Setup** sample. Wait for Unity to compile before importing this sample.
2. Import **Usage Examples** from LiveConfig's **Samples** section in Package Manager.
3. Open **Window > LiveConfig > Target Lab**. The window selects the included Weapon and Presentation assets automatically.
4. Change damage to fill the meter, spread to resize the outer reticle, or tint and scale to change the target. **Last notification** shows which config field triggered the preview update.
5. Edit the same assets in the Inspector or use Undo and Redo. The preview subscribes to the assets and reacts in Edit Mode and Play Mode.

The controls are a small authoring tool. They record Undo, write the config values directly, mark the asset dirty, and call `Live.RequestDiff()`. Only the subscriber updates the preview. Save the project to persist asset changes.

## Inspect the API examples

The **LiveConfigExamples** object in the scene drives the gallery and prints the focused API callbacks to the Console. Polling runs in Play Mode. Subscription and binding examples also react in Edit Mode.

To restore pristine examples, first save any local changes you want to keep outside the imported sample folder, then reimport **Usage Examples** through Package Manager. A normal import is ready to run without additional asset setup.

## Source map

| Example | What it demonstrates |
| --- | --- |
| `LiveConfigGallery` | In-scene UI that reads the existing examples and visualizes config changes during Play Mode. |
| `LiveConfigTargetLab` | A visual authoring tool that writes config settings, requests a diff, and observes the resulting changes through subscriptions. |
| `SampleWeaponConfig` | Private serialized fields, read-only getters for a `float[]` and a `List<int>`, a serialized auto-property, an inline `AimSettings` class with a nested recoil struct, and an atomic reload struct. |
| `SamplePresentationConfig` | A second independent config used by the same consumer. |
| `PollingExample` | Whole-config flags, field and branch checks, changed-ID enumeration, and non-consuming reads in `Update`. |
| `SubscriptionExample` | Whole-config, field, branch, and grouped subscriptions with explicit handle ownership. |
| `BindingExample` | Bound fields, a typed callback, a parameterless callback shared by Damage and Aim.Spread, and two independently replaceable config sources. |
| `PlainWeaponConsumer` / `PlainConsumerExample` | A plain C# object's constructor/disposal lifetime owned by a MonoBehaviour. |
| `SampleConfigBase` / `SampleLifecycleConfig` / `LifecycleExample` | Preserving inherited `OnEnable` and `OnValidate` behavior while calling the generated initialization and dirty hooks. |
| `SampleManagedReferenceConfig` / `ManagedReferenceExample` | Polymorphic managed references, lists, and arrays reported as atomic fields. |
| `ManagedReferenceConfigEditor` | An Inspector authoring tool that changes managed-reference types and applies changes through `SerializedObject`. |

Each scene component has explicit config references assigned in the included prefab. If wiring a component manually, assign its references before enabling it.

## Suggested edits

| Edit | Observe |
| --- | --- |
| Weapon damage. | Damage polling, the matching manual subscriptions, and the bound cached damage field. |
| Edit **Aim → Spread** in the Inspector or Target Lab. | The in-place edit to `AimSettings` sets `Field.Aim` and `AimField.Spread`. The spread binding updates before the whole-Aim callback runs. |
| A recoil setting under Aim. | Nested tracked-branch flags are available independently of Spread. |
| Reload duration or magazine size. | Reload is reported as one atomic struct; its members have no separate generated field IDs. |
| Projectile speed. | `ProjectileSpeed` appears in the polling log's root IDs; whole-config subscribers also receive the change. |
| In the Weapon Inspector, edit one **Burst Delays** value, reorder two different values, or resize the array. | The `BurstDelays` subscription logs the new sequence. In Play Mode, `PollingExample.Update` sees the same field and logs the delays in their new order. |
| In the Weapon Inspector, add or reorder a **Burst Sizes** entry. | The list's single field flag triggers `BindingExample.OnBurstSizesChanged(IReadOnlyList<int>)`. The callback logs the current sizes alongside the count from its read-only array binding. |
| Presentation tint or scale. | The same binding consumer responds to a separate config source. |
| Pause Play Mode, change both weapon damage and spread in Target Lab, then step one frame. | The grouped `OnBallisticsChanged()` handler logs once with both updated field values. |
| While `BindingExample` is enabled, drag a different weapon config into its **Weapon Config** slot, clear the slot, then Undo. | Its bound weapon fields follow the assigned asset and reset on clearing. The presentation bindings stay active throughout. |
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
- An inline `[Serializable]` class or struct is tracked as one field by default. `SampleWeaponConfig` adds `[TrackChildren]` to `_aim` to expose `Aim.Spread` and `Aim.Recoil`. Inside `AimSettings`, `_recoil` also has `[TrackChildren]`, exposing `Aim.Recoil.Kick`.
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

Target Lab directly modifies each config's managed data and calls `config.Live.RequestDiff()` once per edit. Its preview and the gameplay examples consume read-only values.

## API and diagnostics reference

The package's `Documentation~/LiveConfig.md` explains subscription overloads, compatible binding types, diagnostics for invalid path segments, and required lifecycle calls. `Documentation~/Architecture.md` describes snapshots, update phases, threading, and supported serialized data.

Unsupported declarations or missing hooks produce analyzer diagnostics. These samples contain valid examples; see the documentation before deliberately removing hooks or changing a binding to an incompatible type.
