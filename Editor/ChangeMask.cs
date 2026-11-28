using System;

namespace FatLarva.LiveConfig
{
    public readonly struct ChangeMask
    {
        private readonly ulong _firstWord;
        private readonly ulong[] _additionalWords;

        public bool IsEmpty => _firstWord == 0 && _additionalWords == null;

        internal ChangeMask(ulong firstWord, ulong[] additionalWords)
        {
            _firstWord = firstWord;
            _additionalWords = additionalWords;
        }

        public bool Contains(int bit)
        {
            return bit >= 0 && (GetWord(bit >> 6) & (1UL << (bit & 63))) != 0;
        }

        public bool Intersects(ChangeMask other)
        {
            if ((_firstWord & other._firstWord) != 0)
            {
                return true;
            }

            int sharedWords = Math.Min(_additionalWords?.Length ?? 0, other._additionalWords?.Length ?? 0);
            for (int index = 0; index < sharedWords; index++)
            {
                if ((_additionalWords[index] & other._additionalWords[index]) != 0)
                {
                    return true;
                }
            }

            return false;
        }

        internal ulong GetWord(int wordIndex)
        {
            if (wordIndex == 0)
            {
                return _firstWord;
            }

            return _additionalWords != null && wordIndex <= _additionalWords.Length
                ? _additionalWords[wordIndex - 1]
                : 0;
        }
    }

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
