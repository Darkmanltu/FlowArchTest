using System.Buffers.Binary;
using System.Text;

namespace Itch.DataGen;

public sealed class ItchFrameWriter
{
    private readonly Stream _stream;

    public ItchFrameWriter(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        _stream = stream;
    }

    public long MessagesWritten { get; private set; }

    public void SystemEvent(ulong timestamp, char eventCode)
    {
        Span<byte> message = stackalloc byte[12];
        Header(message, 'S', 0, timestamp);
        message[11] = (byte)eventCode;
        Write(message);
    }

    public void StockDirectory(ushort locate, ulong timestamp, string symbol)
    {
        Span<byte> message = stackalloc byte[39];
        Header(message, 'R', locate, timestamp);
        Alpha(message.Slice(11, 8), symbol);
        message[19] = (byte)'Q';
        message[20] = (byte)'N';
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(21, 4), 100);
        message[25] = (byte)'N';
        message[26] = (byte)'C';
        Alpha(message.Slice(27, 2), "  ");
        message[29] = (byte)'P';
        message[30] = (byte)'N';
        message[31] = (byte)' ';
        message[32] = (byte)'1';
        message[33] = (byte)'N';
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(34, 4), 0);
        message[38] = (byte)'N';
        Write(message);
    }

    public void AddOrder(
        ushort locate,
        ulong timestamp,
        ulong orderReference,
        char side,
        uint shares,
        string symbol,
        uint price,
        string? attribution)
    {
        Span<byte> message = stackalloc byte[attribution is null ? 36 : 40];
        Header(message, attribution is null ? 'A' : 'F', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), orderReference);
        message[19] = (byte)side;
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(20, 4), shares);
        Alpha(message.Slice(24, 8), symbol);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(32, 4), price);
        if (attribution is not null)
        {
            Alpha(message.Slice(36, 4), attribution);
        }

        Write(message);
    }

    public void OrderExecuted(ushort locate, ulong timestamp, ulong orderReference, uint shares, ulong matchNumber)
    {
        Span<byte> message = stackalloc byte[31];
        Header(message, 'E', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), orderReference);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(19, 4), shares);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(23, 8), matchNumber);
        Write(message);
    }

    public void OrderExecutedWithPrice(
        ushort locate,
        ulong timestamp,
        ulong orderReference,
        uint shares,
        ulong matchNumber,
        bool printable,
        uint price)
    {
        Span<byte> message = stackalloc byte[36];
        Header(message, 'C', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), orderReference);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(19, 4), shares);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(23, 8), matchNumber);
        message[31] = printable ? (byte)'Y' : (byte)'N';
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(32, 4), price);
        Write(message);
    }

    public void OrderCancel(ushort locate, ulong timestamp, ulong orderReference, uint shares)
    {
        Span<byte> message = stackalloc byte[23];
        Header(message, 'X', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), orderReference);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(19, 4), shares);
        Write(message);
    }

    public void OrderDelete(ushort locate, ulong timestamp, ulong orderReference)
    {
        Span<byte> message = stackalloc byte[19];
        Header(message, 'D', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), orderReference);
        Write(message);
    }

    public void OrderReplace(
        ushort locate,
        ulong timestamp,
        ulong originalReference,
        ulong newReference,
        uint shares,
        uint price)
    {
        Span<byte> message = stackalloc byte[35];
        Header(message, 'U', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), originalReference);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(19, 8), newReference);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(27, 4), shares);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(31, 4), price);
        Write(message);
    }

    public void Trade(
        ushort locate,
        ulong timestamp,
        char side,
        uint shares,
        string symbol,
        uint price,
        ulong matchNumber)
    {
        Span<byte> message = stackalloc byte[44];
        Header(message, 'P', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), 0);
        message[19] = (byte)side;
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(20, 4), shares);
        Alpha(message.Slice(24, 8), symbol);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(32, 4), price);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(36, 8), matchNumber);
        Write(message);
    }

    public void CrossTrade(
        ushort locate,
        ulong timestamp,
        ulong shares,
        string symbol,
        uint price,
        ulong matchNumber,
        char crossType)
    {
        Span<byte> message = stackalloc byte[40];
        Header(message, 'Q', locate, timestamp);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(11, 8), shares);
        Alpha(message.Slice(19, 8), symbol);
        BinaryPrimitives.WriteUInt32BigEndian(message.Slice(27, 4), price);
        BinaryPrimitives.WriteUInt64BigEndian(message.Slice(31, 8), matchNumber);
        message[39] = (byte)crossType;
        Write(message);
    }

    private static void Header(Span<byte> message, char type, ushort locate, ulong timestamp)
    {
        message[0] = (byte)type;
        BinaryPrimitives.WriteUInt16BigEndian(message.Slice(1, 2), locate);
        BinaryPrimitives.WriteUInt16BigEndian(message.Slice(3, 2), 0);
        for (var index = 10; index >= 5; index--)
        {
            message[index] = (byte)timestamp;
            timestamp >>= 8;
        }
    }

    private static void Alpha(Span<byte> destination, string value)
    {
        destination.Fill((byte)' ');
        Encoding.ASCII.GetBytes(value.AsSpan(0, Math.Min(value.Length, destination.Length)), destination);
    }

    private void Write(ReadOnlySpan<byte> message)
    {
        Span<byte> length = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)message.Length);
        _stream.Write(length);
        _stream.Write(message);
        MessagesWritten++;
    }
}
