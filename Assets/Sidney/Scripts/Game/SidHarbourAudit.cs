#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Isolated Play Mode integration checks. Run with -sidneyHarbourAudit and -sidneySaveDir.</summary>
    internal sealed class SidHarbourAudit : MonoBehaviour
    {
        int failures;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!System.Environment.GetCommandLineArgs().Contains("-sidneyHarbourAudit") ||
                string.IsNullOrEmpty(SidSave.Arg("-sidneySaveDir"))) return;
            new GameObject("Harbour checks").AddComponent<SidHarbourAudit>();
        }
        // Pure managed checks also run against the compiled game outside the editor.
        internal static void Rules(System.Action<bool,string> check)
        {
            var zero = Vector3.zero;
            var car = new Bounds(Vector3.up, new Vector3(2,2,4));
            var q = Quaternion.identity;
            var turned = new Quaternion(0,.70710678f,0,.70710678f);
            float Depth(float x, Quaternion r) => SidVehiclePlacement.Penetration(car,zero,q,car,Vector3.right*x,r,0);
            check(Depth(1.5f,q) > Depth(1.8f,q) && Depth(2,q) == 0, "touching cars separate without tunnelling");
            check(Depth(2.5f,turned) > .49f && Depth(3.1f,turned) == 0, "perpendicular vehicle footprints");
            var side = SidVehiclePlacement.Outside(Vector3.right,.35f,car,zero,q);
            check(Mathf.Abs(side.x-1.35f)<.001f, "pedestrian clears door");
            var front = SidVehiclePlacement.Outside(Vector3.right*2,.35f,car,zero,turned);
            check(Mathf.Abs(front.x-2.35f)<.001f, "pedestrian clears rotated bumper");
            check(SidVehiclePlacement.Outside(Vector3.up*4,.35f,car,zero,q).y == 4, "separate floors");
            var watch = new SidVehicle.ParkingWatch();
            watch.Start(zero,15);
            check(!watch.Due(zero,314.99f) && watch.Due(zero,315) && !watch.Due(zero,615), "one ticket after five minutes");
            watch.Start(zero,800);
            check(!watch.Due(Vector3.right,900) && !watch.Due(zero,1200), "moving cancels ticket");
            bool safe = true;
            for (int i=0;i<600;i++)
                if (SidSignal.StateAt(i*.1f,0) != 2 && SidSignal.StateAt(i*.1f,1) != 2) safe = false;
            float g = SidSignal.Green, a = SidSignal.Amber, half = SidSignal.Cycle / 2;
            check(safe && SidSignal.StateAt(0,0)==0 && SidSignal.StateAt(g+.05f,0)==1 &&
                SidSignal.StateAt(g+a+.05f,0)==2 && SidSignal.StateAt(g+a+.05f,1)==2 && SidSignal.StateAt(half+.05f,1)==0 &&
                SidSignal.StateAt(2*half,0)==0 && Mathf.Abs(SidSignal.Cycle-15.4f)<.01f, "15.4 second signal cycle (greens end early when nobody needs them) and all-red interval");
        }
        void Check(bool pass,string description)
        {
            if (!pass) failures++;
            Debug.Log("HARBOUR_CHECK " + (pass ? "PASS " : "FAIL ") + description);
        }
        void Awake()
        {
            Application.logMessageReceived += Errors;
            StartCoroutine(Watchdog());
        }
        void OnDestroy() => Application.logMessageReceived -= Errors;
        void Errors(string message,string trace,LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error) failures++;
        }
        IEnumerator Watchdog()
        {
            yield return new WaitForSecondsRealtime(180);
            Debug.LogError("HARBOUR_CHECK timeout");
            UnityEditor.EditorApplication.Exit(2);
        }
        void Capture(string item)
        {
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                ScreenCapture.CaptureScreenshot(System.IO.Path.GetFullPath("LocalToolData/harbour50-"+item+".png"));
        }
        IEnumerator Start()
        {
            Rules(Check);
            yield return new WaitForSecondsRealtime(2);
            var game = SidGame.I;
            game.NewGame("Harbour checks",new SidLook { modelId = SidLooks.DefaultModel });
            yield return new WaitUntil(() => game.Started && game.Mode == SidGame.GameMode.Play);
            yield return new WaitForSeconds(2);
            var player = SidPlayer.I;
            foreach (var id in new[] {"cozy_grandpa","grandma_daisy"})
            {
                Check((SidAvatarCatalog.Character(id) != null), "character selection " + id);
                var prefab = Resources.Load<GameObject>("Avatars/Characters/"+id);
                Check(prefab && prefab.GetComponent<SidCharacter>().animator.avatar.isHuman, "humanoid " + id);
            }
            Check(FindObjectsByType<SidButterfly>(FindObjectsSortMode.None).Length > 0,"butterflies populated");
            Check(SidDriveway.All.Count > 0, "driveways " + SidDriveway.All.Count);
            foreach (var id in new[] {"rod","net"})
            {
                var go = SidHarbourArt.Spawn(id,transform);
                var b = SidVehiclePlacement.Measure(go.transform);
                Check(b.size.x < 3 && b.size.z > .6f && b.size.y > .45f && go.GetComponentInChildren<Renderer>().sharedMaterial.mainTexture,
                    id + " local bounds " + b);
                Destroy(go);
            }
            SidTutorial.BeginAfterArrival(false);
            yield return null;
            Check(SidTutorial.Active,"Summer’s greeting");
            SidTutorial.Leave(); yield return null;
            SidMapScreen.Open(); yield return null;
            yield return new WaitForSecondsRealtime(1.5f); Capture("map"); yield return null;
            var places = SidMapScreen.Current.Places;
            Check(SidStore.All.Where(s=>s && s.outside && s.kind!=SidStore.Kind.Home).All(s=>places.Any(p=>p.store==s.id && p.available)),
                "map covers public entrances ("+places.Count+" places)");
            foreach (var id in new[] { "pier_fishing", "bandshell", "board", "marina", "park_lawn" })
                Check(places.Any(p=>p.id == id && p.available),"map landmark " + id);
            SidWindows.CloseTop(); yield return null;
            SidFieldKit.Open(); yield return null;
            var netButton = SidUI.RootRT.GetComponentsInChildren<Button>().FirstOrDefault(b=>b.GetComponentInChildren<Text>()?.text=="Butterfly net");
            if (netButton) netButton.onClick.Invoke(); else SidWindows.CloseTop();
            Check(SidFieldKit.Net,"net equips from inventory");
            yield return new WaitForSeconds(.5f); Capture("net"); yield return null;
            var butterfly = FindAnyObjectByType<SidButterfly>();
            if (butterfly && SidFieldKit.Net)
            {
                player.Teleport(butterfly.transform.position,0);
                int n = SidSave.State.Count("butterfly"); butterfly.Catch(); butterfly.Catch();
                Check(SidSave.State.Count("butterfly")==n+1,"net catch credited once");
            }
            Debug.Log("HARBOUR_CHECK finished failures="+failures);
            UnityEditor.EditorApplication.Exit(failures==0 ? 0 : 1);
        }
    }
}
#endif
