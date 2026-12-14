using System.Buffers.Binary;
using Itch.Core;
using Xunit;

namespace Itch.Tests;

public sealed class ItchParserTests
{
    [Fact]
    public void ParsesTradeMessageBigEndianFields()
    {
        var payload = new byte[44];
        payload[0] = (byte)'P';
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(1), 0x1234);
        WriteUInt48(payload.AsSpan(5, 6), 123_456_789);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(20, 4), 250);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(32, 4), 1_234_500);

        var message = ItchParser.Parse(payload);

        Assert.Equal((byte)'P', message.Type);
        Assert.Equal((ushort)0x1234, message.StockLocate);
        Assert.Equal(123_456_789UL, message.TimestampNanoseconds);
        Assert.Equal(250U, message.Shares);
        Assert.Equal(1_234_500U, message.Price);
    }

    [Fact]
    public void RejectsWrongKnownMessageLength()
    {
        var payload = new byte[43];
        payload[0] = (byte)'P';

        var exception = Assert.Throws<InvalidDataException>(() => ItchParser.Parse(payload));

        Assert.Contains("expected 44", exception.Message);
    }

    [Fact]
    public void ParsesStockDirectorySymbol()
    {
        var payload = new byte[39];
        payload[0] = (byte)'R';
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(1), 7);
        "MSFT    "u8.CopyTo(payload.AsSpan(11, 8));

        var message = ItchParser.Parse(payload);

        Assert.Equal("MSFT", message.StockSymbol);
    }

    [Theory]
    [InlineData('S', 12)]
    [InlineData('W', 12)]
    [InlineData('B', 19)]
    public void ParsesHeaderOnlyMessagesWithSpecLengths(char type, int length)
    {
        var payload = Message(type, length, locate: 0, timestamp: 123);

        var message = ItchParser.Parse(payload);

        Assert.Equal((byte)type, message.Type);
        Assert.Equal((ushort)0, message.StockLocate);
        Assert.Equal(123UL, message.TimestampNanoseconds);
    }

    [Fact]
    public void ParsesBrokenTradeStockLocate()
    {
        var message = ItchParser.Parse(Message('B', 19, locate: 42, timestamp: 5));

        Assert.Equal((ushort)42, message.StockLocate);
    }

    [Theory]
    [InlineData('Y', true)]
    [InlineData('N', false)]
    public void ParsesExecutedWithPriceAtSpecOffsets(char printable, bool expected)
    {
        var payload = Message('C', 36, locate: 3, timestamp: 77);
        BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(11, 8), 9001);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(19, 4), 150);
        BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(23, 8), 0xFFFF_FFFF_FFFF_FFFF);
        payload[31] = (byte)printable;
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(32, 4), 1_010_000);

        var message = ItchParser.Parse(payload);

        Assert.Equal(9001UL, message.OrderReference);
        Assert.Equal(150U, message.Shares);
        Assert.Equal(expected, message.Printable);
        Assert.Equal(1_010_000U, message.Price);
    }

    [Fact]
    public void ParsesCrossTradeAtSpecOffsets()
    {
        var payload = Message('Q', 40, locate: 8, timestamp: 34_200_000_000_000);
        BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(11, 8), 1_000_000);
        "AAPL    "u8.CopyTo(payload.AsSpan(19, 8));
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(27, 4), 1_905_000);
        BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(31, 8), 12345);
        payload[39] = (byte)'O';

        var message = ItchParser.Parse(payload);

        Assert.Equal((ushort)8, message.StockLocate);
        Assert.Equal(1_000_000U, message.Shares);
        Assert.Equal(1_905_000U, message.Price);
    }

    [Fact]
    public void RejectsCrossTradeSharesAboveUInt32()
    {
        var payload = Message('Q', 40, locate: 8, timestamp: 1);
        BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(11, 8), (ulong)uint.MaxValue + 1);

        Assert.Throws<InvalidDataException>(() => ItchParser.Parse(payload));
    }

    [Fact]
    public void ParsesOrderReplaceAtSpecOffsets()
    {
        var payload = Message('U', 35, locate: 5, timestamp: 9);
        BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(11, 8), 100);
        BinaryPrimitives.WriteUInt64BigEndian(payload.AsSpan(19, 8), 200);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(27, 4), 300);
        BinaryPrimitives.WriteUInt32BigEndian(payload.AsSpan(31, 4), 400_000);

        var message = ItchParser.Parse(payload);

        Assert.Equal(100UL, message.OrderReference);
        Assert.Equal(200UL, message.NewOrderReference);
        Assert.Equal(300U, message.Shares);
        Assert.Equal(400_000U, message.Price);
    }

    private static byte[] Message(char type, int length, ushort locate, ulong timestamp)
    {
        var payload = new byte[length];
        payload[0] = (byte)type;
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(1, 2), locate);
        WriteUInt48(payload.AsSpan(5, 6), timestamp);
        return payload;
    }

    private static void WriteUInt48(Span<byte> destination, ulong value)
    {
        for (var index = destination.Length - 1; index >= 0; index--)
        {
            destination[index] = (byte)value;
            value >>= 8;
        }
    }
}
