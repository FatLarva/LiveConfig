# LiveConfig architecture

The [LiveConfig guide](LiveConfig.md) shows config declarations, polling, and binding examples.

LiveConfig turns Editor change notifications into typed sets of field IDs. A notification identifies a config to compare. A generated comparison determines which supported serialized values changed, and a shared update loop publishes one result for all consumers in the same processing phase. This keeps the field-level result independent of Unity's notification order and lets polling and callbacks share the same work.

## From a Unity edit to consumers

```mermaid
flowchart TD
    Validate["OnValidate"] --> Queue["Pending config requests"]
    Editor["Editor property-change events"] --> Queue
    Direct["RequestDiff after a C# write"] --> Queue
    Queue --> Diff["Compare requested configs"]
    Diff --> Bind["Assign bound fields and capture method arguments"]
    Bind --> Call["Invoke callbacks and bound methods"]
    Call --> Poll["Update reads the published changes"]
```

The diagram shows Play Mode ordering. In Edit Mode, the Editor update runs the same comparison and dispatch phases, and `Live.Changes` remains readable for that Editor tick.

`OnValidate` queues its own instance. The generator supplies the hook if the config has no own or inherited hook. For a custom hook, preserve validation and call `MarkLiveConfigDirty()` after it. C# writes use `config.Live.RequestDiff()` after the final write. The request contains the config identity. Field values are read during processing, so several writes can collapse to one comparison or to an empty result if they restore the baseline.

`ConfigObjectChangeListener` reads `ChangeAssetObjectProperties` events from `ObjectChangeEvents.changesPublished`. It resolves each reported entity ID and queues it if the result is a live `ScriptableObject`. This also covers Undo and Redo when they publish a matching event. The dispatcher selects existing trackers for the queued objects, so an untracked asset causes no comparison and stays untracked. The event identifies an object and provides no serialized field path, so LiveConfig compares every supported field of each matched config. The event can arrive after the current processing phase, in which case the next phase handles it. Validation and Editor notifications can request the same identity safely.

Editing a consumer's config slot changes which asset it observes. The listener queues active consumers by the entity IDs in asset and component property events. A prefab instance update identifies the root, so the listener checks for registered consumers on that instance and its children. At the start of the next processing phase, each queued consumer refreshes its source references before config changes are dispatched. This prevents an edit to the old asset in the same batch from updating a consumer that has already switched away.

## Runtime responsibilities

| Component | Responsibility |
| --- | --- |
| Generated `LiveConfigApi` | Owns the typed baseline and tracker for one config. Reads serialized values, computes the mask, and exposes typed polling and subscriptions. |
| `ConfigObjectChangeListener` | Converts relevant Unity Editor property-change events into targeted requests. |
| `ConfigBindingWatcher` | Keeps weak registrations for active Unity consumers and coalesces requests to check their source references. |
| `ConfigUpdates` | Accepts and coalesces requests, including `OnValidate` requests made on a loading thread. Swaps the pending set into the dispatcher so later requests can form the next batch. |
| `ConfigIdentity` | Compares and hashes config owners by managed reference identity without calling Unity APIs. |
| `ConfigTrackerRegistry` | Keeps weak tracker registrations, removes dead registrations, and refreshes baselines on Play Mode entry. |
| `ConfigUpdateLoop` | Handles Editor lifecycle, prepares Play sessions, and advances the tick at the appropriate Editor update or game frame. |
| `ConfigPlayerLoop` | Installs or removes the LiveConfig marker in the current PlayerLoop while preserving other systems. |
| `ConfigChangeDispatcher` | Selects requested trackers and runs phase boundaries across the entire batch. |
| `IConfigTracker` | Gives the registry and dispatcher a common contract for baseline reset, comparison, and both dispatch passes. |
| `ConfigTracker<TChange>` | Keeps the current publication, its tick, and both subscription lists for one config. Manages publication limits and deferred baseline resets. |
| `ConfigSubscription<TChange>` | Represents one callback registration. Disposal disables the callback and lets the tracker remove its entry safely. |
| `ConfigBindingSlot<T>` | Keeps the current asset and subscriptions for one source member. A change of identity disconnects that source and applies its bindings to the replacement. |
| `DisposableGroup` | Groups each slot's subscriptions and owns the slots and watcher for a consumer's lifetime. Releases them on disposal or if setup fails partway. |
| `ChangeMaskBuilder` | Accumulates changed bits during a comparison or filter construction and transfers them to a mask. |
| `ChangeMask` | Holds immutable bit storage and supports bit tests and intersections. |
| `ChangeSet<TField>` | Exposes the mask range for one level of the schema as typed change tests and enumeration. |
| `SerializedFieldReader` | Builds typed reader delegates for serialized fields that generated code cannot access directly. |
| `ArraySnapshot` | Stores a typed array baseline for arrays and lists of supported values or Unity object references, reusing it while the count and ordered elements match. |
| `ManagedReferenceSnapshot` | Captures serialized property subtrees for curves, gradients, inline collection elements, incomplete inline layouts and managed-reference fields. Records identity and concrete types for managed-reference edges. |
| `LiveConfigPathAttribute` | Carries the path and bit on generated readers for consumers compiled in a separate assembly. |
| `ConfigThread` | Applies `InternalEditorUtility.CurrentThreadIsMainThread()` for tracking operations. |

