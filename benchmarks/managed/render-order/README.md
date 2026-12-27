# 2D painter order benchmark

Run from the repository root with .NET 10:

```sh
dotnet run --project benchmarks/managed/render-order/RenderOrderBenchmarks.csproj -c Release
```

This opt-in CPU benchmark compiles the **actual** `PreviewPainterOrder<T>`
helper used by both runtime rendering backends. Its baseline is the prior
painter-order algorithm (stable LINQ sort and cache keyed by identical immutable
frame). Both receive the same prebuilt immutable-frame shape and layer/depth
selectors; every frame's complete ordered sequence is compared and enumeration
is included in the timing. A checksum incorporates entity identity and current
pose in each trial. The measurement excludes native ECS capture, graphics,
scene initialization and fixture construction.

Each case uses 4,096 rows, five alternate-order trials of 160 frames and two
warm-up passes per variant. Reported allocation is current-thread managed bytes
per frame. No timing threshold is imposed on CI.

## Local result, 27 December 2026

Linux x64 / AMD EPYC 7763 cloud CPU, .NET 10.0.100 Release. Other development
builds were running, so absolute wall-clock values may vary.

| Case | Legacy ms/frame | New ms/frame | Legacy/new bytes/frame |
|---|---:|---:|---:|
| Moving pose, fixed layer order | 2.807156 | 0.102207 | 131,688 / 128 |
| Moving pose, stable depth order | 1.136397 | 0.123188 | 131,688 / 96 |
| Movement causing depth crossings | 1.381746 | 1.341537 | 131,688 / 82,064 |
| Same immutable mixed-layer frame | 0.012354 | 0.011694 | 40 / 0 |
| Same immutable naturally ordered frame | 0.158296 | 0.102962 | 80 / 40 |

These are measured painter-order preparation and iteration times, not an FPS
prediction or a GPU benchmark. The largest gain is when animation/translation
changes live records but the stable paint order itself remains valid; actual
layer/depth changes trigger a fresh sort. Older published orders are never
modified by a later frame.
