using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>A created character's body in the world: the outfit's rigged body, the hairstyle on its head, and the
    /// skin and eye colours on its material.  The same component builds the player's own body, the avatars other
    /// players see and the customisation screen's preview, so they cannot look different.
    /// Skin, eyes and hair change in place (<see cref="Restyle"/>); another outfit or sex is another body.</summary>
    public class SidAvatarBody : MonoBehaviour
    {
        public SidAppearance Appearance { get; private set; }
        public GameObject Hair { get; private set; }
        /// <summary>Why the hairstyle could not be put on (null when it is on, or the look is bald).</summary>
        public string HairProblem { get; private set; }

        static readonly int SkinColorId = Shader.PropertyToID("_SkinColor"), SkinRefId = Shader.PropertyToID("_SkinRef"),
            EyeColorId = Shader.PropertyToID("_EyeColor"), EyeRefId = Shader.PropertyToID("_EyeRef");
        Transform anchor; MaterialPropertyBlock block;

        /// <summary>Build the body for an appearance key under <paramref name="parent"/>, INACTIVE at local identity (the
        /// caller places and wakes it), with <paramref name="controller"/> on its animator.  The key is made valid first
        /// (unknown parts fall back to defaults), and the body carries the valid key as its castId.</summary>
        public static SidCharacter Spawn(string key, Transform parent, RuntimeAnimatorController controller, out string error)
        {
            error = null;
            string valid = SidAppearance.Normalize(key);
            if (valid == null || !SidAppearance.TryParse(valid, out var a)) { error = "'" + key + "' is not a character this build can make"; return null; }
            var entry = SidAvatarCatalog.Outfit(a.outfit);
            var prefab = entry != null ? Resources.Load<GameObject>(entry.resource) : null;
            if (!prefab) { error = "missing Resources/" + (entry != null ? entry.resource : a.outfit); return null; }
            var holder = new GameObject("Avatar staging");
            holder.SetActive(false);
            if (parent) holder.transform.SetParent(parent, false);
            var go = Instantiate(prefab, holder.transform, false);
            go.name = "Avatar " + a.outfit;
            SidCharacterCatalog.Strip(go);
            var ch = go.GetComponent<SidCharacter>();
            var an = ch ? (ch.animator ? ch.animator : ch.GetComponent<Animator>()) : null;
            if (!ch || !an || !an.avatar || !an.avatar.isValid || !an.avatar.isHuman)
            {
                error = "'" + a.outfit + "' has no valid humanoid avatar";
                Destroy(holder);
                return null;
            }
            ch.animator = an; ch.castId = valid; ch.lookTarget = null; ch.lookWeight = 0; ch.npc = false;
            if (controller) an.runtimeAnimatorController = controller;
            an.applyRootMotion = false;
            var body = go.AddComponent<SidAvatarBody>();
            body.anchor = Find(go.transform, "HairAnchor");
            body.Dress(a, entry);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            Destroy(holder);
            return ch;
        }

        /// <summary>Change skin, eyes and hair without rebuilding the body.  False when the key needs another body
        /// (a different outfit or sex) or is not valid: the caller spawns a new one then.</summary>
        public bool Restyle(string key)
        {
            string valid = SidAppearance.Normalize(key);
            if (valid == null || !SidAppearance.TryParse(valid, out var a) || a.outfit != Appearance.outfit) return false;
            Dress(a, SidAvatarCatalog.Outfit(a.outfit));
            var ch = GetComponent<SidCharacter>(); if (ch) ch.castId = valid;
            return true;
        }

        void Dress(SidAppearance a, SidAvatarCatalog.OutfitEntry entry)
        {
            bool hairChanged = !Hair || a.hair != Appearance.hair;
            Appearance = a;
            // colours: a property block on the body's renderers, so the shared material asset is never copied or changed
            if (block == null) block = new MaterialPropertyBlock();
            var skin = SidAppearance.Skin(a.skin); var eye = SidAppearance.Eye(a.eyes);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (Hair && r.transform.IsChildOf(Hair.transform)) continue;
                r.GetPropertyBlock(block);
                if (skin != null) { var c = skin.color; c.a = 1; block.SetColor(SkinColorId, c); }
                if (eye != null) { var c = eye.color; c.a = entry != null && entry.hasIris ? 1 : 0; block.SetColor(EyeColorId, c); }
                if (entry != null) { block.SetColor(SkinRefId, entry.skinRef); block.SetColor(EyeRefId, entry.eyeRef); }
                r.SetPropertyBlock(block);
            }
            if (hairChanged) PutOnHair(a, entry);
        }

        void PutOnHair(SidAppearance a, SidAvatarCatalog.OutfitEntry entry)
        {
            if (Hair) { Hair.SetActive(false); Destroy(Hair); Hair = null; }
            HairProblem = null;
            if (a.hair == SidAppearance.NoHair) return;
            var h = SidAvatarCatalog.Hair(a.hair);
            var prefab = h != null ? Resources.Load<GameObject>(h.resource) : null;
            if (!prefab) { HairProblem = "missing hairstyle " + a.hair; Debug.LogWarning("avatar: " + HairProblem); return; }
            if (!anchor) { HairProblem = "the body has no HairAnchor"; Debug.LogWarning("avatar: " + HairProblem); return; }
            // the hairstyle is stored in skull radii round the skull's centre; the body's HairAnchor bone is that centre
            Hair = Instantiate(prefab, anchor, false);
            Hair.name = "Hair " + a.hair;
            SidCharacterCatalog.Strip(Hair);
            var t = Hair.transform;
            t.localPosition = Vector3.zero;
            t.localRotation = entry != null ? entry.hairRotation : Quaternion.identity;
            t.localScale = Vector3.one * (entry != null ? entry.skullRadius : 0.28f);
            SetLayer(t, gameObject.layer);
            // the hair follows what the body's own renderers do (hidden in a car, first person...)
            var bodyRenderer = GetComponentInChildren<SkinnedMeshRenderer>(true);
            foreach (var r in Hair.GetComponentsInChildren<Renderer>(true))
            {
                if (bodyRenderer) { r.enabled = bodyRenderer.enabled; r.shadowCastingMode = bodyRenderer.shadowCastingMode; }
            }
        }

        static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var f = Find(t.GetChild(i), name); if (f) return f; }
            return null;
        }
        static void SetLayer(Transform t, int layer) { t.gameObject.layer = layer; for (int i = 0; i < t.childCount; i++) SetLayer(t.GetChild(i), layer); }
    }
}
