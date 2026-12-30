using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace DeadSignalNative
{
    internal sealed class PerformanceProfiler : IDisposable
    {
        private static readonly string[] BenchmarkScenes = new[]
        {
            "Bunker - facility baseline",
            "Bunker - heavy zombie wave",
            "Colditz - courtyard baseline",
            "Split-screen - dual viewport",
            "Deathmatch - 12 bot pressure"
        };

        private static readonly string[] CsvSections = new[]
        {
            "input",
            "update_game",
            "update_player",
            "ai_deathmatch",
            "spawning",
            "pathfinding",
            "ai_tactics",
            "ai_zombies",
            "ai_horde_bots",
            "pickups",
            "physics_effects",
            "server_heartbeat",
            "network",
            "economy",
            "audio_voice",
            "pending_run",
            "update_split_second",
            "crowd_spatial",
            "dynamic_spatial",
            "render",
            "render_menu_backdrop",
            "render_split_left_view",
            "render_split_right_view",
            "render_split_p1_hud",
            "render_split_p2_hud",
            "render_split_full_map",
            "render_split_scoreboard",
            "render_split_map_capture_world",
            "render_split_map_reused_world",
            "drawimage_split_composite",
            "render_minimap",
            "render_full_map",
            "render_world",
            "render_smp_geometry",
            "render_smp_materials",
            "render_smp_details",
            "render_smp_actors",
            "render_floor_ceiling",
            "drawimage_floor",
            "render_castle",
            "drawimage_castle",
            "render_walls",
            "render_sprites",
            "drawimage_sprites",
            "render_weapon",
            "drawimage_weapon",
            "render_hud",
            "drawimage_hud",
            "render_menu",
            "drawimage_overlays",
            "paint_present",
            "gpu_frame_prepare",
            "gpu_texture_upload",
            "gpu_wall_pass",
            "gpu_floor_pass",
            "gpu_sprite_pass",
            "gpu_weapon_pass",
            "gpu_hud_pass",
            "gpu_menu_pass",
            "gpu_split_left_viewport",
            "gpu_split_right_viewport",
            "gpu_present",
            "gpu_cache_misses"
        };

        private readonly string buildName;
        private readonly string outputDir;
        private readonly Dictionary<string, SectionStats> totals = new Dictionary<string, SectionStats>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> currentFrameSections = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly IntervalSamples presentSamples = new IntervalSamples();
        private readonly IntervalSamples tickWorkSamples = new IntervalSamples();
        private readonly Func<long> timestamp;
        private readonly long timestampFrequency;
        private readonly Stopwatch uptime = Stopwatch.StartNew();
        private AsyncCsvSink csvSink;
        private string csvPath = "";
        private bool frameActive;
        private int sceneIndex;
        private int gc0Start;
        private int gc1Start;
        private int gc2Start;
        private int lastGc0;
        private int lastGc1;
        private int lastGc2;
        private long frameIndex;
        private double lastFrameMs;
        private double lastDtMs;
        private double lastManagedMb;
        private double pendingPaintMs;
        private long lastTickStart;
        private long lastPresent;
        private bool hasTickStart;
        private bool hasPresent;
        private long generatedSincePresent;
        private long successfulPresents;
        private long failedPresents;
        private long coalescedFrames;
        private long repeatedPresents;
        private double rawTickIntervalMs = double.NaN;
        private long stoppedDroppedRows;
        private string stoppedCaptureError = "";

        public PerformanceProfiler(string buildName) : this(buildName, Stopwatch.GetTimestamp, Stopwatch.Frequency)
        {
        }

        internal PerformanceProfiler(string buildName, Func<long> timestamp, long timestampFrequency)
        {
            this.timestamp = timestamp;
            this.timestampFrequency = timestampFrequency;
            this.buildName = string.IsNullOrWhiteSpace(buildName) ? "Client" : buildName.Trim();
            outputDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "diagnostics", "performance");
        }

        public bool Enabled { get; private set; }

        public bool CsvCapturing
        {
            get { return csvSink != null; }
        }

        public double PresentIntervalMs { get { return presentSamples.Last; } }
        public double RawTickIntervalMs { get { return rawTickIntervalMs; } }
        public double TickWorkMs { get { return lastFrameMs; } }
        public double PaintWorkMs { get; private set; }
        public double SimulationDtMs { get { return lastDtMs; } }
        public double PresentP95Ms { get { return presentSamples.Percentile(0.95); } }
        public double PresentP99Ms { get { return presentSamples.Percentile(0.99); } }
        public long SuccessfulPresents { get { return successfulPresents; } }
        public long FailedPresents { get { return failedPresents; } }
        public long CoalescedFrames { get { return coalescedFrames; } }
        public long RepeatedPresents { get { return repeatedPresents; } }
        public long CsvDroppedRows { get { return csvSink == null ? stoppedDroppedRows : csvSink.DroppedRows; } }
        public string CsvError { get { return csvSink == null ? stoppedCaptureError : csvSink.Error; } }
        public double PresentAgeMs { get { return hasPresent ? Milliseconds(timestamp() - lastPresent) : double.NaN; } }
        public double PresentedFps { get { return FpsForInterval(presentSamples.Last); } }
        public double AveragePresentedFps { get { return FpsForInterval(presentSamples.Average); } }

        private double FpsForInterval(double interval)
        {
            if (double.IsNaN(interval)) return double.NaN;
            double elapsed = Math.Max(interval, PresentAgeMs);
            return elapsed > 0 ? 1000.0 / elapsed : double.NaN;
        }

        public void RecordFrameGenerated()
        {
            if (Enabled || CsvCapturing) generatedSincePresent++;
        }

        // Call once after a complete paint/present, including its menu and overlay work.
        // This measures successful presentation returns, not GPU execution or scanout time.
        public void RecordPresent(bool success)
        {
            if (!Enabled && !CsvCapturing) return;
            if (!success) { failedPresents++; return; }
            long now = timestamp();
            if (hasPresent && now > lastPresent) presentSamples.Add(Milliseconds(now - lastPresent));
            lastPresent = now;
            hasPresent = true;
            successfulPresents++;
            if (generatedSincePresent > 1) coalescedFrames += generatedSincePresent - 1;
            if (generatedSincePresent == 0) repeatedPresents++;
            generatedSincePresent = 0;
        }

        private void ResetMeasurements()
        {
            hasTickStart = hasPresent = false;
            rawTickIntervalMs = double.NaN;
            generatedSincePresent = successfulPresents = failedPresents = coalescedFrames = repeatedPresents = 0;
            pendingPaintMs = 0;
            PaintWorkMs = lastFrameMs = lastDtMs = 0;
            frameIndex = 0;
            presentSamples.Clear();
            tickWorkSamples.Clear();
            totals.Clear();
            currentFrameSections.Clear();
        }

        public string CurrentScene
        {
            get { return BenchmarkScenes[Math.Max(0, Math.Min(BenchmarkScenes.Length - 1, sceneIndex))]; }
        }

        public string CsvPath
        {
            get { return csvPath; }
        }

        public string ToggleOverlay()
        {
            Enabled = !Enabled;
            if (Enabled && !CsvCapturing) ResetMeasurements();
            return Enabled ? "Performance overlay on" : "Performance overlay off";
        }

        public string CycleBenchmarkScene()
        {
            sceneIndex = (sceneIndex + 1) % BenchmarkScenes.Length;
            return "Benchmark scene: " + CurrentScene;
        }

        public string ToggleCsvCapture(string mapId, string mode)
        {
            if (csvSink != null)
            {
                string ended = csvPath;
                StopCsvCapture();
                return string.IsNullOrEmpty(CsvError) ? "Performance CSV saved: " + ended + " (dropped rows: " + CsvDroppedRows + ")" : "Performance CSV failed: " + CsvError;
            }
            StartCsvCapture(mapId, mode);
            return "Performance CSV recording: " + Path.GetFileName(csvPath);
        }

        public long BeginFrame(double dtSeconds)
        {
            return BeginFrame(dtSeconds, double.NaN);
        }

        public long BeginFrame(double dtSeconds, double rawDtSeconds)
        {
            frameActive = Enabled || csvSink != null;
            if (!frameActive) return 0L;
            long now = timestamp();
            rawTickIntervalMs = !double.IsNaN(rawDtSeconds) && !double.IsInfinity(rawDtSeconds) && rawDtSeconds >= 0
                ? rawDtSeconds * 1000.0 : hasTickStart ? Milliseconds(now - lastTickStart) : double.NaN;
            lastTickStart = now;
            hasTickStart = true;
            currentFrameSections.Clear();
            if (pendingPaintMs > 0.0)
            {
                AddSectionMs("paint_present", pendingPaintMs);
                pendingPaintMs = 0.0;
            }
            lastDtMs = Math.Max(0.0, dtSeconds * 1000.0);
            gc0Start = GC.CollectionCount(0);
            gc1Start = GC.CollectionCount(1);
            gc2Start = GC.CollectionCount(2);
            return now;
        }

        public long BeginSection(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0L;
            if (!frameActive && (!string.Equals(name, "paint_present", StringComparison.OrdinalIgnoreCase) || (!Enabled && csvSink == null))) return 0L;
            return timestamp();
        }

        public void EndSection(string name, long started)
        {
            if (started == 0L || string.IsNullOrEmpty(name)) return;
            double ms = ElapsedMs(started);
            if (string.Equals(name, "paint_present", StringComparison.OrdinalIgnoreCase)) PaintWorkMs = ms;
            if (!frameActive && string.Equals(name, "paint_present", StringComparison.OrdinalIgnoreCase))
            {
                pendingPaintMs += ms;
                return;
            }
            if (!frameActive) return;
            AddSectionMs(name, ms);
        }

        private void AddSectionMs(string name, double ms)
        {
            SectionStats stats;
            if (!totals.TryGetValue(name, out stats))
            {
                stats = new SectionStats();
                totals[name] = stats;
            }
            stats.Add(ms);
            double current;
            currentFrameSections.TryGetValue(name, out current);
            currentFrameSections[name] = current + ms;
        }

        public void EndFrame(
            long started,
            string mapId,
            string mode,
            bool active,
            bool splitScreen,
            int zombies,
            int deathmatchBots,
            int hordeBots,
            int pickups,
            int corpses,
            int effects,
            int renderWidth,
            int renderHeight)
        {
            if (!frameActive || started == 0L) return;
            lastFrameMs = ElapsedMs(started);
            lastGc0 = Math.Max(0, GC.CollectionCount(0) - gc0Start);
            lastGc1 = Math.Max(0, GC.CollectionCount(1) - gc1Start);
            lastGc2 = Math.Max(0, GC.CollectionCount(2) - gc2Start);
            lastManagedMb = GC.GetTotalMemory(false) / (1024.0 * 1024.0);
            tickWorkSamples.Add(lastFrameMs);
            frameIndex++;
            if (csvSink != null)
            {
                WriteCsvRow(mapId, mode, active, splitScreen, zombies, deathmatchBots, hordeBots, pickups, corpses, effects, renderWidth, renderHeight);
            }
            frameActive = false;
        }

        public void DrawOverlay(Graphics g, Rectangle bounds)
        {
            if (!Enabled || g == null || bounds.Width <= 0 || bounds.Height <= 0) return;
            double fps = PresentedFps;
            double avgFps = AveragePresentedFps;
            double p95 = PresentP95Ms;
            double p99 = PresentP99Ms;
            List<KeyValuePair<string, double>> top = TopCurrentSections(8);
            int lineCount = 8 + top.Count;
            int width = Math.Min(bounds.Width, 470);
            int height = Math.Min(bounds.Height, 28 + lineCount * 17);
            Rectangle panel = new Rectangle(bounds.X, bounds.Y, width, height);

            using (SolidBrush bg = new SolidBrush(Color.FromArgb(218, 7, 8, 9)))
            using (Pen border = new Pen(Color.FromArgb(190, 247, 211, 106), 1f))
            using (Font title = new Font("Consolas", 9.5f, FontStyle.Bold))
            using (Font font = new Font("Consolas", 8.3f, FontStyle.Regular))
            using (SolidBrush gold = new SolidBrush(Color.FromArgb(247, 211, 106)))
            using (SolidBrush text = new SolidBrush(Color.FromArgb(232, 226, 208)))
            using (SolidBrush dim = new SolidBrush(Color.FromArgb(164, 154, 134)))
            {
                g.FillRectangle(bg, panel);
                g.DrawRectangle(border, panel);
                int x = panel.X + 9;
                int y = panel.Y + 7;
                g.DrawString("PERFORMANCE BASELINE  F8 overlay  Shift+F8 CSV  Ctrl+F8 scene", title, gold, x, y);
                y += 19;
                g.DrawString("Present FPS " + Metric(fps, "0.0") + " avg " + Metric(avgFps, "0.0") +
                    " p95 " + Metric(p95, "0.00") + " p99 " + Metric(p99, "0.00") + "ms", font, text, x, y);
                y += 17;
                g.DrawString("Tick work " + Metric(lastFrameMs, "0.00") + "ms raw " + Metric(rawTickIntervalMs, "0.00") +
                    "ms sim dt " + Metric(lastDtMs, "0.00") + "ms", font, text, x, y);
                y += 17;
                g.DrawString("Managed " + lastManagedMb.ToString("0.0", CultureInfo.InvariantCulture) +
                    "MB  GC " + lastGc0 + "/" + lastGc1 + "/" + lastGc2, font, text, x, y);
                y += 17;
                g.DrawString("Scene: " + CurrentScene, font, dim, x, y);
                y += 17;
                g.DrawString(!string.IsNullOrEmpty(CsvError) ? "CSV error: " + CsvError : CsvCapturing ? "CSV recording; dropped rows " + CsvDroppedRows : "CSV: off", font, CsvCapturing ? gold : dim, x, y);
                y += 20;
                g.DrawString("Top frame costs:", font, gold, x, y);
                y += 17;
                for (int i = 0; i < top.Count; i++)
                {
                    KeyValuePair<string, double> item = top[i];
                    g.DrawString((i + 1).ToString(CultureInfo.InvariantCulture) + ". " + item.Key.PadRight(22) + item.Value.ToString("0.00", CultureInfo.InvariantCulture) + "ms", font, text, x, y);
                    y += 17;
                }
            }
        }

        public void Dispose()
        {
            StopCsvCapture();
        }

        private void StartCsvCapture(string mapId, string mode)
        {
            Directory.CreateDirectory(outputDir);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string cleanMap = CleanFilePart(mapId);
            string cleanMode = CleanFilePart(mode);
            csvPath = Path.Combine(outputDir, "perf_" + buildName.ToLowerInvariant() + "_" + cleanMap + "_" + cleanMode + "_" + stamp + ".csv");
            csvSink = new AsyncCsvSink(new StreamWriter(csvPath, false, Encoding.UTF8));
            stoppedDroppedRows = 0;
            stoppedCaptureError = "";
            ResetMeasurements();
            WriteCsvHeader();
        }

        private void StopCsvCapture()
        {
            if (csvSink == null) return;
            csvSink.Dispose();
            stoppedDroppedRows = csvSink.DroppedRows;
            stoppedCaptureError = csvSink.Error;
            csvSink = null;
        }

        private void WriteCsvHeader()
        {
            StringBuilder row = new StringBuilder();
            row.Append("utc,build,map,mode,scene,active,split,zombies,deathmatch_bots,horde_bots,pickups,corpses,effects,render_width,render_height,tick_index,uptime_seconds,simulation_dt_ms,tick_work_ms,present_fps,avg_present_fps,present_p95_ms,present_p99_ms,gc0,gc1,gc2,managed_mb,raw_tick_interval_ms,present_interval_ms,present_age_ms,tick_work_p95_ms,tick_work_p99_ms,successful_presents,failed_presents,coalesced_frames,repeated_presents,csv_dropped_rows");
            row.Append(",paint_work_ms");
            for (int i = 0; i < CsvSections.Length; i++)
            {
                row.Append(',');
                row.Append(CsvSections[i]);
                row.Append("_ms");
            }
            csvSink.TryEnqueue(row.ToString());
        }

        private void WriteCsvRow(string mapId, string mode, bool active, bool splitScreen, int zombies, int deathmatchBots, int hordeBots, int pickups, int corpses, int effects, int renderWidth, int renderHeight)
        {
            double fps = PresentedFps;
            double avgFps = AveragePresentedFps;
            StringBuilder row = new StringBuilder(512);
            AppendCsv(row, DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            AppendCsv(row, buildName);
            AppendCsv(row, mapId);
            AppendCsv(row, mode);
            AppendCsv(row, CurrentScene);
            AppendCsv(row, active ? "1" : "0");
            AppendCsv(row, splitScreen ? "1" : "0");
            AppendCsv(row, zombies.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, deathmatchBots.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, hordeBots.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, pickups.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, corpses.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, effects.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, renderWidth.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, renderHeight.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, frameIndex.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, uptime.Elapsed.TotalSeconds.ToString("0.000", CultureInfo.InvariantCulture));
            AppendCsv(row, lastDtMs.ToString("0.000", CultureInfo.InvariantCulture));
            AppendCsv(row, lastFrameMs.ToString("0.000", CultureInfo.InvariantCulture));
            AppendCsv(row, CsvMetric(fps));
            AppendCsv(row, CsvMetric(avgFps));
            AppendCsv(row, CsvMetric(PresentP95Ms));
            AppendCsv(row, CsvMetric(PresentP99Ms));
            AppendCsv(row, lastGc0.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, lastGc1.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, lastGc2.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, lastManagedMb.ToString("0.000", CultureInfo.InvariantCulture));
            AppendCsv(row, CsvMetric(rawTickIntervalMs));
            AppendCsv(row, CsvMetric(PresentIntervalMs));
            AppendCsv(row, CsvMetric(PresentAgeMs));
            AppendCsv(row, CsvMetric(tickWorkSamples.Percentile(0.95)));
            AppendCsv(row, CsvMetric(tickWorkSamples.Percentile(0.99)));
            AppendCsv(row, successfulPresents.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, failedPresents.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, coalescedFrames.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, repeatedPresents.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, CsvDroppedRows.ToString(CultureInfo.InvariantCulture));
            AppendCsv(row, CsvMetric(PaintWorkMs));
            for (int i = 0; i < CsvSections.Length; i++)
            {
                double ms;
                currentFrameSections.TryGetValue(CsvSections[i], out ms);
                AppendCsv(row, ms.ToString("0.000", CultureInfo.InvariantCulture));
            }
            csvSink.TryEnqueue(row.ToString());
        }

        private static void AppendCsv(StringBuilder row, string value)
        {
            if (row.Length > 0) row.Append(',');
            value = value ?? "";
            bool quote = value.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0;
            if (!quote)
            {
                row.Append(value);
                return;
            }
            row.Append('"');
            row.Append(value.Replace("\"", "\"\""));
            row.Append('"');
        }

        private static string Metric(double value, string format)
        {
            return double.IsNaN(value) ? "n/a" : value.ToString(format, CultureInfo.InvariantCulture);
        }

        private static string CsvMetric(double value)
        {
            return double.IsNaN(value) ? "" : value.ToString("0.000", CultureInfo.InvariantCulture);
        }

        private sealed class IntervalSamples
        {
            private readonly double[] samples = new double[720];
            private readonly double[] sorted = new double[720];
            private int cursor, count;
            private bool dirty;
            private double total;
            internal double Last { get; private set; }
            internal IntervalSamples() { Clear(); }
            internal double Average { get { return count == 0 ? double.NaN : total / count; } }
            internal void Clear() { cursor = count = 0; total = 0; Last = double.NaN; dirty = true; }
            internal void Add(double value)
            {
                if (count == samples.Length) total -= samples[cursor]; else count++;
                samples[cursor] = Last = value;
                total += value;
                cursor = (cursor + 1) % samples.Length;
                dirty = true;
            }
            internal double Percentile(double percentile)
            {
                if (count == 0) return double.NaN;
                if (dirty) { Array.Copy(samples, sorted, count); Array.Sort(sorted, 0, count); dirty = false; }
                int index = (int)Math.Ceiling(Clamp(percentile, 0, 1) * count) - 1;
                return sorted[Math.Max(0, Math.Min(count - 1, index))];
            }
        }

        private List<KeyValuePair<string, double>> TopCurrentSections(int limit)
        {
            List<KeyValuePair<string, double>> items = new List<KeyValuePair<string, double>>(currentFrameSections);
            items.Sort(delegate(KeyValuePair<string, double> a, KeyValuePair<string, double> b)
            {
                return b.Value.CompareTo(a.Value);
            });
            if (items.Count > limit) items.RemoveRange(limit, items.Count - limit);
            return items;
        }

        private double ElapsedMs(long started)
        {
            return Milliseconds(timestamp() - started);
        }

        private double Milliseconds(long ticks) { return ticks * 1000.0 / timestampFrequency; }

        private static double Clamp(double value, double min, double max)
        {
            if (value < min) return min;
            if (value > max) return max;
            return value;
        }

        private static string CleanFilePart(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "unknown";
            StringBuilder builder = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_') builder.Append(c);
                else if (char.IsWhiteSpace(c)) builder.Append('_');
            }
            return builder.Length == 0 ? "unknown" : builder.ToString();
        }

        internal sealed class AsyncCsvSink : IDisposable
        {
            private readonly object gate = new object();
            private readonly Queue<string> rows = new Queue<string>();
            private readonly AutoResetEvent ready = new AutoResetEvent(false);
            private readonly TextWriter writer;
            private readonly Thread worker;
            private readonly int capacity;
            private bool stopping;
            private long droppedRows;
            private string error = "";

            internal AsyncCsvSink(TextWriter writer, int capacity = 2048)
            {
                if (writer == null) throw new ArgumentNullException("writer");
                if (capacity <= 0) throw new ArgumentOutOfRangeException("capacity");
                this.writer = writer;
                this.capacity = capacity;
                worker = new Thread(WriteLoop) { IsBackground = true, Name = "Performance CSV" };
                worker.Start();
            }

            internal long DroppedRows { get { lock (gate) return droppedRows; } }
            internal string Error { get { lock (gate) return error; } }

            internal bool TryEnqueue(string row)
            {
                lock (gate)
                {
                    if (stopping || error.Length != 0 || rows.Count >= capacity) { droppedRows++; return false; }
                    rows.Enqueue(row);
                    ready.Set();
                    return true;
                }
            }

            private void WriteLoop()
            {
                bool writingRow = false;
                try
                {
                    int sinceFlush = 0;
                    while (true)
                    {
                        string row = null;
                        lock (gate)
                        {
                            if (rows.Count != 0) row = rows.Dequeue();
                            else if (stopping) break;
                        }
                        // Never hold the producer lock across any disk operation.
                        if (row == null)
                        {
                            writer.Flush();
                            ready.WaitOne(1000);
                            sinceFlush = 0;
                        }
                        else
                        {
                            writingRow = true;
                            writer.WriteLine(row);
                            writingRow = false;
                            if (++sinceFlush >= 90) { writer.Flush(); sinceFlush = 0; }
                        }
                    }
                    writer.Flush();
                }
                catch (Exception ex)
                {
                    lock (gate) { error = ex.Message; droppedRows += rows.Count + (writingRow ? 1 : 0); rows.Clear(); }
                }
                finally
                {
                    try { writer.Dispose(); }
                    catch (Exception ex) { lock (gate) if (error.Length == 0) error = ex.Message; }
                }
            }

            public void Dispose()
            {
                lock (gate)
                {
                    if (stopping) return;
                    stopping = true;
                    ready.Set();
                }
                // Only explicit capture stop / application shutdown waits for disk.
                worker.Join();
                ready.Dispose();
            }
        }

        private sealed class SectionStats
        {
            public double Total;
            public double Last;
            public double Max;
            public int Count;

            public void Add(double ms)
            {
                Last = ms;
                Total += ms;
                Count++;
                if (ms > Max) Max = ms;
            }
        }
    }
}
