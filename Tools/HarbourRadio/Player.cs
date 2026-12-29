// Own the WebView2 lifetime on its STA thread without showing a form.
// Unity supplies commands over stdin. EOF closes the host even after a game crash.
using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

sealed class Player : Form
{
    const string Origin = "https://monexus.sidneyharbour";
    CoreWebView2Controller controller;
    string command;
    bool ready, stopping;

    [STAThread]
    static void Main()
    {
        try
        {
            using (var host = new Player { ShowInTaskbar = false })
            {
                // WebView2 needs a parent handle and a message pump. The form is
                // never shown, activated, positioned on a screen or added to Alt+Tab.
                host.CreateHandle();
                host.BeginInvoke(new Action(host.Start));
                Application.Run();
            }
        }
        catch { Report("error"); }
    }

    static void Report(string status)
    {
        try { Console.Out.WriteLine(status); Console.Out.Flush(); } catch (IOException) { }
    }

    async void Start()
    {
        ReadCommands();
        try
        {
            var cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sidney Harbour", "RadioBrowser");
            // The game controls playback through the player's radio and music settings.
            // This option applies to this app's dedicated WebView2 environment only.
            var options = new CoreWebView2EnvironmentOptions { AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required --disable-background-media-suspend" };
            var env = await CoreWebView2Environment.CreateAsync(null, cache, options);
            if (stopping) return;
            controller = await env.CreateCoreWebView2ControllerAsync(Handle);
            if (stopping) { controller.Close(); return; }
            // Leave the controller active inside its never-shown parent. Hiding
            // the controller itself suspends media on some WebView2 runtimes.
            controller.IsVisible = true;
            controller.Bounds = new Rectangle(0, 0, 200, 200);
            var web = controller.CoreWebView2;
            web.IsMuted = true;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultScriptDialogsEnabled = false;
            web.SetVirtualHostNameToFolderMapping(new Uri(Origin).Host,
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "site"), CoreWebView2HostResourceAccessKind.Deny);
            web.NavigationStarting += (s, a) => { a.Cancel = a.Uri != Origin + "/player.html"; };
            web.NewWindowRequested += (s, a) => { a.Handled = true; };
            web.DownloadStarting += (s, a) => { a.Cancel = true; };
            web.PermissionRequested += (s, a) => {
                // Only the station page and its YouTube frame may start the selected music.
                Uri uri;
                bool allow = a.PermissionKind == CoreWebView2PermissionKind.Autoplay &&
                    Uri.TryCreate(a.Uri, UriKind.Absolute, out uri) &&
                    (uri.GetLeftPart(UriPartial.Authority) == Origin ||
                     uri.GetLeftPart(UriPartial.Authority) == "https://www.youtube.com");
                a.SavesInProfile = false;
                a.State = allow ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            };
            web.WebMessageReceived += (s, a) => {
                if (stopping || a.Source != Origin + "/player.html") return;
                var status = a.TryGetWebMessageAsString();
                if (status == "ready") { ready = true; UpdatePlayer(); }
                Report(status);
            };
            web.ProcessFailed += (s, a) => Stop(true);
            web.NavigationCompleted += (s, a) => { if (!a.IsSuccess) Stop(true); };
            web.Navigate(Origin + "/player.html");
        }
        catch { Stop(true); }
    }

    async void ReadCommands()
    {
        try
        {
            while (!stopping)
            {
                var line = await Task.Run(() => Console.ReadLine());
                if (line == null || line == "stop") break;
                command = line;
                UpdatePlayer();
            }
            Stop(false);
        }
        catch { Stop(true); }
    }

    void UpdatePlayer()
    {
        if (!ready || command == null || stopping) return;
        var web = controller.CoreWebView2;
        web.IsMuted = !command.StartsWith("play|", StringComparison.Ordinal);
        web.PostWebMessageAsString(command);
    }

    void Stop(bool error)
    {
        if (stopping) return;
        stopping = true;
        if (error) Report("error");
        // Close outside WebView2's event callbacks.
        BeginInvoke(new Action(() => {
            try { if (controller != null) controller.Close(); }
            finally { Application.ExitThread(); }
        }));
    }
}
