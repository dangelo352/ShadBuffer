using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ShadBuffer
{
    // stays in the tray, listens for the overlay hotkey and watches obs
    public sealed class Companion : ApplicationContext
    {
        private const string MutexName = @"Local\ShadBufferPlus.Companion";
        private const string QuitEventName = @"Local\ShadBufferPlus.Quit";
        private const int OverlayHotkeyId = 1;
        private const int TestHotkeyId = 2;
        private const int RecordHotkeyId = 3;
        private const int ScreenshotHotkeyId = 4;
        private const int ReplayHotkeyId = 5;
        private const int MicHotkeyId = 6;
        private const int SaveHotkeyId = 7;
        private const int WmHotkey = 0x0312;
        private const int QuitWaitMs = 5000;
        private const int SaveDelayMs = 300;

        private readonly Context ctx;
        private readonly AutoRecordingController autoRecording;
        private readonly NotifyIcon tray;
        private readonly HotkeyWindow window;
        private readonly System.Windows.Forms.Timer timer;
        private readonly EventWaitHandle quitEvent;
        private readonly Icon iconOn = MakeIcon(Color.FromArgb(235, 64, 64));
        private readonly Icon iconOff = MakeIcon(Color.FromArgb(120, 120, 128));

        private readonly HashSet<string> takenHotkeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private OverlayForm overlay;
        private Settings draft;
        private int checkedReplayObsId;
        private int checkedMicObsId;

        public Uploader Uploads { get; }

        public Companion(Context ctx)
        {
            this.ctx = ctx;
            autoRecording = new AutoRecordingController(ctx);
            quitEvent = new EventWaitHandle(false, EventResetMode.ManualReset, QuitEventName);

            window = new HotkeyWindow(OnHotkey);
            tray = new NotifyIcon { Icon = iconOff, Text = Context.AppName, Visible = true };
            tray.ContextMenuStrip = BuildMenu();
            tray.MouseClick += (_, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    ToggleOverlay();
                }
            };

            RegisterHotkeys();

            // the menu above is the first real control, so the ui context exists from here on
            Uploads = new Uploader(ctx);
            Uploads.Changed += OnUploadChanged;

            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            timer.Tick += (_, __) => Tick();
            timer.Start();
        }

        public static int Run(Context ctx, bool atLogin)
        {
            using (var mutex = new Mutex(true, MutexName, out bool first))
            {
                if (!first)
                {
                    return 0;
                }
                using (var companion = new Companion(ctx))
                {
                    if (atLogin)
                    {
                        companion.StartObsAtLogin();
                    }
                    Application.Run(companion);
                }
                GC.KeepAlive(mutex);
            }
            return 0;
        }

        // left off stays off across a reboot, so obs only starts if recording is meant to be on
        public void StartObsAtLogin()
        {
            Task.Run(() =>
            {
                try
                {
                    if (Settings.Load(ctx).ReplayEnabled && !Obs.IsRunning(ctx))
                    {
                        Setup.StartObs(ctx, Obs.FindRoot(ctx));
                    }
                }
                catch (Exception e)
                {
                    ctx.Log(e.ToString());
                    tray.ShowBalloonTip(5000, Context.AppName, "OBS didn't start, so nothing is recording. Press the overlay hotkey to try again.", ToolTipIcon.Warning);
                }
            });
        }

        public static bool IsRunning()
        {
            return Mutex.TryOpenExisting(MutexName, out Mutex mutex) && Dispose(mutex);
        }

        public static void EnsureRunning(Context ctx)
        {
            if (!IsRunning() && File.Exists(ctx.InstalledExe))
            {
                // run from my own folder or the helper locks whatever folder setup ran from
                Process.Start(new ProcessStartInfo(ctx.InstalledExe, "--tray")
                {
                    UseShellExecute = true,
                    WorkingDirectory = ctx.AppDir,
                })?.Dispose();
            }
        }

        // setup has to overwrite my exe, so it asks the running one to get out of the way
        public static void RequestQuit()
        {
            if (!EventWaitHandle.TryOpenExisting(QuitEventName, out EventWaitHandle quit))
            {
                return;
            }
            using (quit)
            {
                quit.Set();
            }
            Stopwatch wait = Stopwatch.StartNew();
            while (IsRunning() && wait.ElapsedMilliseconds < QuitWaitMs)
            {
                Thread.Sleep(100);
            }
        }

        public void ToggleOverlay()
        {
            if (overlay != null)
            {
                overlay.CloseIfIdle();
                return;
            }
            draft = draft ?? Settings.Load(ctx);
            overlay = new OverlayForm(ctx, draft, this);
            // closing the form skips the box's leave event, so the hotkey comes back here too
            overlay.FormClosed += (_, __) =>
            {
                overlay = null;
                RegisterHotkeys();
            };
            overlay.Show();
        }

        // windows swallows a registered combo, so a hotkey box couldn't see it otherwise
        public void PauseHotkeys(bool paused)
        {
            if (paused)
            {
                UnregisterHotkeys();
            }
            else
            {
                RegisterHotkeys();
            }
        }

        public bool HotkeyIsTaken(string hotkey)
        {
            return takenHotkeys.Contains(Hotkey.Parse(hotkey)?.ToString() ?? hotkey ?? "");
        }

        public string ValidateHotkeys(Settings settings)
        {
            string invalid = Hotkey.ValidateBindings(settings);
            if (invalid != null || ctx.IsPreview) return invalid;
            PauseHotkeys(true);
            try
            {
                foreach (var binding in Hotkey.Bindings(settings))
                {
                    Hotkey key = Hotkey.Parse(binding.Value);
                    if (key != null && !IsHotkeyFree(key))
                        return binding.Key + ": " + key + " is in use. Rebind it here or free that key in the other app.";
                }
                return null;
            }
            finally { PauseHotkeys(false); }
        }

        // tells the overlay if another app already owns the combo
        public bool IsHotkeyFree(Hotkey hotkey)
        {
            if (!RegisterHotKey(window.Handle, TestHotkeyId, hotkey.Modifiers, hotkey.VirtualKey))
            {
                return false;
            }
            UnregisterHotKey(window.Handle, TestHotkeyId);
            return true;
        }

        public void OnApplied(Settings saved)
        {
            draft = null;
            RegisterHotkeys();
        }

        public void SaveClip()
        {
            if (ctx.IsPreview) return;
            overlay?.CloseIfIdle();
            Task.Run(async () =>
            {
                // the game needs focus back first so the clip gets sorted under it
                await Task.Delay(SaveDelayMs);
                if (!ObsControl.Send(ctx, ObsControl.Save))
                {
                    tray.ShowBalloonTip(3000, Context.AppName, "Couldn't save a clip because OBS isn't recording on the ShadBuffer profile.", ToolTipIcon.Warning);
                }
            });
        }

        public void ToggleRecording()
        {
            if (ctx.IsPreview) return;
            autoRecording.ManualOverride();
            bool starting = !ObsControl.ReadStatus(ctx).Recording;
            if (starting)
            {
                overlay?.CloseIfIdle();
            }
            RunAfterFocus(starting ? SaveDelayMs : 0, () => ObsControl.ToggleRecording(ctx));
        }

        public void TakeScreenshot()
        {
            if (ctx.IsPreview) return;
            overlay?.CloseIfIdle();
            RunAfterFocus(SaveDelayMs, () => ObsControl.TakeScreenshot(ctx));
        }

        public void OpenClips()
        {
            overlay?.CloseIfIdle();
            string folder = Settings.Load(ctx).ClipsDir;
            Directory.CreateDirectory(folder);
            Process.Start(new ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                timer.Dispose();
                tray.Visible = false;
                tray.Dispose();
                UnregisterHotkeys();
                window.DestroyHandle();
                quitEvent.Dispose();
                iconOn.Dispose();
                iconOff.Dispose();
            }
            base.Dispose(disposing);
        }

        private static bool Dispose(IDisposable item)
        {
            item.Dispose();
            return true;
        }

        private ContextMenuStrip BuildMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open overlay", null, (_, __) => ToggleOverlay());
            menu.Items.Add("Save clip", null, (_, __) => SaveClip());
            menu.Items.Add("Open clips", null, (_, __) => OpenClips());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Set up or remove...", null, (_, __) => OpenSetupWindow());
            menu.Items.Add("Quit", null, (_, __) => QuitAll());
            return menu;
        }

        private void OpenSetupWindow()
        {
            if (File.Exists(ctx.InstalledExe))
            {
                Process.Start(new ProcessStartInfo(ctx.InstalledExe) { UseShellExecute = true })?.Dispose();
            }
        }

        private void QuitAll()
        {
            if (Obs.IsRunning(ctx))
            {
                ObsControl.Send(ctx, ObsControl.Quit);
            }
            overlay?.Close();
            ExitThread();
        }

        private void RegisterHotkeys()
        {
            if (ctx.IsPreview) return;
            UnregisterHotkeys();
            takenHotkeys.Clear();
            Settings settings = Settings.Load(ctx);
            string invalid = Hotkey.ValidateBindings(settings);
            if (invalid != null)
            {
                tray.ShowBalloonTip(5000, Context.AppName, invalid + " Open this tray icon to fix shortcuts.", ToolTipIcon.Warning);
                return;
            }

            Hotkey overlayKey = Hotkey.Parse(settings.OverlayHotkey);
            if (overlayKey == null || !RegisterHotKey(window.Handle, OverlayHotkeyId, overlayKey.Modifiers, overlayKey.VirtualKey))
            {
                takenHotkeys.Add(overlayKey?.ToString() ?? settings.OverlayHotkey);
            }
            if (ctx.NeedsShortcutMigration)
            {
                takenHotkeys.Add(Hotkey.Parse(settings.SaveHotkey).ToString());
                tray.ShowBalloonTip(5000, Context.AppName, "Open Settings and Apply once to update the old OBS replay shortcut. Any active recording must be stopped first.", ToolTipIcon.Warning);
            }
            else RegisterOptional(SaveHotkeyId, settings.SaveHotkey);
            RegisterOptional(RecordHotkeyId, settings.RecordHotkey);
            RegisterOptional(ScreenshotHotkeyId, settings.ScreenshotHotkey);
            RegisterOptional(ReplayHotkeyId, settings.ReplayHotkey);
            RegisterOptional(MicHotkeyId, settings.MicHotkey);
            if (takenHotkeys.Count > 0)
                tray.ShowBalloonTip(5000, Context.AppName, "Shortcuts in use: " + string.Join(", ", takenHotkeys) + ". Open this tray icon to rebind them. Other apps were not changed.", ToolTipIcon.Warning);
        }

        // these stay quiet at login, the overlay shows which ones another app got first
        private void RegisterOptional(int id, string combo)
        {
            Hotkey hotkey = Hotkey.Parse(combo);
            if (hotkey != null && !RegisterHotKey(window.Handle, id, hotkey.Modifiers, hotkey.VirtualKey))
            {
                takenHotkeys.Add(hotkey.ToString());
            }
        }

        // windows keeps the old combo if the same id registers twice, so these always clear first
        private void UnregisterHotkeys()
        {
            foreach (int id in new[] { OverlayHotkeyId, SaveHotkeyId, RecordHotkeyId, ScreenshotHotkeyId, ReplayHotkeyId, MicHotkeyId })
            {
                UnregisterHotKey(window.Handle, id);
            }
        }

        private void OnHotkey(int id)
        {
            switch (id)
            {
                case SaveHotkeyId:
                    SaveClip();
                    break;
                case OverlayHotkeyId:
                    ToggleOverlay();
                    break;
                case RecordHotkeyId:
                    ToggleRecording();
                    break;
                case ScreenshotHotkeyId:
                    TakeScreenshot();
                    break;
                case ReplayHotkeyId:
                    ToggleReplayFromHotkey();
                    break;
                case MicHotkeyId:
                    ToggleMicFromHotkey();
                    break;
            }
        }

        private void ToggleReplayFromHotkey()
        {
            bool on = !Settings.Load(ctx).ReplayEnabled;
            RunAfterFocus(0, () =>
            {
                ObsControl.SetReplay(ctx, on);
                PlayToggleSound();
            });
        }

        private void ToggleMicFromHotkey()
        {
            bool on = !Settings.Load(ctx).RecordMic;
            RunAfterFocus(0, () =>
            {
                ObsControl.SetMic(ctx, on);
                PlayToggleSound();
            });
        }

        // there's nothing on screen in game, so a sound is the only way to know it worked
        private void PlayToggleSound()
        {
            if (Settings.Load(ctx).SaveSound && File.Exists(ctx.SoundPath))
            {
                using (var player = new SoundPlayer(ctx.SoundPath))
                {
                    player.Play();
                }
            }
        }

        private void RunAfterFocus(int delayMs, Action work)
        {
            Task.Run(async () =>
            {
                // the game needs focus back first so it gets sorted under the right name
                await Task.Delay(delayMs);
                try
                {
                    work();
                }
                catch (SetupException e)
                {
                    ctx.Log(e.Message);
                    tray.ShowBalloonTip(5000, Context.AppName, e.Message, ToolTipIcon.Warning);
                }
                catch (Exception e)
                {
                    ctx.Log(e.ToString());
                    tray.ShowBalloonTip(5000, Context.AppName, "Something went wrong: " + e.Message, ToolTipIcon.Warning);
                }
            });
        }

        private void OnUploadChanged(UploadJob job)
        {
            if (job.State == UploadState.Done && overlay == null)
            {
                tray.ShowBalloonTip(5000, Context.AppName, "Your upload is ready. Open the overlay to copy the link.", ToolTipIcon.Info);
            }
        }

        private void Tick()
        {
            if (ctx.IsPreview) return;
            if (quitEvent.WaitOne(0))
            {
                overlay?.Close();
                ExitThread();
                return;
            }

            ObsStatus status = ObsControl.ReadStatus(ctx);
            tray.Icon = status.Replay || status.Recording ? iconOn : iconOff;
            string text = status.Recording ? "Recording" : status.Replay ? "Instant Replay on" : status.ObsRunning ? "Instant Replay off" : "OBS isn't running";
            tray.Text = Truncate(Context.AppName + ": " + text);

            EnforceReplayOff(status);
            EnforceMic(status);
            autoRecording.Tick();
        }

        // obs always starts its buffer at login, so i turn it back off if the user left it off
        private void EnforceReplayOff(ObsStatus status)
        {
            if (!status.ScriptRunning || !status.Replay)
            {
                return;
            }
            int id = Obs.ProcessId(ctx);
            if (id == checkedReplayObsId)
            {
                return;
            }
            checkedReplayObsId = id;
            if (!Settings.Load(ctx).ReplayEnabled)
            {
                Task.Run(() => ObsControl.Send(ctx, ObsControl.Stop));
            }
        }

        // the mic can be flipped while obs is closed, and obs reopens the way it last saved it
        private void EnforceMic(ObsStatus status)
        {
            if (!status.ScriptRunning || status.Mic == null)
            {
                return;
            }
            int id = Obs.ProcessId(ctx);
            if (id == checkedMicObsId)
            {
                return;
            }
            checkedMicObsId = id;
            bool on = Settings.Load(ctx).RecordMic;
            if (status.Mic != on)
            {
                Task.Run(() => ObsControl.Send(ctx, on ? ObsControl.MicOn : ObsControl.MicOff));
            }
        }

        private static string Truncate(string text)
        {
            return text.Length <= 63 ? text : text.Substring(0, 63);
        }

        private static Icon MakeIcon(Color dot)
        {
            using (var bitmap = new Bitmap(32, 32))
            using (var graphics = Graphics.FromImage(bitmap))
            using (var ring = new SolidBrush(Color.FromArgb(39, 39, 42)))
            using (var fill = new SolidBrush(dot))
            {
                graphics.SmoothingMode = SmoothingMode.AntiAlias;
                graphics.FillEllipse(ring, 1, 1, 30, 30);
                graphics.FillEllipse(fill, 8, 8, 16, 16);
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr window, int id);

        private sealed class HotkeyWindow : NativeWindow
        {
            private readonly Action<int> pressed;

            public HotkeyWindow(Action<int> pressed)
            {
                this.pressed = pressed;
                CreateHandle(new CreateParams());
            }

            protected override void WndProc(ref Message message)
            {
                if (message.Msg == WmHotkey)
                {
                    pressed(message.WParam.ToInt32());
                }
                base.WndProc(ref message);
            }
        }
    }
}
