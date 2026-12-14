using System.Buffers.Binary;

namespace Itch.Flow;

internal sealed class RawBatch(int capacityBytes)
{
    private const int LengthPrefixSize = 2;

    public byte[] Buffer { get; } = new byte[capacityBytes];

    public int Length { get; private set; }

    public int Count { get; private set; }

    public bool TryAppend(ReadOnlySpan<byte> message)
    {
        var frameLength = LengthPrefixSize + message.Length;
        if (Length + frameLength > Buffer.Length)
        {
            return false;
        }

        BinaryPrimitives.WriteUInt16BigEndian(Buffer.AsSpan(Length, LengthPrefixSize), (ushort)message.Length);
        message.CopyTo(Buffer.AsSpan(Length + LengthPrefixSize));
        Length += frameLength;
        Count++;
        return true;
    }

    public void Reset()
    {
        Length = 0;
        Count = 0;
    }
}
