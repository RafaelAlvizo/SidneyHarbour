using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    public sealed class SidTownLoading : MonoBehaviour
    {
        static SidTownLoading current;
        public static bool Visible => current;

        RectTransform boat;
        readonly RectTransform[] dots = new RectTransform[3];
        CanvasGroup sheet;
        bool opening;

        public static SidTownLoading Show()
        {
            // Create the HUD first so its fade stays underneath the illustration during startup.
            SidHUD.Create();
            var paper = SidUI.Panel(SidUI.RootRT, SidUI.Hex("#FFF6E5"), name: "Single Player loading");
            paper.sprite = null;
            paper.rectTransform.Fill();
            current = paper.gameObject.AddComponent<SidTownLoading>();
            current.Build(paper.rectTransform);
            return current;
        }

        void Build(RectTransform root)
        {
            sheet = gameObject.AddComponent<CanvasGroup>();
            var centre = Vector2.one * .5f;
            var card = SidUI.New("Mail boat vignette", root);
            card.At(centre, Vector2.zero, new Vector2(760, 610));
            var fit = card.gameObject.AddComponent<SidScreenFit>();
            fit.designSize = card.sizeDelta;
            fit.Refresh();

            boat = SidUI.New("Harbour mail boat", card);
            boat.At(centre, new Vector2(0, 52), new Vector2(588, 392));
            var art = boat.gameObject.AddComponent<RawImage>();
            art.texture = Resources.Load<Texture2D>("UI/Title/HarbourMail");
            art.raycastTarget = false;

            var label = SidUI.Label(card, "Sailing to Sidney Harbour", 44, SidUI.Heavy, SidUI.Hex("#244953"), TextAnchor.MiddleCenter);
            label.rectTransform.At(centre, new Vector2(0, -204), new Vector2(740, 84));
            for (int i = 0; i < dots.Length; i++)
            {
                var dot = SidUI.Panel(card, SidUI.Hex("#468B86"), SidUI.Circle, "Loading dot");
                dot.raycastTarget = false;
                dots[i] = dot.rectTransform.At(centre, new Vector2((i - 1) * 26, -266), Vector2.one * 12);
            }
        }

        public void Begin(Action start)
        {
            StartCoroutine(OpenAfterFirstFrame(start));
        }

        IEnumerator OpenAfterFirstFrame(Action start)
        {
            yield return null;
            opening = true;
            start();
        }

        void Update()
        {
            var game = SidGame.I;
            if (opening && (!game || (!SidOnline.Busy && !game.Starting)))
            {
                Dismiss();
                return;
            }
            if (opening && game.Started)
            {
                sheet.alpha = Mathf.MoveTowards(sheet.alpha, 0, Time.unscaledDeltaTime * 3.5f);
                if (sheet.alpha <= 0) Dismiss();
                return;
            }
            if (SidSave.Settings.reduceMotion) return;
            float phase = Time.unscaledTime * 2.2f;
            boat.anchoredPosition = new Vector2(4 * Mathf.Cos(phase), 52 + 7 * Mathf.Sin(phase));
            boat.localRotation = Quaternion.Euler(0, 0, 2 * Mathf.Sin(phase - .6f));
            for (int i = 0; i < dots.Length; i++)
                dots[i].anchoredPosition = new Vector2((i - 1) * 26, -266 + 6 * Mathf.Max(0, Mathf.Sin(phase * 1.6f - i * .8f)));
        }

        void Dismiss()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDisable() { if (current == this) current = null; }
    }
}
