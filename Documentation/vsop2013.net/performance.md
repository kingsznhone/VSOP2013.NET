# Performance

## Bounded Precision Modes

All 492 secular (zero-frequency polynomial) terms are split out and always preserved. Periodic terms are dropped at load time in increasing order of worst-case contribution (`sqrt(S² + C²) * maxMillennia^α`) while the cumulative sum stays within each variable's budget (`tolerance` in radians for `L/K/H/Q/P`, and `tolerance * a0` in au for `A`).

| PrecisionMode | Tolerance (±1000 y) | Periodic terms kept (all 9 bodies) | Worst error / budget |
| ------------- | ------------------- | ---------------------------------: | -------------------: |
| `Full`        | —                   | 2,607,455 (100.00%)                | —                    |
| `High`        | ≤ 0.01″ (10 mas)    | 496,224 (19.03%)                   | 0.147                |
| `Fast`        | ≤ 1″                | 40,402 (1.55%)                     | 0.391                |
| `UltraFast`   | ≤ 10″               | 8,078 (0.31%)                      | 0.541                |

## Notes

* `Calculator.GetPlanetPosition` automatically evaluates heavy planets in parallel across the six elliptic elements, and switches to sequential evaluation on the calling thread for light truncated tables (< 4,096 periodic terms) to avoid thread-pool overhead.
* `SimdMode.Auto` selects the widest hardware accelerated SIMD width (`Vector512`, `Vector256`, `Vector128`, or `Scalar`).
* Run the BenchmarkDotNet suite in [PerfTest.cs](https://github.com/kingsznhone/VSOP2013.NET/blob/main/Demo/PerfTest.cs) (`Demo` project, Release mode) to measure exact timings on your CPU across `{Scalar, Vector256} × {Full, High, Fast, UltraFast}`.
* Run the precision reports with:

```sh
dotnet test VSOP2013.NET.Tests -c Release --filter TestCategory=Report
```
