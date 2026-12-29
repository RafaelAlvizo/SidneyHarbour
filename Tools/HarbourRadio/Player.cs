// Windows companion for Unity. Only a visible YouTube iframe handles media.
// The game owns our window and pipes. EOF also shuts us down after a game crash.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

sealed class Player : Form
{
    const string Origin = "https://monexus.sidneyharbour";
    readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
    readonly int game;
    readonly Timer timer = new Timer { Interval = 250 };
    string command, sent;
    bool ready;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out int pid);

    [STAThread]
    static void Main(string[] args)
    {
        int pid;
        if (args.Length != 1 || !int.TryParse(args[0], out pid)) return;
        Application.EnableVisualStyles();
        try
        {
            using (var parent = Process.GetProcessById(pid))
            using (var player = new Player(pid, parent.MainWindowHandle)) Application.Run(player);
        }
        catch { Report("error"); }
    }

    static void Report(string status)
    {
        try { Console.Out.WriteLine(status); Console.Out.Flush(); } catch (IOException) { }
    }

    Player(int pid, IntPtr owner)
    {
        game = pid;
        Text = "Harbour radio · YouTube";
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(480, 270);
        MinimumSize = SizeFromClientSize(new Size(360, 220));
        var area = Screen.FromHandle(owner).WorkingArea;
        Location = new Point(area.Right - Width - 20, area.Bottom - Height - 20);
        Controls.Add(view);
        // Owned windows stay above their game, without covering unrelated programs.
        nativeOwner = owner;
        timer.Tick += delegate { UpdatePlayer(); };
        FormClosed += delegate { timer.Dispose(); };
    }

    readonly IntPtr nativeOwner;
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (nativeOwner != IntPtr.Zero) SetWindowLongPtr(Handle, -8, nativeOwner);
        ReadCommands();
        try
        {
            var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sidney Harbour", "RadioBrowser");
            var env = await CoreWebView2Environment.CreateAsync(null, cache);
            if (IsDisposed) return;
            await view.EnsureCoreWebView2Async(env);
            if (IsDisposed) return;
            var web = view.CoreWebView2;
            web.IsMuted = true;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.IsZoomControlEnabled = false;
            web.SetVirtualHostNameToFolderMapping(new Uri(Origin).Host,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "site"), CoreWebView2HostResourceAccessKind.Deny);
            web.NavigationStarting += (s, a) => { a.Cancel = a.Uri != Origin + "/player.html"; };
            web.NewWindowRequested += (s, a) => {
                a.Handled = true;
                Uri uri;
                if (a.IsUserInitiated && Uri.TryCreate(a.Uri, UriKind.Absolute, out uri) && uri.Scheme == "https")
                    Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            };
            web.WebMessageReceived += (s, a) => {
                if (a.Source != Origin + "/player.html") return;
                var status = a.TryGetWebMessageAsString();
                if (status == "ready") { ready = true; UpdatePlayer(); }
                else Report(status);
            };
            web.ProcessFailed += (s, a) => { Report("error"); Close(); };
            web.Navigate(Origin + "/player.html");
            timer.Start();
        }
        catch { if (!IsDisposed) { Report("error"); Close(); } }
    }

    async void ReadCommands()
    {
        try
        {
            while (!IsDisposed)
            {
                var line = await Task.Run(() => Console.ReadLine());
                if (line == null || line == "stop") break;
                command = line;
                UpdatePlayer();
            }
        }
        catch (IOException) { }
        if (!IsDisposed) Close();
    }

    void UpdatePlayer()
    {
        if (!ready || command == null || IsDisposed) return;
        int pid;
        GetWindowThreadProcessId(GetForegroundWindow(), out pid);
        var active = Visible && WindowState != FormWindowState.Minimized &&
            (pid == game || ContainsFocus || Form.ActiveForm == this);
        var next = (active ? "visible|" : "hidden|") + command;
        if (sent == next) return;
        sent = next;
        view.CoreWebView2.IsMuted = !active || !command.StartsWith("play|", StringComparison.Ordinal);
        view.CoreWebView2.PostWebMessageAsString(next);
    }
}
