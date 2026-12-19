using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>
    /// Champ de texte pour les menus VR. Un clic le sélectionne (le clavier virtuel s'ouvre) : les touches tapées vont dans le champ au lieu de Windows.
    /// Entrée valide. Cliquer un autre champ valide aussi celui-ci.
    /// </summary>
    public class SnepEyeVrTextField : MonoBehaviour, IPointerClickHandler
    {
        public static SnepEyeVrTextField Current;
        public string text = "";
        public string placeholder = "";
        public int maxLength = 64;
        public Action<string> onChanged;   // à chaque touche
        public Action<string> onSubmit;    // Entrée, ou champ quitté
        public Text label;
        public Image bg;
        bool focused;

        static Color NormalColor { get { return SnepEyeTheme.FieldColor(false); } }
        static Color FocusColor { get { return SnepEyeTheme.FieldColor(true); } }

        public static SnepEyeVrTextField Make(Transform parent, Vector2 pos, Vector2 size, string value, string placeholder, Action<string> onChanged, Action<string> onSubmit, int fontSize = 22)
        {
            var t = SnepEyeVrUi.Rect(parent, "Champ", pos, size);
            var img = t.gameObject.AddComponent<Image>();
            img.color = NormalColor;
            SnepEyeTheme.SetRounded(img, SnepEyeTheme.Radius(t, SnepEyeSettings.StyleFor(SnepEyeTheme.ElemOf(t)).corner, 18, 4));   // concentrique avec le cadre qui le contient
            var f = t.gameObject.AddComponent<SnepEyeVrTextField>();
            f.bg = img;
            f.text = value ?? "";
            f.placeholder = placeholder;
            f.onChanged = onChanged;
            f.onSubmit = onSubmit;
            f.label = SnepEyeVrUi.Label(t, "", new Vector2(0f, 0f), new Vector2(size.x - 16f, size.y), fontSize, TextAnchor.MiddleLeft);
            f.Refresh();
            return f;
        }

        public void OnPointerClick(PointerEventData e) { Focus(); }

        public void Focus()
        {
            if (Current != null && Current != this) Current.Blur();
            Current = this;
            focused = true;
            SnepEyeKeyboard.CharSink = Type;
            SnepEyeKeyboard.VkSink = Key;
            bg.color = FocusColor;
            Refresh();
            if (SnepEyeDock.Instance != null) SnepEyeDock.Instance.ShowKeyboard();
        }

        public void Blur()
        {
            if (!focused) return;
            focused = false;
            if (Current == this) { Current = null; SnepEyeKeyboard.CharSink = null; SnepEyeKeyboard.VkSink = null; }
            bg.color = NormalColor;
            Refresh();
            if (onSubmit != null) onSubmit(text);
        }

        void Type(char c)
        {
            if (c < 32 || text.Length >= maxLength) return;
            text += c;
            if (onChanged != null) onChanged(text);
            Refresh();
        }

        void Key(ushort vk)
        {
            if (vk == 0x08 && text.Length > 0) { text = text.Substring(0, text.Length - 1); if (onChanged != null) onChanged(text); Refresh(); }
            else if (vk == 0x0D) Blur();
        }

        public void SetText(string s) { text = s ?? ""; Refresh(); }

        void Refresh()
        {
            if (label == null) return;
            bool empty = text.Length == 0 && !focused;
            label.text = empty ? placeholder : text + (focused ? "|" : "");
            label.color = empty ? new Color(1f, 1f, 1f, 0.4f) : Color.white;
        }

        void OnDestroy()
        {
            if (Current == this) { Current = null; SnepEyeKeyboard.CharSink = null; SnepEyeKeyboard.VkSink = null; }
        }
    }
}
