using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    public abstract class SampleConfigBase : ScriptableObject
    {
        [SerializeField] private string _label = "Runner";
        private string _displayLabel;

        public string Label => _label;
        public string DisplayLabel => _displayLabel;

        protected virtual void OnEnable()
        {
            _displayLabel = _label?.Trim() ?? string.Empty;
        }

        protected virtual void OnValidate()
        {
            _label = _label?.Trim() ?? string.Empty;
            _displayLabel = _label;
        }
    }
}