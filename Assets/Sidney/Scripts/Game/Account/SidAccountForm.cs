using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SidneyHarbor.Game
{
    /// <summary>Keyboard and live hints for an account form (sign-in card, profile dialogs): Tab / Shift+Tab move between
    /// the fields, Enter sends, and a nametag field is checked against the server half a second after typing stops.</summary>
    public sealed class SidAccountForm : MonoBehaviour
    {
        public readonly List<InputField> fields = new List<InputField>();
        public Action submit;
        public Button submitButton;
        Coroutine pending;
        int serial;

        public void Setup(Action onSubmit, Button button, params InputField[] inputs)
        {
            submit = onSubmit; submitButton = button;
            fields.Clear(); fields.AddRange(inputs);
        }

        void Update()
        {
            if (fields.Count == 0) return;
            if (Input.GetKeyDown(KeyCode.Tab))
            {
                int i = fields.FindIndex(f => f && f.isFocused);
                int step = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1;
                Focus(fields[i < 0 ? 0 : (i + step + fields.Count) % fields.Count]);
            }
            else if ((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && submit != null && (!submitButton || submitButton.interactable))
            {
                // only from a field (or nothing selected): Enter on a focused button already clicks that button
                var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
                if (!selected || fields.Exists(f => f && f.gameObject == selected)) submit();
            }
        }

        public static void Focus(InputField f)
        {
            if (!f || !f.gameObject.activeInHierarchy) return;
            f.Select(); f.ActivateInputField();
        }

        /// <summary>Show under <paramref name="hint"/> whether the nametag typed into <paramref name="field"/> is free.</summary>
        public void WatchNametag(InputField field, Text hint, string idle)
        {
            field.onValueChanged.AddListener(v =>
            {
                if (pending != null) StopCoroutine(pending);
                pending = isActiveAndEnabled ? StartCoroutine(CheckSoon(v, hint, idle)) : null;
            });
        }

        IEnumerator CheckSoon(string value, Text hint, string idle)
        {
            int mine = ++serial;
            if (string.IsNullOrWhiteSpace(value)) { Say(hint, idle, SidUI.InkSoft); yield break; }
            var problem = SidNametag.Problem(value);
            if (problem != null) { Say(hint, problem, SidUI.Coral); yield break; }
            Say(hint, "Checking \"" + SidNametag.Clean(value) + "\"...", SidUI.InkSoft);
            yield return new WaitForSecondsRealtime(0.5f);
            SidAccount.CheckNametag(value, (a, message) =>
            {
                if (mine != serial || !hint) return;
                switch (a)
                {
                    case SidAccount.Availability.Free: Say(hint, "\"" + SidNametag.Clean(value) + "\" is free.", SidUI.SageDark); break;
                    case SidAccount.Availability.Mine: Say(hint, message, SidUI.SageDark); break;
                    case SidAccount.Availability.Error: Say(hint, "Couldn't check right now: " + message, SidUI.InkSoft); break;
                    default: Say(hint, message, SidUI.Coral); break;
                }
            });
        }

        public static void Say(Text label, string text, Color color)
        {
            if (!label) return;
            label.text = text ?? ""; label.color = color;
        }
    }
}
