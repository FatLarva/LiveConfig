using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [ExecuteAlways]
    public sealed partial class BindingExample : MonoBehaviour
    {
        [SerializeField] private SampleWeaponConfig _weaponConfig;
        [SerializeField] private SamplePresentationConfig _presentationConfig;

        [TrackChange(nameof(_weaponConfig), "Damage")]
        private int _damage;

        [TrackChange(nameof(_weaponConfig), "Aim.Spread")]
        private float _spread;

        [TrackChange(nameof(_presentationConfig), "Tint")]
        private Color _tint;

        [TrackChange(nameof(_weaponConfig), "BurstDelays")]
        private IReadOnlyList<float> _burstDelays;

        [TrackChange(nameof(_weaponConfig), "Aim")]
        private AimSettings _aim;

        [TrackChange(nameof(_presentationConfig), "Scale")]
        private float _scale;

        public int Damage => _damage;
        public float Spread => _spread;
        public Color Tint => _tint;
        public AimSettings Aim => _aim;
        public float Scale => _scale;

        private void OnEnable()
        {
            // Game initialization remains valid when generated Editor hooks are absent in a Player.
            _aim = _weaponConfig != null ? _weaponConfig.Aim : null;
            _spread = _aim?.Spread ?? 0f;
            _damage = _weaponConfig != null ? _weaponConfig.Damage : 0;
            _burstDelays = _weaponConfig != null ? _weaponConfig.BurstDelays : null;
            _tint = _presentationConfig != null ? _presentationConfig.Tint : default;
            _scale = _presentationConfig != null ? _presentationConfig.Scale : 0f;

#if UNITY_EDITOR
            // One call owns the generated subscriptions to both config instances.
            SetupLiveConfig();
#endif
        }

#if UNITY_EDITOR
        private void OnDisable()
        {
            DisposeLiveConfig();
        }

        [TrackChange(nameof(_weaponConfig), "BurstSizes")]
        private void OnBurstSizesChanged(IReadOnlyList<int> sizes)
        {
            Debug.Log($"[LiveConfig Samples/Bindings] Burst sizes: {string.Join(", ", sizes)}. " +
                      $"The burst schedule has {_burstDelays.Count} delay settings.", this);
        }

        [TrackChange(nameof(_weaponConfig), "Damage", "Aim.Spread")]
        private void OnBallisticsChanged()
        {
            Debug.Log($"[LiveConfig Samples/Bindings] Ballistics changed: damage={_damage}, spread={_spread}.", this);
        }

        [TrackChange(nameof(_weaponConfig), "Aim")]
        private void OnAimChanged(AimSettings aim)
        {
            Debug.Log($"[LiveConfig Samples/Bindings] Whole Aim branch: spread={aim.Spread}, kick={aim.Recoil.Kick}.", this);
        }

        [TrackChange(nameof(_presentationConfig), "Tint")]
        private void OnTintChanged(Color tint)
        {
            // All generated field assignments in the batch precede these method callbacks.
            Debug.Log($"[LiveConfig Samples/Bindings] Tint method received {tint}; bound field is already {_tint}.", this);
        }

        [TrackChange(nameof(_presentationConfig), "Scale")]
        private void OnScaleChanged(float scale)
        {
            Debug.Log($"[LiveConfig Samples/Bindings] Presentation scale = {scale}.", this);
        }
#endif
    }
}