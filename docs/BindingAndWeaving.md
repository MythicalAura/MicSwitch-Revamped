# Binding and weaving in MicSwitch

Two mechanisms do a lot of the "invisible" work in this codebase. They are the steepest
learning curve here, so this note explains what each one does, where it is used, and the
threading rules that go with them.

## 1. PropertyChanged.Fody - compile-time INPC weaving

**What it does.** The Fody weaver configured in `Sources/MicSwitch/FodyWeavers.xml`
(`<PropertyChanged />`) rewrites property setters **at build time** so that every
auto-property in an `INotifyPropertyChanged` class raises `PropertyChanged` automatically.
No hand-written `RaiseAndSetIfChanged` boilerplate.

**Which classes get woven.** Anything implementing `INotifyPropertyChanged` - in practice,
everything deriving from `DisposableReactiveObject` / `DisposableReactiveObjectWithLogger`
(PoeShared). Those bases also provide:

- `Anchors` - a `CompositeDisposable` for Rx subscriptions; `AddTo(Anchors)` unwires them on disposal.
- A `virtual Dispose()` that disposes `Anchors` (override it to clean up extra resources).
- A `ConcurrentNpcEventInvoker` for the `PropertyChanged` event - raising INPC from a
  background thread is safe by design (the device pipelines genuinely do this).

**`[DoNotNotify]`.** Excludes a property from weaving. Used when a property is a computed
pass-through to a device and INPC is raised manually: see `MultimediaDeviceController.Volume`
and `.Mute`, whose notifications are raised by `Update()` after the 50 ms sampling + change
detection pipeline.

**Package notes.** `PropertyChanged.Fody` 4.x must be referenced with
`PrivateAssets="All"` (Fody 4 emits `FodyPackageReference` warnings otherwise).

**Gotchas.**

- Weaving happens at compile time. If a property "stops notifying" after a refactor, rebuild
  from clean - a stale `obj` can make the weaver skip your changes.
- Only auto-properties (no getter/setter bodies) are woven; properties with bodies are left alone.
- Notification consumers (WPF bindings, ReactiveUI `WhenAnyValue`, DynamicData
  `WhenPropertyChanged`) receive the event **on whatever thread raised it** - see the
  threading rules below.

## 2. PropertyBinder `Binder<T>` - reactive property graphs

**What it is.** A small DSL from the `PropertyBinder` submodule (an upstream repo; the build
is fixed by `PatchPropertyBinder.ps1`, see README build step 4) that wires
"when source property changes -> update target property / run an action" rules.

**Canonical shape used across the codebase:**

```csharp
internal sealed class MultimediaDeviceController : DisposableReactiveObject, IMMDeviceController
{
    // Rules are declared once, statically, and shared by all instances
    private static readonly Binder<MultimediaDeviceController> Binder = new();

    static MultimediaDeviceController()
    {
        Binder.Bind(x => x.MixerControl != null).To(x => x.IsConnected);
    }

    public MultimediaDeviceController(IMMDeviceProvider deviceProvider)
    {
        // ... constructor work ...

        // Per-instance: instantiate the rule graph and keep it alive until disposal
        Binder.Attach(this).AddTo(Anchors);
    }
}
```

**Rule forms** (see `Submodules/PropertyBinder/PropertyBinder/Binder.cs` and
`BinderExtensions.cs` for the full API):

- `Bind(sourceExpr).To(targetExpr)` - propagate a computed value from source to target property.
- `BindAction(sourceExpr)` - run a side-effecting action when the source changes
  (e.g. `CollectionMMDevicesController` fans `SynchronizationIsEnabled` out to child controllers).
- `BindIf(condition, value).To(target)` - conditional write; an overload also accepts an
  `IScheduler` (used by PoeShared's `HotkeyTracker` for the `SuppressKey` rule).
- `Attach(instance)` - returns `IDisposable`; always `AddTo(Anchors)` so disposal unwires the graph.

**Rules of the road.**

- The `Binder` field is `static` (rules shared); `Attach` is per-instance.
- A binder cannot be modified after it has attached watchers - clone it instead
  (`Binder<T>.Clone()` throws `InvalidOperationException` otherwise).
- Rules trigger on `PropertyChanged` - i.e. on the INPC that **Fody wove**. Set a woven
  property -> the Binder reacts -> sets the target (woven again -> may trigger more rules).
  This is how `IsConnected`, `IgnoreModifiers` and the volume/mute fan-out work with no
  hand-written event code.

**Where it is used in MicSwitch:** `CollectionMMDevicesController` (device sync fan-out),
`MultimediaDeviceController` (`IsConnected`), `ComplexMMDeviceController`
(`SynchronizationIsEnabled`), `MainWindowViewModel`, `MicrophoneControllerViewModel`,
`MediaControllerBase<TConfig>`, `HotkeyEditorViewModel` and `MicSwitchOverlayViewModel`.

## 3. Threading rules (Phase 5 audit)

- **View models** marshal reactive streams onto the UI thread with `.ObserveOn(uiScheduler)`
  (`SchedulerProvider.UISchedulerIfNotOnUIThread`) before touching UI-bound state.
- **Device pipelines** intentionally run off the UI thread: `MultimediaDeviceController`
  subscribes to NAudio volume notifications and smooths them through a 50 ms `Sample` timer;
  INPC is raised from pool threads via the concurrency-safe `ConcurrentNpcEventInvoker`.
  WPF bindings auto-marshal scalar INPC updates, and Rx consumers use `ObserveOn`.
- **Hotkeys** run on a dedicated background STA thread (`ComplexHotkeyTracker` + hidden
  `HookForm` message loop). `App.OnExit` disposes the tracker: it posts a close request to
  the form's dispatcher (so `ShowDialog` returns and the thread exits gracefully), then
  disposes the subscriptions and the hotkey tracker's input pipeline.
- **Rule of thumb:** UI-bound state changes go through `ObserveOn(uiScheduler)`; services may
  raise INPC from any thread because the invoker is concurrency-safe.