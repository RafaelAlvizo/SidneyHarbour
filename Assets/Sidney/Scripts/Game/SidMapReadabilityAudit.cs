using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Opt-in rendered map checks, using an isolated save and temporary roster fixtures.</summary>
    public sealed class SidMapReadabilityAudit : MonoBehaviour
    {
        readonly List<string> checks = new List<string>();
        string folder; int failures, errors;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SidSave.Arg("-sidneyMapReadabilityAudit") != null && SidSave.Arg("-sidneySaveDir") != null)
                new GameObject("Map readability audit").AddComponent<SidMapReadabilityAudit>();
        }
        void Start()
        {
            folder = Path.GetFullPath(SidSave.Arg("-sidneyMapReadabilityAudit")); Directory.CreateDirectory(folder);
            Application.logMessageReceived += Log; StartCoroutine(Run()); StartCoroutine(Watchdog());
        }
        void OnDestroy() => Application.logMessageReceived -= Log;
        void Log(string message, string trace, LogType type)
        { if (type == LogType.Error || type == LogType.Exception) { errors++; checks.Add("ERROR " + message); Flush(); } }
        void Flush() => File.WriteAllLines(Path.Combine(folder, "checks.txt"), checks);
        void Check(bool ok, string label) { checks.Add((ok ? "PASS " : "FAIL ") + label); if (!ok) failures++; Flush(); }
        void Finish() { checks.Add("RESULT " + (failures + errors == 0 ? "PASS" : "FAIL") + " failures=" + failures + " errors=" + errors); Flush(); Application.Quit(failures + errors == 0 ? 0 : 1); }
        IEnumerator Watchdog() { yield return new WaitForSecondsRealtime(240); Check(false, "audit finishes within four minutes"); Finish(); }
        Rect Box(RectTransform rt, Transform parent)
        {
            var corners = new Vector3[4]; rt.GetWorldCorners(corners);
            var points = corners.Select(p => (Vector2)parent.InverseTransformPoint(p)).ToArray();
            return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
        }
        Button Find(string label) => SidUI.RootRT.GetComponentsInChildren<Button>().First(b => b.GetComponentsInChildren<Text>().Any(t => t.text == label));
        void Layout(SidMapView map, string context, int playerCount = 4)
        {
            var viewport = (RectTransform)map.transform;
            var labels = viewport.GetComponentsInChildren<Text>().Where(t => t.transform.parent.name.StartsWith("Map label ") || t.name.StartsWith("Name ")).ToArray();
            var rects = new List<Rect>(); bool inside = true, separated = true, complete = true;
            foreach (var text in labels)
            {
                var rt = text.name.StartsWith("Name ") ? text.rectTransform : (RectTransform)text.transform.parent;
                var rect = Box(rt, viewport);
                inside &= rect.xMin >= viewport.rect.xMin && rect.xMax <= viewport.rect.xMax && rect.yMin >= viewport.rect.yMin && rect.yMax <= viewport.rect.yMax;
                separated &= rects.All(r => !r.Overlaps(rect)); rects.Add(rect);
                complete &= text.cachedTextGenerator.verts.Count > 4 && SidUI.TextHeight(text, text.rectTransform.rect.width) <= text.rectTransform.rect.height + 2;
            }
            Check(inside && separated && complete, context + " labels have rendered text, fit viewport, and do not overlap");
            var players = labels.Where(t => t.transform.parent.parent.name == "Online players").ToArray();
            Check(players.Length == playerCount && players.All(t => !t.supportRichText), context + " " + playerCount + " players retain literal usernames");
            var icons = viewport.GetComponentsInChildren<Button>().Where(b => b.transform.parent == viewport).Select(b => Box((RectTransform)b.transform, viewport)).ToArray();
            Check(rects.All(r => icons.All(i => !i.Overlaps(r))), context + " labels do not cover clickable location markers");
            foreach (var text in labels)
            {
                var rt = text.name.StartsWith("Name ") ? text.rectTransform : (RectTransform)text.transform.parent;
                var rect = Box(rt, viewport);
                foreach (var button in viewport.GetComponentsInChildren<Button>().Where(b => b.transform.parent == viewport))
                    if (Box((RectTransform)button.transform, viewport).Overlaps(rect)) checks.Add("COLLISION " + context + " " + text.text + " / " + button.name + " " + button.transform.localPosition);
            }
            var overlays = viewport.GetComponentsInChildren<RectTransform>().Where(r => r.name == "Place card" || r.name == "North arrow").Select(r => Box(r, viewport)).ToArray();
            Check(rects.All(r => overlays.All(o => !o.Overlaps(r))), context + " labels avoid compass and destination card");
            if (map.Zoom >= 2) Check(labels.Any(t => t.name.StartsWith("Name ")), context + " street or area names remain available when zoomed");
        }
        IEnumerator Shot(string name)
        {
            yield return new WaitForSecondsRealtime(.3f); yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG()); Destroy(shot);
        }
        IEnumerator Run()
        {
            yield return new WaitForSecondsRealtime(4);
            SidGame.I.NewGame("Map review", new SidLook { modelId = SidLooks.DefaultModel });
            float deadline = Time.realtimeSinceStartup + 40;
            while (!SidGame.I.Started && Time.realtimeSinceStartup < deadline) yield return null;
            Check(SidGame.I.Started && SidPlayer.I, "game starts using isolated save");
            if (!SidPlayer.I) { Finish(); yield break; }
            SidPlayer.I.Teleport(new Vector3(-90, .4f, -58), 0);
            var owners = new object[] { new object(), new object(), new object() };
            for (int i = 0; i < owners.Length; i++)
            {
                var player = SidPlayerIdentity.Join(owners[i], false, i == 0 ? "<Isla> visitor" : i == 1 ? "Harbour explorer with a long name" : "Late guest");
                player.Move(SidPlayer.I.transform.position, null, null, true, interior: i == 2);
            }
            foreach (var resolution in new[] { new Vector2Int(1280, 720), new Vector2Int(1024, 768), new Vector2Int(1920, 1080), new Vector2Int(1600, 900) })
            foreach (float textScale in new[] { 1f, 1.4f })
            {
                SidPhone.Close(); Screen.SetResolution(resolution.x, resolution.y, false); SidSave.Settings.textScale = textScale;
                SidGame.ApplySettings();
                yield return new WaitForSecondsRealtime(.6f);
                Check(Screen.width == resolution.x && Screen.height == resolution.y, "requested screen size is rendered: " + resolution);
                SidPhone.Open("map"); yield return new WaitForSecondsRealtime(.4f);
                var map = SidUI.RootRT.GetComponentInChildren<SidMapView>();
                foreach (float zoom in new[] { 1f, 2.2f, 5f })
                {
                    map.ResetView(); if (zoom > 1) { map.Focus(SidPlayer.I.transform.position); map.ZoomBy(zoom / map.Zoom); }
                    yield return new WaitForSecondsRealtime(.2f); yield return new WaitForEndOfFrame();
                    string context = resolution.x + "x" + resolution.y + "-text" + textScale.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "-zoom" + zoom.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                    Layout(map, context); yield return Shot(context);
                }
            }
            var view = SidUI.RootRT.GetComponentInChildren<SidMapView>();
            view.ResetView(); view.ZoomBy(99); Check(view.Zoom == 5, "zoom upper bound retained"); view.ZoomBy(.001f); Check(view.Zoom == 1, "zoom lower bound retained");
            Find("Find me").onClick.Invoke(); Check(view.Zoom >= 2.2f, "Find me focuses player");
            var atlas = (RectTransform)view.transform.Find("Atlas"); var viewportRT = (RectTransform)view.transform;
            var cursor = (Vector2)viewportRT.TransformPoint(new Vector2(60, 40));
            var before = Vector2.Scale(atlas.InverseTransformPoint(cursor), new Vector2(1 / atlas.rect.width, 1 / atlas.rect.height));
            view.OnScroll(new PointerEventData(EventSystem.current) { position = cursor, scrollDelta = Vector2.up });
            var after = Vector2.Scale(atlas.InverseTransformPoint(cursor), new Vector2(1 / atlas.rect.width, 1 / atlas.rect.height));
            Check(Vector2.Distance(before, after) < .001f, "wheel zoom stays anchored to cursor");
            var drag = new PointerEventData(EventSystem.current) { position = cursor, button = PointerEventData.InputButton.Left };
            var pan = atlas.anchoredPosition; view.OnBeginDrag(drag); drag.position += new Vector2(25, 20); view.OnDrag(drag);
            Check(Vector2.Distance(pan, atlas.anchoredPosition) > 1, "drag still pans map");
            var shop = viewportRT.GetComponentsInChildren<Button>().First(b => b.name == "icon" || b.transform.parent == viewportRT);
            shop.onClick.Invoke(); yield return new WaitForSecondsRealtime(.2f);
            Check(viewportRT.GetComponentsInChildren<RectTransform>().Any(r => r.name == "Place card"), "location click opens destination card");
            Check(!SidTaxi.Busy, "location click does not call a taxi");
            NoMapTaxi("location click");
            yield return new WaitForEndOfFrame(); Layout(view, "destination card"); yield return Shot("destination-card");
            Find("Start route").onClick.Invoke(); Check(SidRoute.Active && !SidPhone.IsOpen, "Start route preserves minimap navigation");
            SidPhone.Open("map"); yield return new WaitForSecondsRealtime(.3f); Find("End route").onClick.Invoke();
            Check(!SidRoute.Active, "End route still clears navigation");
            view = SidUI.RootRT.GetComponentInChildren<SidMapView>(); view.ResetView();
            var click = new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Right, position = view.transform.TransformPoint(Vector3.zero) };
            click.pointerPressRaycast = new RaycastResult { gameObject = view.gameObject }; view.OnPointerClick(click);
            yield return new WaitForSecondsRealtime(.2f);
            Check(SidUI.RootRT.GetComponentsInChildren<Text>().Any(t => t.text == "Your marker"), "right click still picks custom destination");
            Check(!SidTaxi.Busy, "right click marker does not call a taxi");
            NoMapTaxi("custom marker");
            SidMapMarkers.Shown[SidMapMarkers.Cat.Shop] = false; SidMapMarkers.StreetNames = false; yield return null; yield return null;
            Check(!view.transform.Find("Names").gameObject.activeSelf, "street name layer toggle retained");
            var shops = new HashSet<string>(SidStore.All.Where(s => s.kind == SidStore.Kind.Shop || s.kind == SidStore.Kind.Counter).Select(s => "Map marker " + s.label));
            Check(view.GetComponentsInChildren<Button>().All(b => !shops.Contains(b.name)), "shop layer toggle hides its markers");
            SidMapMarkers.Shown.Clear(); SidMapMarkers.StreetNames = true;
            foreach (var owner in owners) SidPlayerIdentity.Leave(owner);
            yield return null; yield return null;
            Check(view.transform.Find("Online players").GetComponentsInChildren<Text>().Count() == 1, "departed players removed while local marker remains");
            SidPhone.Close(); Screen.SetResolution(1280, 720, false); SidSave.Settings.textScale = 1; SidGame.ApplySettings();
            yield return new WaitForSecondsRealtime(.6f); SidPhone.Open("map"); yield return new WaitForSecondsRealtime(.3f);
            view = SidUI.RootRT.GetComponentInChildren<SidMapView>(); view.Focus(SidPlayer.I.transform.position);
            yield return new WaitForSecondsRealtime(.2f); yield return new WaitForEndOfFrame();
            Layout(view, "offline map", 1); yield return Shot("offline-map-1280x720");
            NoMapTaxi("offline map");
            // taxi stands are a separate transport feature and must still call a cab
            SidPhone.Close(); yield return new WaitForSecondsRealtime(.3f);
            var standPlace = SidCozyData.Load() ? SidCozyData.Get("home") : null;
            if (standPlace != null) SidTravel.PlaceAtStand(standPlace);
            yield return new WaitForSecondsRealtime(.5f);
            SidTravel.Open("home"); yield return new WaitForSecondsRealtime(.4f);
            var tile = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b => b.interactable && b.GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("<b>")));
            Check(tile, "taxi stand window still lists destinations");
            yield return Shot("taxi-stand-window");
            if (tile) { tile.onClick.Invoke(); yield return null; }
            Check(SidTaxi.Busy || (SidGame.I.Mode == SidGame.GameMode.Cutscene), "taxi stand still calls a taxi");
            SidTaxi.Cancel(); SidWindows.CloseAll();
            Check(errors == 0, "zero runtime errors"); Finish();
        }
        /// <summary>The map no longer offers a taxi: no "Taxi here" button on the place card, no "Call a taxi" list, no taxi in the hints.</summary>
        void NoMapTaxi(string context)
        {
            var texts = SidUI.RootRT.GetComponentsInChildren<Text>(true);
            Check(!texts.Any(t => t.text == "Taxi here" || t.text == "Call a taxi" || t.text.Contains("Your cab comes to you") || t.text.Contains("directions or a taxi")),
                context + ": no map taxi request buttons, list or prompts");
            Check(!GameObject.Find("Button Taxi here"), context + ": no Taxi here button object");
        }
    }
}