`InternalEditorUtility.CurrentThreadIsMainThread()` is an Editor-only `UnityEditorInternal` API verified with Unity 6000.6. Check its availability when upgrading Unity.

## Baselines and lifetimes

The generated `OnEnable` creates `Live`, captures loaded serialized values, and registers the tracker. An earlier main-thread read of `Live` can create it first. `OnEnable` then refreshes that baseline and clears the current flags while keeping subscriptions. For an existing `OnEnable`, call the generated `InitializeLiveConfig()` directly on the instance after your initialization. Preserve an inherited hook in the same way. `LCFG005` reports a missing direct call in the Editor compilation. The analyzer identifies the call, and the config author controls which runtime paths execute it.

The config owns its `Live` instance. Weak registration lets an unused config and tracker be reclaimed. The loop prunes dead registrations, including trackers whose Unity owners were destroyed. Pending requests hold their owner references until the batch is processed or discarded. The dispatcher holds matching trackers for the duration of that batch.

Call `SetupLiveConfig()` when a generated consumer starts. Each source has its own bindings. Setup copies current values into bound fields and installs subscriptions for assigned sources. Bound fields for an empty source receive `default`. On an Inspector edit to an active Unity consumer, LiveConfig checks source identity, releases subscriptions to a replaced asset and initializes the replacement's bound fields. Other sources keep their subscriptions. Bound methods run when the attached config publishes a matching change. Plain C# consumers call `SetupLiveConfig()` after changing a source directly.

Call `DisposeLiveConfig()` when the consumer is disabled or disposed. Repeated disposal is safe. Manual subscriptions also return `IDisposable` handles. Release them when the consumer ends its lifetime, since active callbacks may keep their targets alive. A polling consumer uses the config reference it already owns and needs no subscription handle.

Play entry prepares tracked configs once per session. In the same managed domain, LiveConfig discards requests carried over from Edit Mode and captures fresh baselines while preserving the live trackers' subscriptions. It advances the tick so Edit Mode flags expire. Requests received after the discard can be processed in Play Mode. A new managed domain has fresh registrations, and each config initializes as it loads. Newly loaded configs in either mode capture their baseline through `OnEnable`.

## Processing order and visibility

Each processing phase advances one tick, even when the pending queue is empty. A tracker's `CurrentChanges` returns its publication only on the tick that produced it. This lets a stale mask expire without clearing every tracker each frame. A retained `ChangeSet` is an immutable snapshot of field IDs. It does not capture the field values themselves. Reading current flags is repeatable within the tick, subject to lifecycle reinitialization.

The dispatcher takes the pending batch at the start of processing. It checks the weak registry for matching owners and skips the scan when the queue is empty. A matched tracker incurs a comparison of its supported fields. Other trackers only incur the registry membership check. The dispatcher runs these passes over the whole batch.

