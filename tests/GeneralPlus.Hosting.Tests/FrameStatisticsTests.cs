// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using Xunit;

namespace GeneralPlus.Hosting.Tests;

public sealed class FrameStatisticsTests
{
    [Fact]
    public void SteadyFramesReportTheirRateAndTime()
    {
        var statistics = new FrameStatistics();
        long period = Stopwatch.Frequency / 25;
        var reports = new List<EmulatorStats>();
        for (int frame = 0; frame <= 50; frame++)
        {
            long started = 1000 + (frame * period);
            if (statistics.Record(started, started + (period / 4)) is { } report)
            {
                reports.Add(report);
            }
        }

        Assert.Equal(2, reports.Count);
        Assert.All(reports, report =>
        {
            Assert.Equal(25, report.FramesPerSecond, 3);
            Assert.Equal(10, report.AverageFrameTime, 3);
            Assert.Equal(40, report.WorstGap, 3);
        });
    }
}
