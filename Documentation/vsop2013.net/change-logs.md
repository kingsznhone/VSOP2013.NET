# Change Logs

### v4.0.0

Breaking Change Warning

Remove `CalculatorF` (single precision) and legacy raw amplitude `truncation` (`rho`) overload on `Calculator`.

Add [PrecisionMode](../api-reference/vsop2013-namespace/enums.md#precisionmode) (`Full`, `High` ≤ 0.01″, `Fast` ≤ 1″, `UltraFast` ≤ 10″) and `Calculator.CreateBounded(toleranceArcsec, mode, maxMillennia)` with mathematically guaranteed per-variable error bounds (scaled by planet semi-major axis `a0` for `A`, and weighted by `maxMillennia^α` across time powers up to `T²⁰`).

Split all 492 zero-frequency secular polynomial terms out of the periodic series: secular terms are always preserved and evaluated with `TwoSum` + 107-bit modulo 2π mean-motion reduction.

Adaptive parallel/sequential evaluation in `Calculator.GetPlanetPosition` (skips thread-pool overhead for light truncated tables).

Clean up `Calculator` (now `sealed`), `VSOPTime` (now `sealed` and immutable, adds `JulianDate` and `FromJulianDate`, fixes `DateTimeKind.Unspecified` local-timezone shift), `ReferenceFrame.ICRSJ2000` (`= 1`), `DataStruct` (removes unused SoA fields and nullable warnings), and `Utility` (removes `MultiplyMatrix`, `GM` is now read-only, uses zero-allocation `Vec3` / `Matrix3x3`).

### v3.0.0

Breaking Change Warning

End of .NET 8 support. Only .NET 10 is targeted now.

Add [SimdMode](../api-reference/vsop2013-namespace/enums.md#simdmode) and SIMD evaluation (128/256/512-bit vectors). `new Calculator()` picks the widest hardware accelerated width automatically.

Add `Truncation` parameter to the [Calculator](../api-reference/vsop2013-namespace/calculator-class/) constructor. Terms smaller than the truncation level are dropped at load time.

Add `CalculatorF`, a single precision calculator for visualization and animation. Roughly 100 to 500 times faster than `Calculator`.

Improve the precision of mean longitude: the mean motion term is evaluated separately and reduced modulo 2π with extended precision.

Fix `VSOPTime` for dates earlier than 1899-12-30 (`OADate` is discontinuous there). J2000 conversion now uses ticks.

Add unit tests that compare scalar and SIMD results with the official `VSOP2013.ctl` values (max error 1e-10), and precision reports for truncated and single precision calculators.

### v2.0.0 2026.3.24

Major refactor

### v1.5.0 2026.03.22

Add dotnet 10 target

Use brotli instead of fastlzma2 for linux platform

bug fix

### v1.4.1 2024.01.27

Fix Matrix multiply error at  [XYZToLBR()](../api-reference/vsop2013-namespace/utility-class/xyztolbr.md)

Add support for  dotnet 9

### v1.4.0 2025.01.02

Remove native Accelerator due to fast fp error in MSVC

[https://developercommunity.visualstudio.com/t/MSVCs-sincos-implementation-is-incorrec/10582378](https://developercommunity.visualstudio.com/t/MSVCs-sincos-implementation-is-incorrec/10582378)

Use seperate sin cos calculate in calculator core, which will cause performance regression

[https://github.com/dotnet/runtime/issues/111016](https://github.com/dotnet/runtime/issues/111016)

### v1.3.1 2024.09.19

Upgrade dependency FastLZMA2 = 1.0.0

### v1.3.0 2024.08.09

Breaking Change Warning

End of .NET 6/7 support

Change data serializer from messagepack to memorypack.

Change data compressor from brotli to FastLZMA2 (beta)

Add OSplatform protection.

### v1.2.1  2024.05.04&#x20;

Fix .NET 8 performance regression.

Use P/Invoke source generator. Native accelerate speed up 50%.

### v1.2.0  2024.04.24&#x20;

Add .NET 8. which cause performance regression.

Add Native Accelerate method `GetPlanetPosition_Native` to accelerate calculation. with 60%+ performance Improvment. (Experimental)

Native CPP code is only for Windows x64 AVX2 enviroment.

Using fast floating-point compile options on native libraries can result in a decrease in precision and is difficult to estimate.

### v1.1.8  2024.01.14&#x20;

Fix critical error in ELL to XYZ convertion.

### v1.1.7  2023.12.13&#x20;

Bug fix.

Add explicit cast of VSOPResult

### v1.1.6  2023.9.3&#x20;

SIMD Accel Utility.

Bug Fix

### v1.1.5  2023.7.7&#x20;

Bug Fix.

API change with some feature in VSOP87

### v1.1.2  2023.7.05&#x20;

Many improvements.

Some of them are from VSOP87.NET

### v1.1.1  2023.03.26&#x20;

Initialize performance upgrade.

Add result classes.

Use MessagePack to compress original data.

### v1.0.0  2022.06.02&#x20;

New features.

Performance Optimization.

Upgrade to .NET 6

### v0.9b  2020.11.14&#x20;

Upgrade to .NET 5

### v0.1b  2020.07.06&#x20;

Initial PR.

<br>
