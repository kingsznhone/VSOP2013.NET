# Calculator Class

## Definition

Double precision VSOP2013 calculator. `PrecisionMode.Full` matches the official `VSOP2013.ctl` reference values to 1e-10; bounded precision modes (`High`, `Fast`, `UltraFast`, or `CreateBounded`) drop periodic terms with a guaranteed per-variable error bound while preserving all secular terms.

Full 6 variable or one of them.

```csharp
public sealed class Calculator
```

An instance is read-only after construction and safe to share across threads. Create it once and reuse it; construction loads and decompresses the data file.

## Constructors & Factory Methods <a href="#constructors" id="constructors"></a>

```csharp
public Calculator();
public Calculator(SimdMode mode, PrecisionMode precision = PrecisionMode.Full);
public static Calculator CreateBounded(double toleranceArcsec, SimdMode mode = SimdMode.Auto, double maxMillennia = 1d);
```

**Parameters**

`mode` [SimdMode](../enums.md#simdmode)

Vector width used to evaluate the series. `SimdMode.Auto` picks the widest hardware accelerated width.

`precision` [PrecisionMode](../enums.md#precisionmode)

Bounded precision preset over `|t - J2000| <= 1000` years: `Full` (default), `High` (≤ 0.01″), `Fast` (≤ 1″), or `UltraFast` (≤ 10″).

`toleranceArcsec` / `maxMillennia` double

Used by `CreateBounded` to configure an arbitrary bounded arcsecond tolerance over `|t - J2000| <= maxMillennia * 1000` years. Each periodic term at power α is weighted by `maxMillennia^α` when bounding the dropped sum.

**Exceptions**

`PlatformNotSupportedException`: the requested vector width is not hardware accelerated.

`ArgumentOutOfRangeException`: `precision` is not a valid preset, `toleranceArcsec` is negative or not finite, or `maxMillennia` is not positive and finite.

## Properties <a href="#properties" id="properties"></a>

`Mode` [SimdMode](../enums.md#simdmode)

Vector width actually used by this instance after hardware detection. It is never `Auto`.

`Precision` [PrecisionMode](../enums.md#precisionmode)

Precision preset used by this instance (`Custom` for `CreateBounded`).

`ToleranceArcsec` double

Bounded truncation tolerance in arcseconds (`0` for `Full`).

`MaxMillennia` double

Validity half-width in Julian millennia around J2000 (`PositiveInfinity` for `Full`).

## Methods <a href="#methods" id="methods"></a>

* [GetPlanetPosition(VSOPBody body, VSOPTime time)](getplanetposition.md)
* [GetPlanetPositionAsync(VSOPBody body, VSOPTime time)](getplanetpositionasync.md)
* [GetVariable(VSOPBody body, VSOPVariable variable, VSOPTime time)](getvariable.md)
* [GetVariableAsync(VSOPBody body, VSOPVariable variable, VSOPTime time)](getvariableasync.md)

## Example

```csharp
// Default: full series, widest SIMD width.
Calculator vsop = new Calculator();

// Bounded truncation: <= 1 arcsecond error over +-1000 years.
Calculator fast = new Calculator(SimdMode.Auto, PrecisionMode.Fast);

// Custom bounded tolerance and horizon: <= 1 arcsecond over +-2000 years.
Calculator extended = Calculator.CreateBounded(1.0, SimdMode.Auto, maxMillennia: 2.0);
```
