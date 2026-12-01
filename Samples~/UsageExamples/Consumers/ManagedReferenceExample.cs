using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [ExecuteAlways]
    public sealed partial class ManagedReferenceExample : MonoBehaviour
    {
        [SerializeField] private SampleManagedReferenceConfig _config;

        private SampleEffect _activeEffect;
        private float _cachedStrength;

        public SampleEffect ActiveEffect => _activeEffect;
        public float CachedStrength => _cachedStrength;

        private void OnEnable()
        {
            if (_config == null)
            {
                Debug.LogError("[LiveConfig Samples/Managed References] Assign a managed-reference config.", this);
                return;
            }

            // Ordinary initialization also runs in a Player, where LiveConfig's generated API is absent.
            ApplyEffect(_config.Effect);
#if UNITY_EDITOR
            SetupLiveConfig();
#endif
        }

        private void OnDisable()
        {
#if UNITY_EDITOR
            DisposeLiveConfig();
#endif
        }

        [TrackChange(nameof(_config), "Effect")]
        private void ApplyEffect(SampleEffect effect)
        {
            _activeEffect = effect;
            _cachedStrength = effect?.Strength ?? 0;
#if UNITY_EDITOR
            Debug.Log($"[LiveConfig Samples/Managed References] Applied {effect?.Description ?? "no effect"}; " +
                      $"strength = {_cachedStrength:0.##}.", this);
#endif
        }

#if UNITY_EDITOR
        private void Update()
        {
            if (!Application.isPlaying || _config == null)
            {
                return;
            }

            var live = _config.Live;
            if (live.HasChanged(SampleManagedReferenceConfig.Field.Effect))
            {
                Debug.Log("[LiveConfig Samples/Managed References] Polled Effect in the same frame as its binding.", this);
            }

            if (live.HasChanged(SampleManagedReferenceConfig.Field.Sequence))
            {
                Debug.Log($"[LiveConfig Samples/Managed References] Sequence changed; {_config.Sequence.Count} entries.",
                    this);
            }

            if (live.HasChanged(SampleManagedReferenceConfig.Field.Alternatives))
            {
                Debug.Log($"[LiveConfig Samples/Managed References] Alternatives changed; " +
                          $"{_config.Alternatives.Count} entries.", this);
            }
        }
#endif
    }
}