1. Compare each requested config and publish its change mask if any bits are set.
2. Apply generated field assignments and capture arguments for generated method bindings.
3. Invoke manual subscription callbacks and generated bound methods.

The phase boundary matters when a consumer binds to several configs or a callback reads another config's flags or bound fields. All comparisons and generated assignments for the batch have run before a callback executes. Generated methods receive the argument captured during the assignment phase. A captured reference still points to a live object, and an earlier callback can mutate that object's contents. Use explicit dependencies if callbacks need to coordinate with each other. The ordering contract is between phases.

A request made during processing enters the next pending batch. This prevents a callback write followed by `RequestDiff()` from interrupting the batch already being dispatched. The tracker also fixes the subscription limits when publishing. Disposing an active subscription prevents a later invocation in the same publication, and new subscriptions added after publication do not join it. A baseline reset requested during collection or publication waits for the tracker to finish the affected work. The tracker logs diff and callback exceptions so dispatch can continue with other work.

| Mode | Processing and snapshot visibility |
| --- | --- |
| Edit Mode | `EditorApplication.update` advances the tick. The comparison and dispatch run in that Editor update if requests are pending. |
| Play Mode | A marker in the current PlayerLoop runs immediately before `Update.ScriptRunBehaviourUpdate`. Frame gating allows one LiveConfig phase per `Time.frameCount`. Requests that reach it in time are visible from that frame's `MonoBehaviour.Update`. |
| Paused Play Mode | Editor updates leave the game tick and last snapshot in place. Pending requests wait for the game loop. |
| Step while paused | A PlayerLoop step can advance the frame and process requests while the Editor still reports that Play Mode is paused. The resulting snapshot remains current until a later game tick. |

Placement before `ScriptRunBehaviourUpdate` gives polling consumers access during `Update`. Earlier game phases such as `FixedUpdate`, and requests made after the queue is taken, have different timing. The hook is inserted into Unity's current PlayerLoop and removes its own marker on cleanup. Custom PlayerLoops must keep the `ScriptRunBehaviourUpdate` phase and preserve the installed hook if they replace the loop later.

## Comparing values and representing changes

`ConfigSchema` builds a compile-time schema for supported serialized fields. An inline serialized class or struct is an atomic field by default. `[TrackChildren]` exposes direct child IDs, and applying it again to a child branch exposes that branch's children. A changed leaf sets its own bit and the bits of its exposed ancestors. As a result, testing `WeaponConfig.Field.Aim` detects a change under `Aim`, while testing `WeaponConfig.AimField.Spread` filters to `Spread`.

An Inspector edit can modify an inline class in place. LiveConfig captures the serialized values independently of that instance, so comparing against the previous baseline detects the edit. Replacing an inline instance with another instance with the same serialized values leaves its flag clear. An expanded class exposes supported serialized fields declared by its base classes, including private fields marked `[SerializeField]`. For a recursive class, leave the field that refers back to the enclosing type unmarked to keep the generated paths finite.

Generated code captures the selected values into a typed snapshot, compares them against the previous baseline, and advances the baseline. Ordinary values use `EqualityComparer<T>.Default`. Unity object fields use managed reference identity, so modifying a referenced object's contents leaves the reference field unchanged. The generator uses direct access where possible and caches typed reader delegates for otherwise inaccessible serialized fields. Comparison happens once per requested config per phase. Polling and subscription filters use the mask already produced by that comparison.

An `AnimationCurve` snapshot copies the keys and both wrap modes. A `Gradient` snapshot copies its color and alpha keys, mode and color space. The Editor can change these values in place. A closed generic serializable struct is inspected with its concrete type arguments. If a struct's serialized fields cannot all be represented as typed reads, the generator snapshots the serialized subtree for its owning flag. A change to a member without an exposed child ID can therefore still mark the struct as changed.

### Ordinary arrays and lists

A one-dimensional serialized array or `List<T>` contributes one bit at its field path. The baseline stores element values independently because an Inspector edit can modify the collection in place. Comparison checks the element count and their order. Replacing `[1, 2]` with a new `[1, 2]` leaves the flag clear. Swapping the values to `[2, 1]` marks the field. Every subscriber and polling reader observes that same bit, regardless of how many indices changed in the batch.

