using System;
using System.Linq;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

namespace ShadBuffer
{
    public static class Program
    {
        private const int Failed = 1;
        private const int Cancelled = 2;

        [STAThread]
        public static int Main(string[] args)
        {
            if (Elevated.IsRequest(args))
            {
                return Elevated.Run(args);
            }

            Context ctx = Context.ForThisUser();
            string action = args.Contains("--remove") ? "remove" : args.Contains("--setup") ? "setup" : null;

            if (args.Contains("--quiet"))
            {
                return RunQuiet(ctx, action ?? "setup");
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Contains("--preview") || args.Contains("--render-preview"))
            {
                ctx = Context.ForSandbox(Path.Combine(Path.GetTempPath(), "ShadBufferPlus-preview"));
                ctx.IsPreview = true;
                var previewSettings = Settings.Load(ctx);
                previewSettings.ReplayEnabled = false;
                previewSettings.Save(ctx);
                ctx.Log("Preview: creating companion");
                using (var companion = new Companion(ctx))
                {
                    ctx.Log("Preview: creating sidebar");
                    using (var preview = new OverlayForm(ctx, previewSettings, companion))
                    {
                        ctx.Log("Preview: displaying sidebar");
                        int renderIndex = Array.IndexOf(args, "--render-preview");
                        if (renderIndex >= 0)
                        {
                            if (renderIndex + 1 >= args.Length) throw new ArgumentException("Supply a PNG output path after --render-preview.");
                            preview.Show();
                            Application.DoEvents();
                            preview.Refresh();
                            using (var bitmap = new Bitmap(preview.Width, preview.Height))
                            {
                                preview.DrawToBitmap(bitmap, preview.ClientRectangle);
                                bitmap.Save(args[renderIndex + 1], System.Drawing.Imaging.ImageFormat.Png);
                            }
                            return 0;
                        }
                        Application.Run(preview);
                    }
                }
                return 0;
            }

            if (args.Contains("--tray"))
            {
                return Companion.Run(ctx, args.Contains("--login"));
            }

            if (Setup.IsInstalled(ctx))
            {
                Companion.EnsureRunning(ctx);
            }
            Application.Run(new MainForm(ctx, action));
            return 0;
        }

        // no window, so an open obs just stops it instead of asking
        private static int RunQuiet(Context ctx, string action)
        {
            try
            {
                if (action == "remove")
                {
                    Setup.Remove(ctx, _ => false);
                }
                else
                {
                    Setup.Install(ctx, _ => false);
                }
                return 0;
            }
            catch (SetupException e)
            {
                ctx.Log(e.Message);
                return e.Cancelled ? Cancelled : Failed;
            }
            catch (Exception e)
            {
                ctx.Log(e.ToString());
                return Failed;
            }
        }
    }
}
