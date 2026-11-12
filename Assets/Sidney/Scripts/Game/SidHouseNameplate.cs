using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace SidneyHarbor.Game
{
    /// <summary>A small wooden yard sign with the owner's name, standing on the lawn beside the porch steps of a
    /// player-owned house. Presentation only: the name comes from a provider (the host's synchronized house record
    /// for visiting homes, the local profile for your own), is re-read twice a second, and the sign has no collider,
    /// so it never blocks the door, the steps or anyone walking past.</summary>
    public sealed class SidHouseNameplate : MonoBehaviour
    {
        const int MaxChars = 18;
        const float BoardWidth = 1.05f, BoardHeight = .36f;
        Func<string> owner;
        TextMesh text;
        GameObject sign;
        string shown;
        float timer;

        /// <summary>Build a nameplate on a house root (origin: centre of the front wall at ground level, +z out of the door).</summary>
        public static SidHouseNameplate Attach(Transform houseRoot, SidHouseType type, Func<string> owner)
        {
            if (!houseRoot || type == null || owner == null) return null;
            var old = houseRoot.Find("Owner nameplate");
            if (old) { old.gameObject.SetActive(false); Destroy(old.gameObject); }
            var go = new GameObject("Owner nameplate");
            go.transform.SetParent(houseRoot, false);
            // Beside the steps, on the lawn: clear of the walkway and the door prompt.
            float x = Mathf.Max(type.deckX.y, type.stepsX.y) + .75f;
            if (type.deckX == Vector2.zero && type.stepsX == Vector2.zero) x = type.Width / 2 + .75f;
            go.transform.localPosition = new Vector3(x, 0, Mathf.Max(.6f, type.stepsFront - .4f));
            go.transform.localRotation = Quaternion.identity;
            var plate = go.AddComponent<SidHouseNameplate>();
            plate.owner = owner;
            plate.Build(houseRoot);
            plate.Refresh(true);
            return plate;
        }

        void Build(Transform houseRoot)
        {
            // Reuse the house's own shader so the sign matches the town's look in whichever pipeline is active.
            Material baseMat = null;
            var r = houseRoot.GetComponentInChildren<MeshRenderer>(true);
            if (r && r.sharedMaterial) baseMat = r.sharedMaterial;
            Material Mat(Color c)
            {
                var m = baseMat ? new Material(baseMat) : new Material(Shader.Find("Standard"));
                m.mainTexture = null; m.color = c; return m;
            }
            var wood = Mat(new Color(.51f, .37f, .22f));
            var board = Mat(new Color(.17f, .27f, .31f));
            var trim = Mat(new Color(.80f, .70f, .52f));

            sign = new GameObject("Sign"); sign.transform.SetParent(transform, false);
            Piece("Post", new Vector3(0, .45f, 0), new Vector3(.09f, .9f, .09f), wood);
            Piece("Board", new Vector3(0, .98f, 0), new Vector3(BoardWidth, BoardHeight, .06f), board);
            Piece("Trim top", new Vector3(0, .98f + BoardHeight / 2 - .015f, .035f), new Vector3(BoardWidth - .04f, .03f, .015f), trim);
            Piece("Trim bottom", new Vector3(0, .98f - BoardHeight / 2 + .015f, .035f), new Vector3(BoardWidth - .04f, .03f, .015f), trim);

            var font = SidUI.Heavy ? SidUI.Heavy : Resources.Load<Font>("Fonts/Nunito-ExtraBold");
            var t = new GameObject("Owner name"); t.transform.SetParent(sign.transform, false);
            // TextMesh reads from -z; turn it to face the street side (+z), just proud of the board.
            t.transform.localPosition = new Vector3(0, .98f, .045f);
            t.transform.localRotation = Quaternion.Euler(0, 180, 0);
            text = t.AddComponent<TextMesh>();
            text.font = font; text.fontSize = 112; text.richText = false;
            text.anchor = TextAnchor.MiddleCenter; text.alignment = TextAlignment.Center;
            text.color = new Color(1f, .95f, .84f);
            var mr = t.GetComponent<MeshRenderer>();
            if (font) mr.sharedMaterial = font.material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            t.AddComponent<SidSignText>();
        }

        void Piece(string name, Vector3 at, Vector3 size, Material mat)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube); c.name = name;
            Destroy(c.GetComponent<Collider>());          // purely visual: never blocks movement or the door
            c.transform.SetParent(sign.transform, false);
            c.transform.localPosition = at; c.transform.localScale = size;
            var mr = c.GetComponent<MeshRenderer>(); mr.sharedMaterial = mat;
        }

        void Update()
        {
            if ((timer -= Time.unscaledDeltaTime) > 0) return;
            timer = .5f; Refresh(false);
        }

        void Refresh(bool force)
        {
            if (!text) return;
            string name = owner != null ? owner() : null;
            name = string.IsNullOrWhiteSpace(name) ? "" : name.Trim();
            if (name.Length > MaxChars) name = name.Substring(0, MaxChars - 1) + ".";
            if (!force && name == shown) return;
            shown = name;
            sign.SetActive(name.Length > 0);
            text.text = name;
            text.characterSize = .02f;
            // Long names shrink to stay inside the board rather than spilling past it.
            var font = text.font;
            if (font && name.Length > 0)
            {
                font.RequestCharactersInTexture(name, text.fontSize);
                float advance = 0;
                foreach (char c in name) if (font.GetCharacterInfo(c, out var glyph, text.fontSize)) advance += glyph.advance;
                float width = advance * text.characterSize / 10f, max = BoardWidth - .12f;
                if (width > max) text.characterSize *= max / width;
            }
        }
    }
}
