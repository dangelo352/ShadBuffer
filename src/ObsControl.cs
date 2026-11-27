using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace ShadBuffer
{
    public sealed class ObsStatus
    {
        public bool ObsRunning { get; set; }
        public bool ScriptRunning { get; set; }
        public bool Replay { get; set; }
        public bool Recording { get; set; }
        public DateTime? RecordingSinceUtc { get; set; }
        public bool? Mic { get; set; }
        public string Game { get; set; }
        // Health describes backend observability, not frame quality or encoder performance.
        public string Health { get; set; } = "offline";
        public DateTime? HeartbeatUtc { get; set; }
        public int ProtocolVersion { get; set; }
        public int BackendProcessId { get; set; }
        public bool? GameHooked { get; set; }
        public bool? DesktopFallback { get; set; }
        public string Profile { get; set; }
        public string SceneCollection { get; set; }
    }

    // the lua script picks these commands up from a file, so a non admin app can drive an admin obs
    public static class ObsControl
    {
        public const string Start = "start";
        public const string Stop = "stop";
        public const string Save = "save";
        public const string Quit = "quit";
        public const string RecordStart = "recordstart";
        public const string RecordStop = "recordstop";
        public const string Screenshot = "screenshot";
        public const string MicOn = "micon";
        public const string MicOff = "micoff";

        private const int AckTimeoutMs = 2500;
        private const int ObsExitTimeoutMs = 20000;
        private const int ScriptWaitMs = 30000;
        private const string OtherProfile = "OBS is open on a different profile, so ShadBuffer can't control it.";

        private const int StatusMaxAgeSeconds = 5;

        public static ObsStatus ReadStatus(Context ctx)
        {
            bool running = Obs.IsRunning(ctx);
            if (!running) return new ObsStatus();
            try
            {
                DateTime written = File.GetLastWriteTimeUtc(ctx.StatusPath);
                string text = ReadShared(ctx.StatusPath);
                var status = ParseStatus(text, DateTime.UtcNow, written, null);
                DateTime? started = status.BackendProcessId > 0 ? Obs.StartTimeUtc(ctx, status.BackendProcessId) : Obs.StartTimeUtc(ctx);
                if (started.HasValue && written < started.Value)
                    return new ObsStatus { ObsRunning = true, Health = "stale" };
                status.ObsRunning = true;
                if (status.ProtocolVersion >= 2 && status.ScriptRunning &&
                    (status.Profile != Context.AppName || status.SceneCollection != Context.AppName ||
                     !Obs.IsProcessRunning(ctx, status.BackendProcessId)))
                    return new ObsStatus { ObsRunning = true, Health = "wrong-backend" };
                return status;
            }
            catch (IOException) { return new ObsStatus { ObsRunning = true, Health = "unavailable" }; }
            catch (UnauthorizedAccessException) { return new ObsStatus { ObsRunning = true, Health = "unavailable" }; }
        }

        // Pure parser is also exercised by the isolated protocol tests.
        internal static ObsStatus ParseStatus(string text, DateTime now, DateTime written, DateTime? started)
        {
            var status = new ObsStatus { Health = "unavailable" };
            var fields = new Dictionary<string, string>();
            foreach (string line in text.Split('\n'))
            {
                int equals = line.IndexOf('=');
                if (equals > 0) fields[line.Substring(0, equals)] = line.Substring(equals + 1).TrimEnd('\r');
            }
            string Get(string key) => fields.TryGetValue(key, out string value) ? value : null;
            int.TryParse(Get("protocol"), out int protocol);
            status.ProtocolVersion = protocol;
            if ((started.HasValue && written < started.Value) || written > now.AddSeconds(StatusMaxAgeSeconds))
            { status.Health = "stale"; return status; }
            if (protocol >= 2)
            {
                if (Get("complete") != "yes" || !long.TryParse(Get("heartbeat"), out long heartbeat) ||
                    heartbeat < 1 || heartbeat > 253402300799L)
                    return status;
                status.HeartbeatUtc = DateTimeOffset.FromUnixTimeSeconds(heartbeat).UtcDateTime;
                if (now - status.HeartbeatUtc.Value > TimeSpan.FromSeconds(StatusMaxAgeSeconds) ||
                    status.HeartbeatUtc.Value > now.AddSeconds(StatusMaxAgeSeconds))
                { status.Health = "stale"; return status; }
            }
            if (Get("script") != "on") { status.Health = "stopped"; return status; }
            if ((Get("replay") != "on" && Get("replay") != "off") ||
                (Get("recording") != "on" && Get("recording") != "off")) return status;
            status.ScriptRunning = true;
            status.Health = protocol >= 2 ? "responsive" : "legacy-unverified";
            status.Replay = Get("replay") == "on";
            status.Recording = Get("recording") == "on";
            if (status.Recording && long.TryParse(Get("recordstart"), out long seconds) && seconds > 0 && seconds <= 253402300799L)
                status.RecordingSinceUtc = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
            status.Mic = Get("mic") == "on" ? true : Get("mic") == "off" ? false : (bool?)null;
            status.Game = Get("game");
            status.Profile = Get("profile");
            status.SceneCollection = Get("collection");
            int.TryParse(Get("pid"), out int pid);
            status.BackendProcessId = pid;
            status.GameHooked = Get("hooked") == "on" ? true : Get("hooked") == "off" ? false : (bool?)null;
            status.DesktopFallback = Get("desktop") == "on" ? true : Get("desktop") == "off" ? false : (bool?)null;
            return status;
        }

        private static string ReadShared(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                var buffer = new char[16385];
                int count = reader.ReadBlock(buffer, 0, buffer.Length);
                if (count == buffer.Length) throw new IOException("Oversized OBS protocol file.");
                return new string(buffer, 0, count);
            }
        }

        private static T Serialized<T>(Context ctx, Func<T> action)
        {
            string canonical = Path.GetFullPath(ctx.CommandPath).ToUpperInvariant();
            string hash;
            using (var sha = SHA256.Create()) hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(canonical))).Replace("-", "");
            using (var mutex = new Mutex(false, @"Local\ShadBuffer.Command." + hash))
            {
                bool owned = false;
                try
                {
                    try { owned = mutex.WaitOne(ScriptWaitMs + AckTimeoutMs); }
                    catch (AbandonedMutexException) { owned = true; }
                    if (!owned) throw new SetupException("Another OBS operation is still in progress. Try again.");
                    return action();
                }
                finally { if (owned) mutex.ReleaseMutex(); }
            }
        }

        // True means dispatched, not that asynchronous recording/save has finished.
        public static bool Send(Context ctx, string command)
        {
            if (command != Start && command != Stop && command != Save && command != Quit &&
                command != RecordStart && command != RecordStop && command != Screenshot && command != MicOn && command != MicOff)
                throw new ArgumentException("Unknown OBS command.", nameof(command));
            return Serialized(ctx, () => SendCore(ctx, command));
        }

        private static bool SendCore(Context ctx, string command)
        {
            ObsStatus initial = ReadStatus(ctx);
            if (!initial.ScriptRunning) return false;
            Directory.CreateDirectory(ctx.AppDir);
            // Do not overwrite a command left by an older client or another sender.
            if (File.Exists(ctx.CommandPath)) return false;
            string id = Guid.NewGuid().ToString("N");
            string temp = ctx.CommandPath + "." + id + ".tmp";
            string payload = command + "\nid=" + id + "\nexpires=" + DateTimeOffset.UtcNow.AddMilliseconds(AckTimeoutMs).ToUnixTimeSeconds()
                + "\nprofile=" + Context.AppName + "\npid=" + initial.BackendProcessId + "\n";
            try
            {
                File.WriteAllText(temp, payload, new UTF8Encoding(false));
                File.Move(temp, ctx.CommandPath);
                Stopwatch timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < AckTimeoutMs)
                {
                    if (initial.ProtocolVersion >= 2)
                    {
                        try
                        {
                            string ack = ReadShared(ctx.CommandPath + ".ack");
                            if (ack.StartsWith("id=" + id + "\n", StringComparison.Ordinal))
                                return ack.Contains("\nresult=dispatched\n");
                        }
                        catch (IOException) { }
                    }
                    else if (!File.Exists(ctx.CommandPath)) return true;
                    Thread.Sleep(50);
                }
                // No retry: a timeout is ambiguous and replay save/screenshot are not idempotent.
                return false;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            finally
            {
                try
                {
                    if (File.Exists(temp)) File.Delete(temp);
                    if (File.Exists(ctx.CommandPath) && ReadShared(ctx.CommandPath).Contains("\nid=" + id + "\n")) File.Delete(ctx.CommandPath);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        public static void SetReplay(Context ctx, bool on)
        {
            Serialized(ctx, () => { SetReplayCore(ctx, on); return true; });
        }

        private static void SetReplayCore(Context ctx, bool on)
        {
            Settings settings = Settings.Load(ctx);
            settings.ReplayEnabled = on;
            settings.Save(ctx);

            if (!Obs.IsRunning(ctx))
            {
                if (on)
                {
                    Setup.StartObs(ctx, Obs.FindRoot(ctx));
                }
                return;
            }
            if (!Send(ctx, on ? Start : Stop))
            {
                throw new SetupException(OtherProfile);
            }
        }

        public static void SetMic(Context ctx, bool on)
        {
            Serialized(ctx, () => { SetMicCore(ctx, on); return true; });
        }

        private static void SetMicCore(Context ctx, bool on)
        {
            Settings settings = Settings.Load(ctx);
            settings.RecordMic = on;
            settings.Save(ctx);

            if (Obs.IsRunning(ctx) && !Send(ctx, on ? MicOn : MicOff))
            {
                throw new SetupException(OtherProfile);
            }
        }

        public static void ToggleRecording(Context ctx)
        {
            Serialized(ctx, () =>
            {
                EnsureScriptRunning(ctx);
                SetRecording(ctx, !ReadStatus(ctx).Recording);
                return true;
            });
        }

        // Explicit desired state for automation. Serializes the read, dispatch and observed transition.
        public static void SetRecording(Context ctx, bool on)
        {
            Serialized(ctx, () =>
            {
                if (on) EnsureScriptRunning(ctx);
                ObsStatus before = ReadStatus(ctx);
                if (!before.ObsRunning && !on) return true;
                if (!before.ScriptRunning) throw new SetupException(OtherProfile);
                if (before.Recording == on) return true;
                if (!Send(ctx, on ? RecordStart : RecordStop)) throw new SetupException(OtherProfile);
                Stopwatch timer = Stopwatch.StartNew();
                while (timer.ElapsedMilliseconds < ScriptWaitMs)
                {
                    ObsStatus status = ReadStatus(ctx);
                    if (!status.ScriptRunning) throw new SetupException("OBS stopped responding during the recording change.");
                    if (status.Recording == on) return true;
                    Thread.Sleep(100);
                }
                throw new SetupException("OBS accepted the recording command but did not confirm the state change.");
            });
        }

        public static void TakeScreenshot(Context ctx)
        {
            Serialized(ctx, () => { TakeScreenshotCore(ctx); return true; });
        }

        private static void TakeScreenshotCore(Context ctx)
        {
            EnsureScriptRunning(ctx);
            if (!Send(ctx, Screenshot))
            {
                throw new SetupException(OtherProfile);
            }
        }

        // with replay left off obs isn't open after a reboot, but record and screenshot still need it
        private static void EnsureScriptRunning(Context ctx)
        {
            if (!Obs.IsRunning(ctx))
            {
                Setup.StartObs(ctx, Obs.FindRoot(ctx));
            }
            Stopwatch timer = Stopwatch.StartNew();
            while (!ReadStatus(ctx).ScriptRunning)
            {
                if (timer.ElapsedMilliseconds > ScriptWaitMs)
                {
                    throw new SetupException(OtherProfile);
                }
                Thread.Sleep(250);
            }
        }

        public static void Apply(Context ctx, Settings next)
        {
            Serialized(ctx, () => { ApplyCore(ctx, next); return true; });
        }

        private static void ApplyCore(Context ctx, Settings next)
        {
            Settings current = Settings.Load(ctx);
            next.CopyLiveValues(current);
            bool restart = current.NeedsObsRestart(next) || ctx.NeedsShortcutMigration;
            if (restart && ReadStatus(ctx).Recording)
            {
                throw new SetupException("Stop recording first, applying these changes restarts OBS.");
            }
            State state = State.Load(ctx);

            if (current.RunAsAdmin != next.RunAsAdmin && !ctx.IsSandbox)
            {
                Elevated.Request(ctx, Elevated.ModeTask, false, next);
            }

            if (current.StartAtLogin != next.StartAtLogin && !ctx.IsSandbox)
            {
                WindowsTweaks.SetTrayAtLogin(ctx.InstalledExe, next.StartAtLogin);
            }

            if (current.GameBarOff != next.GameBarOff && !ctx.IsSandbox)
            {
                if (next.GameBarOff)
                {
                    WindowsTweaks.TurnOffGameBar(state);
                }
                else
                {
                    WindowsTweaks.RestoreGameBar(state);
                }
                state.Save(ctx);
            }

            if (restart)
            {
                RestartWith(ctx, next, state);
            }
            next.Save(ctx);
        }

        private static void RestartWith(Context ctx, Settings next, State state)
        {
            bool wasRunning = Obs.IsRunning(ctx);
            if (wasRunning)
            {
                if (!Send(ctx, Quit))
                {
                    throw new SetupException("OBS is open on a different profile. Close it and apply again.");
                }
                if (!Obs.WaitForExit(ctx, ObsExitTimeoutMs))
                {
                    throw new SetupException("OBS did not close. Close it safely and apply again; it has not been force-ended.");
                }
            }

            string root = Obs.FindRoot(ctx);
            Setup.WriteObsConfig(ctx, next, state, root);

            if (wasRunning || next.ReplayEnabled)
            {
                DateTime startedUtc = DateTime.UtcNow;
                Setup.StartObs(ctx, root);
                Setup.WaitForReplayBuffer(ctx, startedUtc);
            }
        }
    }
}
