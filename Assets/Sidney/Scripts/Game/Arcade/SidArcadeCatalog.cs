using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>The games every Harbor Arcade machine offers (one shared list, so all twenty cabinets are the same).
    /// These are the eleven StitchingGame "Parlor Arcade" minigames, rebuilt natively for the town.  An entry with
    /// <c>available = false</c> is shown locked ("Coming soon") and can't be started.</summary>
    public static class SidArcadeCatalog
    {
        static readonly Color Yellow = ArcUI.Cabinet[0], Red = ArcUI.Cabinet[1], Teal = ArcUI.Cabinet[2], Pink = ArcUI.Cabinet[3], Violet = ArcUI.Cabinet[4], Blue = ArcUI.Cabinet[5];

        public static readonly List<ArcadeEntry> All = new List<ArcadeEntry>
        {
            new ArcadeEntry { id = "find-differences", title = "Find the Differences", skill = "Observation", color = Teal,
                blurb = "Spot the changed stitches between two parlor scenes.", how = "Click every change you spot. Three rooms, gentle to tricky.",
                make = () => new ArcFindDifferences(), cover = (r, w, h) => PictureCover(r, w, h, "fd1_original", "magnifier") },
            new ArcadeEntry { id = "vanished-sampler", title = "The Vanished Sampler Case", skill = "Mystery", color = Violet,
                blurb = "Collect clues in the stitching room, then find who is lying.", how = "Search the room, collect six clues, question four suspects.",
                make = () => new ArcVanishedSampler(), cover = (r, w, h) => PictureCover(r, w, h, "sampler_room", "footprints", 0.75f) },
            new ArcadeEntry { id = "complete-the-stitch", title = "Complete the Stitch", skill = "Pattern", color = Pink,
                blurb = "Choose the missing motif that finishes each pattern.", how = "Read the rows and columns, pick the piece that fits.",
                make = () => new ArcCompleteStitch(), cover = ArcCompleteStitch.Cover },
            new ArcadeEntry { id = "where-i-see-it", title = "Where I See It", skill = "Hidden object", color = Yellow,
                blurb = "Hunt sewing notions hidden around the shop.", how = "Find every notion on the list. Zoom in when they're tiny.",
                make = () => new ArcWhereISeeIt(), cover = (r, w, h) => PictureCover(r, w, h, "shop_interior", "magnifier") },
            new ArcadeEntry { id = "discover-the-code", title = "Discover the Code", skill = "Letters", color = Blue,
                blurb = "Guess the sewing word and stitch the hoop as letters land.", how = "Type or click letters. Six wrong ones and the threads unravel.",
                make = () => new ArcDiscoverCode(), cover = ArcDiscoverCode.Cover },
            new ArcadeEntry { id = "thread-rush", title = "Thread Rush", skill = "Speed", color = Red,
                blurb = "Match crossing notions before the thirty seconds run out.", how = "Click two matching notions as they float by. Be quick!",
                make = () => new ArcThreadRush(), cover = ArcThreadRush.Cover },
            new ArcadeEntry { id = "patchwork-assembly", title = "Patchwork Assembly", skill = "Spatial", color = Teal,
                blurb = "Drag fabric pieces onto the quilt to copy the pattern.", how = "Drag or click pieces onto the quilt. R turns, F flips.",
                make = () => new ArcPatchwork(), cover = ArcPatchwork.Cover },
            new ArcadeEntry { id = "cozy-quilt-studio", title = "Cozy Quilt Studio", skill = "Design", color = Pink,
                blurb = "Design a quilt of your own, then finish when it feels right.", how = "Pick fabrics, shapes and symmetry, and stitch away.",
                make = () => new ArcQuiltStudio(), cover = ArcQuiltStudio.Cover },
            new ArcadeEntry { id = "missing-thimble", title = "The Missing Thimble", skill = "Words", color = Yellow,
                blurb = "Unscramble letters and fill gaps to close each word case.", how = "Type or click the letter tiles, then Check (Enter).",
                make = () => new ArcMissingThimble(), cover = ArcMissingThimble.Cover },
            new ArcadeEntry { id = "tidy-sewing-room", title = "The Tidy Sewing Room", skill = "Sorting", color = Violet,
                blurb = "Catch falling notions and sort them into the right baskets.", how = "Move the basket with the mouse or A/D and the arrows.",
                make = () => new ArcTidySewingRoom(), cover = ArcTidySewingRoom.Cover },
            new ArcadeEntry { id = "notions-cabinet", title = "The Notions Cabinet", skill = "Planning", color = Red,
                blurb = "Plan each move so every drawer holds one kind of item.", how = "Click an item, then the drawer it should go to.",
                make = () => new ArcNotionsCabinet(), cover = ArcNotionsCabinet.Cover },
        };

        // ------------------------------------------------------------------ cover helpers
        public static void PictureCover(RectTransform r, float w, float h, string scene, string emoji, float shade = 0.9f)
        {
            ArcUI.Cover(r, SidArcadeArt.Scene(scene), 0, 0, w, h, new Color(shade, shade, shade, 1));
            var e = ArcUI.Emoji(r, emoji, w - h * 0.32f, h * 0.68f, h * 0.5f);
            var sh = e.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0, 0, 0, 0.35f); sh.effectDistance = new Vector2(0, -4);
        }

        /// <summary>A cream letter tile with a wooden lip (word games, covers).</summary>
        public static RectTransform LetterTile(Transform parent, string letter, float cx, float cy, float size, float rot = 0, Color? face = null, Color? ink = null)
        {
            var t = ArcUI.Box(parent, "Tile " + letter, 0, 0, size, size).CC(cx, cy, size, size);
            ArcUI.Panel(t, SidUI.Hex("#9A683D"), 0, size * 0.08f, size, size, SidUI.Round, "Lip");
            var f = ArcUI.Panel(t, face ?? SidUI.Hex("#FFF1CC"), 0, 0, size, size, SidUI.Round, "Face");
            var o = f.gameObject.AddComponent<Outline>(); o.effectColor = SidUI.Hex("#D1A36B"); o.effectDistance = new Vector2(1.5f, -1.5f);
            ArcUI.Txt(f.transform, letter, (int)(size * 0.6f), ArcUI.Display, ink ?? SidUI.Hex("#476B63"), TextAnchor.MiddleCenter, 0, 0, size, size, "Letter");
            t.localRotation = Quaternion.Euler(0, 0, rot);
            return t;
        }
    }
}
