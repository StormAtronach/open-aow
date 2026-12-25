using System.Buffers.Binary;

namespace Aow.Platform.Import;

/// <summary>
/// Decodes a raw LZMA1 stream: five bytes of properties, then the range-coded data. The stream does
/// not say how long its output is, so the caller asks for as much as it needs.
/// </summary>
internal sealed class LzmaDecoder
{
    private const int PropertiesLength = 5;
    private const int StateCount = 12;
    private const int PositionStatesMaximum = 16;
    private const int LengthStateCount = 4;
    private const int MinimumMatchLength = 2;
    private const int FirstModelDistanceSlot = 4;
    private const int EndModelDistanceSlot = 14;
    private const int FullDistanceCount = 1 << (EndModelDistanceSlot >> 1);
    private const int AlignmentBits = 4;
    private const int ProbabilityBits = 11;
    private const int MoveBits = 5;
    private const ushort InitialProbability = 1 << (ProbabilityBits - 1);
    private const uint NormalizationLimit = 1u << 24;

    private readonly byte[] _input;
    private readonly int _maximumLength;
    private readonly int _literalContextBits;
    private readonly int _literalPositionMask;
    private readonly int _positionMask;
    private readonly ushort[] _literals;
    private readonly ushort[] _isMatch = Probabilities(StateCount * PositionStatesMaximum);
    private readonly ushort[] _isRepeat = Probabilities(StateCount);
    private readonly ushort[] _isRepeat0 = Probabilities(StateCount);
    private readonly ushort[] _isRepeat0Long = Probabilities(StateCount * PositionStatesMaximum);
    private readonly ushort[] _isRepeat1 = Probabilities(StateCount);
    private readonly ushort[] _isRepeat2 = Probabilities(StateCount);
    private readonly ushort[][] _distanceSlots = [.. Enumerable.Range(0, count: LengthStateCount).Select(_ => Probabilities(1 << 6))];
    private readonly ushort[] _distances = Probabilities(1 + FullDistanceCount - EndModelDistanceSlot);
    private readonly ushort[] _alignment = Probabilities(1 << AlignmentBits);
    private readonly LengthDecoder _matchLengths = new();
    private readonly LengthDecoder _repeatLengths = new();
    private byte[] _output = new byte[1 << 16];
    private int _length;
    private int _inputPosition;
    private uint _range = 0xFFFF_FFFF;
    private uint _code;
    private int _state;
    private uint _repeat0, _repeat1, _repeat2, _repeat3;

