using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in acceptance audit of the UI Toolkit My Profile screen (-sidneyProfileScreenAudit &lt;folder&gt; -sidneySaveDir &lt;dir&gt;; add
    /// -sidneyProfileStandalone to audit the panel alone in an empty scene, run with SidneyHarbor.Editor.SidTitleScreenRunner.Run; the folders must
    /// have no spaces in their path).  The account system is stood in for (SidProfileScreen's *Override hooks), so nothing real is created, changed
    /// or deleted.  Writes checks.txt and PNGs: the three approved frames as rendered (compared with the references by Tools/compare_profile.py), the
    /// button states, every modal and message, the layout against the frames' numbers, colours, what each control does, long names and bios, and
    /// the layout at other window shapes.</summary>
    public sealed class SidProfileScreenAudit : MonoBehaviour
    {
        readonly List<string> lines = new List<string>();
        string folder; int failures, errors;
        RenderTexture mainRt;
        readonly Dictionary<string, int> calls = new Dictionary<string, int>();
        Texture2D lastShot;
        void Count(string name) { calls.TryGetValue(name, out var n); calls[name] = n + 1; }
        int Calls(string name) { calls.TryGetValue(name, out var n); return n; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyProfileScreenAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Profile screen audit").AddComponent<SidProfileScreenAudit>();
        }

        void Awake()
        {
            try { folder = Path.GetFullPath(SidSave.Arg("-sidneyProfileScreenAudit")); Directory.CreateDirectory(folder); }
            catch (Exception e) { Debug.LogError("profile audit: " + e.Message); Application.Quit(2); return; }
            Application.logMessageReceived += Log; StartCoroutine(Guard());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) { errors++; lines.Add("ERROR " + message); Flush(); }
            else if (type == LogType.Warning && (message.Contains("UIElements") || message.Contains("UI Toolkit") || message.Contains("USS") || message.Contains("UXML") || message.Contains("theme") || message.Contains("font") || message.Contains("line-height")))
                lines.Add("WARN " + message);
        }
        void Flush() { try { File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); } catch { } }
        void Check(bool ok, string label) { lines.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Info(string text) { lines.Add("INFO " + text); Flush(); }

        /// <summary>A throw inside the run must not leave the editor in Play Mode with no result.</summary>
        IEnumerator Guard()
        {
            var run = Run();
            while (true)
            {
                bool more;
                try { more = run.MoveNext(); }
                catch (Exception e) { errors++; failures++; lines.Add("FAIL the audit threw: " + e); Flush(); Finish(); yield break; }
                if (!more) yield break;
                yield return run.Current;
            }
        }

        static SidProfileScreen S => SidProfileScreen.Current;
        static bool CanRender => SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null;
        static string Rgb(Color c) => Mathf.RoundToInt(c.r * 255) + "," + Mathf.RoundToInt(c.g * 255) + "," + Mathf.RoundToInt(c.b * 255);
        static bool Near(Color c, int r, int g, int b, float tol = 0.02f) => Mathf.Abs(c.r - r / 255f) < tol && Mathf.Abs(c.g - g / 255f) < tol && Mathf.Abs(c.b - b / 255f) < tol;
        IEnumerator Until(Func<bool> done, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!done() && Time.realtimeSinceStartup < end) yield return null; }
        IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
        IEnumerator Frames(int n = 3) { yield return null; yield return Wait(0.25f); }       // the buttons' 0.07 s transitions must have finished before a colour is read

        // ------------------------------------------------------------ the player the frames show
        sealed class Player
        {
            public string name = "JHON-SCOTT", bio = "I love oranges and sunny days, live laugh, love!, I love oranges and sunny days, live laugh, love!";
            public string avatar = "avatar:adventure_buddy";
            public int friends = 32, houses = 2, coins = 67231;
            public string nation = "CA";
            public bool verified;
            public DateTime since = new DateTime(2026, 11, 19);
        }
        Player player = new Player();
        string lastClaim, lastMotto, lastReset, lastPasswordArgs, lastDelete; bool signedOut, claimFails, mottoFails;
        DateTime? cooldown; Action pendingClaim;

        void Standin()
        {
            SidProfileScreen.DataOverride = () => new SidProfileScreen.Data
            {
                name = player.name, bio = player.bio, since = player.since, friends = player.friends, houses = player.houses, coins = player.coins,
                nationality = player.nation, verified = player.verified, avatar = SidProfileScreen.PassportPortrait(player.avatar),
            };
            SidProfileScreen.ClaimOverride = (name, done) => { lastClaim = name; Count("claim"); if (claimFails) done("“" + name + "” is already taken. How about “" + name + " 2”?"); else { player.name = name; done(null); } };
            SidProfileScreen.MottoOverride = (bio, done) => { lastMotto = bio; Count("motto"); if (mottoFails) done("The profile couldn't be saved. Check your connection."); else { player.bio = bio; done(null); } };
            SidProfileScreen.ResetOverride = (mail, done) => { lastReset = mail; Count("reset"); done(null); };
            SidProfileScreen.PasswordOverride = (a, b, c, done) =>
            {
                lastPasswordArgs = a + "|" + b + "|" + c; Count("password");
                done(a != "old-pass" ? "That password isn't right." : b.Length < 6 ? "Passwords need at least 6 characters." : b != c ? "The two passwords don't match." : null);
            };
            SidProfileScreen.DeleteOverride = (pass, done) => { lastDelete = pass; Count("delete"); done(pass == "right" ? null : "That password isn't right."); };
            SidProfileScreen.SignOutOverride = () => { signedOut = true; Count("signout"); };
            SidProfileScreen.CooldownOverride = done => done(cooldown, null);
            SidProfileScreen.CheckOverride = (name, done) => done(name.ToLowerInvariant().Contains("taken") ? SidAccount.Availability.Taken : SidAccount.Availability.Free,
                name.ToLowerInvariant().Contains("taken") ? "“" + name + "” is already taken. How about “" + name + " 2”?" : null);
        }

        // ------------------------------------------------------------ finding things
        VisualElement Design => S.Design;
        float Scale => Design.resolvedStyle.scale.value.x;
        /// <summary>A rectangle in design pixels (the 1920 x 1080 frame's own coordinates).</summary>
        Rect InDesign(VisualElement e)
        {
            var d = Design.worldBound; var r = e.worldBound; float k = Mathf.Max(0.0001f, d.width / 1920f);
            return new Rect((r.xMin - d.xMin) / k, (r.yMin - d.yMin) / k, r.width / k, r.height / k);
        }
        bool Matches(Rect r, float x, float y, float w, float h, float tol) =>
            Mathf.Abs(r.xMin - x) <= tol && Mathf.Abs(r.yMin - y) <= tol && Mathf.Abs(r.width - w) <= tol && Mathf.Abs(r.height - h) <= tol;
        void Expect(string name, string what, float x, float y, float w, float h, float tol = 1.5f)
        {
            var e = S.Element(name);
            if (e == null) { Check(false, what + " exists (" + name + ")"); return; }
            var r = InDesign(e);
            Check(Matches(r, x, y, w, h, tol), what + " sits where the frame has it (" + r.xMin.ToString("0.#") + "," + r.yMin.ToString("0.#") + " " + r.width.ToString("0.#") + "x" + r.height.ToString("0.#") + " vs " + x + "," + y + " " + w + "x" + h + ")");
        }
        Button Btn(string name) => S.Element(name) as Button;
        bool Press(string name) => SidProfileScreen.Press(S.Element(name));
        string Text(string name) => S.TextOf(name);
        bool Shown(string name) { var e = S.Element(name); return e != null && e.resolvedStyle.display != DisplayStyle.None && e.resolvedStyle.opacity > 0.01f; }
        Color Face(string button) => S.Element(button).Q(className: "pp-cbtn__face").resolvedStyle.backgroundColor;

        // ------------------------------------------------------------ run
        IEnumerator Run()
        {
            Standin();
            var cam = new GameObject("Audit camera").AddComponent<Camera>(); cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.80f, 0.70f, 0.80f);
            var host = new GameObject("Audit host");
            SidProfileScreen.Create(host.transform, () => Count("close"));
            yield return Until(() => S != null && S.Ready, 30);
            Check(S != null && S.Ready, "the UI Toolkit My Profile screen is up");
            if (S == null || !S.Ready) { Info("diagnosis: " + (S == null ? "SidProfileScreen.Current is null" : S.Diagnose())); Finish(); yield break; }
            if (CanRender)
            {
                mainRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "profile audit main" };
                var s0 = SidProfileScreen.PanelSettingsForAudit; s0.targetTexture = mainRt; s0.clearColor = true; s0.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null;
            }
            Info("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType);
            // Pin two intermediate poses: batch-mode asset loading can otherwise skip the short animation.
            S.PreviewMotionForAudit(0.45f, 0f);
            yield return null; yield return null;
            if (CanRender) Save(mainRt, "transition-wipe-1920x1080", false);
            S.PreviewMotionForAudit(1f, 0.78f);
            yield return null; yield return null;
            if (CanRender) Save(mainRt, "transition-card-1920x1080", false);
            S.ReplayEntranceForAudit();
            yield return Wait(1.1f); // finish the entrance before static frame comparisons

            yield return AuditFrames();
            if (Environment.GetCommandLineArgs().Contains("-sidneyProfileRenderOnly")) { Finish(); yield break; }
            yield return AuditContent();
            yield return AuditFlags();
            yield return AuditLayout();
            yield return AuditColours();
            yield return AuditStates();
            yield return AuditEdit();
            yield return AuditMore();
            yield return AuditLongValues();
            yield return AuditResolutions();
            yield return AuditScreenExit();
            Check(errors == 0, "zero runtime errors");
            Finish();
        }

        // ------------------------------------------------------------ the three frames, as rendered
        IEnumerator AuditFrames()
        {
            player.verified = false;
            S.Refresh(); yield return Wait(0.3f);
            yield return Shot("profile");
            player.verified = true;                                  // the Edit Profile and More Options frames show the gold badge
            S.Refresh();
            S.OpenEdit(); yield return Wait(0.4f);
            yield return Shot("edit");
            S.HideModal(); S.OpenMore(); yield return Wait(0.4f);
            yield return Shot("more");
            S.HideModal(); player.verified = false; S.Refresh(); yield return Wait(0.2f);
            Info("frames written: profile, edit, more (1920x1080)");
        }

        // ------------------------------------------------------------ what it says
        IEnumerator AuditContent()
        {
            Check(Text("pp-name") == "JHON-SCOTT", "the username is shown (\"" + Text("pp-name") + "\")");
            Check(Text("pp-bio").StartsWith("I love oranges"), "the bio is shown");
            Check(Text("pp-since") == "NOV 19 2026" && Text("pp-joined") == "November 19 2026", "member since, in the frame's two formats (" + Text("pp-since") + ", " + Text("pp-joined") + ")");
            Check(Text("pp-friends") == "32" && Text("pp-houses") == "2", "friends and total houses");
            Check(Text("pp-nation") == "Canadian" && Shown("pp-flag") && S.Element("pp-flag").resolvedStyle.backgroundImage.texture != null, "nationality: the word and the flag");
            Check(Text("pp-coins-text") == "67,231", "the coin balance has its thousands separator (" + Text("pp-coins-text") + ")");
            Check(Text("pp-passport") == "SINDNEY PASSPORT", "the band reads as in the frame");
            Check(Text("pp-about-label") == "About Me" && Text("pp-since-label") == "In Sidney Since" && Text("pp-friends-label") == "Friends" && Text("pp-nation-label") == "Nationality"
                && Text("pp-joined-label") == "In Sidney Since" && Text("pp-houses-label") == "Total Houses", "the labels read as in the frame");
            Check(SidProfileScreen.ShowPortrait && S.Element("pp-avatar-image").resolvedStyle.backgroundImage.texture == SidProfileScreen.PassportPortrait(player.avatar), "the passport shows the selected character portrait");
            foreach (var character in SidAvatarCatalog.Characters)
            {
                var expected = string.IsNullOrEmpty(character.passportPortrait) ? null : Resources.Load<Texture2D>(character.passportPortrait);
                Check((expected || character.id == "woodland_wanderer") && SidProfileScreen.PassportPortrait("avatar:" + character.id) == expected,
                    "passport portrait maps to " + character.name + " from its account profile id");
                Check(SidProfileScreen.PassportPortrait(SidAppearance.Of(character.id).Key) == expected,
                    "passport portrait maps to " + character.name + " from its saved appearance key");
            }
            player.avatar = "avatar:woodland_wanderer"; S.Refresh(); yield return null;
            Check(S.Element("pp-avatar-image").resolvedStyle.backgroundImage.texture == null,
                "Woodland Wanderer leaves the passport picture blank");
            player.avatar = "avatar:adventure_buddy"; S.Refresh(); yield return null;
            var firstPortrait = S.Element("pp-avatar-image").resolvedStyle.backgroundImage.texture;
            player.avatar = "avatar:" + (SidAvatarCatalog.Characters.Count > 1 ? SidAvatarCatalog.Characters[1].id : "");
            S.Refresh(); yield return null;
            Check(S.Element("pp-avatar-image").resolvedStyle.backgroundImage.texture == SidProfileScreen.PassportPortrait(player.avatar)
                && S.Element("pp-avatar-image").resolvedStyle.backgroundImage.texture != firstPortrait, "changing the selected avatar refreshes the passport portrait");
            player.avatar = "avatar:adventure_buddy"; S.Refresh();
            Check(S.Element("pp-avatar").resolvedStyle.display != DisplayStyle.None && Near(S.Element("pp-avatar").resolvedStyle.backgroundColor, 255, 253, 244) && Near(S.Element("pp-avatar").resolvedStyle.borderTopColor, 242, 201, 139), "...inside the cream frame with its peach outline");
            Check(!Shown("pp-badge"), "no gold badge while the email isn't verified");
            player.verified = true; S.Refresh(); yield return null;
            Check(Shown("pp-badge"), "the gold badge shows for a verified email");
            player.verified = false;

            player.bio = ""; player.nation = "ZZ"; player.friends = 0; player.houses = 0; S.Refresh(); yield return Wait(0.2f);
            Check(Text("pp-bio").StartsWith("No bio yet") && S.Element("pp-bio").ClassListContains("is-empty"), "an empty bio says so, in the label colour");
            Check(Text("pp-friends") == "0" && Text("pp-houses") == "0", "zero friends and houses show as 0");
            Check(!Shown("pp-flag"), "a code with no flag picture shows the word only (\"" + Text("pp-nation") + "\")");
            player.nation = ""; S.Refresh(); yield return null;
            Check(Text("pp-nation") == "Not set" && !Shown("pp-flag"), "no nationality shows \"Not set\"");
            player = new Player(); S.Refresh(); yield return Wait(0.2f);
        }

        // ------------------------------------------------------------ where things are (the frame's numbers)
        const float FlagW = SidProfileScreen.FlagBoxWidth, FlagH = SidProfileScreen.FlagBoxHeight;

        /// <summary>Every country has a flag picture, and the flag sits properly next to the word for flags of every shape.</summary>
        IEnumerator AuditFlags()
        {
            int have = 0; var lacking = new List<string>(); float widest = 0, narrowest = 99;
            foreach (var c in SidNationality.Countries)
            {
                var tex = Resources.Load<Texture2D>("UI/Flags/" + c.Key.ToLowerInvariant());
                if (tex) { have++; float r = (float)tex.width / tex.height; widest = Mathf.Max(widest, r); narrowest = Mathf.Min(narrowest, r); } else lacking.Add(c.Key);
            }
            Check(lacking.Count == 0, "every one of the " + SidNationality.Countries.Count + " countries has a flag picture (" + have + "; missing: " + (lacking.Count == 0 ? "none" : string.Join(",", lacking)) + ")");
            Info("flag shapes run from " + narrowest.ToString("0.00") + " to " + widest.ToString("0.00") + " (width / height)");
            // a flag of each shape, next to its word: 3:2 (Mexico), 2:1 (Canada), square (Switzerland), white with a disc (Japan), long name (Bosnia)
            foreach (var code in new[] { "MX", "CA", "CH", "JP", "NP", "GB", "BA", "NZ", "QA" })
            {
                player.nation = code; S.Refresh(); yield return Wait(0.3f);
                var word = Text("pp-nation"); var nation = InDesign(S.Element("pp-nation")); var flag = InDesign(S.Element("pp-flag")); var tex = S.Element("pp-flag").resolvedStyle.backgroundImage.texture;
                float shape = tex ? (float)tex.width / tex.height : 0;
                bool ok = Shown("pp-flag") && tex != null && Mathf.Abs(flag.width / flag.height - shape) < 0.08f
                    && flag.xMin - nation.xMax >= 9f && flag.xMin - nation.xMax <= 15f && Mathf.Abs(flag.center.y - nation.center.y) <= 2.5f
                    && flag.width <= FlagW + 0.5f && flag.height <= FlagH + 0.5f && Mathf.Max(flag.width, flag.height) >= 26f && flag.xMax <= 1466.5f;
                Check(ok, code + " (" + word + "): flag " + flag.width.ToString("0") + " x " + flag.height.ToString("0") + " in its own shape, " + (flag.xMin - nation.xMax).ToString("0") + " px after the word, level with it");
                if (code == "MX" || code == "CH" || code == "JP" || code == "BA" || code == "GB") if (CanRender) yield return Shot("flag-" + code.ToLowerInvariant());
            }
            player = new Player(); S.Refresh(); yield return Wait(0.2f);
        }

        IEnumerator AuditLayout()
        {
            Check(Mathf.Abs(Scale - 1f) < 0.001f, "at 1920 x 1080 the design box is shown 1:1");
            Expect("pp-card", "the card", 370, -1200, 1180, 2156);
            Expect("back-button", "Back", 400, 70, 164, 55);
            Expect("edit-button", "Edit Profile", 1144, 70, 188, 55);
            Expect("more-button", "More", 1356, 70, 164, 55);
            Expect("pp-band", "the passport band", 398, 173, 1124, 109);
            Expect("pp-avatar", "the portrait frame", 448, 312, 340, 340);
            Expect("pp-dash-1", "the first dashed rule", 826, 404, 636, 5);
            Expect("pp-dash-2", "the second dashed rule", 826, 543, 636, 5);
            Expect("pp-stamp", "the stamp", 1244, 671, 264, 264);
            Expect("pp-coins", "the balance chip", 1597, 73, 269, 76);
            Expect("plus-button", "the + button", 1798, 86, 48, 51);
            yield return null;
            // the two-line bio leaves the rules where the frame has them
            var bio = InDesign(S.Element("pp-bio"));
            Check(bio.height < 66f, "the two-line bio is " + bio.height.ToString("0") + " px high (the frame has room for 64)");
            // text stays in its box
            bool fits = true;
            foreach (var t in Design.Query<TextElement>().ToList())
            {
                if (string.IsNullOrEmpty(t.text) || t.resolvedStyle.display == DisplayStyle.None || t.ClassListContains("pp-bio") || t.name == "pp-name" || t.name == "pp-toast-text") continue;      // the username ends in "…" and the toast wraps, both by design (checked on their own)
                var m = t.MeasureTextSize(t.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                if (m.x > t.contentRect.width + 1.5f && t.contentRect.width > 0) { fits = false; Info("\"" + t.text + "\" is " + m.x.ToString("0") + " px in a " + t.contentRect.width.ToString("0") + " px box"); }
            }
            Check(fits, "every text fits its box");
            // the facts row does not run into the flag, nor the rows into each other
            var since = InDesign(S.Element("pp-since")); var friends = InDesign(S.Element("pp-friends")); var nation = InDesign(S.Element("pp-nation")); var flag = InDesign(S.Element("pp-flag"));
            Check(since.xMax < friends.xMin && friends.xMax < nation.xMin && nation.xMax < flag.xMin, "the three facts and the flag sit side by side without touching");
            Check(flag.xMin - nation.xMax >= 9f && flag.xMin - nation.xMax <= 15f && Mathf.Abs(flag.center.y - nation.center.y) <= 2.5f && flag.width <= FlagW + 0.5f && flag.height <= FlagH + 0.5f && flag.height >= 18f,
                "the flag follows the word 12 px after it, level with it, and is " + flag.width.ToString("0") + " x " + flag.height.ToString("0") + " (text is 24 px)");
        }

        // ------------------------------------------------------------ colours (sampled from the render, against the frame)
        IEnumerator AuditColours()
        {
            if (!CanRender || lastShot == null) { Info("colours: skipped (no graphics device)"); yield break; }
            yield return Shot("profile");
            Color At(int x, int y) => lastShot.GetPixel(x, 1080 - 1 - y);
            Check(Near(At(960, 800), 247, 244, 227, 0.012f), "the paper is #F7F4E3 (" + Rgb(At(960, 800)) + ")");
            Check(Near(At(375, 500), 46, 67, 98, 0.012f), "the card outline is navy #2E4362 (" + Rgb(At(375, 500)) + ")");
            Check(Near(At(100, 300), 133, 194, 249, 0.03f), "the backdrop is #85C2F9 (" + Rgb(At(100, 300)) + ")");
            Check(Near(At(430, 80), 248, 246, 231, 0.012f), "a button face is #F8F6E7 (" + Rgb(At(430, 80)) + ")");
            Check(Near(At(960, 938), 165, 165, 165, 0.02f), "the paper's lip is grey #A5A5A5 (" + Rgb(At(960, 940)) + ")");
            Check(Near(At(1610, 100), 255, 255, 255, 0.012f), "the balance chip is white (" + Rgb(At(1610, 100)) + ")");
            Check(Near(At(1806, 124), 42, 116, 211, 0.03f), "the + button is blue #2A74D3 (" + Rgb(At(1806, 124)) + ")");
            Check(Near(At(452, 480), 242, 201, 139, 0.02f), "the portrait outline is peach #F2C98B (" + Rgb(At(452, 480)) + ")");
        }

        // ------------------------------------------------------------ states of the buttons (forced classes, so no pointer is needed)
        IEnumerator AuditStates()
        {
            foreach (var name in new[] { "back-button", "edit-button", "more-button" })
            {
                var b = Btn(name);
                var normal = Face(name);
                b.AddToClassList("is-hover"); yield return Frames(); var hover = Face(name);
                b.RemoveFromClassList("is-hover"); b.AddToClassList("is-pressed"); yield return Frames(); var pressed = Face(name);
                float lipTop = b.Q(className: "pp-cbtn__face").resolvedStyle.top;
                b.RemoveFromClassList("is-pressed"); yield return Frames();
                Check(Near(normal, 248, 246, 231) && Near(hover, 255, 254, 243, 0.03f) && Near(pressed, 240, 238, 222, 0.03f), name + ": default / hover / pressed faces are " + Rgb(normal) + " / " + Rgb(hover) + " / " + Rgb(pressed));
                Check(lipTop >= 2.5f, name + ": pressed sinks onto the lip (face " + lipTop.ToString("0.#") + " px lower)");
                b.SetEnabled(false); yield return Frames();
                Check(b.resolvedStyle.opacity < 0.5f, name + ": disabled fades (opacity " + b.resolvedStyle.opacity.ToString("0.00") + ")");
                b.SetEnabled(true);
            }
            var plus = Btn("plus-button");
            plus.AddToClassList("is-hover"); yield return Frames(); var ph = Face("plus-button");
            plus.RemoveFromClassList("is-hover"); plus.AddToClassList("is-pressed"); yield return Frames(); var pp = Face("plus-button");
            plus.RemoveFromClassList("is-pressed"); yield return Frames();
            Check(Near(Face("plus-button"), 42, 116, 211, 0.02f) && Near(ph, 58, 133, 226, 0.03f) && Near(pp, 34, 102, 190, 0.03f), "plus: default / hover / pressed are blue / lighter / darker");
            // pictures of every state, side by side
            if (CanRender)
            {
                var all = new[] { "back-button", "edit-button", "more-button", "plus-button" };
                foreach (var state in new[] { "default", "hover", "pressed" })
                {
                    foreach (var n in all) { var b = Btn(n); b.RemoveFromClassList("is-hover"); b.RemoveFromClassList("is-pressed"); if (state != "default") b.AddToClassList("is-" + state); }
                    yield return Wait(0.25f);
                    yield return Shot("state-" + state);
                }
                foreach (var n in all) { var b = Btn(n); b.RemoveFromClassList("is-hover"); b.RemoveFromClassList("is-pressed"); }
            }
            // The + works without leaving this screen; Back is checked after the other routes.
            Press("plus-button"); yield return null;
            Check(Shown("pp-toast") && Text("pp-toast-text").StartsWith("Buying coins"), "+ says plainly that buying coins isn't available (\"" + Text("pp-toast-text") + "\")");
        }

        // ------------------------------------------------------------ Edit Profile
        void SetModalState(string name, string cls, bool on) { var e = S.Element(name); if (e == null) return; if (on) e.AddToClassList(cls); else e.RemoveFromClassList(cls); }

        IEnumerator AuditEdit()
        {
            player = new Player(); cooldown = null; claimFails = mottoFails = false; S.Refresh();
            Press("edit-button"); yield return Wait(0.3f);
            Check(S.OpenModal == SidProfileScreen.Modal.Edit && Shown("edit-modal") && Shown("pp-scrim"), "Edit Profile opens the modal over a shade");
            Expect("edit-modal", "the Edit Profile modal", 678, 205, 564, 529);
            Expect("user-box", "the username field", 710, 357, 500, 54);
            Expect("bio-box", "the bio field", 710, 491, 500, 114);
            Expect("edit-close", "Close", 710, 647, 239, 55);
            Expect("edit-apply", "Apply Changes", 971, 647, 239, 55);
            Expect("edit-x", "the cross", 1162, 238, 48, 51);
            Check(S.UserValue == "JHON-SCOTT" && S.BioValue.StartsWith("I love oranges"), "the fields start with the current username and bio");
            Check(Text("user-note") == "You can change your username once every two weeks", "the username hint reads as in the frame");
            Check(S.Element("pp-scrim").resolvedStyle.backgroundColor.a > 0.53f && S.Element("pp-scrim").resolvedStyle.backgroundColor.a < 0.56f, "the shade darkens the page like the design's 30% black (54.4% in linear colour space)");
            // the screen behind cannot be reached from the keyboard
            Check(!Btn("back-button").focusable && !Btn("edit-button").focusable, "nothing behind the modal takes the keyboard");
            // states of Close / Apply
            foreach (var name in new[] { "edit-close", "edit-apply", "edit-x" })
            {
                var b = Btn(name); var normal = Face(name);
                b.AddToClassList("is-hover"); yield return Frames(); var hover = Face(name);
                b.RemoveFromClassList("is-hover"); b.AddToClassList("is-pressed"); yield return Frames(); var pressed = Face(name);
                b.RemoveFromClassList("is-pressed"); yield return Frames();
                Check(normal != hover && hover != pressed, name + ": default / hover / pressed differ (" + Rgb(normal) + " / " + Rgb(hover) + " / " + Rgb(pressed) + ")");
            }
            // nothing changed: Apply just closes
            Press("edit-apply"); yield return Wait(0.3f);
            Check(S.OpenModal == SidProfileScreen.Modal.None && Calls("claim") == 0 && Calls("motto") == 0, "Apply Changes with nothing changed closes without saving");

            // Close / cross / Esc leave the account alone
            S.OpenEdit(); yield return Wait(0.2f); S.UserValue = "Somebody Else"; S.BioValue = "Not saved";
            Press("edit-close"); yield return Wait(0.2f);
            Check(S.OpenModal == SidProfileScreen.Modal.None && player.name == "JHON-SCOTT" && Text("pp-name") == "JHON-SCOTT", "Close discards what was typed");
            S.OpenEdit(); yield return Wait(0.2f); Press("edit-x"); yield return Wait(0.2f);
            Check(S.OpenModal == SidProfileScreen.Modal.None, "the cross closes it");
            S.OpenEdit(); yield return Wait(0.2f);
            bool used = SidGame.EscapeHandlers.Count > 0 && SidGame.EscapeHandlers[SidGame.EscapeHandlers.Count - 1]();
            yield return Wait(0.2f);
            Check(used && S.OpenModal == SidProfileScreen.Modal.None, "Esc closes the modal first (and says it used the key)");
            Check(Btn("back-button").focusable, "the screen takes the keyboard back");

            // the bio alone
            S.OpenEdit(); yield return Wait(0.2f);
            S.BioValue = "  Happiest   by the harbour  ";
            Press("edit-apply"); yield return Wait(0.3f);
            Check(Calls("motto") == 1 && lastMotto == "Happiest by the harbour" && Calls("claim") == 0, "a new bio is saved tidied (\"" + lastMotto + "\") and the username is not touched");
            Check(S.OpenModal == SidProfileScreen.Modal.None && Text("pp-bio") == "Happiest by the harbour" && Shown("pp-toast") && Text("pp-toast-text") == "Profile updated.", "the modal closes, the bio is shown and \"" + Text("pp-toast-text") + "\" is said");

            // a username that breaks the rules
            S.OpenEdit(); yield return Wait(0.2f);
            S.UserValue = "ab"; yield return Wait(0.2f);
            Check(Text("user-note").Contains("at least 3") && S.Element("user-box").ClassListContains("is-error") && S.Element("user-note").ClassListContains("is-error"), "a too-short username is refused as the player types: \"" + Text("user-note") + "\"");
            Press("edit-apply"); yield return Wait(0.2f);
            Check(S.OpenModal == SidProfileScreen.Modal.Edit && Calls("claim") == 0, "Apply Changes does not send it, and the modal stays open");
            // taken (live check, then the account refusing it)
            S.UserValue = "Taken Name"; yield return Wait(0.9f);
            Check(Text("user-note").Contains("already taken") && S.Element("user-box").ClassListContains("is-error"), "the live check says a held username is taken: \"" + Text("user-note") + "\"");
            // free
            S.UserValue = "Free Name"; yield return Wait(0.9f);
            Check(Text("user-note").Contains("is available") && S.Element("user-box").ClassListContains("is-good"), "...and a free one is available (green): \"" + Text("user-note") + "\"");
            // the account refuses (someone took it a moment ago): shown under the field, nothing saved, modal open, buttons usable again
            claimFails = true;
            Press("edit-apply"); yield return Wait(0.3f);
            Check(Calls("claim") == 1 && S.OpenModal == SidProfileScreen.Modal.Edit && Text("user-note").Contains("already taken") && S.Element("user-box").ClassListContains("is-error") && !S.Busy && Btn("edit-apply").enabledSelf,
                "a refusal from the account is shown under the username; the modal stays open and Apply works again");
            Check(player.name == "JHON-SCOTT" && Text("pp-name") == "JHON-SCOTT", "...and the profile still shows the old username");
            // success: the username, then the bio, in that order
            claimFails = false; S.BioValue = "Back at the harbour";
            Press("edit-apply"); yield return Wait(0.3f);
            Check(Calls("claim") == 2 && lastClaim == "Free Name" && Calls("motto") == 2 && lastMotto == "Back at the harbour", "a new username and bio are both saved (" + lastClaim + " / " + lastMotto + ")");
            Check(S.OpenModal == SidProfileScreen.Modal.None && Text("pp-name") == "Free Name" && Text("pp-bio") == "Back at the harbour", "the profile shows both new values");

            // the bio failing to save is said under the bio
            S.OpenEdit(); yield return Wait(0.2f); mottoFails = true; S.BioValue = "Won't save";
            Press("edit-apply"); yield return Wait(0.3f);
            Check(S.OpenModal == SidProfileScreen.Modal.Edit && Text("bio-note").Contains("couldn't be saved") && S.Element("bio-box").ClassListContains("is-error"), "a bio that can't be saved is said under the bio: \"" + Text("bio-note") + "\"");
            S.BioValue = "x"; yield return null;
            Check(Text("bio-note") == "" && !S.Element("bio-box").ClassListContains("is-error"), "typing again clears the message");
            mottoFails = false; S.HideModal(); yield return null;

            // the two-week rule: the username is locked and says when it opens again; the bio can still change
            player = new Player(); S.Refresh();
            cooldown = new DateTime(2026, 12, 17);
            S.OpenEdit(); yield return Wait(0.3f);
            Check(S.NameLocked && !S.Element("user-input").enabledSelf && S.Element("user-box").ClassListContains("is-locked"), "inside the two weeks the username field is locked");
            Check(Text("user-note") == "You can change your username again on December 17, 2026." && S.Element("user-note").ClassListContains("is-error"), "...and says when: \"" + Text("user-note") + "\"");
            if (CanRender) yield return Shot("edit-locked");
            int claims = Calls("claim"); S.BioValue = "Only the bio";
            Press("edit-apply"); yield return Wait(0.3f);
            Check(Calls("claim") == claims && lastMotto == "Only the bio" && S.OpenModal == SidProfileScreen.Modal.None, "the bio still saves while the username waits");
            cooldown = null;

            // busy: a slow answer locks the form, a second press is ignored
            S.OpenEdit(); yield return Wait(0.2f);
            Action finish = null;
            SidProfileScreen.MottoOverride = (bio, done) => { Count("slowMotto"); finish = () => { player.bio = bio; done(null); }; };
            S.BioValue = "Slow one";
            Press("edit-apply"); yield return Wait(0.1f);
            Check(S.Busy && Text("edit-apply-text") == "Saving…" && !Btn("edit-apply").enabledSelf && !Btn("edit-close").enabledSelf && !S.Element("bio-input").enabledSelf, "while saving the form is locked and says \"Saving…\"");
            if (CanRender) yield return Shot("edit-saving");
            Press("edit-apply"); S.ApplyEdit(); yield return null;
            Check(Calls("slowMotto") == 1, "pressing Apply again while saving sends nothing more");
            finish?.Invoke(); yield return Wait(0.2f);
            Check(!S.Busy && S.OpenModal == SidProfileScreen.Modal.None && Text("pp-bio") == "Slow one", "when the answer comes the modal closes");
            Standin();                                                // the stand-ins back to normal
            player = new Player(); S.Refresh(); yield return null;
        }

        // ------------------------------------------------------------ More Options and its dialogs
        IEnumerator AuditMore()
        {
            S.HideModal(); yield return null;
            Press("more-button"); yield return Wait(0.3f);
            Check(S.OpenModal == SidProfileScreen.Modal.More && Shown("more-modal"), "More opens More Options");
            Expect("more-modal", "the More Options modal", 686, 249, 570, 440);
            Expect("more-x", "the cross", 1176, 282, 48, 51);
            Expect("signout-button", "Sign Out", 770, 367, 402, 55);
            Expect("reset-button", "Email Me a Reset Link", 770, 440, 402, 55);
            Expect("password-button", "Change Password", 770, 513, 402, 55);
            Expect("delete-button", "Delete Account", 770, 602, 402, 55);
            Check(Text("signout-text") == "Sign Out" && Text("reset-text") == "Email Me a Reset Link" && Text("password-text") == "Change Password" && Text("delete-text") == "Delete Account" && Text("more-title") == "More Options", "the labels read as in the frame");
            var del = Btn("delete-button").Q(className: "pp-cbtn__face").resolvedStyle;
            Check(Near(del.borderTopColor, 133, 21, 1, 0.02f) && Near(Btn("delete-button").Q<Label>("delete-text").resolvedStyle.color, 133, 21, 1, 0.02f), "Delete Account is outlined and written in red #851501");
            foreach (var name in new[] { "signout-button", "reset-button", "password-button", "delete-button" })
            {
                var b = Btn(name); var normal = Face(name);
                b.AddToClassList("is-hover"); yield return Frames(); var hover = Face(name);
                b.RemoveFromClassList("is-hover"); b.AddToClassList("is-pressed"); yield return Frames(); var pressed = Face(name);
                b.RemoveFromClassList("is-pressed"); yield return Frames();
                Check(normal != hover && hover != pressed, name + ": default / hover / pressed differ");
            }

            // Email Me a Reset Link
            Press("reset-button"); yield return Wait(0.3f);
            Check(Calls("reset") == 1 && S.OpenModal == SidProfileScreen.Modal.None && Shown("pp-toast") && Text("pp-toast-text").StartsWith("A password reset link is on its way"), "the reset link is requested and the profile says so (\"" + Text("pp-toast-text") + "\")");
            if (CanRender) yield return Shot("toast");
            SidProfileScreen.ResetOverride = (mail, done) => { Count("reset"); done("No connection. Check your internet and try again."); };
            S.OpenMore(); yield return Wait(0.2f); Press("reset-button"); yield return Wait(0.3f);
            Check(S.Element("pp-toast").ClassListContains("is-error") && Text("pp-toast-text").StartsWith("No connection"), "a failure is said in red: \"" + Text("pp-toast-text") + "\"");

            // Sign Out asks first
            S.OpenMore(); yield return Wait(0.2f); Press("signout-button"); yield return Wait(0.3f);
            Check(S.OpenModal == SidProfileScreen.Modal.Dialog && Shown("dialog-modal") && Text("dialog-title") == "Sign Out?", "Sign Out asks \"Sign Out?\" first");
            if (CanRender) yield return Shot("signout");
            Press("dialog-cancel"); yield return Wait(0.2f);
            Check(!signedOut && S.OpenModal == SidProfileScreen.Modal.None, "Cancel leaves you signed in");
            S.OpenSignOut(); yield return Wait(0.2f); Press("dialog-confirm"); yield return Wait(0.2f);
            Check(signedOut && Calls("signout") == 1, "confirming signs out");
            S.HideModal();

            // Change Password
            S.OpenMore(); yield return Wait(0.2f); Press("password-button"); yield return Wait(0.3f);
            Check(S.OpenModal == SidProfileScreen.Modal.Dialog && Text("dialog-title") == "Change Password" && S.Element("password-current") != null && S.Element("password-new") != null && S.Element("password-again") != null, "Change Password asks for the current, new and confirmed password");
            Check(((TextField)S.Element("password-new")).isPasswordField, "the passwords are masked");
            if (CanRender) yield return Shot("password");
            ((TextField)S.Element("password-current")).value = "wrong"; ((TextField)S.Element("password-new")).value = "newpass1"; ((TextField)S.Element("password-again")).value = "newpass1";
            Press("dialog-confirm"); yield return Wait(0.3f);
            Check(Calls("password") == 1 && S.OpenModal == SidProfileScreen.Modal.Dialog && Text("dialog-note").Contains("isn't right") && !S.Busy, "a wrong current password is said under the fields: \"" + Text("dialog-note") + "\"");
            ((TextField)S.Element("password-current")).value = "old-pass"; ((TextField)S.Element("password-again")).value = "different";
            Press("dialog-confirm"); yield return Wait(0.3f);
            Check(Text("dialog-note").Contains("don't match"), "mismatched passwords are said: \"" + Text("dialog-note") + "\"");
            ((TextField)S.Element("password-again")).value = "newpass1";
            Press("dialog-confirm"); yield return Wait(0.3f);
            Check(lastPasswordArgs == "old-pass|newpass1|newpass1" && S.OpenModal == SidProfileScreen.Modal.None && Text("pp-toast-text") == "Password changed.", "a good change goes to the account and says \"Password changed.\"");

            // Delete Account
            S.OpenMore(); yield return Wait(0.2f); Press("delete-button"); yield return Wait(0.3f);
            Check(S.OpenModal == SidProfileScreen.Modal.Dialog && Text("dialog-title") == "Delete Account?" && Text("dialog-body").Contains("can't be undone"), "Delete Account warns that it can't be undone");
            if (CanRender) yield return Shot("delete");
            ((TextField)S.Element("password-delete")).value = "nope";
            Press("dialog-confirm"); yield return Wait(0.3f);
            Check(Calls("delete") == 1 && S.OpenModal == SidProfileScreen.Modal.Dialog && Text("dialog-note").Contains("isn't right") && !S.Busy, "a wrong password does not delete: \"" + Text("dialog-note") + "\"");
            Press("dialog-cancel"); yield return Wait(0.2f);
            Check(Calls("delete") == 1 && S.OpenModal == SidProfileScreen.Modal.None, "Cancel deletes nothing");
            S.HideModal(); yield return null;
        }

        // ------------------------------------------------------------ long names, long bios
        IEnumerator AuditLongValues()
        {
            player = new Player { name = new string('W', 20), bio = new string('W', 80), friends = 12345678, houses = 999, coins = 2000000000, nation = "NZ" };
            player.verified = true; S.Refresh(); yield return Wait(0.5f);
            var card = InDesign(S.Element("pp-card")); var name = InDesign(S.Element("pp-name")); var badge = InDesign(S.Element("pp-badge"));
            var m = ((TextElement)S.Element("pp-name")).MeasureTextSize(Text("pp-name"), 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
            Check(name.xMax <= badge.xMin, "a 20-letter username's box ends before the gold badge (" + name.xMax.ToString("0") + " < " + badge.xMin.ToString("0") + ")");
            Info("20 x W is " + m.x.ToString("0") + " px wide in a " + name.width.ToString("0") + " px box");
            var bio = InDesign(S.Element("pp-bio"));
            Check(bio.xMin >= 826 - 0.5f && bio.xMax <= 1466f + 0.5f, "an 80-letter bio with no spaces stays in its column (" + bio.xMin.ToString("0") + ".." + bio.xMax.ToString("0") + ")");
            var facts = InDesign(S.Element("pp-friends-label")); var dash2 = InDesign(S.Element("pp-dash-2"));
            Check(bio.yMax <= dash2.yMin + 1f, "...and above the second rule (bio ends " + bio.yMax.ToString("0") + ", rule at " + dash2.yMin.ToString("0") + ")");
            Check(dash2.yMin > 543f - 0.5f, "a taller bio pushes the rule and the facts down (" + dash2.yMin.ToString("0") + ")");
            var nation = InDesign(S.Element("pp-nation")); var flag = InDesign(S.Element("pp-flag"));
            Check(nation.xMax <= flag.xMin - 8f && flag.xMax <= 1466.5f && nation.width <= 250.5f, "a long nationality (\"" + Text("pp-nation") + "\") stays clear of its flag and inside the column (" + nation.xMin.ToString("0") + ".." + flag.xMax.ToString("0") + ")");
            var coins = InDesign(S.Element("pp-coins-text")); var plus = InDesign(S.Element("plus-button"));
            Check(coins.xMax <= plus.xMin, "a ten-digit balance stays left of the + button");
            var friendsV = InDesign(S.Element("pp-friends"));
            Check(friendsV.xMax <= InDesign(S.Element("pp-nation-label")).xMin, "an eight-digit friend count stays clear of Nationality (" + Text("pp-friends") + ")");
            if (CanRender) yield return Shot("long");
            var all = Design.Query<VisualElement>().ToList();
            Check(card.xMin >= 369f, "the card is in place");
            // very long text in the modal fields cannot leave the fields
            S.OpenEdit(); yield return Wait(0.2f);
            S.UserValue = new string('M', 40); yield return Wait(0.2f);
            Check(S.UserMaxLength == SidNametag.Max, "the username field takes at most " + SidNametag.Max + " characters (" + S.UserMaxLength + ")");
            S.BioValue = new string('W', 200);
            Check(S.BioMaxLength == SidAccount.MottoMax, "the bio field takes at most " + SidAccount.MottoMax + " characters (" + S.BioMaxLength + ")");
            if (CanRender) yield return Shot("edit-long");
            S.HideModal();
            // a long email address in the reset message
            SidProfileScreen.ResetOverride = (mail, done) => done(null);
            S.Toast("A password reset link is on its way to " + new string('a', 60) + "@a-very-long-domain-name.example.com.");
            yield return Wait(0.3f);
            var toast = InDesign(S.Element("pp-toast-text"));
            Check(toast.xMin >= 0 && toast.xMax <= 1920f, "a long email in a message stays on screen (" + toast.xMin.ToString("0") + ".." + toast.xMax.ToString("0") + ")");
            player = new Player(); S.Refresh(); yield return null;
        }

        // ------------------------------------------------------------ other window shapes
        IEnumerator AuditResolutions()
        {
            if (!CanRender) { Info("resolutions: skipped (no graphics device)"); yield break; }
            var settings = SidProfileScreen.PanelSettingsForAudit;
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(2560, 1080), new Vector2Int(1024, 768), new Vector2Int(1280, 1024), new Vector2Int(960, 540), new Vector2Int(800, 600), new Vector2Int(3840, 2160) })
            {
                string label = size.x + "x" + size.y;
                var rt = new RenderTexture(size.x, size.y, 24, RenderTextureFormat.ARGB32) { name = "profile audit " + label };
                settings.targetTexture = rt; settings.clearColor = true; settings.colorClearValue = new Color(0.80f, 0.70f, 0.80f, 1);
                yield return null; yield return null; yield return Wait(0.3f);
                var root = S.Root.worldBound; var design = Design.worldBound;
                Check(design.xMin >= root.xMin - 1f && design.xMax <= root.xMax + 1f && (design.yMin >= root.yMin - 1f && design.yMax <= root.yMax + 1f), label + ": the whole 1920 x 1080 design is inside the screen (panel " + root.width.ToString("0") + "x" + root.height.ToString("0") + ", scale " + Scale.ToString("0.00") + ")");
                Check(Mathf.Abs(design.center.x - root.center.x) < 1.5f && Mathf.Abs(design.center.y - root.center.y) < 1.5f, label + ": it is centred");
                // nothing important lies outside the screen, and the two panels of the frame do not touch
                bool inside = true;
                foreach (var name in new[] { "back-button", "edit-button", "more-button", "pp-avatar", "pp-name", "pp-bio", "pp-stamp", "pp-coins", "plus-button", "pp-since", "pp-joined", "pp-houses" })
                {
                    var r = S.Element(name).worldBound;
                    if (r.xMin < root.xMin - 1f || r.xMax > root.xMax + 1f || r.yMin < root.yMin - 1f || r.yMax > root.yMax + 1f) { inside = false; Info(label + ": " + name + " is off screen"); }
                }
                Check(inside, label + ": every control and fact is on screen");
                var card = S.Element("pp-card").worldBound; var coins = S.Element("pp-coins").worldBound;
                Check(coins.xMin >= card.xMax - 0.5f, label + ": the balance chip does not run onto the card");
                Check(card.yMin <= root.yMin + 0.5f, label + ": the card runs off the top as in the frame");
                bool fits = true;
                foreach (var t in Design.Query<TextElement>().ToList())
                {
                    if (string.IsNullOrEmpty(t.text) || t.resolvedStyle.display == DisplayStyle.None || t.ClassListContains("pp-bio") || t.name == "pp-name" || t.name == "pp-toast-text") continue;      // the username ends in "…" and the toast wraps, both by design (checked on their own)
                    var m = t.MeasureTextSize(t.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                    if (m.x > t.contentRect.width + 1.5f && t.contentRect.width > 0) { fits = false; Info(label + ": \"" + t.text + "\" is " + m.x.ToString("0") + " px in a " + t.contentRect.width.ToString("0") + " px box"); }
                }
                Check(fits, label + ": every text fits its box");
                if (size.x != 1920) { yield return SaveTexture(rt, "resolution-" + label); }
                // with the modal up, too
                S.OpenEdit(); yield return null; yield return null; yield return Wait(0.2f);
                var modal = S.Element("edit-modal").worldBound;
                Check(modal.xMin >= root.xMin && modal.xMax <= root.xMax && modal.yMin >= root.yMin && modal.yMax <= root.yMax, label + ": the Edit Profile modal is inside the screen");
                if (size.x == 1024 || size.x == 2560) yield return SaveTexture(rt, "resolution-" + label + "-edit");
                S.HideModal();
                settings.targetTexture = mainRt;
                rt.Release(); Destroy(rt);
                yield return null;
            }
        }

        IEnumerator AuditScreenExit()
        {
            int before = Calls("close");
            Press("back-button");
            yield return Wait(1.1f);
            Check(Calls("close") == before + 1, "Back closes the profile after the return animation");

            var next = SidProfileScreen.Create(new GameObject("Profile Esc audit host").transform, () => Count("close"));
            yield return Until(() => next && next.Ready, 5f);
            yield return Wait(1.1f);
            before = Calls("close");
            bool used = SidGame.EscapeHandlers.Count > 0 && SidGame.EscapeHandlers[SidGame.EscapeHandlers.Count - 1]();
            yield return Wait(1.1f);
            Check(used && Calls("close") == before + 1, "Esc closes the profile after the return animation");
        }

        // ------------------------------------------------------------ capture
        IEnumerator Shot(string name)
        {
            if (!CanRender || mainRt == null) yield break;
            yield return Wait(0.3f);
            yield return null; yield return null;
            Save(mainRt, name + "-1920x1080", true);
        }
        IEnumerator SaveTexture(RenderTexture rt, string name) { yield return null; yield return null; Save(rt, name, false); }
        void Save(RenderTexture rt, string name, bool keep)
        {
            var old = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
            RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
            if (keep) { if (lastShot) Destroy(lastShot); lastShot = tex; } else Destroy(tex);
        }

        void Finish()
        {
            lines.Add("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Flush();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#else
            Application.Quit(failures == 0 ? 0 : 1);
#endif
        }
    }
}
