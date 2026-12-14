using Itch.Core;
using Xunit;

namespace Itch.Tests;

public sealed class ItchFrameReaderTests
{
    [Fact]
    public void ReadsSeveralMessagesInOrder()
    {
        var messages = new[] { Payload(3, 1), Payload(8, 2), Payload(44, 3) };
        var reader = new ItchFrameReader(new MemoryStream(Frame(messages)));

        foreach (var expected in messages)
        {
            Assert.True(reader.TryRead(out var actual));
            Assert.Equal(expected, actual.ToArray());
        }

        Assert.False(reader.TryRead(out _));
        Assert.Equal(3, reader.MessagesRead);
        Assert.Equal(3 * 2 + 3 + 8 + 44, reader.BytesRead);
    }

    [Fact]
    public void EmptyStreamReturnsFalse()
    {
        var reader = new ItchFrameReader(new MemoryStream());

        Assert.False(reader.TryRead(out _));
        Assert.Equal(0, reader.MessagesRead);
    }

    [Fact]
    public void ThrowsWhenStreamEndsInsideLength()
    {
        var reader = new ItchFrameReader(new MemoryStream([0x00]));

        Assert.Throws<EndOfStreamException>(() => reader.TryRead(out _));
    }

    [Fact]
    public void ThrowsWhenStreamEndsInsidePayload()
    {
        var reader = new ItchFrameReader(new MemoryStream([0x00, 0x05, 1, 2, 3]));

        Assert.Throws<EndOfStreamException>(() => reader.TryRead(out _));
    }

    [Fact]
    public void RejectsTooShortLength()
    {
        var reader = new ItchFrameReader(new MemoryStream([0x00, 0x02, 1, 2]));

        Assert.Throws<InvalidDataException>(() => reader.TryRead(out _));
    }

    [Fact]
    public void RejectsBufferSmallerThanLargestFrame()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new ItchFrameReader(new MemoryStream(), ItchFrameReader.MinimumBufferSize - 1));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(7)]
    public void ReassemblesMessagesSplitAcrossReads(int bytesPerRead)
    {
        var messages = Enumerable.Range(0, 50).Select(index => Payload(3 + index, (byte)index)).ToArray();
        var reader = new ItchFrameReader(new TrickleStream(Frame(messages), bytesPerRead));

        foreach (var expected in messages)
        {
            Assert.True(reader.TryRead(out var actual));
            Assert.Equal(expected, actual.ToArray());
        }

        Assert.False(reader.TryRead(out _));
    }

    [Fact]
    public void HandlesFramesThatCrossAndEndExactlyAtBufferEnd()
    {
        var messages = new[] { Payload(65_000, 1), Payload(533, 2), Payload(1_000, 3), Payload(ushort.MaxValue, 4) };
        var reader = new ItchFrameReader(new MemoryStream(Frame(messages)), ItchFrameReader.MinimumBufferSize);

        foreach (var expected in messages)
        {
            Assert.True(reader.TryRead(out var actual));
            Assert.Equal(expected, actual.ToArray());
        }

        Assert.False(reader.TryRead(out _));
    }

    [Fact]
    public void ReadsMaximumSizeMessageWithMinimumBuffer()
    {
        var message = Payload(ushort.MaxValue, 9);
        var reader = new ItchFrameReader(
            new TrickleStream(Frame([message]), 4096),
            ItchFrameReader.MinimumBufferSize);

        Assert.True(reader.TryRead(out var actual));
        Assert.Equal(message, actual.ToArray());
        Assert.False(reader.TryRead(out _));
    }

    private static byte[] Payload(int length, byte seed)
    {
        var payload = new byte[length];
        for (var index = 0; index < length; index++)
        {
            payload[index] = (byte)(seed + index);
        }

        return payload;
    }

    private static byte[] Frame(IEnumerable<byte[]> messages)
    {
        var output = new MemoryStream();
        foreach (var message in messages)
        {
            output.WriteByte((byte)(message.Length >> 8));
            output.WriteByte((byte)message.Length);
            output.Write(message);
        }

        return output.ToArray();
    }

    private sealed class TrickleStream(byte[] data, int maxBytesPerRead) : Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;

        public override long Position
        {
            get => _position;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var toCopy = Math.Min(Math.Min(count, maxBytesPerRead), data.Length - _position);
            Array.Copy(data, _position, buffer, offset, toCopy);
            _position += toCopy;
            return toCopy;
        }

        public override void Flush() => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
