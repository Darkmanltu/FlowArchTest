# ITCH OHLC: Monolith vs Flow architecture

Coursework experiment comparing a single-threaded **monolith** with an in-process **Flow architecture**
(a `System.Threading.Channels` pipeline) on **efficiency** (throughput, run time) and **memory management**
(allocations, GC activity, peak memory). Both turn an ITCH 5.0 market-data file into per-stock OHLC bars,
using the same `Itch.Core` logic so that only the architecture differs.

## Projects

- `Itch.Core` — span-based ITCH parser, buffered zero-allocation frame reader, order state, and event-time OHLC
  aggregation. No file or network access of its own: the frame reader works on a `Stream` it is given.
- `Itch.Monolith` — the single-process baseline: ITCH file → parser/processor → CSV.
- `Itch.Verify` — compares two OHLC CSV files (sorted by Stock Locate and window) to check the outputs match.
- `Itch.Tests` — parser, processor and window-aggregation tests.

Planned (see the plan of action): `Itch.DataGen` (synthetic ITCH
generator), `Itch.Bench` (metrics capture), `Itch.Flow` (Channels pipeline sharded by Stock Locate), and an
experiment runner script.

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
dotnet run -c Release --project Itch.Monolith -- path/to/itch-file output/monolith.csv 60
dotnet run -c Release --project Itch.Verify -- output/monolith.csv output/other.csv
```
