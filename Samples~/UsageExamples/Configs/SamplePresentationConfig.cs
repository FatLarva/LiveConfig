using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [CreateAssetMenu(menuName = "LiveConfig Samples/Presentation Config")]
    [LiveConfigAttribute]
    public sealed partial class SamplePresentationConfig : ScriptableObject
    {
        [SerializeField, Tooltip("Tint shared by consumers of this presentation config.")]
        private Color _tint = new Color(1, 0.55f, 0.15f, 1);

        [SerializeField, Min(0.01f), Tooltip("Uniform presentation scale multiplier.")]
        private float _scale = 1;

        public Color Tint => _tint;
        public float Scale => _scale;

#if UNITY_EDITOR
        public void SetAuthoringValues(Color tint, float scale)
        {
            _tint = tint;
            _scale = Mathf.Max(0.01f, scale);
        }
#endif
    }
}