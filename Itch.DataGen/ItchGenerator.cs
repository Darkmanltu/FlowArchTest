namespace Itch.DataGen;

public sealed record GeneratorOptions(
    long MessageCount,
    int Stocks = 500,
    int Seed = 42,
    double Skew = 1.0,
    int LiveOrders = 200_000)
{
    public long FixedMessageCount => 4 + 3L * Stocks;
}

public sealed record GeneratorStats(
    long Messages,
    long Trades,
    ulong Volume,
    long PeakLiveOrders,
    long FinalLiveOrders);

public sealed class ItchGenerator
{
    public const ulong PreOpenNanoseconds = 10_800_000_000_000;
    public const ulong MarketOpenNanoseconds = 34_200_000_000_000;
    public const ulong MarketCloseNanoseconds = 57_600_000_000_000;

    private const double DeleteWeight = 35;
    private const double ReplaceWeight = 8;
    private const double ExecuteWeight = 4;
    private const double CancelWeight = 3;
    private const double TradeWeight = 3;
    private const double ExecuteWithPriceWeight = 0.5;
    private const double BaseAddWeight = 40;
    private const uint Tick = 100;
    private const uint MinimumPrice = 10_000;

    private readonly GeneratorOptions _options;
    private readonly Random _random;
    private readonly ItchFrameWriter _writer;
    private readonly StockState[] _stocks;
    private readonly int[] _rankToStock;
    private readonly ZipfSampler _zipf;
    private ulong _nextOrderReference = 1;
    private ulong _nextMatchNumber = 1;
    private long _liveOrders;
    private long _peakLiveOrders;
    private long _trades;
    private ulong _volume;

    private ItchGenerator(Stream output, GeneratorOptions options)
    {
        Validate(options);
        _options = options;
        _random = new Random(options.Seed);
        _writer = new ItchFrameWriter(output);
        _stocks = new StockState[options.Stocks];
        for (var index = 0; index < _stocks.Length; index++)
        {
            _stocks[index] = new StockState(
                (ushort)(index + 1),
                $"SYM{index + 1:D5}",
                (uint)_random.Next(10, 500) * 10_000);
        }

        _rankToStock = Enumerable.Range(0, options.Stocks).ToArray();
        _random.Shuffle(_rankToStock);
        _zipf = new ZipfSampler(options.Stocks, options.Skew);
    }

    public static GeneratorStats Generate(Stream output, GeneratorOptions options)
    {
        var generator = new ItchGenerator(output, options);
        generator.Run();
        output.Flush();
        return new GeneratorStats(
            generator._writer.MessagesWritten,
            generator._trades,
            generator._volume,
            generator._peakLiveOrders,
            generator._liveOrders);
    }

    public static void Validate(GeneratorOptions options)
    {
        if (options.Stocks is < 1 or > ushort.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(options), $"Stocks must be between 1 and {ushort.MaxValue}.");
        }

