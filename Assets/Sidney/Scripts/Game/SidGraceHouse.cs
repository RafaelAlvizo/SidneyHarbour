using System.Linq;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Grace's House on Mount Baker Avenue (ticket 14J, Dec 2026): the home of Grace Mitchell, the town's dressmaker.  It
    /// is a home you can visit, not buy: the front door ("Visit") and the French doors from the terrace take you into the rooms
    /// below the town (SidneyGraceHouseRooms.cs), "Leave" and "Go out" bring you back; E at the stairs takes you up or down.  Grace
    /// comes home in the evening and is then found in her studio (SidNPC.homeInside).  Lives on the estate's root, which stays active
    /// while its room is switched off, and owns the <see cref="SidKind.Visit"/> points (a short note about what you look at).
    /// Online nothing is special: the rooms are ordinary places below the town and everyone sees everyone in them.</summary>
    public class SidGraceHouse : MonoBehaviour
    {
        public static SidGraceHouse I;
        public const string RootName = "Grace's House";
        public const string EstateId = "grace";
        public const string StoreId = "grace_house";
        public SidStore store;
        public Transform building, terrace;
        /// <summary>The painted harbour view in the windows' glass, by day or with the lamps lit from the evening on.</summary>
        public Renderer[] views = new Renderer[0];
        public Material viewDay, viewDusk;

        bool wasInside;

        void OnEnable()
        {
            I = this;
            SidGame.Handlers[SidKind.Visit] = Use;
        }

        void OnDisable()
        {
            if (I == this) I = null;
            if (SidGame.Handlers.TryGetValue(SidKind.Visit, out var h) && h == (System.Action<SidInteractable>)Use) SidGame.Handlers.Remove(SidKind.Visit);
        }

        public bool PlayerInside => store && store.room && SidRoom.Current == store.room;

        /// <summary>Grace is home and inside (SidNPC.homeInside).</summary>
        public static bool OwnerHome => SidNPC.All.Any(n => n && n.castId == EstateId && n.InsideHome);

        void Update()
        {
            bool inside = PlayerInside;
            if (inside && !wasInside)
            {
                SidAudio.Play("chime_soft", 0.25f);
                UpdateWindows();
                SidHUD.I?.Toast(OwnerHome ? "Grace's House. Grace is in her studio: \"Come in, darling, mind the pins!\"" : "Grace's House. Grace is out, but her door is always open to friends.", SidUI.Gold, 4);
            }
            wasInside = inside;
            if (inside && Time.frameCount % 120 == 0) UpdateWindows();
        }

        /// <summary>The windows by day, or at dusk and after dark (from 7 pm to 6 am).</summary>
        void UpdateWindows()
        {
            float h = SidSave.State != null ? SidSave.State.Hours % 24f : 12f;
            bool dusk = h >= 19f || h < 6f;
            var m = dusk ? viewDusk : viewDay; if (!m) return;
            foreach (var r in views) if (r && r.sharedMaterial != m) r.sharedMaterial = m;
        }

        /// <summary>E at one of the house's points: what you are looking at.</summary>
        public static void Use(SidInteractable it)
        {
            if (!it) return;
            SidAudio.Play("paper", 0.35f);
            string text;
            switch (it.id)
            {
                case "sewing": text = "Grace's sewing machine, threaded in lavender. A half-finished table runner waits under the foot."; break;
                case "fabrics": text = "Bolts of linen and cotton, folded quilting squares in every colour. Grace teaches classes here."; break;
                case "chalkboard": text = "Tonight's class: \"Spool & Stitch: the running stitch, the French knot and a cup of tea.\""; break;
                case "mannequin": text = "A summer dress pinned on the form: sage cotton with tiny white flowers."; break;
                case "fireplace": text = "The stone fireplace. A sailboat painting hangs over the mantel, hydrangeas either side."; break;
                case "clock": text = "The grandfather clock ticks softly. It was Grace's grandmother's."; break;
                case "kitchen": text = "The kitchen smells of lemon and fresh bread. The garden door is just past the island."; break;
                case "window": text = "The view over the harbour, all the way to Mount Baker."; break;
                case "bed": text = "Grace's bed, made up with a blue quilt she stitched herself."; break;
                case "guest": text = "A guest room, made up and ready, with its own little bathroom."; break;
                case "books": text = "Pattern books, sewing magazines and a well-thumbed copy of 'The Harbour Quilt'."; break;
                default: text = it.label; break;
            }
            SidHUD.I?.Toast(text, SidUI.Gold, 4.5f);
        }
    }
}
