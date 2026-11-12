using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Every character model the player can wear (Update 2.0 wardrobe).  Built by the editor
    /// installer SidneyWardrobe.Install from the compatible humanoid prefabs (Alex, the named
    /// neighbours, the townsfolk, any later import with a SidCharacter): each wearable entry points at
    /// a prefab variant under Resources/PlayerModels, so the source prefabs are never touched and a
    /// model is only loaded when someone wears it.  Models that failed validation stay listed with
    /// ok = false and the reason, so a new import that cannot be worn says why instead of silently missing.</summary>
    [CreateAssetMenu(menuName = "Sidney Harbor/Character catalog", fileName = "SidCharacterCatalog")]
    public class SidCharacterCatalog : ScriptableObject
    {
        public const string DefaultId = "hero_explorer";
        public const string Explorers = "Explorers", Neighbours = "Neighbours", Townsfolk = "Townsfolk", Visitors = "Visitors";

        [Serializable]
        public class Entry
        {
            public string id;
            public string displayName;     // short name on the tile ("Maggie")
            public string fullName;        // detail line ("Margaret Holloway")
            public string role;            // "Owner of Needle & Thread", or a townsperson's outfit
            public string group;           // Explorers, Neighbours, Townsfolk, Visitors
            public string resource;        // Resources path of the wearable variant ("PlayerModels/<id>"; "" = built into the Player)
            public string portrait;        // Resources path of a portrait texture ("" = monogram tile)
            public float hipsHeight, height, radius, groundOffset;   // measured in the shared idle pose (metres)
            public bool ok;
            public string reason;          // why it cannot be worn (ok = false), or notes
        }

        public List<Entry> entries = new List<Entry>();

        // ------------------------------------------------------------ runtime access
        static SidCharacterCatalog instance; static bool tried;
        static readonly List<Entry> wearable = new List<Entry>();
        static readonly List<string> groups = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; tried = false; wearable.Clear(); groups.Clear(); avatars.Clear(); }

        /// <summary>The installed catalog (null before SidneyWardrobe.Install has run: then only Alex is wearable).</summary>
        public static SidCharacterCatalog Instance
        {
            get
            {
                if (!tried)
                {
                    tried = true;
                    instance = Resources.Load<SidCharacterCatalog>("SidCharacterCatalog");
                    wearable.Clear(); groups.Clear();
                    if (instance) foreach (var e in instance.entries) if (e != null && e.ok && !string.IsNullOrEmpty(e.id) && wearable.Find(x => x.id == e.id) == null) wearable.Add(e);
                    // the starting hero is always wearable, catalog or not (the Player root carries her body)
                    int alex = wearable.FindIndex(e => e.id == DefaultId);
                    if (alex < 0) wearable.Insert(0, Fallback);
                    else if (alex > 0) { var a = wearable[alex]; wearable.RemoveAt(alex); wearable.Insert(0, a); }
                    foreach (var e in wearable) if (!groups.Contains(e.group)) groups.Add(e.group);
                }
                return instance;
            }
        }
        static Entry fallback;
        static Entry Fallback => fallback ?? (fallback = new Entry
        {
            id = DefaultId, displayName = SidLooks.Heroes[0].name, fullName = SidLooks.Heroes[0].name, role = "Coastal explorer",
            group = Explorers, resource = "", portrait = "Portraits/" + DefaultId, ok = true, reason = "built into the Player"
        });

        /// <summary>Wearable models in display order (Alex first).</summary>
        public static List<Entry> Wearable { get { _ = Instance; return wearable; } }
        /// <summary>Groups that have at least one wearable model, in display order.</summary>
        public static List<string> Groups { get { _ = Instance; return groups; } }
        /// <summary>Models that were looked at and cannot be worn, with the reason (for reports and tests).</summary>
        public static IEnumerable<Entry> Excluded()
        {
            var cat = Instance; if (!cat) yield break;
            foreach (var e in cat.entries) if (e != null && !e.ok) yield return e;
        }
        static readonly Dictionary<string, Entry> avatars = new Dictionary<string, Entry>();
        /// <summary>A player's own character (a SidAppearance key) is wearable too: its entry is made on the spot from the
        /// character it is, so everything that looks a model up by id (the player, online avatars, the profile) works
        /// unchanged.  Null when the key cannot be made valid.</summary>
        static Entry Avatar(string key)
        {
            if (avatars.TryGetValue(key, out var known)) return known;
            Entry e = null;
            string valid = SidAppearance.Normalize(key);
            if (valid != null && SidAppearance.TryParse(valid, out var a))
            {
                var o = SidAvatarCatalog.Character(a.character);
                if (o != null) e = new Entry { id = key, displayName = o.name, fullName = o.name, role = "Your own character", group = "Created", resource = o.resource, portrait = o.thumb, ok = true, reason = "" };
            }
            if (avatars.Count > 256) avatars.Clear();
            avatars[key] = e;
            return e;
        }
        public static Entry Find(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (SidAppearance.IsKey(id)) return Avatar(id);
            foreach (var e in Wearable) if (e.id == id) return e;
            return null;
        }
        public static bool IsWearable(string id) => Find(id) != null;
        public static string NameOf(string id) => Find(id)?.displayName ?? SidLooks.Heroes[0].name;

        // ------------------------------------------------------------ spawning a body
        /// <summary>Start loading a model in the background (the wardrobe does this before a try-on so the
        /// switch doesn't hitch); null when it is built in or unknown.  Spawn then finds it already loaded.</summary>
        public static ResourceRequest Preload(string id)
        {
            var e = Find(id);
            return e != null && !string.IsNullOrEmpty(e.resource) ? Resources.LoadAsync<GameObject>(e.resource) : null;
        }

        /// <summary>Instantiate a wearable model as a plain animated body under <paramref name="parent"/> at local
        /// identity, returned INACTIVE (the caller places and activates it).  It is built under an inactive
        /// holder and stripped there, so NPC brains, agents, colliders or audio a source prefab may carry
        /// never wake up, then given <paramref name="controller"/> (the player's) without root motion.</summary>
        public static SidCharacter Spawn(string id, Transform parent, RuntimeAnimatorController controller, out string error)
        {
            error = null;
            if (SidAppearance.IsKey(id)) return SidAvatarBody.Spawn(id, parent, controller, out error);
            var e = Find(id);
            if (e == null) { error = "'" + id + "' is not a wearable model"; return null; }
            if (string.IsNullOrEmpty(e.resource)) { error = "'" + id + "' is built into the Player"; return null; }
            var prefab = Resources.Load<GameObject>(e.resource);
            if (!prefab) { error = "missing Resources/" + e.resource; return null; }
            var holder = new GameObject("Wardrobe staging");
            holder.SetActive(false);
            if (parent) holder.transform.SetParent(parent, false);
            var go = Instantiate(prefab, holder.transform, false);
            go.name = "Model " + id;
            Strip(go);
            var ch = go.GetComponent<SidCharacter>();
            var an = ch ? (ch.animator ? ch.animator : ch.GetComponent<Animator>()) : null;
            if (!ch || !an || !an.avatar || !an.avatar.isValid || !an.avatar.isHuman)
            {
                error = "'" + id + "' has no valid humanoid avatar";
                Destroy(holder);
                return null;
            }
            ch.animator = an; ch.castId = id; ch.lookTarget = null; ch.lookWeight = 0;
            ch.npc = false;                                    // a worn body never runs the NPC-only grounding and foot planting
            if (controller) an.runtimeAnimatorController = controller;
            an.applyRootMotion = false;
            go.SetActive(false);                               // still asleep: leaving the holder must not wake it
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            Destroy(holder);
            return ch;
        }

        /// <summary>Remove everything but the visual body: behaviours other than SidCharacter (first, so nothing
        /// that requires an agent or collider blocks their removal), then agents, obstacles, physics and audio.</summary>
        public static void Strip(GameObject go)
        {
            foreach (var mb in go.GetComponentsInChildren<MonoBehaviour>(true)) if (mb && !(mb is SidCharacter)) DestroyImmediate(mb);
            foreach (var j in go.GetComponentsInChildren<Joint>(true)) DestroyImmediate(j);
            foreach (var a in go.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) DestroyImmediate(a);
            foreach (var o in go.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true)) DestroyImmediate(o);
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            foreach (var r in go.GetComponentsInChildren<Rigidbody>(true)) DestroyImmediate(r);
            foreach (var s in go.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(s);
        }
    }
}