For scalars, strings, supported Unity value types and Unity object references, the generated capture reads the typed collection directly. It reuses the previous snapshot when the count and every slot match, and copies the current elements when the contents change. Unity object elements compare by reference identity. For a collection of inline serializable classes or structs, the generated capture reads the serialized subtree. This also catches edits inside a mutable element.

### Managed-reference fields

`[SerializeReference]` is atomic at the field boundary. A class or interface field, or a one-dimensional array or `List<T>` of managed references, gets one ID where its containing path is exposed. A managed reference inside an inline class or struct also contributes to the enclosing field's change flag. `[TrackChildren]` on the enclosing field can expose the reference field's own ID. The declared type can allow several concrete serialized layouts, so the generator keeps those runtime layouts outside the typed path schema. `[TrackChildren]` on the managed-reference field reports `LCFG003`.

A config that tracks managed references opens one fresh `SerializedObject` during each baseline or comparison capture and disposes it afterward. `ManagedReferenceSnapshot` uses `SerializedProperty` to read each relevant subtree on the Editor thread. It compares the copied serialized structure and leaf values exactly. For managed-reference edges it also keeps Unity's ID, the concrete type, and the instance identity. This detects an in-place edit, a replacement with equal serialized data, a type change, and transitions to or from `null`. The property content hash alone can miss edits below managed-reference edges.

The walk records every reference edge and keeps a visited set of managed IDs for each captured field. It visits an instance's properties once within that field, so cycles terminate. If two tracked fields share a node, each field captures and compares its own reachable graph. Editing that node marks both fields. Unity object references inside the graph contribute their object identity. The walk ends at those references.

Capture work grows with the number of visited serialized properties across the tracked graphs. The native reader, snapshots, visited sets, and boxed leaf values are allocated during baseline or queued comparison capture. All fields that need a serialized subtree share one `SerializedObject` per config capture. A config whose fields all use typed reads, including `float[]` and `List<float>`, avoids that allocation. Polling reads the published mask and never walks a graph.

### Change masks

The first 64 change bits fit in a `ulong`. Additional words are allocated when a bit above 63 is set. The builder transfers these words to the published mask, so subsequent comparisons cannot mutate a retained snapshot. Each typed root or branch view covers its own contiguous range of the mask. The struct enumerator walks set bits and converts the local indices to the generated enum values. Group subscriptions use a mask intersection to decide whether to invoke the callback. These IDs describe the generated schema for this build. Persist config values or paths as appropriate for the application.

## Generated code and the Editor boundary

`LiveConfig.Attributes.dll` supplies the three authoring attributes to both Editor and Player compilations. Their conditional declarations omit applications from Player metadata. `LiveConfig.Generator.dll` supplies the Roslyn generator and analyzers. The generator emits the config and consumer partials for `UNITY_EDITOR`. The shared package assembly `FatLarva.LiveConfig.Editor` also compiles only in the Editor.

`ConfigEmitter` builds the typed config API and snapshots from the schema. `BindingEmitter` validates the target member and path, resolves the matching field type and bit, and emits the setup and disposal methods. Collection bindings accept compatible read-only interfaces through an implicit reference conversion. Each receives the live collection instance. Within one compilation the generator uses the config's source schema. Across assemblies it reads `LiveConfigPathAttribute` metadata on generated readers. Those readers, numeric bits, and shared tracking helpers are used by generated code across assembly boundaries. Application code uses the typed methods on `Live` and the generated consumer lifecycle methods. Build the **LiveConfig** profile in **Tools > Source Gen Builder** to update the installed DLLs after generator or attribute source edits.

## Package layout

| Folder | Responsibilities |
| --- | --- |
| `Editor/Changes` | Change masks, mask builders, and typed change-set views. |
| `Editor/Tracking` | Per-config trackers, the weak tracker registry, and subscription lifetime. |
| `Editor/Updates` | Editor notifications, request scheduling, dispatch, and PlayerLoop integration. |
| `Editor/Serialization` | Serialized field access, binding path metadata, and collection and managed-reference snapshots. |
| `Generator~/Generator/Schema` | Supported-field rules, config paths, and read access analysis. |
| `Generator~/Generator/Emission` | Generated config and consumer partial classes. |
| `Generator~/Generator/Analysis` | Lifecycle analyzers. |

