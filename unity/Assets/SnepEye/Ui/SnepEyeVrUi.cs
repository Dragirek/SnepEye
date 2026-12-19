using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>Petits outils pour construire par code des menus Unity UI en World Space, cliquables avec la télécommande.</summary>
    public static class SnepEyeVrUi
    {
        // Couleurs courantes du style des menus (SnepEyeSettings)
        public static Color Bg { get { var st = SnepEyeSettings.StyleFor(SnepEyeElem.Menus); var c = st.bg; c.a = st.alpha; return c; } }
        public static Color Btn { get { return SnepEyeSettings.StyleFor(SnepEyeElem.Menus).button; } }
        public static Color Accent { get { return SnepEyeSettings.StyleFor(SnepEyeElem.Menus).accent; } }

        /// <summary>Texte en couleur d'accent, qui suit le style choisi.</summary>
        public static Text MakeAccent(this Text t)
        {
            if (t != null) SnepEyeTheme.Attach(t.gameObject, SnepEyeRole.AccentText);
            return t;
        }

        /// <summary>Tete de l'utilisateur (renseignee par SnepEyePassthrough) : sert a masquer le dos des menus.</summary>
        public static Transform ViewHead;

        static Font font;
        public static Font GetFont()
        {
            if (font != null) return font;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch (Exception) { }
            if (font == null) font = Font.CreateDynamicFontFromOSFont("Arial", 64);
            return font;
        }

        /// <summary>Taille d'un pixel d'interface en mètres : 1 mm x 0,375 x le réglage général "Taille de l'interface" (100 % = fenêtres d'environ 30 cm).</summary>
        public const float UnitScale = 0.000375f;
        public static float BaseScale { get { return UnitScale * Mathf.Clamp(SnepEyeSettings.Current.uiScale, 0.4f, 3f); } }

        /// <summary>Annoncé quand la taille générale change : reçoit la nouvelle BaseScale.</summary>
        public static event Action<float> UiScaleChanged;

        static readonly Dictionary<Canvas, float> tracked = new Dictionary<Canvas, float>();   // canvas -> BaseScale avec laquelle il a été dimensionné

        /// <summary>À appeler quand le réglage général change : met à l'échelle les fenêtres déjà ouvertes en gardant leur redimensionnement manuel.</summary>
        public static void ApplyUiScale()
        {
            float now = BaseScale;
            var keys = new List<Canvas>(tracked.Keys);
            foreach (var k in keys)
            {
                if (k == null) { tracked.Remove(k); continue; }
                float was = tracked[k];
                if (Mathf.Abs(now - was) < 1e-8f) continue;
                k.transform.localScale *= now / was;
                tracked[k] = now;
            }
            var ev = UiScaleChanged;
            if (ev != null) ev(now);
        }

        /// <summary>Canvas World Space de 'size' pixels ; 1 pixel = 0,375 mm x la taille générale. Pas encore actif dans la scène : à placer par l'appelant.
        /// scaled = faux : garde 1 pixel = 1 mm (étalonnage, où la géométrie est calculée en pixels). Le dock gère lui-même son échelle.</summary>
        public static Canvas NewCanvas(string name, Vector2 size, SnepEyeElem elem = SnepEyeElem.Menus, bool scaled = true)
        {
            var go = new GameObject(name);
            go.AddComponent<SnepEyeThemeScope>().elem = elem;
            var c = go.AddComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<SnepEyeBackFace>();   // le dos du menu est vide (pas de texte a l'envers)
            if (scaled && elem != SnepEyeElem.Dock) go.AddComponent<SnepEyeSizeAnim>();   // la fenetre change de taille en glissant, pas d'un coup
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * (scaled ? BaseScale : 0.001f);
            if (scaled && elem != SnepEyeElem.Dock) tracked[c] = BaseScale;
            var bg = new GameObject("Fond", typeof(RectTransform));
            bg.transform.SetParent(go.transform, false);
            var brt = (RectTransform)bg.transform;
            brt.anchorMin = Vector2.zero; brt.anchorMax = Vector2.one; brt.offsetMin = brt.offsetMax = Vector2.zero;
            var img = bg.AddComponent<Image>();
            img.raycastTarget = false;
            SnepEyeTheme.Attach(bg, SnepEyeRole.Surface);
            return c;
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 pos, Vector2 size) { return Child(parent, name, pos, size); }

        static RectTransform Child(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            var g = new GameObject(name, typeof(RectTransform));
            g.transform.SetParent(parent, false);
            var rt = (RectTransform)g.transform;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static Text Label(Transform parent, string text, Vector2 pos, Vector2 size, int fontSize = 26, TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            var rt = Child(parent, "Texte", pos, size);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = GetFont();
            t.fontSize = fontSize;
            t.alignment = anchor;
            t.alignByGeometry = true;   // centré sur le dessin réel des lettres, pas sur leurs marges internes
            t.color = Color.white;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            SnepEyeTheme.Attach(rt.gameObject, SnepEyeRole.Text);
            SnepEyeLocText.Attach(t, text);
            SnepEyeFitText.Ensure(t, fontSize);   // un texte trop long (autres langues) rétrécit au lieu de dépasser de son menu
            return t;
        }

        /// <summary>
        /// Place le texte d'un bouton (ou n'importe quel texte) à une position et une taille PRÉCISES, en pixels du menu, relatives au centre de son parent.
        /// À utiliser à la place de offsetMin / offsetMax : ces deux-là, sur un texte ancré au centre, donnent une largeur négative (texte invisible) ou minuscule.
        /// </summary>
        public static void PlaceLabel(Text t, Vector2 pos, Vector2 size, TextAnchor anchor)
        {
            if (t == null) return;
            var rt = t.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            t.alignment = anchor;
        }

        public static Button MakeButton(Transform parent, string text, Vector2 pos, Vector2 size, UnityAction onClick, out Text label, int fontSize = 26)
        {
            var rt = Child(parent, "Bouton", pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            SnepEyeTheme.Attach(rt.gameObject, SnepEyeRole.Button, 24);
            b.onClick.AddListener(() => SnepEyeUiSound.Play(SnepEyeUiSnd.Click));
            if (onClick != null) b.onClick.AddListener(onClick);
            label = Label(rt, text, Vector2.zero, size, fontSize, TextAnchor.MiddleCenter);
            return b;
        }

        /// <summary>Curseur horizontal (Slider Unity UI). Le texte 'valueLabel' (facultatif) est mis à jour par l'appelant.</summary>
        public static Slider MakeSlider(Transform parent, Vector2 pos, Vector2 size, float min, float max, float value, UnityAction<float> onChange)
        {
            var root = Child(parent, "Curseur", pos, size);
            var bgImg = root.gameObject.AddComponent<Image>();
            SnepEyeTheme.Attach(root.gameObject, SnepEyeRole.Track, 14);

            var fillArea = Child(root, "Zone remplie", Vector2.zero, Vector2.zero);
            fillArea.anchorMin = new Vector2(0f, 0.3f); fillArea.anchorMax = new Vector2(1f, 0.7f);
            fillArea.offsetMin = new Vector2(14f, 0f); fillArea.offsetMax = new Vector2(-14f, 0f);
            var fill = Child(fillArea, "Remplissage", Vector2.zero, new Vector2(10f, 0f));
            var fillImg = fill.gameObject.AddComponent<Image>();
            SnepEyeTheme.Attach(fill.gameObject, SnepEyeRole.Accent, 8);

            var handleArea = Child(root, "Zone poignee", Vector2.zero, Vector2.zero);
            handleArea.anchorMin = Vector2.zero; handleArea.anchorMax = Vector2.one;
            handleArea.offsetMin = new Vector2(14f, 0f); handleArea.offsetMax = new Vector2(-14f, 0f);
            var handle = Child(handleArea, "Poignee", Vector2.zero, new Vector2(30f, 0f));
            var hImg = handle.gameObject.AddComponent<Image>();
            SnepEyeTheme.Attach(handle.gameObject, SnepEyeRole.Handle, 15);

            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fill;
            s.handleRect = handle;
            s.targetGraphic = hImg;
            s.direction = Slider.Direction.LeftToRight;
            s.minValue = min;
            s.maxValue = max;
            s.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
            s.onValueChanged.AddListener(v => SnepEyeUiSound.Play(SnepEyeUiSnd.Tick));
            if (onChange != null) s.onValueChanged.AddListener(onChange);
            return s;
        }

        /// <summary>Curseur vertical (fader de table de mixage) : le bas = min, le haut = max. La poignée est large, comme le capuchon d'un fader.</summary>
        public static Slider MakeVSlider(Transform parent, Vector2 pos, Vector2 size, float min, float max, float value, UnityAction<float> onChange)
        {
            var root = Child(parent, "Fader", pos, size);
            root.gameObject.AddComponent<Image>();
            SnepEyeTheme.Attach(root.gameObject, SnepEyeRole.Track, 14);

            var fillArea = Child(root, "Zone remplie", Vector2.zero, Vector2.zero);
            fillArea.anchorMin = new Vector2(0.42f, 0f); fillArea.anchorMax = new Vector2(0.58f, 1f);
            fillArea.offsetMin = new Vector2(0f, 16f); fillArea.offsetMax = new Vector2(0f, -16f);
            var fill = Child(fillArea, "Remplissage", Vector2.zero, new Vector2(0f, 10f));
            fill.gameObject.AddComponent<Image>();
            SnepEyeTheme.Attach(fill.gameObject, SnepEyeRole.Accent, 8);

            var handleArea = Child(root, "Zone poignee", Vector2.zero, Vector2.zero);
            handleArea.anchorMin = Vector2.zero; handleArea.anchorMax = Vector2.one;
            handleArea.offsetMin = new Vector2(0f, 16f); handleArea.offsetMax = new Vector2(0f, -16f);
            var handle = Child(handleArea, "Poignee", Vector2.zero, new Vector2(0f, 32f));
            var hImg = handle.gameObject.AddComponent<Image>();
            SnepEyeTheme.Attach(handle.gameObject, SnepEyeRole.Handle, 8);

            var s = root.gameObject.AddComponent<Slider>();
            s.fillRect = fill;
            s.handleRect = handle;
            s.targetGraphic = hImg;
            s.direction = Slider.Direction.BottomToTop;
            s.minValue = min;
            s.maxValue = max;
            s.SetValueWithoutNotify(Mathf.Clamp(value, min, max));
            if (onChange != null) s.onValueChanged.AddListener(onChange);
            return s;
        }

        /// <summary>Conteneur collé en haut du canvas, de hauteur nulle : placer les éléments avec des y négatifs (vers le bas), puis appeler FitHeight.</summary>
        public static RectTransform NewContent(Canvas c)
        {
            var rt = Child(c.transform, "Contenu", Vector2.zero, Vector2.zero);
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            return rt;
        }

        /// <summary>Ajuste la hauteur du canvas au contenu (hauteur en pixels). Le haut reste en place.</summary>
        public static void FitHeight(Canvas c, float height)
        {
            var rt = (RectTransform)c.transform;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        }

        /// <summary>Roue crantée dessinée par code (icône du bouton Réglages).</summary>
        public static Sprite GearSprite()
        {
            const int N = 96;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
            var px = new Color32[N * N];
            float c = (N - 1) * 0.5f;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float dx = x - c, dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dy, dx);
                    float outer = 34f + (Mathf.Sin(a * 8f) > 0f ? 9f : 0f);
                    bool on = r < outer && r > 14f;
                    px[y * N + x] = on ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            tex.SetPixels32(px);
            tex.Apply(true);
            tex.filterMode = FilterMode.Bilinear;
            return Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f);
        }
    }

    /// <summary>
    /// Réduit la taille d'un texte pour qu'il tienne dans sa zone, sans jamais dépasser sa taille de départ (au plus 45 % de réduction) :
    /// texte sur une ligne (largeur) ou paragraphe qui revient à la ligne (hauteur). Se remet à jour quand le texte ou la zone change.
    /// Si le code change lui-même la taille de police après coup, la nouvelle taille devient la taille de départ.
    /// </summary>
    public class SnepEyeFitText : MonoBehaviour
    {
        Text t;
        int baseSize, minSize, applied;
        string last;
        float lastW = -1f, lastH = -1f;

        public void Init(Text text, int size)
        {
            t = text;
            SetBase(size);
        }

        /// <summary>Ajoute le composant au texte s'il n'y est pas déjà (jamais deux : ils se disputeraient la taille), puis règle sa taille de départ.</summary>
        public static void Ensure(Text text, int size)
        {
            if (text == null) return;
            var f = text.GetComponent<SnepEyeFitText>();
            if (f == null) f = text.gameObject.AddComponent<SnepEyeFitText>();
            f.Init(text, size);
        }

        void SetBase(int size)
        {
            baseSize = size;
            applied = size;
            minSize = Mathf.Max(9, Mathf.RoundToInt(size * 0.55f));
            last = null;
        }

        void LateUpdate()
        {
            if (t == null) return;
            if (t.fontSize != applied) SetBase(t.fontSize);   // le code a changé la taille : on part de la sienne
            string cur = t.text;
            var rt = (RectTransform)transform;
            float w = rt.rect.width, h = rt.rect.height;
            if (string.Equals(cur, last) && Mathf.Abs(w - lastW) < 0.5f && Mathf.Abs(h - lastH) < 0.5f) return;
            last = cur;
            lastW = w;
            lastH = h;
            if (string.IsNullOrEmpty(cur)) return;
            if (t.horizontalOverflow == HorizontalWrapMode.Overflow)
            {
                float avail = w - 14f;
                if (avail < 20f) return;
                t.fontSize = baseSize;
                float pw = t.preferredWidth;
                if (pw > avail) t.fontSize = Mathf.Max(minSize, Mathf.FloorToInt(baseSize * avail / pw));
            }
            else
            {
                if (h < 16f || w < 20f) return;
                t.fontSize = baseSize;
                float ph = t.preferredHeight;
                if (ph > h + 2f)
                {
                    int size = Mathf.Max(minSize, Mathf.FloorToInt(baseSize * Mathf.Sqrt(h / ph)));
                    t.fontSize = size;
                    for (int i = 0; i < 4 && size > minSize && t.preferredHeight > h + 2f; i++) t.fontSize = --size;
                }
            }
            applied = t.fontSize;
        }
    }

    /// <summary>
    /// Quand le contenu d'une fenêtre change et que sa taille change avec (page suivante, liste qui s'allonge...), la fenêtre glisse vers sa nouvelle taille au lieu de sauter.
    /// Le code qui règle la taille ne change pas : ce composant lit la taille demandée à chaque image et affiche une taille qui la rejoint en douceur (environ 0,2 s).
    /// </summary>
    public class SnepEyeSizeAnim : MonoBehaviour
    {
        RectTransform rt;
        Vector2 shown, target;
        bool have, keep;
        Vector3 bottomWorld;

        void Awake() { rt = (RectTransform)transform; }
        void OnEnable() { have = false; keep = false; }

        /// <summary>Une fenêtre qui grandit vers le haut (bas fixe) : la position suit la taille affichée jusqu'à l'arrivée.</summary>
        public void KeepBottom(Vector3 worldBottom) { bottomWorld = worldBottom; keep = true; }

        void LateUpdate()
        {
            Vector2 cur = rt.sizeDelta;
            if (!have) { shown = target = cur; have = true; return; }
            if ((cur - shown).sqrMagnitude > 1e-4f) target = cur;            // le code a demandé une nouvelle taille
            if ((shown - target).sqrMagnitude > 1e-4f)
            {
                shown = Vector2.Lerp(shown, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
                if ((shown - target).sqrMagnitude < 0.25f) shown = target;
            }
            else shown = target;
            if ((rt.sizeDelta - shown).sqrMagnitude > 1e-4f) rt.sizeDelta = shown;
            if (keep)
            {
                transform.position = bottomWorld + transform.up * (shown.y * Mathf.Abs(rt.lossyScale.y));
                if (shown == target) keep = false;
            }
        }
    }
}
