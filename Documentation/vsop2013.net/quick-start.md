# Quick Start

#### Install Package

```sh
PM> Install-Package VSOP2013.NET
```

#### Calculate a planet position:

```csharp
using VSOP2013;

Calculator vsop = new Calculator();

// Create VSOPTime using UTC .
DateTime Tinput = DateTime.Now;
VSOPTime vTime = new VSOPTime(Tinput.ToUniversalTime(),TimeFrame.UTC);

// Calculate EMB's present position
VSOPResult_ELL ell = vsop.GetPlanetPosition(VSOPBody.EMB, vTime);

// Convert to diffirent coordinate system.
VSOPResult_XYZ xyz=ell.ToXYZ();
VSOPResult_LBR lbr=ell.ToLBR();

// Print result
Console.WriteLine($"Body: {Enum.GetName(ell.Body)}");
Console.WriteLine($"Coordinates Type: {Enum.GetName(ell.CoordinatesType)}");
Console.WriteLine($"Coordinates Reference: {Enum.GetName(ell.CoordinatesReference)}");
Console.WriteLine($"Reference Frame: {Enum.GetName(ell.ReferenceFrame)}");
Console.WriteLine($"Time UTC: {ell.Time.UTC.ToString("o")}");
Console.WriteLine($"Time TDB: {ell.Time.TDB.ToString("o")}");
Console.WriteLine("---------------------------------------------------------------");
Console.WriteLine(String.Format("{0,-33}{1,30}", "semi-major axis (au)", ell.a));
Console.WriteLine(String.Format("{0,-33}{1,30}", "mean longitude (rad)", ell.l));
Console.WriteLine(String.Format("{0,-33}{1,30}", "k = e*cos(pi) (rad)", ell.k));
Console.WriteLine(String.Format("{0,-33}{1,30}", "h = e*sin(pi) (rad)", ell.h));
Console.WriteLine(String.Format("{0,-33}{1,30}", "q = sin(i/2)*cos(omega) (rad)", ell.q));
Console.WriteLine(String.Format("{0,-33}{1,30}", "p = sin(i/2)*sin(omega) (rad)", ell.p));
Console.WriteLine("===============================================================");
```

#### Choose SIMD mode and precision

`Calculator` uses the widest hardware accelerated vector width and full precision by default. You can pick a bounded [PrecisionMode](../api-reference/vsop2013-namespace/enums.md#precisionmode) or custom horizon to trade precision for speed while keeping a guaranteed error bound in double precision:

```csharp
// Full series, widest SIMD width (default).
Calculator full = new Calculator();
Console.WriteLine(full.Mode); // e.g. Vector512 / Vector256 / Scalar

// Bounded <= 0.01" (10 mas), <= 1", or <= 10" over +-1000 years around J2000.
Calculator high = new Calculator(SimdMode.Auto, PrecisionMode.High);
Calculator fast = new Calculator(SimdMode.Auto, PrecisionMode.Fast);
Calculator ultraFast = new Calculator(SimdMode.Auto, PrecisionMode.UltraFast);

// Custom bounded tolerance and time horizon (e.g. <= 1" over +-2000 years).
Calculator custom = Calculator.CreateBounded(1.0, SimdMode.Auto, maxMillennia: 2.0);
```

> **Note:** Create a calculator once and reuse it. Construction loads the data file, and instances are thread safe after that.
