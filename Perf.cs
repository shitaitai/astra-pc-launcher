using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Zogos
{
    // =====================================================================
    //  运行监测采样器
    //  —— 每秒采一次：系统内存、游戏内存、显存（系统/游戏）、CPU（系统/游戏）、GPU。
    //     数据留在环形缓冲里，游戏崩了也能把最后一段导出来看是谁先撑不住。
    // =====================================================================

    public class PerfSample
    {
        public DateTime T = DateTime.Now;
        public float MemPct;                  // 系统内存占用 %
        public long MemUsed, MemTotal;        // 字节
        public long GameMem;                  // 游戏进程工作集
        public long VramUsed, VramTotal;      // 显卡专用显存
        public long GameVram;                 // 游戏进程专用显存
        public float Cpu, GameCpu, Gpu;       // %
        public bool HasGpu, HasVram, HasGameVram;

        public static string MB(long b)
        {
            if (b <= 0) return "0";
            double v = b / 1024.0 / 1024.0;
            return v >= 1024 ? (v / 1024.0).ToString("0.00") + " GB" : ((int)v) + " MB";
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal class MEMORYSTATUSEX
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
        public MEMORYSTATUSEX() { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)); }
    }

    public class PerfSampler : IDisposable
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        private readonly object _lk = new object();
        private readonly List<PerfSample> _hist = new List<PerfSample>();

        private System.Threading.Timer _timer;
        private int _pid;
        private bool _running;
        private int _intervalMs = 1000;

        private PerformanceCounter _cpuTotal;
        private List<PerformanceCounter> _gpu3d = new List<PerformanceCounter>();
        private List<PerformanceCounter> _vramUse = new List<PerformanceCounter>();
        private List<PerformanceCounter> _vramLimit = new List<PerformanceCounter>();
        private List<PerformanceCounter> _gameVram = new List<PerformanceCounter>();
        private DateTime _lastBuild = DateTime.MinValue;

        // Dedicated Limit 计数器在某些驱动上恒为 0，这时用注册表里的显存容量兜底
        private long _vramFallback;

        private TimeSpan _lastGameCpu = TimeSpan.MinValue;
        private DateTime _lastGameCpuAt = DateTime.MinValue;
        private int _cores = Environment.ProcessorCount;

        public PerfSample Last { get; private set; }
        public bool GpuOk { get { return _gpu3d.Count > 0; } }
        public bool VramOk { get { return _vramUse.Count > 0; } }
        public string LastError = "";

        public int MaxPoints = 3600;   // 1 小时

        public PerfSampler() { Last = new PerfSample(); }

        public void Start(int pid, int intervalMs)
        {
            Stop();
            _pid = pid;
            _intervalMs = intervalMs < 500 ? 500 : intervalMs;
            BuildCounters(true);
            _running = true;
            _timer = new System.Threading.Timer(delegate { Tick(); }, null, 300, _intervalMs);
        }

        public void Stop()
        {
            _running = false;
            try { if (_timer != null) { _timer.Dispose(); _timer = null; } } catch { }
        }

        public void ClearHistory()
        {
            lock (_lk) _hist.Clear();
        }

        public List<PerfSample> History
        {
            get { lock (_lk) return new List<PerfSample>(_hist); }
        }

        public int Count { get { lock (_lk) return _hist.Count; } }

        // ── 计数器准备 ─────────────────────────────────────────
        private void BuildCounters(bool force)
        {
            if (!force && (DateTime.Now - _lastBuild).TotalSeconds < 15) return;
            _lastBuild = DateTime.Now;

            if (_cpuTotal == null)
            {
                try { _cpuTotal = new PerformanceCounter("Processor", "% Processor Time", "_Total", true); }
                catch (Exception ex) { LastError = "CPU 计数器不可用：" + ex.Message; }
            }

            // GPU Engine：同名实例很多（每进程每引擎一个），只留 3D
            try
            {
                List<PerformanceCounter> list = new List<PerformanceCounter>();
                PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Engine");
                string[] inst = cat.GetInstanceNames();
                for (int i = 0; i < inst.Length; i++)
                {
                    if (inst[i].IndexOf("engtype_3D", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try { list.Add(new PerformanceCounter("GPU Engine", "Utilization Percentage", inst[i], true)); } catch { }
                }
                _gpu3d = list;
            }
            catch { _gpu3d = new List<PerformanceCounter>(); }

            // 显存：适配器级（每块卡一个 phys_0）
            try
            {
                List<PerformanceCounter> u = new List<PerformanceCounter>();
                List<PerformanceCounter> l = new List<PerformanceCounter>();
                PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Adapter Memory");
                string[] inst = cat.GetInstanceNames();
                for (int i = 0; i < inst.Length; i++)
                {
                    if (inst[i].IndexOf("phys_0", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try { u.Add(new PerformanceCounter("GPU Adapter Memory", "Dedicated Usage", inst[i], true)); } catch { }
                    try { l.Add(new PerformanceCounter("GPU Adapter Memory", "Dedicated Limit", inst[i], true)); } catch { }
                }
                _vramUse = u; _vramLimit = l;
            }
            catch { _vramUse = new List<PerformanceCounter>(); _vramLimit = new List<PerformanceCounter>(); }

            // 游戏显存：进程级，实例名带 pid_
            RebuildGameVram();

            if (_vramFallback <= 0) _vramFallback = ReadVramFromRegistry();
        }

        /// <summary>从注册表读显卡显存容量（qwMemorySize，64 位字节数）。取所有适配器最大值。</summary>
        private static long ReadVramFromRegistry()
        {
            long best = 0;
            try
            {
                using (Microsoft.Win32.RegistryKey video = Microsoft.Win32.Registry.LocalMachine
                    .OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Video"))
                {
                    if (video == null) return 0;
                    string[] subs = video.GetSubKeyNames();
                    for (int i = 0; i < subs.Length; i++)
                    {
                        try
                        {
                            using (Microsoft.Win32.RegistryKey ad = video.OpenSubKey(subs[i] + @"\0000"))
                            {
                                if (ad == null) continue;
                                object o = ad.GetValue("HardwareInformation.qwMemorySize");
                                long v = 0;
                                if (o is byte[])
                                {
                                    byte[] b = (byte[])o;
                                    if (b.Length == 8) v = BitConverter.ToInt64(b, 0);
                                }
                                else if (o != null) v = Convert.ToInt64(o);
                                if (v > best) best = v;
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return best;
        }

        private void RebuildGameVram()
        {
            try
            {
                List<PerformanceCounter> g = new List<PerformanceCounter>();
                if (_pid > 0)
                {
                    PerformanceCounterCategory cat = new PerformanceCounterCategory("GPU Process Memory");
                    string[] inst = cat.GetInstanceNames();
                    string key = "pid_" + _pid + "_";
                    for (int i = 0; i < inst.Length; i++)
                    {
                        if (inst[i].StartsWith(key, StringComparison.OrdinalIgnoreCase))
                        {
                            try { g.Add(new PerformanceCounter("GPU Process Memory", "Dedicated Usage", inst[i], true)); } catch { }
                        }
                    }
                }
                _gameVram = g;
            }
            catch { _gameVram = new List<PerformanceCounter>(); }
        }

        // ── 采样 ───────────────────────────────────────────────
        private void Tick()
        {
            if (!_running) return;
            PerfSample s = new PerfSample();
            try
            {
                MEMORYSTATUSEX m = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(m))
                {
                    s.MemTotal = (long)m.ullTotalPhys;
                    s.MemUsed = (long)(m.ullTotalPhys - m.ullAvailPhys);
                    s.MemPct = m.dwMemoryLoad;
                }

                Process gp = null;
                if (_pid > 0)
                {
                    try { gp = Process.GetProcessById(_pid); }
                    catch { gp = null; }
                }

                if (gp != null)
                {
                    try { s.GameMem = gp.WorkingSet64; } catch { }
                    try
                    {
                        TimeSpan now = gp.TotalProcessorTime;
                        if (_lastGameCpu != TimeSpan.MinValue)
                        {
                            double dt = (DateTime.Now - _lastGameCpuAt).TotalSeconds;
                            if (dt > 0.2)
                                s.GameCpu = (float)Math.Min(100.0,
                                    (now - _lastGameCpu).TotalSeconds / (dt * _cores) * 100.0);
                        }
                        _lastGameCpu = now;
                        _lastGameCpuAt = DateTime.Now;
                    }
                    catch { }
                }

                if (_cpuTotal != null)
                {
                    try { s.Cpu = _cpuTotal.NextValue(); } catch { }
                }

                // GPU：所有 3D 引擎相加，按显卡分不了就封顶 100
                float gpu = 0; bool hasGpu = false;
                for (int i = 0; i < _gpu3d.Count; i++)
                {
                    try { gpu += _gpu3d[i].NextValue(); hasGpu = true; } catch { }
                }
                if (hasGpu) { s.Gpu = Math.Min(100f, gpu); s.HasGpu = true; }

                long vu = 0, vl = 0;
                for (int i = 0; i < _vramUse.Count; i++)
                    try { vu += (long)_vramUse[i].NextValue(); } catch { }
                for (int i = 0; i < _vramLimit.Count; i++)
                    try { vl = Math.Max(vl, (long)_vramLimit[i].NextValue()); } catch { }
                if (vu > 0 || _vramUse.Count > 0)
                {
                    s.VramUsed = vu;
                    s.VramTotal = vl > 0 ? vl : _vramFallback;
                    s.HasVram = true;
                }

                long gv = 0; bool hg = false;
                for (int i = 0; i < _gameVram.Count; i++)
                    try { gv += (long)_gameVram[i].NextValue(); hg = true; } catch { }
                if (hg) { s.GameVram = gv; s.HasGameVram = true; }

                Last = s;
                lock (_lk)
                {
                    _hist.Add(s);
                    if (_hist.Count > MaxPoints) _hist.RemoveRange(0, _hist.Count - MaxPoints);
                }

                // 引擎实例会随进程变化，隔一阵重建一次
                if ((DateTime.Now - _lastBuild).TotalSeconds > 20) BuildCounters(false);
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
            }
        }

        // ── 导出 ───────────────────────────────────────────────
        /// <summary>把采样写成 CSV，并在旁边生成一份人话摘要。返回 CSV 路径。</summary>
        public string ExportCsv(string dir, string tag, out string summaryPath)
        {
            summaryPath = null;
            List<PerfSample> h = History;
            if (h.Count == 0) return null;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);

            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string csv = Path.Combine(dir, "运行监测_" + tag + "_" + stamp + ".csv");
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("time,mem_pct,mem_used_mb,game_mem_mb,cpu_pct,game_cpu_pct,gpu_pct,vram_used_mb,vram_total_mb,game_vram_mb");
            for (int i = 0; i < h.Count; i++)
            {
                PerfSample s = h[i];
                sb.AppendLine(string.Join(",", new string[] {
                    s.T.ToString("HH:mm:ss"),
                    s.MemPct.ToString("0.0"),
                    (s.MemUsed/1048576).ToString(),
                    (s.GameMem/1048576).ToString(),
                    s.Cpu.ToString("0.0"),
                    s.GameCpu.ToString("0.0"),
                    s.Gpu.ToString("0.0"),
                    (s.VramUsed/1048576).ToString(),
                    (s.VramTotal/1048576).ToString(),
                    (s.GameVram/1048576).ToString()
                }));
            }
            File.WriteAllText(csv, sb.ToString(), new UTF8Encoding(false));

            // 摘要：峰值 + 末段均值 + 判定
            float maxCpu = 0, maxGpu = 0, maxMem = 0, maxGameCpu = 0;
            long maxGameMem = 0, maxVram = 0, maxGameVram = 0;
            for (int i = 0; i < h.Count; i++)
            {
                PerfSample s = h[i];
                maxCpu = Math.Max(maxCpu, s.Cpu);
                maxGpu = Math.Max(maxGpu, s.Gpu);
                maxMem = Math.Max(maxMem, s.MemPct);
                maxGameCpu = Math.Max(maxGameCpu, s.GameCpu);
                maxGameMem = Math.Max(maxGameMem, s.GameMem);
                maxVram = Math.Max(maxVram, s.VramUsed);
                maxGameVram = Math.Max(maxGameVram, s.GameVram);
            }
            int tail = Math.Min(30, h.Count);
            double tailMem = 0, tailVram = 0;
            for (int i = h.Count - tail; i < h.Count; i++) { tailMem += h[i].MemPct; tailVram += h[i].VramUsed; }
            tailMem /= tail; tailVram /= tail;

            StringBuilder t = new StringBuilder();
            t.AppendLine("ZOGOS 运行监测摘要    " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            t.AppendLine("采样点数：" + h.Count + "    时长：" + ((h[h.Count-1].T - h[0].T).TotalMinutes.ToString("0.0")) + " 分钟");
            t.AppendLine("");
            t.AppendLine("峰值：内存 " + maxMem.ToString("0") + "%   游戏内存 " + PerfSample.MB(maxGameMem)
                + "   CPU " + maxCpu.ToString("0") + "%   游戏 CPU " + maxGameCpu.ToString("0") + "%"
                + "   GPU " + maxGpu.ToString("0") + "%   显存 " + PerfSample.MB(maxVram)
                + "   游戏显存 " + PerfSample.MB(maxGameVram));
            t.AppendLine("末 30 秒平均：内存 " + tailMem.ToString("0") + "%   显存 " + PerfSample.MB((long)tailVram));
            t.AppendLine("");
            t.AppendLine("怎么看这份数据：");
            if (maxMem > 92) t.AppendLine("· 内存峰值超过 92%，可能是内存打满导致卡死/闪退，先减模组或加内存。");
            if (maxVram > 0 && maxVram > 0.92 * h[h.Count-1].VramTotal && h[h.Count-1].VramTotal > 0)
                t.AppendLine("· 显存接近上限，4K 材质包/高清贴图最容易撞，先关高清包。");
            if (maxGpu > 97) t.AppendLine("· GPU 长时间贴 100%，掉帧是显卡吃满，不是存档坏了。");
            if (maxCpu > 97) t.AppendLine("· CPU 长时间贴 100%，多是模组逻辑死循环或无上限刷怪。");
            if (maxMem <= 92 && maxGpu <= 97 && maxCpu <= 97)
                t.AppendLine("· 各项都没到顶，崩溃大概率不是性能问题，去看 Player.log 的异常栈。");

            summaryPath = Path.Combine(dir, "运行监测_" + tag + "_" + stamp + "_摘要.txt");
            File.WriteAllText(summaryPath, t.ToString(), new UTF8Encoding(false));
            return csv;
        }

        public void Dispose() { Stop(); }
    }
}
