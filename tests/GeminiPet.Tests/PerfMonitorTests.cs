using GeminiPet.Platform;
using Xunit;

namespace GeminiPet.Tests
{
    public class PerfMonitorTests
    {
        [Fact]
        public void Sustained_High_Cpu_Then_Cooldown_Fires_HeavyTaskCompleted_Once()
        {
            var perf = new PerfMonitor();
            int completedCount = 0;
            perf.HeavyTaskCompleted += () => completedCount++;

            // 30s of sustained >= 78% CPU (15 ticks x 2s)
            for (int i = 0; i < 15; i++)
            {
                perf.EvaluateSample(cpuPercent: 86, ramPercent: 55, intervalSeconds: 2);
            }

            Assert.True(perf.IsHighLoad);
            Assert.Equal(0, completedCount);

            // Cooldown <= 28% for 6s (3 ticks x 2s)
            for (int i = 0; i < 3; i++)
            {
                perf.EvaluateSample(cpuPercent: 18, ramPercent: 50, intervalSeconds: 2);
            }

            Assert.Equal(1, completedCount);

            // Extra low ticks should not re-fire
            for (int i = 0; i < 5; i++)
            {
                perf.EvaluateSample(cpuPercent: 12, ramPercent: 45, intervalSeconds: 2);
            }
            Assert.Equal(1, completedCount);
        }

        [Fact]
        public void Brief_Spike_Does_Not_Fire_HeavyTaskCompleted()
        {
            var perf = new PerfMonitor();
            int completedCount = 0;
            perf.HeavyTaskCompleted += () => completedCount++;

            // Only 10s spike (< 28s sustained threshold)
            for (int i = 0; i < 5; i++)
            {
                perf.EvaluateSample(92, 50, 2);
            }
            Assert.True(perf.IsHighLoad);

            for (int i = 0; i < 10; i++)
            {
                perf.EvaluateSample(10, 45, 2);
            }

            Assert.Equal(0, completedCount);
        }
    }
}
