using System;
using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>The playable characters: each a complete rigged model (body, clothes and hair in one) whose hair, skin
    /// and eye colour can be changed.  Written by the editor installer SidneyAvatars.Install from
    /// Assets/Sidney/Avatars/characters_manifest.json (Tools/prepare_character.py, Tools/characters.json); the prefabs
    /// are under Resources/Avatars/Characters and load only when someone wears them.  Every entry is known by its id.</summary>
    [CreateAssetMenu(menuName = "Sidney Harbor/Avatar catalog", fileName = "SidAvatarCatalog")]
    public class SidAvatarCatalog : ScriptableObject
    {
        [Serializable]
        public class CharacterEntry
        {
            public string id, name;
            public string resource;        // Resources path of the character's prefab
            public string thumb;           // Resources path of the tile picture
            public string passportPortrait; // Resources path of this character's passport portrait
            // the texture's own skin, iris and hair colour (sRGB): what "natural" shows, and what a chosen colour is measured against
            public Color skinRef = Color.white, eyeRef = Color.gray, hairRef = Color.gray, beardRef = Color.gray;
            public bool hasSkin = true;    // false: this character's skin could not be mapped (it keeps its own)
            public bool hasIris = true;    // false: no iris could be mapped (hidden or closed eyes)
            public bool hasHair = true;    // false: no hair to recolour (bald, a hat, a hood)
            public bool hasBeard;          // a beard or moustache, coloured apart from the hair
            public float height = 1.5f;    // metres, soles to the top of the hair
            public string notes = "";
        }

        public List<CharacterEntry> characters = new List<CharacterEntry>();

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
        /// <summary>The catalog is installed and has at least one character to play.</summary>
        public static bool Ready => Instance && Instance.characters.Count > 0;

        public static CharacterEntry Character(string id)
        {
            if (string.IsNullOrEmpty(id) || !Instance) return null;
            foreach (var c in Instance.characters) if (c.id == id) return c;
            return null;
        }
        /// <summary>Every character, in catalog order.  All of them are available to every player.</summary>
        public static List<CharacterEntry> Characters => Instance ? Instance.characters : new List<CharacterEntry>();
        /// <summary>The character a new player starts on (the first of the catalog).</summary>
        public static CharacterEntry Default => Instance && Instance.characters.Count > 0 ? Instance.characters[0] : null;
    }
}
