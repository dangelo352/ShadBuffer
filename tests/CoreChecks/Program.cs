using System;
using System.IO;
using ShadBuffer;
using System.Windows.Forms;
using System.Runtime.InteropServices;

static class CoreChecks
{
    static int checks;
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr window, int id);

    static void CheckWindowsRegistration()
    {
        const int first = 0x0B16, second = 0x0B17;
        bool acquired = false;
        try
        {
            // A temporary test chord, never any shipped NVIDIA default or another app's binding.
            for (uint key = 0x87; key >= 0x83 && !acquired; key--)
            {
                acquired = RegisterHotKey(IntPtr.Zero, first, 0x4007, key);
                if (!acquired) continue;
                Check(!RegisterHotKey(IntPtr.Zero, second, 0x4007, key), "Windows rejects duplicate global registration");
                Check(Marshal.GetLastWin32Error() == 1409, "Windows conflict error is distinguishable");
                Check(UnregisterHotKey(IntPtr.Zero, first), "Temporary test key released");
                Check(RegisterHotKey(IntPtr.Zero, first, 0x4007, key), "Released test key can be registered again");
            }
            Check(acquired, "Windows global shortcut registration exercised");
        }
        finally
        {
            UnregisterHotKey(IntPtr.Zero, first);
            UnregisterHotKey(IntPtr.Zero, second);
        }
    }
    static void Check(bool value, string name)
    {
        if (!value) throw new Exception(name);
        checks++;
    }

    static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "ShadBufferPlus-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            CheckWindowsRegistration();
            Context ctx = Context.ForSandbox(root);
            Settings settings = Settings.Load(ctx);
            Check(!settings.StartAtLogin && !settings.RunAsAdmin && !settings.GameBarOff, "Default setup leaves startup/admin/Game Bar changes off");
            Check(settings.OverlayHotkey == "Alt+Z", "NVIDIA-style overlay key");
            Check(Hotkey.ValidateBindings(settings) == null, "All six NVIDIA-style defaults are valid and unique");
            Check(Hotkey.Parse(" shift + CONTROL + f10 ").ToString() == "Ctrl+Shift+F10", "Modifiers and keys canonicalized");
            Check(Hotkey.Parse("Hyper+F10") == null && Hotkey.Parse("Ctrl+Control+F10") == null, "Unknown and duplicate modifiers rejected");
            Check(Hotkey.Parse("A") == null && Hotkey.Parse("Shift+A") == null, "Plain typing keys cannot become global actions");
            Check(Hotkey.Parse("Alt+F4") == null && Hotkey.Parse("Ctrl+Alt+Delete") == null, "Reserved destructive OS chords rejected");
            Check(Hotkey.FromKeyData(Keys.Control | Keys.Alt | Keys.M).ToString() == settings.MicHotkey, "Captured microphone key matches saved binding");
            Check(Hotkey.Parse("Num0") == null, "Unmodified numpad rejected");
            foreach (var binding in Hotkey.Bindings(settings))
                Check(Hotkey.Parse(binding.Value).ToString() == binding.Value, binding.Key + " round-trips");
            var duplicate = settings.Clone();
            duplicate.SaveHotkey = " alt + z ";
            Check(Hotkey.ValidateBindings(duplicate).Contains("both"), "Duplicates detected after canonicalization");
            duplicate.RecordHotkey = "Ctrl+F12";
            Hotkey.RestoreDefaults(duplicate);
            Check(duplicate.RecordHotkey == "Alt+F9" && Hotkey.ValidateBindings(duplicate) == null, "Restore defaults repairs shortcut draft");
            var liveKeys = settings.Clone();
            liveKeys.SaveHotkey = "Ctrl+F10";
            Check(!settings.NeedsObsRestart(liveKeys), "Shortcut edits do not restart capture");
            settings.Save(ctx);
            settings.ClipSeconds = 60;
            settings.Save(ctx);
            Check(Settings.Load(ctx).ClipSeconds == 60, "Settings persisted");
            Check(File.ReadAllText(ctx.SettingsPath + ".bak").Contains("120"), "Previous settings backed up");
            Check(Directory.GetFiles(ctx.AppDir, "*.tmp").Length == 0, "No incomplete settings writes");
            File.WriteAllText(ctx.SettingsPath, "{broken");
            Check(Settings.Load(ctx).ClipSeconds == 120, "Corrupt settings recover from previous-version backup");
            settings.Save(ctx);

            var balanced = Encoders.Build(Encoders.BrandNvidia, true, false, settings);
            settings.EncoderMode = "low-impact";
            var low = Encoders.Build(Encoders.BrandNvidia, true, false, settings);
            Check((string)balanced.Settings["preset"] == "p5" && (string)low.Settings["preset"] == "p3", "Encoder modes affect actual NVENC settings");
            Check(!(bool)low.Settings["lookahead"] && !(bool)low.Settings["psycho_aq"], "Expensive encoder extras off");
            settings.Codec = Encoders.CodecAv1;
            Check(Encoders.Build(Encoders.BrandNvidia, true, false, settings).Id == "obs_nvenc_h264_tex", "3090 has no AV1 encode fallback");
            settings.Codec = Encoders.CodecH264;
            settings.SeparateTracks = true;
            settings.Capture = Settings.CaptureDesktop;
            settings.ReplayMemoryLimitMb = 512;
            var display = new DisplayInfo { Width = 1920, Height = 1080, MonitorId = "test", IsPrimary = true };
            ProfileWriter.WriteProfile(ctx, settings, low, display);
            string profile = File.ReadAllText(Path.Combine(ctx.ProfileDir, "basic.ini"));
            Check(profile.Contains("RecFormat2=mkv") && profile.Contains("RecTracks=7"), "Crash-safe container retains split audio");
            Check(profile.Contains("RecRBSize=512"), "Replay RAM ceiling used in actual OBS profile");
            Check(profile.Contains("ReplayBuffer={}") && !profile.Contains("ReplayBuffer.Save"), "OBS cannot double-dispatch app replay shortcut");
            Check(!ctx.NeedsShortcutMigration, "New recording profile needs no shortcut migration");
            File.AppendAllText(Path.Combine(ctx.ProfileDir, "basic.ini"), "\nReplayBuffer.Save");
            Check(ctx.NeedsShortcutMigration, "Old OBS-owned replay binding requires a safe migration");
            ProfileWriter.WriteProfile(ctx, settings, low, display);
            ProfileWriter.WriteCollection(ctx, settings, display);
            Check(!File.ReadAllText(ctx.CollectionPath).Contains("game_capture"), "Desktop mode creates no game capture hook");
            Check(StorageHealth.IsLow(1024L, 10) && !StorageHealth.IsLow(null, 10), "Disk warning distinguishes unknown from low");

            var policy = new AutoRecordingPolicy();
            Check(policy.Decide(true, true, true) == AutoRecordingAction.None, "Never take ownership of manual recording");
            Check(policy.Decide(true, false, true) == AutoRecordingAction.None, "Game exit leaves manual recording running");
            Check(policy.Decide(true, true, false) == AutoRecordingAction.Start, "Game start triggers capture");
            policy.Started();
            Check(policy.Decide(true, true, true) == AutoRecordingAction.None, "Game running preserves capture");
            Check(policy.Decide(true, false, true) == AutoRecordingAction.Stop, "Game exit stops owned recording");
            policy.Started();
            policy.ManualOverride();
            Check(policy.Decide(true, true, false) == AutoRecordingAction.None, "Manual stop suppresses automatic restart");
            policy.Decide(true, false, false);
            Check(policy.Decide(true, true, false) == AutoRecordingAction.Start, "Next game lifecycle resets suppression");
            Check(AutoRecordingPolicy.ProcessNames("DBXV2.exe; dbxv2.exe, eldenring.exe").Length == 2, "Process allowlist deduplicated");
            Console.WriteLine("PASS " + checks + " core behavior checks (no real capture or user config touched).");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally
        {
            string full = Path.GetFullPath(root);
            if (Path.GetDirectoryName(full).TrimEnd(Path.DirectorySeparatorChar) != Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)
                || !Path.GetFileName(full).StartsWith("ShadBufferPlus-check-", StringComparison.Ordinal))
                throw new Exception("Refusing to clean unexpected test path");
            Directory.Delete(full, true);
        }
    }
}
