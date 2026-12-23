using System.Collections.Generic;
using UnityEngine;

namespace SidneyHarbor.Game
{
    /// <summary>Every household chore the board can list: the fourteen web chores (Stitching Sidney's household
    /// minigames), rebuilt natively.  Titles, blurbs and accent colours are the web task cards'.  Each pays its
    /// <see cref="ChoreEntry.coins"/> when it is ticked off today's list (SH-068): the longer ones pay more.</summary>
    public static class SidChoreCatalog
    {
        static Color C(string hex) => SidUI.Hex(hex);

        public static readonly List<ChoreEntry> All = new List<ChoreEntry>
        {
            new ChoreEntry { id = "laundry", coins = 200, title = "Laundry", blurb = "Sort the clothes and start the wash.", emoji = "basket", color = C("#7fb3d5"),
                how = new[] { "Drag each item into its basket.", "Load the basket the note asks for.", "Pick the right cycle and press Start." }, make = () => new ChoreLaundry() },
            new ChoreEntry { id = "fixLeaks", coins = 130, title = "Fix Leaks", blurb = "Stop the drips under the sink.", emoji = "wrench", color = C("#76c7c0"),
                how = new[] { "Spot the dripping joint and click it.", "Drag around the joint, clockwise.", "Keep turning until the drip stops." }, make = () => new ChoreFixLeaks() },
            new ChoreEntry { id = "windowCleaning", coins = 160, title = "Window Cleaning", blurb = "Wipe the grime off the glass.", emoji = "window", color = C("#a3d9f5"),
                how = new[] { "Hold and drag to spray the grime.", "Switch to the cloth.", "Scrub until the glass sparkles." }, make = () => new ChoreWindows() },
            new ChoreEntry { id = "resetWifi", coins = 100, title = "Reset Wi-Fi Router", blurb = "Get the internet back online.", emoji = "antenna", color = C("#b39ddb"),
                how = new[] { "Switch the router off.", "Plug the loose cable into its port.", "Switch it back on and wait." }, make = () => new ChoreWifi() },
            new ChoreEntry { id = "trimBushes", coins = 160, title = "Trim Bushes", blurb = "Shape the hedges in the yard.", emoji = "scissors", color = C("#8bc48a"),
                how = new[] { "Hold and drag the clippers.", "Snip the stray growth outside the shape.", "Leave the healthy bush alone." }, make = () => new ChoreBushes() },
            new ChoreEntry { id = "changeBatteries", coins = 100, title = "Change Batteries", blurb = "Swap out the dead batteries.", emoji = "battery", color = C("#f2c46d"),
                how = new[] { "Slide the cover down.", "Pull out the dead batteries.", "Match + and - (click to flip), then close it." }, make = () => new ChoreBatteries() },
            new ChoreEntry { id = "waterPlants", coins = 130, title = "Water Plants / Seeds", blurb = "Give every pot a drink.", emoji = "potted_plant", color = C("#e8a87c"),
                how = new[] { "Drag the can over a wilted plant.", "Hold to pour.", "Water the seed bed too." }, make = () => new ChorePlants() },
            new ChoreEntry { id = "cuttingGrass", coins = 160, title = "Cutting Grass", blurb = "Mow the lawn and tidy the yard.", emoji = "seedling", color = C("#71ad65"),
                how = new[] { "Press near the mower.", "Drag to steer it over the tall grass.", "Go round the bushes and pots." }, make = () => new ChoreGrass() },
            new ChoreEntry { id = "dusting", coins = 130, title = "Dusting", blurb = "Clear the dust from every surface.", emoji = "broom", color = C("#d6a86e"),
                how = new[] { "Grab the duster and sweep the shelf.", "Click each object to lift it.", "Dust underneath so it settles back." }, make = () => new ChoreDusting() },
            new ChoreEntry { id = "washingDishes", coins = 130, title = "Washing Dishes", blurb = "Scrub and rinse the dirty dishes.", emoji = "plate", color = C("#69b9d0"),
                how = new[] { "Drag a dish into the wash.", "Scrub it with the sponge, then tap the tap.", "Put it in the drying rack." }, make = () => new ChoreDishes() },
            new ChoreEntry { id = "takeOutTrash", coins = 100, title = "Take Out Trash", blurb = "Bag the rubbish and take it outside.", emoji = "wastebasket", color = C("#87928b"),
                how = new[] { "Drag each bag to a bin.", "Black bags go in the black bin.", "Blue bags go in the blue bin." }, make = () => new ChoreTrash() },
            new ChoreEntry { id = "fuseBox", coins = 100, title = "Fuse Box", blurb = "Restore power at the fuse box.", emoji = "zap", color = C("#e5ad4f"),
                how = new[] { "Find the tripped breaker.", "Slide it all the way down to OFF.", "Then slide it back up to ON." }, make = () => new ChoreFuseBox() },
            new ChoreEntry { id = "mopFloor", coins = 160, title = "Mop Floor", blurb = "Mop the floor until it shines.", emoji = "bucket", color = C("#5eb4a8"),
                how = new[] { "Drop the mop in the water.", "Click it to wring it out.", "Mop every stain, even under the furniture." }, make = () => new ChoreMop() },
            new ChoreEntry { id = "leafBlowing", coins = 130, title = "Leaf Cleaning / Blowing", blurb = "Gather the fallen leaves outside.", emoji = "fallen_leaf", color = C("#d9834f"),
                how = new[] { "Hold the blower and drag.", "Aim the air behind the leaves.", "Blow every leaf onto the tarp." }, make = () => new ChoreLeaves() },
        };

        public static ChoreEntry Get(string id) => id == null ? null : All.Find(e => e.id == id);
    }
}
