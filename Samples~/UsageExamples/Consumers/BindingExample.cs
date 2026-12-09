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

        private AimSettings _aim;
        private float _scale;

        public int Damage => _damage;
        public float Spread => _spread;
        public Color Tint => _tint;
        public AimSettings Aim => _aim;
        public float Scale => _scale;

        private void OnEnable()
        {
            if (_weaponConfig == null || _presentationConfig == null)
            {
                Debug.LogError("[LiveConfig Samples/Bindings] Assign both configs before enabling this component.",
                    this);
                return;
            }

            // Game initialization remains valid when generated Editor hooks are absent in a Player.
            _damage = _weaponConfig.Damage;
            _spread = _weaponConfig.Aim.Spread;
            _tint = _presentationConfig.Tint;
            _burstDelays = _weaponConfig.BurstDelays;
            _aim = _weaponConfig.Aim;
            _scale = _presentationConfig.Scale;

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

        [TrackChange(nameof(_weaponConfig), "Aim.Spread")]
        private void OnSpreadChanged(float spread)
        {
            Debug.Log($"[LiveConfig Samples/Bindings] Spread method received {spread}; bound field is already {_spread}.", this);
        }

        [TrackChange(nameof(_weaponConfig), "Aim")]
        private void OnAimChanged(AimSettings aim)
        {
            _aim = aim;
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
            _scale = scale;
            Debug.Log($"[LiveConfig Samples/Bindings] Presentation scale = {_scale}.", this);
        }
#endif
    }
}