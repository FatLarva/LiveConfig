using System.Collections.Generic;
using UnityEngine;

namespace FatLarva.LiveConfig.Samples
{
    [CreateAssetMenu(menuName = "LiveConfig Samples/Managed Reference Config")]
    [LiveConfig]
    public sealed partial class SampleManagedReferenceConfig : ScriptableObject
    {
        [SerializeReference]
        [Tooltip("The complete effect is one tracked field, including edits to its serialized members.")]
        private SampleEffect _effect = new BurstEffect();

        [SerializeReference]
        [Tooltip("The list is one tracked field. Child edits, size changes, and reordering all affect Sequence.")]
        private List<SampleEffect> _sequence = new List<SampleEffect> { new BurstEffect(), new PulseEffect() };

        [SerializeReference] [Tooltip("The array is also tracked as one field.")]
        private SampleEffect[] _alternatives = { new PulseEffect(), new BurstEffect() };

        public SampleEffect Effect => _effect;
        public IReadOnlyList<SampleEffect> Sequence => _sequence;
        public IReadOnlyList<SampleEffect> Alternatives => _alternatives;
    }
}