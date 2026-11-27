using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ShadBuffer
{
    // No settings, downloads or source writes. Only our private staging file may be replaced.
    public static class ClipExport
    {
        public static string FindFfmpeg()
        {
            foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                try
                {
                    string path = Path.Combine(entry.Trim().Trim('"'), "ffmpeg.exe");
                    if (File.Exists(path)) return Path.GetFullPath(path);
                }
                catch (Exception e) when (e is ArgumentException || e is IOException || e is NotSupportedException) { }
            }
            return "";
        }

        public static string UniqueOutput(string source)
        {
            string stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(source)), Path.GetFileNameWithoutExtension(source) + "-trim");
            string extension = Path.GetExtension(source);
            string candidate = stem + extension;
            for (int i = 2; File.Exists(candidate) || Directory.Exists(candidate); i++) candidate = stem + "-" + i + extension;
            return candidate;
        }

        public static void Validate(string source, string output, double start, double end, double duration)
        {
            if (!File.Exists(source)) throw new ArgumentException("The source clip is missing.");
            if (double.IsNaN(start) || double.IsInfinity(start) || double.IsNaN(end) || double.IsInfinity(end)
                || start < 0 || end <= start) throw new ArgumentException("End must be after start; start must be zero or later.");
            if (duration > 0 && end > duration + 0.001) throw new ArgumentException("End exceeds the clip duration.");
            string target = Path.GetFullPath(output);
            if (string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose a new copy, never the original clip.");
            if (File.Exists(target) || Directory.Exists(target)) throw new ArgumentException("Output already exists. Choose a new filename.");
            if (!Directory.Exists(Path.GetDirectoryName(target))) throw new ArgumentException("Choose an existing output folder.");
            if (!string.Equals(Path.GetExtension(source), Path.GetExtension(target), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Keep the original extension for stream-copy export.");
        }

        // Windows command-line quoting, including trailing backslashes. No shell is involved.
        public static string Quote(string value)
        {
            var result = new StringBuilder("\"");
            int slashes = 0;
            foreach (char c in value)
            {
                if (c == '\\') { slashes++; continue; }
                result.Append('\\', c == '"' ? slashes * 2 + 1 : slashes);
                result.Append(c);
                slashes = 0;
            }
            return result.Append('\\', slashes * 2).Append('"').ToString();
        }

        public static string Arguments(string source, string stage, double start, double end)
        {
            return "-hide_banner -nostdin -loglevel error -y -ss " + start.ToString("0.######", CultureInfo.InvariantCulture)
                + " -i " + Quote(source) + " -t " + (end - start).ToString("0.######", CultureInfo.InvariantCulture)
                + " -map 0:v? -map 0:a? -c copy -avoid_negative_ts make_zero -progress pipe:1 -nostats " + Quote(stage);
        }

        public static Task ExportAsync(string executable, string source, string output, double start, double end,
            double duration, IProgress<int> progress, CancellationToken cancellation)
        {
            return Task.Run(() =>
            {
                Validate(source, output, start, end, duration);
                if (!File.Exists(executable)) throw new ArgumentException("Select ffmpeg.exe or add ffmpeg to PATH.");
                output = Path.GetFullPath(output);
                string stage = Path.Combine(Path.GetDirectoryName(output), ".shadbuffer-export-" + Guid.NewGuid().ToString("N") + Path.GetExtension(output));
                using (new FileStream(stage, FileMode.CreateNew, FileAccess.Write)) { }
                try
                {
                    cancellation.ThrowIfCancellationRequested();
                    using (var process = new Process { StartInfo = new ProcessStartInfo(executable, Arguments(source, stage, start, end))
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true } })
                    {
                        var error = new StringBuilder();
                        process.OutputDataReceived += (_, e) =>
                        {
                            const string prefix = "out_time_us=";
                            long micros;
                            if (e.Data != null && e.Data.StartsWith(prefix, StringComparison.Ordinal)
                                && long.TryParse(e.Data.Substring(prefix.Length), out micros))
                                progress?.Report((int)Math.Max(0, Math.Min(99, micros / 1000000.0 / (end - start) * 100)));
                        };
                        process.ErrorDataReceived += (_, e) => { if (e.Data != null && error.Length < 6000) error.AppendLine(e.Data); };
                        process.Start();
                        using (cancellation.Register(() => StopProcessTree(process)))
                        {
                            process.BeginOutputReadLine();
                            process.BeginErrorReadLine();
                            process.WaitForExit();
                        }
                        cancellation.ThrowIfCancellationRequested();
                        if (process.ExitCode != 0) throw new IOException("ffmpeg export failed. " + error);
                    }
                    if (new FileInfo(stage).Length == 0) throw new IOException("ffmpeg produced an empty file.");
                    cancellation.ThrowIfCancellationRequested();
                    File.Move(stage, output); // Atomic same-directory publication; fails if another file appeared.
                    progress?.Report(100);
                }
                finally { if (File.Exists(stage)) File.Delete(stage); }
            });
        }

        private static void StopProcessTree(Process process)
        {
            try
            {
                if (process.HasExited) return;
                // PATH can resolve to a launcher shim. Kill its ffmpeg child as well.
                using (var stop = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                    "/PID " + process.Id.ToString(CultureInfo.InvariantCulture) + " /T /F")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
                {
                    stop.BeginOutputReadLine();
                    stop.BeginErrorReadLine();
                    stop.WaitForExit(5000);
                }
                if (!process.HasExited) process.Kill();
            }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { try { process.Kill(); } catch (InvalidOperationException) { } catch (System.ComponentModel.Win32Exception) { } }
        }
    }
}
