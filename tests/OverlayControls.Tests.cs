using System;
using System.Reflection;
using System.Windows.Forms;
using ShadBuffer;

internal static class OverlayControlsTests
{
    private static int checks;
    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new Exception(message);
    }

    private static object Invoke(Control control, string method, object value) =>
        control.GetType().GetMethod(method, BindingFlags.NonPublic | BindingFlags.Instance)
            .Invoke(control, new[] { value });

    private static void Down(Control control, Keys key) => Invoke(control, "OnKeyDown", new KeyEventArgs(key));
    private static void Up(Control control, Keys key) => Invoke(control, "OnKeyUp", new KeyEventArgs(key));

    private static void Activation(Control control)
    {
        using (control)
        {
            int clicks = 0;
            control.Click += (_, __) => clicks++;
            Check(control.TabStop, control.GetType().Name + " must be in Tab order");
            Check((bool)Invoke(control, "IsInputKey", Keys.Enter), "Enter must reach the control");
            Check((bool)Invoke(control, "IsInputKey", Keys.Space), "Space must reach the control");
            Down(control, Keys.Enter);
            Down(control, Keys.Enter);
            Check(clicks == 1, "Enter auto-repeat must not repeat an action");
            Up(control, Keys.Enter);
            Down(control, Keys.Space);
            Down(control, Keys.Space);
            Check(clicks == 1, "Space must wait for release");
            Up(control, Keys.Space);
            Check(clicks == 2, "Space release must activate once");
            Up(control, Keys.Space);
            Check(clicks == 2, "Unmatched key-up must do nothing");
            Down(control, Keys.Space);
            Invoke(control, "OnLostFocus", EventArgs.Empty);
            Up(control, Keys.Space);
            Check(clicks == 2, "Losing focus must cancel pending Space");
            Down(control, Keys.Control | Keys.Enter);
            Up(control, Keys.Control | Keys.Enter);
            Check(clicks == 2, "Modified Enter must not activate");
            Down(control, Keys.Space);
            control.Enabled = false;
            Up(control, Keys.Space);
            Down(control, Keys.Enter);
            Up(control, Keys.Enter);
            Check(clicks == 2, "Disabled controls must never activate");
            control.Enabled = true;
            Down(control, Keys.Space);
            Up(control, Keys.Space);
            Check(clicks == 3, "Re-enabled controls must activate normally");
            control.AccessibilityObject.DoDefaultAction();
            Check(clicks == 4, "Assistive technology must invoke the same action");
        }
    }

    [STAThread]
    private static void Main()
    {
        Activation(new ActionButton("Save clip"));
        Activation(new ActionButton("Apply", primary: true));
        Activation(new IconButton(Icons.Gear));
        Activation(new LibraryTab("Clips"));
        Activation(new SidebarRow("Record") { Clickable = true });
        Activation(new ToggleSwitch());

        using (var toggle = new ToggleSwitch())
        {
            int changes = 0;
            toggle.Toggled += (_, __) => changes++;
            toggle.Checked = true;
            Check(changes == 0, "Status updates must not execute toggle actions");
            Check((toggle.AccessibilityObject.State & AccessibleStates.Checked) != 0, "Expose checked state");
            Down(toggle, Keys.Space);
            Up(toggle, Keys.Space);
            Check(!toggle.Checked && changes == 1, "Space must toggle and notify exactly once");
        }
        using (var progress = new ProgressLine())
        using (var row = new SidebarRow("Microphone"))
        {
            Check(!progress.TabStop && !row.TabStop, "Decorative controls must stay out of Tab order");
            int clicks = 0;
            progress.Click += (_, __) => clicks++;
            Down(progress, Keys.Enter);
            Up(progress, Keys.Enter);
            progress.AccessibilityObject.DoDefaultAction();
            Check(clicks == 0, "Decorative controls must not inherit activation");
            row.Clickable = true;
            Check(row.TabStop, "Changing a row to an action must opt into navigation");
            row.Clickable = false;
            Check(!row.TabStop, "Changing a row back must remove navigation");
        }
        using (var icon = new IconButton(Icons.Play))
        {
            Check(icon.AccessibleName == "Play", "Icon name must describe the action");
            icon.Icon = Icons.Pause;
            Check(icon.AccessibleName == "Pause", "Icon name must follow play/pause state");
            icon.AccessibleName = "Toggle microphone";
            icon.Icon = Icons.Left;
            Check(icon.AccessibleName == "Toggle microphone", "Keep explicit contextual names");
        }
        using (var tab = new LibraryTab("Clips") { Selected = true })
            Check((tab.AccessibilityObject.State & AccessibleStates.Selected) != 0, "Expose selected tab state");
        using (var form = new Form { ShowInTaskbar = false, Opacity = 0, Text = "Overlay keyboard checks" })
        {
            var later = new ActionButton("Later") { TabIndex = 1 };
            var earlier = new ActionButton("Earlier") { TabIndex = 0 };
            form.Controls.Add(later);
            form.Controls.Add(earlier);
            // Selection needs a visible control tree; this transparent test-only host owns no recorder.
            form.Show();
            Check(form.SelectNextControl(null, true, true, true, false) && form.ActiveControl == earlier,
                "Tab must enter the first action");
            Check(form.SelectNextControl(earlier, true, true, true, false) && form.ActiveControl == later,
                "Tab must move to the next action");
            Check(form.SelectNextControl(later, false, true, true, false) && form.ActiveControl == earlier,
                "Shift+Tab must move back");
        }
        Console.WriteLine("PASS: " + checks + " overlay control checks; recorder not started.");
    }
}
