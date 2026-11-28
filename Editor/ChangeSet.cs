using System;
using System.Runtime.CompilerServices;

namespace FatLarva.LiveConfig
{
    public readonly struct ChangeSet<TField> where TField : unmanaged, Enum
    {
        private readonly ChangeMask _mask;
        private readonly int _firstBit;
        private readonly int _fieldCount;

        static ChangeSet()
        {
            if (Enum.GetUnderlyingType(typeof(TField)) != typeof(int))
            {
                throw new InvalidOperationException("LiveConfig field IDs must use an int-backed enum.");
            }
        }

        public ChangeSet(ChangeMask mask, int firstBit, int fieldCount)
        {
            if (firstBit < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(firstBit));
            }

            if (fieldCount < 0 || firstBit > int.MaxValue - fieldCount)
            {
                throw new ArgumentOutOfRangeException(nameof(fieldCount));
            }

            _mask = mask;
            _firstBit = firstBit;
            _fieldCount = fieldCount;
        }

        public bool HasChanged(TField field)
        {
            int fieldIndex = Unsafe.As<TField, int>(ref field);
            return (uint)fieldIndex < (uint)_fieldCount && _mask.Contains(_firstBit + fieldIndex);
        }

        public ChangedFields GetChanges()
        {
            return new ChangedFields(_mask, _firstBit, _firstBit + _fieldCount);
        }

        public readonly struct ChangedFields
        {
            private readonly ChangeMask _mask;
            private readonly int _firstBit;
            private readonly int _endBit;

            internal ChangedFields(ChangeMask mask, int firstBit, int endBit)
            {
                _mask = mask;
                _firstBit = firstBit;
                _endBit = endBit;
            }

            public Enumerator GetEnumerator()
            {
                return new Enumerator(_mask, _firstBit, _endBit);
            }
        }

        public struct Enumerator
        {
            private readonly ChangeMask _mask;
            private readonly int _firstBit;
            private readonly int _endBit;
            private int _wordIndex;
            private ulong _remainingBits;

            public TField Current { get; private set; }

            internal Enumerator(ChangeMask mask, int firstBit, int endBit)
            {
                _mask = mask;
                _firstBit = firstBit;
                _endBit = endBit;
                _wordIndex = (firstBit >> 6) - 1;
                _remainingBits = 0;
                Current = default;
            }

            public bool MoveNext()
            {
                while (_remainingBits == 0)
                {
                    if (_endBit <= _firstBit || _wordIndex >= ((_endBit - 1) >> 6))
                    {
                        return false;
                    }

                    _wordIndex++;
                    int wordStart = _wordIndex << 6;
                    _remainingBits = _mask.GetWord(_wordIndex);
                    if (wordStart < _firstBit)
                    {
                        _remainingBits &= ulong.MaxValue << (_firstBit - wordStart);
                    }

                    int bitsBeforeEnd = _endBit - wordStart;
                    if (bitsBeforeEnd < 64)
                    {
                        _remainingBits &= (1UL << bitsBeforeEnd) - 1;
                    }
                }

                int changedField = (_wordIndex << 6) + TrailingZeroCount(_remainingBits) - _firstBit;
                _remainingBits &= _remainingBits - 1;
                Current = Unsafe.As<int, TField>(ref changedField);
                return true;
            }

            private static int TrailingZeroCount(ulong word)
            {
                int count = 0;
                if ((uint)word == 0)
                {
                    count += 32;
                    word >>= 32;
                }

                if ((ushort)word == 0)
                {
                    count += 16;
                    word >>= 16;
                }

                if ((byte)word == 0)
                {
                    count += 8;
                    word >>= 8;
                }

                if ((word & 15) == 0)
                {
                    count += 4;
                    word >>= 4;
                }

                if ((word & 3) == 0)
                {
                    count += 2;
                    word >>= 2;
                }

                return count + (int)((word & 1) ^ 1);
            }
        }
    }
}
