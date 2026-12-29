using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using UnityEngine;
using D = System.Collections.Generic.Dictionary<string, object>;

namespace SidneyHarbor.Game
{
    // One visible, game-owned Windows player per broadcast. The pipes carry only
    // validated YouTube IDs, controls and status, never credentials or media.
    internal sealed class SidYouTubePlayer : IDisposable
    {
        Process child;
        volatile string report = "loading";
        string sent, selection;
        bool dismissed;

        internal string Update(D source, bool paused, bool repeat, int volume, out string detail)
        {
            detail = "";
            if (dismissed) return report;
            try
            {
                if (child == null)
                {
                    if (paused) return "paused";
                    string list = source.S("playlistId"), videos = source.S("videoIds");
                    if (Regex.IsMatch(list, @"\A[A-Za-z0-9_-]{10,100}\z")) selection = "|list|" + list;
                    else if (Regex.IsMatch(videos, @"\A[A-Za-z0-9_-]{11}(,[A-Za-z0-9_-]{11}){0,49}\z"))
                        selection = "|videos|" + videos;
                    else throw new InvalidDataException();
                    string exe = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "HarbourRadio", "HarbourRadio.exe"));
                    if (!File.Exists(exe))
                    {
                        dismissed = true;
                        return report = "unsupported";
                    }
                    using (var game = Process.GetCurrentProcess())
                    {
                        var start = new ProcessStartInfo(exe, game.Id.ToString())
                        {
                            WorkingDirectory = Path.GetDirectoryName(exe), UseShellExecute = false,
                            RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true
                        };
                        child = Process.Start(start);
                    }
                    child.OutputDataReceived += (_, e) => { if (!string.IsNullOrEmpty(e.Data)) report = e.Data; };
                    child.BeginOutputReadLine();
                }
                if (child.HasExited)
                {
                    dismissed = true;
                    if (report != "error") report = "closed";
                    Dispose();
                    return report;
                }

                string command = (paused ? "pause" : "play") + "|" + volume + "|" + (repeat ? "1" : "0") + selection;
                if (sent != command)
                {
                    child.StandardInput.WriteLine(command);
                    child.StandardInput.Flush();
                    sent = command;
                }
                return report;
            }
            catch (Exception)
            {
                dismissed = true;
                Dispose();
                detail = "Could not start or contact the YouTube player.";
                return report = "error";
            }
        }

        public void Dispose()
        {
            if (child == null) return;
            // The companion closes on EOF, even if the game terminates unexpectedly.
            try { child.StandardInput.Close(); } catch (Exception) { }
            child.Dispose();
            child = null;
        }
    }
}
