using System.Buffers.Binary;
using System.Text;

namespace Itch.Core;

public static class ItchParser
{
    public static ItchMessage Parse(ReadOnlySpan<byte> message)
    {
        if (message.IsEmpty)
        {
            throw new InvalidDataException("ITCH message cannot be empty.");
        }

        var type = message[0];
        if (message.Length < 11)
        {
            throw new InvalidDataException($"ITCH message type {(char)type} is shorter than its common header.");
        }

        var locate = BinaryPrimitives.ReadUInt16BigEndian(message.Slice(1, 2));
        var timestamp = ReadUInt48(message.Slice(5, 6));

        return type switch
        {
            (byte)'S' or (byte)'W' => ParseHeaderOnly(message, type, locate, timestamp, 12),
            (byte)'B' => ParseHeaderOnly(message, type, locate, timestamp, 19),
            (byte)'U' => ParseReplace(message, type, locate, timestamp),
            (byte)'A' => ParseAdd(message, type, locate, timestamp, hasAttribution: false),
            (byte)'F' => ParseAdd(message, type, locate, timestamp, hasAttribution: true),
            (byte)'P' => ParseTrade(message, type, locate, timestamp),
            (byte)'Q' => ParseCrossTrade(message, type, locate, timestamp),
            (byte)'E' => ParseExecution(message, type, locate, timestamp),
            (byte)'C' => ParseExecutionWithPrice(message, type, locate, timestamp),
            (byte)'X' => ParseCancel(message, type, locate, timestamp),
            (byte)'D' => ParseDelete(message, type, locate, timestamp),
            (byte)'R' => ParseStockDirectory(message, type, locate, timestamp),
            _ => new ItchMessage(type, locate, timestamp)
        };
    }

    private static ItchMessage ParseHeaderOnly(
        ReadOnlySpan<byte> message,
        byte type,
        ushort locate,
        ulong timestamp,
        int expectedLength)
    {
        RequireLength(message, expectedLength);
        return new ItchMessage(type, locate, timestamp);
    }

    private static ItchMessage ParseReplace(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 35);
        return new ItchMessage(
            type,
            locate,
            timestamp,
            BinaryPrimitives.ReadUInt64BigEndian(message.Slice(11, 8)),
            Shares: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(27, 4)),
            Price: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(31, 4)),
            NewOrderReference: BinaryPrimitives.ReadUInt64BigEndian(message.Slice(19, 8)));
    }

    private static ItchMessage ParseAdd(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp, bool hasAttribution)
    {
        RequireLength(message, hasAttribution ? 40 : 36);
        return new ItchMessage(
            type,
            locate,
            timestamp,
            BinaryPrimitives.ReadUInt64BigEndian(message.Slice(11, 8)),
            message[19],
            BinaryPrimitives.ReadUInt32BigEndian(message.Slice(20, 4)),
            BinaryPrimitives.ReadUInt32BigEndian(message.Slice(32, 4)));
    }

    private static ItchMessage ParseTrade(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 44);
        return new ItchMessage(
            type,
            locate,
            timestamp,
            Shares: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(20, 4)),
            Price: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(32, 4)));
    }

    private static ItchMessage ParseCrossTrade(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 40);
        var shares = BinaryPrimitives.ReadUInt64BigEndian(message.Slice(11, 8));
        if (shares > uint.MaxValue)
        {
            throw new InvalidDataException($"Cross trade shares {shares} exceed the supported range.");
        }

        return new ItchMessage(
            type,
            locate,
            timestamp,
            Shares: (uint)shares,
            Price: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(27, 4)));
    }

    private static ItchMessage ParseExecution(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 31);
        return new ItchMessage(
            type,
            locate,
            timestamp,
            BinaryPrimitives.ReadUInt64BigEndian(message.Slice(11, 8)),
            Shares: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(19, 4)));
    }

    private static ItchMessage ParseExecutionWithPrice(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 36);
        return new ItchMessage(
            type,
            locate,
            timestamp,
            BinaryPrimitives.ReadUInt64BigEndian(message.Slice(11, 8)),
            Shares: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(19, 4)),
            Price: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(32, 4)),
            Printable: message[31] == (byte)'Y');
    }

    private static ItchMessage ParseCancel(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 23);
        return new ItchMessage(
            type,
            locate,
            timestamp,
            BinaryPrimitives.ReadUInt64BigEndian(message.Slice(11, 8)),
            Shares: BinaryPrimitives.ReadUInt32BigEndian(message.Slice(19, 4)));
    }

    private static ItchMessage ParseDelete(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 19);
        return new ItchMessage(
            type,
            locate,
            timestamp,
            BinaryPrimitives.ReadUInt64BigEndian(message.Slice(11, 8)));
    }

    private static ItchMessage ParseStockDirectory(ReadOnlySpan<byte> message, byte type, ushort locate, ulong timestamp)
    {
        RequireLength(message, 39);
        var symbol = Encoding.ASCII.GetString(message.Slice(11, 8)).TrimEnd();
        return new ItchMessage(type, locate, timestamp, StockSymbol: symbol);
    }

    private static ulong ReadUInt48(ReadOnlySpan<byte> bytes)
    {
        ulong value = 0;
        foreach (var part in bytes)
        {
            value = (value << 8) | part;
        }

        return value;
    }

    private static void RequireLength(ReadOnlySpan<byte> message, int expected)
    {
        if (message.Length != expected)
        {
            throw new InvalidDataException(
                $"ITCH message type {(char)message[0]} has length {message.Length}; expected {expected}.");
        }
    }
}
