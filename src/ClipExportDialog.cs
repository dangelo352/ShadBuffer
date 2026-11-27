using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ShadBuffer
{
    public sealed class ClipExportDialog : Form
    {
        private readonly string source;
        private readonly double duration;
        private readonly NumericUpDown start = SecondsBox();
        private readonly NumericUpDown end = SecondsBox();
        private readonly TextBox output = new TextBox();
        private readonly TextBox executable = new TextBox();
        private readonly Button export = new Button { Text = "Export new copy", AutoSize = true };
        private readonly Button cancel = new Button { Text = "Close", AutoSize = true };
        private readonly Label status = new Label { AutoSize = false, Dock = DockStyle.Fill };
        private readonly ProgressBar progress = new ProgressBar { Dock = DockStyle.Fill, Maximum = 100 };
        private readonly TableLayoutPanel fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 8 };
        private CancellationTokenSource cancellation;

        public ClipExportDialog(string source, TimeSpan duration, TimeSpan playhead)
        {
            this.source = source;
            this.duration = duration.TotalSeconds;
            Text = "Trim / export a copy";
            BackColor = Theme.Background;
            ForeColor = Theme.Text;
            Font = Ui.Text(14);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimizeBox = MaximizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(Ui.S(680), Ui.S(580));
            MinimumSize = Size;
            Padding = new Padding(Ui.S(20));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(110)));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, Ui.S(150)));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(48)));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(42)));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(42)));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(42)));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(42)));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(132)));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, Ui.S(28)));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            Controls.Add(fields);

            var title = new Label { Text = Path.GetFileName(source), AutoEllipsis = true, Dock = DockStyle.Fill, UseMnemonic = false };
            fields.Controls.Add(title, 0, 0);
            fields.SetColumnSpan(title, 3);
            AddField("Start (seconds)", start, 1);
            AddField("End (seconds)", end, 2);
            var markStart = MakeButton("Start at playhead");
            var markEnd = MakeButton("End at playhead");
            fields.Controls.Add(markStart, 2, 1);
            fields.Controls.Add(markEnd, 2, 2);
            decimal position = (decimal)Math.Max(0, Math.Min((double)start.Maximum, playhead.TotalSeconds));
            markStart.Click += (_, __) => start.Value = position;
            markEnd.Click += (_, __) => end.Value = position;
            end.Value = (decimal)Math.Max(0, Math.Min((double)end.Maximum, this.duration));
            output.Text = ClipExport.UniqueOutput(source);
            executable.Text = ClipExport.FindFfmpeg();
            AddField("Output copy", output, 3);
            AddField("ffmpeg.exe", executable, 4);
            var browseOutput = MakeButton("Choose output…");
            var browseExecutable = MakeButton("Browse ffmpeg…");
            fields.Controls.Add(browseOutput, 2, 3);
            fields.Controls.Add(browseExecutable, 2, 4);
            browseOutput.Click += (_, __) =>
            {
                using (var picker = new SaveFileDialog { Title = "Choose a NEW output filename", FileName = Path.GetFileName(output.Text),
                    InitialDirectory = Path.GetDirectoryName(output.Text), Filter = "Clip (*" + Path.GetExtension(source) + ")|*" + Path.GetExtension(source),
                    DefaultExt = Path.GetExtension(source).TrimStart('.'), AddExtension = true, OverwritePrompt = true })
                    if (picker.ShowDialog(this) == DialogResult.OK) output.Text = picker.FileName;
            };
            browseExecutable.Click += (_, __) =>
            {
                using (var picker = new OpenFileDialog { Title = "Select ffmpeg.exe (from ffmpeg.org)", Filter = "ffmpeg.exe|ffmpeg.exe|Executables (*.exe)|*.exe", CheckFileExists = true })
                    if (picker.ShowDialog(this) == DialogResult.OK) executable.Text = picker.FileName;
            };
            var explanation = new Label { Dock = DockStyle.Fill, Text =
                "Fast stream copy • no re-encoding. Start/end cuts follow video keyframes and timestamps: the exported clip may begin earlier or end later than requested. This is not frame-accurate trimming. Video and all audio tracks are copied.\n\nThe original is never changed. Need ffmpeg? Get it from ffmpeg.org, then browse to ffmpeg.exe or add it to PATH. No download is automatic." };
            fields.Controls.Add(explanation, 0, 5);
            fields.SetColumnSpan(explanation, 3);
            fields.Controls.Add(progress, 0, 6);
            fields.SetColumnSpan(progress, 3);
            fields.Controls.Add(status, 0, 7);
            fields.SetColumnSpan(status, 3);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, Ui.S(8), 0, 0) };
            actions.Controls.Add(cancel);
            actions.Controls.Add(export);
            Controls.Add(actions);
            cancel.Click += (_, __) => { if (cancellation != null) cancellation.Cancel(); else Close(); };
            export.Click += async (_, __) => await RunExport();
            FormClosing += (_, e) => { if (cancellation != null) { e.Cancel = true; cancellation.Cancel(); } };
            Style(this);
            status.Text = executable.Text.Length == 0 ? "ffmpeg not found. Browse to ffmpeg.exe before exporting." : "Ready to export a new copy.";
            if (this.duration <= 0) status.Text += " Duration unavailable: enter an end time in seconds.";
        }

        private static NumericUpDown SecondsBox() => new NumericUpDown { DecimalPlaces = 3, Increment = 0.1M, Maximum = 8640000, Dock = DockStyle.Fill };

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int dark = 1;
                if (DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        private static Button MakeButton(string text) => new Button { Text = text, Dock = DockStyle.Fill };

        private void AddField(string label, Control control, int row)
        {
            fields.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
            control.Dock = DockStyle.Fill;
            fields.Controls.Add(control, 1, row);
        }

        private static void Style(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                control.ForeColor = Theme.Text;
                control.BackColor = control is TextBox || control is NumericUpDown || control is Button ? Theme.Panel : Theme.Background;
                if (control is Button button) { button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Theme.Border; }
                Style(control);
            }
        }

        private async System.Threading.Tasks.Task RunExport()
        {
            cancellation = new CancellationTokenSource();
            export.Enabled = false;
            // Keep status/progress visible while the editable inputs are locked.
            foreach (Control control in fields.Controls) if (control != status && control != progress) control.Enabled = false;
            cancel.Text = "Cancel export";
            progress.Value = 0;
            status.Text = "Exporting a new copy…";
            bool completed = false;
            try
            {
                await ClipExport.ExportAsync(executable.Text.Trim(), source, output.Text.Trim(), (double)start.Value, (double)end.Value,
                    duration, new Progress<int>(value => { progress.Value = value; }), cancellation.Token);
                completed = true;
                status.Text = "Export complete. New copy saved to:\n" + Path.GetFullPath(output.Text.Trim());
            }
            catch (OperationCanceledException) { status.Text = "Export cancelled. No output copy was published."; }
            catch (Exception e) { status.Text = e.Message; }
            finally
            {
                cancellation.Dispose();
                cancellation = null;
                cancel.Text = "Close";
                export.Enabled = !completed;
                foreach (Control control in fields.Controls) control.Enabled = !completed;
                status.Enabled = progress.Enabled = true;
            }
        }
    }
}
