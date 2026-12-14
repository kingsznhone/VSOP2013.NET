---
description: Highly Performance VSOP2013 Library For .NET
---

# VSOP2013.NET

## What's this?

[![NuGet package](https://img.shields.io/nuget/v/VSOP2013.NET.svg?logo=NuGet)](https://www.nuget.org/packages/VSOP2013.NET/) [![NuGet package](https://img.shields.io/nuget/dt/VSOP2013.NET?logo=NuGet)](https://www.nuget.org/packages/VSOP2013.NET/)

VSOP was developed and is maintained (updated with the latest data) by the scientists at the Bureau des Longitudes in Paris.

VSOP2013,another version of VSOP, computed the positions of the planets directly at any moment, as well as their orbital elements with improved accuracy.

Original VSOP2013 Solution was write by FORTRAN 77 . It's too old to use.

This repo is not just programming language translation, it's refactoring of VSOP2013.

This thing is totally useless for myself. But I think someone might need this algorithm in the future.

VSOP2013 is much much slower than VSOP87. But it's more accurate than 87?

I use multi-thread and precalculation technique to accelerate iteration speed.

I promise it will be much faster than origin algorithm.

This is the best VSOP2013 library ever.

## Performance & Precision Modes

`Calculator` evaluates in double precision with SIMD (`Vector128/256/512`) and supports bounded precision presets (`High` ≤ 0.01″, `Fast` ≤ 1″, `UltraFast` ≤ 10″) over `|t - J2000| <= 1000` years, as well as custom tolerances and time horizons via `Calculator.CreateBounded(...)`.

See [Performance](vsop2013.net/performance.md) for details.

## Features

1. Use VSOPResult class to manage calculate results.
2. Use VSOPTime class to manage time.\
   Easy to convert time by calling `VSOPTime.UTC`, `VSOPTime.TAI`, `VSOPTime.TDB`
3. Very high performance per solution. SIMD (`Vector128/256/512`) evaluation with automatic width detection, plus adaptive multi-threading across variables.
4. Useful Utility class. Convert Elliptic coordinates to cartesian and spherical
5. Async Api included.
6. precalculation on **φ** in data loading, which gives 20%+ speed up of calculation.
7. Bounded precision modes (`PrecisionMode.High / Fast / UltraFast`, `Calculator.CreateBounded(...)`) with guaranteed per-variable error bounds.
8. Secular polynomial terms are split out and always preserved, with extended-precision modulo 2π reduction of mean motion.
9. Validated against the official `VSOP2013.ctl` reference values (max error 1e-10).
10. Use [MemoryPack](https://github.com/Cysharp/MemoryPack) for binary serialize.\
   Initialization time becomes less than 10% of previous version.
11. Brotli compression on data. \~300Mb -> \~43MB.



### Reference

[https://github.com/Cysharp/MemoryPack](https://github.com/Cysharp/MemoryPack)
