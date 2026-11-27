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

            string renderFlag = new[] { "--render-preview", "--render-library", "--render-settings" }.FirstOrDefault(args.Contains);
            if (args.Contains("--preview") || renderFlag != null)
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
                    Rectangle? previewBounds = null;
                    int sizeIndex = Array.IndexOf(args, "--preview-size");
                    if (sizeIndex >= 0 && sizeIndex + 1 < args.Length)
                    {
                        string[] dimensions = args[sizeIndex + 1].Split('x');
                        if (dimensions.Length != 2 || !int.TryParse(dimensions[0], out int width) || !int.TryParse(dimensions[1], out int height)
                            || width < 1100 || width > 7680 || height < 600 || height > 4320)
                            throw new ArgumentException("Preview size must be WIDTHxHEIGHT, at least 1100x600.");
                        previewBounds = new Rectangle(0, 0, width, height);
                    }
                    using (var preview = new OverlayForm(ctx, previewSettings, companion, previewBounds))
                    {
                        ctx.Log("Preview: displaying sidebar");
                        int renderIndex = renderFlag == null ? -1 : Array.IndexOf(args, renderFlag);
                        if (renderIndex >= 0)
                        {
                            if (renderIndex + 1 >= args.Length) throw new ArgumentException("Supply a PNG output path after the render flag.");
                            preview.Show();
                            Application.DoEvents();
                            preview.Refresh();
                            using (var gallery = renderFlag == "--render-preview" ? null : new GalleryForm(ctx, companion, preview, previewSettings, previewBounds ?? Screen.PrimaryScreen.Bounds))
                            {
                                Control target = preview;
                                if (gallery != null)
                                {
                                    if (renderFlag == "--render-library") gallery.ShowLibrary(LibraryKind.Clips);
                                    else gallery.ShowSettings(args.Contains("--hotkeys"));
                                    target = gallery;
                                }
                                // Pump only this synthetic preview so its async library scan can finish.
                                for (int i = 0; i < 20; i++) { Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                                target.Refresh();
                                using (var bitmap = new Bitmap(target.Width, target.Height))
                                {
                                    target.DrawToBitmap(bitmap, target.ClientRectangle);
                                    bitmap.Save(args[renderIndex + 1], System.Drawing.Imaging.ImageFormat.Png);
                                }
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
