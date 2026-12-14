using Itch.Core;

namespace Itch.Flow;

public sealed record FlowOptions(int Lanes = 4, int QueueCapacity = 64, int BatchSize = 1024)
{
    public const int MaximumBatchSize = 1 << 20;

    private const int BytesPerMessage = 64;

    public int RawBatchBytes => Math.Max(BatchSize * BytesPerMessage, ItchFrameReader.MinimumBufferSize);

    public void Validate()
    {
        if (Lanes < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(Lanes), "At least one lane is required.");
        }

        if (QueueCapacity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(QueueCapacity), "Queue capacity must be positive.");
        }

        if (BatchSize is < 1 or > MaximumBatchSize)
        {
            throw new ArgumentOutOfRangeException(nameof(BatchSize), $"Batch size must be between 1 and {MaximumBatchSize}.");
        }
    }
}
