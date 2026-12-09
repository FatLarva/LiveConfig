using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace FatLarva.LiveConfig.Samples
{
    [RequireComponent(typeof(UIDocument))]
    public sealed class LiveConfigGallery : MonoBehaviour
    {
        private const float ReadoutInterval = 0.1f;
        private const float MotionLaneLength = 12f;

        [SerializeField] private SampleWeaponConfig _weapon;
        [SerializeField] private PollingExample _polling;
        [SerializeField] private SubscriptionExample _subscriptions;
        [SerializeField] private BindingExample _bindings;
        [SerializeField] private PlainConsumerExample _plain;
        [SerializeField] private LifecycleExample _lifecycle;
        [SerializeField] private ManagedReferenceExample _references;

        private readonly SampleTargetRange _range = new SampleTargetRange();
        private Vector2 _aim;
        private LiveConfigGalleryCanvas _canvas;
        private Label _description;
        private float _effectCycle;
        private Label[] _metricNames;
        private Label[] _metricValues;
        private float _motion;
        private float _nextReadout;
        private VisualElement _rangeActions;
        private Button _reload;
        private Button _reset;
        private Screen _screen;
        private Label _status;
        private Action[] _tabActions;
        private Button[] _tabs;
        private Label _title;

        private void Start()
        {
            ResetRange();
            SelectScreen(Screen.Range);
        }

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            _range.Tick(delta, _polling.Reload.MagazineSize, SampleTargetRange.Radius(_bindings.Scale));
            _motion = Mathf.Repeat(_motion + delta * _lifecycle.MovementSpeed / MotionLaneLength, 2f);
            _effectCycle += delta;
            DrawScreen();

            if (Time.unscaledTime >= _nextReadout)
            {
                _nextReadout = Time.unscaledTime + ReadoutInterval;
                RefreshReadout();
            }
        }

        private void OnEnable()
        {
            var root = GetComponent<UIDocument>().rootVisualElement;
            _title = root.Q<Label>("screen-title");
            _description = root.Q<Label>("screen-description");
            _status = root.Q<Label>("status");
            _metricNames = new[]
            {
                root.Q<Label>("metric-a-name"), root.Q<Label>("metric-b-name"), root.Q<Label>("metric-c-name"),
            };
            _metricValues = new[]
            {
                root.Q<Label>("metric-a-value"), root.Q<Label>("metric-b-value"), root.Q<Label>("metric-c-value"),
            };
            _tabs = new[]
            {
                root.Q<Button>("range-tab"), root.Q<Button>("polling-tab"), root.Q<Button>("subscriptions-tab"),
                root.Q<Button>("plain-tab"), root.Q<Button>("lifecycle-tab"), root.Q<Button>("references-tab"),
            };
            _tabActions = new Action[_tabs.Length];
            for (int i = 0; i < _tabs.Length; i++)
            {
                var screen = (Screen)i;
                _tabActions[i] = () => SelectScreen(screen);
                _tabs[i].clicked += _tabActions[i];
            }

            _rangeActions = root.Q("range-actions");
            _reload = root.Q<Button>("reload-button");
            _reset = root.Q<Button>("reset-button");
            _reload.clicked += Reload;
            _reset.clicked += ResetRange;

            _canvas = new LiveConfigGalleryCanvas();
            _canvas.name = "gallery-canvas";
            _canvas.style.flexGrow = 1;
            root.Q("visual-host").Add(_canvas);
            _canvas.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            _canvas.RegisterCallback<PointerDownEvent>(OnPointerDown);
            SelectScreen(_screen);
        }

        private void OnDisable()
        {
            if (_canvas == null)
            {
                return;
            }

            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].clicked -= _tabActions[i];
            }

            _reload.clicked -= Reload;
            _reset.clicked -= ResetRange;
            _canvas.UnregisterCallback<PointerMoveEvent>(OnPointerMove);
            _canvas.UnregisterCallback<PointerDownEvent>(OnPointerDown);
            _canvas.RemoveFromHierarchy();
        }

        private void SelectScreen(Screen screen)
        {
            _screen = screen;
            for (int i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].EnableInClassList("is-active", i == (int)screen);
            }

            _rangeActions.style.display = screen == Screen.Range ? DisplayStyle.Flex : DisplayStyle.None;
            switch (screen)
            {
                case Screen.Range:
                    SetHeading("Target range",
                        "Click to fire. Generated bindings update the range when you tune Weapon and Presentation.",
                        "MAGAZINE", "HITS / SHOTS", "TARGET INTEGRITY");
                    break;
                case Screen.Polling:
                    SetHeading("Polling", "The magazine shows the latest Reload value read by PollingExample.",
                        "DAMAGE", "SPREAD", "RELOAD TIME");
                    break;
                case Screen.Subscriptions:
                    SetHeading("Subscriptions", "Edit Weapon to light up the fields included in the last notification.",
                        "DAMAGE", "AIM SPREAD", "PROJECTILE SPEED");
                    break;
                case Screen.Plain:
                    SetHeading("Plain C# consumer", "The dial reads values cached by an ordinary C# object.",
                        "CACHED DAMAGE", "CACHED SPREAD", "OWNER");
                    break;
                case Screen.Lifecycle:
                    SetHeading("Lifecycle",
                        "Edit Movement Speed and Label on the Lifecycle asset to change the moving marker.",
                        "MOVEMENT SPEED", "LABEL", "SOURCE");
                    break;
                case Screen.References:
                    SetHeading("Managed references",
                        "On the ManagedReference asset, change Effect to Burst, Pulse, or None.",
                        "EFFECT", "STRENGTH", "TIMING");
                    break;
            }

            DrawScreen();
            RefreshReadout();
        }

        private void DrawScreen()
        {
            switch (_screen)
            {
                case Screen.Range:
                    _canvas.SetRange(_aim, SampleTargetRange.Spread(_bindings.Spread),
                        SampleTargetRange.Radius(_bindings.Scale), _bindings.Tint,
                        (float)_range.Integrity / SampleTargetRange.FullIntegrity,
                        _range.Impacts, _range.Origin, _range.Projectile, _range.Recoil);
                    break;
                case Screen.Polling:
                    _canvas.SetDots(_polling.Reload.MagazineSize, _polling.Reload.MagazineSize);
                    break;
                case Screen.Subscriptions:
#if UNITY_EDITOR
                    var changes = _subscriptions.LastChanges;
                    _canvas.SetSignals(changes.HasChanged(SampleWeaponConfig.Field.Damage),
                        changes.HasChanged(SampleWeaponConfig.Field.Aim),
                        changes.HasChanged(SampleWeaponConfig.Field.Reload),
                        changes.HasChanged(SampleWeaponConfig.Field.ProjectileSpeed));
#else
                    _canvas.SetSignals(false, false, false, false);
#endif
                    break;
                case Screen.Plain:
                    _canvas.SetDial(Mathf.Clamp01((float)_plain.Damage / SampleTargetRange.FullIntegrity),
                        SampleTargetRange.Spread(_plain.Spread));
                    break;
                case Screen.Lifecycle:
                    _canvas.SetMotion(1f - Mathf.Abs(1f - _motion));
                    break;
                case Screen.References:
                    DrawEffect();
                    break;
            }
        }

        private void DrawEffect()
        {
            float strength = _references.CachedStrength;
            switch (_references.ActiveEffect)
            {
                case BurstEffect burst:
                    float sequence = burst.Count * burst.IntervalSeconds;
                    float burstPhase = sequence > 0 ? Mathf.Repeat(_effectCycle, sequence) / sequence : 1f;
                    _canvas.SetEffect(burst.Count, burstPhase, strength, true);
                    break;
                case PulseEffect pulse:
                    float time = Mathf.Repeat(_effectCycle, Mathf.Max(pulse.DurationSeconds, Mathf.Epsilon));
                    float pulsePhase = Mathf.Repeat(time * pulse.FrequencyHz, 1f);
                    _canvas.SetEffect(1, pulsePhase, strength, false);
                    break;
                default:
                    _canvas.SetEffect(0, 0f, 0f, false);
                    break;
            }
        }

        private void RefreshReadout()
        {
            switch (_screen)
            {
                case Screen.Range:
                    SetReadout($"{_range.Rounds} / {_range.Capacity}", $"{_range.Hits} / {_range.Shots}",
                        $"{_range.Integrity}%", RangeStatus());
                    _reload.SetEnabled(!_range.IsReloading && _range.Rounds < _range.Capacity);
                    break;
                case Screen.Polling:
                    SetReadout($"{_polling.Damage}", $"{_polling.Spread:0.##}°",
                        $"{_polling.Reload.DurationSeconds:0.##} s",
                        $"{_polling.Reload.MagazineSize} rounds · recoil kick {_polling.RecoilKick:0.##}°");
                    break;
                case Screen.Subscriptions:
                    SetReadout($"{_weapon.Damage}", $"{_weapon.Aim.Spread:0.##}°",
                        $"{_weapon.ProjectileSpeed:0.##} m/s",
#if UNITY_EDITOR
                        _subscriptions.LastChanges.HasChanges
                            ? "The lit channels belong to the most recent batch."
                            : "Waiting for the first edit to Weapon.");
#else
                        "LiveConfig notifications are available in the Unity Editor.");
#endif
                    break;
                case Screen.Plain:
                    SetReadout($"{_plain.Damage}", $"{_plain.Spread:0.##}°", "Plain C#",
                        "The component creates and disposes PlainWeaponConsumer.");
                    break;
                case Screen.Lifecycle:
                    SetReadout($"{_lifecycle.MovementSpeed:0.##} m/s", _lifecycle.Label, "Lifecycle",
                        "Uses the config’s custom validation and inherited lifecycle hooks.");
                    break;
                case Screen.References:
                    var effect = _references.ActiveEffect;
                    SetReadout(effect?.GetType().Name ?? "None", $"{_references.CachedStrength:P0}",
                        EffectTiming(effect), "The effect is tracked as one field, including its nested values.");
                    break;
            }
        }

        private void SetHeading(string title, string description, string first, string second, string third)
        {
            _title.text = title;
            _description.text = description;
            _metricNames[0].text = first;
            _metricNames[1].text = second;
            _metricNames[2].text = third;
        }

        private void SetReadout(string first, string second, string third, string status)
        {
            _metricValues[0].text = first;
            _metricValues[1].text = second;
            _metricValues[2].text = third;
            _status.text = status;
        }

        private string RangeStatus()
        {
            if (_range.IsReloading)
            {
                return $"Reloading · {_range.ReloadRemaining:0.0} s";
            }

            if (_range.Integrity == 0)
            {
                return "Target cleared. Reset the range to start again.";
            }

            if (_range.Rounds == 0 && !_range.IsShotInFlight)
            {
                return "Magazine empty. Reload to continue.";
            }

            if (_weapon.ProjectileSpeed <= 0)
            {
                return "Set Projectile Speed above zero to fire.";
            }

            string result = _range.IsShotInFlight
                ? "In flight"
                : _range.LastHit switch
                {
                    true => "Hit",
                    false => "Miss",
                    _ => "Ready",
                };
            return
                $"{result} · {_bindings.Damage} damage · {_weapon.ProjectileSpeed:0.##} m/s · {_bindings.Spread:0.##}° spread";
        }

        private static string EffectTiming(SampleEffect effect)
        {
            return effect switch
            {
                BurstEffect burst => $"{burst.Count} × {burst.IntervalSeconds:0.##} s",
                PulseEffect pulse => $"{pulse.FrequencyHz:0.##} Hz",
                _ => "—",
            };
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            _aim = BoardPosition(evt.localPosition);
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (_screen == Screen.Range && evt.button == 0 && _bindings.Aim != null)
            {
                _aim = BoardPosition(evt.localPosition);
                _range.Fire(_aim, _bindings.Damage, _bindings.Spread,
                    _bindings.Aim.Recoil, _weapon.ProjectileSpeed);
            }
        }

        private Vector2 BoardPosition(Vector2 position)
        {
            Rect bounds = _canvas.contentRect;
            float scale = Mathf.Min(bounds.width, bounds.height) * 0.5f;
            return scale > 0 ? (position - bounds.center) / scale : Vector2.zero;
        }

        private void Reload()
        {
            _range.Reload(_polling.Reload.DurationSeconds);
        }

        private void ResetRange()
        {
            _range.Reset(_polling.Reload.MagazineSize);
            _aim = Vector2.zero;
        }

        private enum Screen
        {
            Range,
            Polling,
            Subscriptions,
            Plain,
            Lifecycle,
            References,
        }
    }
}