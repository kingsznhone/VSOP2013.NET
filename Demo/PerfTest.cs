// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using VSOP2013;

namespace Demo
{
    /// <summary>
    /// GetPlanetPosition(EMB) for {Scalar, Vector256} x {Full, High, Fast, UltraFast}.
    /// Ratios are computed against Full within the same SIMD mode.
    /// </summary>
    [SimpleJob(RuntimeMoniker.Net10_0)]
    [MemoryDiagnoser]
    [GroupBenchmarksBy(BenchmarkLogicalGroupRule.ByParams)]
    public class PerfTest
    {
        private Calculator _full = null!;
        private Calculator _high = null!;
        private Calculator _fast = null!;
        private Calculator _ultraFast = null!;

        private VSOPTime _vTime = null!;

        [Params(SimdMode.Scalar, SimdMode.Vector256)]
        public SimdMode Mode { get; set; }

        [GlobalSetup]
        public void init()
        {
            _full = new Calculator(Mode, PrecisionMode.Full);
            _high = new Calculator(Mode, PrecisionMode.High);
            _fast = new Calculator(Mode, PrecisionMode.Fast);
            _ultraFast = new Calculator(Mode, PrecisionMode.UltraFast);
            _vTime = new VSOPTime(DateTime.UtcNow.AddSeconds(-69.184), TimeFrame.UTC);
        }

        [Benchmark(Baseline = true)]
        public VSOPResult Full()
        {
            return _full.GetPlanetPosition(VSOPBody.EMB, _vTime);
        }

        [Benchmark]
        public VSOPResult High()
        {
            return _high.GetPlanetPosition(VSOPBody.EMB, _vTime);
        }

        [Benchmark]
        public VSOPResult Fast()
        {
            return _fast.GetPlanetPosition(VSOPBody.EMB, _vTime);
        }

        [Benchmark]
        public VSOPResult UltraFast()
        {
            return _ultraFast.GetPlanetPosition(VSOPBody.EMB, _vTime);
        }
    }
}
