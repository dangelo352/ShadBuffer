#if CLIP_EXPORT_TESTS
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Drawing;
using System.Windows.Forms;
using System.Security.Cryptography;
using System.Threading;
using ShadBuffer;

internal static class ClipExportTests
{
    private static int checks;
    private static string root;
    private static string source;
    private static string output;

    [STAThread]
    private static int Main(string[] args)
    {
        // A controlled child process tests errors, destination races and active cancellation.
        if (args.Length > 0 && args[0] == "-hide_banner") return FakeFfmpeg(args);
        if (args.Length == 3 && args[0] == "--dialog-preview")
        {
            var assembly = Assembly.Load(File.ReadAllBytes(Path.GetFullPath(args[1])));
            using (var dialog = (Form)Activator.CreateInstance(assembly.GetType("ShadBuffer.ClipExportDialog"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Example gameplay clip.mp4"), TimeSpan.FromSeconds(125.5), TimeSpan.FromSeconds(30)))
            {
                dialog.Show();
                Application.DoEvents();
                var explanation = Descendants(dialog).OfType<Label>().First(label => label.Text.StartsWith("Fast stream copy"));
                Check(TextRenderer.MeasureText(explanation.Text, explanation.Font, new Size(explanation.Width, int.MaxValue), TextFormatFlags.WordBreak).Height <= explanation.Height,
                    "keyframe and ffmpeg directions fit without clipping");
                using (var bitmap = new Bitmap(dialog.Width, dialog.Height))
                { dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size)); bitmap.Save(Path.GetFullPath(args[2])); }
                dialog.Close();
            }
            Console.WriteLine("Dialog rendered without starting the recorder or loading user settings.");
            return 0;
        }
        root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ShadBuffer-export-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        source = Path.Combine(root, "original with spaces.mp4");
        output = Path.Combine(root, "new copy.mp4");
        try
        {
            File.WriteAllText(source, "source sentinel");
            Reject(() => ClipExport.Validate(source, source, 0, 1, 5), "original");
            Reject(() => ClipExport.Validate(source, output, -1, 1, 5), "negative start");
            Reject(() => ClipExport.Validate(source, output, 2, 2, 5), "empty range");
            Reject(() => ClipExport.Validate(source, output, 3, 2, 5), "reversed range");
            Reject(() => ClipExport.Validate(source, output, double.NaN, 2, 5), "NaN");
            Reject(() => ClipExport.Validate(source, output, 0, double.PositiveInfinity, 5), "infinite end");
            Reject(() => ClipExport.Validate(source, output, 0, 6, 5), "past duration");
            Reject(() => ClipExport.Validate(source, output + ".mkv", 0, 1, 5), "container change");
            Reject(() => ClipExport.Validate(source, Path.Combine(root, "absent", "copy.mp4"), 0, 1, 5), "missing directory");
            Reject(() => ClipExport.Validate(source + ".missing", output, 0, 1, 5), "missing source");
            ClipExport.Validate(source, output, 0.1, 1.5, 5);
            Check(true, "valid fractional range");
            ClipExport.Validate(source, output, 0, 10, 0);
            Check(true, "unknown duration accepts explicit end");
            Reject(() => Run(Path.Combine(root, "missing-ffmpeg.exe"), CancellationToken.None), "missing ffmpeg");
            using (var preCancelled = new CancellationTokenSource())
            {
                preCancelled.Cancel();
                try { Run(Assembly.GetExecutingAssembly().Location, preCancelled.Token); throw new Exception("Expected pre-cancellation"); }
                catch (OperationCanceledException) { Check(!File.Exists(output), "pre-cancellation cannot publish"); }
                NoStages();
            }
            string unique = ClipExport.UniqueOutput(source);
            File.WriteAllText(unique, "existing trim");
            Check(ClipExport.UniqueOutput(source) != unique, "unique name avoids existing copy");
            Reject(() => ClipExport.Validate(source, unique, 0, 1, 5), "existing destination");
            Check(File.ReadAllText(unique) == "existing trim", "existing output preserved");
            Check(ClipExport.Quote("a b\\") == "\"a b\\\\\"", "trailing slash quoting");
            Check(ClipExport.Quote("a\"b") == "\"a\\\"b\"", "embedded quote escaping");

            string self = Assembly.GetExecutingAssembly().Location;
            Environment.SetEnvironmentVariable("CLIP_EXPORT_FAKE", "failure");
            Reject(() => Run(self, CancellationToken.None), "ffmpeg nonzero exit");
            Check(!File.Exists(output), "failed export not published");
            NoStages();
            Environment.SetEnvironmentVariable("CLIP_EXPORT_FAKE", "empty");
            Reject(() => Run(self, CancellationToken.None), "empty success rejected");
            NoStages();
            Environment.SetEnvironmentVariable("CLIP_EXPORT_FAKE", "race");
            Environment.SetEnvironmentVariable("CLIP_EXPORT_RACE", output);
            Reject(() => Run(self, CancellationToken.None), "destination race");
            Check(File.ReadAllText(output) == "concurrent file", "concurrent destination preserved");
            File.Delete(output);
            NoStages();
            Environment.SetEnvironmentVariable("CLIP_EXPORT_FAKE", "slow");
            using (var cancel = new CancellationTokenSource())
            {
                var task = ClipExport.ExportAsync(self, source, output, 0, 1, 5, null, cancel.Token);
                string marker = Path.Combine(root, "child-started");
                var timer = Stopwatch.StartNew();
                while (!File.Exists(marker) && !task.IsCompleted && timer.ElapsedMilliseconds < 5000) Thread.Sleep(20);
                Check(File.Exists(marker), "child running before cancellation");
                cancel.Cancel();
                try { task.GetAwaiter().GetResult(); throw new Exception("Expected cancellation"); }
                catch (OperationCanceledException) { Check(true, "active child cancelled"); }
            }
            Check(!File.Exists(output), "cancelled export not published");
            NoStages();
            Check(File.ReadAllText(source) == "source sentinel", "source untouched through failures and cancellation");
            Environment.SetEnvironmentVariable("CLIP_EXPORT_FAKE", null);

            string ffmpeg = ClipExport.FindFfmpeg();
            if (string.IsNullOrEmpty(ffmpeg)) throw new Exception("Real integration test requires ffmpeg on PATH.");
            File.Delete(source); // Our synthetic fixture only.
            using (var p = Process.Start(new ProcessStartInfo(ffmpeg,
                "-hide_banner -loglevel error -nostdin -n -f lavfi -i testsrc=size=160x90:rate=20 -f lavfi -i sine=frequency=440 -t 4 -c:v mpeg4 -g 20 -c:a aac " + ClipExport.Quote(source))
                { UseShellExecute = false, CreateNoWindow = true }))
            { p.WaitForExit(); Check(p.ExitCode == 0, "generated synthetic video/audio fixture"); }
            string hash = Hash(source);
            Run(ffmpeg, CancellationToken.None);
            Check(File.Exists(output) && new FileInfo(output).Length > 0, "real ffmpeg fractional trim published");
            Check(Hash(source) == hash, "real export source SHA256 unchanged");
            using (var p = Process.Start(new ProcessStartInfo(ffmpeg, "-hide_banner -loglevel error -nostdin -i " + ClipExport.Quote(output) + " -f null -")
                { UseShellExecute = false, CreateNoWindow = true }))
            { p.WaitForExit(); Check(p.ExitCode == 0, "exported copy decodes"); }
            NoStages();
            Console.WriteLine("PASS: " + checks + " export checks (including real ffmpeg, cancellation and no-overwrite race).");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            Environment.SetEnvironmentVariable("CLIP_EXPORT_FAKE", null);
            Environment.SetEnvironmentVariable("CLIP_EXPORT_RACE", null);
            Directory.Delete(root, true);
        }
    }

    private static void Run(string exe, CancellationToken token) => ClipExport.ExportAsync(exe, source, output, 0.5, 2.5, 4, null, token).GetAwaiter().GetResult();
    private static System.Collections.Generic.IEnumerable<Control> Descendants(Control control)
    {
        foreach (Control child in control.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }
    private static void NoStages() => Check(!Directory.GetFiles(root, ".shadbuffer-export-*").Any(), "staging cleanup");
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); checks++; }
    private static void Reject(Action action, string message)
    {
        try { action(); } catch (ArgumentException) { checks++; return; } catch (IOException) { checks++; return; }
        throw new Exception("Expected rejection: " + message);
    }
    private static string Hash(string path) { using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path))); }
    private static int FakeFfmpeg(string[] args)
    {
        string stage = args[args.Length - 1];
        string mode = Environment.GetEnvironmentVariable("CLIP_EXPORT_FAKE");
        if (mode == "empty") return 0;
        File.WriteAllText(stage, "partial export");
        if (mode == "failure") { Console.Error.WriteLine("controlled failure"); return 3; }
        if (mode == "race") { File.WriteAllText(Environment.GetEnvironmentVariable("CLIP_EXPORT_RACE"), "concurrent file"); return 0; }
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(stage), "child-started"), "ready");
        Thread.Sleep(10000);
        return 0;
    }
}
#endif
