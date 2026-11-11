using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A player's character in the world: the character's rigged model with the chosen hair, beard, skin and eye
    /// colours on its material.  The same component builds the player's own body, the avatars other players see and the
    /// character screen's preview, so they cannot look different.
    /// The colours change in place (<see cref="Restyle"/>); another character is another body.
    /// Nothing is attached to the body: the hair is part of the model and moves with its Head bone, so it cannot slip,
    /// float or sink into the head.</summary>
    public class SidAvatarBody : MonoBehaviour
    {
        public SidAppearance Appearance { get; private set; }

        static readonly int SkinColorId = Shader.PropertyToID("_SkinColor"), SkinRefId = Shader.PropertyToID("_SkinRef"),
            EyeColorId = Shader.PropertyToID("_EyeColor"), EyeRefId = Shader.PropertyToID("_EyeRef"),
            HairColorId = Shader.PropertyToID("_HairColor"), HairRefId = Shader.PropertyToID("_HairRef"),
            BeardColorId = Shader.PropertyToID("_BeardColor"), BeardRefId = Shader.PropertyToID("_BeardRef");
        MaterialPropertyBlock block;

        /// <summary>Build the body for an appearance key under <paramref name="parent"/>, INACTIVE at local identity (the
        /// caller places and wakes it), with <paramref name="controller"/> on its animator.  The key is made valid first
        /// (unknown parts fall back to defaults), and the body carries the valid key as its castId.</summary>
        public static SidCharacter Spawn(string key, Transform parent, RuntimeAnimatorController controller, out string error)
        {
            error = null;
            string valid = SidAppearance.Normalize(key);
            if (valid == null || !SidAppearance.TryParse(valid, out var a)) { error = "'" + key + "' is not a character this build can make"; return null; }
            var entry = SidAvatarCatalog.Character(a.character);
            var prefab = entry != null ? Resources.Load<GameObject>(entry.resource) : null;
            if (!prefab) { error = "missing Resources/" + (entry != null ? entry.resource : a.character); return null; }
            var holder = new GameObject("Avatar staging");
            holder.SetActive(false);
            if (parent) holder.transform.SetParent(parent, false);
            var go = Instantiate(prefab, holder.transform, false);
            go.name = "Avatar " + a.character;
            SidCharacterCatalog.Strip(go);
            var ch = go.GetComponent<SidCharacter>();
            var an = ch ? (ch.animator ? ch.animator : ch.GetComponent<Animator>()) : null;
            if (!ch || !an || !an.avatar || !an.avatar.isValid || !an.avatar.isHuman)
            {
                error = "'" + a.character + "' has no valid humanoid avatar";
                Destroy(holder);
                return null;
            }
            ch.animator = an; ch.castId = valid; ch.lookTarget = null; ch.lookWeight = 0; ch.npc = false;
            ch.quickLanding = true;                // (land the moment the feet touch: see SidCharacter.Land)
            if (controller) an.runtimeAnimatorController = controller;
            an.applyRootMotion = false;
            var body = go.AddComponent<SidAvatarBody>();
            body.Dress(a, entry);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            Destroy(holder);
            return ch;
        }

        /// <summary>Change the hair, skin and eye colours without rebuilding the body.  False when the key needs another
        /// body (a different character) or is not valid: the caller spawns a new one then.</summary>
        public bool Restyle(string key)
        {
            string valid = SidAppearance.Normalize(key);
            if (valid == null || !SidAppearance.TryParse(valid, out var a) || a.character != Appearance.character) return false;
            Dress(a, SidAvatarCatalog.Character(a.character));
            var ch = GetComponent<SidCharacter>(); if (ch) ch.castId = valid;
            return true;
        }

        void Dress(SidAppearance a, SidAvatarCatalog.CharacterEntry entry)
        {
            Appearance = a;
            if (block == null) block = new MaterialPropertyBlock();
            Paint(gameObject, a, entry, block);
        }

        /// <summary>Put an appearance's colours on a character's renderers: a property block, so the shared material
        /// asset is never copied or changed.  A colour's alpha is its strength: 0 leaves the paint as it is ("natural",
        /// or a part this character has no mask for).</summary>
        public static void Paint(GameObject body, SidAppearance a, SidAvatarCatalog.CharacterEntry entry, MaterialPropertyBlock block = null)
        {
            if (!body || entry == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            var skin = SidAppearance.Skin(a.skin); var eye = SidAppearance.Eye(a.eyes); var hair = SidAppearance.Hair(a.hair); var beard = SidAppearance.Beard(a.beard);
            foreach (var r in body.GetComponentsInChildren<Renderer>(true))
            {
                r.GetPropertyBlock(block);
                block.SetColor(SkinColorId, Strength(skin, entry.skinRef, entry.hasSkin));
                block.SetColor(EyeColorId, Strength(eye, entry.eyeRef, entry.hasIris));
                block.SetColor(HairColorId, Strength(hair, entry.hairRef, entry.hasHair));
                block.SetColor(BeardColorId, Strength(beard, entry.beardRef, entry.hasBeard));
                block.SetColor(SkinRefId, entry.skinRef); block.SetColor(EyeRefId, entry.eyeRef); block.SetColor(HairRefId, entry.hairRef); block.SetColor(BeardRefId, entry.beardRef);
                r.SetPropertyBlock(block);
            }
        }
        static Color Strength(SidAppearance.Tone tone, Color own, bool mapped)
        {
            var c = tone != null ? tone.color : own;
            c.a = tone != null && mapped ? 1 : 0;
            return c;
        }
    }
}
