using System.Buffers.Binary;

namespace Itch.Core;

public sealed class ItchFrameReader
{
    private const int LengthPrefixSize = 2;
    private const int MinimumMessageLength = 3;

    public const int MinimumBufferSize = LengthPrefixSize + ushort.MaxValue;

    public const int DefaultBufferSize = 1 << 20;

    private readonly Stream _stream;
    private readonly byte[] _buffer;
    private int _start;
    private int _end;
    private bool _endOfStream;

    public ItchFrameReader(Stream stream, int bufferSize = DefaultBufferSize)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (bufferSize < MinimumBufferSize)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bufferSize),
                $"Buffer must hold the largest possible frame ({MinimumBufferSize} bytes).");
        }

        _stream = stream;
        _buffer = new byte[bufferSize];
    }

    public long MessagesRead { get; private set; }

    public long BytesRead { get; private set; }

    public bool TryRead(out ReadOnlySpan<byte> message)
    {
        if (!EnsureAvailable(LengthPrefixSize))
        {
            if (Available == 0)
            {
                message = default;
                return false;
            }

            throw new EndOfStreamException("ITCH stream ends inside a two-byte message length.");
        }

        int length = BinaryPrimitives.ReadUInt16BigEndian(_buffer.AsSpan(_start, LengthPrefixSize));
        if (length < MinimumMessageLength)
        {
            throw new InvalidDataException($"Invalid ITCH message length: {length}.");
        }

        var frameLength = LengthPrefixSize + length;
        if (!EnsureAvailable(frameLength))
        {
            throw new EndOfStreamException(
                $"ITCH stream ends inside a message: expected {length} bytes, found {Available - LengthPrefixSize}.");
        }

        message = _buffer.AsSpan(_start + LengthPrefixSize, length);
        _start += frameLength;
        MessagesRead++;
        BytesRead += frameLength;
        return true;
    }

    private int Available => _end - _start;

    private bool EnsureAvailable(int count)
    {
        if (Available >= count)
        {
            return true;
        }

        if (_start > 0)
        {
            _buffer.AsSpan(_start, Available).CopyTo(_buffer);
            _end = Available;
            _start = 0;
        }

        while (Available < count && !_endOfStream)
        {
            var read = _stream.Read(_buffer, _end, _buffer.Length - _end);
            if (read == 0)
            {
                _endOfStream = true;
            }

            _end += read;
        }

        return Available >= count;
    }
}
