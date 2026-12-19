using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Un écran virtuel : affiche un moniteur Windows (capture GPU, voir SnepEyeScreen.dll) sur un rectangle plat dans la pièce
    /// et le rend cliquable avec la télécommande. Créé et géré par SnepEyeScreens.
    ///  - Barre sous l'écran : bouton GAUCHE = déplace tout le groupe collé, bouton DROIT = déplace cet écran seul (il se décolle).
    ///  - Coins : redimensionnent cet écran seulement (le groupe se recolle autour).
    ///  - Bouton "Param." : paramètres (source, images/s, ajouter / retirer un écran...).
    /// </summary>
    public class SnepEyeScreenPanel : MonoBehaviour, ISnepEyePointerTarget
    {
        [NonSerialized] public SnepEyeScreens owner;
        public int slot;
        public int monitor;
        public long hwnd;                                   // != 0 : écran virtuel logiciel = fenêtre d'application (monitor vaut alors -1)
        public string windowTitle = "";
        public bool IsWindow { get { return hwnd != 0; } }
        public int fps = 60;
        public float width = 1.6f;
        [NonSerialized] public SnepEyeScreenPanel parent;   // écran auquel celui-ci est collé (null = libre)
        public int side;                                    // +1 : à droite du parent, -1 : à gauche
        public float hinge = 25f;                           // angle avec le parent (degrés) ; tous les liens d'un cluster ont le même
        public bool open = true;                            // fermé = rangé dans la barre de tâches : objet désactivé, capture arrêtée, aucun calcul

        public float Width { get { return width; } }
        public float Height { get { return width / aspect; } }

        float aspect = 16f / 9f;
        RenderTexture rt;
        Material screenMat;
        Transform quad;
        Renderer quadRenderer;
        Transform moveT;
        Font font;
        int rectL, rectT, rectR, rectB;
        bool haveRect;
        float nextRect;
        long lastFrames;
        int lastCursorX = int.MinValue, lastCursorY = int.MinValue;
        float hoverAmount, hoverTarget;
        int hoverCount;
        Transform cursorT;   // curseur dessiné par Unity : la capture d'écran ne contient pas le curseur Windows

        // glisser
        SnepEyeScreenHandle.Kind dragKind;
        int dragButton;
        float grabDist, startRadius, startWidth;
        Vector3 grabOffset;
        List<SnepEyeScreenPanel> dragGroup = new List<SnepEyeScreenPanel>();
        bool dragging;

        public void Init(SnepEyeScreens o, int slotIndex, int monitorIndex, int fpsValue, float widthMeters)
        {
            owner = o;
            slot = slotIndex;
            monitor = monitorIndex;
            fps = fpsValue;
            width = widthMeters;
            font = SnepEyeVrUi.GetFont();

            screenMat = new Material(owner.ScreenShader);
            screenMat.SetFloat("_UseTex", 1f);
            screenMat.SetFloat("_FlipY", owner.flipY ? 1f : 0f);
            screenMat.SetFloat("_Hover", 0f);

            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = "Screen";
            q.transform.SetParent(transform, false);
            Destroy(q.GetComponent<Collider>());
            var bc = q.AddComponent<BoxCollider>();
            bc.size = new Vector3(1f, 1f, 0.02f);
            quad = q.transform;
            quadRenderer = q.GetComponent<Renderer>();
            quadRenderer.sharedMaterial = screenMat;
            quadRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            quadRenderer.receiveShadows = false;

            cursorT = MakeCursor();
            Layout();
            ApplyStyle();
            SnepEyeSettings.Changed += ApplyStyle;
            SnepEyeLoc.Changed += ApplyStyle;
            RefreshRect();
            // boutons de fenêtre : réduire (range dans la barre), fermer (retire l'écran, 2 clics), redimensionner (coin bas droit)
            chrome = SnepEyeWindowChrome.Create("Ecran " + (slotIndex + 1), transform, SnepEyeElem.Screens,
                () => new Vector2(width * 0.5f, Height * 0.5f),
                () => { if (SnepEyeDock.Instance != null) SnepEyeDock.Instance.StowScreen(this); },
                () => { if (owner.panels.Count > 1) owner.RemoveScreen(this); else if (SnepEyeDock.Instance != null) SnepEyeDock.Instance.StowScreen(this); });
            chrome.confirmClose = () => owner.panels.Count > 1;
            chrome.resizeBegin = hit => BeginDrag(SnepEyeScreenHandle.Kind.Resize, hit, 0);
            chrome.resizeDrag = ray => Drag(ray);
            chrome.resizeEnd = EndDrag;
            chrome.onResetSize = ResetSize;                              // bouton « taille d'origine » (avant, absent des écrans à cause du redimensionnement personnalisé)
            // barre de déplacement commune à tous les menus : bouton gauche = déplace le cluster, bouton droit = cet écran seul (il se décolle)
            chrome.canMove = true;
            chrome.onSettings = ToggleSettings;                          // roue à droite de la barre de déplacement, comme sur toutes les fenêtres
            chrome.settingsOn = () => owner != null && owner.SettingsOpenFor(this);
            chrome.moveBegin = (hit, btn) => BeginDrag(SnepEyeScreenHandle.Kind.Move, hit, btn);
            chrome.moveDrag = ray => Drag(ray);
            chrome.moveEnd = EndDrag;
            StartNative();
        }

        /// <summary>Démarre la capture : le moniteur, ou la fenêtre pour un écran virtuel logiciel.</summary>
        void StartNative()
        {
            if (hwnd != 0) { SnepEyeWindows.Restore(hwnd); SnepEyeScreenNative.StartWindow(slot, hwnd, fps); }
            else SnepEyeScreenNative.Start(slot, monitor, fps);
        }

        Material cursorCenterMat;
        SnepEyeWindowChrome chrome;

        /// <summary>Poignées et curseur : couleurs, arrondi et transparence du style "Ecrans" ; curseur = couleur du rayon.</summary>
        void ApplyStyle()
        {
            if (quad == null) return;
            Layout();
            if (cursorCenterMat != null)
            {
                Color lc = SnepEyeSettings.StyleFor(SnepEyeElem.Laser).accent; lc.a = 1f;
                cursorCenterMat.SetColor("_Color", lc);
            }
        }

        Transform MakeCursor()
        {
            var root = new GameObject("Curseur").transform;
            root.SetParent(transform, false);
            for (int i = 0; i < 2; i++)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Quad);
                g.name = i == 0 ? "Contour" : "Centre";
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root, false);
                g.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);   // losange
                g.transform.localPosition = new Vector3(0f, 0f, i == 0 ? -0.005f : -0.007f);
                g.transform.localScale = i == 0 ? new Vector3(1f, 1f, 1f) : new Vector3(0.55f, 0.55f, 1f);
                var m = new Material(owner.ScreenShader);
                m.SetFloat("_UseTex", 0f);
                m.SetColor("_Color", i == 0 ? Color.black : Color.white);
                if (i == 1) cursorCenterMat = m;
                var r = g.GetComponent<Renderer>();
                r.sharedMaterial = m;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            root.gameObject.SetActive(false);
            return root;
        }

        /// <summary>Taille de l'écran (la roue, comme les autres boutons, est gérée par SnepEyeWindowChrome).</summary>
        public void Layout()
        {
            quad.localScale = new Vector3(width, Height, 1f);
        }

        static void SetRounded(Transform t, int corner)
        {
            var r = t.GetComponent<Renderer>();
            if (r != null) SnepEyeTheme.SetRoundedSize(r.sharedMaterial, t.localScale.x, t.localScale.y, corner);
        }

        // ------------------------------------------------------------------ mise à jour
        void RefreshRect()
        {
            haveRect = hwnd != 0 ? SnepEyeWindows.Bounds(hwnd, out rectL, out rectT, out rectR, out rectB)
                                 : SnepEyeScreenNative.MonitorRect(monitor, out rectL, out rectT, out rectR, out rectB);
        }

        const float MaxHeight = 2.4f;   // un ecran epouse la forme de la fenetre capturee, mais ne depasse pas cette hauteur (fenetre en portrait...)

        void RecreateTexture(int w, int h)
        {
            bool first = rt == null;
            float oldAspect = aspect;
            SnepEyeScreenNative.SetTarget(slot, IntPtr.Zero);
            if (rt != null) { rt.Release(); Destroy(rt); }
            rt = new RenderTexture(w, h, 0, RenderTextureFormat.BGRA32, RenderTextureReadWrite.sRGB);
            rt.useMipMap = true;
            rt.autoGenerateMips = false;
            rt.filterMode = FilterMode.Trilinear;
            rt.anisoLevel = 4;
            rt.name = "SnepEyeScreen" + slot;
            rt.Create();
            screenMat.SetTexture("_MainTex", rt);
            SnepEyeScreenNative.SetTarget(slot, rt.GetNativeTexturePtr());
            aspect = (float)w / h;
            // L'ecran epouse la forme de ce qu'il montre : si la fenetre change de proportions (ou est en portrait), on garde la meme surface apparente
            // au lieu de garder la largeur (une fenetre etroite ferait un ecran immense). A la toute premiere image, on plafonne seulement la hauteur
            // (la largeur enregistree correspond deja a la forme precedente).
            if (!first && Mathf.Abs(aspect / oldAspect - 1f) > 0.02f) width = Mathf.Clamp(width * Mathf.Sqrt(aspect / oldAspect), 0.3f, 8f);
            if (width / aspect > MaxHeight) width = Mathf.Max(0.3f, MaxHeight * aspect);
            Layout();
            owner.RelayoutAttached();
        }

        void Update()
        {
            if (Time.unscaledTime > nextRect) { nextRect = Time.unscaledTime + (hwnd != 0 ? 0.4f : 2f); RefreshRect(); }   // une fenêtre peut être déplacée : position relue souvent
            int w = SnepEyeScreenNative.Width(slot), h = SnepEyeScreenNative.Height(slot);
            if (w > 0 && h > 0 && (rt == null || rt.width != w || rt.height != h)) RecreateTexture(w, h);

            bool vis = quadRenderer != null && quadRenderer.isVisible;
            SnepEyeScreenNative.SetActive(slot, vis);
            if (rt != null && vis)
            {
                var fn = SnepEyeScreenNative.RenderEventFunc();
                if (fn != IntPtr.Zero) GL.IssuePluginEvent(fn, slot);
                long fr = SnepEyeScreenNative.Frames(slot);
                if (fr != lastFrames) { lastFrames = fr; rt.GenerateMips(); }
            }
            hoverAmount = Mathf.MoveTowards(hoverAmount, hoverTarget, Time.unscaledDeltaTime * 8f);
            screenMat.SetFloat("_Hover", hoverAmount);
            if (dockFade != dockFadeTarget) StepDockFade();
        }

        // ------------------------------------------------------------------ cache par le dock (fondu)
        float dockFade = 1f, dockFadeTarget = 1f;
        BoxCollider quadCollider;

        /// <summary>Vrai si l'ecran est efface (ou en train de l'etre) parce que le dock apparait pres de lui.</summary>
        public bool DockFaded { get { return dockFadeTarget < 0.5f; } }

        /// <summary>Efface l'ecran en fondu (il n'est ni dessine, ni vise, ni capture une fois efface) ou le fait revenir. Rien ne tourne tant qu'il ne change pas.</summary>
        public void SetDockFaded(bool faded)
        {
            dockFadeTarget = faded ? 0f : 1f;
            if (quadCollider == null && quad != null) quadCollider = quad.GetComponent<BoxCollider>();
            if (quadCollider != null) quadCollider.enabled = !faded;      // le laser traverse un ecran efface
            if (!faded && quadRenderer != null) quadRenderer.enabled = true;
            if (chrome != null) chrome.forceHidden = faded;
        }

        void StepDockFade()
        {
            dockFade = Mathf.MoveTowards(dockFade, dockFadeTarget, Time.unscaledDeltaTime / 0.3f);
            if (screenMat != null) screenMat.SetFloat("_Fade", dockFade);
            if (quadRenderer != null) quadRenderer.enabled = dockFade > 0.003f;
        }

        public void SetMonitor(int m)
        {
            monitor = m;
            hwnd = 0;
            lastFrames = 0;
            StartNative();
            RefreshRect();
        }

        /// <summary>Affiche l'écran (reprend la capture) ou le range (arrête tout : aucun calcul tant qu'il est rangé).</summary>
        public void SetContentActive(bool on)
        {
            open = on;
            gameObject.SetActive(on);
            if (on) { lastFrames = 0; StartNative(); }
            else SnepEyeScreenNative.Stop(slot);
        }

        public void SetFps(int f) { fps = f; SnepEyeScreenNative.SetFps(slot, f); }

        public string SourceText()
        {
            string st = "";
            switch (SnepEyeScreenNative.Status(slot))
            {
                case 1: st = SnepEyeLoc.T(" (demarrage)"); break;
                case 3: st = SnepEyeLoc.T(" (inaccessible)"); break;
                case 4: st = SnepEyeLoc.T(" (HDR non gere)"); break;
            }
            if (hwnd != 0)
            {
                if (!SnepEyeWindows.Alive(hwnd)) st = SnepEyeLoc.T(" (fenetre fermee)");
                string t = windowTitle.Length > 26 ? windowTitle.Substring(0, 25) + "..." : windowTitle;
                return SnepEyeLoc.T("Fenetre") + " « " + t + " » - " + SnepEyeScreenNative.Width(slot) + "x" + SnepEyeScreenNative.Height(slot) + st;
            }
            return SnepEyeLoc.F("Moniteur {0}", monitor + 1) + " - " + SnepEyeScreenNative.Width(slot) + "x" + SnepEyeScreenNative.Height(slot) + st;
        }

        void OnDestroy()
        {
            SnepEyeSettings.Changed -= ApplyStyle;
            SnepEyeLoc.Changed -= ApplyStyle;
            SnepEyeScreenNative.SetTarget(slot, IntPtr.Zero);
            SnepEyeScreenNative.Stop(slot);
            if (rt != null) { rt.Release(); Destroy(rt); }
            if (screenMat != null) Destroy(screenMat);
        }

        // ------------------------------------------------------------------ survol
        public void SetHover(bool on)
        {
            hoverCount = Mathf.Max(0, hoverCount + (on ? 1 : -1));
            hoverTarget = hoverCount > 0 ? 1f : 0f;
        }

        /// <summary>Bouton roue : ouvre le panneau de cet écran, ou le referme s'il est déjà ouvert.</summary>
        public void ToggleSettings() { owner.ToggleSettings(this); }

        // ------------------------------------------------------------------ contenu : clics vers Windows
        bool Map(Vector3 world, out int sx, out int sy)
        {
            sx = sy = 0;
            if (!haveRect) return false;
            Vector3 lp = transform.InverseTransformPoint(world);
            float u = Mathf.Clamp01(lp.x / width + 0.5f);
            float v = Mathf.Clamp01(lp.y / Height + 0.5f);   // 0 en bas, 1 en haut
            sx = rectL + Mathf.RoundToInt(u * (rectR - rectL - 1));
            sy = rectT + Mathf.RoundToInt((1f - v) * (rectB - rectT - 1));
            return true;
        }

        public void OnPointerEnter() { SetHover(true); }
        public void OnPointerExit() { SetHover(false); if (cursorT != null) cursorT.gameObject.SetActive(false); }

        void PlaceCursor(Vector3 world)
        {
            if (cursorT == null) return;
            Vector3 lp = transform.InverseTransformPoint(world);
            float cx = Mathf.Clamp(lp.x, -width * 0.5f, width * 0.5f), cy = Mathf.Clamp(lp.y, -Height * 0.5f, Height * 0.5f);
            cursorT.localPosition = new Vector3(cx, cy, 0f);
            Transform head = owner != null ? owner.Head : null;
            float dist = head != null ? Vector3.Distance(head.position, world) : 1.5f;
            float size = Mathf.Max(0.012f, 0.011f * dist) / Mathf.Max(0.01f, transform.lossyScale.x);   // taille constante à l'oeil (~0,6 deg)
            cursorT.localScale = new Vector3(size, size, 1f);
            if (!cursorT.gameObject.activeSelf) cursorT.gameObject.SetActive(true);
        }

        public void OnPointerHover(Vector3 world)
        {
            PlaceCursor(world);   // à chaque image : aucun retard, indépendant de la capture
            int x, y;
            if (!Map(world, out x, out y)) return;
            if (x == lastCursorX && y == lastCursorY) return;
            lastCursorX = x; lastCursorY = y;
            SnepEyeWinInput.SetCursor(x, y);
        }

        public void OnPointerDown(Vector3 world, int button)
        {
            int x, y;
            if (hwnd != 0) RefreshRect();   // la fenêtre a pu bouger depuis la dernière lecture : position exacte au moment du clic
            if (!Map(world, out x, out y)) return;
            if (hwnd != 0) SnepEyeWindows.Activate(hwnd, x, y);   // la fenêtre passe devant (et active) pour que le clic tombe sur elle
            SnepEyeWinInput.SetCursor(x, y);
            SnepEyeWinInput.Nudge();
            SnepEyeWinInput.MouseButton(button, true);
        }

        public void OnPointerUp(Vector3 world, int button)
        {
            int x, y;
            if (Map(world, out x, out y)) SnepEyeWinInput.SetCursor(x, y);
            SnepEyeWinInput.MouseButton(button, false);
        }

        // ------------------------------------------------------------------ déplacer / redimensionner
        public void BeginDrag(SnepEyeScreenHandle.Kind kind, Vector3 hit, int button)
        {
            dragKind = kind;
            dragButton = button;
            dragging = true;
            if (kind == SnepEyeScreenHandle.Kind.Move)
            {
                grabDist = Vector3.Distance(SnepEyePointer.LastRay.origin, hit);
                grabOffset = transform.position - hit;
                if (button == 1) owner.Detach(this);   // bouton droit : cet écran seul, il se décolle
                dragGroup = button == 1 ? new List<SnepEyeScreenPanel> { this } : owner.GroupOf(this);
            }
            else
            {
                startRadius = Mathf.Max(0.05f, (hit - transform.position).magnitude);
                startWidth = width;
            }
        }

        public void Drag(Ray ray)
        {
            if (!dragging) return;
            if (dragKind == SnepEyeScreenHandle.Kind.Move)
            {
                Transform head = owner.Head;
                Vector3 p = ray.origin + ray.direction * grabDist + grabOffset;
                Quaternion r = transform.rotation;
                if (head != null)
                {
                    Vector3 d = p - head.position;
                    d.y = 0f;
                    if (d.sqrMagnitude > 1e-4f) r = Quaternion.LookRotation(d.normalized);   // l'écran reste de face, à la verticale
                }
                var oldM = Matrix4x4.TRS(transform.position, transform.rotation, Vector3.one);
                var newM = Matrix4x4.TRS(p, r, Vector3.one);
                Matrix4x4 delta = newM * oldM.inverse;
                foreach (var g in dragGroup)
                {
                    Matrix4x4 m = delta * Matrix4x4.TRS(g.transform.position, g.transform.rotation, Vector3.one);
                    g.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation);
                }
            }
            else
            {
                var plane = new Plane(transform.forward, transform.position);
                float t;
                if (!plane.Raycast(ray, out t)) return;
                float radius = (ray.GetPoint(t) - transform.position).magnitude;
                width = Mathf.Clamp(startWidth * radius / startRadius, 0.3f, 8f);
                Layout();
                owner.RelayoutAttached();
            }
        }

        /// <summary>Remet l'écran à sa largeur de départ (la hauteur suit le format de l'écran).</summary>
        public void ResetSize()
        {
            width = owner != null ? owner.DefaultWidth : 0.48f;
            if (width / aspect > MaxHeight) width = Mathf.Max(0.3f, MaxHeight * aspect);
            Layout();
            if (owner != null) owner.RelayoutAttached();
        }

        public void EndDrag()
        {
            if (!dragging) return;
            dragging = false;
            if (dragKind == SnepEyeScreenHandle.Kind.Move && parent == null) owner.TrySnap(this);
            dragGroup.Clear();
            owner.Save();
        }
    }
}
