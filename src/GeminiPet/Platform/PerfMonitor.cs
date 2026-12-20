using System;
using System.Runtime.InteropServices;

namespace GeminiPet.Platform
{
    public class PerfMonitor
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint Low;
            public uint High;
            public ulong ToUInt64() => ((ulong)High << 32) | Low;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        [DllImport("kernel32.dll")]
        private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private bool _initialized;

        private int _highSeconds;
        private int _lowAfterHighSeconds;
        private bool _wasSustainedHeavy;

        public int CpuPercent { get; private set; }
        public int RamPercent { get; private set; }
        public bool IsHighLoad => _highSeconds >= 8 || RamPercent >= 90;

        public event Action? HeavyTaskCompleted;

        public void Sample(int intervalSeconds)
        {
            int cpu = CpuPercent;
            if (GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user))
            {
                ulong i = idle.ToUInt64();
                ulong k = kernel.ToUInt64();
                ulong u = user.ToUInt64();
                if (_initialized)
                {
                    ulong dIdle = i - _prevIdle;
                    ulong dTotal = (k - _prevKernel) + (u - _prevUser);
                    if (dTotal > 0)
                    {
                        double pct = (1.0 - (double)dIdle / dTotal) * 100.0;
                        cpu = Math.Clamp((int)Math.Round(pct), 0, 100);
                    }
                }
                _prevIdle = i;
                _prevKernel = k;
                _prevUser = u;
                _initialized = true;
            }

            int ram = RamPercent;
            var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if (GlobalMemoryStatusEx(ref mem))
            {
                ram = (int)mem.dwMemoryLoad;
            }

            EvaluateSample(cpu, ram, intervalSeconds);
        }

        /// <summary>
        /// Pure state evaluation extracted for deterministic unit testing.
        /// </summary>
        public void EvaluateSample(int cpuPercent, int ramPercent, int intervalSeconds)
        {
            CpuPercent = Math.Clamp(cpuPercent, 0, 100);
            RamPercent = Math.Clamp(ramPercent, 0, 100);

            if (CpuPercent >= 78)
            {
                _highSeconds += intervalSeconds;
                _lowAfterHighSeconds = 0;
                if (_highSeconds >= 28)
                {
                    _wasSustainedHeavy = true;
                }
            }
            else if (CpuPercent <= 28)
            {
                _highSeconds = Math.Max(0, _highSeconds - intervalSeconds * 2);
                if (_wasSustainedHeavy)
                {
                    _lowAfterHighSeconds += intervalSeconds;
                    if (_lowAfterHighSeconds >= 6)
                    {
                        _wasSustainedHeavy = false;
                        _lowAfterHighSeconds = 0;
                        HeavyTaskCompleted?.Invoke();
                    }
                }
            }
        }
    }
}
