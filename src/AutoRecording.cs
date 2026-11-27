using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace ShadBuffer
{
    public enum AutoRecordingAction { None, Start, Stop }

    // Pure policy kept separate from capture so lifecycle edge cases can be tested without a game.
    public sealed class AutoRecordingPolicy
    {
        public bool OwnsRecording { get; private set; }
        public bool Suppressed { get; private set; }

        public void ManualOverride() { OwnsRecording = false; Suppressed = true; }
        public void Started() { OwnsRecording = true; }
        public void Stopped() { OwnsRecording = false; }

        public AutoRecordingAction Decide(bool enabled, bool gameRunning, bool recording)
        {
            if (!gameRunning) Suppressed = false;
            if (!enabled || !gameRunning)
            {
                bool stop = OwnsRecording && recording;
                OwnsRecording = false;
                return stop ? AutoRecordingAction.Stop : AutoRecordingAction.None;
            }
            if (OwnsRecording && !recording) { OwnsRecording = false; Suppressed = true; }
            return !recording && !Suppressed ? AutoRecordingAction.Start : AutoRecordingAction.None;
        }

        public static string[] ProcessNames(string list)
        {
            return (list ?? "").Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => Path.GetFileNameWithoutExtension(value.Trim()))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

    public sealed class AutoRecordingController
    {
        private readonly Context ctx;
        private readonly AutoRecordingPolicy policy = new AutoRecordingPolicy();
        private readonly object gate = new object();
        private int busy;
        private DateTime nextCheck;

        public AutoRecordingController(Context ctx) { this.ctx = ctx; }
        public void ManualOverride() { lock (gate) policy.ManualOverride(); }

        public void Tick()
        {
            if (ctx.IsPreview || DateTime.UtcNow < nextCheck || Interlocked.Exchange(ref busy, 1) != 0) return;
            nextCheck = DateTime.UtcNow.AddSeconds(5);
            Task.Run(() =>
            {
                try
                {
                    Settings settings = Settings.Load(ctx);
                    bool running = false;
                    if (settings.AutoRecordGames)
                    {
                        foreach (string name in AutoRecordingPolicy.ProcessNames(settings.AutoRecordExecutables))
                        {
                            Process[] processes = Process.GetProcessesByName(name);
                            running |= processes.Length > 0;
                            foreach (Process process in processes) process.Dispose();
                        }
                    }
                    lock (gate)
                    {
                        ObsStatus status = ObsControl.ReadStatus(ctx);
                        AutoRecordingAction action = policy.Decide(settings.AutoRecordGames, running, status.Recording);
                        if (action == AutoRecordingAction.Start)
                        {
                            ObsControl.SetRecording(ctx, true);
                            policy.Started();
                            ctx.Log("Auto-record rule started recording.");
                        }
                        else if (action == AutoRecordingAction.Stop)
                        {
                            ObsControl.SetRecording(ctx, false);
                            policy.Stopped();
                            ctx.Log("Auto-record rule stopped its recording.");
                        }
                    }
                }
                catch (Exception e) { ctx.Log("Auto-record rule: " + e.Message); }
                finally { Interlocked.Exchange(ref busy, 0); }
            });
        }
    }
}
