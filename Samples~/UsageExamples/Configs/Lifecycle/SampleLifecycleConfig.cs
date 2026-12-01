using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [CreateAssetMenu(menuName = "LiveConfig Samples/Lifecycle Config")]
    [LiveConfig]
    public sealed partial class SampleLifecycleConfig : SampleConfigBase
    {
        [SerializeField, Min(0)] [Tooltip("Movement speed in metres per second.")]
        private float _movementSpeed = 5;

        public float MovementSpeed => _movementSpeed;

        protected override void OnEnable()
        {
            // Preserve the base initialization before capturing the loaded values.
            base.OnEnable();
#if UNITY_EDITOR
            InitializeLiveConfig();
#endif
        }

        protected override void OnValidate()
        {
            base.OnValidate();
            _movementSpeed = Mathf.Max(0, _movementSpeed);
#if UNITY_EDITOR
            // Compare the final validated values. Do not reset the baseline here.
            MarkLiveConfigDirty();
#endif
        }
    }
}