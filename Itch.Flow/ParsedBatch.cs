using Itch.Core;

namespace Itch.Flow;

internal sealed class ParsedBatch(int capacity)
{
    private readonly ItchMessage[] _messages = new ItchMessage[capacity];

    public int Count { get; private set; }

    public void Add(in ItchMessage message) => _messages[Count++] = message;

    public ReadOnlySpan<ItchMessage> AsSpan() => _messages.AsSpan(0, Count);

    public void Reset()
    {
        Array.Clear(_messages, 0, Count);
        Count = 0;
    }
}
