using System;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace FatLarva.LiveConfig.Samples
{
    public sealed class LiveConfigTargetLab : EditorWindow
    {
        private const float SmallestReticleScale = 0.28f;

        [SerializeField] private SampleWeaponConfig _weapon;
        [SerializeField] private SamplePresentationConfig _presentation;
        private SliderInt _damage;
        private VisualElement _damageFill;
        private Label _damageReadout;
        private Label _lastChanged;
        private ObjectField _presentationAsset;
        private IDisposable _presentationSubscription;
        private Slider _scale;
        private Label _scaleReadout;
        private Slider _spread;
        private Label _spreadReadout;
        private VisualElement _spreadRing;
        private VisualElement _target;
        private ColorField _tint;
        private ObjectField _weaponAsset;

        private IDisposable _weaponSubscription;

        private void OnDisable()
        {
            _weaponSubscription?.Dispose();
            _presentationSubscription?.Dispose();
            _weaponSubscription = null;
            _presentationSubscription = null;
        }

        public void CreateGUI()
        {
            var root = rootVisualElement;
            root.Clear();

            var script = MonoScript.FromScriptableObject(this);
            var editorFolder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(script))?.Replace('\\', '/');
            var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>($"{editorFolder}/LiveConfigTargetLab.uxml");
            var styles = AssetDatabase.LoadAssetAtPath<StyleSheet>($"{editorFolder}/LiveConfigTargetLab.uss");
            if (layout == null || styles == null)
            {
                root.Add(new HelpBox(
                    "Import the LiveConfig Usage Examples to load the Target Lab.",
                    HelpBoxMessageType.Error));
                return;
            }

            var view = layout.Instantiate();
            view.styleSheets.Add(styles);
            view.AddToClassList("lab-view");
            root.Add(view);

            FindControls(view);
            BindTo(_weapon != null ? _weapon : LoadSampleAsset<SampleWeaponConfig>(editorFolder, "Weapon"));
            BindTo(_presentation != null
                ? _presentation
                : LoadSampleAsset<SamplePresentationConfig>(editorFolder, "Presentation"));
            RegisterAuthoringControls();
        }

        [MenuItem("Window/LiveConfig/Target Lab")]
        private static void Open()
        {
            GetWindow<LiveConfigTargetLab>("Target Lab").minSize = new Vector2(580, 370);
        }

        private static T LoadSampleAsset<T>(string editorFolder, string assetName) where T : UnityEngine.Object
        {
            var sampleFolder = Path.GetDirectoryName(editorFolder)?.Replace('\\', '/');
            return AssetDatabase.LoadAssetAtPath<T>($"{sampleFolder}/Data/{assetName}.asset");
        }

        private static void SetScale(VisualElement element, float scale)
        {
            element.style.scale = new Scale(new Vector3(scale, scale, 1f));
        }

        private void FindControls(VisualElement root)
        {
            _weaponAsset = root.Q<ObjectField>("weapon-asset");
            _presentationAsset = root.Q<ObjectField>("presentation-asset");
            _damage = root.Q<SliderInt>("damage");
            _spread = root.Q<Slider>("spread");
            _tint = root.Q<ColorField>("tint");
            _scale = root.Q<Slider>("scale");
            _damageReadout = root.Q<Label>("damage-readout");
            _spreadReadout = root.Q<Label>("spread-readout");
            _scaleReadout = root.Q<Label>("scale-readout");
            _lastChanged = root.Q<Label>("last-changed");
            _damageFill = root.Q("damage-fill");
            _spreadRing = root.Q("spread-ring");
            _target = root.Q("target");

            _weaponAsset.objectType = typeof(SampleWeaponConfig);
            _presentationAsset.objectType = typeof(SamplePresentationConfig);
        }

        private void RegisterAuthoringControls()
        {
            _weaponAsset.RegisterValueChangedCallback(change => BindTo(change.newValue as SampleWeaponConfig));
            _presentationAsset.RegisterValueChangedCallback(change =>
                BindTo(change.newValue as SamplePresentationConfig));
            _damage.RegisterValueChangedCallback(change => ApplyWeaponEdit(change.newValue, _weapon.Aim.Spread));
            _spread.RegisterValueChangedCallback(change => ApplyWeaponEdit(_weapon.Damage, change.newValue));
            _tint.RegisterValueChangedCallback(change => ApplyPresentationEdit(change.newValue, _presentation.Scale));
            _scale.RegisterValueChangedCallback(change => ApplyPresentationEdit(_presentation.Tint, change.newValue));
        }

        private void BindTo(SampleWeaponConfig weapon)
        {
            _weaponSubscription?.Dispose();
            _weaponSubscription = null;
            _weapon = weapon;
            _weaponAsset.SetValueWithoutNotify(weapon);
            _damage.SetEnabled(weapon != null);
            _spread.SetEnabled(weapon != null);
            RenderDamage();
            RenderSpread();

            if (weapon != null)
            {
                _weaponSubscription = weapon.Live.Subscribe(OnWeaponChanged);
            }
        }

        private void BindTo(SamplePresentationConfig presentation)
        {
            _presentationSubscription?.Dispose();
            _presentationSubscription = null;
            _presentation = presentation;
            _presentationAsset.SetValueWithoutNotify(presentation);
            _tint.SetEnabled(presentation != null);
            _scale.SetEnabled(presentation != null);
            RenderTint();
            RenderScale();

            if (presentation != null)
            {
                _presentationSubscription = presentation.Live.Subscribe(OnPresentationChanged);
            }
        }

        private void ApplyWeaponEdit(int damage, float spread)
        {
            Undo.RecordObject(_weapon, "Tune LiveConfig Weapon");
            _weapon.SetAuthoringValues(damage, spread);
            EditorUtility.SetDirty(_weapon);

            // The preview is a separate subscriber. A direct managed write needs an explicit diff request.
            _weapon.Live.RequestDiff();
        }

        private void ApplyPresentationEdit(Color tint, float scale)
        {
            Undo.RecordObject(_presentation, "Tune LiveConfig Presentation");
            _presentation.SetAuthoringValues(tint, scale);
            EditorUtility.SetDirty(_presentation);
            _presentation.Live.RequestDiff();
        }

        private void OnWeaponChanged(SampleWeaponConfig.ChangeSet changes)
        {
            if (changes.HasChanged(SampleWeaponConfig.Field.Damage))
            {
                RenderDamage();
            }

            if (changes.Aim.HasChanged(SampleWeaponConfig.AimField.Spread))
            {
                RenderSpread();
            }

            foreach (var field in changes.GetChanges())
            {
                _lastChanged.text = $"Weapon / {field}";
            }
        }

        private void OnPresentationChanged(SamplePresentationConfig.ChangeSet changes)
        {
            if (changes.HasChanged(SamplePresentationConfig.Field.Tint))
            {
                RenderTint();
            }

            if (changes.HasChanged(SamplePresentationConfig.Field.Scale))
            {
                RenderScale();
            }

            foreach (var field in changes.GetChanges())
            {
                _lastChanged.text = $"Presentation / {field}";
            }
        }

        private void RenderDamage()
        {
            int damage = _weapon == null ? 0 : _weapon.Damage;
            _damage.SetValueWithoutNotify(damage);
            _damageReadout.text = _weapon == null ? "—" : damage.ToString();
            var progress = Mathf.InverseLerp(_damage.lowValue, _damage.highValue, damage);
            _damageFill.style.width = Length.Percent(progress * 100f);
        }

        private void RenderSpread()
        {
            float spread = _weapon == null ? 0f : _weapon.Aim.Spread;
            _spread.SetValueWithoutNotify(spread);
            _spreadReadout.text = _weapon == null ? "—" : $"{spread:0.#}°";
            var progress = Mathf.InverseLerp(_spread.lowValue, _spread.highValue, spread);
            SetScale(_spreadRing, Mathf.Lerp(SmallestReticleScale, 1f, progress));
        }

        private void RenderTint()
        {
            Color tint = _presentation == null ? Color.clear : _presentation.Tint;
            _tint.SetValueWithoutNotify(tint);
            _target.style.backgroundColor = tint;
            _damageFill.style.backgroundColor = tint;
        }

        private void RenderScale()
        {
            float scale = _presentation == null ? 0f : _presentation.Scale;
            _scale.SetValueWithoutNotify(scale);
            _scaleReadout.text = _presentation == null ? "—" : $"{scale:0.##}×";
            SetScale(_target, scale);
        }
    }
}