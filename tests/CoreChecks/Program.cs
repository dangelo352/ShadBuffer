using System;
using System.IO;
using ShadBuffer;

static class CoreChecks
{
    static int checks;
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
            Context ctx = Context.ForSandbox(root);
            Settings settings = Settings.Load(ctx);
            Check(!settings.StartAtLogin && !settings.RunAsAdmin && !settings.GameBarOff, "Default setup leaves startup/admin/Game Bar changes off");
            Check(settings.OverlayHotkey == "Alt+Z", "NVIDIA-style overlay key");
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
