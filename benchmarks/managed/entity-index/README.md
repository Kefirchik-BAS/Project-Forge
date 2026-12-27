# World-local 2D entity identity lookup benchmark

Run from the repository root with .NET 10:

```sh
dotnet run --project benchmarks/managed/entity-index/EntityIndexBenchmarks.csproj -c Release
```

This opt-in CPU benchmark compiles the **actual** `RuntimeEntityIndex` used
by the graph/body/animation and SDK runtime host. The baseline uses the previous
capturing LINQ `FirstOrDefault` scan over the ordered (UUID, handle, name)
catalogue in both directions. The exact same deterministic catalogue and
queries are used in each process; forward and reverse results are compared
individually and the resulting checksum is checked on every timed tick.

Each case uses 4,096 entities and 256 lookups per simulated tick (128 UUID →
native handle, 128 handle → UUID), five alternating-order trials of 100 ticks
and warm-up passes. Reported allocation is current-thread managed bytes per
tick. Catalogue creation, native simulation, rendering and GPU work are
outside the measured region. Synthetic missing IDs exercise the legacy
sentinel behavior; no timing threshold is imposed on CI.

## Local result, 27 December 2026

Linux x64 / AMD EPYC 7763 cloud CPU, .NET 10.0.100 Release. Other development
builds were running, so absolute wall-clock values may vary.

| Query mix | Linear ms/tick | Indexed ms/tick | Linear/indexed bytes/tick | Exact checksum |
|---|---:|---:|---:|---|
| All present | 3.218689 | 0.020943 | 23,552 / 0 | 6B78E02B114E8CF1 |
| Half missing | 5.333832 | 0.005971 | 23,552 / 0 | 1BD223BD20EB8671 |
| All missing | 6.835858 | 0.004918 | 23,552 / 0 | 4562E551705BE011 |

These are measured CPU identity lookup times for the specified workload,
not a whole game-frame measurement or an FPS/GPU prediction. The authored
painter-order list is retained exactly; the two dictionaries are owned by one
runtime world, shared by its SDK adapter, and cleared after destruction
callbacks. Native world/generation validation remains authoritative.