        if (options.MessageCount < options.FixedMessageCount)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                $"Message count must be at least {options.FixedMessageCount} for {options.Stocks} stocks.");
        }

        if (options.LiveOrders < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Live order target must be positive.");
        }

        if (options.Skew < 0 || double.IsNaN(options.Skew))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Skew cannot be negative.");
        }
    }

    private void Run()
    {
        _writer.SystemEvent(PreOpenNanoseconds, 'O');
        foreach (var stock in _stocks)
        {
            _writer.StockDirectory(stock.Locate, PreOpenNanoseconds, stock.Symbol);
        }

        _writer.SystemEvent(MarketOpenNanoseconds, 'Q');
        foreach (var stock in _stocks)
        {
            Cross(stock, MarketOpenNanoseconds, 'O');
        }

        var bodyCount = _options.MessageCount - _options.FixedMessageCount;
        var averageStep = (double)(MarketCloseNanoseconds - MarketOpenNanoseconds) / (bodyCount + 1);
        var timestamp = MarketOpenNanoseconds;
        for (long index = 0; index < bodyCount; index++)
        {
            timestamp = Math.Min(
                timestamp + (ulong)(_random.NextDouble() * 2 * averageStep),
                MarketCloseNanoseconds - 1);
            var stock = _stocks[_rankToStock[_zipf.Next(_random)]];
            BodyEvent(stock, timestamp);
        }

        foreach (var stock in _stocks)
        {
            Cross(stock, MarketCloseNanoseconds, 'C');
        }

        _writer.SystemEvent(MarketCloseNanoseconds, 'M');
        _writer.SystemEvent(MarketCloseNanoseconds, 'C');
    }

    private void BodyEvent(StockState stock, ulong timestamp)
    {
        MoveMidPrice(stock);

        var addWeight = BaseAddWeight * Math.Clamp((double)_options.LiveOrders / Math.Max(_liveOrders, 1), 0.5, 2.0);
        var roll = _random.NextDouble() * (addWeight + DeleteWeight + ReplaceWeight + ExecuteWeight + CancelWeight
            + TradeWeight + ExecuteWithPriceWeight);

        if ((roll -= addWeight) < 0)
        {
            Add(stock, timestamp);
        }
        else if ((roll -= TradeWeight) < 0)
        {
            Trade(stock, timestamp);
        }
        else if (stock.Orders.Count == 0)
        {
            Add(stock, timestamp);
        }
        else if ((roll -= DeleteWeight) < 0)
        {
            Delete(stock, timestamp, _random.Next(stock.Orders.Count));
        }
        else if ((roll -= ReplaceWeight) < 0)
        {
            Replace(stock, timestamp);
        }
        else if ((roll -= ExecuteWeight) < 0)
        {
            Execute(stock, timestamp, withPrice: false);
        }
        else if ((roll -= CancelWeight) < 0)
        {
            Cancel(stock, timestamp);
        }
        else
        {
            Execute(stock, timestamp, withPrice: true);
        }
    }

    private void Add(StockState stock, ulong timestamp)
    {
        var order = new LiveOrder(_nextOrderReference++, RandomShares(), OrderPrice(stock));
        _writer.AddOrder(
            stock.Locate,
            timestamp,
            order.Reference,
            RandomSide(),
            order.Shares,
            stock.Symbol,
            order.Price,
            _random.Next(10) == 0 ? "GENR" : null);
        stock.Orders.Add(order);
        _liveOrders++;
        _peakLiveOrders = Math.Max(_peakLiveOrders, _liveOrders);
    }

    private void Delete(StockState stock, ulong timestamp, int index)
    {
        _writer.OrderDelete(stock.Locate, timestamp, stock.Orders[index].Reference);
        RemoveAt(stock, index);
    }

    private void Replace(StockState stock, ulong timestamp)
    {
        var index = _random.Next(stock.Orders.Count);
        var original = stock.Orders[index];
        var replacement = new LiveOrder(_nextOrderReference++, RandomShares(), OrderPrice(stock));
        _writer.OrderReplace(
            stock.Locate,
            timestamp,
            original.Reference,
            replacement.Reference,
            replacement.Shares,
            replacement.Price);
        stock.Orders[index] = replacement;
    }

    private void Execute(StockState stock, ulong timestamp, bool withPrice)
    {
        var index = _random.Next(stock.Orders.Count);
        var order = stock.Orders[index];
        var shares = (uint)_random.Next(1, (int)order.Shares + 1);

        if (withPrice)
        {
            var price = (uint)Math.Max(MinimumPrice, order.Price + (long)_random.Next(-2, 3) * Tick);
            var printable = _random.Next(10) != 0;
            _writer.OrderExecutedWithPrice(
                stock.Locate,
                timestamp,
                order.Reference,
                shares,
                _nextMatchNumber++,
                printable,
                price);
            if (printable)
            {
                RecordTrade(shares);
            }
        }
        else
        {
            _writer.OrderExecuted(stock.Locate, timestamp, order.Reference, shares, _nextMatchNumber++);
            RecordTrade(shares);
        }

        ReduceOrRemove(stock, index, order, shares);
    }

    private void Cancel(StockState stock, ulong timestamp)
    {
        var index = _random.Next(stock.Orders.Count);
        var order = stock.Orders[index];
        if (order.Shares <= 1)
        {
            Delete(stock, timestamp, index);
            return;
        }

        var shares = (uint)_random.Next(1, (int)order.Shares);
        _writer.OrderCancel(stock.Locate, timestamp, order.Reference, shares);
        ReduceOrRemove(stock, index, order, shares);
    }

    private void Trade(StockState stock, ulong timestamp)
    {
        var shares = RandomShares();
        _writer.Trade(stock.Locate, timestamp, RandomSide(), shares, stock.Symbol, stock.MidPrice, _nextMatchNumber++);
        RecordTrade(shares);
    }

    private void Cross(StockState stock, ulong timestamp, char crossType)
    {
        var shares = (uint)_random.Next(1_000, 100_001);
        _writer.CrossTrade(stock.Locate, timestamp, shares, stock.Symbol, stock.MidPrice, _nextMatchNumber++, crossType);
        RecordTrade(shares);
    }

    private void ReduceOrRemove(StockState stock, int index, LiveOrder order, uint shares)
    {
        var remaining = order.Shares - shares;
        if (remaining == 0)
        {
            RemoveAt(stock, index);
        }
        else
        {
            stock.Orders[index] = order with { Shares = remaining };
        }
    }

    private void RemoveAt(StockState stock, int index)
    {
        var last = stock.Orders.Count - 1;
        stock.Orders[index] = stock.Orders[last];
        stock.Orders.RemoveAt(last);
        _liveOrders--;
    }

    private void RecordTrade(uint shares)
    {
        _trades++;
        _volume += shares;
    }

    private void MoveMidPrice(StockState stock)
    {
        var moved = (long)stock.MidPrice + (long)(_random.Next(3) - 1) * Tick;
        stock.MidPrice = (uint)Math.Max(MinimumPrice, moved);
    }

    private uint OrderPrice(StockState stock) =>
        (uint)Math.Max(MinimumPrice, stock.MidPrice + (long)_random.Next(-20, 21) * Tick);

    private uint RandomShares() => (uint)_random.Next(1, 11) * 100;

    private char RandomSide() => _random.Next(2) == 0 ? 'B' : 'S';

    private readonly record struct LiveOrder(ulong Reference, uint Shares, uint Price);

    private sealed class StockState(ushort locate, string symbol, uint midPrice)
    {
        public ushort Locate { get; } = locate;
        public string Symbol { get; } = symbol;
        public uint MidPrice { get; set; } = midPrice;
        public List<LiveOrder> Orders { get; } = [];
    }
}
