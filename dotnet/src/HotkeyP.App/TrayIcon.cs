// HotkeyP .NET port. Based on HotkeyP (C) Petr Lastovicka, GNU General Public License.
using System.Windows;
using System.Windows.Controls;
using HotkeyP.Commands;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace HotkeyP.App;

/// <summary>Notification area icon with a Fluent-styled WPF menu.</summary>
sealed class TrayIcon : IDisposable
{
    readonly AppController app;
    readonly Forms.NotifyIcon icon;
    readonly Drawing.Icon normal, disabled, active;
    readonly System.Windows.Threading.DispatcherTimer highlightTimer;

    public TrayIcon(AppController app)
    {
        this.app = app;
        normal = LoadIcon();
        disabled = Tinted(normal, gray: true);
        active = Tinted(normal, gray: false);
        // the same Windows 11 style menu as aestoys (a WinForms menu with a custom renderer)
        var menu = new Forms.ContextMenuStrip();
        FillMenu(menu);
        menu.Opening += (_, _) => FillMenu(menu);
        TrayMenuStyle.Apply(menu);
        icon = new Forms.NotifyIcon { Icon = normal, Text = "HotkeyP", ContextMenuStrip = menu };
        icon.MouseUp += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) app.ShowMainWindow();
        };
        highlightTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        highlightTimer.Tick += (_, _) => { highlightTimer.Stop(); Refresh(); };
        Refresh();
    }

    public bool Visible { get => icon.Visible; set => icon.Visible = value; }

    public void Refresh()
    {
        bool on = app.HotkeysEnabled;
        icon.Icon = on ? normal : disabled;
        icon.Text = on ? "HotkeyP" : "HotkeyP (hotkeys disabled)";
    }

    /// <summary>Flashes the icon briefly when a hotkey runs, as feedback.</summary>
    public void Highlight()
    {
        if (!app.HotkeysEnabled) return;
        icon.Icon = active;
        highlightTimer.Stop();
        highlightTimer.Start();
    }

    /// <summary>Fills the menu each time it opens, so tray hotkeys and the enabled state are current.</summary>
    void FillMenu(Forms.ContextMenuStrip menu)
    {
        foreach (var old in menu.Items.Cast<Forms.ToolStripItem>().ToList()) old.Dispose();
        menu.Items.Clear();
        Forms.ToolStripMenuItem Item(string text, string glyph, Action click) =>
            new Forms.ToolStripMenuItem(text, null, (_, _) => click()).Icon(glyph);

        menu.Items.Add(Item("Open HotkeyP", TrayMenuStyle.Open, app.ShowMainWindow));
        var trayHotkeys = app.Document.Hotkeys.Where(h => h.TrayMenu).ToList();
        if (trayHotkeys.Count > 0)
        {
            menu.Items.Add(new Forms.ToolStripSeparator());
            foreach (var hk in trayHotkeys)
            {
                var h = hk;
                menu.Items.Add(Item(CommandRunner.DisplayName(h), h.IsCommand ? TrayMenuStyle.Command : TrayMenuStyle.Program,
                    () => app.Runner.Post(() => app.Runner.Execute(h))));
            }
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        // a checked item with an icon is a switch and shows the "On" badge
        // CheckOnClick: clicking flips the badge and the menu stays open
        Forms.ToolStripMenuItem enabled = null!;
        enabled = Item("Hotkeys enabled", TrayMenuStyle.Keyboard, () => app.HotkeysEnabled = enabled.Checked);
        enabled.CheckOnClick = true;
        enabled.Checked = app.HotkeysEnabled;
        menu.Items.Add(enabled);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(Item("Exit", TrayMenuStyle.Exit, app.Exit));
    }

    /// <summary>Opens the tray menu at the pointer, the way a right click does.</summary>
    internal void ShowMenu() => showMenu?.Invoke(icon, null);

    static readonly System.Reflection.MethodInfo? showMenu =
        typeof(Forms.NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

    static Drawing.Icon LoadIcon()
    {
        var res = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/HotkeyP.ico"));
        using var s = res.Stream;
        return new Drawing.Icon(s, Forms.SystemInformation.SmallIconSize);
    }

    /// <summary>Gray icon when hotkeys are disabled, bright green one as the "hotkey ran" flash.</summary>
    static Drawing.Icon Tinted(Drawing.Icon source, bool gray)
    {
        using var bmp = source.ToBitmap();
        var result = new Drawing.Bitmap(bmp.Width, bmp.Height);
        float[][] m = gray
            ? [[0.3f, 0.3f, 0.3f, 0, 0], [0.59f, 0.59f, 0.59f, 0, 0], [0.11f, 0.11f, 0.11f, 0, 0], [0, 0, 0, 0.8f, 0], [0, 0, 0, 0, 1]]
            : [[0.2f, 0.6f, 0.2f, 0, 0], [0.2f, 0.9f, 0.2f, 0, 0], [0, 0.2f, 0.1f, 0, 0], [0, 0, 0, 1, 0], [0, 0.1f, 0, 0, 1]];
        using (var g = Drawing.Graphics.FromImage(result))
        using (var attr = new Drawing.Imaging.ImageAttributes())
        {
            attr.SetColorMatrix(new Drawing.Imaging.ColorMatrix(m));
            g.DrawImage(bmp, new Drawing.Rectangle(0, 0, bmp.Width, bmp.Height), 0, 0, bmp.Width, bmp.Height, Drawing.GraphicsUnit.Pixel, attr);
        }
        return Drawing.Icon.FromHandle(result.GetHicon());
    }

    static readonly List<Forms.NotifyIcon> restoreIcons = new();

    /// <summary>Icon for a window or application hidden by a command; clicking it restores it and removes the icon.</summary>
    public static void AddRestoreIcon(string tooltip, IntPtr hIcon, Action restore)
    {
        Drawing.Icon ico;
        try { ico = hIcon != IntPtr.Zero ? (Drawing.Icon)Drawing.Icon.FromHandle(hIcon).Clone() : Drawing.SystemIcons.Application; }
        catch (ArgumentException) { ico = Drawing.SystemIcons.Application; }
        var ni = new Forms.NotifyIcon { Icon = ico, Text = tooltip.Length > 63 ? tooltip[..63] : tooltip, Visible = true };
        restoreIcons.Add(ni);
        ni.MouseUp += (_, _) =>
        {
            restoreIcons.Remove(ni);
            ni.Visible = false;
            ni.Dispose();
            restore();
        };
    }

    public void Dispose()
    {
        foreach (var ni in restoreIcons) { ni.Visible = false; ni.Dispose(); }
        restoreIcons.Clear();
        icon.Visible = false;
        icon.Dispose();
    }
}
