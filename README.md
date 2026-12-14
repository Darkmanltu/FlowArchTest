# ITCH OHLC: Monolith vs Flow architecture

Coursework experiment comparing a single-threaded **monolith** with an in-process **Flow architecture**
(a `System.Threading.Channels` pipeline) on **efficiency** (throughput, run time) and **memory management**
(allocations, GC activity, peak memory). Both turn an ITCH 5.0 market-data file into per-stock OHLC bars,
using the same `Itch.Core` logic so that only the architecture differs.

## Projects

- `Itch.Core` — span-based ITCH parser, buffered zero-allocation frame reader, order state, and event-time OHLC
  aggregation. No file or network access of its own: the frame reader works on a `Stream` it is given.
- `Itch.Monolith` — the single-threaded baseline: ITCH file → frame reader → parser/processor → CSV, streaming each
  bar as it closes (unsorted) and measured with `Itch.Bench`.
- `Itch.Flow` — the flow architecture: Read/Route → Parse → Process → Write stages connected by bounded
  `System.Threading.Channels` queues. Messages are split into lanes by `locate % lanes`; each lane has its own parse
  queue, parse stage, processed queue and process stage (own `ItchProcessor`), so every stock stays in order. Batches
  are recycled through pools, so in-flight memory is bounded by lanes × queue capacity × batch size.
- `Itch.DataGen` — seeded synthetic ITCH 5.0 day generator (Zipf-skewed stock activity, consistent order
  lifecycles, monotonic timestamps from 09:30 to 16:00).
- `Itch.Bench` — run measurement shared by both architectures: wall and CPU time, throughput, allocated bytes, GC
  counts and pause time, peak working set and sampled peak managed heap. Appends one row per run to a results CSV
  and can write a memory-over-time timeline CSV.
- `Itch.Verify` — compares two OHLC CSV files (sorted by Stock Locate and window) to check the outputs match.
- `Itch.Tests` — parser, processor and window-aggregation tests.

Planned (see the plan of action): an experiment runner script.

## Assumptions

- The input is an ITCH 5.0 binary stream framed as a two-byte, big-endian payload length followed by that many
  message bytes.
- Message layouts follow the Nasdaq TotalView-ITCH 5.0 specification: every message starts with Type (1),
  Stock Locate (2), Tracking Number (2) and Timestamp (6). `A`, `F`, `E`, `C`, `X`, `D`, `U`, `P`, `Q` and `R` are
  decoded; `S`, `W` and `B` are length-checked only. Other messages are ignored by Core. Broken-trade corrections are
  not reflected in OHLC.
- The order map is limited to add/execute/cancel/delete/replace transitions; it is not a full order book. `P`/`Q` prints
  and printable `C` executions contribute trades; `E` uses the resting order price. Prices stay in ITCH's integer
  ten-thousandths-of-a-dollar units.
- Windows use nanoseconds since midnight from the ITCH timestamp and advance independently per Stock Locate; a
  timestamp that moves backwards into a closed window fails explicitly.

## Build and tests

```sh
dotnet test Itch.sln
dotnet build Itch.sln -c Release
```

## Run

```sh
dotnet run -c Release --project Itch.DataGen -- data/day10m.itch 10000000 --stocks 500 --seed 42 --skew 1.0 --live-orders 200000
dotnet run -c Release --project Itch.Monolith -- data/day10m.itch output/monolith.csv 60 --results output/results.csv --timeline output/timeline-monolith.csv
dotnet run -c Release --project Itch.Flow -- data/day10m.itch output/flow.csv 60 --lanes 4 --capacity 64 --batch 1024 --timeline output/timeline-flow.csv
dotnet run -c Release --project Itch.Verify -- output/monolith.csv output/flow.csv
```

Bar output is written in the order windows close, not sorted; `Itch.Verify` sorts both files before comparing.
`--results` defaults to `output/results.csv`; pass `--results ""` to skip it. `--timeline` is optional.
