using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in (-sidneyAgeAudit &lt;dir&gt; -sidneySaveDir &lt;dir&gt;) checks of the age screening of account registration:
    /// eligible, under-age, incomplete and invalid answers, the 18th-birthday boundary, and that nothing reaches the server for
    /// someone under age.  Writes checks.txt.</summary>
    public sealed class SidAgeAudit : MonoBehaviour
    {
        string folder; readonly List<string> lines = new List<string>(); int failures; bool finished;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyAgeAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Age screening checks").AddComponent<SidAgeAudit>();
        }
        void Awake() { StartCoroutine(Watch()); folder = Path.GetFullPath(SidSave.Arg("-sidneyAgeAudit")); Directory.CreateDirectory(folder); StartCoroutine(Run()); }
        IEnumerator Watch() { yield return new WaitForSecondsRealtime(120); if (!finished) { Check(false, "completes in time"); Finish(); } }
        void Write(string line) { lines.Add(line); File.WriteAllLines(Path.Combine(folder, "checks.txt"), lines); }
        void Check(bool ok, string label) { if (!ok) failures++; Write((ok ? "PASS " : "FAIL ") + label); }
        void Finish() { if (finished) return; finished = true; Write("RESULT " + (failures == 0 ? "PASS" : "FAIL") + " failures=" + failures); Application.Quit(failures == 0 ? 0 : 1); }

        static string Mdy(DateTime d) => d.Month.ToString("00") + " / " + d.Day.ToString("00") + " / " + d.Year;
        static SidAccount.AgeResult R(string text) => SidAccount.AgeCheck(text, out _, out _);


        static bool Visible(GameObject g)
        {
            if (!g || !g.activeInHierarchy) return false;
            foreach (var cg in g.GetComponentsInParent<CanvasGroup>()) if (cg.alpha < 0.01f) return false;
            return true;
        }
        static Button Btn(string name) => SidUI.RootRT ? SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => Visible(b.gameObject) && (b.name == name || b.name == "Button " + name)) : null;
        static InputField Fld(string caption) => SidUI.RootRT ? SidUI.RootRT.GetComponentsInChildren<InputField>().FirstOrDefault(f => Visible(f.gameObject) && f.name == "Field " + caption) : null;
        static bool Says(string part) => SidUI.RootRT && SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => Visible(t.gameObject) && t.text.Contains(part));
        const string Dob = "Date of birth (month / day / year)";
        IEnumerator Frames(int n = 8) { for (int i = 0; i < n; i++) yield return null; }
        IEnumerator FillAndSubmit(string tag, string email, string dob)
        {
            Fld("Nametag").text = tag; Fld("Email").text = email; Fld("Password").text = "secret123"; Fld("Confirm password").text = "secret123"; Fld(Dob).text = dob;
            Btn("Create my account").onClick.Invoke();
            yield return Frames(30);
        }

        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(3);
            var today = DateTime.UtcNow.Date;
            Check(SidAccount.MinAge == 18, "the minimum age is 18");

            // ---- eligible
            Check(R("04 / 27 / 1990") == SidAccount.AgeResult.Adult, "an adult born in 1990 may continue");
            Check(R("4-27-1990") == SidAccount.AgeResult.Adult && R("4.27.1990") == SidAccount.AgeResult.Adult && R(" 04 27 1990 ") == SidAccount.AgeResult.Adult, "the usual separators are all understood");
            Check(R(Mdy(today.AddYears(-18))) == SidAccount.AgeResult.Adult, "someone who turns 18 today may continue");
            Check(SidAccount.AgeCheck(Mdy(today.AddYears(-18)), out long since, out _) == SidAccount.AgeResult.Adult && since > 0 && since <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                "the only thing kept is the month they turned 18, never in the future (" + since + ")");

            // ---- under age
            Check(R(Mdy(today.AddYears(-18).AddDays(1))) == SidAccount.AgeResult.Minor, "someone who turns 18 tomorrow is refused");
            Check(R(Mdy(today.AddYears(-12))) == SidAccount.AgeResult.Minor && R(Mdy(today.AddYears(-1))) == SidAccount.AgeResult.Minor, "children are refused");
            Check(SidAccount.AgeCheck(Mdy(today.AddYears(-10)), out long none, out _) == SidAccount.AgeResult.Minor && none == 0, "a refused answer produces no age record");

            // ---- incomplete or invalid
            string p;
            Check(SidAccount.AgeCheck("", out _, out p) == SidAccount.AgeResult.Invalid && !string.IsNullOrEmpty(p), "an empty answer asks for the date: \"" + p + "\"");
            Check(R("   ") == SidAccount.AgeResult.Invalid, "blank spaces are incomplete");
            Check(R("04 / 27") == SidAccount.AgeResult.Invalid && R("1990") == SidAccount.AgeResult.Invalid, "a partial date is incomplete");
            Check(R("13 / 01 / 1990") == SidAccount.AgeResult.Invalid && R("02 / 30 / 1990") == SidAccount.AgeResult.Invalid && R("00 / 10 / 1990") == SidAccount.AgeResult.Invalid, "impossible dates are invalid");
            Check(R("04 / 27 / 90") == SidAccount.AgeResult.Invalid && R("04 / 27 / 1800") == SidAccount.AgeResult.Invalid, "two-digit and absurd years are invalid");
            Check(SidAccount.AgeCheck(Mdy(today.AddDays(5)), out _, out p) == SidAccount.AgeResult.Invalid && p.Contains("future"), "a date in the future is invalid: \"" + p + "\"");
            Check(R("abc") == SidAccount.AgeResult.Invalid && R(null) == SidAccount.AgeResult.Invalid, "text and nothing at all are invalid");
            Check(R("02 / 29 / 2000") == SidAccount.AgeResult.Adult, "a leap-day birthday is handled");

            // ---- registering: under age and invalid answers stop before anything is sent
            SidAccount.AgeBlock = null; string said = "unset"; bool got = false;
            SidAccount.Register("Age Tester", "age.audit@example.invalid", "secret123", "secret123", Mdy(today.AddYears(-10)), false, e => { said = e; got = true; });
            for (int i = 0; i < 120 && !got; i++) yield return null;
            Check(got && said == null && SidAccount.AgeBlock == SidAccount.AgeMessage && !SidAccount.SignedIn, "an under-age registration ends at the restriction message, nobody is signed in");
            Check(SidAccount.AgeMessage.Contains("18"), "and the message says why: \"" + SidAccount.AgeMessage + "\"");
            SidAccount.AgeBlock = null; got = false; said = "unset";
            SidMenu.RefreshMain();
            SidAccount.Register("Age Tester", "age.audit@example.invalid", "secret123", "secret123", "", false, e => { said = e; got = true; });
            for (int i = 0; i < 120 && !got; i++) yield return null;
            Check(got && !string.IsNullOrEmpty(said) && SidAccount.AgeBlock == null && !SidAccount.SignedIn, "an empty date is refused with a message and is not a restriction (" + said + ")");
            got = false; said = "unset";
            SidAccount.Register("Age Tester", "age.audit@example.invalid", "secret123", "secret123", "31 / 31 / 1990", false, e => { said = e; got = true; });
            for (int i = 0; i < 120 && !got; i++) yield return null;
            Check(got && !string.IsNullOrEmpty(said) && !SidAccount.SignedIn, "an invalid date is refused with a message (" + said + ")");

            // ---- the real screens: the login screen's Sign Up, then the title's Create account card
            for (int i = 0; i < 300 && !(SidLoginScreen.Current != null && SidLoginScreen.Current.Ready); i++) yield return null;
            Check(SidLoginScreen.Current != null && SidLoginScreen.Current.Ready, "the login screen is on the title (accounts are on)");
            if (SidLoginScreen.Current != null && SidLoginScreen.Current.Press("signup-button")) yield return Frames();
            for (int i = 0; i < 300 && !Btn("Tab Create account"); i++) yield return null;
            Check(Btn("Tab Create account") != null, "Sign Up opens the Create account form (accounts are on)");
            if (Btn("Tab Create account") != null)
            {
                Btn("Tab Create account").onClick.Invoke(); yield return Frames();
                Check(Fld(Dob) != null && Says("18 or older") && Says("don't keep your birth date"), "Create account asks for the date of birth and explains it");
                yield return Frames(4);
                Canvas.ForceUpdateCanvases();
                RectTransform Find(string n) => SidUI.RootRT.GetComponentsInChildren<RectTransform>().FirstOrDefault(t => Visible(t.gameObject) && t.name == n);
                Rect Bounds(RectTransform t) { var c = new Vector3[4]; t.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
                var card = Find("Account card");
                if (card)
                {
                    Rect cb = Bounds(card), root = Bounds(SidUI.RootRT);
                    Write("INFO window " + Screen.width + "x" + Screen.height + " card x " + cb.xMin.ToString("0") + ".." + cb.xMax.ToString("0") + " y " + cb.yMin.ToString("0") + ".." + cb.yMax.ToString("0")
                        + " | screen " + root.width.ToString("0") + "x" + root.height.ToString("0"));
                    Check(cb.xMin >= root.xMin && cb.xMax <= root.xMax && cb.yMin >= root.yMin && cb.yMax <= root.yMax, "the registration card is centred and fully inside the screen");
                }
                else Check(false, "the card was found for the layout check");
                string u = "age-audit-" + Guid.NewGuid().ToString("N").Substring(0, 6) + "@example.invalid";

                yield return FillAndSubmit("Age Tester", u, "");
                Check(Fld(Dob) != null && Says("date of birth") && SidAccount.AgeBlock == null && !SidAccount.SignedIn, "an empty date keeps the form and shows a message");
                yield return FillAndSubmit("Age Tester", u, "99 / 99 / 9999");
                Check(Fld(Dob) != null && Says("month / day / year") && SidAccount.AgeBlock == null && !SidAccount.SignedIn, "an invalid date keeps the form and shows the format");

                yield return FillAndSubmit("Age Tester", u, Mdy(today.AddYears(-15)));
                Check(Btn("Back to home") != null && Says("18 and over") && Fld("Email") == null && Fld("Password") == null, "an under-age answer replaces the form with the clear restriction message (block=" + (SidAccount.AgeBlock != null) + " back=" + (Btn("Back to home") != null) + " text=" + Says("18 and over") + " email=" + (Fld("Email") != null) + " signedIn=" + SidAccount.SignedIn + ")");
                if (Btn("Back to home") == null) { Finish(); yield break; }
                Check(!SidAccount.SignedIn && !SidAccount.CanPlay && !(SidTitleScreen.Current != null && SidTitleScreen.Current.Enabled("multiplayer")), "and there is no way to play");
                Btn("Back to home").onClick.Invoke(); yield return Frames();
                Check(SidAccount.AgeBlock == null && SidLoginScreen.Current != null && Btn("Tab Create account") == null, "Back to home returns to the home screen with the login screen");
                if (SidLoginScreen.Current != null) SidLoginScreen.Current.Press("signup-button");
                yield return Frames();
                Check(Fld(Dob) != null && Fld(Dob).text == "" && Fld("Email").text == "", "the screening starts over with a clean form");
            }
            Finish();
        }
    }
}
