using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Washing up at the cottage sink: scrub each plate clean.</summary>
    public class SidDishes : SidMini
    {
        Texture2D dirt; RawImage dirtImg; Image plate; RectTransform plateRT; int plateIndex; float clean; Text count;
        Color32[] px; const int S = 256;

        public static void Open()
        {
            if (SidHouseSecurity.Gate(SidHouseAction.Chores, Open)) return;
            new GameObject("Dishes").AddComponent<SidDishes>().Begin();
        }

        void Begin()
        {
            Frame("Washing up", "A quiet moment at the kitchen sink", SidUI.Hex("#7FA6BF"));
            var water = SidUI.Panel(stage, SidUI.Hex("#CFE3E6"), SidUI.RoundLg, "Water"); ((RectTransform)water.transform).Fill();
            plate = SidUI.Icon(water.transform, SidUI.Circle, SidUI.Hex("#F6F2EA"), 520); plateRT = (RectTransform)plate.transform; plateRT.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520, 520));
            var rim = SidUI.Icon(plateRT, SidUI.Ring, SidUI.Hex("#7FA6BF"), 520); ((RectTransform)rim.transform).Fill(18);
            dirt = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var d = SidUI.New("Dirt", plateRT); d.Fill(); dirtImg = d.gameObject.AddComponent<RawImage>(); dirtImg.texture = dirt;
            count = SidUI.Label(stage, "", 28, SidUI.Bold, SidUI.Ink, TextAnchor.UpperCenter); ((RectTransform)count.transform).Place(new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -60), Vector2.zero);
            var tip = SidUI.Label(stage, "Hold the mouse button and scrub", 24, SidUI.Body, SidUI.InkSoft, TextAnchor.LowerCenter); ((RectTransform)tip.transform).Place(Vector2.zero, new Vector2(1, 0), new Vector2(0, 10), new Vector2(0, 60));
            NewPlate();
        }

        void NewPlate()
        {
            px = new Color32[S * S];
            var rng = new System.Random(plateIndex * 17 + SidSave.State.day);
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, 0);
            for (int k = 0; k < 9; k++)
            {
                int cx = rng.Next(50, 206), cy = rng.Next(50, 206), r = rng.Next(16, 46);
                var col = k % 3 == 0 ? new Color32(150, 90, 50, 255) : k % 3 == 1 ? new Color32(190, 150, 80, 255) : new Color32(120, 110, 90, 255);
                for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++)
                {
                    float dd = Mathf.Sqrt(x * x + y * y) / r + (float)rng.NextDouble() * 0.25f;
                    if (dd < 1 && cx + x >= 0 && cx + x < S && cy + y >= 0 && cy + y < S) px[(cy + y) * S + cx + x] = new Color32(col.r, col.g, col.b, (byte)(Mathf.Clamp01(1.2f - dd) * 220));
                }
            }
            dirt.SetPixels32(px); dirt.Apply();
            clean = 0; count.text = "Plate " + (plateIndex + 1) + " of 5";
        }

        void Update()
        {
            if (!running) return;
            if (Input.GetMouseButton(0) && RectTransformUtility.ScreenPointToLocalPointInRectangle(plateRT, Input.mousePosition, null, out var lp))
            {
                var r = plateRT.rect;
                int cx = Mathf.RoundToInt((lp.x - r.xMin) / r.width * S), cy = Mathf.RoundToInt((lp.y - r.yMin) / r.height * S);
                bool any = false;
                for (int y = -14; y <= 14; y++) for (int x = -14; x <= 14; x++)
                {
                    int X = cx + x, Y = cy + y; if (X < 0 || Y < 0 || X >= S || Y >= S || x * x + y * y > 196) continue;
                    var c = px[Y * S + X]; if (c.a == 0) continue;
                    c.a = (byte)Mathf.Max(0, c.a - 26); px[Y * S + X] = c; any = true;
                }
                if (any) { dirt.SetPixels32(px); dirt.Apply(); if (Time.frameCount % 12 == 0) SidAudio.Play("scrub", 0.3f, true); }
                plateRT.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(Time.time * 20) * 0.6f);
            }
            if (Time.frameCount % 20 == 0)
            {
                int dirty = 0; for (int i = 0; i < px.Length; i += 7) if (px[i].a > 30) dirty++;
                if (dirty < 25)
                {
                    plateIndex++; SidAudio.Play("chime_soft", 0.5f, true);
                    if (plateIndex >= 5)
                    {
                        running = false;
                        SidHouseSecurity.Run(SidHouseAction.Chores, () =>
                        {
                            var s = SidSave.State; s.dishesWashed++;
                            Results("Sparkling!", 3, "The kitchen is tidy and the kettle's on.\nA clean kitchen makes a happy cottage.");
                        });
                    }
                    else NewPlate();
                }
            }
        }
    }
}
