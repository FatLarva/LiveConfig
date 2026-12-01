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
}