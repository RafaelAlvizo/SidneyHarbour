using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    internal static class SidHarbourArt
    {
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        public static GameObject Spawn(string id, Transform parent)
        {
            var go = Object.Instantiate(Resources.Load<GameObject>("Harbour/" + id), parent, false);
            Paint(go, id);
            return go;
        }
        public static void Paint(GameObject go, string id)
        {
            if (!materials.TryGetValue(id, out var mat) || !mat)
            {
                mat = new Material(Shader.Find("Standard")) { mainTexture = Resources.Load<Texture2D>("Harbour/" + id + "_color"), enableInstancing = true };
                mat.SetFloat("_Glossiness", .25f);
                materials[id] = mat;
            }
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = mat;
        }
    }

    [DefaultExecutionOrder(160)]
    public sealed class SidFieldKit : MonoBehaviour
    {
        static SidFieldKit kit;
        string tool;
        GameObject held, window;
        float swing;
        public static bool Net => kit && kit.tool == "net" && kit.CanHold;
        bool CanHold => SidPlayer.I && SidPlayer.I.body && !SidPlayer.I.InVehicle && !SidPlayer.I.RidingIn &&
            !SidPlayer.I.Swimming && !SidPlayer.I.IsSeated && !SidPlayer.I.Knocked && !SidPlayer.I.Aboard &&
            SidGame.I && SidGame.I.Started && !SidPlayer.I.InInterior && !SidCustomizer.IsOpen;
        public static void Open()
        {
            if (!kit) kit = SidPlayer.I.gameObject.AddComponent<SidFieldKit>();
            var body = SidUI.Modal("Field kit", out var root, 810, 640, "Choose something to carry outdoors.", SidWindows.CloseTop);
            var col = SidUI.VStack(body, 14); col.Fill();
            void Tool(string id, string name)
            {
                bool on = kit.tool == id;
                SidUI.Button(col, on ? "Put away " + name : name, () =>
                {
                    kit.Equip(on ? null : id);
                    SidWindows.CloseTop();
                }, on ? SidUI.Style.Secondary : SidUI.Style.Primary, 25, 0, 74);
            }
            Tool("rod", "Fishing rod");
            Tool("net", "Butterfly net");
            var s = SidSave.State;
            int fish = 0;
            foreach (var stock in s.inventory) if (stock.id.StartsWith("fish_")) fish += stock.count;
            SidUI.Label(col, "Fish   " + fish + "       Crabs   " + s.Count("crab") + "       Butterflies   " + s.Count("butterfly"), 25, SidUI.Bold, SidUI.Ink).rectTransform.Size(0,68);
            SidUI.Label(col, "Press E near the sea to fish. With the net, click a crab or butterfly, or press E beside one.", 22, SidUI.Bold, SidUI.InkSoft).rectTransform.Size(0,82);
            kit.window = root; kit.openedFrame = Time.frameCount;
            SidWindows.Push(root, () => { if (kit) kit.window = null; });
        }
        void Equip(string id)
        {
            if (held) Destroy(held);
            tool = id;
            held = id == null ? null : SidHarbourArt.Spawn(id, transform);
            if (held) held.SetActive(false);
        }
        public static bool UseNet()
        {
            if (!Net) { SidHUD.I?.Toast("Equip your net with I first.", SidUI.Sea, 2); return false; }
            kit.swing = Time.time + .55f;
            SidPlayer.I.body.Do(SidCharacter.Action.PickUp);
            return true;
        }
        public static bool Cast()
        {
            if (!kit || kit.tool != "rod" || !kit.CanHold || !SidWorld.I) return false;
            var p = SidPlayer.I.transform;
            if (SidWorld.I.ShoreDistance(p.position) > 7) return false;
            if (ClearCast(p.position, p.forward, out var dir)) SidFishing.CastTowards(dir);
            else SidHUD.I?.Toast("Move closer to open water.", SidUI.Sea, 2);
            return true;
        }

        /// <summary>A direction with open water for a cast from <paramref name="from"/> (within reach of the shore), favouring
        /// the way <paramref name="facing"/> points.</summary>
        internal static bool ClearCast(Vector3 from, Vector3 facing, out Vector3 dir)
        {
            dir = facing;
            if (!SidWorld.I || SidWorld.I.ShoreDistance(from) > 7) return false;
            for (int n = 0; n < 16; n++)
            {
                dir = Quaternion.AngleAxis((n % 2 == 0 ? 1 : -1) * ((n+1)/2) * 22.5f, Vector3.up) * facing;
                bool wet = true;
                for (int d = 4; d <= 14; d += 2)
                {
                    var sample = from + dir * d;
                    if (SidWorld.I.NavigationArea?.WaterAt(sample) != true ||
                        (SidVehiclePlacement.Ground(sample, out float y) && y > SidWorld.I.seaY + .05f)) { wet = false; break; }
                }
                if (wet) return true;
            }
            dir = facing;
            return false;
        }
        void Update()
        {
            if (window && SidWindows.IsTop(window) && Input.GetKeyDown(KeyCode.I) && Time.frameCount > openedFrame) SidWindows.CloseTop();
            if (tool != null && (!SidGame.I || !SidGame.I.Started)) Equip(null);
        }
        int openedFrame;
        void LateUpdate()
        {
            if (!held) return;
            bool visible = CanHold && SidGame.I.Mode == SidGame.GameMode.Play;
            if (held.activeSelf != visible) held.SetActive(visible);
            if (!visible) return;
            var player = SidPlayer.I;
            var anim = player.body.animator;
            if (!anim || !anim.isHuman || !anim.isInitialized) return;
            var forearm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            var hand = anim.GetBoneTransform(HumanBodyBones.RightHand);
            if (!hand || !forearm) return;
            var forward = transform.forward + transform.right * .20f;
            var point = forward + Vector3.up * .12f;
            forearm.rotation = Quaternion.FromToRotation(hand.position - forearm.position, point) * forearm.rotation;
            float dip = swing > Time.time ? Mathf.Sin(Mathf.PI * (swing-Time.time) / .55f) : 0;
            held.transform.SetPositionAndRotation(hand.position + forward * .055f,
                Quaternion.LookRotation(forward) * Quaternion.Euler((tool == "net" ? -10 : 0) + 68 * dip, 0, 0));
        }
    }
}