The folders organize source files within the existing namespaces and assemblies.

## Boundaries

- Main-thread access is required for tracker creation, polling, subscribing, disposal, diffing, and dispatch. The `OnValidate` request path enqueues by managed reference identity without calling Unity APIs or accessing `Live`. This allows it to run on a loading thread. The public `config.Live` entry point belongs on the Editor thread.
- Direct writes require an explicit diff request unless they also reach a supported Unity notification path. Asset changes from disk imports or custom tools are observed when Unity sends a supported notification for an already tracked instance or that code requests a diff. A reload captures a new baseline. For a custom tool that must publish a change, use `Live.RequestDiff()` after modifying the existing config on the Editor thread.
- Ordinary `List<T>` and one-dimensional arrays support a single level of elements. Jagged arrays, multidimensional arrays, and nested collections fall outside the generated schema. A reference to another Unity asset is tracked by identity. Give the referenced asset its own LiveConfig tracker if consumers need to observe its fields.

## Editor verification scenarios

Open `Assets/LiveConfigDemo/LiveConfigDemo.unity` and select `Assets/LiveConfigDemo/WeaponConfig.asset` in the Inspector.

| Scenario | Expected result |
| --- | --- |
| Change `Aim.Spread` in Edit Mode, then Undo and Redo. | The demo logs the final `Spread` value and the `Aim` binding on the processing tick for each distinct observed state. The `Aim` binding sees the updated cached spread. |
| Change `Aim.Recoil`. | The `Aim` method runs. The `Aim.Spread` method runs only when its own field changes. |
| Change `HipFire.Spread` in Play Mode. | The next eligible `Update` logs both the `HipFire` branch and the `HipFire.Spread` field. The flags expire on the next game frame with no change. |
| Pause Play Mode, edit `HipFire.Spread`, and step once. | The step publishes eligible pending changes. Further Editor updates while paused preserve that step's snapshot. |
| Make several writes to a config and request a diff after each, within one processing interval. | The batch compares the final values once. Restoring the baseline before processing yields no change. |
| Edit two configs in one batch, with a bound field on each, then log both fields from a method binding. | The method runs with both generated field assignments already applied. |
| Make another C# write and `RequestDiff()` inside a callback. | Its comparison occurs in a later processing phase. |
| Add or dispose a subscription from a callback. | The newly added subscription starts with a later publication. A disposed callback is skipped if its turn comes later in the current publication. |
| Enter Play Mode with domain reload disabled, and repeat after returning to Edit Mode. | The Play session starts with a fresh baseline and no stale Edit Mode change flags. Existing in-domain bindings follow their consumer lifecycle. |
| Change an unrelated asset, then Undo or Redo its edit. | The object-change listener targets the reported asset only. The dispatcher performs no tracked config comparisons for that asset. |
| In a config fixture with more than 64 generated bits, change a field above bit 63 and retain the resulting `ChangeSet`. | The typed ID can be tested and enumerated. A later change leaves the retained snapshot's bits intact. |
| Give a config a custom `OnEnable` and remove its `InitializeLiveConfig()` call. | The Editor compilation reports `LCFG005`. Restore the direct call after initialization and confirm the diagnostic clears. |

To verify managed references, use a config with a polymorphic `[SerializeReference]` field, a managed-reference list, and two fields that share a node.

| Scenario | Expected result |
| --- | --- |
| Edit a serialized member in place, then Undo and Redo the edit. | The owning field's ID appears once for each distinct processed state. |
| Replace a reference with an equal-valued instance, switch concrete type, or assign `null`. | Each replacement reports the owning field's ID. |
| Insert, remove, or reorder managed-reference list elements. | The list's field ID covers the change. |
| Edit a shared node or link a node to itself. | Every tracked field whose reachable graph changed is reported. The snapshot walk terminates on cycles. |
| Edit the contents of a Unity asset referenced by the managed graph. | The graph's reference flag changes only when its reference value changes. |
