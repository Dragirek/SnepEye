using UnityEngine;

namespace SnepEye
{
    /// <summary>Poignée d'un écran virtuel (barre de déplacement, coins de redimensionnement, bouton paramètres).</summary>
    public class SnepEyeScreenHandle : MonoBehaviour, ISnepEyePointerTarget, ISnepEyePointerDrag
    {
        public enum Kind { Move, Resize, Settings }
        public Kind kind;
        public SnepEyeScreenPanel panel;
        public Renderer rend;
        public Color baseColor = new Color(0.22f, 0.24f, 0.28f, 1f);
        public Color hoverColor = new Color(0.25f, 0.85f, 1f, 1f);
        MaterialPropertyBlock mpb;
        bool hover, dragging;
        public bool toggled;   // roue : le panneau de l'écran est ouvert

        void SetColor(Color c)
        {
            if (rend == null) return;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            rend.GetPropertyBlock(mpb);
            mpb.SetColor("_Color", c);
            rend.SetPropertyBlock(mpb);
        }

        void Start() { Refresh(); }

        /// <summary>Réapplique la couleur courante (après un changement de style).</summary>
        public void Refresh()
        {
            Color c = baseColor;
            if (hover || dragging) c = Color.Lerp(baseColor, hoverColor, 0.6f);
            if (toggled) c = hoverColor;
            SetColor(c);
        }
        public void OnPointerEnter() { hover = true; Refresh(); panel.SetHover(true); }
        public void OnPointerExit() { hover = false; Refresh(); panel.SetHover(false); }
        public void OnPointerHover(Vector3 worldPoint) { }

        public void OnPointerDown(Vector3 worldPoint, int button)
        {
            if (kind == Kind.Settings) { panel.ToggleSettings(); return; }
            dragging = true;
            Refresh();
            panel.BeginDrag(kind, worldPoint, button);
        }

        public void OnPointerUp(Vector3 worldPoint, int button)
        {
            if (!dragging) return;
            dragging = false;
            Refresh();
            panel.EndDrag();
        }

        public void OnDrag(Ray ray) { if (dragging) panel.Drag(ray); }
    }
}
