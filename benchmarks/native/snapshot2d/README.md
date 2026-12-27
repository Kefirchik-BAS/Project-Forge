# Native 2D presentation snapshot benchmark
Configure Release with `-DFORGE_BUILD_BENCHMARKS=ON`, then build target
`forge_snapshot2d_benchmarks`. Run the resulting executable from an authorized
directory. It creates separate 1,024-entity worlds (all sprites, half sprites),
checks equal output checksums on every capture, and reports medians of five
100-frame trials, alternating order. It compares the existing pair of native
read calls with ABI 1.30's bounded read; no GPU, managed frame preparation,
simulation or physical graphics FPS is measured. The benchmark is opt-in and
does not impose a timing threshold on CI.

## Local measured result (27 December 2026)

Linux x86_64, AMD EPYC 7763 cloud CPU, GCC Release (`-O3 -DNDEBUG`),
renderer and both optional physics backends off. Both variants ran in the same
process against the exact same scene and native library, with other development
builds running on the machine.

| Scene | Old calls, ms/frame | Batched, ms/frame | Speedup |
|---|---:|---:|---:|
| 1,024 entities, all sprites | 0.507136 | 0.368367 | 1.38× |
| 1,024 entities, half no sprite | 0.709417 | 0.387902 | 1.83× |

The ABI calls drop from 2,048 to 8 per 1,024 rows, not counting other gameplay
API calls. Timings are local observations of native reads only, not a frame-rate
forecast. Project initialization is outside the measured region.
