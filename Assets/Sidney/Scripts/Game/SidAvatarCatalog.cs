using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The created-character parts: the outfits (each a whole dressed, rigged body of one sex) and the
    /// hairstyles that fit them.  Written by the editor installer SidneyAvatars.Install from
    /// Assets/Sidney/Avatars/closet_manifest.json (Tools/prepare_character_closet.py); the prefabs are under
    /// Resources/Avatars and load only when someone wears them.  Every entry is known by its id.</summary>
    [CreateAssetMenu(menuName = "Sidney Harbor/Avatar catalog", fileName = "SidAvatarCatalog")]
    public class SidAvatarCatalog : ScriptableObject
    {
        [Serializable]
        public class OutfitEntry
        {
            public string id, sex, name;
            public string resource;        // Resources path of the body prefab
            public string thumb;           // Resources path of the tile picture
            public Color skinRef = Color.white, eyeRef = Color.gray;   // the texture's own skin and iris colour (sRGB)
            public float skullRadius = 0.28f;                          // metres: hairstyles are stored in skull radii
            public Quaternion hairRotation = Quaternion.identity;      // the hair's rotation under the body's HairAnchor
            public bool hasIris = true;    // false: the eye colour of this body could not be mapped (it keeps its own)
            public bool armsFree = true;   // false: a hand is still joined to the clothes in the source mesh
            public string notes = "";
        }
        [Serializable]
        public class HairEntry
        {
            public string id, sex, name;
            public string resource, thumb;
        }

        public List<OutfitEntry> outfits = new List<OutfitEntry>();
        public List<HairEntry> hairs = new List<HairEntry>();

        static SidAvatarCatalog instance; static bool tried;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { instance = null; tried = false; }

        public static SidAvatarCatalog Instance
        {
            get
            {
                if (!tried) { tried = true; instance = Resources.Load<SidAvatarCatalog>("SidAvatarCatalog"); }
                return instance;
            }
        }
        /// <summary>The catalog is installed and has at least one body to wear.</summary>
        public static bool Ready => Instance && Instance.outfits.Count > 0;

        public static OutfitEntry Outfit(string id)
        {
            if (string.IsNullOrEmpty(id) || !Instance) return null;
            foreach (var o in Instance.outfits) if (o.id == id) return o;
            return null;
        }
        public static HairEntry Hair(string id)
        {
            if (string.IsNullOrEmpty(id) || !Instance) return null;
            foreach (var h in Instance.hairs) if (h.id == id) return h;
            return null;
        }
        /// <summary>Every outfit of a sex, in catalog order.  All of them are available to every player: the game has
        /// no clothing ownership (the wardrobe before this offered every look to everyone too).</summary>
        public static List<OutfitEntry> Outfits(string sex)
        {
            var list = new List<OutfitEntry>();
            if (Instance) foreach (var o in Instance.outfits) if (o.sex == sex) list.Add(o);
            return list;
        }
        public static List<HairEntry> Hairs(string sex)
        {
            var list = new List<HairEntry>();
            if (Instance) foreach (var h in Instance.hairs) if (h.sex == sex) list.Add(h);
            return list;
        }
        public static OutfitEntry DefaultOutfit(string sex) { if (Instance) foreach (var o in Instance.outfits) if (o.sex == sex) return o; return null; }
        public static HairEntry DefaultHair(string sex) { if (Instance) foreach (var h in Instance.hairs) if (h.sex == sex) return h; return null; }
    }
}
