using UnityEngine;

namespace SnepEye
{
    /// <summary>Une touche du clavier virtuel (créée par SnepEyeKeyboard). Couleurs : style "Clavier" (SnepEyeSettings).</summary>
    public class SnepEyeKey : MonoBehaviour, ISnepEyePointerTarget
    {
        public SnepEyeKeyboard keyboard;
        public SnepEyeKeyboard.KeyDef def;
        public TextMesh label;
        public Renderer quad;
        public Renderer icon;   // roue (touche réglages) : dessin à la place du texte
        public bool active;   // Maj / Ctrl / Alt enfoncées

        // animation lumineuse (posée par SnepEyeKeyboard)
        public Color animColor;
        public float animAmount;      // 0..1 : part de la couleur animée
        public Vector2 pos;           // position sur le clavier (m), pour les vagues
        public float seed;            // valeur aléatoire fixe par touche (scintillement)
        public float flash;           // 1 quand on vient d'appuyer (animation "Reactif")

        bool hover, down;

        /// <summary>Touche de la rangée de réglages (AZERTY, QWERTY, pavé num.) : pas d'animation lumineuse, elle prend les couleurs des fenêtres (style Menus) pour que l'état choisi reste lisible.</summary>
        public bool IsSetting
        {
            get { return def != null && (def.kind == SnepEyeKeyboard.Kind.SetAzerty || def.kind == SnepEyeKeyboard.Kind.SetQwerty || def.kind == SnepEyeKeyboard.Kind.Numpad); }
        }

        public void Refresh()
        {
            if (quad == null) return;
            var st = SnepEyeSettings.StyleFor(IsSetting ? SnepEyeElem.Menus : SnepEyeElem.Keyboard);
            Color baseC = st.button;
            if (!IsSetting && animAmount > 0.001f) baseC = Color.Lerp(baseC, animColor, animAmount);
            Color c = down ? Color.Lerp(st.accent, Color.white, 0.25f)
                    : active ? Color.Lerp(baseC, st.accent, 0.85f)
                    : hover ? Color.Lerp(baseC, st.accent, 0.5f)
                    : baseC;
            c.a = Mathf.Lerp(1f, st.alpha, 0.5f);
            quad.sharedMaterial.color = c;
            if (label != null) label.color = st.text;
            if (icon != null) icon.sharedMaterial.color = st.text;
        }

        public void OnPointerEnter() { hover = true; Refresh(); }
        public void OnPointerExit() { hover = false; down = false; Refresh(); }
        public void OnPointerHover(Vector3 world) { }

        public void OnPointerDown(Vector3 world, int button)
        {
            if (button != 0) return;
            down = true;
            Refresh();
            keyboard.Press(def);
        }

        public void OnPointerUp(Vector3 world, int button) { down = false; Refresh(); }
    }

    /// <summary>Poignée du clavier virtuel : barre = déplacer (bouton gauche ou droit), coin = changer la taille.</summary>
    public class SnepEyeKeyboardHandle : MonoBehaviour, ISnepEyePointerTarget, ISnepEyePointerDrag
    {
        public enum Kind { Move, Resize }
        public Kind kind;
        public SnepEyeKeyboard keyboard;
        public Renderer rend;
        bool hover, dragging;

        public void Refresh()
        {
            if (rend == null) return;
            var st = SnepEyeSettings.StyleFor(SnepEyeElem.Keyboard);
            Color c = (hover || dragging) ? st.accent : Color.Lerp(st.button, st.text, 0.15f);
            c.a = Mathf.Lerp(1f, st.alpha, 0.5f);
            rend.sharedMaterial.color = c;
        }

        public void OnPointerEnter() { hover = true; Refresh(); }
        public void OnPointerExit() { hover = false; Refresh(); }
        public void OnPointerHover(Vector3 world) { }

        public void OnPointerDown(Vector3 world, int button)
        {
            dragging = true;
            Refresh();
            keyboard.BeginDrag(kind, world);
        }

        public void OnPointerUp(Vector3 world, int button)
        {
            if (!dragging) return;
            dragging = false;
            Refresh();
            keyboard.EndDrag();
        }

        public void OnDrag(Ray ray) { if (dragging) keyboard.Drag(ray); }
    }
}
