using System;

namespace FatLarva.LiveConfig
{
    public struct ChangeMaskBuilder
    {
        private readonly int _bitCount;
        private ulong _firstWord;
        private AdditionalWords _additionalWords;

        public ChangeMaskBuilder(int bitCount)
        {
            if (bitCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(bitCount));
            }

            _bitCount = bitCount;
            _firstWord = 0;
            _additionalWords = null;
        }

        public void Set(int bit)
        {
            if ((uint)bit >= (uint)_bitCount)
            {
                throw new ArgumentOutOfRangeException(nameof(bit));
            }

            ulong flag = 1UL << (bit & 63);
            if (bit < 64)
            {
                _firstWord |= flag;
                return;
            }

            _additionalWords ??= new AdditionalWords();
            _additionalWords.Words ??= new ulong[(_bitCount - 1) >> 6];
            _additionalWords.Words[(bit >> 6) - 1] |= flag;
        }

        public ChangeMask MoveToMask()
        {
            var mask = new ChangeMask(_firstWord, _additionalWords?.Words);
            _firstWord = 0;
            if (_additionalWords != null)
            {
                // A copied builder may share this holder. Detach its array before publishing it.
                _additionalWords.Words = null;
                _additionalWords = null;
            }

            return mask;
        }

        private sealed class AdditionalWords
        {
            public ulong[] Words;
        }
    }
}