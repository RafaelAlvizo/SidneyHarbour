using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in first-adventure mailbox acceptance checks with an isolated save directory.</summary>
    public sealed class SidMailboxCreationAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder;
        int failures, errors;
        bool finished;
        SidGame Game => SidGame.I;
        SidHousing Housing => SidHousing.I;
        bool Playing => Game && Game.Started && Game.Mode == SidGame.GameMode.Play;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyMailboxCreationAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("First-adventure mailbox checks").AddComponent<SidMailboxCreationAudit>();
        }
        void Awake()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyMailboxCreationAudit"));
            Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log;
            StartCoroutine(Run());
            StartCoroutine(Watchdog());
        }
        void OnDestroy() { Application.logMessageReceived -= Log; }
        void Log(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception) return;
            errors++; Write("ERROR " + message);
        }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        IEnumerator Until(System.Func<bool> predicate, float seconds = 30)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!predicate() && Time.realtimeSinceStartup < end) yield return null;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(300);
            if (!finished) { Check(false, "mailbox tour completes within five minutes"); Finish(); }
        }
        void Finish()
        {
            finished = true;
            Write("RESULT " + (failures == 0 && errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors);
            Application.Quit(failures == 0 && errors == 0 ? 0 : 1);
        }
        int MailboxCount()
        {
            return FindObjectsByType<Transform>(FindObjectsSortMode.None).Count(t =>
                (t.name == "mailbox_post" || t.name == "Your mailbox") && t.GetComponentInChildren<Renderer>());
        }

        public static IEnumerator CaptureAuthoredFrontage(SidHousing housing, string id, string output, System.Action<bool, string> check)
        {
            var layout = (Dictionary<string, object>)SidneyJson.Parse(Resources.Load<TextAsset>("sidney_layout").text);
            var sources = layout.L("props").OfType<Dictionary<string, object>>().ToArray();
            var plot = housing.Plot(id); var post = housing.AuthoredMailbox(plot);
            var source = sources.FirstOrDefault(p => p.S("housing_plot") == id);
            if (id.StartsWith("layout:", System.StringComparison.Ordinal) && int.TryParse(id.Substring(7), out var index) && index >= 0 && index < sources.Length)
            {
                source = sources[index];
                var props = GameObject.Find("Sidney (town)").transform.Find("Props");
                post = props.Cast<Transform>().Where(t => t.name == "mailbox_post").OrderBy(t => (t.position - source.V3("pos")).sqrMagnitude).FirstOrDefault();
                if (post) plot = new SidHousePlot { id = id, center = new Vector2(post.position.x, post.position.z), yaw = source.F("yaw"), groundY = post.position.y };
                check(post && !housing.plots.Any(p => housing.AuthoredMailbox(p) == post), "scenery mailbox keeps its existing ownership: " + id);
            }
            check(plot != null && post && source != null, "requested authored mailbox exists: " + id);
            if (plot == null || !post || source == null) yield break;
            check(Vector3.Distance(post.position, source.V3("pos")) < .01f, "runtime mailbox uses the saved frontage position: " + id + " " + post.position.ToString("F3"));
            var rig = SidCamera.I; var cam = rig.cam;
            var position = cam.transform.position; var rotation = cam.transform.rotation; float fov = cam.fieldOfView;
            bool enabled = rig.enabled; var mode = rig.mode;
            var previous = cam.targetTexture; var active = RenderTexture.active;
            var rt = RenderTexture.GetTemporary(960, 640, 24, RenderTextureFormat.ARGB32);
            Texture2D image = null;
            Directory.CreateDirectory(output);
            try
            {
                rig.enabled = false; cam.fieldOfView = 55;
                foreach (var angle in new[] { "front", "side" })
                {
                    var at = post.position + plot.Right * 3.5f + plot.Forward * (angle == "front" ? 3.5f : .35f) + Vector3.up * 2.8f;
                    var look = post.position + Vector3.up * .55f;
                    cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
                    yield return null;
                    cam.targetTexture = rt; cam.Render(); RenderTexture.active = rt;
                    image = new Texture2D(960, 640, TextureFormat.RGB24, false);
                    image.ReadPixels(new Rect(0, 0, 960, 640), 0, 0); image.Apply();
                    File.WriteAllBytes(Path.Combine(output, "mailbox-" + id.Replace(':', '_') + "-" + angle + ".png"), image.EncodeToPNG());
                    Destroy(image); image = null;
                }
            }
            finally
            {
                cam.targetTexture = previous; RenderTexture.active = active;
                cam.transform.SetPositionAndRotation(position, rotation); cam.fieldOfView = fov;
                rig.mode = mode; rig.enabled = enabled;
                RenderTexture.ReleaseTemporary(rt); if (image) Destroy(image);
            }
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            var requested = SidSave.Arg("-sidneyMailboxPlots");
            var choices = string.IsNullOrEmpty(requested) ? new List<string>() : requested.Split(',').Where(id => !id.StartsWith("layout:", System.StringComparison.Ordinal)).ToList();
            for (int adventure = 0; adventure < (choices.Count == 0 ? 4 : choices.Count); adventure++)
            {
                if (Game.Started) { Game.QuitToMenu(); yield return new WaitForSecondsRealtime(1); }
                Game.NewGame("Mailbox test " + adventure, new SidLook { modelId = SidLooks.DefaultModel });
                yield return Until(() => Playing);
                Check(Playing, "fresh adventure starts: " + adventure);
                if (!Playing) { Finish(); yield break; }
                SidWorld.I.clockRunning = false;
                SidSave.State.minutes = 660;
                if (choices.Count == 0)
                {
                    var mapped = Housing.plots.Select(p => new { plot = p, post = Housing.AuthoredMailbox(p) }).ToList();
                    var retained = mapped.Where(m => m.post).ToList();
                    Check(retained.Count > 0 && retained.Select(m => m.post).Distinct().Count() == retained.Count,
                        "each existing mailbox belongs to at most one lot across " + Housing.plots.Count + " plots");
                    var sidewalk = retained.FirstOrDefault(m => (m.post.position - m.plot.World(-1.35f, m.plot.size.y / 2 - .35f)).sqrMagnitude > 9f);
                    var near = retained.FirstOrDefault(m => (m.post.position - m.plot.World(-1.35f, m.plot.size.y / 2 - .35f)).sqrMagnitude <= 9f);
                    var empty = mapped.FirstOrDefault(m => !m.post);
                    Check(sidewalk != null && near != null && empty != null, "real scene covers sidewalk, nearby and missing mailbox cases");
                    if (sidewalk == null || near == null || empty == null) { Finish(); yield break; }
                    choices.Add(sidewalk.plot.id); choices.Add(near.plot.id); choices.Add(empty.plot.id); choices.Add(sidewalk.plot.id);
                    Write("INFO existing mailboxes matched to lots: " + retained.Count);
                }
                var plot = Housing.Plot(choices[adventure]);
                var post = Housing.AuthoredMailbox(plot);
                int before = MailboxCount();
                var view = Housing.View(plot);
                Game.Interact(view.prompt);
                yield return Until(() => SidHousingClaim.IsOpen, 3);
                SidHousingClaim.Current?.Abort();
                yield return Until(() => !SidHousingClaim.IsOpen && Playing, 3);
                Check(Housing.Owned == null && MailboxCount() == before, "cancelling preview does not create a mailbox: " + adventure);
                Game.Interact(view.prompt);
                yield return Until(() => SidHousingClaim.IsOpen, 3);
                Check(SidHousingClaim.Current && SidHousingClaim.Current.TestConfirm(), "real house confirmation succeeds: " + plot.id);
                yield return Until(() => Playing && !Housing.Building && Housing.Mine != null);
                Check(Housing.Mine != null, "home is created: " + adventure);
                if (Housing.Mine == null) { Finish(); yield break; }
                for (int load = 0; load < 2; load++)
                {
                    yield return new WaitForSecondsRealtime(1);
                    var home = Housing.Mine;
                    var created = home.root.transform.Find("Your mailbox");
                    Check(post ? !created && post.gameObject.activeInHierarchy : created != null,
                        "reuse existing post or create only when absent: adventure " + adventure + " load " + load);
                    Check(MailboxCount() == before + (post ? 0 : 1), "exactly the expected mailbox count after build/reload: " + adventure + "/" + load);
                    Check(home.mailbox && home.mailbox.Available && SidQuests.Where("mailbox") == (Vector3?)home.mailbox.transform.position,
                        "mail interaction and quest target stay enabled: " + adventure + "/" + load);
                    if (post) Check(Vector3.Distance(home.mailbox.transform.position, post.position + Vector3.up) < .02f,
                        "mail prompt is attached to the retained post: " + adventure + "/" + load);
                    SidSave.State.flags.Remove("read_letter");
                    Game.Interact(home.mailbox);
                    Check(Game.Mode == SidGame.GameMode.Window, "mailbox opens welcome letter: " + adventure + "/" + load);
                    SidWindows.CloseAll(); Game.Resume();
                    Check(home.door && home.door.target && home.ctx != null && home.furniture, "home interior and furnishings retained");
                    if (load == 0 && !string.IsNullOrEmpty(requested))
                        yield return CaptureAuthoredFrontage(Housing, plot.id, folder, Check);
                    if (load == 0)
                    {
                        Game.SaveNow(false); Game.QuitToMenu();
                        yield return new WaitForSecondsRealtime(1);
                        Game.Continue(); yield return Until(() => Playing);
                        Check(Playing, "saved home reloads: " + adventure);
                    }
                }
            }
            if (!string.IsNullOrEmpty(requested))
                foreach (var id in requested.Split(',').Where(id => id.StartsWith("layout:", System.StringComparison.Ordinal)))
                    yield return CaptureAuthoredFrontage(Housing, id, folder, Check);
            Check(errors == 0, "no Unity errors or exceptions");
            Finish();
        }
    }
}
