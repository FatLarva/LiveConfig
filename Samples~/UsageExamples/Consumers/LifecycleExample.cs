using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [ExecuteAlways]
    public sealed partial class LifecycleExample : MonoBehaviour
    {
        [SerializeField] private SampleLifecycleConfig _config;

        [TrackChange(nameof(_config), "MovementSpeed")]
        private float _movementSpeed;

        [TrackChange(nameof(_config), "Label")]
        private string _label;

        public float MovementSpeed => _movementSpeed;
        public string Label => _label;

        private void OnEnable()
        {
            if (_config == null)
            {
                Debug.LogWarning("[LiveConfig Samples/Lifecycle] Assign a Lifecycle Config before enabling.", this);
                return;
            }

            // Normal initialization also runs in a Player, where LiveConfig code is absent.
            _movementSpeed = _config.MovementSpeed;
            _label = _config.Label;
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

#if UNITY_EDITOR
        [TrackChange(nameof(_config), "MovementSpeed")]
        private void OnMovementSpeedChanged(float speed)
        {
            Debug.Log($"[LiveConfig Samples/Lifecycle] {_label}: speed = {speed} m/s; cached speed = {_movementSpeed}.",
                this);
        }

        [TrackChange(nameof(_config), "Label")]
        private void OnLabelChanged(string label)
        {
            Debug.Log($"[LiveConfig Samples/Lifecycle] Label = '{label}'; base display label = '{_config.DisplayLabel}'.",
                this);
        }
#endif
    }
}