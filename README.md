# VSOP2013 .NET 

[![NuGet package](https://img.shields.io/nuget/v/VSOP2013.NET.svg?logo=NuGet)](https://www.nuget.org/packages/VSOP2013.NET/)
[![NuGet package](https://img.shields.io/nuget/dt/VSOP2013.NET?logo=NuGet)](https://www.nuget.org/packages/VSOP2013.NET/)

## What's this?

VSOP was developed and is maintained (updated with the latest data) by the scientists at the Bureau des Longitudes in Paris.

VSOP2013,another version of VSOP, computed the positions of the planets directly at any moment, as well as their orbital elements with improved accuracy.

Original VSOP2013 Solution was write by FORTRAN 77 . It's too old to use.

This repo is not just programming language translation, it's  refactoring of VSOP2013.

This thing is totally useless for myself. But I think someone might need this algorithm in the future.

VSOP2013 is much much slower than VSOP87. Maybe more accurate than 87?

Using multi-thread and precalculation technique to accelerate iteration speed.

It is much faster than origin algorithm.

![Demo](./README/Demo.png)

## Performance & Precision Modes

`Calculator` evaluates in double precision with SIMD (`Vector128/256/512`, auto detected) and supports bounded precision presets over `|t - J2000| <= 1000` years (all 492 secular terms are always kept; periodic terms are dropped in order of worst-case contribution while the cumulative sum stays within each variable's budget):

| Mode | Tolerance | Periodic terms kept (all 9 bodies) | Worst error / budget (±1000 y) |
| --- | --- | ---: | ---: |
| `Full` | — | 2,607,455 (100.00%) | — |
| `High` | ≤ 0.01″ (10 mas) | 496,224 (19.03%) | 0.147 |
| `Fast` | ≤ 1″ | 40,402 (1.55%) | 0.391 |
| `UltraFast` | ≤ 10″ | 8,078 (0.31%) | 0.541 |

Custom tolerances and validity horizons (e.g. ±2000 years) are also available via `Calculator.CreateBounded(toleranceArcsec, mode, maxMillennia)`.
See the [Gitbook](https://zangai-family.gitbook.io/vsop2013.net/) for details.

## Features

1. Use `VSOPResult` class to manage calculate results.
2. Use `VSOPTime` class to manage time. 
<br>Easy to convert time by calling ```VSOPTime.UTC```, ```VSOPTime.TAI```, ```VSOPTime.TDB```
3. Very high performance per solution using SIMD (`Vector128/256/512`, auto detected) and adaptive multithreading.
4. Useful Utility class. Convert Elliptic coordinates to cartesian and spherical 
5. Async Api included.
6. precalculation on <b>φ</b> in terms, which gives 20%+ speed up.
7. Bounded precision modes: `new Calculator(SimdMode.Auto, PrecisionMode.High / Fast / UltraFast)` and `Calculator.CreateBounded(...)` with guaranteed per-variable error bounds.
8. Secular polynomial terms are split out and always preserved, with extended-precision modulo 2π reduction of mean motion for full longitude precision far from J2000.
9. Validated against the official `VSOP2013.ctl` reference values (max error 1e-10).
10. Use [MemoryPack](https://github.com/Cysharp/MemoryPack) for binary serialize.
<br>Initialization time becomes less than 10% of previous version.
11. Brotli compression on source data. ~300Mb -> ~43MB.

<br> 

## Documentation

[Gitbook](https://zangai-family.gitbook.io/vsop2013.net/)

## Enviroment Require

.NET 10 Runtime

## Dependency
 [MemoryPack](https://github.com/Cysharp/MemoryPack)