    public LzmaDecoder(byte[] input, int maximumLength)
    {
        // The first byte of the range coder is always zero.
        if (input.Length < PropertiesLength + 5 || input[0] >= 9 * 5 * 5 || input[PropertiesLength] != 0)
        {
            throw new InvalidDataException("The LZMA stream has no valid start.");
        }

        _input = input;
        _maximumLength = maximumLength;
        (int remainder, _literalContextBits) = Math.DivRem((int)input[0], 9);
        (int positionBits, int literalPositionBits) = Math.DivRem(remainder, 5);
        _literalPositionMask = (1 << literalPositionBits) - 1;
        _positionMask = (1 << positionBits) - 1;
        _literals = Probabilities(0x300 << (_literalContextBits + literalPositionBits));
        _code = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(PropertiesLength + 1));
        _inputPosition = PropertiesLength + 5;
    }

    /// <summary>The first bytes of the output, at least <paramref name="count"/> of them.</summary>
    public ReadOnlySpan<byte> Decode(int count)
    {
        if (count > _maximumLength)
        {
            throw new InvalidDataException("The LZMA stream is longer than its reader allows.");
        }

        while (_length < count)
        {
            DecodeSymbol();
        }

        return _output.AsSpan(0, length: _length);
    }

    private static ushort[] Probabilities(int count)
    {
        ushort[] probabilities = new ushort[count];
        Array.Fill(probabilities, value: InitialProbability);
        return probabilities;
    }

    private void DecodeSymbol()
    {
        int positionState = _length & _positionMask;
        if (DecodeBit(ref _isMatch[(_state * PositionStatesMaximum) + positionState]) == 0)
        {
            DecodeLiteral();
            return;
        }

        int length;
        if (DecodeBit(ref _isRepeat[_state]) == 0)
        {
            (_repeat3, _repeat2, _repeat1) = (_repeat2, _repeat1, _repeat0);
            length = _matchLengths.Decode(this, positionState);
            _state = _state < 7 ? 7 : 10;
            _repeat0 = DecodeDistance(length);
            if (_repeat0 == 0xFFFF_FFFF)
            {
                throw new InvalidDataException("The LZMA stream ends before the data that its reader needs.");
            }
        }
        else
        {
            if (DecodeBit(ref _isRepeat0[_state]) == 0)
            {
                if (DecodeBit(ref _isRepeat0Long[(_state * PositionStatesMaximum) + positionState]) == 0)
                {
                    _state = _state < 7 ? 9 : 11;
                    Copy(_repeat0, count: 1);
                    return;
                }
            }
            else
            {
                uint distance;
                if (DecodeBit(ref _isRepeat1[_state]) == 0)
                {
                    distance = _repeat1;
                }
                else
                {
                    if (DecodeBit(ref _isRepeat2[_state]) == 0)
                    {
                        distance = _repeat2;
                    }
                    else
                    {
                        distance = _repeat3;
                        _repeat3 = _repeat2;
                    }

                    _repeat2 = _repeat1;
                }

                _repeat1 = _repeat0;
                _repeat0 = distance;
            }

            length = _repeatLengths.Decode(this, positionState);
            _state = _state < 7 ? 8 : 11;
        }

        Copy(_repeat0, count: length + MinimumMatchLength);
    }

    private void DecodeLiteral()
    {
        int previous = _length > 0 ? _output[_length - 1] : 0;
        int context = ((_length & _literalPositionMask) << _literalContextBits) + (previous >> (8 - _literalContextBits));
        Span<ushort> probabilities = _literals.AsSpan(0x300 * context, length: 0x300);
        int symbol = 1;
        if (_state >= 7)
        {
            int match = _output[Source(_repeat0)];
            do
            {
                int matchBit = (match >> 7) & 1;
                match <<= 1;
                int bit = DecodeBit(ref probabilities[((1 + matchBit) << 8) + symbol]);
                symbol = (symbol << 1) | bit;
                if (matchBit != bit)
                {
                    break;
                }
            }
            while (symbol < 0x100);
        }

        while (symbol < 0x100)
        {
            symbol = (symbol << 1) | DecodeBit(ref probabilities[symbol]);
        }

        Append((byte)symbol);
        _state = _state < 4 ? 0 : _state < 10 ? _state - 3 : _state - 6;
    }

    private uint DecodeDistance(int length)
    {
        int slot = DecodeTree(_distanceSlots[Math.Min(length, LengthStateCount - 1)], bits: 6);
        if (slot < FirstModelDistanceSlot)
        {
            return (uint)slot;
        }

        int directBits = (slot >> 1) - 1;
        uint distance = (2u | ((uint)slot & 1)) << directBits;
        return slot < EndModelDistanceSlot
            ? distance + DecodeReverseTree(_distances.AsSpan((int)distance - slot), bits: directBits)
            : distance + (DecodeDirectBits(directBits - AlignmentBits) << AlignmentBits) + DecodeReverseTree(_alignment, bits: AlignmentBits);
    }

    private void Copy(uint distance, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Append(_output[Source(distance)]);
        }
    }

    // The whole output stays in memory, so it is the dictionary too.
    private int Source(uint distance)
        => distance < (uint)_length ? _length - 1 - (int)distance : throw new InvalidDataException("The LZMA stream refers to data before its start.");

    private void Append(byte value)
    {
        if (_length == _output.Length)
        {
            Array.Resize(ref _output, newSize: checked(_output.Length * 2));
        }

        _output[_length++] = value;
    }

    private void Normalize()
    {
        if (_range < NormalizationLimit)
        {
            if (_inputPosition == _input.Length)
            {
                throw new InvalidDataException("The LZMA stream ends before the data that its reader needs.");
            }

            _range <<= 8;
            _code = (_code << 8) | _input[_inputPosition++];
        }
    }

    private int DecodeBit(ref ushort probability)
    {
        Normalize();
        uint bound = (_range >> ProbabilityBits) * probability;
        if (_code < bound)
        {
            probability += (ushort)(((1 << ProbabilityBits) - probability) >> MoveBits);
            _range = bound;
            return 0;
        }

        probability -= (ushort)(probability >> MoveBits);
        _code -= bound;
        _range -= bound;
        return 1;
    }

    private uint DecodeDirectBits(int count)
    {
        uint value = 0;
        for (int i = 0; i < count; i++)
        {
            Normalize();
            _range >>= 1;
            uint bit = _code >= _range ? 1u : 0;
            _code -= bit * _range;
            value = (value << 1) | bit;
        }

        return value;
    }

    private int DecodeTree(Span<ushort> probabilities, int bits)
    {
        int symbol = 1;
        for (int i = 0; i < bits; i++)
        {
            symbol = (symbol << 1) | DecodeBit(ref probabilities[symbol]);
        }

        return symbol - (1 << bits);
    }

    private uint DecodeReverseTree(Span<ushort> probabilities, int bits)
    {
        int symbol = 1;
        uint value = 0;
        for (int i = 0; i < bits; i++)
        {
            int bit = DecodeBit(ref probabilities[symbol]);
            symbol = (symbol << 1) | bit;
            value |= (uint)bit << i;
        }

        return value;
    }

    private sealed class LengthDecoder
    {
        private readonly ushort[] _choices = Probabilities(2);
        private readonly ushort[][] _low = [.. Enumerable.Range(0, count: PositionStatesMaximum).Select(_ => Probabilities(1 << 3))];
        private readonly ushort[][] _middle = [.. Enumerable.Range(0, count: PositionStatesMaximum).Select(_ => Probabilities(1 << 3))];
        private readonly ushort[] _high = Probabilities(1 << 8);

        public int Decode(LzmaDecoder decoder, int positionState)
            => decoder.DecodeBit(ref _choices[0]) == 0 ? decoder.DecodeTree(_low[positionState], bits: 3)
                : decoder.DecodeBit(ref _choices[1]) == 0 ? 8 + decoder.DecodeTree(_middle[positionState], bits: 3)
                : 16 + decoder.DecodeTree(_high, bits: 8);
    }
}
