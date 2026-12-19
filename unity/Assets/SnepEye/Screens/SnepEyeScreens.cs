using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>
    /// Écrans virtuels (1 à 12, en clusters de 3 au maximum) autour de toi, plats mais disposés en arc, fixes dans la pièce. Chaque écran affiche un moniteur
    /// Windows capturé directement par le GPU (SnepEyeScreen.dll) et se pilote à la télécommande (voir SnepEyeScreenPanel).
    /// Conseil : installer un pilote d'écran virtuel Windows (Virtual Display Driver) à 1920x1080 / 60 Hz : tu glisses tes
    /// fenêtres dessus, et le casque ne se capture jamais lui-même.
    /// À mettre sur un objet de la scène, hors du Rig. Renseigner 'Screen Shader' = SnepEyeScreen.shader.
    /// </summary>
    public class SnepEyeScreens : MonoBehaviour
    {
        public static SnepEyeScreens Instance;

        public SnepEyePassthrough passthrough;
        public SnepEyeHeadRig rig;
        public SnepEyePointer pointer;
        public Shader screenShader;
        public int maxScreens = 12;                // 12 écrans au maximum (la DLL doit en gérer autant : voir SlotCount)
        public int maxCluster = 3;                 // un cluster = 3 écrans collés au maximum (gauche, centre, droite)
        public float startDistance = 1.6f;
        public float startWidth = 1.6f;
        const float SavedShrink = 0.3f;            // les ecrans deja enregistres (trop grands) ont ete reduits une fois a 30 % de leur largeur (v111)
        /// <summary>Largeur d'un nouvel ecran (m) : 1,6 m, la taille des ecrans reduits en v111 (la v111 avait mis 0,48 m, trop petit).</summary>
        public float DefaultWidth { get { return Mathf.Max(0.3f, startWidth); } }
        [Tooltip("Hauteur du centre de l'écran par rapport aux yeux (m)")]
        public float heightOffset = -0.05f;
        public float hingeDegrees = 25f;
        public bool snapEnabled = true;
        public float snapDistance = 0.3f;
        public int defaultFps = 60;
        [Tooltip("Image à l'envers : décocher")]
        public bool flipY = true;

        public Shader ScreenShader { get { return screenShader; } }
        public readonly List<SnepEyeScreenPanel> panels = new List<SnepEyeScreenPanel>();
        public Transform Head
        {
            get
            {
                if (passthrough != null && passthrough.HeadView != null) return passthrough.HeadView;
                return Camera.main != null ? Camera.main.transform : null;
            }
        }

        const string PrefKey = "SnepEyeScreens_v1";
        bool built;
        public bool Built { get { return built; } }

        // ---- données sauvegardées ----
        [Serializable] class Item { public int monitor, fps, parent, side; public bool closed; public Vector3 pos, euler; public float width; public float hinge = -1f; }
        [Serializable] class Cfg { public List<Item> items = new List<Item>(); public float hinge = 25f; public bool snap = true; }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
#endif

        void Awake()
        {
            Instance = this;
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            try { SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch (Exception) { }   // coordonnées de souris en vrais pixels
#endif
        }

        void OnDestroy() { if (Instance == this) Instance = null; SnepEyeScreenNative.StopAll(); }
        void OnApplicationQuit() { SnepEyeScreenNative.StopAll(); }

        void Update()
        {
            if (saveAt > 0f && Time.unscaledTime > saveAt) { saveAt = 0f; Save(); }
            if (!built)
            {
                if (Head == null) return;
                if (rig == null) rig = FindFirstObjectByType<SnepEyeHeadRig>();
                if (rig != null && !rig.Ready) return;
                Build();
            }
        }

        // ------------------------------------------------------------------ création
        void Build()
        {
            built = true;
            if (passthrough == null) passthrough = FindFirstObjectByType<SnepEyePassthrough>();
            if (pointer == null) pointer = FindFirstObjectByType<SnepEyePointer>();
            if (screenShader == null) screenShader = Shader.Find("SnepEye/Screen");
            if (screenShader == null) { Debug.LogError("SnepEye : renseigne 'Screen Shader' (SnepEyeScreen.shader) sur SnepEyeScreens."); return; }
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
            {
                // SnepEyeScreen.dll copie l'image dans une texture Direct3D 11 : avec Direct3D 12 ou Vulkan, Unity PLANTE.
                Debug.LogError("SnepEye : ecrans virtuels desactives : Unity utilise " + SystemInfo.graphicsDeviceType + " au lieu de Direct3D11. " +
                               "Project Settings > Player > Other Settings > decoche 'Auto Graphics API for Windows', ne garde que Direct3D11 (en premier), redemarre Unity. " +
                               "(ou menu SnepEye > Forcer Direct3D11)");
                return;
            }
            if (!SnepEyeScreenNative.Available) return;
            if (SnepEyeScreenNative.MonitorCount() == 0) { Debug.LogWarning("SnepEye : aucun moniteur capturable."); return; }

            Cfg cfg = null;
            try { string j = PlayerPrefs.GetString(PrefKey, ""); if (j.Length > 0) cfg = JsonUtility.FromJson<Cfg>(j); } catch (Exception) { }
            if (cfg != null && cfg.items != null && cfg.items.Count > 0)
            {
                hingeDegrees = cfg.hinge;
                snapEnabled = cfg.snap;
                // une seule fois : les ecrans enregistres (trop grands) passent a 30 % de leur largeur
                bool shrink = false;
                try { shrink = PlayerPrefs.GetInt("snepeye_screens_shrink110", 0) == 0; if (shrink) { PlayerPrefs.SetInt("snepeye_screens_shrink110", 1); PlayerPrefs.Save(); } } catch (Exception) { }
                foreach (var it in cfg.items)
                {
                    if (panels.Count >= MaxAllowed) break;
                    var p = NewPanel(Mathf.Clamp(it.monitor, 0, Mathf.Max(0, SnepEyeScreenNative.MonitorCount() - 1)), it.fps > 0 ? it.fps : defaultFps, Mathf.Clamp(shrink ? it.width * SavedShrink : it.width, 0.3f, 8f));
                    p.transform.SetPositionAndRotation(it.pos, Quaternion.Euler(it.euler));
                    if (it.closed) p.SetContentActive(false);   // rangé dans la barre de tâches
                }
                for (int i = 0; i < cfg.items.Count && i < panels.Count; i++)
                {
                    int pi = cfg.items[i].parent;
                    if (pi >= 0 && pi < panels.Count && pi != i) { panels[i].parent = panels[pi]; panels[i].side = cfg.items[i].side >= 0 ? 1 : -1; }
                    panels[i].hinge = cfg.items[i].hinge >= 0f ? cfg.items[i].hinge : cfg.hinge;
                }
                RelayoutAttached();
            }
            else
            {
                var p = NewPanel(PickMonitor(), defaultFps, DefaultWidth);
                PlaceNewCluster(p);
                Save();
            }
            BuildSettings();
            var kb = FindFirstObjectByType<SnepEyeKeyboard>();
            if (kb != null) { var fm = kb.GetComponent<SnepEyeFloatingMenu>(); if (fm != null) fm.Summon(); }   // le clavier se centre sous les écrans
        }

        SnepEyeScreenPanel NewPanel(int monitor, int fps, float width, long windowHandle = 0)
        {
            var go = new GameObject("Ecran virtuel " + (panels.Count + 1));
            var p = go.AddComponent<SnepEyeScreenPanel>();
            int slot = 0;
            while (slot < 64 && panels.Exists(x => x.slot == slot)) slot++;   // emplacement natif libre (la DLL en a SlotCount)
            if (windowHandle != 0) { p.hwnd = windowHandle; p.windowTitle = SnepEyeWindows.Title(windowHandle); monitor = -1; }
            p.Init(this, slot, monitor, fps, width);
            panels.Add(p);
            return p;
        }

        /// <summary>Nombre d'écrans possibles : 12, ou moins si la DLL de capture installée en gère moins.</summary>
        public int MaxAllowed { get { return Mathf.Min(12, SnepEyeScreenNative.SlotCount()); } }

        /// <summary>Un nouveau cluster se pose sur un arc autour de toi : devant, puis à droite, à gauche... (4 par étage).</summary>
        void PlaceNewCluster(SnepEyeScreenPanel p)
        {
            int n = 0;
            foreach (var q in panels) if (q != p && q.parent == null) n++;
            PlaceClusterAt(p, n);
        }

        void PlaceClusterAt(SnepEyeScreenPanel p, int index)
        {
            Transform h = Head;
            if (h == null) return;
            int row = index / 4, k = index % 4;
            float yaw = k == 0 ? 0f : ((k % 2 == 1) ? 1f : -1f) * 80f * ((k + 1) / 2);
            Vector3 d = Quaternion.Euler(0f, yaw, 0f) * FlatForward(h);
            Vector3 pos = h.position + d * startDistance;
            pos.y = Mathf.Max(h.position.y + heightOffset, SnepEyeSettings.Current.seated ? 0.4f : 0.9f) + row * (p.Height + 0.12f);
            p.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(d));
        }

        void PlaceInFront(SnepEyeScreenPanel p)
        {
            Transform h = Head;
            Vector3 f = h.forward; f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            f.Normalize();
            Vector3 pos = h.position + f * startDistance;
            pos.y = Mathf.Max(h.position.y + heightOffset, SnepEyeSettings.Current.seated ? 0.4f : 0.9f);
            p.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(f));
        }

        // moniteur de départ : un qui n'héberge pas le casque, pas déjà utilisé
        int PickMonitor()
        {
            int n = SnepEyeScreenNative.MonitorCount();
            int self = -1;
            try
            {
                Vector2Int wp = Screen.mainWindowPosition;
                for (int i = 0; i < n; i++)
                {
                    int l, t, r, b;
                    if (SnepEyeScreenNative.MonitorRect(i, out l, out t, out r, out b) && wp.x + 10 >= l && wp.x + 10 < r && wp.y + 10 >= t && wp.y + 10 < b) self = i;
                }
            }
            catch (Exception) { }
            for (int pass = 0; pass < 2; pass++)
                for (int i = 0; i < n; i++)
                {
                    if (pass == 0 && i == self) continue;
                    if (panels.Exists(x => x.monitor == i)) continue;
                    return i;
                }
            return 0;
        }

        // ------------------------------------------------------------------ ajout / retrait
        public void AddScreen() { AddScreen(PickMonitor()); }

        public void AddScreen(int monitor) { AddScreenCore(monitor, 0); }

        /// <summary>Écran virtuel logiciel : une fenêtre d'application affichée comme un écran, à la taille choisie (0 = on ne touche pas).</summary>
        public void AddWindowScreen(long hwnd, int clientW, int clientH)
        {
            if (!SnepEyeWindows.Alive(hwnd)) return;
            if (clientW > 0 && clientH > 0) SnepEyeWindows.SetClientSize(hwnd, clientW, clientH);
            AddScreenCore(-1, hwnd);
        }

        void AddScreenCore(int monitor, long windowHandle)
        {
            if (panels.Count >= MaxAllowed) return;
            var p = NewPanel(monitor, defaultFps, DefaultWidth, windowHandle);
            // le premier côté libre d'un cluster qui n'est pas complet (3 écrans), sinon un nouveau cluster
            bool placed = false;
            foreach (var q in panels)
            {
                if (q == p || GroupOf(q).Count >= maxCluster) continue;
                for (int s = 1; s >= -1 && !placed; s -= 2)
                    if (!Occupied(q, s)) { p.parent = q; p.side = s; p.hinge = LinkHinge(q); ApplyAttach(p); placed = true; }
                if (placed) break;
            }
            if (!placed) PlaceNewCluster(p);
            Save();
            RefreshIfOpen();
        }

        public void RemoveScreen(SnepEyeScreenPanel p)
        {
            if (panels.Count <= 1) return;   // il en reste toujours un
            foreach (var q in panels) if (q.parent == p) q.parent = null;
            panels.Remove(p);
            if (settingsFor == p) CloseSettings();
            Destroy(p.gameObject);
            Save();
            RefreshIfOpen();
        }

        public void Detach(SnepEyeScreenPanel p)
        {
            foreach (var q in panels) if (q.parent == p) q.parent = null;   // les voisins accrochés à lui restent où ils sont
            p.parent = null;
            Save();
            RefreshIfOpen();
        }

        // ------------------------------------------------------------------ collage
        public bool Occupied(SnepEyeScreenPanel p, int s)
        {
            if (p.parent != null && p.side == -s) return true;   // le parent est de l'autre côté
            foreach (var q in panels) if (q.parent == p && q.side == s) return true;
            return false;
        }

        /// <summary>Place 'c' contre son parent : bord commun, charnière de 'hingeDegrees', centres à la même hauteur.</summary>
        public void ApplyAttach(SnepEyeScreenPanel c)
        {
            var p = c.parent;
            if (p == null) return;
            float s = c.side;
            Quaternion rot = p.transform.rotation * Quaternion.Euler(0f, s * c.hinge, 0f);
            Vector3 edge = p.transform.position + p.transform.right * (s * p.Width * 0.5f);
            Vector3 pos = edge + rot * Vector3.right * (s * c.Width * 0.5f);
            pos.y = p.transform.position.y;
            c.transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>Numéro affiché d'un écran (barre de tâches, titre du panneau) : l'ordre de la barre, cluster par cluster, de gauche à droite.</summary>
        public int DisplayNumber(SnepEyeScreenPanel p)
        {
            int n = 0;
            foreach (var cl in Clusters())
                foreach (var q in cl) { n++; if (q == p) return n; }
            return panels.IndexOf(p) + 1;
        }

        public bool IsAttached(SnepEyeScreenPanel p)
        {
            return p != null && (p.parent != null || panels.Exists(x => x.parent == p));
        }

        /// <summary>Angle du cluster auquel appartient p (ou l'angle par défaut s'il est seul).</summary>
        public float LinkHinge(SnepEyeScreenPanel p)
        {
            if (p.parent != null) return p.hinge;
            var child = panels.Find(x => x.parent == p);
            return child != null ? child.hinge : hingeDegrees;
        }

        public float ClusterHinge(SnepEyeScreenPanel p) { return LinkHinge(p); }

        /// <summary>Règle l'angle entre les écrans du cluster de p (0 = à plat).</summary>
        public void SetClusterHinge(SnepEyeScreenPanel p, float deg)
        {
            deg = Mathf.Clamp(deg, 0f, 60f);
            foreach (var q in GroupOf(p)) if (q.parent != null) q.hinge = deg;
            RelayoutAttached();
            RequestSave();
        }

        /// <summary>Même angle pour tous les clusters ; sert aussi de valeur de départ aux nouveaux.</summary>
        public void SetAllHinge(float deg)
        {
            hingeDegrees = Mathf.Clamp(deg, 0f, 60f);
            foreach (var q in panels) q.hinge = hingeDegrees;
            RelayoutAttached();
            RequestSave();
        }

        /// <summary>Les clusters, chacun de gauche à droite (pour la barre de tâches).</summary>
        public List<List<SnepEyeScreenPanel>> Clusters()
        {
            var res = new List<List<SnepEyeScreenPanel>>();
            var seen = new HashSet<SnepEyeScreenPanel>();
            foreach (var p in panels)
            {
                if (seen.Contains(p)) continue;
                var g = GroupOf(p);
                foreach (var q in g) seen.Add(q);
                g.Sort((a, b) => HOrder(a).CompareTo(HOrder(b)));
                res.Add(g);
            }
            return res;
        }

        static int HOrder(SnepEyeScreenPanel p)
        {
            int k = 0, guard = 0;
            for (var q = p; q.parent != null && guard++ < 16; q = q.parent) k += q.side;
            return k;
        }

        float saveAt;
        /// <summary>Enregistre peu après le dernier changement (un curseur qui glisse ne réécrit pas le disque à chaque image).</summary>
        public void RequestSave() { saveAt = Time.unscaledTime + 0.6f; }

        public void RelayoutAttached()
        {
            var queue = new Queue<SnepEyeScreenPanel>();
            foreach (var p in panels) if (p.parent == null) queue.Enqueue(p);
            int guard = 0;
            while (queue.Count > 0 && guard++ < 64)
            {
                var p = queue.Dequeue();
                foreach (var c in panels) if (c.parent == p) { ApplyAttach(c); queue.Enqueue(c); }
            }
        }

        public List<SnepEyeScreenPanel> GroupOf(SnepEyeScreenPanel p)
        {
            var set = new List<SnepEyeScreenPanel> { p };
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (var q in panels)
                {
                    if (set.Contains(q)) continue;
                    if ((q.parent != null && set.Contains(q.parent)) || set.Exists(x => x.parent == q)) { set.Add(q); grew = true; }
                }
            }
            return set;
        }

        /// <summary>Après un déplacement : si un bord de 'p' est proche d'un bord libre d'un autre écran, on les colle.</summary>
        public void TrySnap(SnepEyeScreenPanel p)
        {
            if (!snapEnabled) return;
            var mine = GroupOf(p);
            float best = snapDistance;
            SnepEyeScreenPanel bq = null;
            int bs = 0;
            foreach (var q in panels)
            {
                if (mine.Contains(q) || mine.Count + GroupOf(q).Count > maxCluster) continue;   // un cluster ne dépasse jamais 3 écrans
                for (int s = -1; s <= 1; s += 2)
                {
                    if (Occupied(q, s)) continue;
                    // p serait du côté s de q : le bord de p tourné vers q est à -s
                    Vector3 qEdge = q.transform.position + q.transform.right * (s * q.Width * 0.5f);
                    Vector3 pEdge = p.transform.position - p.transform.right * (s * p.Width * 0.5f);
                    float d = Vector3.Distance(qEdge, pEdge);
                    if (d < best) { best = d; bq = q; bs = s; }
                }
            }
            if (bq == null) return;
            p.parent = bq;
            p.side = bs;
            p.hinge = LinkHinge(bq);
            RelayoutAttached();
            RefreshIfOpen();
        }

        // ------------------------------------------------------------------ clavier
        /// <summary>Position du clavier virtuel : centré sous l'ensemble des écrans, devant toi.</summary>
        public static bool TryGetKeyboardPose(Vector3 headPos, out Vector3 pos, out Quaternion rot)
        {
            pos = headPos; rot = Quaternion.identity;
            var inst = Instance;
            if (inst == null || inst.panels.Count == 0) return false;
            Vector3 dir = Vector3.zero;
            float lowest = float.MaxValue;
            foreach (var p in inst.panels)
            {
                Vector3 d = p.transform.position - headPos; d.y = 0f;
                if (d.sqrMagnitude > 1e-4f) dir += d.normalized;
                lowest = Mathf.Min(lowest, p.transform.position.y - p.Height * 0.5f);
            }
            if (dir.sqrMagnitude < 1e-4f) dir = Vector3.forward;
            dir.Normalize();
            pos = headPos + dir * 0.75f;
            pos.y = Mathf.Clamp(lowest - 0.22f, 0.5f, headPos.y - 0.25f);
            rot = Quaternion.LookRotation(dir);
            return true;
        }

        // ------------------------------------------------------------------ sauvegarde
        public void Save()
        {
            try
            {
                var cfg = new Cfg { hinge = hingeDegrees, snap = snapEnabled };
                // les écrans-fenêtres ne sont pas conservés d'un lancement à l'autre (la poignée de la fenêtre change) : on ne sauve que les moniteurs
                var saved = panels.FindAll(x => x.hwnd == 0);
                foreach (var p in saved)
                    cfg.items.Add(new Item
                    {
                        monitor = p.monitor, fps = p.fps, width = p.width,
                        pos = p.transform.position, euler = p.transform.rotation.eulerAngles,
                        parent = p.parent != null ? saved.IndexOf(p.parent) : -1, side = p.side, closed = !p.open, hinge = p.hinge
                    });
                PlayerPrefs.SetString(PrefKey, JsonUtility.ToJson(cfg));
                PlayerPrefs.Save();
            }
            catch (Exception) { }
        }

        // ------------------------------------------------------------------ menu de paramètres (Canvas dans la pièce)
        // Chaque écran a son panneau (roue sous l'écran). Les lignes qui n'ont pas de sens ne sont pas affichées :
        // pas d'angle ni de « dissocier » pour un écran seul, pas de « retirer » pour le dernier écran, pas de « coller aux bords » s'il n'y en a qu'un.
        Canvas settings;
        SnepEyeScreenPanel settingsFor;
        bool settingsFollow;        // le panneau reste collé au-dessus de son écran tant qu'on ne l'a pas déplacé à la main
        Text titleText, sourceText, fpsText, snapText, hingeText, addText;
        Slider angleSlider;
        class Row { public RectTransform rt; public float h; public Func<bool> vis; }
        readonly List<Row> setRows = new List<Row>();

        Text MakeText(Transform parent, string label, Vector2 pos, Vector2 size, int fontSize, TextAnchor anchor)
        {
            return SnepEyeVrUi.Label(parent, label, pos, size, fontSize, anchor);
        }

        Text MakeRowButton(string label, float h, Func<bool> vis, UnityAction onClick, int fontSize = 24)
        {
            Text t;
            SnepEyeVrUi.MakeButton(settings.transform, label, Vector2.zero, new Vector2(400f, h), onClick, out t, fontSize);
            setRows.Add(new Row { rt = (RectTransform)t.transform.parent, h = h, vis = vis });
            return t;
        }

        void BuildSettings()
        {
            settings = SnepEyeVrUi.NewCanvas("Parametres ecrans", new Vector2(440, 580));
            var go = settings.gameObject;
            setRows.Clear();

            titleText = MakeText(go.transform, "", Vector2.zero, new Vector2(400f, 40f), 28, TextAnchor.MiddleCenter);
            setRows.Add(new Row { rt = titleText.rectTransform, h = 40f });
            sourceText = MakeRowButton("", 46f, null, () => CycleSource());
            fpsText = MakeRowButton("", 46f, null, () => CycleFps());

            // angle entre les écrans du cluster : seulement si cet écran est collé à un autre
            var box = SnepEyeVrUi.Rect(go.transform, "Angle", Vector2.zero, new Vector2(400f, 76f));
            hingeText = SnepEyeVrUi.Label(box, "", new Vector2(0f, 20f), new Vector2(400f, 28f), 21, TextAnchor.MiddleLeft);
            angleSlider = SnepEyeVrUi.MakeSlider(box, new Vector2(0f, -16f), new Vector2(400f, 38f), 0f, 60f, hingeDegrees, v =>
            {
                if (settingsFor == null) return;
                SetClusterHinge(settingsFor, v);
                hingeText.text = SnepEyeLoc.F("Angle avec les voisins : {0} deg", Mathf.RoundToInt(v));
            });
            setRows.Add(new Row { rt = box, h = 76f, vis = () => settingsFor != null && IsAttached(settingsFor) });

            snapText = MakeRowButton("", 46f, () => panels.Count >= 2, () => { snapEnabled = !snapEnabled; Refresh(); Save(); });
            MakeRowButton("Dissocier cet ecran", 46f, () => settingsFor != null && IsAttached(settingsFor), () => { if (settingsFor != null) Detach(settingsFor); });
            addText = MakeRowButton("+ Ajouter un ecran", 46f, null, () => { setPage = 1; Refresh(); });   // change de PAGE dans ce panneau (pas de menu flottant en plus)
            MakeRowButton("Recentrer devant moi", 46f, null, () => RecenterAll());
            BuildAddPages();
            go.SetActive(false);
            if (pointer != null) pointer.AddCanvas(settings);
            // réduire / fermer : ferment tous les deux le panneau ; coin bas droit : agrandit / réduit le panneau
            var sch = SnepEyeWindowChrome.Create("Parametres ecrans", settings.transform, SnepEyeElem.Menus, SnepEyeWindowChrome.CanvasHalf(settings), CloseSettings, CloseSettings);
            sch.canMove = true;
            sch.moved = () => settingsFollow = false;   // déplacé à la main : il ne suit plus l'écran (jusqu'à la prochaine ouverture)
        }

        /// <summary>
        /// Place le panneau AU-DESSUS de son écran, de face comme lui, et le garde collé (l'écran bouge, se redimensionne, le panneau change de hauteur : il suit).
        /// La marge laisse de la place aux boutons de l'écran (réduire / fermer) et à la rangée de boutons du panneau lui-même (barre de déplacement, roue, taille).
        /// </summary>
        void PlaceSettings()
        {
            var p = settingsFor;
            if (p == null || settings == null) return;
            float sc = settings.transform.lossyScale.x;
            float halfH = ((RectTransform)settings.transform).rect.height * 0.5f * sc;
            float S = SnepEyeWindowChrome.ButtonSize, g = SnepEyeWindowChrome.EdgeGap;
            float margin = 2f * S + 4f * g + 0.02f;
            Vector3 pos = p.transform.position + p.transform.up * (p.Height * 0.5f + margin + halfH);
            settings.transform.SetPositionAndRotation(pos, p.transform.rotation);
        }

        void LateUpdate()
        {
            if (settingsFollow && settings != null && settings.gameObject.activeSelf) PlaceSettings();
        }

        /// <summary>Empile les lignes utiles de haut en bas et ajuste la hauteur du panneau (le fond suit).</summary>
        void LayoutSettingsRows()
        {
            const float margin = 24f, gap = 10f;
            float total = margin * 2f;
            int n = 0;
            foreach (var r in setRows)
            {
                bool on = r.vis == null || r.vis();
                r.rt.gameObject.SetActive(on);
                if (!on) continue;
                total += r.h + (n > 0 ? gap : 0f);
                n++;
            }
            SnepEyeVrUi.FitHeight(settings, total);
            float y = total * 0.5f - margin;
            foreach (var r in setRows)
            {
                if (!r.rt.gameObject.activeSelf) continue;
                r.rt.anchoredPosition = new Vector2(0f, y - r.h * 0.5f);
                y -= r.h + gap;
            }
        }

        void RefreshIfOpen() { if (settingsFor != null && settings != null && settings.gameObject.activeSelf) Refresh(); }

        /// <summary>Roue d'un écran : ouvre son panneau, ou le referme s'il est déjà ouvert pour cet écran.</summary>
        public void ToggleSettings(SnepEyeScreenPanel p)
        {
            if (SettingsOpenFor(p)) CloseSettings(); else OpenSettings(p);
        }

        public bool SettingsOpenFor(SnepEyeScreenPanel p)
        {
            return settings != null && settings.gameObject.activeSelf && settingsFor == p;
        }

        // ------------------------------------------------------------------ choix du nouvel ecran : des PAGES du panneau de parametres (pas de menu flottant en plus)
        int setPage;   // 0 = reglages de l'ecran, 1 = choix d'un moniteur, 2 = choix d'une fenetre (ecran virtuel logiciel)
        Text addInfo, addModeText, addBackText;
        readonly List<Text> addMonTexts = new List<Text>();
        readonly List<Text> addWinTexts = new List<Text>();
        readonly List<SnepEyeWindows.Info> addWins = new List<SnepEyeWindows.Info>();
        int addSizeIdx = 2;   // 1920 x 1080 par défaut
        const int DlgMax = 6, DlgWinMax = 7;

        void BuildAddPages()
        {
            // les lignes deja creees ne servent que sur la page des reglages (le titre sert partout)
            foreach (var r in setRows)
            {
                if (r.rt == titleText.rectTransform) continue;
                var old = r.vis;
                r.vis = () => setPage == 0 && (old == null || old());
            }
            addMonTexts.Clear(); addWinTexts.Clear();
            for (int i = 0; i < DlgMax; i++)
            {
                int idx = i;
                addMonTexts.Add(MakeRowButton("", 46f, () => setPage == 1 && idx < SnepEyeScreenNative.MonitorCount(), () => AddRealScreen(idx), 20));
            }
            for (int i = 0; i < DlgWinMax; i++)
            {
                int idx = i;
                addWinTexts.Add(MakeRowButton("", 46f, () => setPage == 2 && idx < addWins.Count, () => AddWindowChoice(idx), 18));
            }
            addModeText = MakeRowButton("", 46f, () => setPage >= 1, () => ToggleAddMode(), 20);
            addInfo = MakeText(settings.transform, "", Vector2.zero, new Vector2(400f, 60f), 17, TextAnchor.UpperLeft);
            addInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            setRows.Add(new Row { rt = addInfo.rectTransform, h = 60f, vis = () => setPage >= 1 && !string.IsNullOrEmpty(addInfo.text) });
            addBackText = MakeRowButton("", 46f, () => setPage >= 1, () => { setPage = setPage == 2 ? 1 : 0; Refresh(); }, 22);
        }

        /// <summary>Demande quel écran ajouter depuis ailleurs (page des réglages du casque) : le panneau s'ouvre sur la page de choix, posé devant toi, plus près que les écrans (il ne se cache pas derrière).</summary>
        public void RequestAddScreen()
        {
            if (panels.Count == 0 || panels.Count >= MaxAllowed || settings == null) return;
            OpenSettings(settingsFor != null ? settingsFor : panels[0]);
            setPage = 1;
            Refresh();
            Transform hd = Head;
            if (hd == null) return;
            settingsFollow = false;
            Vector3 pos = hd.position + FlatForward(hd) * Mathf.Clamp(Mathf.Min(SnepEyeSettings.Current.openDistance, startDistance * 0.5f), 0.3f, 0.8f);
            pos.y = hd.position.y - 0.05f;
            Vector3 toHead = hd.position - pos;
            toHead.y = 0f;
            if (toHead.sqrMagnitude < 1e-4f) toHead = Vector3.back;
            settings.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-toHead.normalized));
        }

        void ToggleAddMode()
        {
            if (setPage == 1) setPage = 2;
            else addSizeIdx = (addSizeIdx + 1) % SnepEyeWindows.Presets.Length;   // en mode fenêtres, ce bouton change la taille
            Refresh();
        }

        /// <summary>Remplit la page de choix : liste des moniteurs, ou liste des fenêtres ouvertes + taille choisie.</summary>
        void FillAddPage()
        {
            int n = SnepEyeScreenNative.MonitorCount();
            if (setPage == 1)
            {
                for (int i = 0; i < DlgMax && i < n; i++)
                {
                    int l, t, r, b;
                    int w = 0, h = 0;
                    if (SnepEyeScreenNative.MonitorRect(i, out l, out t, out r, out b)) { w = r - l; h = b - t; }
                    bool used = panels.Exists(x => x.monitor == i);
                    addMonTexts[i].text = SnepEyeLoc.F("Moniteur {0} - {1} x {2}", i + 1, w, h) + (used ? SnepEyeLoc.T("  (deja affiche)") : "");
                }
                addModeText.text = SnepEyeLoc.T("Ecran virtuel : une fenetre d'application");
                addInfo.text = n == 0 ? SnepEyeLoc.T("Aucun moniteur capturable.") : SnepEyeLoc.T("Ecrans reels (a leur resolution)");
                addBackText.text = SnepEyeLoc.T("Annuler");
            }
            else
            {
                addWins.Clear();
                addWins.AddRange(SnepEyeWindows.List());
                for (int i = 0; i < DlgWinMax && i < addWins.Count; i++)
                {
                    string t = addWins[i].title;
                    if (t.Length > 30) t = t.Substring(0, 29) + "...";
                    bool used = panels.Exists(x => x.hwnd == addWins[i].hwnd);
                    addWinTexts[i].text = t + "  (" + addWins[i].width + "x" + addWins[i].height + ")" + (used ? SnepEyeLoc.T("  (deja affichee)") : "");
                }
                addModeText.text = SnepEyeLoc.T("Taille de la zone utile : ") + SnepEyeLoc.T(SnepEyeWindows.PresetName(addSizeIdx)) + SnepEyeLoc.T("  (clic = autre)");
                addInfo.text = addWins.Count == 0 ? SnepEyeLoc.T("Aucune fenetre ouverte. Ouvre une application sur ton PC.") : SnepEyeLoc.T("Choisis la fenetre a afficher comme un ecran");
                addBackText.text = SnepEyeLoc.T("Retour");
            }
        }

        void AddWindowChoice(int i)
        {
            if (i < 0 || i >= addWins.Count) return;
            var wi = addWins[i];
            var pre = SnepEyeWindows.Presets[Mathf.Clamp(addSizeIdx, 0, SnepEyeWindows.Presets.Length - 1)];
            setPage = 0;
            AddWindowScreen(wi.hwnd, pre[0], pre[1]);
            Refresh();
        }

        static Vector3 FlatForward(Transform t)
        {
            Vector3 f = t.forward;
            f.y = 0f;
            return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
        }

        void AddRealScreen(int monitor)
        {
            setPage = 0;
            AddScreen(monitor);
            Refresh();
        }

        public void OpenSettings(SnepEyeScreenPanel p)
        {
            if (settings == null) return;
            settingsFor = p;
            setPage = 0;
            settingsFollow = true;
            settings.gameObject.SetActive(true);
            Refresh();
            PlaceSettings();
        }

        void CloseSettings() { if (settings != null) settings.gameObject.SetActive(false); settingsFor = null; setPage = 0; }

        void Refresh()
        {
            if (settingsFor == null) return;
            if (setPage != 0)
            {
                titleText.text = SnepEyeLoc.T("Nouvel ecran");
                FillAddPage();
                LayoutSettingsRows();
                return;
            }
            titleText.text = SnepEyeLoc.F("Ecran {0} / {1}", DisplayNumber(settingsFor), panels.Count);
            sourceText.text = settingsFor.hwnd != 0 ? settingsFor.SourceText() + SnepEyeLoc.T("  (clic = autre taille)") : SnepEyeLoc.T("Source : ") + settingsFor.SourceText();
            fpsText.text = SnepEyeLoc.F("Images / s : {0}", settingsFor.fps);
            snapText.text = SnepEyeLoc.T("Coller aux bords : ") + SnepEyeLoc.T(snapEnabled ? "OUI" : "NON");
            float hg = ClusterHinge(settingsFor);
            hingeText.text = SnepEyeLoc.F("Angle avec les voisins : {0} deg", Mathf.RoundToInt(hg));
            if (angleSlider != null) angleSlider.SetValueWithoutNotify(Mathf.Clamp(hg, 0f, 60f));
            addText.text = panels.Count >= MaxAllowed ? SnepEyeLoc.F("{0} ecrans maximum", MaxAllowed) : SnepEyeLoc.F("+ Ajouter un ecran ({0}/{1})", panels.Count, MaxAllowed);
            LayoutSettingsRows();
        }

        /// <summary>Moniteur : passe au moniteur suivant. Fenêtre (écran virtuel logiciel) : change la taille de la zone utile de la fenêtre.</summary>
        void CycleSource()
        {
            if (settingsFor != null && settingsFor.hwnd != 0)
            {
                windowSizeIdx = (windowSizeIdx % (SnepEyeWindows.Presets.Length - 1)) + 1;   // 1..4 : jamais "garder"
                var pre = SnepEyeWindows.Presets[windowSizeIdx];
                SnepEyeWindows.SetClientSize(settingsFor.hwnd, pre[0], pre[1]);
                Refresh();
                return;
            }
            CycleMonitor();
        }
        int windowSizeIdx = 1;

        void CycleMonitor()
        {
            if (settingsFor == null) return;
            int n = SnepEyeScreenNative.MonitorCount();
            if (n == 0) return;
            settingsFor.SetMonitor((settingsFor.monitor + 1) % n);
            Refresh();
            Save();
        }

        void CycleFps()
        {
            if (settingsFor == null) return;
            int f = settingsFor.fps;
            settingsFor.SetFps(f < 45 ? 60 : (f < 75 ? 90 : 30));
            Refresh();
            Save();
        }

        public void SetAllFps(int f)
        {
            defaultFps = f;
            foreach (var p in panels) p.SetFps(f);
            Save();
        }

        /// <summary>Amene cet ecran (avec tout son cluster) devant toi, a hauteur des yeux.</summary>
        public void BringToMe(SnepEyeScreenPanel p)
        {
            if (p == null || Head == null) return;
            var root = p;
            int guard = 0;
            while (root.parent != null && guard++ < 16) root = root.parent;
            PlaceInFront(root);
            RelayoutAttached();
            Save();
        }

        public void RecenterAll()
        {
            if (panels.Count == 0 || Head == null) return;
            // les clusters gardent leur forme : seul le premier écran de chacun est replacé, sur l'arc devant toi
            int idx = 0;
            foreach (var p in panels)
            {
                if (p.parent != null) continue;
                PlaceClusterAt(p, idx++);
            }
            RelayoutAttached();
            var kb = FindFirstObjectByType<SnepEyeKeyboard>();
            if (kb != null) { var fm = kb.GetComponent<SnepEyeFloatingMenu>(); if (fm != null) fm.Summon(); }
            Save();
        }
    }
}
