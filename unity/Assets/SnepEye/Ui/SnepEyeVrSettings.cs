using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>
    /// Le panneau de réglages en réalité virtuelle (roue du dock) : image, optique, écrans, système, yeux, style, dock et langue.
    /// Tout ce qui s'affichait avant dans le panneau F1 est ici, dans l'onglet de l'objet concerné.
    /// Style / Dock / Langue sont des paramètres GLOBAUX (SnepEyeSettings, fichier settings.json) : ils s'appliquent tout de suite en aperçu
    /// et ne sont gardés qu'avec le bouton Enregistrer. Annuler = retour au dernier enregistrement, Par defaut = valeurs d'usine.
    ///
    /// Mise en page : un bandeau fixe en haut (titre + onglets), un bandeau fixe en bas (état + Enregistrer / Annuler / Par defaut), et entre les
    /// deux une page qui défile, faite de CADRES : chaque cadre regroupe les réglages qui vont ensemble sous un titre, et les cadres sont séparés
    /// par du vide. Les éléments sont posés les uns sous les autres par un curseur (Next) : plus de coordonnées écrites à la main qui se chevauchent.
    /// </summary>
    public class SnepEyeVrSettings
    {
        public Canvas canvas;
        readonly SnepEyeDock dock;
        readonly List<RectTransform> pages = new List<RectTransform>();
        readonly List<Button> tabButtons = new List<Button>();
        readonly List<Action> refreshers = new List<Action>();
        readonly List<KeyValuePair<int, Action>> live = new List<KeyValuePair<int, Action>>();   // textes qui changent tout seuls (onglet, action)
        int curTab;                 // PAGE affichée (voir PgView...)
        float nextLive;

        // 5 onglets (comme dans Style, chacun peut avoir des sous-pages en haut de sa page) :
        //   Image      > Affichage, Optique, Cameras
        //   Ecrans
        //   Appareils  > Tete, Telecommande, Yeux, Bouche
        //   Style      > Couleurs, Forme, Fenetres, Clavier (sous-pages propres a Style)
        //   Interface  > Dock, Langue, Performances
        // Chaque sous-page est une PAGE (défilement et textes vivants à elle) ; Enregistrer / Annuler / Par defaut ne touchent que la page affichée.
        const int PgView = 0, PgOptics = 1, PgScreens = 2, PgHead = 3, PgRemote = 4, PgEyes = 5, PgStyle = 6, PgDock = 7, PgLang = 8, PgPerf = 9, PgMouth = 10, PgCams = 11, PgSound = 12, PageCount = 13;
        static readonly string[] TabNames = { "Image", "Ecrans", "Appareils", "Style", "Interface" };
        static readonly int[][] TabPages = { new[] { PgView, PgOptics, PgCams }, new[] { PgScreens }, new[] { PgHead, PgRemote, PgEyes, PgMouth }, new[] { PgStyle }, new[] { PgDock, PgLang, PgPerf, PgSound } };
        static readonly string[] PageNames = { "Affichage", "Optique", "Ecrans", "Tete", "Telecommande", "Yeux", "Style", "Dock", "Langue", "Performances", "Bouche", "Cameras", "Sons" };
        static int TabOf(int pg)
        {
            for (int t = 0; t < TabPages.Length; t++) foreach (int p in TabPages[t]) if (p == pg) return t;
            return 0;
        }
        readonly int[] lastPage = { PgView, PgScreens, PgHead, PgStyle, PgDock };   // dernière sous-page vue de chaque onglet
        readonly List<GameObject> tabDots = new List<GameObject>();                   // point « modifié, pas enregistré » sur chaque onglet
        readonly List<KeyValuePair<int, GameObject>> subDots = new List<KeyValuePair<int, GameObject>>();   // idem sur chaque bouton de sous-page (page, point)

        // bas du panneau
        string imgSaved = "";          // réglages d'image tels qu'enregistrés (ils ont leur propre fichier, mais suivent Enregistrer / Annuler / Par defaut)
        string ImgJson() { return dock.passthrough != null ? JsonUtility.ToJson(dock.passthrough.settings) : ""; }
        Text statusLbl, resetLbl;
        Button saveBtn;
        bool resetArmed;
        float resetUntil, statusUntil;
        string statusMsg = "";

        // onglet Style
        // Les noms de la rangée « Appliquer a » sont différents de ceux des onglets (Dock, Ecrans) et de la rangée de catégories (Clavier) pour ne pas se mélanger.
        static readonly SnepEyeElem[] Elems = { SnepEyeElem.Global, SnepEyeElem.Dock, SnepEyeElem.Menus, SnepEyeElem.Keyboard, SnepEyeElem.Screens, SnepEyeElem.Laser };
        static readonly string[] ElemNames = { "Tout", "Barre", "Menus", "Touches", "Cadres", "Rayon" };
        SnepEyeElem selElem = SnepEyeElem.Global;
        int colorSlot = 2;          // 0 fond, 1 boutons, 2 accent, 3 texte
        int styleSub;               // 0 couleurs, 1 forme, 2 fenetres, 3 clavier
        float hue, sat, val = 1f;
        readonly List<Button> elemButtons = new List<Button>();
        readonly List<Button> chipButtons = new List<Button>();
        readonly List<Image> chipSwatches = new List<Image>();
        readonly List<Button> subButtons = new List<Button>();
        readonly List<GameObject> styleDots = new List<GameObject>();   // un point par catégorie de Style (Couleurs, Forme, Fenetres, Clavier)
        readonly List<Button> chromeStyleButtons = new List<Button>();
        readonly List<Button> chromeCornerButtons = new List<Button>();
        readonly List<Button> fpsBtns = new List<Button>();
        readonly List<Button> aaBtns = new List<Button>();
        RectTransform separateBox;
        readonly List<Button> kbLayoutBtns = new List<Button>();
        readonly List<Button> kbModeBtns = new List<Button>();
        readonly List<Button> kbDirBtns = new List<Button>();
        readonly List<Button> kbPalBtns = new List<Button>();
        readonly List<Texture2D> kbPalTex = new List<Texture2D>();
        readonly bool[] kbPalDrawn = new bool[16];
        Text scopeLbl, texNameLbl, palCurLbl;
        readonly List<Button> palBtns = new List<Button>();
        readonly List<Button> texModeBtns = new List<Button>();
        static readonly int[] TexModeOrder = { 0, 4, 3, 1, 2 };                       // ordre d'affichage -> valeur de texMode
        static readonly string[] TexModeNames = { "Etirer", "Remplir", "Centree", "Repeter", "Miroir" };
        Sec customSec;
        bool styleBuilt;
        string newStyleName = "";

        /// <summary>Un groupe de réglages de l'onglet Style : posé sous le précédent, visible selon la catégorie et l'élément choisis.</summary>
        class Sec
        {
            public RectTransform rt;
            public float h;
            public int sub;
            public Func<bool> vis;
        }
        readonly List<Sec> secs = new List<Sec>();
        Sec scopeSec;
        float styleBottom = -500f;

        // onglet Optique
        int optEye;                 // 0 gauche, 1 droit (quand les yeux ne sont pas liés)
        readonly List<Button> eyeButtons = new List<Button>();
        RectTransform eyeSelBox;
        Text eyeHint;

        // onglet Système : calibration de la télécommande en un seul bouton, avec compte à rebours (pour avoir le temps de poser la manette)
        // aperçus des caméras d'oeil / de bouche : à la demande seulement (voir SnepEyeCameraPreview)
        readonly SnepEyeCameraPreview camPreview = new SnepEyeCameraPreview();
        bool eyePvOn, mouthPvOn, eyePvAuto, mouthPvAuto;     // aperçu demandé ; Auto : l'aperçu a lui-même activé le suivi (arrêté avec l'aperçu)
        RawImage eyePvImg, mouthPvImg;
        Text eyePvBtn, mouthPvBtn, eyePvMsg, mouthPvMsg;
        Text calMsg, calBtnText;
        string calMsgFr = "";
        int calStep;                // 0 = rien, 1 ou 2 = étape en attente
        float calAt;
        const float CalDelay = 3f;

        // défilement des pages
        readonly List<GameObject> views = new List<GameObject>();
        readonly List<SnepEyeVrScrollArea> scrolls = new List<SnepEyeVrScrollArea>();
        readonly float[] bottoms = new float[PageCount];     // bas du dernier cadre de chaque page (ordonnée dans la page)
        Button scrollUp, scrollDown;
        GameObject scrollBarGo;
        RectTransform scrollHandle;

        // sélecteur de couleur
        SnepEyeVrColorPicker picker;
        Image preview;
        SnepEyeVrTextField fHex;
        readonly SnepEyeVrTextField[] fRgb = new SnepEyeVrTextField[3];
        readonly SnepEyeVrTextField[] fHsv = new SnepEyeVrTextField[3];

        // onglet Langue
        readonly List<Button> langButtons = new List<Button>();
        readonly List<string> langCodes = new List<string>();

        const float W = 780f, H = 940f;
        const float CW = 648f;                  // largeur utile des réglages (bord gauche -324, bord droit +324)
        const float CardW = CW + 32f;           // largeur d'un cadre
        const float PageH = H - 250f;
        const float VisTop = PageH * 0.5f;      // haut de la zone qui défile
        const float Start = VisTop - 16f;       // haut du premier cadre
        const float ScrollX = W * 0.5f - 24f;   // colonne de la barre de défilement : à droite des cadres

        // colonnes : 2 colonnes (largeur 320), 3 colonnes (208), 4 colonnes (156), 6 colonnes (102)
        static float Col3(int i) { return (i - 1) * 220f; }
        static float Col4(int i) { return (i - 1.5f) * 162f; }
        static float Col6(int i) { return (i - 2.5f) * 109.2f; }

        public SnepEyeVrSettings(SnepEyeDock d)
        {
            dock = d;
            canvas = SnepEyeVrUi.NewCanvas("Reglages VR", new Vector2(W, H));
            // bandeaux fixes (haut et bas) : posés en premier, donc dessinés derrière tout le reste
            Band(new Vector2(0f, 400f), new Vector2(W - 24f, 116f));   // 12 px de marge partout : le rayon du bandeau = celui du panneau - 12 (concentrique)
            Band(new Vector2(0f, -400f), new Vector2(W - 24f, 116f));
            SnepEyeVrUi.Label(canvas.transform, "Reglages", new Vector2(0f, 433f), new Vector2(CW, 50f), 34);
            for (int i = 0; i < TabNames.Length; i++)
            {
                int idx = i;
                Text t;
                var b = SnepEyeVrUi.MakeButton(canvas.transform, TabNames[i], new Vector2((i - (TabNames.Length - 1) * 0.5f) * 148f, 380f), new Vector2(140f, 46f), () => ShowTab(idx), out t, 22);
                tabButtons.Add(b);
                tabDots.Add(Dot(b.transform, new Vector2(62f, 15f)));
            }
            for (int i = 0; i < PageCount; i++)
            {
                // fenêtre (découpe + zone vide qui capte le glissement) contenant la page, que le défilement déplace
                var vp = new GameObject("Vue" + i, typeof(RectTransform));
                vp.transform.SetParent(canvas.transform, false);
                var vrt = (RectTransform)vp.transform;
                vrt.sizeDelta = new Vector2(W, PageH);
                vrt.anchoredPosition = Vector2.zero;
                var vimg = vp.AddComponent<Image>();
                vimg.color = new Color(0f, 0f, 0f, 0f);
                vp.AddComponent<RectMask2D>();
                var go = new GameObject("Page" + i, typeof(RectTransform));
                go.transform.SetParent(vrt, false);
                var rt = (RectTransform)go.transform;
                rt.sizeDelta = new Vector2(W, PageH);
                rt.anchoredPosition = Vector2.zero;
                pages.Add(rt);
                var sa = vp.AddComponent<SnepEyeVrScrollArea>();
                int tabIdx = i;
                sa.content = rt;
                sa.viewport = vrt;
                sa.maxScroll = () => MaxScroll(tabIdx);
                sa.onChanged = UpdateScrollUi;
                views.Add(vp);
                scrolls.Add(sa);
            }
            BuildPassthrough(pages[PgView]);
            BuildOptics(pages[PgOptics]);
            BuildCams(pages[PgCams]);
            BuildScreens(pages[PgScreens]);
            BuildHead(pages[PgHead]);
            BuildRemote(pages[PgRemote]);
            BuildEyes(pages[PgEyes]);
            BuildMouth(pages[PgMouth]);
            BuildStyle(pages[PgStyle]);
            BuildDock(pages[PgDock]);
            BuildLanguage(pages[PgLang]);
            BuildPerf(pages[PgPerf]);
            BuildSounds(pages[PgSound]);
            imgSaved = ImgJson();
            BuildBottom();
            BuildScrollControls();
            SnepEyeSettings.Changed += OnSettingsChanged;
            SnepEyeLoc.Changed += OnSettingsChanged;
            ShowTab(0);
        }

        /// <summary>Bandeau de fond (haut ou bas du panneau) : un carré légèrement différent du fond qui sépare nettement les commandes fixes de la page qui défile.</summary>
        void Band(Vector2 pos, Vector2 size)
        {
            var rt = SnepEyeVrUi.Rect(canvas.transform, "Bandeau", pos, size);
            var im = rt.gameObject.AddComponent<Image>();
            im.raycastTarget = false;
            SnepEyeTheme.Attach(rt.gameObject, SnepEyeRole.Band, 18);
        }

        void OnSettingsChanged()
        {
            if (canvas == null)
            {
                SnepEyeSettings.Changed -= OnSettingsChanged;
                SnepEyeLoc.Changed -= OnSettingsChanged;
                return;
            }
            RefreshAll();
        }

        void RefreshAll()
        {
            foreach (var r in refreshers) r();
            foreach (var kv in live) kv.Value();
            UpdateStatus();
            if (scrollUp != null && curTab < scrolls.Count) scrolls[curTab].SetOffset(scrolls[curTab].offset);   // recale + met à jour l'ascenseur
        }

        // ---- défilement ----
        /// <summary>Hauteur à découvrir en plus pour un onglet (0 = tout tient). Calculée d'après le bas du dernier cadre.</summary>
        float MaxScroll(int tab)
        {
            float bottom = tab == PgStyle ? styleBottom : bottoms[tab];
            return Mathf.Max(0f, -bottom - VisTop + 16f);
        }

        /// <summary>Note où finit le contenu d'un onglet (c = curseur après le dernier cadre).</summary>
        void Finish(int tab, float c) { bottoms[tab] = c + 18f; }

        /// <summary>
        /// Début d'une page : si son onglet a plusieurs sous-pages, la rangée de boutons des sous-pages (comme les catégories de Style) est posée tout en haut
        /// et le curseur démarre juste dessous ; sinon le curseur démarre en haut.
        /// </summary>
        float BeginPage(RectTransform page, int pg)
        {
            int tab = TabOf(pg);
            int[] subs = TabPages[tab];
            if (subs.Length < 2) return Start;
            for (int k = 0; k < subs.Length; k++)
            {
                int target = subs[k];
                float x = subs.Length == 2 ? (k == 0 ? -164f : 164f) : subs.Length == 4 ? Col4(k) : Col3(k);
                float w = subs.Length == 2 ? 320f : subs.Length == 4 ? 156f : 208f;
                var b = Btn(page, x, Start - 23f, w, PageNames[target], () => ShowPage(target), subs.Length == 4 ? 19 : 22, 46f);
                subDots.Add(new KeyValuePair<int, GameObject>(target, Dot(b.transform, new Vector2(w * 0.5f - 18f, 15f))));
                refreshers.Add(() => SnepEyeTheme.SetSelected(b, target == curTab));
            }
            return Start - 46f - 16f;
        }

        /// <summary>Petit point d'accent dans le coin d'un bouton : « cette page a des modifications pas encore enregistrées ».</summary>
        static GameObject Dot(Transform parent, Vector2 pos)
        {
            var rt = SnepEyeVrUi.Rect(parent, "Point", pos, new Vector2(14f, 14f));
            var im = rt.gameObject.AddComponent<Image>();
            im.raycastTarget = false;
            SnepEyeTheme.Attach(rt.gameObject, SnepEyeRole.Accent, 7);
            rt.gameObject.SetActive(false);
            return rt.gameObject;
        }

        void ScrollBy(float d) { if (curTab < scrolls.Count) scrolls[curTab].By(d); }

        const float BarH = PageH - 96f;     // hauteur de la piste de défilement

        void BuildScrollControls()
        {
            float x = ScrollX, top = PageH * 0.5f;
            Text t;
            scrollUp = SnepEyeVrUi.MakeButton(canvas.transform, "^", new Vector2(x, top - 22f), new Vector2(34f, 34f), () => ScrollBy(-150f), out t, 22);
            scrollDown = SnepEyeVrUi.MakeButton(canvas.transform, "v", new Vector2(x, -top + 22f), new Vector2(34f, 34f), () => ScrollBy(150f), out t, 22);
            // zone de visée de la barre (assez large pour être visée avec le laser) ; le trait fin et la poignée sont dessinés dedans
            var hit = SnepEyeVrUi.Rect(canvas.transform, "BarreDefilement", new Vector2(x, 0f), new Vector2(28f, BarH));
            var hi = hit.gameObject.AddComponent<Image>();
            hi.color = new Color(0f, 0f, 0f, 0f);
            hi.raycastTarget = true;
            var tr = SnepEyeVrUi.Rect(hit, "Piste", Vector2.zero, new Vector2(8f, BarH));
            var ti = tr.gameObject.AddComponent<Image>();
            ti.raycastTarget = false;
            SnepEyeTheme.Attach(tr.gameObject, SnepEyeRole.Track, 4);
            var hd = SnepEyeVrUi.Rect(hit, "Poignee", Vector2.zero, new Vector2(16f, 40f));
            var hdi = hd.gameObject.AddComponent<Image>();
            hdi.raycastTarget = false;
            SnepEyeTheme.Attach(hd.gameObject, SnepEyeRole.Accent, 7);
            scrollHandle = hd;
            scrollBarGo = hit.gameObject;
            var sb = hit.gameObject.AddComponent<SnepEyeScrollBar>();
            sb.handle = hd;
            sb.setFraction = f => { if (curTab < scrolls.Count) scrolls[curTab].SetOffset(f * scrolls[curTab].Max); };
            UpdateScrollUi();
        }

        void UpdateScrollUi()
        {
            if (scrollUp == null || curTab >= scrolls.Count) return;
            var sa = scrolls[curTab];
            float max = sa.Max;
            bool on = max > 0.5f;
            scrollUp.gameObject.SetActive(on);
            scrollDown.gameObject.SetActive(on);
            scrollBarGo.SetActive(on);
            if (!on) return;
            float hh = Mathf.Clamp(BarH * PageH / (PageH + max), 40f, BarH);
            scrollHandle.sizeDelta = new Vector2(16f, hh);
            float frac = Mathf.Clamp01(sa.offset / max);
            scrollHandle.anchoredPosition = new Vector2(0f, (BarH - hh) * 0.5f - frac * (BarH - hh));
        }

        void Live(int tab, Action a) { live.Add(new KeyValuePair<int, Action>(tab, a)); a(); }

        /// <summary>Appelé à chaque image par la barre de tâches : textes vivants de l'onglet visible, état Enregistré / Aperçu.</summary>
        public void Tick()
        {
            if (canvas == null || !canvas.gameObject.activeInHierarchy)
            {
                // menu fermé : plus d'aperçu (et on rend leur état aux suivis activés seulement pour l'aperçu)
                if (eyePvOn) SetPreview(true, false);
                if (mouthPvOn) SetPreview(false, false);
                if (camPreview.Texture != null) camPreview.Stop();
                return;
            }
            float now = Time.unscaledTime;
            if (resetArmed && now > resetUntil) { resetArmed = false; UpdateResetLabel(); }
            // molette d'une vraie souris : fait défiler la page visée par le laser
            float wheel = SnepEyeInput.ScrollY();
            if (wheel != 0f && dock.pointer != null)
            {
                var hov = dock.pointer.HoverUi;
                if (hov != null && hov.transform.IsChildOf(canvas.transform)) ScrollBy(-wheel * 90f);
            }
            // calibration de la télécommande : étape 1 puis étape 2, chacune après un compte à rebours
            if (calStep != 0)
            {
                if (now >= calAt)
                {
                    var r = Remote;
                    if (r == null) { calMsgFr = "telecommande introuvable"; calStep = 0; }
                    else if (calStep == 1)
                    {
                        calMsgFr = r.CalibrateStep1();
                        if (r.CalStep1Done) { calMsgFr = ""; calStep = 2; calAt = now + CalDelay + 1f; }   // étape 1 réussie : on enchaîne, avec un peu plus de temps pour relever la pointe
                        else calStep = 0;
                    }
                    else { calMsgFr = r.CalibrateStep2(); calStep = 0; }
                    UpdateCalBtn();
                }
                UpdateCalMsg();
            }
            PumpPreview();
            if (now < nextLive) return;
            nextLive = now + 0.25f;
            foreach (var kv in live) if (kv.Key == curTab) kv.Value();
            UpdateStatus();
        }

        /// <summary>Affiche un onglet (sa dernière sous-page vue).</summary>
        public void ShowTab(int i)
        {
            ShowPage(lastPage[Mathf.Clamp(i, 0, lastPage.Length - 1)]);
        }

        /// <summary>Affiche une page (sous-page d'un onglet).</summary>
        public void ShowPage(int pg)
        {
            curTab = pg;
            int tab = TabOf(pg);
            lastPage[tab] = pg;
            if (pg == PgStyle && styleSub == 1) SnepEyeTheme.RescanPictures();   // la liste d'images n'est relue qu'en entrant ici
            for (int k = 0; k < pages.Count; k++)
            {
                views[k].SetActive(k == pg);
                if (k != pg) scrolls[k].SetOffset(0f);
            }
            for (int k = 0; k < tabButtons.Count; k++) SnepEyeTheme.SetSelected(tabButtons[k], k == tab);
            resetArmed = false;
            RefreshAll();
        }

        // ---- éléments ----
        static RectTransform NewBox(RectTransform parent, string name)
        {
            var g = new GameObject(name, typeof(RectTransform));
            g.transform.SetParent(parent, false);
            var rt = (RectTransform)g.transform;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        /// <summary>
        /// Réserve une ligne de hauteur h sous le curseur c et renvoie son centre ; le curseur descend de h + gap.
        /// c = ordonnée du haut de la prochaine ligne.
        /// </summary>
        static float Next(ref float c, float h, float gap = 12f)
        {
            float yc = c - h * 0.5f;
            c -= h + gap;
            return yc;
        }

        /// <summary>Commence un cadre au curseur c : réserve la marge du haut et le titre (accent). Renvoie le haut du cadre pour CloseCard.</summary>
        float OpenCard(RectTransform p, ref float c, string title)
        {
            float top = c;
            c -= 16f;
            if (!string.IsNullOrEmpty(title))
            {
                Heading(p, c - 17f, title);
                c -= 34f + 12f;
            }
            return top;
        }

        /// <summary>Termine le cadre commencé en 'top' : dessine son fond DERRIÈRE son contenu et laisse du vide avant le suivant.</summary>
        void CloseCard(RectTransform p, float top, ref float c)
        {
            float bottom = c - 6f;   // le dernier élément a déjà laissé son espace
            var rt = SnepEyeVrUi.Rect(p, "Cadre", new Vector2(0f, (top + bottom) * 0.5f), new Vector2(CardW, top - bottom));
            var im = rt.gameObject.AddComponent<Image>();
            im.raycastTarget = false;
            SnepEyeTheme.Attach(rt.gameObject, SnepEyeRole.Band, 18);
            rt.SetAsFirstSibling();
            c = bottom - 18f;
        }

        /// <summary>Pas d'un réglage d'après son format d'affichage : "0" = 1, "0.0" = 0,1, "0.00" ou "0.##" = 0,01, "0.000" = 0,001.</summary>
        static float StepFromFmt(string fmt)
        {
            if (string.IsNullOrEmpty(fmt)) return 0.01f;
            int dot = fmt.IndexOf('.');
            if (dot < 0) return 1f;
            return Mathf.Pow(10f, -(fmt.Length - dot - 1));
        }

        /// <summary>
        /// Curseur avec son texte au-dessus, à l'endroit (x, y) et de largeur w, et un bouton - et un bouton + de chaque côté : un clic = un cran
        /// (réglages sensibles : on évite de glisser le curseur, qui change tout d'un coup). Le texte est aligné à gauche, au même bord que le curseur.
        /// </summary>
        Slider SliderAt(RectTransform page, float x, float y, float w, string label, float min, float max, Func<float> get, Action<float> set, string fmt = "0.##")
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Text lbl = SnepEyeVrUi.Label(page, "", new Vector2(x, y + 22f), new Vector2(w, 30f), 22, TextAnchor.MiddleLeft);
            Action upd = () => lbl.text = SnepEyeLoc.T(label) + " : " + get().ToString(fmt, inv);
            const float bw = 46f, gap = 6f;
            float sw = w - 2f * (bw + gap);
            float step = StepFromFmt(fmt);
            Slider s = null;
            Action<float> nudge = dir =>
            {
                float q = Mathf.Clamp(Mathf.Round(get() / step) * step + dir * step, min, max);
                q = Mathf.Round(q * 10000f) / 10000f;
                set(q);
                if (s != null) s.SetValueWithoutNotify(q);
                upd();
            };
            Text t1, t2;
            SnepEyeVrUi.MakeButton(page, "-", new Vector2(x - w * 0.5f + bw * 0.5f, y - 16f), new Vector2(bw, 40f), () => nudge(-1f), out t1, 24);
            SnepEyeVrUi.MakeButton(page, "+", new Vector2(x + w * 0.5f - bw * 0.5f, y - 16f), new Vector2(bw, 40f), () => nudge(1f), out t2, 24);
            s = SnepEyeVrUi.MakeSlider(page, new Vector2(x, y - 16f), new Vector2(sw, 40f), min, max, get(), v => { set(v); upd(); });
            refreshers.Add(() => { s.SetValueWithoutNotify(Mathf.Clamp(get(), min, max)); upd(); });
            upd();
            return s;
        }

        /// <summary>
        /// Réglage précis : la valeur au-dessus, un curseur qui accroche sur des pas de s1, et deux petits boutons - et + pour l'ajustement fin (un pas à chaque clic).
        /// s2 et s3 (anciens gros pas) ne servent plus : le curseur les remplace.
        /// </summary>
        void StepRow(RectTransform page, ref float c, string label, float min, float max, float s1, float s2, float s3, Func<float> get, Action<float> set, string fmt = "0")
        {
            float y = Next(ref c, 74f, 10f);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Text lbl = SnepEyeVrUi.Label(page, "", new Vector2(0f, y + 22f), new Vector2(CW, 30f), 22, TextAnchor.MiddleLeft);
            Action upd = () => lbl.text = SnepEyeLoc.T(label) + " : " + get().ToString(fmt, inv);
            const float bw = 64f, gap = 10f;
            float sw = CW - 2f * (bw + gap);
            float step = Mathf.Max(1e-4f, s1);
            Slider sl = null;
            Action<float> apply = v =>
            {
                float q = Mathf.Clamp(Mathf.Round(v / step) * step, min, max);
                q = Mathf.Round(q * 1000f) / 1000f;
                if (Mathf.Abs(q - get()) > 1e-5f) set(q);
                if (sl != null) sl.SetValueWithoutNotify(q);
                upd();
            };
            Text t1, t2;
            SnepEyeVrUi.MakeButton(page, "-", new Vector2(-CW * 0.5f + bw * 0.5f, y - 16f), new Vector2(bw, 42f), () => apply(get() - step), out t1, 26);
            SnepEyeVrUi.MakeButton(page, "+", new Vector2(CW * 0.5f - bw * 0.5f, y - 16f), new Vector2(bw, 42f), () => apply(get() + step), out t2, 26);
            sl = SnepEyeVrUi.MakeSlider(page, new Vector2(0f, y - 16f), new Vector2(sw, 40f), min, max, get(), v => apply(v));
            refreshers.Add(() => { sl.SetValueWithoutNotify(Mathf.Clamp(get(), min, max)); upd(); });
            upd();
        }

        /// <summary>Un curseur sur toute la largeur, posé sous le curseur c, avec - et + de chaque côté (un cran par clic, le cran vient du format).</summary>
        void SliderRow(RectTransform page, ref float c, string label, float min, float max, Func<float> get, Action<float> set, string fmt = "0.##")
        {
            float st = StepFromFmt(fmt);
            StepRow(page, ref c, label, min, max, st, st, st, get, set, fmt);
        }

        /// <summary>Case à cocher : un petit carré SUR LE CÔTÉ, le texte à droite du carré (aligné à gauche, jamais dans le carré).</summary>
        void Toggle(RectTransform page, float x, float y, string label, Func<bool> get, Action<bool> set, float width = 290f)
        {
            if (Mathf.Abs(x) > 100f) { width = 320f; x = Mathf.Sign(x) * 164f; }                          // deux colonnes : bords à -324 et +324
            else { width = Mathf.Min(width, CW); x = -CW * 0.5f + width * 0.5f; }                          // seul sur sa ligne : collé au bord gauche, comme les titres
            Text t = null;
            GameObject tick = null;
            Action upd = () =>
            {
                if (t != null) t.text = SnepEyeLoc.T(label);
                if (tick != null) tick.SetActive(get());
            };
            var b = SnepEyeVrUi.MakeButton(page, "", new Vector2(x, y), new Vector2(width, 48f), () => { set(!get()); upd(); }, out t, 20);
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.rectTransform.sizeDelta = new Vector2(width - 70f, 48f);
            t.rectTransform.anchoredPosition = new Vector2(25f, 0f);
            var box = SnepEyeVrUi.Rect(b.transform, "Case", new Vector2(-width * 0.5f + 32f, 0f), new Vector2(30f, 30f));
            var bi = box.gameObject.AddComponent<Image>();
            bi.raycastTarget = false;
            SnepEyeTheme.Attach(box.gameObject, SnepEyeRole.Track, 7);
            var ck = SnepEyeVrUi.Rect(box, "Coche", Vector2.zero, new Vector2(18f, 18f));
            var ci = ck.gameObject.AddComponent<Image>();
            ci.raycastTarget = false;
            SnepEyeTheme.Attach(ck.gameObject, SnepEyeRole.Accent, 4);
            tick = ck.gameObject;
            refreshers.Add(upd);
            upd();
        }

        /// <summary>Choix dans une liste : [<] texte [>]. 'value' donne le texte de la valeur actuelle (déjà traduit si besoin).</summary>
        void CycleRow(RectTransform page, ref float c, string label, int count, Func<int> get, Action<int> set, Func<int, string> valueOf)
        {
            float y = Next(ref c, 48f, 12f);
            Text lbl = SnepEyeVrUi.Label(page, "", new Vector2(0f, y), new Vector2(CW - 160f, 48f), 22, TextAnchor.MiddleCenter);
            Action upd = () => lbl.text = SnepEyeLoc.T(label) + " : " + valueOf(get());
            Text t;
            SnepEyeVrUi.MakeButton(page, "<", new Vector2(-CW * 0.5f + 36f, y), new Vector2(72f, 48f), () => { set((get() + count - 1) % count); upd(); }, out t, 26);
            SnepEyeVrUi.MakeButton(page, ">", new Vector2(CW * 0.5f - 36f, y), new Vector2(72f, 48f), () => { set((get() + 1) % count); upd(); }, out t, 26);
            refreshers.Add(upd);
            upd();
        }

        Button Btn(RectTransform page, float x, float y, float w, string label, Action click, int fs = 22, float h = 48f)
        {
            Text t;
            if (Mathf.Abs(x) > 170f && Mathf.Abs(x) < 190f && w > 330f && w < 350f) { x = Mathf.Sign(x) * 164f; w = 320f; }   // paires gauche / droite : mêmes bords que le reste
            return SnepEyeVrUi.MakeButton(page, label, new Vector2(x, y), new Vector2(w, h), () => click(), out t, fs);
        }

        Text ButtonText(RectTransform page, float x, float y, float w, string label, Action click, int fs = 22)
        {
            Text t;
            if (Mathf.Abs(x) > 170f && Mathf.Abs(x) < 190f && w > 330f && w < 350f) { x = Mathf.Sign(x) * 164f; w = 320f; }
            SnepEyeVrUi.MakeButton(page, label, new Vector2(x, y), new Vector2(w, 48f), () => click(), out t, fs);
            return t;
        }

        /// <summary>Ligne d'information (texte aligné à gauche) qui se met à jour toute seule.</summary>
        Text InfoLine(RectTransform page, float y, int tab, Func<string> text, int fs = 20)
        {
            Text l = SnepEyeVrUi.Label(page, "", new Vector2(0f, y), new Vector2(CW, 28f), fs, TextAnchor.MiddleLeft);
            Live(tab, () => l.text = text());
            return l;
        }

        /// <summary>Paragraphe qui revient à la ligne, de hauteur h, posé sous le curseur c.</summary>
        Text Para(RectTransform p, ref float c, string text, float h, int fs = 19)
        {
            var l = SnepEyeVrUi.Label(p, text, new Vector2(0f, Next(ref c, h, 12f)), new Vector2(CW, h), fs, TextAnchor.UpperLeft);
            l.horizontalOverflow = HorizontalWrapMode.Wrap;
            return l;
        }

        Text Heading(RectTransform page, float y, string text)
        {
            return SnepEyeVrUi.Label(page, text, new Vector2(0f, y), new Vector2(CW, 34f), 24, TextAnchor.MiddleLeft).MakeAccent();
        }

        static void Touch() { SnepEyeSettings.Notify(); }

        // ---- bas du panneau : Enregistrer / Annuler / Par defaut ----
        void BuildBottom()
        {
            float by = -420f;
            Text t;
            statusLbl = SnepEyeVrUi.Label(canvas.transform, "", new Vector2(0f, -364f), new Vector2(CW, 28f), 19);
            saveBtn = SnepEyeVrUi.MakeButton(canvas.transform, "Enregistrer", new Vector2(-224f, by), new Vector2(208f, 56f), OnSave, out t, 22);
            SnepEyeVrUi.MakeButton(canvas.transform, "Annuler", new Vector2(0f, by), new Vector2(208f, 56f), OnCancel, out t, 22);
            SnepEyeVrUi.MakeButton(canvas.transform, "Par defaut", new Vector2(224f, by), new Vector2(208f, 56f), OnReset, out resetLbl, 22);
        }

        void UpdateResetLabel()
        {
            if (resetLbl != null) resetLbl.text = SnepEyeLoc.T(resetArmed ? "Confirmer ?" : "Par defaut");
        }

        // ---- portée de Enregistrer / Annuler / Par defaut : la PAGE affichée seulement ----
        static readonly string[] LookFields = { "global", "dock", "menus", "keyboard", "screens", "laser", "customStyles" };
        static readonly string[] ChromeFields = { "chromeStyle", "chromeCorner", "chromeScale" };
        static readonly string[] KbFields = { "kbAzerty", "kbNumpad", "kbAnim", "kbAnimDir", "kbAnimPalette", "kbAnimSpeed", "kbAnimStrength" };
        static readonly string[] HeadFields = { "moveScale", "eyeHeightCm", "eyeHeightSeatedCm", "menusFollow", "openDistance" };
        static readonly string[] RemoteFields = { "remoteMinCutoff", "remoteBeta", "remotePredictMs", "rayOrigin", "rayShow", "gazeAim", "gazeDwell" };
        static readonly string[] DockFields = { "dockAtFeet", "dockDistance", "dockRevealStart", "dockRevealFull", "uiScale", "dockScale", "dockTilt", "dockSeatedDrop", "keyboardSize", "dockShowClock", "dockClockStyle", "dockFaceStyle", "dockShowDate", "dockShowBattery", "dockBatteryStyle", "clock24h", "clockSeconds", "dateFormat" };
        static readonly string[] LangFields = { "language" };
        static readonly string[] PerfFields = { "perfFps", "perfAa", "perfRenderScale" };
        static readonly string[] SoundFields = { "uiSound", "uiSoundVolume", "uiSoundTheme", "uiSoundClick", "uiSoundWindow", "uiSoundMove", "uiSoundSlider" };
        static readonly string[] ViewImgFields = { "displayFovDeg", "ipdShift", "captureDelayMs", "useCalibration", "reproject", "autoDelay", "clampEdges", "flipComposite", "flipHorizontal", "denoise", "sharpen" };
        static readonly string[] OpticsImgFields = { "left", "right", "linkEyes", "swapEyes", "layout", "centerOnImage" };

        /// <summary>Champs de SnepEyeSettings (settings.json) que contrôle cette page ; null si la page n'en a pas.</summary>
        string[] SettingsScope(int pg)
        {
            switch (pg)
            {
                case PgHead: return HeadFields;
                case PgRemote: return RemoteFields;
                case PgDock: return DockFields;
                case PgLang: return LangFields;
                case PgPerf: return PerfFields;
                case PgSound: return SoundFields;
                case PgStyle: return styleSub >= 3 ? KbFields : styleSub == 2 ? ChromeFields : LookFields;
                default: return null;
            }
        }

        /// <summary>Champs des réglages d'image (passthrough) que contrôle cette page ; null si la page n'en a pas.</summary>
        string[] ImgScope(int pg)
        {
            if (dock.passthrough == null) return null;
            return pg == PgView ? ViewImgFields : pg == PgOptics ? OpticsImgFields : null;
        }

        bool ImgDirty(string[] f)
        {
            if (dock.passthrough == null || imgSaved.Length == 0) return false;
            var saved = new SnepEyePassthroughSettings();
            JsonUtility.FromJsonOverwrite(imgSaved, saved);
            return SnepEyeScope.Sig(saved, f) != SnepEyeScope.Sig(dock.passthrough.settings, f);
        }

        bool PageDirty(int pg)
        {
            if (pg == PgStyle) return SnepEyeSettings.DirtyFields(LookFields) || SnepEyeSettings.DirtyFields(ChromeFields) || SnepEyeSettings.DirtyFields(KbFields);
            return ScopeDirty(pg);
        }

        static readonly string[] StyleElemFields = { "global", "dock", "menus", "keyboard", "screens", "laser" };

        // 'global' est un style ; dock, menus, clavier, ecrans et laser sont des SnepEyeElemStyle qui contiennent le leur
        static SnepEyeStyle StyleOf(object o)
        {
            var st = o as SnepEyeStyle;
            if (st != null) return st;
            var es = o as SnepEyeElemStyle;
            return es != null ? es.style : null;
        }

        static string StyleSig(SnepEyeStyle s, bool colors)
        {
            if (s == null) return "";
            if (colors)
                return ColorUtility.ToHtmlStringRGBA(s.bg) + ColorUtility.ToHtmlStringRGBA(s.button) + ColorUtility.ToHtmlStringRGBA(s.accent) + ColorUtility.ToHtmlStringRGBA(s.text) + "|" + s.alpha.ToString("0.000");
            return s.corner + "|" + s.texture + "|" + s.texAlpha.ToString("0.000") + "|" + s.texMode + "|" + s.texScale.ToString("0.000") + "|" + s.lineWidth.ToString("0.0000");
        }

        /// <summary>Une catégorie de Style a-t-elle des changements non enregistrés ? (0 Couleurs, 1 Forme, 2 Fenetres, 3 Clavier)</summary>
        bool StyleSubDirty(int k)
        {
            if (k >= 3) return SnepEyeSettings.DirtyFields(KbFields);
            if (k == 2) return SnepEyeSettings.DirtyFields(ChromeFields);
            var cur = SnepEyeSettings.Current;
            var sv = SnepEyeSettings.SavedSnapshot();
            var t = typeof(SnepEyeSettingsData);
            foreach (string name in StyleElemFields)
            {
                var fi = t.GetField(name);
                if (fi == null) continue;
                if (StyleSig(StyleOf(fi.GetValue(cur)), k == 0) != StyleSig(StyleOf(fi.GetValue(sv)), k == 0)) return true;
            }
            if (k == 0 && SnepEyeSettings.DirtyFields(new[] { "customStyles" })) return true;
            // « separate » (un element a son propre style) : dans Couleurs
            if (k == 0)
                foreach (string name in StyleElemFields)
                {
                    var a = t.GetField(name).GetValue(cur) as SnepEyeElemStyle;
                    var b = t.GetField(name).GetValue(sv) as SnepEyeElemStyle;
                    if (a != null && b != null && a.separate != b.separate) return true;
                }
            return false;   // « Mes styles » : dans Couleurs
        }

        /// <summary>Modifications non enregistrées dans la portée de cette page (pour Style : la sous-page affichée).</summary>
        bool ScopeDirty(int pg)
        {
            var sf = SettingsScope(pg);
            if (sf != null && SnepEyeSettings.DirtyFields(sf)) return true;
            var imf = ImgScope(pg);
            return imf != null && ImgDirty(imf);
        }

        void UpdateStatus()
        {
            if (statusLbl == null) return;
            bool hasScope = SettingsScope(curTab) != null || ImgScope(curTab) != null;
            bool here = hasScope && ScopeDirty(curTab);
            bool anyDirty = false;
            var dirtyPage = new bool[PageCount];
            for (int p = 0; p < PageCount; p++) { dirtyPage[p] = PageDirty(p); anyDirty |= dirtyPage[p]; }
            for (int i = 0; i < styleDots.Count; i++) if (styleDots[i] != null) styleDots[i].SetActive(StyleSubDirty(i));   // Style : la catégorie concernée
            // les points : un par bouton de sous-page, un par onglet
            foreach (var kv in subDots) if (kv.Value != null) kv.Value.SetActive(dirtyPage[kv.Key]);
            for (int t = 0; t < tabDots.Count; t++)
            {
                bool d = false;
                foreach (int p in TabPages[t]) d |= dirtyPage[p];
                tabDots[t].SetActive(d);
            }
            string msg;
            if (Time.unscaledTime < statusUntil) msg = statusMsg;
            else if (!hasScope) msg = SnepEyeLoc.T("Cette page s'applique tout de suite");
            else if (here) msg = SnepEyeLoc.T("Apercu : pas encore enregistre");
            else if (anyDirty) msg = SnepEyeLoc.T("Cette page est enregistree (d'autres pages ont des changements)");
            else msg = SnepEyeLoc.T("Tout est enregistre");
            statusLbl.text = msg;
            SnepEyeTheme.SetSelected(saveBtn, here);
            UpdateResetLabel();
        }

        void Say(string fr)
        {
            statusMsg = SnepEyeLoc.T(fr);
            statusUntil = Time.unscaledTime + 3f;
            UpdateStatus();
        }

        void OnSave()
        {
            var sf = SettingsScope(curTab);
            var imf = ImgScope(curTab);
            if (sf == null && imf == null) { Say("Cette page s'applique tout de suite : rien a enregistrer"); return; }
            bool ok = true;
            if (sf != null) ok &= SnepEyeSettings.SaveFields(sf);
            if (imf != null)
            {
                // le fichier d'image garde les autres pages telles qu'elles sont enregistrées : seuls les champs de cette page changent
                var saved = new SnepEyePassthroughSettings();
                if (imgSaved.Length > 0) JsonUtility.FromJsonOverwrite(imgSaved, saved);
                SnepEyeScope.Copy(dock.passthrough.settings, saved, imf);
                ok &= dock.passthrough.SaveSettings(saved);
                imgSaved = JsonUtility.ToJson(saved);
            }
            Say(ok ? "Enregistre" : "Echec de l'enregistrement");
            UpdateStatus();
        }

        void OnCancel()
        {
            var sf = SettingsScope(curTab);
            var imf = ImgScope(curTab);
            if (sf == null && imf == null) { Say("Cette page s'applique tout de suite : rien a annuler"); return; }
            if (sf != null) SnepEyeSettings.RevertFields(sf);
            if (imf != null && imgSaved.Length > 0)
            {
                var saved = new SnepEyePassthroughSettings();
                JsonUtility.FromJsonOverwrite(imgSaved, saved);
                SnepEyeScope.Copy(saved, dock.passthrough.settings, imf);
            }
            RefreshAll();
            Say("Modifications de cette page annulees");
        }

        void OnReset()
        {
            var sf = SettingsScope(curTab);
            var imf = ImgScope(curTab);
            if (sf == null && imf == null) { Say("Cette page s'applique tout de suite : rien a remettre"); return; }
            if (!resetArmed)
            {
                resetArmed = true;
                resetUntil = Time.unscaledTime + 3f;
                UpdateResetLabel();
                return;
            }
            resetArmed = false;
            if (sf != null) SnepEyeSettings.ResetFields(sf);
            if (imf != null) SnepEyeScope.Copy(new SnepEyePassthroughSettings(), dock.passthrough.settings, imf);
            RefreshAll();
            Say("Valeurs d'usine de cette page en apercu : clique Enregistrer pour les garder");
        }

        // ================================================================== IMAGE
        void BuildPassthrough(RectTransform page)
        {
            var pt = dock.passthrough;
            float c = BeginPage(page, PgView);
            if (pt == null)
            {
                SnepEyeVrUi.Label(page, "Passthrough introuvable dans la scene", new Vector2(0f, c - 30f), new Vector2(CW, 40f), 24);
                Finish(PgView, c - 60f);
                return;
            }
            // état de l'image (avant : panneau F1)
            float top = OpenCard(page, ref c, "Etat de l'image");
            InfoLine(page, Next(ref c, 28f, 4f), PgView, () => pt.SourceOpen
                ? SnepEyeLoc.F("Source : {0} x {1}   -   {2} img/s   -   age {3} ms", pt.SourceWidth, pt.SourceHeight, pt.UploadsPerSec, pt.FrameAgeMs.ToString("0"))
                : SnepEyeLoc.T("Source : camera non ouverte"), 19);
            InfoLine(page, Next(ref c, 28f, 4f), PgView, () => SnepEyeLoc.F("Envoi GPU : {0} ms   -   reprojection {1} deg   -   delai {2} ms",
                pt.UploadMs.ToString("0.0"), pt.ReprojDeg.ToString("0.0"), pt.DelayUsedMs.ToString("0")), 19);
            InfoLine(page, Next(ref c, 28f, 4f), PgView, () => SnepEyeLoc.T(pt.HasCalibration ? "Calibration camera : chargee" : "Calibration camera : ABSENTE (camera_model.json)"), 19);
            InfoLine(page, Next(ref c, 28f, 4f), PgView, CalibInfoLine, 19);
            InfoLine(page, Next(ref c, 28f, 8f), PgView, CalibModeLine, 19);
            InfoLine(page, Next(ref c, 28f, 12f), PgView, CalibHintLine, 19);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Affichage");
            StepRow(page, ref c, "FOV affiche (deg)", 40f, 130f, 1f, 5f, 10f, () => pt.settings.displayFovDeg, v => pt.settings.displayFovDeg = v, "0");
            Text fov = ButtonText(page, 0f, Next(ref c, 48f, 12f), 520f, "", () => { pt.settings.displayFovDeg = Mathf.Clamp(pt.MaxFovNoBlackDeg, 40f, 130f); RefreshAll(); }, 20);
            refreshers.Add(() => fov.text = SnepEyeLoc.F("FOV max sans bord noir : {0} deg", pt.MaxFovNoBlackDeg.ToString("0")));
            StepRow(page, ref c, "IPD logiciel (+ = ecarte)", -400f, 400f, 1f, 10f, 50f, () => Mathf.Round(pt.settings.ipdShift * 1000f), v => pt.settings.ipdShift = v / 1000f, "0");
            StepRow(page, ref c, "Delai manuel (ms)", 0f, 120f, 1f, 5f, 10f, () => pt.settings.captureDelayMs, v => pt.settings.captureDelayMs = v, "0");
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Traitement de l'image");
            float y = Next(ref c, 48f, 10f);
            Toggle(page, -164f, y, "Calibration camera", () => pt.settings.useCalibration, v => pt.settings.useCalibration = v);
            Toggle(page, 164f, y, "Reprojection", () => pt.settings.reproject, v => pt.settings.reproject = v);
            y = Next(ref c, 48f, 10f);
            Toggle(page, -164f, y, "Delai auto", () => pt.settings.autoDelay, v => pt.settings.autoDelay = v);
            Toggle(page, 164f, y, "Etirer les bords", () => pt.settings.clampEdges, v => pt.settings.clampEdges = v);
            y = Next(ref c, 48f, 16f);
            Toggle(page, -164f, y, "Rendu a l'envers", () => pt.settings.flipComposite, v => pt.settings.flipComposite = v);
            Toggle(page, 164f, y, "Rendu en miroir", () => pt.settings.flipHorizontal, v => pt.settings.flipHorizontal = v);
            SnepEyeVrUi.Label(page, "Ecrans montes a l'envers (180 degres) : coche les deux. Les fenetres, la camera et les menus tournent avec.", new Vector2(0f, Next(ref c, 28f, 10f)), new Vector2(CW, 28f), 18, TextAnchor.MiddleLeft);
            StepRow(page, ref c, "Debruitage de l'image (%, 0 = aucun calcul)", 0f, 100f, 1f, 5f, 10f, () => Mathf.Round(pt.settings.denoise * 100f), v => pt.settings.denoise = v / 100f, "0");
            StepRow(page, ref c, "Nettete de l'image (%, 0 = aucun calcul)", 0f, 100f, 1f, 5f, 10f, () => Mathf.Round(pt.settings.sharpen * 100f), v => pt.settings.sharpen = v / 100f, "0");
            CloseCard(page, top, ref c);
            Finish(PgView, c);
        }

        SnepEyeCalibLink calLink;

        CalInfoJson CalInfo()
        {
            if (calLink == null) calLink = new SnepEyeCalibLink(dock);
            calLink.Poll();
            return calLink.Info;
        }

        // ce que le suivi utilise : d'ou vient la calibration et la distance entre les cameras
        string CalibInfoLine()
        {
            var i = CalInfo();
            if (i == null) return SnepEyeLoc.T("Suivi : pas encore de calibration lue");
            string src = i.source == "ar6dof" ? SnepEyeLoc.T("SnepEye (guidee)") : (i.source == "rtabmap" ? "RTAB-Map" : i.source);
            return SnepEyeLoc.F("Suivi : calibration {0}, cameras a {1} mm", src, i.baselineMm.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        }

        // le suivi adapte tout seul la calibration au mode camera utilise (resolution, cadence) : plus d'alerte, seulement l'information
        string CalibModeLine()
        {
            var i = CalInfo();
            if (i == null) return "";
            if (!i.mismatch) return SnepEyeLoc.F("Mode camera {0} x {1} : identique a la calibration", i.runW, i.runH);
            return SnepEyeLoc.F("Mode camera {0} x {1} a {2} i/s, different de la calibration ({3} x {4}) : adapte automatiquement (zoom du mode x{5})",
                i.runW, i.runH, i.runFps, i.calibW, i.calibH, i.zoom.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        }

        string CalibHintLine()
        {
            var i = CalInfo();
            if (i != null && i.mismatch && !i.zoomConfirmed && i.zoomSource != "calib" && i.zoomSource != "manual")
                return SnepEyeLoc.T("Zoom du mode pas encore mesure : bouge la tete quelques secondes pour que l'IMU le mesure");
            return SnepEyeLoc.T("Calibration de la camera : dans SnepEye.exe, page Calibration");
        }

        // ================================================================== OPTIQUE
        SnepEyeEyeSettings Eye(SnepEyePassthrough pt)
        {
            return (!pt.settings.linkEyes && optEye == 1) ? pt.settings.right : pt.settings.left;
        }

        void BuildOptics(RectTransform page)
        {
            var pt = dock.passthrough;
            float c = BeginPage(page, PgOptics);
            if (pt == null)
            {
                SnepEyeVrUi.Label(page, "Passthrough introuvable dans la scene", new Vector2(0f, c - 30f), new Vector2(CW, 40f), 24);
                Finish(PgOptics, c - 60f);
                return;
            }
            const float cx = 164f, cw = 320f;

            float top = OpenCard(page, ref c, "Reglage par oeil");
            float y = Next(ref c, 48f, 10f);
            Toggle(page, -cx, y, "Yeux lies (droit = miroir du gauche)", () => pt.settings.linkEyes, v => pt.settings.linkEyes = v);
            Toggle(page, cx, y, "Echanger G / D", () => pt.settings.swapEyes, v => pt.settings.swapEyes = v);
            // quel oeil : visible seulement quand les yeux ne sont pas liés (sinon une phrase explique que tout est commun)
            y = Next(ref c, 48f, 12f);
            eyeSelBox = NewBox(page, "Oeil");
            eyeButtons.Add(Btn(eyeSelBox, -cx, y, cw, "Oeil gauche", () => { optEye = 0; RefreshAll(); }, 22));
            eyeButtons.Add(Btn(eyeSelBox, cx, y, cw, "Oeil droit", () => { optEye = 1; RefreshAll(); }, 22));
            eyeHint = SnepEyeVrUi.Label(page, "Les reglages ci-dessous s'appliquent aux deux yeux", new Vector2(0f, y), new Vector2(CW, 30f), 19, TextAnchor.MiddleLeft);
            refreshers.Add(() =>
            {
                bool linked = pt.settings.linkEyes;
                eyeSelBox.gameObject.SetActive(!linked);
                eyeHint.gameObject.SetActive(linked);
                for (int i = 0; i < eyeButtons.Count; i++) SnepEyeTheme.SetSelected(eyeButtons[i], i == optEye);
            });
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Position de l'image");
            y = Next(ref c, 74f, 10f);
            SliderAt(page, -cx, y, cw, "Decalage horizontal", -0.6f, 0.6f, () => Eye(pt).panX, v => Eye(pt).panX = v, "0.00");
            SliderAt(page, cx, y, cw, "Decalage vertical", -0.6f, 0.6f, () => Eye(pt).panY, v => Eye(pt).panY = v, "0.00");
            y = Next(ref c, 74f, 10f);
            SliderAt(page, -cx, y, cw, "Centre lentille X", -0.5f, 0.5f, () => Eye(pt).lensCenterX, v => Eye(pt).lensCenterX = v, "0.000");
            SliderAt(page, cx, y, cw, "Centre lentille Y", -0.5f, 0.5f, () => Eye(pt).lensCenterY, v => Eye(pt).lensCenterY = v, "0.000");
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Distorsion de la lentille");
            y = Next(ref c, 74f, 10f);
            SliderAt(page, -cx, y, cw, "Distorsion k1", -0.8f, 0.8f, () => Eye(pt).k1, v => Eye(pt).k1 = v, "0.000");
            SliderAt(page, cx, y, cw, "Distorsion k2", -0.8f, 0.8f, () => Eye(pt).k2, v => Eye(pt).k2 = v, "0.000");
            y = Next(ref c, 74f, 10f);
            SliderAt(page, -cx, y, cw, "Distorsion k3", -0.8f, 0.8f, () => Eye(pt).k3, v => Eye(pt).k3 = v, "0.000");
            Text rot = ButtonText(page, cx, y - 8f, cw, "", () => { var e = Eye(pt); e.rotateQuarterTurns = (e.rotateQuarterTurns + 1) & 3; RefreshAll(); }, 20);
            refreshers.Add(() => rot.text = SnepEyeLoc.F("Rotation du flux : {0} deg", (Eye(pt).rotateQuarterTurns & 3) * 90));
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Flux de la camera");
            y = Next(ref c, 48f, 10f);
            Toggle(page, -cx, y, "Miroir horizontal", () => Eye(pt).mirrorX, v => Eye(pt).mirrorX = v);
            Toggle(page, cx, y, "Miroir vertical", () => Eye(pt).mirrorY, v => Eye(pt).mirrorY = v);
            y = Next(ref c, 48f, 10f);
            Text lay = ButtonText(page, 0f, y, 520f, "", () => { pt.settings.layout = pt.settings.layout == SnepEyeStereoLayout.SideBySide ? SnepEyeStereoLayout.TopBottom : SnepEyeStereoLayout.SideBySide; RefreshAll(); }, 20);
            refreshers.Add(() => lay.text = SnepEyeLoc.T(pt.settings.layout == SnepEyeStereoLayout.SideBySide ? "Flux : cote a cote" : "Flux : haut / bas"));
            y = Next(ref c, 48f, 10f);
            Toggle(page, 0f, y, "Recentrer sur le milieu de l'image (decale tout : deconseille)", () => pt.settings.centerOnImage, v => pt.settings.centerOnImage = v, 640f);
            CloseCard(page, top, ref c);

            // plus de Recharger / Sauver / Remettre à zéro propres à l'image : Enregistrer / Annuler / Par defaut (en bas) s'en chargent aussi
            Finish(PgOptics, c);
        }

        // ================================================================== ECRANS
        void BuildScreens(RectTransform page)
        {
            float c = BeginPage(page, PgScreens);
            float top = OpenCard(page, ref c, "Images / s de tous les ecrans");
            float y = Next(ref c, 48f, 12f);
            Btn(page, Col3(0), y, 208f, "30", () => { if (SnepEyeScreens.Instance != null) SnepEyeScreens.Instance.SetAllFps(30); });
            Btn(page, Col3(1), y, 208f, "60", () => { if (SnepEyeScreens.Instance != null) SnepEyeScreens.Instance.SetAllFps(60); });
            Btn(page, Col3(2), y, 208f, "90", () => { if (SnepEyeScreens.Instance != null) SnepEyeScreens.Instance.SetAllFps(90); });
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Disposition");
            y = Next(ref c, 48f, 12f);
            Toggle(page, -164f, y, "Coller les ecrans aux bords", () => SnepEyeScreens.Instance != null && SnepEyeScreens.Instance.snapEnabled,
                   v => { if (SnepEyeScreens.Instance != null) { SnepEyeScreens.Instance.snapEnabled = v; SnepEyeScreens.Instance.Save(); } });
            Btn(page, 164f, y, 320f, "Recentrer les ecrans", () => { if (SnepEyeScreens.Instance != null) SnepEyeScreens.Instance.RecenterAll(); }, 20);
            SliderRow(page, ref c, "Angle de tous les clusters (deg)", 0f, 60f,
                      () => SnepEyeScreens.Instance != null ? SnepEyeScreens.Instance.hingeDegrees : 25f,
                      v => { if (SnepEyeScreens.Instance != null) SnepEyeScreens.Instance.SetAllHinge(v); }, "0");
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Ecrans");
            InfoLine(page, Next(ref c, 28f, 10f), PgScreens, () => SnepEyeLoc.F("Ecrans : {0} / {1}  (clusters de 3 max)", SnepEyeScreens.Instance != null ? SnepEyeScreens.Instance.panels.Count : 0, SnepEyeScreens.Instance != null ? SnepEyeScreens.Instance.MaxAllowed : 12), 20);
            y = Next(ref c, 48f, 12f);
            Btn(page, 0f, y, 440f, "+ Ajouter un ecran", () => { if (SnepEyeScreens.Instance != null) SnepEyeScreens.Instance.RequestAddScreen(); }, 22);
            CloseCard(page, top, ref c);
            Finish(PgScreens, c);
        }

        // ================================================================== SYSTEME
        SnepEyeRemote Remote
        {
            get
            {
                if (dock.pointer != null && dock.pointer.remote != null) return dock.pointer.remote;
                return UnityEngine.Object.FindFirstObjectByType<SnepEyeRemote>();
            }
        }

        /// <summary>Un seul bouton : lance la calibration (étape 1 à plat puis étape 2 pointe relevée, chacune après un compte à rebours) ou l'annule.</summary>
        void StartCal()
        {
            if (calStep != 0)
            {
                calStep = 0;
                calMsgFr = "Calibration annulee";
            }
            else
            {
                calStep = 1;
                calAt = Time.unscaledTime + CalDelay;
                calMsgFr = "";
            }
            UpdateCalMsg();
            UpdateCalBtn();
        }

        // mesure de l'échelle des déplacements : 1) point de départ, 2) avance en ligne droite de la distance indiquée, 3) arrivée
        float scaleDistCm = 100f;
        int scaleStep;
        Vector3 scaleStart, scaleCamStart;
        Text scaleBtnText;

        Text lockFloorText;
        void UpdateLockBtn()
        {
            if (lockFloorText == null) return;
            bool on = dock.rig != null && dock.rig.FloorLocked;
            lockFloorText.text = SnepEyeLoc.T(on ? "Deverrouiller le sol" : "Verrouiller le sol");
        }

        void UpdateScaleBtn()
        {
            if (scaleBtnText == null) return;
            scaleBtnText.text = scaleStep == 0 ? SnepEyeLoc.T("Mesurer l'echelle : point de depart") : SnepEyeLoc.F("Arrivee : j'ai avance de {0} cm", Mathf.RoundToInt(scaleDistCm));
        }

        // test d'ancrage : ne change AUCUN reglage. Mesure ce que fait ce menu quand tu te deplaces : il doit rester a 0 cm (fixe dans la piece).
        // Si le menu bouge alors que le suivi et la camera ont bouge de la bonne distance, quelque chose dans le code deplace le menu.
        int anchorStep;
        Vector3 anchorRaw, anchorCam, anchorMenu;
        Quaternion anchorMenuRot;
        Text anchorBtnText;

        void UpdateAnchorBtn()
        {
            if (anchorBtnText == null) return;
            anchorBtnText.text = SnepEyeLoc.T(anchorStep == 0 ? "Test d'ancrage du menu : depart" : "Test d'ancrage : arrivee (j'ai bouge)");
        }

        void AnchorTest()
        {
            var rig = dock.rig;
            if (rig == null || !rig.HasPose || rig.ConnectionLost || canvas == null) { Say("Suivi indisponible"); return; }
            Transform cam = dock.HeadTransform;
            if (anchorStep == 0)
            {
                anchorRaw = rig.RawPosition;
                anchorCam = cam != null ? cam.position : rig.CameraStep;
                anchorMenu = canvas.transform.position;
                anchorMenuRot = canvas.transform.rotation;
                anchorStep = 1;
                Say("Depart note : deplace-toi (50 cm), puis clique a l'arrivee");
            }
            else
            {
                Vector3 dr = rig.RawPosition - anchorRaw;
                Vector3 dc = (cam != null ? cam.position : rig.CameraStep) - anchorCam;
                Vector3 dm = canvas.transform.position - anchorMenu;
                float rot = Quaternion.Angle(canvas.transform.rotation, anchorMenuRot);
                anchorStep = 0;
                var ptd = dock.passthrough;
                statusMsg = SnepEyeLoc.F("Test d'ancrage : suivi {0} cm, camera d'Unity {1} cm, MENU {2} cm (doit etre 0), rotation du menu {3} deg. Ecart des yeux de la scene : {4} mm (fichier {5})",
                    Mathf.RoundToInt(dr.magnitude * 100f), Mathf.RoundToInt(dc.magnitude * 100f), Mathf.RoundToInt(dm.magnitude * 100f), Mathf.RoundToInt(rot),
                    ptd != null ? Mathf.RoundToInt(ptd.SceneBaselineMm) : 0, ptd != null && ptd.ModelFileShort.Length > 0 ? ptd.ModelFileShort : "aucun");
                statusUntil = Time.unscaledTime + 15f;
                UpdateStatus();
            }
            UpdateAnchorBtn();
        }

        void ScaleMeasure()
        {
            var rig = dock.rig;
            if (rig == null || !rig.HasPose || rig.ConnectionLost) { Say("Suivi indisponible"); return; }
            if (scaleStep == 0)
            {
                scaleStart = rig.RawPosition;
                scaleCamStart = dock.HeadTransform != null ? dock.HeadTransform.position : rig.CameraStep;
                scaleStep = 1;
                Say("Depart note : avance en ligne droite, puis clique a l'arrivee");
            }
            else
            {
                Vector3 d = rig.RawPosition - scaleStart;
                d.y = 0f;
                // ce que la camera d'Unity a vraiment parcouru (doit valoir la mesure du suivi x l'echelle actuelle : sinon la perte est dans Unity)
                Vector3 dc = (dock.HeadTransform != null ? dock.HeadTransform.position : rig.CameraStep) - scaleCamStart;
                dc.y = 0f;
                float camCm = dc.magnitude * 100f;
                scaleStep = 0;
                if (d.magnitude < 0.15f) Say("Deplacement trop court : recommence");
                else
                {
                    float k = Mathf.Clamp(scaleDistCm * 0.01f / d.magnitude, 0.25f, 4f);
                    SnepEyeSettings.Current.moveScale = k;
                    Touch();
                    statusMsg = SnepEyeLoc.F("Echelle reglee a {0} (le suivi voyait {1} cm, la camera d'Unity {2} cm)", k.ToString("0.00"), Mathf.RoundToInt(d.magnitude * 100f), Mathf.RoundToInt(camCm));
                    statusUntil = Time.unscaledTime + 5f;
                    UpdateStatus();
                }
            }
            UpdateScaleBtn();
        }

        void UpdateCalBtn()
        {
            if (calBtnText != null) calBtnText.text = SnepEyeLoc.T(calStep != 0 ? "Annuler la calibration" : "Calibrer la telecommande");
        }

        void UpdateCalMsg()
        {
            if (calMsg == null) return;
            if (calStep != 0)
            {
                int left = Mathf.CeilToInt(Mathf.Max(0f, calAt - Time.unscaledTime));
                calMsg.text = SnepEyeLoc.F(calStep == 1 ? "Calibration 1/2 dans {0} s : pose la telecommande a plat, immobile" : "Calibration 2/2 dans {0} s : releve la pointe de ~30 deg, immobile", left);
            }
            else calMsg.text = calMsgFr.Length > 0 ? SnepEyeLoc.T(calMsgFr) : "";
        }

        void BuildHead(RectTransform page)
        {
            float c = BeginPage(page, PgHead);
            float top = OpenCard(page, ref c, "Suivi de la tete");
            InfoLine(page, Next(ref c, 28f, 4f), PgHead, () =>
            {
                var rig = dock.rig;
                if (rig == null) return SnepEyeLoc.T("Tete : casque introuvable");
                if (!rig.HasPose) return SnepEyeLoc.T("Tete : en attente du casque");
                if (rig.ConnectionLost) return SnepEyeLoc.T("Tete : liaison perdue");
                return SnepEyeLoc.T(rig.TrackingOk ? "Tete : suivi OK" : "Tete : suivi degrade");
            });
            InfoLine(page, Next(ref c, 28f, 12f), PgHead, () =>
            {
                var rig = dock.rig;
                if (rig == null || !rig.HasPose) return "";
                string src = rig.FloorMode == 2 ? "verrouille" : (rig.FloorDetected ? "detecte" : "estime");
                return SnepEyeLoc.F("Sol : {0}   -   hauteur des yeux : {1} cm", SnepEyeLoc.T(src), Mathf.RoundToInt(rig.HeadHeight * 100f));
            });
            if (dock.launcher != null)
            {
                float y = Next(ref c, 48f, 12f);
                Btn(page, Col3(0), y, 208f, "Redemarrer le suivi", () => { dock.launcher.Send('T'); if (dock.rig != null) dock.rig.ResetWorld(); }, 18);
                // le verrouillage se fait AUSSI dans Unity : y = 0 reste exactement ou il est (avant, seul le calcul de SnepEyeTracker etait fige, donc rien ne se voyait)
                lockFloorText = ButtonText(page, Col3(1), y, 208f, "Verrouiller le sol", () =>
                {
                    if (dock.rig != null) dock.rig.ToggleFloorLock();
                    dock.launcher.Send('V');
                    UpdateLockBtn();
                }, 18);
                // le cap du monde est celui d'Unity (le « cap » de SnepEyeTracker ne concerne que l'IMU) : on remet l'avant sur ton regard et on ramene les menus devant toi
                Btn(page, Col3(2), y, 208f, "Remettre le cap a zero", () =>
                {
                    dock.launcher.Send('Z');
                    if (dock.rig != null) dock.rig.RecenterYaw();
                    dock.BringMenusHere();
                }, 18);
                refreshers.Add(UpdateLockBtn);
            }
            StepRow(page, ref c, "Hauteur de tes yeux debout (cm)", 100f, 210f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.eyeHeightCm), v => { SnepEyeSettings.Current.eyeHeightCm = v; Touch(); }, "0");
            StepRow(page, ref c, "Hauteur de tes yeux assis (cm)", 60f, 160f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.eyeHeightSeatedCm), v => { SnepEyeSettings.Current.eyeHeightSeatedCm = v; Touch(); }, "0");
            ButtonText(page, 0f, Next(ref c, 48f, 12f), 520f, "Sol ici : mes yeux sont a cette hauteur", () => { if (dock.rig != null && dock.rig.HasPose) dock.rig.SetFloorFromEyeHeight(); }, 20);
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Suivi actif : les menus me suivent (non = ancres dans la piece)", () => SnepEyeSettings.Current.menusFollow, v => { SnepEyeSettings.Current.menusFollow = v; Touch(); }, 600f);
            // échelle des déplacements : si les menus "reculent" quand tu avances, le suivi sous-estime tes pas ; on la mesure avec un pas connu
            StepRow(page, ref c, "Distance d'ouverture des fenetres (cm, a la prochaine ouverture)", 30f, 200f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.openDistance * 100f), v => { SnepEyeSettings.Current.openDistance = v / 100f; Touch(); }, "0");
            StepRow(page, ref c, "Echelle des deplacements (%, 100 = exact)", 40f, 400f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.moveScale * 100f), v => { SnepEyeSettings.Current.moveScale = v / 100f; Touch(); }, "0");
            StepRow(page, ref c, "Distance que tu vas parcourir (cm)", 30f, 300f, 1f, 10f, 50f, () => scaleDistCm, v => { scaleDistCm = Mathf.Round(v); UpdateScaleBtn(); }, "0");
            scaleBtnText = ButtonText(page, 0f, Next(ref c, 48f, 12f), 520f, "", ScaleMeasure, 20);
            refreshers.Add(UpdateScaleBtn);
            anchorBtnText = ButtonText(page, 0f, Next(ref c, 48f, 12f), 520f, "", AnchorTest, 20);
            refreshers.Add(UpdateAnchorBtn);
            if (dock.passthrough != null)
                Toggle(page, 0f, Next(ref c, 48f, 12f), "Test sans relief (meme image aux deux yeux)", () => dock.passthrough.settings.monoTest, v => dock.passthrough.settings.monoTest = v, 520f);
            CloseCard(page, top, ref c);

            Finish(PgHead, c);
        }

        void BuildRemote(RectTransform page)
        {
            float c = BeginPage(page, PgRemote);
            // télécommande : état, puis UN bouton de calibration
            float top = OpenCard(page, ref c, "Telecommande");
            InfoLine(page, Next(ref c, 28f, 8f), PgRemote, () =>
            {
                var r = Remote;
                if (r == null) return SnepEyeLoc.T("Telecommande : composant introuvable");
                if (!r.Connected) return SnepEyeLoc.T("Telecommande : non connectee");
                string b = (r.Left ? SnepEyeLoc.T("G") : "-") + " " + (r.Right ? SnepEyeLoc.T("D") : "-");
                return SnepEyeLoc.F("Telecommande : connectee   -   {0} paquets/s   -   boutons {1}", r.PacketsPerSec, b);
            });
            SnepEyeVrUi.Label(page, "Recentrer le rayon : maintenir les 2 boutons 0,6 s", new Vector2(0f, Next(ref c, 28f, 2f)), new Vector2(CW, 28f), 19, TextAnchor.MiddleLeft);
            SnepEyeVrUi.Label(page, "Un compte a rebours de 3 s laisse le temps de poser la telecommande", new Vector2(0f, Next(ref c, 28f, 12f)), new Vector2(CW, 28f), 19, TextAnchor.MiddleLeft);
            float cy = Next(ref c, 48f, 8f);
            var calBtn = Btn(page, 0f, cy, 440f, "Calibrer la telecommande", StartCal, 22);
            calBtnText = calBtn.GetComponentInChildren<Text>();
            calMsg = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 52f, 12f)), new Vector2(CW, 52f), 19, TextAnchor.UpperLeft);
            calMsg.horizontalOverflow = HorizontalWrapMode.Wrap;
            refreshers.Add(UpdateCalMsg);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Origine du rayon");
            SnepEyeVrUi.Label(page, "La telecommande n'a pas de position : le rayon part d'une main virtuelle (utile en costume, ou la vraie ne se voit pas).", new Vector2(0f, Next(ref c, 60f, 6f)), new Vector2(CW, 60f), 19, TextAnchor.UpperLeft).horizontalOverflow = HorizontalWrapMode.Wrap;
            Text rayBtn = ButtonText(page, 0f, Next(ref c, 48f, 8f), 520f, "", () => { SnepEyeSettings.Current.rayOrigin = (SnepEyeSettings.Current.rayOrigin + 1) % 3; Touch(); }, 22);
            refreshers.Add(() => rayBtn.text = SnepEyeLoc.T(SnepEyeSettings.Current.rayOrigin == 0 ? "Le rayon part de : main droite" : SnepEyeSettings.Current.rayOrigin == 1 ? "Le rayon part de : main gauche" : "Le rayon part de : entre les yeux"));
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Dessiner le rayon (decoche : invisible, la visee marche pareil)", () => SnepEyeSettings.Current.rayShow, v => { SnepEyeSettings.Current.rayShow = v; Touch(); }, 620f);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Visee par les yeux");
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Viser avec les yeux a la place de la telecommande", () => SnepEyeSettings.Current.gazeAim, v =>
            {
                SnepEyeSettings.Current.gazeAim = v;
                if (v && dock.eyes != null && !dock.eyes.Enabled) dock.eyes.SetEnabled(true);   // les yeux doivent suivre
                Touch();
            }, 620f);
            StepRow(page, ref c, "Clic en fixant (secondes, 0 = non)", 0f, 3f, 0.1f, 0.5f, 1f, () => SnepEyeSettings.Current.gazeDwell, v => { SnepEyeSettings.Current.gazeDwell = v; Touch(); }, "0.0");
            SnepEyeVrUi.Label(page, "Etalonne d'abord les yeux (Appareils > Yeux). Les boutons gauche / droit de la telecommande cliquent toujours. Un point vert n'apparait que sur les menus et objets Unity, jamais devant le passthrough.", new Vector2(0f, Next(ref c, 100f, 6f)), new Vector2(CW, 100f), 19, TextAnchor.UpperLeft).horizontalOverflow = HorizontalWrapMode.Wrap;
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Filtre du rayon");
            SliderRow(page, ref c, "Stabilite (plus bas = plus stable)", 0.5f, 8f, () => SnepEyeSettings.Current.remoteMinCutoff, v => { SnepEyeSettings.Current.remoteMinCutoff = v; Touch(); }, "0.0");
            SliderRow(page, ref c, "Reactivite en mouvement", 0f, 1f, () => SnepEyeSettings.Current.remoteBeta, v => { SnepEyeSettings.Current.remoteBeta = v; Touch(); }, "0.00");
            StepRow(page, ref c, "Anticipation (ms)", 0f, 40f, 1f, 5f, 10f, () => SnepEyeSettings.Current.remotePredictMs, v => { SnepEyeSettings.Current.remotePredictMs = v; Touch(); }, "0");
            CloseCard(page, top, ref c);

            Finish(PgRemote, c);
        }

        // ================================================================== SONS (onglet Interface)
        readonly List<Button> soundThemeBtns = new List<Button>();

        void BuildSounds(RectTransform page)
        {
            float c = BeginPage(page, PgSound);
            float top = OpenCard(page, ref c, "Sons de l'interface");
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Activer les sons (clic, ouvrir, fermer, deplacer)", () => SnepEyeSettings.Current.uiSound, v => { SnepEyeSettings.Current.uiSound = v; Touch(); }, 620f);
            StepRow(page, ref c, "Volume des sons (%)", 0f, 100f, 5f, 5f, 5f, () => Mathf.Round(SnepEyeSettings.Current.uiSoundVolume * 100f), v => { SnepEyeSettings.Current.uiSoundVolume = v / 100f; Touch(); }, "0");
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Style des sons");
            float ty = Next(ref c, 46f, 12f);
            for (int i = 0; i < SnepEyeUiSound.ThemeNames.Length; i++)
            {
                int ti = i;
                soundThemeBtns.Add(Btn(page, Col3(i), ty, 208f, SnepEyeUiSound.ThemeNames[i], () => { SnepEyeSettings.Current.uiSoundTheme = ti; Touch(); SnepEyeUiSound.Preview(SnepEyeUiSnd.Open); }, 20, 46f));
            }
            refreshers.Add(() => { for (int i = 0; i < soundThemeBtns.Count; i++) SnepEyeTheme.SetSelected(soundThemeBtns[i], SnepEyeSettings.Current.uiSoundTheme == i); });
            Para(page, ref c, "Doux : sons ronds et discrets. Cristal : plus aigus, comme de petites cloches. Retro : bips de console.", 52f, 19);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Quels sons jouer");
            Toggle(page, 0f, Next(ref c, 48f, 8f), "Boutons et interrupteurs", () => SnepEyeSettings.Current.uiSoundClick, v => { SnepEyeSettings.Current.uiSoundClick = v; Touch(); }, 620f);
            Toggle(page, 0f, Next(ref c, 48f, 8f), "Ouvrir, fermer et reduire une fenetre", () => SnepEyeSettings.Current.uiSoundWindow, v => { SnepEyeSettings.Current.uiSoundWindow = v; Touch(); }, 620f);
            Toggle(page, 0f, Next(ref c, 48f, 8f), "Saisir et poser une fenetre ou un ecran", () => SnepEyeSettings.Current.uiSoundMove, v => { SnepEyeSettings.Current.uiSoundMove = v; Touch(); }, 620f);
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Crans des curseurs", () => SnepEyeSettings.Current.uiSoundSlider, v => { SnepEyeSettings.Current.uiSoundSlider = v; Touch(); }, 620f);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Essayer");
            float ey = Next(ref c, 46f, 12f);
            Btn(page, Col4(0), ey, 156f, "Clic", () => SnepEyeUiSound.Preview(SnepEyeUiSnd.Click), 19, 46f);
            Btn(page, Col4(1), ey, 156f, "Ouvrir", () => SnepEyeUiSound.Preview(SnepEyeUiSnd.Open), 19, 46f);
            Btn(page, Col4(2), ey, 156f, "Fermer", () => SnepEyeUiSound.Preview(SnepEyeUiSnd.Close), 19, 46f);
            Btn(page, Col4(3), ey, 156f, "Poser", () => SnepEyeUiSound.Preview(SnepEyeUiSnd.Drop), 19, 46f);
            CloseCard(page, top, ref c);

            Finish(PgSound, c);
        }

        // ================================================================== PERFORMANCES (onglet Interface)
        void BuildPerf(RectTransform page)
        {
            float c = BeginPage(page, PgPerf);
            // limiter les images par seconde évite que le GPU tourne à fond pour rien
            float top = OpenCard(page, ref c, "Performances (GPU)");
            SnepEyeVrUi.Label(page, "Images par seconde maximum", new Vector2(0f, Next(ref c, 28f, 8f)), new Vector2(CW, 28f), 20, TextAnchor.MiddleLeft);
            float fy = Next(ref c, 46f, 10f);
            for (int i = 0; i < SnepEyePerf.FpsNames.Length; i++)
            {
                int fi = i;
                fpsBtns.Add(Btn(page, -259f + 129.5f * i, fy, 124f, SnepEyePerf.FpsNames[i], () => { SnepEyeSettings.Current.perfFps = fi; Touch(); }, 18, 46f));
            }
            refreshers.Add(() => { for (int i = 0; i < fpsBtns.Count; i++) SnepEyeTheme.SetSelected(fpsBtns[i], SnepEyeSettings.Current.perfFps == i); });
            InfoLine(page, Next(ref c, 28f, 12f), PgPerf, () => SnepEyeLoc.F("Images par seconde actuelles : {0}", SnepEyePerf.Fps));
            SnepEyeVrUi.Label(page, "Lissage des bords (net, sans flou)", new Vector2(0f, Next(ref c, 28f, 8f)), new Vector2(CW, 28f), 20, TextAnchor.MiddleLeft);
            float ay = Next(ref c, 46f, 6f);
            for (int i = 0; i < SnepEyePerf.AaNames.Length; i++)
            {
                int ai = i;
                aaBtns.Add(Btn(page, -259f + 172.67f * i, ay, 166f, SnepEyePerf.AaNames[i], () => { SnepEyeSettings.Current.perfAa = ai; Touch(); }, 18, 46f));
            }
            refreshers.Add(() => { for (int i = 0; i < aaBtns.Count; i++) SnepEyeTheme.SetSelected(aaBtns[i], SnepEyeSettings.Current.perfAa == i); });
            SnepEyeVrUi.Label(page, "MSAA materiel : bords nets, s'applique tout de suite. x4 conseille ; x8 seulement si le GPU suit.", new Vector2(0f, Next(ref c, 44f, 12f)), new Vector2(CW, 44f), 16, TextAnchor.UpperLeft);
            StepRow(page, ref c, "Resolution de l'interface (%, au prochain lancement)", 50f, 100f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.perfRenderScale * 100f), v => { SnepEyeSettings.Current.perfRenderScale = v / 100f; Touch(); }, "0");
            CloseCard(page, top, ref c);

            // ---- mesures du PC : lues seulement tant que cette page est affichee (voir SnepEyeSysInfo)
            top = OpenCard(page, ref c, "Systeme");
            Live(PgPerf, () => { if (curTab == PgPerf) SnepEyeSysInfo.Touch(); });
            if (!SnepEyeSysInfo.Supported)
            {
                Para(page, ref c, "Mesures disponibles sous Windows seulement.", 30, 19);
            }
            else
            {
                InfoLine(page, Next(ref c, 28f, 4f), PgPerf, () =>
                {
                    var m = SnepEyeSysInfo.Current;
                    if (!m.valid) return SnepEyeLoc.T("Mesure en cours...");
                    string t = float.IsNaN(m.cpuTemp) ? SnepEyeLoc.T("temperature indisponible") : SnepEyeLoc.F("{0} C (capteur ACPI)", Mathf.RoundToInt(m.cpuTemp));
                    return SnepEyeLoc.F("Processeur : {0} %   -   {1}", Pct(m.cpuTotal), t);
                });
                float sy = Next(ref c, 64f, 4f);
                var coreBars = SnepEyeSpectrum.Make(page, new Vector2(0f, sy), new Vector2(CW, 64f), Mathf.Max(1, Environment.ProcessorCount));
                Live(PgPerf, () => { var m = SnepEyeSysInfo.Current; if (m.valid && m.cores.Length > 0) coreBars.Set(m.cores); });
                SnepEyeVrUi.Label(page, SnepEyeLoc.T("Une barre = un coeur (thread) du processeur."), new Vector2(0f, Next(ref c, 24f, 10f)), new Vector2(CW, 24f), 16, TextAnchor.MiddleLeft);
                InfoLine(page, Next(ref c, 28f, 4f), PgPerf, () =>
                {
                    var m = SnepEyeSysInfo.Current;
                    if (!m.valid) return "";
                    return SnepEyeLoc.F("Memoire : {0} %   ({1} / {2} Go)", Pct(m.ramPct), m.ramUsedGb.ToString("0.0", CultureInfo.InvariantCulture), m.ramTotalGb.ToString("0.0", CultureInfo.InvariantCulture));
                });
                InfoLine(page, Next(ref c, 28f, 4f), PgPerf, () =>
                {
                    var m = SnepEyeSysInfo.Current;
                    if (!m.valid) return "";
                    if (float.IsNaN(m.gpuLoad) && float.IsNaN(m.gpuTemp)) return SnepEyeLoc.T("Carte graphique : mesure indisponible");
                    string name = string.IsNullOrEmpty(m.gpuName) ? SnepEyeLoc.T("Carte graphique") : m.gpuName;
                    string load = float.IsNaN(m.gpuLoad) ? "-" : Pct(m.gpuLoad) + " %";
                    string temp = float.IsNaN(m.gpuTemp) ? SnepEyeLoc.T("temperature indisponible") : Mathf.RoundToInt(m.gpuTemp) + " C";
                    return name + " : " + load + "   -   " + temp;
                });
                InfoLine(page, Next(ref c, 28f, 4f), PgPerf, () =>
                {
                    var m = SnepEyeSysInfo.Current;
                    if (!m.valid || float.IsNaN(m.vramTotalGb)) return "";
                    return SnepEyeLoc.F("Memoire video : {0} / {1} Go", m.vramUsedGb.ToString("0.0", CultureInfo.InvariantCulture), m.vramTotalGb.ToString("0.0", CultureInfo.InvariantCulture));
                });
                InfoLine(page, Next(ref c, 28f, 12f), PgPerf, () =>
                {
                    var m = SnepEyeSysInfo.Current;
                    if (!m.valid) return "";
                    if (!m.hasBattery) return SnepEyeLoc.T("Batterie : aucune (alimentation secteur)");
                    string pct = float.IsNaN(m.batteryPct) ? "?" : Pct(m.batteryPct);
                    string state;
                    if (m.charging) state = SnepEyeLoc.T("en charge");
                    else if (m.onAc) state = SnepEyeLoc.T("sur secteur");
                    else if (m.batterySeconds >= 0) state = SnepEyeLoc.F("{0} h {1} min restantes", m.batterySeconds / 3600, (m.batterySeconds % 3600) / 60);
                    else state = SnepEyeLoc.T("temps restant inconnu");
                    return SnepEyeLoc.F("Batterie : {0} %   -   {1}", pct, state);
                });
            }
            CloseCard(page, top, ref c);
            Finish(PgPerf, c);
        }

        static string Pct(float v) { return float.IsNaN(v) ? "?" : Mathf.RoundToInt(v * 100f).ToString(CultureInfo.InvariantCulture); }

        static string CamTxt(int state, float fps)
        {
            if (state < 0) return SnepEyeLoc.T("aucune");
            return state == 0 ? SnepEyeLoc.T("arretee") : SnepEyeLoc.F("{0} fps", Mathf.RoundToInt(fps));
        }

        void BuildEyes(RectTransform page)
        {
            var et = dock.eyes;
            float c = BeginPage(page, PgEyes);
            if (et == null)
            {
                SnepEyeVrUi.Label(page, "Eye tracking introuvable", new Vector2(0f, c - 30f), new Vector2(CW, 40f), 24);
                Finish(PgEyes, c - 60f);
                return;
            }
            float top = OpenCard(page, ref c, "Eye tracking");
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Eye tracking actif", () => et.Enabled, v => et.SetEnabled(v), 400f);
            Text l1 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 4f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Text l2 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 4f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Text l3 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 4f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Text l4 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 12f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Live(PgEyes, () =>
            {
                var st = et.Status;
                var g = et.Gaze;
                if (!et.Enabled) l1.text = SnepEyeLoc.T("Desactive : aucune camera, aucun port, aucune charge");
                else if (!et.EngineOnline) l1.text = SnepEyeLoc.T("SnepEyeTracker ne repond pas (coche Eye tracking dans l'application SnepEye)");
                else l1.text = SnepEyeLoc.T("SnepEyeTracker : en ligne") + (st.on ? "" : SnepEyeLoc.T(" (cameras arretees)"));
                bool on = et.Enabled && et.EngineOnline;
                l2.text = on ? SnepEyeLoc.F("Cameras : gauche {0}   droite {1}", CamTxt(st.camL, st.fpsL), CamTxt(st.camR, st.fpsR)) : "";
                l3.text = on ? SnepEyeLoc.F("Etalonnage : {0}   pupille : gauche {1}, droite {2}", SnepEyeLoc.T((st.calL || st.calR) ? "fait" : "a faire"),
                    SnepEyeLoc.T(st.seeL ? "vue" : "non"), SnepEyeLoc.T(st.seeR ? "vue" : "non")) : "";
                if (on && et.Receiving)
                {
                    if (g.valid)
                        l4.text = SnepEyeLoc.F("Regard : {0} deg (horizontal)   {1} deg (vertical)", g.yaw.ToString("+0.0;-0.0;0.0"), g.pitch.ToString("+0.0;-0.0;0.0"))
                            + ((g.blinkL || g.blinkR) ? SnepEyeLoc.T("   clignement") : "")
                            + SnepEyeLoc.F("   paupieres : gauche {0} %, droite {1} %", Mathf.RoundToInt(Mathf.Clamp01(g.openL) * 100f), Mathf.RoundToInt(Mathf.Clamp01(g.openR) * 100f));
                    else
                        l4.text = SnepEyeLoc.T(g.calibrated ? "Regard : oeil non detecte" : "Regard : pas d'etalonnage");
                }
                else l4.text = "";
            });
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Apercu des cameras d'oeil");
            BuildPreviewBox(page, ref c, true);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Etalonnage des yeux");
            float y = Next(ref c, 48f, 12f);
            Btn(page, -164f, y, 320f, "Etalonner (9 points)", () =>
            {
                et.SetEnabled(true);
                if (dock.eyeCal != null) dock.eyeCal.Begin(et);
            }, 22);
            Btn(page, 164f, y, 320f, "Effacer l'etalonnage", () => et.ClearCalibration(), 22);
            y = Next(ref c, 48f, 12f);
            Btn(page, 0f, y, 440f, "Recentrer (regarde droit devant)", () => et.Recenter(), 22);
            Para(page, ref c, "Pendant l'etalonnage, suis la cible des yeux\n(tu peux bouger la tete, pas le casque). Les donnees du regard sont lues par Unity dans\nSnepEyeEyeTracking.Instance.Gaze (pour tes animations).", 100f);
            CloseCard(page, top, ref c);
            Finish(PgEyes, c);
        }


        // ================================================================== APERCU DES CAMERAS (a la demande)
        /// <summary>Cadre d'aperçu 480x180 + bouton « Voir l'aperçu ». Rien ne tourne (ni caméra ni copie d'image) tant que l'aperçu n'est pas demandé.</summary>
        void BuildPreviewBox(RectTransform page, ref float c, bool eyes)
        {
            float y = Next(ref c, 48f, 12f);
            Text bt = ButtonText(page, 0f, y, 440f, "Voir l'apercu", () => TogglePreview(eyes), 22);
            if (eyes) eyePvBtn = bt; else mouthPvBtn = bt;
            float py = Next(ref c, 180f, 12f);
            var bg = SnepEyeVrUi.Rect(page, "ApercuFond", new Vector2(0f, py), new Vector2(480f, 180f));
            var bgi = bg.gameObject.AddComponent<Image>();
            bgi.color = new Color(0.09f, 0.09f, 0.09f, 1f);
            bgi.raycastTarget = false;
            var rawRt = SnepEyeVrUi.Rect(bg, "Apercu", Vector2.zero, new Vector2(480f, 180f));
            var raw = rawRt.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.enabled = false;
            // l'image partagee par SnepEyeTracker a ses lignes de HAUT en BAS (comme dans l'exe) ; une Texture2D de Unity commence par le BAS : sans ce retournement
            // l'apercu des yeux / de la bouche apparaissait a l'envers dans Unity alors qu'il est a l'endroit dans l'exe
            raw.uvRect = new Rect(0f, 1f, 1f, -1f);
            Text msg = SnepEyeVrUi.Label(bg, "", Vector2.zero, new Vector2(460f, 60f), 20);
            msg.horizontalOverflow = HorizontalWrapMode.Wrap;
            if (eyes) { eyePvImg = raw; eyePvMsg = msg; } else { mouthPvImg = raw; mouthPvMsg = msg; }
            UpdatePreviewUi();
        }

        void TogglePreview(bool eyes)
        {
            if (eyes) SetPreview(true, !eyePvOn);
            else SetPreview(false, !mouthPvOn);
        }

        /// <summary>Démarre / arrête l'aperçu. S'il faut pour cela activer le suivi, il est réactivé... puis désactivé avec l'aperçu (rien ne reste allumé).</summary>
        void SetPreview(bool eyes, bool on)
        {
            if (eyes)
            {
                if (on == eyePvOn) return;
                eyePvOn = on;
                var et = dock.eyes;
                if (on && et != null && !et.Enabled) { et.SetEnabled(true, false); eyePvAuto = true; }
                else if (!on && eyePvAuto && et != null) { et.SetEnabled(false, false); eyePvAuto = false; }
            }
            else
            {
                if (on == mouthPvOn) return;
                mouthPvOn = on;
                var mt = dock.mouth;
                if (on && mt != null && !mt.Enabled) { mt.SetEnabled(true, false); mouthPvAuto = true; }
                else if (!on && mouthPvAuto && mt != null) { mt.SetEnabled(false, false); mouthPvAuto = false; }
            }
            UpdatePreviewUi();
        }

        void UpdatePreviewUi()
        {
            if (eyePvBtn != null) eyePvBtn.text = SnepEyeLoc.T(eyePvOn ? "Arreter l'apercu" : "Voir l'apercu");
            if (mouthPvBtn != null) mouthPvBtn.text = SnepEyeLoc.T(mouthPvOn ? "Arreter l'apercu" : "Voir l'apercu");
        }

        /// <summary>Appelé à chaque image par Tick() : n'envoie et ne copie rien tant qu'aucun aperçu n'est affiché.</summary>
        void PumpPreview()
        {
            PumpMouthScreensPreview();
            // l'aperçu s'arrête dès qu'on quitte sa page (ou que le menu se ferme : Tick n'est plus appelé et SnepEyeTracker coupe seul au bout de 3 s)
            if (eyePvOn && curTab != PgEyes) SetPreview(true, false);
            if (mouthPvOn && curTab != PgMouth) SetPreview(false, false);
            int src = eyePvOn ? SnepEyeCameraPreview.Eyes : mouthPvOn ? SnepEyeCameraPreview.Mouth : 0;
            camPreview.Pump(src);
            if (src == 0)
            {
                if (camPreview.Texture != null) camPreview.Stop();   // libère la texture
                if (eyePvImg != null) eyePvImg.enabled = false;
                if (mouthPvImg != null) mouthPvImg.enabled = false;
                if (eyePvMsg != null) eyePvMsg.text = SnepEyeLoc.T("Apercu desactive");
                if (mouthPvMsg != null) mouthPvMsg.text = SnepEyeLoc.T("Apercu desactive");
                return;
            }
            bool has = camPreview.HasFrame;
            var img = src == SnepEyeCameraPreview.Eyes ? eyePvImg : mouthPvImg;
            var msg = src == SnepEyeCameraPreview.Eyes ? eyePvMsg : mouthPvMsg;
            if (img != null)
            {
                if (img.texture != camPreview.Texture) img.texture = camPreview.Texture;
                img.enabled = has;
            }
            if (msg != null) msg.text = has ? "" : SnepEyeLoc.T("En attente de la camera...");
        }

        // ================================================================== BOUCHE
        RawImage mdPvFull, mdPvA, mdPvB;

        void BuildMouth(RectTransform page)
        {
            var mt = dock.mouth;
            var md = dock.mouthDisplay;
            float c = BeginPage(page, PgMouth);
            if (mt == null)
            {
                SnepEyeVrUi.Label(page, "Mouth tracking introuvable", new Vector2(0f, c - 30f), new Vector2(CW, 40f), 24);
                Finish(PgMouth, c - 60f);
                return;
            }
            float top = OpenCard(page, ref c, "Mouth tracking");
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Mouth tracking actif", () => mt.Enabled, v => mt.SetEnabled(v), 400f);
            Text l1 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 4f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Text l2 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 4f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Text l3 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 4f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Text l4 = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 12f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Live(PgMouth, () =>
            {
                var st = mt.Status;
                var m = mt.Mouth;
                if (!mt.Enabled) l1.text = SnepEyeLoc.T("Desactive : aucune camera, aucun port, aucune charge");
                else if (!mt.EngineOnline) l1.text = SnepEyeLoc.T("SnepEyeTracker ne repond pas (coche Mouth tracking dans l'application SnepEye)");
                else l1.text = SnepEyeLoc.T("SnepEyeTracker : en ligne") + (st.on ? "" : SnepEyeLoc.T(" (camera arretee)"));
                bool on = mt.Enabled && mt.EngineOnline;
                l2.text = on ? SnepEyeLoc.F("Camera : {0}   Etalonnage : {1}", CamTxt(st.cam, st.fps), SnepEyeLoc.T(st.calibrated ? "fait" : "a faire")) : "";
                l3.text = on ? SnepEyeLoc.T(st.ml ? "Methode : modele IA (45 parametres)" : st.faceAvailable ? (st.faceModel ? "Methode : visage appris (rig de 54 parametres)" : "Methode : visage a apprendre (carte ci-dessous)") : "Methode : detection classique (pas de babble_model.onnx)") : "";
                if (on && mt.Receiving)
                    l4.text = m.valid ? SnepEyeLoc.F("Ouverture {0}   largeur {1}   cote {2}", m.jawOpen.ToString("0.00"), m.wide.ToString("+0.00;-0.00;0.00"), m.side.ToString("+0.00;-0.00;0.00"))
                                      : SnepEyeLoc.T("Pas d'etalonnage");
                else l4.text = "";
            });
            CloseCard(page, top, ref c);

            BuildFaceLearning(page, ref c, mt);
            BuildRigView(page, ref c, mt);

            top = OpenCard(page, ref c, "Apercu de la camera de bouche");
            BuildPreviewBox(page, ref c, false);
            CloseCard(page, top, ref c);

            if (md != null) BuildMouthScreens(page, ref c, md);

            top = OpenCard(page, ref c, "Ancien etalonnage (sans apprentissage du visage)");
            float y = Next(ref c, 48f, 12f);
            Text tNeutral = ButtonText(page, -164f, y, 320f, "1 - Bouche neutre", () => mt.Calibrate("neutral"), 22);
            Text tOpen = ButtonText(page, 164f, y, 320f, "2 - Grande ouverture", () => mt.Calibrate(mt.Status.ml ? "range" : "open"), 22);
            y = Next(ref c, 48f, 12f);
            Button bWide = Btn(page, -164f, y, 320f, "3 - Sourire large", () => mt.Calibrate("wide"), 22);
            Button bNarrow = Btn(page, 164f, y, 320f, "4 - Bouche serree", () => mt.Calibrate("narrow"), 22);
            y = Next(ref c, 48f, 12f);
            Button bClearOld0 = Btn(page, 0f, y, 440f, "Effacer l'etalonnage", () => mt.ClearCalibration(), 22);
            Text help = Para(page, ref c, "", 120f);
            Button bClearOld = bClearOld0;
            Live(PgMouth, () =>
            {
                var stl = mt.Status;
                bool ml = stl.ml;
                bool learned = stl.faceAvailable;   // l'apprentissage du visage remplace tout cet ancien étalonnage
                tNeutral.transform.parent.gameObject.SetActive(!learned);
                tOpen.transform.parent.gameObject.SetActive(!learned);
                bWide.gameObject.SetActive(!ml && !learned);
                bNarrow.gameObject.SetActive(!ml && !learned);
                if (bClearOld != null) bClearOld.gameObject.SetActive(!learned);
                if (learned) { help.text = SnepEyeLoc.T("Inutile ici : le suivi du visage appris (carte du haut) donne un vrai rig continu, sans cet etalonnage."); return; }
                tNeutral.text = SnepEyeLoc.T(ml ? "1 - Visage neutre" : "1 - Bouche neutre");
                tOpen.text = SnepEyeLoc.T(ml ? "2 - Toutes les expressions (8 s)" : "2 - Grande ouverture");
                help.text = SnepEyeLoc.T(ml
                    ? "Etape 1 : visage detendu, bouche fermee. Etape 2 : pendant 8 s, fais toutes\nles expressions (grande ouverture, sourire, moue, langue, joues...).\nLes 45 parametres sont lus dans SnepEyeMouthTracking.Instance.GetShapes()."
                    : "Clique sur une etape puis prends l'expression tout de suite et garde-la\n1,5 s. Les etapes 1 et 2 suffisent pour l'ouverture ; 3 et 4 reglent la\nlargeur. Les valeurs sont lues dans SnepEyeMouthTracking.Instance.Mouth.");
            });
            CloseCard(page, top, ref c);

            Finish(PgMouth, c);
        }

        /// <summary>Carte « Apprentissage du visage » : la séance guidée de SnepEyeTracker (≈ 2 min 40), pilotable depuis le casque, avec la consigne en cours.</summary>
        void BuildFaceLearning(RectTransform page, ref float c, SnepEyeMouthTracking mt)
        {
            float top = OpenCard(page, ref c, "Apprentissage du visage (rig)");
            Text info = Para(page, ref c, "", 120f, 20);
            float y = Next(ref c, 48f, 12f);
            Button bLearn = Btn(page, -164f, y, 320f, "Apprendre le visage (2 min 40)", () => mt.StartFaceSession(), 19);
            Button bCancel = Btn(page, 164f, y, 320f, "Annuler la seance", () => mt.CancelFaceSession(), 22);
            y = Next(ref c, 48f, 12f);
            Button bNeutral = Btn(page, -164f, y, 320f, "Refaire le visage neutre", () => mt.FaceNeutral(), 21);
            Button bClear = Btn(page, 164f, y, 320f, "Effacer l'apprentissage", () => mt.ClearFaceModel(), 21);
            Para(page, ref c, "Mets le casque, clique Apprendre : SnepEyeTracker dit chaque consigne a voix haute (sourire, joues, langue, nez...) et fait un bip quand il faut tenir l'expression. A refaire si le casque change de tete.", 100f, 18);
            Live(PgMouth, () =>
            {
                var st = mt.Status;
                bool on = mt.Enabled && mt.EngineOnline;
                bool can = on && st.faceAvailable;
                bLearn.interactable = can && !st.faceSession;
                bNeutral.interactable = can && !st.faceSession;
                bCancel.interactable = can && st.faceSession;
                bClear.interactable = can && !st.faceSession;
                string res = "";
                if (!string.IsNullOrEmpty(st.faceResult))
                {
                    if (st.faceResult.StartsWith("ok", StringComparison.Ordinal)) res = "\n" + SnepEyeLoc.T("Derniere seance : terminee.");
                    else if (st.faceResult.StartsWith("fail", StringComparison.Ordinal)) res = "\n" + SnepEyeLoc.T("Derniere seance : echec") + " (" + st.faceResult.Substring(4).Trim() + ")";
                }
                if (!mt.Enabled) info.text = SnepEyeLoc.T("Active d'abord le mouth tracking (carte du haut).");
                else if (!mt.EngineOnline) info.text = SnepEyeLoc.T("SnepEyeTracker ne repond pas (coche Mouth tracking dans l'application SnepEye)");
                else if (!st.faceAvailable) info.text = SnepEyeLoc.T("L'apprentissage du visage n'est pas propose ici (modele Babble present, ou face=off dans snepeye_mouth.txt).");
                else if (st.faceSession) info.text = SnepEyeLoc.F("Consigne {0}/{1} :", st.faceIndex, st.faceTotal) + "\n" + st.faceText;
                else info.text = SnepEyeLoc.T(st.faceModel ? "Visage appris : le rig (54 parametres) est actif." : "Pas encore appris : lance l'apprentissage (environ 2 min 40).") + res;
            });
            CloseCard(page, top, ref c);
        }

        /// <summary>Carte « Rig du visage en direct » : les paramètres les plus actifs, avec une barre continue de 0 à 1 (c'est ce que reçoivent SnepEyeFaceRig et les écrans du costume).</summary>
        void BuildRigView(RectTransform page, ref float c, SnepEyeMouthTracking mt)
        {
            const int Rows = 12, Total = SnepEyeMouthShapes.Count + SnepEyeMouthShapes.ExtraCount;
            float top = OpenCard(page, ref c, "Rig du visage en direct");
            Text hdr = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 6f)), new Vector2(CW, 30f), 19, TextAnchor.MiddleLeft);
            var names = new Text[Rows];
            var vals = new Text[Rows];
            var fills = new Image[Rows];
            var fillRt = new RectTransform[Rows];
            const float barW = 300f;
            for (int k = 0; k < Rows; k++)
            {
                float yy = Next(ref c, 30f, 4f);
                names[k] = SnepEyeVrUi.Label(page, "", new Vector2(-190f, yy), new Vector2(240f, 28f), 19, TextAnchor.MiddleLeft);
                var bg = SnepEyeVrUi.Rect(page, "RigBarre", new Vector2(90f, yy), new Vector2(barW, 16f));
                var bgi = bg.gameObject.AddComponent<Image>();
                bgi.color = new Color(0.12f, 0.12f, 0.12f, 1f);
                bgi.raycastTarget = false;
                var f = SnepEyeVrUi.Rect(bg, "RigRempli", Vector2.zero, new Vector2(0f, 16f));
                f.anchorMin = new Vector2(0f, 0.5f); f.anchorMax = new Vector2(0f, 0.5f); f.pivot = new Vector2(0f, 0.5f);
                f.anchoredPosition = new Vector2(0f, 0f);
                var fi = f.gameObject.AddComponent<Image>();
                fi.raycastTarget = false;
                fills[k] = fi; fillRt[k] = f;
                vals[k] = SnepEyeVrUi.Label(page, "", new Vector2(285f, yy), new Vector2(80f, 28f), 18, TextAnchor.MiddleRight);
            }
            Para(page, ref c, "Un vrai rig continu : chaque valeur suit l'amplitude de ton visage. Pour animer un personnage, pose le composant SnepEyeFaceRig sur son SkinnedMeshRenderer (blendshapes ARKit / VRChat).", 80f, 18);
            var rig = new float[Total];
            var order = new int[Total];
            Live(PgMouth, () =>
            {
                bool got = mt.Enabled && mt.GetRig(rig);
                hdr.text = got ? SnepEyeLoc.F("{0} parametres, les {1} plus actifs", Total, Rows) : SnepEyeLoc.T("Aucune mesure pour l'instant");
                for (int i = 0; i < Total; i++) order[i] = i;
                for (int k = 0; k < Rows; k++)
                {
                    int best = k;
                    if (got) for (int i = k + 1; i < Total; i++) if (rig[order[i]] > rig[order[best]]) { best = i; }
                    int tmp = order[k]; order[k] = order[best]; order[best] = tmp;
                    float v = got ? rig[order[k]] : 0f;
                    bool show = v >= 0.02f;
                    names[k].text = show ? SnepEyeFaceRig.ParamName(order[k]) : "";
                    vals[k].text = show ? v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "";
                    fillRt[k].sizeDelta = new Vector2(barW * Mathf.Clamp01(show ? v : 0f), 16f);
                    fills[k].color = SnepEyeVrUi.Accent;
                }
            });
            CloseCard(page, top, ref c);
        }

        /// <summary>Cartes « Ecrans du costume » et « Apercu de la bouche » : la bouche suivie, dessinée sur les écrans du costume.</summary>
        void BuildMouthScreens(RectTransform page, ref float c, SnepEyeMouthDisplay md)
        {
            var cfg = md.Config;
            Action<Action> mod = a => { a(); md.Touch(); RefreshAll(); };
            float top = OpenCard(page, ref c, "Ecrans du costume");
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Afficher la bouche sur les ecrans du costume", () => md.Enabled, v => { md.SetEnabled(v); RefreshAll(); }, 640f);
            Text info = SnepEyeVrUi.Label(page, "", new Vector2(0f, Next(ref c, 30f, 12f)), new Vector2(CW, 30f), 20, TextAnchor.MiddleLeft);
            Live(PgMouth, () =>
            {
                string miss = md.Describe();
                info.text = !md.Enabled ? SnepEyeLoc.T("Les ecrans du costume sont des moniteurs : branche-les avant de lancer l'application") : miss;
            });

            float y = Next(ref c, 48f, 12f);
            Button bFace = Btn(page, -164f, y, 320f, "Face : 1 ecran", () => mod(() => cfg.layout = 0), 22);
            Button bSide = Btn(page, 164f, y, 320f, "Cotes : 2 ecrans", () => mod(() => cfg.layout = 1), 22);
            refreshers.Add(() => { SnepEyeTheme.SetSelected(bFace, cfg.layout == 0); SnepEyeTheme.SetSelected(bSide, cfg.layout == 1); });

            SnepEyeVrUi.Label(page, "Forme du costume", new Vector2(0f, Next(ref c, 28f, 6f)), new Vector2(CW, 28f), 20, TextAnchor.MiddleLeft);
            y = Next(ref c, 48f, 12f);
            for (int k = 0; k < SnepEyeMouthDisplay.PresetNames.Length; k++)
            {
                int kk = k;
                Btn(page, Col3(k), y, 208f, SnepEyeMouthDisplay.PresetNames[k], () => { md.ApplyPreset(kk); RefreshAll(); }, 17);
            }
            SliderRow(page, ref c, "Taille de la bouche", 0.3f, 1.6f, () => cfg.size, v => { cfg.size = v; md.Touch(); }, "0.00");
            SliderRow(page, ref c, "Etirement horizontal (museau long)", 0.5f, 3f, () => cfg.stretch, v => { cfg.stretch = v; md.Touch(); }, "0.00");
            SliderRow(page, ref c, "Courbure", -1f, 1f, () => cfg.curve, v => { cfg.curve = v; md.Touch(); }, "0.00");
            SliderRow(page, ref c, "Ouverture en coin (machoire)", 0f, 1f, () => cfg.hinge, v => { cfg.hinge = v; md.Touch(); }, "0.00");
            SliderRow(page, ref c, "Epaisseur des levres", 0f, 1f, () => cfg.thick, v => { cfg.thick = v; md.Touch(); }, "0.00");
            SliderRow(page, ref c, "Decalage horizontal", -1f, 1f, () => cfg.offsetX, v => { cfg.offsetX = v; md.Touch(); }, "0.00");
            SliderRow(page, ref c, "Decalage vertical", -1f, 1f, () => cfg.offsetY, v => { cfg.offsetY = v; md.Touch(); }, "0.00");

            y = Next(ref c, 48f, 12f);
            Button bDraw = Btn(page, -164f, y, 320f, "Dessin (remplie)", () => mod(() => cfg.style = 0), 22);
            Button bLine = Btn(page, 164f, y, 320f, "Trait (contour)", () => mod(() => cfg.style = 1), 22);
            refreshers.Add(() => { SnepEyeTheme.SetSelected(bDraw, cfg.style == 0); SnepEyeTheme.SetSelected(bLine, cfg.style == 1); });
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Dents", () => cfg.teeth, v => { cfg.teeth = v; md.Touch(); }, 400f);
            y = Next(ref c, 48f, 12f);
            Text tPal = ButtonText(page, 0f, y, 440f, "", () => mod(() => cfg.palette = (cfg.palette + 1) % SnepEyeMouthDisplay.Palettes.Length), 22);

            y = Next(ref c, 48f, 12f);
            Text tA = ButtonText(page, -164f, y, 320f, "", () => mod(() => cfg.displayA = (cfg.displayA + 1) % 8), 22);
            Text tB = ButtonText(page, 164f, y, 320f, "", () => mod(() => cfg.displayB = (cfg.displayB + 1) % 8), 22);
            y = Next(ref c, 48f, 12f);
            Text tRA = ButtonText(page, -164f, y, 320f, "", () => mod(() => cfg.rotA = (cfg.rotA + 1) % 4), 22);
            Text tRB = ButtonText(page, 164f, y, 320f, "", () => mod(() => cfg.rotB = (cfg.rotB + 1) % 4), 22);
            y = Next(ref c, 48f, 12f);
            Toggle(page, -164f, y, "Miroir ecran A", () => cfg.flipA, v => { cfg.flipA = v; md.Touch(); }, 320f);
            Toggle(page, 164f, y, "Miroir ecran B", () => cfg.flipB, v => { cfg.flipB = v; md.Touch(); }, 320f);
            Live(PgMouth, () =>
            {
                tPal.text = SnepEyeLoc.F("Couleurs : {0}", SnepEyeLoc.T(SnepEyeMouthDisplay.Palettes[cfg.palette].name));
                tA.text = SnepEyeLoc.F(cfg.layout == 0 ? "Ecran : {0}" : "Ecran A (cote gauche) : {0}", cfg.displayA);
                tB.text = SnepEyeLoc.F("Ecran B (cote droit) : {0}", cfg.displayB);
                tB.transform.parent.gameObject.SetActive(cfg.layout == 1);
                tRA.text = SnepEyeLoc.F("Rotation A : {0} deg", cfg.rotA * 90);
                tRB.text = SnepEyeLoc.F("Rotation B : {0} deg", cfg.rotB * 90);
                tRB.transform.parent.gameObject.SetActive(cfg.layout == 1);
            });
            Para(page, ref c, "Ecran 0 = ecran principal (celui du casque) : choisis les numeros des ecrans du costume, comme dans les parametres d'affichage de Windows.\nEn mode Cotes, l'ecran A montre la moitie gauche de la bouche, l'ecran B la moitie droite.", 100f);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Apercu de la bouche");
            float py = Next(ref c, 180f, 12f);
            var bg = SnepEyeVrUi.Rect(page, "ApercuBouche", new Vector2(0f, py), new Vector2(480f, 180f));
            var bgi = bg.gameObject.AddComponent<Image>();
            bgi.color = new Color(0.09f, 0.09f, 0.09f, 1f);
            bgi.raycastTarget = false;
            mdPvFull = MakeRaw(bg, "Plein", 0f, 480f);
            mdPvA = MakeRaw(bg, "A", -121f, 238f);
            mdPvB = MakeRaw(bg, "B", 121f, 238f);
            Para(page, ref c, "L'apercu n'existe que tant que cette page est ouverte : la bouche est dessinee avec les memes reglages que sur les ecrans du costume.", 56f);
            CloseCard(page, top, ref c);
        }

        static RawImage MakeRaw(RectTransform parent, string name, float x, float w)
        {
            var rt = SnepEyeVrUi.Rect(parent, name, new Vector2(x, 0f), new Vector2(w, 180f));
            var r = rt.gameObject.AddComponent<RawImage>();
            r.raycastTarget = false;
            r.enabled = false;
            return r;
        }

        /// <summary>Apercu des ecrans du costume : seulement tant que la page Bouche est visible (sinon aucune camera, aucun maillage).</summary>
        void PumpMouthScreensPreview()
        {
            var md = dock.mouthDisplay;
            if (md == null || mdPvFull == null) return;
            if (curTab != PgMouth) { mdPvFull.enabled = mdPvA.enabled = mdPvB.enabled = false; return; }
            md.RequestPreview();
            bool sides = md.Config.layout == 1;
            Texture a = md.PreviewA, b = md.PreviewB;
            mdPvFull.texture = sides ? null : a;
            mdPvFull.enabled = !sides && a != null;
            mdPvA.texture = sides ? a : null;
            mdPvA.enabled = sides && a != null;
            mdPvB.texture = sides ? b : null;
            mdPvB.enabled = sides && b != null;
        }

        // ================================================================== STYLE
        static SnepEyeStyle CurStyle(SnepEyeElem e) { return SnepEyeSettings.StyleFor(e); }

        Color GetC(int slot)
        {
            var s = CurStyle(selElem);
            switch (slot)
            {
                case 0: return s.bg;
                case 1: return s.button;
                case 2: return s.accent;
                default: return s.text;
            }
        }

        void SetC(int slot, Color c)
        {
            c.a = 1f;
            var s = CurStyle(selElem);
            switch (slot)
            {
                case 0: s.bg = c; break;
                case 1: s.button = c; break;
                case 2: s.accent = c; break;
                default: s.text = c; break;
            }
            Touch();
        }

        /// <summary>Garde teinte / saturation / luminosité stables pendant qu'on glisse un curseur (le gris perd sa teinte sinon).</summary>
        void SyncHsv()
        {
            Color c = GetC(colorSlot);
            Color back = Color.HSVToRGB(hue, sat, val);
            if (Mathf.Abs(back.r - c.r) > 0.006f || Mathf.Abs(back.g - c.g) > 0.006f || Mathf.Abs(back.b - c.b) > 0.006f)
            {
                float h, s, v;
                Color.RGBToHSV(c, out h, out s, out v);
                if (s > 0.01f && v > 0.01f) hue = h;
                sat = s;
                val = v;
            }
        }

        void SetHsv()
        {
            SetC(colorSlot, Color.HSVToRGB(Mathf.Clamp01(hue), Mathf.Clamp01(sat), Mathf.Clamp01(val)));
        }

        Sec NewSec(RectTransform page, string name, int sub, Func<bool> vis)
        {
            var s = new Sec { rt = NewBox(page, name), sub = sub, vis = vis };
            secs.Add(s);
            return s;
        }

        void SelectSub(int k)
        {
            styleSub = k;
            if (k == 1) SnepEyeTheme.RescanPictures();
            scrolls[PgStyle].SetOffset(0f);
            RefreshAll();
        }

        /// <summary>
        /// Onglet Style, du plus général au plus fin : 1) catégorie (Couleurs, Forme, Fenetres, Clavier) tout en haut ; 2) pour Couleurs et Forme
        /// seulement, à quoi ça s'applique (Tout ou un élément) ; 3) les cadres de réglages. Les groupes sont empilés par LayoutStyle.
        /// </summary>
        void BuildStyle(RectTransform page)
        {
            string[] cats = { "Couleurs", "Forme", "Fenetres", "Clavier" };
            for (int i = 0; i < cats.Length; i++)
            {
                int k = i;
                var sb = Btn(page, Col4(i), Start - 23f, 156f, cats[i], () => SelectSub(k), 22, 46f);
                subButtons.Add(sb);
                styleDots.Add(Dot(sb.transform, new Vector2(60f, 15f)));
            }

            // ---- à quoi ça s'applique (Couleurs et Forme)
            scopeSec = new Sec { rt = NewBox(page, "Cible"), sub = -1 };
            {
                var b = scopeSec.rt;
                float c = 0f;
                float top = OpenCard(b, ref c, "Appliquer a");
                float y = Next(ref c, 44f, 10f);
                for (int i = 0; i < Elems.Length; i++)
                {
                    int idx = i;
                    elemButtons.Add(Btn(b, Col6(i), y, 102f, ElemNames[i], () => { selElem = Elems[idx]; RefreshAll(); }, 19, 44f));
                }
                y = Next(ref c, 48f, 10f);
                scopeLbl = SnepEyeVrUi.Label(b, "", new Vector2(0f, y), new Vector2(CW, 30f), 19, TextAnchor.MiddleLeft);
                separateBox = NewBox(b, "Separe");
                Toggle(separateBox, 0f, y, "Style a part pour cet element", () =>
                {
                    var es = SnepEyeSettings.ElemOf(selElem);
                    return es != null && es.separate;
                }, v =>
                {
                    var es = SnepEyeSettings.ElemOf(selElem);
                    if (es == null) return;
                    if (v && !es.separate) { es.style = SnepEyeSettings.Current.global.Clone(); es.separate = true; }
                    else if (!v) es.separate = false;
                    Touch();
                }, 470f);
                CloseCard(b, top, ref c);
                scopeSec.h = -c;
            }

            BuildColorSecs(page);
            BuildFormSecs(page);
            BuildWindowSecs(page);
            BuildKeyboardSecs(page);
            refreshers.Add(RefreshStyleUi);
            styleBuilt = true;
        }

        // ---- Couleurs : d'abord les palettes toutes faites (le plus simple), puis la personnalisation fine en dessous
        void BuildColorSecs(RectTransform page)
        {
            var sp = NewSec(page, "Palettes", 0, null);
            {
                float c = 0f;
                float top = OpenCard(sp.rt, ref c, null);
                float hy = Next(ref c, 40f, 6f);
                Heading(sp.rt, hy, "Palettes");
                Btn(sp.rt, 204f, hy, 240f, "Palette aleatoire", RandomPalette, 19, 40f);
                float ly = Next(ref c, 30f, 10f);
                palCurLbl = SnepEyeVrUi.Label(sp.rt, "", new Vector2(0f, ly), new Vector2(CW, 28f), 20, TextAnchor.MiddleLeft).MakeAccent();
                float y = 0f;
                for (int i = 0; i < PalNames.Length; i++)
                {
                    int pi = i;
                    if (i % 3 == 0) y = Next(ref c, 64f, 10f);
                    float x = Col3(i % 3);
                    var b = Btn(sp.rt, x, y, 208f, PalNames[i], () => ApplyPalette(pi), 20, 64f);
                    palBtns.Add(b);
                    // nom en haut à gauche, bande des 4 couleurs (fond, boutons, accent, texte) dessous : jamais l'un sur l'autre
                    var lbl = b.GetComponentInChildren<Text>();
                    SnepEyeVrUi.PlaceLabel(lbl, new Vector2(0f, 14f), new Vector2(176f, 28f), TextAnchor.MiddleLeft);
                    for (int k = 0; k < 4; k++)
                    {
                        var sw = SnepEyeVrUi.Rect(b.transform, "Couleur" + k, new Vector2(-67.5f + 45f * k, -17f), new Vector2(40f, 14f));
                        var si = sw.gameObject.AddComponent<Image>();
                        si.color = Hex(PalCols[i, k]);
                        si.raycastTarget = false;
                        SnepEyeTheme.SetRounded(si, 5);
                    }
                }
                CloseCard(sp.rt, top, ref c);
                sp.h = -c;
            }

            // ---- Mes styles : juste sous les palettes ; créer, nommer, réappliquer, supprimer
            customSec = NewSec(page, "MesStyles", 0, null);
            RebuildCustomSec();

            var cs = NewSec(page, "Personnaliser", 0, null);
            {
                float c = 0f;
                float top = OpenCard(cs.rt, ref c, "Personnaliser");
                float y = Next(ref c, 46f, 14f);
                string[] chipNames = { "Fond", "Boutons", "Accent", "Texte" };
                for (int i = 0; i < 4; i++)
                {
                    int slot = i;
                    var b = Btn(cs.rt, Col4(i), y, 156f, chipNames[i], () => { colorSlot = slot; RefreshAll(); }, 19, 46f);
                    var sw = new GameObject("Echantillon", typeof(RectTransform));
                    sw.transform.SetParent(b.transform, false);
                    var srt = (RectTransform)sw.transform;
                    srt.anchoredPosition = new Vector2(-52f, 0f);
                    srt.sizeDelta = new Vector2(26f, 26f);
                    var img = sw.AddComponent<Image>();
                    img.raycastTarget = false;
                    chipButtons.Add(b);
                    chipSwatches.Add(img);
                    // le texte se place à droite de l'échantillon, dans une zone de taille connue (jamais de largeur négative)
                    SnepEyeVrUi.PlaceLabel(b.GetComponentInChildren<Text>(), new Vector2(18f, 0f), new Vector2(104f, 40f), TextAnchor.MiddleCenter);
                }
                refreshers.Add(SyncHsv);
                BuildColorPicker(cs.rt, c);   // le sélecteur commence juste sous la rangée de choix
                c -= 312f;                    // hauteur du sélecteur (anneau de 300 px) + espace
                CloseCard(cs.rt, top, ref c);
                cs.h = -c;
            }
        }

        // ---- Forme : un cadre par réglage (selon l'élément choisi)
        void BuildFormSecs(RectTransform page)
        {
            var so = NewSec(page, "Opacite", 1, null);
            {
                float c = 0f;
                float top = OpenCard(so.rt, ref c, null);
                SliderRow(so.rt, ref c, "Opacite des fonds", 0.15f, 1f, () => CurStyle(selElem).alpha, v => { CurStyle(selElem).alpha = v; Touch(); }, "0.00");
                CloseCard(so.rt, top, ref c);
                so.h = -c;
            }
            var sh = NewSec(page, "Arrondi", 1, () => selElem != SnepEyeElem.Laser);
            {
                float c = 0f;
                float top = OpenCard(sh.rt, ref c, null);
                SliderRow(sh.rt, ref c, "Coins arrondis", 0f, 40f, () => CurStyle(selElem).corner, v => { CurStyle(selElem).corner = Mathf.RoundToInt(v); Touch(); }, "0");
                CloseCard(sh.rt, top, ref c);
                sh.h = -c;
            }
            Func<bool> texElem = () => selElem == SnepEyeElem.Global || selElem == SnepEyeElem.Dock || selElem == SnepEyeElem.Menus;
            var st = NewSec(page, "Texture", 1, texElem);
            {
                float c = 0f;
                float top = OpenCard(st.rt, ref c, "Image de fond");
                float y = Next(ref c, 48f, 10f);
                Btn(st.rt, -289f, y, 70f, "<", () => CycleTexture(-1));
                Btn(st.rt, 289f, y, 70f, ">", () => CycleTexture(1));
                texNameLbl = SnepEyeVrUi.Label(st.rt, "", new Vector2(0f, y), new Vector2(440f, 40f), 24);
                y = Next(ref c, 48f, 12f);
                Btn(st.rt, -164f, y, 320f, "Ouvrir le dossier d'images", () => SnepEyeTheme.OpenPicturesFolder(), 20);
                Btn(st.rt, 164f, y, 320f, "Actualiser la liste", () => { SnepEyeTheme.RescanPictures(); Touch(); }, 20);
                CloseCard(st.rt, top, ref c);
                st.h = -c;
            }
            Func<bool> hasTex = () => texElem() && !string.IsNullOrEmpty(CurStyle(selElem).texture);
            var sm = NewSec(page, "TexReglages", 1, hasTex);
            {
                float c = 0f;
                float top = OpenCard(sm.rt, ref c, null);
                SliderRow(sm.rt, ref c, "Opacite de l'image", 0.02f, 1f, () => CurStyle(selElem).texAlpha, v => { CurStyle(selElem).texAlpha = v; Touch(); }, "0.00");
                float y = 0f;
                for (int i = 0; i < TexModeOrder.Length; i++)
                {
                    int mode = TexModeOrder[i];
                    if (i % 3 == 0) y = Next(ref c, 48f, 10f);
                    texModeBtns.Add(Btn(sm.rt, Col3(i % 3), y, 208f, TexModeNames[i], () => { CurStyle(selElem).texMode = mode; Touch(); }, 20));
                }
                CloseCard(sm.rt, top, ref c);
                sm.h = -c;
            }
            var ss = NewSec(page, "TexEchelle", 1, () => hasTex() && CurStyle(selElem).texMode >= 1 && CurStyle(selElem).texMode <= 3);
            {
                float c = 0f;
                float top = OpenCard(ss.rt, ref c, null);
                SliderRow(ss.rt, ref c, "Echelle de l'image", 0.25f, 4f, () => CurStyle(selElem).texScale, v => { CurStyle(selElem).texScale = v; Touch(); }, "0.00");
                CloseCard(ss.rt, top, ref c);
                ss.h = -c;
            }
            var sl = NewSec(page, "Rayon", 1, () => selElem == SnepEyeElem.Laser);
            {
                float c = 0f;
                float top = OpenCard(sl.rt, ref c, null);
                SliderRow(sl.rt, ref c, "Epaisseur du rayon (mm)", 1f, 15f, () => CurStyle(SnepEyeElem.Laser).lineWidth * 1000f, v => { CurStyle(SnepEyeElem.Laser).lineWidth = v / 1000f; Touch(); }, "0.0");
                CloseCard(sl.rt, top, ref c);
                sl.h = -c;
            }
        }

        // ---- Fenetres : boutons reduire / fermer de tous les ecrans et menus
        void BuildWindowSecs(RectTransform page)
        {
            var a = NewSec(page, "FenStyle", 2, null);
            {
                float c = 0f;
                float top = OpenCard(a.rt, ref c, "Style des boutons de fenetre");
                float y = Next(ref c, 48f, 12f);
                chromeStyleButtons.Add(Btn(a.rt, -216f, y, 208f, "Windows", () => { SnepEyeSettings.Current.chromeStyle = 0; Touch(); }, 24));
                chromeStyleButtons.Add(Btn(a.rt, 0f, y, 208f, "Mac", () => { SnepEyeSettings.Current.chromeStyle = 1; Touch(); }, 24));
                chromeStyleButtons.Add(Btn(a.rt, 216f, y, 208f, "Quest", () => { SnepEyeSettings.Current.chromeStyle = 2; Touch(); }, 24));
                CloseCard(a.rt, top, ref c);
                a.h = -c;
            }
            var b = NewSec(page, "FenPos", 2, () => SnepEyeSettings.Current.chromeStyle != 2);   // le style Quest n'a pas de coin : tout est sous la fenetre
            {
                float c = 0f;
                float top = OpenCard(b.rt, ref c, "Position de Reduire / Fermer");
                string[] corners = { "Haut gauche", "Haut droite", "Bas gauche", "Bas droite" };
                float y = 0f;
                for (int i = 0; i < 4; i++)
                {
                    int ci = i;
                    if (i % 2 == 0) y = Next(ref c, 48f, 10f);
                    chromeCornerButtons.Add(Btn(b.rt, (i % 2 == 0) ? -164f : 164f, y, 320f, corners[i], () => { SnepEyeSettings.Current.chromeCorner = ci; Touch(); }, 22));
                }
                CloseCard(b.rt, top, ref c);
                b.h = -c;
            }
            var d = NewSec(page, "FenTaille", 2, null);
            {
                float c = 0f;
                float top = OpenCard(d.rt, ref c, null);
                StepRow(d.rt, ref c, "Taille des boutons de fenetre (%)", 60f, 250f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.chromeScale * 100f), v => { SnepEyeSettings.Current.chromeScale = v / 100f; Touch(); }, "0");
                Para(d.rt, ref c, "Valable pour tous les ecrans et tous les menus. Par defaut : Quest, une seule rangee sous chaque fenetre (reduire, fermer, deplacer, options, taille). Avec Windows ou Mac, reduire et fermer vont dans le coin choisi et la poignee de taille est en bas a droite.", 128f);
                CloseCard(d.rt, top, ref c);
                d.h = -c;
            }
        }

        void CycleTexture(int dir)
        {
            var ids = SnepEyeTheme.TextureIds();
            var st = CurStyle(selElem);
            int i = Mathf.Max(0, ids.IndexOf(st.texture ?? ""));
            i = (i + dir + ids.Count) % ids.Count;
            st.texture = ids[i];
            if (st.texture.Length > 0 && st.texAlpha < 0.05f) st.texAlpha = 0.18f;
            // mode de départ logique : motif d'usine répété, dégradé étiré, petite image répétée, grande image recadrée
            st.texScale = 1f;
            if (st.texture == "gradient") st.texMode = 0;
            else if (st.texture.StartsWith("file:"))
            {
                var sz = SnepEyeTheme.TextureSize(st.texture);
                st.texMode = (sz.x > 0 && sz.x <= 256 && sz.y <= 256) ? 1 : 4;
            }
            else st.texMode = 1;
            Touch();
        }

        // 12 palettes : nom, fond, boutons, accent, texte
        static readonly string[] PalNames = { "Eclipse", "Minuit", "Rubis", "Emeraude", "Amethyste", "Porcelaine", "Abysse", "Ambre", "Sakura", "Lagon", "Imperial", "Graphite" };
        static readonly string[,] PalCols =
        {
            { "#000000", "#262626", "#FFE600", "#FFFFFF" },
            { "#14171C", "#384252", "#40D9FF", "#FFFFFF" },
            { "#240D0F", "#5C2429", "#FF4D4D", "#FFFFFF" },
            { "#0D1F12", "#245233", "#59FF73", "#FFFFFF" },
            { "#1A0F29", "#452E66", "#BF73FF", "#FFFFFF" },
            { "#EBEDF2", "#B8C2D1", "#1A73D9", "#14171C" },
            { "#071A2B", "#15446B", "#29B6F6", "#FFFFFF" },
            { "#211208", "#5E3410", "#FF9A1F", "#FFFFFF" },
            { "#2A0F1F", "#6B2A4F", "#FF6EB4", "#FFFFFF" },
            { "#0A211F", "#1D5C55", "#4DFFD2", "#FFFFFF" },
            { "#1C1608", "#524215", "#FFD23F", "#FFFFFF" },
            { "#1B1B1B", "#4A4A4A", "#B0B0B0", "#FFFFFF" },
        };

        static Color Hex(string h)
        {
            Color c;
            if (!ColorUtility.TryParseHtmlString(h, out c)) c = Color.magenta;
            c.a = 1f;
            return c;
        }

        /// <summary>Le nom du style actuel : une palette d'usine ou un de tes styles s'il a exactement les mêmes quatre couleurs, sinon null.</summary>
        string CurrentStyleName()
        {
            var st = CurStyle(selElem);
            for (int i = 0; i < PalNames.Length; i++)
                if (st.SameColors(Hex(PalCols[i, 0]), Hex(PalCols[i, 1]), Hex(PalCols[i, 2]), Hex(PalCols[i, 3]))) return PalNames[i];
            foreach (var cs in D.customStyles)
                if (st.SameColors(cs.style.bg, cs.style.button, cs.style.accent, cs.style.text)) return cs.name;
            return null;
        }

        /// <summary>(Re)construit le cadre « Mes styles » : un bouton par style enregistré (avec sa croix), puis le nom et le bouton d'enregistrement.</summary>
        void RebuildCustomSec()
        {
            var rt = customSec.rt;
            for (int i = rt.childCount - 1; i >= 0; i--) UnityEngine.Object.Destroy(rt.GetChild(i).gameObject);
            customBtns.Clear();
            var list = D.customStyles;
            float c = 0f;
            float top = OpenCard(rt, ref c, "Mes styles");
            if (list.Count == 0) Para(rt, ref c, "Regle tes couleurs, donne un nom, puis enregistre ton style ici.", 30f, 19);
            float y = 0f;
            for (int i = 0; i < list.Count; i++)
            {
                int si = i;
                var cst = list[i];
                if (i % 2 == 0) y = Next(ref c, 64f, 10f);
                float xc = (i % 2 == 0) ? -164f : 164f;
                var b = Btn(rt, xc - 34f, y, 252f, cst.name, () => ApplyCustom(si), 20, 64f);
                customBtns.Add(b);
                SnepEyeVrUi.PlaceLabel(b.GetComponentInChildren<Text>(), new Vector2(0f, 14f), new Vector2(222f, 28f), TextAnchor.MiddleLeft);
                Color[] cols = { cst.style.bg, cst.style.button, cst.style.accent, cst.style.text };
                for (int k = 0; k < 4; k++)
                {
                    var sw = SnepEyeVrUi.Rect(b.transform, "Couleur" + k, new Vector2(-84f + 56f * k, -17f), new Vector2(50f, 14f));
                    var im = sw.gameObject.AddComponent<Image>();
                    Color cc = cols[k]; cc.a = 1f;
                    im.color = cc;
                    im.raycastTarget = false;
                    SnepEyeTheme.SetRounded(im, 5);
                }
                var del = Btn(rt, xc + 130f, y, 60f, "X", () => DeleteCustom(si), 20, 64f);
                var dt = del.gameObject.AddComponent<SnepEyeVrTooltip>();
                dt.text = () => SnepEyeLoc.T("Supprimer ce style");
            }
            float ry = Next(ref c, 50f, 12f);
            SnepEyeVrTextField.Make(rt, new Vector2(-124f, ry), new Vector2(400f, 50f), newStyleName, SnepEyeLoc.T("Nom de ton style"),
                t => newStyleName = t, t => newStyleName = t, 22);
            Btn(rt, 206f, ry, 236f, "Enregistrer ce style", SaveCustom, 20, 50f);
            CloseCard(rt, top, ref c);
            customSec.h = -c;
            if (styleBuilt) RefreshStyleUi();
        }

        readonly List<Button> customBtns = new List<Button>();

        void SaveCustom()
        {
            string n = (newStyleName ?? "").Trim();
            if (n.Length == 0) n = SnepEyeLoc.F("Mon style {0}", D.customStyles.Count + 1);
            if (n.Length > 22) n = n.Substring(0, 22);
            int ex = D.customStyles.FindIndex(x => x.name == n);
            var cs = new SnepEyeCustomStyle { name = n, style = CurStyle(selElem).Clone() };
            if (ex >= 0) D.customStyles[ex] = cs;
            else
            {
                if (D.customStyles.Count >= 12) { Say("12 styles maximum : supprime-en un"); return; }
                D.customStyles.Add(cs);
            }
            newStyleName = "";
            Touch();
            RebuildCustomSec();
            Say("Style enregistre dans Mes styles (pense a Enregistrer)");
        }

        void ApplyCustom(int i)
        {
            if (i < 0 || i >= D.customStyles.Count) return;
            CurStyle(selElem).CopyLookFrom(D.customStyles[i].style);
            Touch();
        }

        void DeleteCustom(int i)
        {
            if (i < 0 || i >= D.customStyles.Count) return;
            D.customStyles.RemoveAt(i);
            Touch();
            RebuildCustomSec();
        }

        void ApplyPalette(int p)
        {
            var st = CurStyle(selElem);
            st.bg = Hex(PalCols[p, 0]);
            st.button = Hex(PalCols[p, 1]);
            st.accent = Hex(PalCols[p, 2]);
            st.text = Hex(PalCols[p, 3]);
            Touch();
        }

        static float Rnd(float a, float b) { return UnityEngine.Random.Range(a, b); }

        /// <summary>Couleur aléatoire pour la case choisie (fond sombre, boutons moyens, accent vif, texte clair).</summary>
        void RandomColor()
        {
            float h = UnityEngine.Random.value, s, v;
            switch (colorSlot)
            {
                case 0: s = Rnd(0.25f, 0.75f); v = Rnd(0.06f, 0.22f); break;
                case 1: s = Rnd(0.3f, 0.7f); v = Rnd(0.25f, 0.5f); break;
                case 2: s = Rnd(0.6f, 1f); v = Rnd(0.85f, 1f); break;
                default: s = Rnd(0f, 0.12f); v = Rnd(0.9f, 1f); break;
            }
            hue = h; sat = s; val = v;
            SetHsv();
        }

        /// <summary>Palette aléatoire harmonieuse : une teinte pour le fond et les boutons, la teinte opposée pour l'accent.</summary>
        void RandomPalette()
        {
            var st = CurStyle(selElem);
            float h = UnityEngine.Random.value;
            float h2 = Mathf.Repeat(h + Rnd(0.35f, 0.65f), 1f);
            if (UnityEngine.Random.value < 0.15f)
            {
                st.bg = Color.HSVToRGB(h, Rnd(0.03f, 0.1f), Rnd(0.9f, 0.97f));
                st.button = Color.HSVToRGB(h, Rnd(0.1f, 0.25f), Rnd(0.7f, 0.82f));
                st.accent = Color.HSVToRGB(h2, Rnd(0.7f, 0.95f), Rnd(0.6f, 0.85f));
                st.text = Color.HSVToRGB(h, 0.2f, 0.1f);
            }
            else
            {
                st.bg = Color.HSVToRGB(h, Rnd(0.35f, 0.7f), Rnd(0.07f, 0.16f));
                st.button = Color.HSVToRGB(h, Rnd(0.3f, 0.55f), Rnd(0.25f, 0.4f));
                st.accent = Color.HSVToRGB(h2, Rnd(0.6f, 0.95f), 1f);
                st.text = Color.white;
            }
            Touch();
        }

        // ---- Clavier : disposition, animation lumineuse, couleurs de l'animation, puis vitesse et intensité (sous les couleurs)
        static SnepEyeSettingsData D { get { return SnepEyeSettings.Current; } }

        void BuildKeyboardSecs(RectTransform page)
        {
            var a = NewSec(page, "KbDispo", 3, null);
            {
                float c = 0f;
                float top = OpenCard(a.rt, ref c, null);
                float ly = Next(ref c, 48f, 12f);
                kbLayoutBtns.Add(Btn(a.rt, -164f, ly, 320f, "AZERTY", () => { D.kbAzerty = true; Touch(); }, 22));
                kbLayoutBtns.Add(Btn(a.rt, 164f, ly, 320f, "QWERTY", () => { D.kbAzerty = false; Touch(); }, 22));
                Toggle(a.rt, 0f, Next(ref c, 48f, 12f), "Pave numerique", () => D.kbNumpad, v => { D.kbNumpad = v; Touch(); }, 340f);
                CloseCard(a.rt, top, ref c);
                a.h = -c;
            }
            var m = NewSec(page, "KbAnim", 3, null);
            {
                float c = 0f;
                float top = OpenCard(m.rt, ref c, "Animation lumineuse");
                float y = 0f;
                for (int i = 0; i < SnepEyeKbFx.AnimNames.Length; i++)
                {
                    int mi = i;
                    if (i % 4 == 0) y = Next(ref c, 48f, 10f);
                    kbModeBtns.Add(Btn(m.rt, Col4(i % 4), y, 156f, SnepEyeKbFx.AnimNames[i], () => { D.kbAnim = mi; Touch(); }, 20));
                }
                CloseCard(m.rt, top, ref c);
                m.h = -c;
            }
            var dr = NewSec(page, "KbSens", 3, () => D.kbAnim == 1);
            {
                float c = 0f;
                float top = OpenCard(dr.rt, ref c, "Sens de la vague");
                float y = 0f;
                for (int i = 0; i < SnepEyeKbFx.DirNames.Length; i++)
                {
                    int di = i;
                    if (i % 3 == 0) y = Next(ref c, 48f, 10f);
                    kbDirBtns.Add(Btn(dr.rt, Col3(i % 3), y, 208f, SnepEyeKbFx.DirNames[i], () => { D.kbAnimDir = di; Touch(); }, 19));
                }
                CloseCard(dr.rt, top, ref c);
                dr.h = -c;
            }
            var co = NewSec(page, "KbCouleurs", 3, () => D.kbAnim != 0);
            {
                float c = 0f;
                float top = OpenCard(co.rt, ref c, "Couleurs de l'animation");
                float y = 0f;
                for (int i = 0; i < SnepEyeKbFx.PaletteNames.Length; i++)
                {
                    int pi = i;
                    if (i % 3 == 0) y = Next(ref c, 60f, 10f);
                    var b = Btn(co.rt, Col3(i % 3), y, 208f, SnepEyeKbFx.PaletteNames[i], () => { D.kbAnimPalette = pi; Touch(); }, 19, 60f);
                    var tex = new Texture2D(32, 1, TextureFormat.RGBA32, false);
                    tex.wrapMode = TextureWrapMode.Clamp;
                    kbPalTex.Add(tex);
                    // nom en haut, dégradé dessous : séparés, aucun ne cache l'autre
                    SnepEyeVrUi.PlaceLabel(b.GetComponentInChildren<Text>(), new Vector2(0f, 12f), new Vector2(176f, 26f), TextAnchor.MiddleLeft);
                    var gr = SnepEyeVrUi.Rect(b.transform, "Degrade", new Vector2(0f, -14f), new Vector2(176f, 12f));
                    var raw = gr.gameObject.AddComponent<RawImage>();
                    raw.texture = tex;
                    raw.raycastTarget = false;
                    kbPalBtns.Add(b);
                }
                CloseCard(co.rt, top, ref c);
                co.h = -c;
            }
            var tu = NewSec(page, "KbReglage", 3, () => D.kbAnim != 0);
            {
                float c = 0f;
                float top = OpenCard(tu.rt, ref c, "Vitesse et intensite");
                SliderRow(tu.rt, ref c, "Vitesse de l'animation", 0.1f, 4f, () => D.kbAnimSpeed, v => { D.kbAnimSpeed = v; Touch(); }, "0.00");
                SliderRow(tu.rt, ref c, "Intensite", 0f, 1f, () => D.kbAnimStrength, v => { D.kbAnimStrength = v; Touch(); }, "0.00");
                CloseCard(tu.rt, top, ref c);
                tu.h = -c;
            }
            refreshers.Add(() =>
            {
                for (int i = 0; i < kbModeBtns.Count; i++) SnepEyeTheme.SetSelected(kbModeBtns[i], D.kbAnim == i);
                for (int i = 0; i < kbDirBtns.Count; i++) SnepEyeTheme.SetSelected(kbDirBtns[i], D.kbAnimDir == i);
                for (int i = 0; i < kbPalBtns.Count; i++) SnepEyeTheme.SetSelected(kbPalBtns[i], D.kbAnimPalette == i);
                for (int i = 0; i < kbPalTex.Count; i++)
                {
                    if (kbPalDrawn[i] && i != 10) continue;   // palettes fixes : dessinées une seule fois ; "Theme du clavier" suit le style
                    kbPalDrawn[i] = true;
                    var px = new Color[32];
                    for (int x = 0; x < 32; x++) px[x] = SnepEyeKbFx.Sample(i, x / 32f);
                    kbPalTex[i].SetPixels(px);
                    kbPalTex[i].Apply(false);
                }
            });
        }

        // ---- sélecteur : anneau de teinte + carré saturation / luminosité + champs HEX, RGB et HSV
        static void SetFld(SnepEyeVrTextField f, string t)
        {
            if (f != null && SnepEyeVrTextField.Current != f) f.SetText(t);
        }

        void ApplyHex(string t)
        {
            if (string.IsNullOrEmpty(t)) return;
            t = t.Trim();
            if (t.StartsWith("#")) t = t.Substring(1);
            if (t.Length != 6 && t.Length != 3) return;
            Color c;
            if (!ColorUtility.TryParseHtmlString("#" + t, out c)) return;
            SetC(colorSlot, c);
        }

        void ApplyRgb(int ch, string t)
        {
            int v;
            if (!int.TryParse((t ?? "").Trim(), out v)) return;
            v = Mathf.Clamp(v, 0, 255);
            Color c = GetC(colorSlot);
            if (ch == 0) c.r = v / 255f; else if (ch == 1) c.g = v / 255f; else c.b = v / 255f;
            SetC(colorSlot, c);
        }

        void ApplyHsvField(int k, string t)
        {
            float v;
            if (!float.TryParse((t ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return;
            if (k == 0) hue = Mathf.Repeat(v, 360f) / 360f;
            else if (k == 1) sat = Mathf.Clamp01(v / 100f);
            else val = Mathf.Clamp01(v / 100f);
            SetHsv();
        }

        SnepEyeVrTextField ColorField(RectTransform box, float gx, float y, string label, Action<string> onValue)
        {
            SnepEyeVrUi.Label(box, label, new Vector2(gx + 12f, y), new Vector2(26f, 30f), 20, TextAnchor.MiddleCenter);
            return SnepEyeVrTextField.Make(box, new Vector2(gx + 65f, y), new Vector2(78f, 44f), "", "", t => onValue(t), t => { onValue(t); RefreshAll(); }, 21);
        }

        /// <summary>
        /// Sélecteur fin (anneau, carré, champs). oy = ordonnée du haut du bloc, juste sous la rangée Fond / Boutons / Accent / Texte.
        /// À gauche l'anneau de 300 px ; à droite l'aperçu, HEX, RGB, HSV et la couleur aléatoire.
        /// </summary>
        void BuildColorPicker(RectTransform box, float oy)
        {
            picker = SnepEyeVrColorPicker.Make(box, new Vector2(-175f, oy - 150f), 300f, h => { hue = h; SetHsv(); }, (sa, va) => { sat = sa; val = va; SetHsv(); });

            var pv = SnepEyeVrUi.Rect(box, "Apercu", new Vector2(160f, oy - 22f), new Vector2(300f, 44f));
            preview = pv.gameObject.AddComponent<Image>();
            preview.raycastTarget = false;
            SnepEyeTheme.SetRounded(preview, 10);

            SnepEyeVrUi.Label(box, "HEX", new Vector2(48f, oy - 82f), new Vector2(70f, 30f), 20, TextAnchor.MiddleLeft);
            fHex = SnepEyeVrTextField.Make(box, new Vector2(215f, oy - 82f), new Vector2(190f, 44f), "", "#RRGGBB", t => ApplyHex(t), t => { ApplyHex(t); RefreshAll(); }, 22);

            string[] rgbN = { "R", "G", "B" }, hsvN = { "H", "S", "V" };
            for (int k = 0; k < 3; k++)
            {
                int kk = k;
                float gx = 10f + 100f * k;
                fRgb[k] = ColorField(box, gx, oy - 146f, rgbN[k], t => ApplyRgb(kk, t));
                fHsv[k] = ColorField(box, gx, oy - 206f, hsvN[k], t => ApplyHsvField(kk, t));
            }
            Btn(box, 160f, oy - 270f, 300f, "Couleur aleatoire", RandomColor, 20, 44f);
            refreshers.Add(RefreshPicker);
        }

        void RefreshPicker()
        {
            if (picker == null) return;
            Color c = GetC(colorSlot);
            c.a = 1f;
            picker.SetHsv(hue, sat, val);
            preview.color = c;
            SetFld(fHex, "#" + ColorUtility.ToHtmlStringRGB(c));
            SetFld(fRgb[0], Mathf.RoundToInt(c.r * 255f).ToString());
            SetFld(fRgb[1], Mathf.RoundToInt(c.g * 255f).ToString());
            SetFld(fRgb[2], Mathf.RoundToInt(c.b * 255f).ToString());
            SetFld(fHsv[0], Mathf.RoundToInt(hue * 360f).ToString());
            SetFld(fHsv[1], Mathf.RoundToInt(sat * 100f).ToString());
            SetFld(fHsv[2], Mathf.RoundToInt(val * 100f).ToString());
        }

        void RefreshStyleUi()
        {
            for (int i = 0; i < elemButtons.Count; i++) SnepEyeTheme.SetSelected(elemButtons[i], Elems[i] == selElem);
            for (int i = 0; i < subButtons.Count; i++) SnepEyeTheme.SetSelected(subButtons[i], i == styleSub);
            for (int i = 0; i < chipButtons.Count; i++)
            {
                SnepEyeTheme.SetSelected(chipButtons[i], i == colorSlot);
                Color c = GetC(i); c.a = 1f;
                chipSwatches[i].color = c;
            }
            var es = SnepEyeSettings.ElemOf(selElem);
            bool separate = es != null && es.separate;
            if (scopeLbl != null)
                scopeLbl.text = SnepEyeLoc.T(selElem == SnepEyeElem.Global ? "Style commun : s'applique a tout" : separate ? "Style propre a cet element" : "Modifie le style commun (tout le reste le suit)");
            // sur la ligne sous les boutons : le texte d'explication pour "Tout", la case "Style a part" pour un élément précis
            scopeLbl.gameObject.SetActive(selElem == SnepEyeElem.Global);
            separateBox.gameObject.SetActive(selElem != SnepEyeElem.Global);
            for (int i = 0; i < chromeStyleButtons.Count; i++) SnepEyeTheme.SetSelected(chromeStyleButtons[i], SnepEyeSettings.Current.chromeStyle == i);
            for (int i = 0; i < chromeCornerButtons.Count; i++) SnepEyeTheme.SetSelected(chromeCornerButtons[i], SnepEyeSettings.Current.chromeCorner == i);
            if (texNameLbl != null)
            {
                var ids = SnepEyeTheme.TextureIds();
                string cur = CurStyle(selElem).texture ?? "";
                texNameLbl.text = SnepEyeTheme.TextureLabel(cur) + "   (" + (Mathf.Max(0, ids.IndexOf(cur)) + 1) + "/" + ids.Count + ")";
            }
            for (int i = 0; i < kbLayoutBtns.Count; i++) SnepEyeTheme.SetSelected(kbLayoutBtns[i], D.kbAzerty == (i == 0));
            for (int i = 0; i < texModeBtns.Count; i++) SnepEyeTheme.SetSelected(texModeBtns[i], CurStyle(selElem).texMode == TexModeOrder[i]);
            // style actuel : la palette ou ton style qui a les mêmes couleurs est marqué, son nom est écrit au-dessus
            var cst = CurStyle(selElem);
            string curName = CurrentStyleName();
            if (palCurLbl != null)
            {
                palCurLbl.text = curName != null ? SnepEyeLoc.F("Style actuel : {0}", curName) : SnepEyeLoc.T("Style actuel : personnalise");
            }
            for (int i = 0; i < palBtns.Count; i++)
                SnepEyeTheme.SetSelected(palBtns[i], cst.SameColors(Hex(PalCols[i, 0]), Hex(PalCols[i, 1]), Hex(PalCols[i, 2]), Hex(PalCols[i, 3])));
            for (int i = 0; i < customBtns.Count && i < D.customStyles.Count; i++)
            {
                var ss0 = D.customStyles[i].style;
                SnepEyeTheme.SetSelected(customBtns[i], cst.SameColors(ss0.bg, ss0.button, ss0.accent, ss0.text));
            }
            LayoutStyle();
        }

        /// <summary>Empile les groupes visibles de la catégorie choisie, sous la rangée de catégories (et sous « Appliquer a » pour Couleurs et Forme).</summary>
        void LayoutStyle()
        {
            float y = Start - 46f - 16f;   // sous la rangée de catégories
            bool target = styleSub <= 1;
            scopeSec.rt.gameObject.SetActive(target);
            if (target)
            {
                scopeSec.rt.anchoredPosition = new Vector2(0f, y);
                y -= scopeSec.h;
            }
            foreach (var s in secs)
            {
                bool on = s.sub == styleSub && (s.vis == null || s.vis());
                s.rt.gameObject.SetActive(on);
                if (!on) continue;
                s.rt.anchoredPosition = new Vector2(0f, y);
                y -= s.h;
            }
            styleBottom = y + 18f;   // bas du dernier cadre
        }


        // ================================================================== CAMERAS (onglet Image)
        // Cameras supplementaires (vision nocturne, thermique, autre). Une camera est choisie en haut ; ses reglages sont rangés dans quatre sous-menus
        // (Source, Image, Type, LED IR) pour ne pas tout mettre sur une seule page. Rien ne tourne ici : une camera ne demarre que quand on s'en sert.
        // Cette page s'applique tout de suite et s'enregistre toute seule (snepeye_cameras.json).
        int camSel, camSub;
        GameObject camBody;
        readonly List<GameObject> camGroups = new List<GameObject>();
        readonly List<string> usbNames = new List<string>();
        bool usbListed, camTestLed;
        float camDelArm;
        static readonly string[] CamSubNames = { "Source", "Image", "Type", "LED IR" };
        static readonly int[] CamResW = { 320, 640, 800, 1280, 1920 }, CamResH = { 240, 480, 600, 720, 1080 }, CamFps = { 15, 30, 60 };

        static SnepEyeCameras Cams { get { return SnepEyeCameras.Instance; } }

        SnepEyeCamCfg CamSel
        {
            get
            {
                var h = Cams;
                if (h == null || h.cams.Count == 0) return null;
                camSel = Mathf.Clamp(camSel, 0, h.cams.Count - 1);
                return h.cams[camSel];
            }
        }

        void CamSet(Action<SnepEyeCamCfg> a)
        {
            var sel = CamSel;
            if (sel == null) return;
            a(sel);
            Cams.MarkChanged(sel);
        }

        T CamGet<T>(Func<SnepEyeCamCfg, T> f, T def)
        {
            var sel = CamSel;
            return sel == null ? def : f(sel);
        }

        void ListUsb()
        {
            usbNames.Clear();
            usbListed = true;
            try { foreach (var d in WebCamTexture.devices) usbNames.Add(d.name); }
            catch (Exception) { }
        }

        /// <summary>Choix dans une liste qui change (appareils USB, menus Bluetooth...) : [<] texte [>]. La premiere valeur est « aucun / automatique » (texte vide).</summary>
        void DynCycle(RectTransform p, ref float c, string label, Func<List<string>> items, Func<string> get, Action<string> set, string none)
        {
            float y = Next(ref c, 48f, 12f);
            Text lbl = SnepEyeVrUi.Label(p, "", new Vector2(0f, y), new Vector2(CW - 160f, 48f), 22, TextAnchor.MiddleCenter);
            SnepEyeFitText.Ensure(lbl, 22);
            Action upd = () =>
            {
                string g = get();
                lbl.text = SnepEyeLoc.T(label) + " : " + (string.IsNullOrEmpty(g) ? SnepEyeLoc.T(none) : g);
            };
            Action<int> step = d =>
            {
                var all = new List<string> { "" };
                all.AddRange(items());
                int i = Mathf.Max(0, all.IndexOf(get()));
                set(all[(i + d + all.Count) % all.Count]);
                upd();
            };
            Text t;
            SnepEyeVrUi.MakeButton(p, "<", new Vector2(-CW * 0.5f + 36f, y), new Vector2(72f, 48f), () => step(-1), out t, 26);
            SnepEyeVrUi.MakeButton(p, ">", new Vector2(CW * 0.5f - 36f, y), new Vector2(72f, 48f), () => step(1), out t, 26);
            refreshers.Add(upd);
            upd();
        }

        List<string> BtMenuNames()
        {
            var l = new List<string>();
            foreach (var m in dock.DeviceMenus) l.Add(m.DisplayName);
            return l;
        }

        List<string> BtControlNames()
        {
            var sel = CamSel;
            var l = new List<string>();
            if (sel == null) return l;
            foreach (var m in dock.DeviceMenus) if (m.DisplayName == sel.ledMenu) return m.ControlLabels();
            return l;
        }

        void BuildCams(RectTransform page)
        {
            float c = BeginPage(page, PgCams);

            // ---- choix de la camera
            float top = OpenCard(page, ref c, "Cameras supplementaires");
            Para(page, ref c, "La camera normale (celle du tracking) ne change jamais. Ajoute ici une camera de vision nocturne, thermique ou autre (derriere ta tete...). Rien ne tourne tant qu'une camera n'est pas utilisee ; le bouton Vue du dock n'apparait que s'il y en a une activee.", 112f, 18);
            float y = Next(ref c, 48f, 12f);
            Text selLbl = SnepEyeVrUi.Label(page, "", new Vector2(0f, y), new Vector2(CW - 160f, 48f), 22, TextAnchor.MiddleCenter);
            SnepEyeFitText.Ensure(selLbl, 22);
            Text t;
            SnepEyeVrUi.MakeButton(page, "<", new Vector2(-CW * 0.5f + 36f, y), new Vector2(72f, 48f), () => { var h = Cams; if (h != null && h.cams.Count > 0) { camSel = (camSel + h.cams.Count - 1) % h.cams.Count; RefreshAll(); } }, out t, 26);
            SnepEyeVrUi.MakeButton(page, ">", new Vector2(CW * 0.5f - 36f, y), new Vector2(72f, 48f), () => { var h = Cams; if (h != null && h.cams.Count > 0) { camSel = (camSel + 1) % h.cams.Count; RefreshAll(); } }, out t, 26);
            refreshers.Add(() =>
            {
                var h = Cams;
                var sel = CamSel;
                selLbl.text = h == null ? SnepEyeLoc.T("Cameras indisponibles")
                    : sel == null ? SnepEyeLoc.T("Aucune camera : ajoutes-en une")
                    : sel.name + "   (" + (camSel + 1) + " / " + h.cams.Count + ")";
            });
            y = Next(ref c, 48f, 14f);
            Btn(page, -164f, y, 320f, "Ajouter une camera", () => { var h = Cams; if (h == null) return; h.Add(); camSel = h.cams.Count - 1; camSub = 0; usbListed = false; RefreshAll(); });
            var delBtn = Btn(page, 164f, y, 320f, "Supprimer cette camera", () =>
            {
                var h = Cams; var sel = CamSel;
                if (h == null || sel == null) return;
                if (Time.unscaledTime > camDelArm) { camDelArm = Time.unscaledTime + 4f; RefreshAll(); return; }   // un deuxieme clic dans les 4 secondes confirme
                camDelArm = 0f;
                h.Remove(sel);
                camSel = Mathf.Max(0, camSel - 1);
                RefreshAll();
            });
            var delTxt = delBtn.GetComponentInChildren<Text>();
            refreshers.Add(() => delTxt.text = SnepEyeLoc.T(Time.unscaledTime < camDelArm ? "Confirmer : supprimer" : "Supprimer cette camera"));
            CloseCard(page, top, ref c);

            // ---- tout ce qui concerne la camera choisie (cache s'il n'y en a pas)
            var body = NewBox(page, "CameraChoisie");
            camBody = body.gameObject;
            refreshers.Add(() => body.gameObject.SetActive(CamSel != null));

            top = OpenCard(body, ref c, "Cette camera");
            float ny = Next(ref c, 50f, 12f);
            var nameField = SnepEyeVrTextField.Make(body.transform, new Vector2(0f, ny), new Vector2(CW, 50f), "", "Nom", tx => { var sel = CamSel; if (sel != null) sel.name = tx; }, tx => CamSet(sl => sl.name = tx), 22);
            nameField.maxLength = 32;
            refreshers.Add(() => { var sel = CamSel; if (sel != null && SnepEyeVrTextField.Current != nameField && nameField.text != sel.name) nameField.SetText(sel.name); });
            Toggle(body, 0f, Next(ref c, 48f, 12f), "Activee (bouton Vue du dock, application Miroir)", () => CamGet(sl => sl.enabled, false), v => CamSet(sl => sl.enabled = v), 640f);
            Toggle(body, 0f, Next(ref c, 48f, 12f), "Voir cette camera dans le casque maintenant", () => Cams != null && CamSel != null && Cams.ViewCam == CamSel, v =>
            {
                var h = Cams; var sel = CamSel;
                if (h == null || sel == null) return;
                if (v && sel.enabled && sel.role != SnepEyeCamRole.Other) h.SetView(sel); else if (!v && h.ViewCam == sel) h.SetView(null);
            }, 640f);
            InfoLine(body, Next(ref c, 28f, 4f), PgCams, () => { var sel = CamSel; return sel == null || Cams == null ? "" : Cams.StatusOf(sel); }, 19);
            InfoLine(body, Next(ref c, 28f, 12f), PgCams, () => { var sel = CamSel; return sel == null || Cams == null ? "" : Cams.LedStatusOf(sel); }, 19);
            CloseCard(body, top, ref c);

            // ---- sous-menus
            float sy = Next(ref c, 46f, 14f);
            var subBtns = new List<Button>();
            for (int k = 0; k < CamSubNames.Length; k++)
            {
                int kk = k;
                var b = Btn(body, Col4(k), sy, 156f, CamSubNames[k], () => { camSub = kk; RefreshAll(); }, 20, 46f);
                subBtns.Add(b);
            }
            refreshers.Add(() => { for (int k = 0; k < subBtns.Count; k++) SnepEyeTheme.SetSelected(subBtns[k], k == camSub); });

            float c0 = c, deepest = c;
            camGroups.Clear();
            for (int g = 0; g < 4; g++)
            {
                var gr = NewBox(body, "Sous-menu" + g);
                camGroups.Add(gr.gameObject);
                c = c0;
                if (g == 0) BuildCamSource(gr, ref c);
                else if (g == 1) BuildCamImage(gr, ref c);
                else if (g == 2) BuildCamType(gr, ref c);
                else BuildCamLed(gr, ref c);
                deepest = Mathf.Min(deepest, c);
            }
            refreshers.Add(() => { for (int g = 0; g < camGroups.Count; g++) camGroups[g].SetActive(g == camSub); });
            Finish(PgCams, deepest);
        }

        void BuildCamSource(RectTransform gr, ref float c)
        {
            float top = OpenCard(gr, ref c, "Source de l'image");
            CycleRow(gr, ref c, "Source", 2, () => CamGet(sl => sl.source, 0), v => CamSet(sl => sl.source = v), i => SnepEyeLoc.T(i == 0 ? "Camera USB" : "Flux reseau (http)"));
            float cs = c;

            var usb = NewBox(gr, "USB");
            float cu = cs;
            DynCycle(usb, ref cu, "Camera USB", () => { if (!usbListed) ListUsb(); return usbNames; }, () => CamGet(sl => sl.device, ""), v => CamSet(sl => sl.device = v), "premiere camera");
            Btn(usb, 0f, Next(ref cu, 48f, 12f), 640f, "Actualiser la liste des cameras USB", () => { ListUsb(); RefreshAll(); }, 21, 48f);
            CycleRow(usb, ref cu, "Resolution", CamResW.Length, () =>
            {
                var sel = CamSel; int best = 1;
                if (sel != null) for (int i = 0; i < CamResW.Length; i++) if (CamResW[i] == sel.width) best = i;
                return best;
            }, v => CamSet(sl => { sl.width = CamResW[v]; sl.height = CamResH[v]; }), i => CamResW[i] + " x " + CamResH[i]);
            CycleRow(usb, ref cu, "Images par seconde", CamFps.Length, () =>
            {
                var sel = CamSel; int best = 1;
                if (sel != null) for (int i = 0; i < CamFps.Length; i++) if (CamFps[i] == sel.fps) best = i;
                return best;
            }, v => CamSet(sl => sl.fps = CamFps[v]), i => CamFps[i].ToString());
            Para(usb, ref cu, "Ne choisis pas la camera du tracking : elle est deja utilisee par SnepEyeTracker.", 52f, 18);

            var net = NewBox(gr, "Reseau");
            float cn = cs;
            SnepEyeVrUi.Label(net, "Adresse du flux d'images (MJPEG)", new Vector2(0f, Next(ref cn, 28f, 6f)), new Vector2(CW, 28f), 20, TextAnchor.MiddleLeft);
            var urlField = SnepEyeVrTextField.Make(net.transform, new Vector2(0f, Next(ref cn, 50f, 12f)), new Vector2(CW, 50f), "", "http://192.168.1.50:81/stream", tx => { var sel = CamSel; if (sel != null) sel.url = tx; }, tx => CamSet(sl => sl.url = tx), 20);
            urlField.maxLength = 200;
            refreshers.Add(() => { var sel = CamSel; if (sel != null && SnepEyeVrTextField.Current != urlField && urlField.text != sel.url) urlField.SetText(sel.url); });
            Para(net, ref cn, "Une camera Wi-Fi (ESP32-CAM, camera IP...) qui envoie du MJPEG. Un identifiant se met dans l'adresse : http://nom:mot@adresse/flux. Le RTSP n'est pas gere.", 100f, 18);

            c = Mathf.Min(cu, cn);
            refreshers.Add(() => { var sel = CamSel; bool u = sel == null || sel.source == 0; usb.gameObject.SetActive(u); net.gameObject.SetActive(!u); });

            CycleRow(gr, ref c, "Contenu de l'image", 3, () => CamGet(sl => sl.stereo, 0), v => CamSet(sl => sl.stereo = v), i => SnepEyeLoc.T(SnepEyeCamRole.Layouts[i]));
            Toggle(gr, 0f, Next(ref c, 48f, 12f), "Echanger gauche / droite (si deux images)", () => CamGet(sl => sl.swapEyes, false), v => CamSet(sl => sl.swapEyes = v), 640f);
            CloseCard(gr, top, ref c);
        }

        void BuildCamImage(RectTransform gr, ref float c)
        {
            float top = OpenCard(gr, ref c, "Image et IPD");
            Para(gr, ref c, "Une seule image sert aux deux yeux (faux stereo : pas de relief). L'IPD ecarte ou rapproche l'image dans chaque oeil, comme l'IPD logiciel de l'image normale (les deux s'ajoutent).", 84f, 18);
            StepRow(gr, ref c, "Champ de la camera (deg)", 20f, 200f, 1f, 5f, 10f, () => Mathf.Round(CamGet(sl => sl.hfov, 90f)), v => CamSet(sl => sl.hfov = v), "0");
            StepRow(gr, ref c, "IPD de cette camera (+ = ecarte)", -400f, 400f, 1f, 10f, 50f, () => Mathf.Round(CamGet(sl => sl.ipd, 0f) * 1000f), v => CamSet(sl => sl.ipd = v / 1000f), "0");
            StepRow(gr, ref c, "Decalage vertical", -400f, 400f, 1f, 10f, 50f, () => Mathf.Round(CamGet(sl => sl.panY, 0f) * 1000f), v => CamSet(sl => sl.panY = v / 1000f), "0");
            StepRow(gr, ref c, "Delai de l'image (ms)", 0f, 400f, 1f, 5f, 20f, () => Mathf.Round(CamGet(sl => sl.delayMs, 60f)), v => CamSet(sl => sl.delayMs = v), "0");
            CycleRow(gr, ref c, "Rotation", 4, () => CamGet(sl => sl.rotate, 0), v => CamSet(sl => sl.rotate = v), i => (i * 90) + " deg");
            float y = Next(ref c, 48f, 16f);
            Toggle(gr, -164f, y, "Miroir horizontal", () => CamGet(sl => sl.mirrorX, false), v => CamSet(sl => sl.mirrorX = v));
            Toggle(gr, 164f, y, "Miroir vertical", () => CamGet(sl => sl.mirrorY, false), v => CamSet(sl => sl.mirrorY = v));
            CloseCard(gr, top, ref c);
        }

        void BuildCamType(RectTransform gr, ref float c)
        {
            float top = OpenCard(gr, ref c, "Type de camera");
            CycleRow(gr, ref c, "Type", 3, () => CamGet(sl => sl.role, 0), v => CamSet(sl => sl.role = v), i => SnepEyeLoc.T(SnepEyeCamRole.Names[i]));
            float cs = c;

            var night = NewBox(gr, "Nuit");
            float cn = cs;
            CycleRow(night, ref cn, "Teinte", SnepEyeCamRole.Tints.Length, () => CamGet(sl => sl.tint, 0), v => CamSet(sl => sl.tint = v), i => SnepEyeLoc.T(SnepEyeCamRole.Tints[i]));
            StepRow(night, ref cn, "Gain (%)", 20f, 800f, 5f, 25f, 100f, () => Mathf.Round(CamGet(sl => sl.gain, 1f) * 100f), v => CamSet(sl => sl.gain = v / 100f), "0");
            StepRow(night, ref cn, "Luminosite (%)", -50f, 50f, 1f, 5f, 10f, () => Mathf.Round(CamGet(sl => sl.bright, 0f) * 100f), v => CamSet(sl => sl.bright = v / 100f), "0");

            var therm = NewBox(gr, "Thermique");
            float ct = cs;
            CycleRow(therm, ref ct, "Palette", SnepEyeCamRole.Palettes.Length, () => CamGet(sl => sl.palette, 0), v => CamSet(sl => sl.palette = v), i => SnepEyeLoc.T(SnepEyeCamRole.Palettes[i]));
            StepRow(therm, ref ct, "Contraste (%)", 20f, 800f, 5f, 25f, 100f, () => Mathf.Round(CamGet(sl => sl.gain, 1f) * 100f), v => CamSet(sl => sl.gain = v / 100f), "0");
            StepRow(therm, ref ct, "Niveau (%)", -50f, 50f, 1f, 5f, 10f, () => Mathf.Round(CamGet(sl => sl.bright, 0f) * 100f), v => CamSet(sl => sl.bright = v / 100f), "0");

            var other = NewBox(gr, "Autre");
            float co = cs;
            Para(other, ref co, "Image affichee telle quelle : pour une camera libre (derriere la tete...), ouvre l'application Miroir. Une camera 'Autre' n'apparait pas dans le bouton Vue du dock.", 100f, 18);

            c = Mathf.Min(cn, Mathf.Min(ct, co));
            refreshers.Add(() => { var sel = CamSel; int r = sel == null ? 0 : sel.role; night.gameObject.SetActive(r == 0); therm.gameObject.SetActive(r == 1); other.gameObject.SetActive(r == 2); });
            Para(gr, ref c, "Le suivi de position reste toujours sur la camera normale. L'effet (vert, palette) est applique par la carte graphique, sans cout quand la camera est arretee.", 84f, 18);
            CloseCard(gr, top, ref c);
        }

        void BuildCamLed(RectTransform gr, ref float c)
        {
            float top = OpenCard(gr, ref c, "LED infrarouge");
            Para(gr, ref c, "Pour une camera de vision nocturne sans eclairage propre. Cree d'abord dans Apps > Nouvel appareil un menu Bluetooth pour ta LED, avec un curseur (puissance) ou un interrupteur, puis choisis-le ici. La LED s'allume seulement quand la camera tourne.", 112f, 18);
            Toggle(gr, 0f, Next(ref c, 48f, 12f), "Allumer une LED infrarouge avec cette camera", () => CamGet(sl => sl.ledOn, false), v => CamSet(sl => sl.ledOn = v), 640f);
            DynCycle(gr, ref c, "Menu Bluetooth", BtMenuNames, () => CamGet(sl => sl.ledMenu, ""), v => CamSet(sl => { sl.ledMenu = v; sl.ledControl = ""; }), "aucun");
            DynCycle(gr, ref c, "Controle", BtControlNames, () => CamGet(sl => sl.ledControl, ""), v => CamSet(sl => sl.ledControl = v), "aucun");
            StepRow(gr, ref c, "Puissance (%)", 0f, 100f, 1f, 5f, 10f, () => CamGet(sl => (float)sl.ledPower, 100f), v => CamSet(sl => sl.ledPower = Mathf.RoundToInt(v)), "0");
            var tb = Btn(gr, 0f, Next(ref c, 48f, 12f), 640f, "Tester la LED", () =>
            {
                var sel = CamSel;
                if (sel == null || Cams == null) return;
                bool want = !camTestLed;
                if (Cams.TestLed(sel, want)) camTestLed = want;
                RefreshAll();
            }, 22, 48f);
            var tbt = tb.GetComponentInChildren<Text>();
            refreshers.Add(() => tbt.text = SnepEyeLoc.T(camTestLed ? "Eteindre la LED (test)" : "Tester la LED"));
            InfoLine(gr, Next(ref c, 28f, 12f), PgCams, () => { var sel = CamSel; return sel == null || Cams == null ? "" : Cams.LedStatusOf(sel); }, 19);
            CloseCard(gr, top, ref c);
        }

        // ---- schema du dock : vue de profil, debout (a gauche) et assis (a droite)
        static Image DiagBar(RectTransform parent, Color col)
        {
            var rt = SnepEyeVrUi.Rect(parent, "Trait", Vector2.zero, new Vector2(10f, 4f));
            var img = rt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.color = col;
            return img;
        }

        static Image DiagDot(RectTransform parent, Color col, float size)
        {
            var rt = SnepEyeVrUi.Rect(parent, "Point", Vector2.zero, new Vector2(size, size));
            var img = rt.gameObject.AddComponent<Image>();
            img.raycastTarget = false;
            img.color = col;
            SnepEyeTheme.SetRounded(img, Mathf.RoundToInt(size * 0.5f));
            return img;
        }

        static void DiagSeg(Image img, Vector2 a, Vector2 b, float thick)
        {
            var rt = img.rectTransform;
            Vector2 d = b - a;
            rt.anchoredPosition = (a + b) * 0.5f;
            rt.sizeDelta = new Vector2(Mathf.Max(0.01f, d.magnitude), thick);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        void BuildDockDiagram(RectTransform page, ref float c)
        {
            const float H = 300f, K = 1.2f;          // K : pixels par centimetre
            float y = Next(ref c, H, 10f);
            var area = SnepEyeVrUi.Rect(page, "Schema", new Vector2(0f, y), new Vector2(CW, H));
            var bg = area.gameObject.AddComponent<Image>();
            bg.raycastTarget = false;
            bg.color = new Color(0f, 0f, 0f, 0.22f);
            SnepEyeTheme.SetRounded(bg, 14);

            Color body = new Color(0.78f, 0.80f, 0.88f, 1f), gaze = new Color(1f, 0.86f, 0.2f, 1f), faint = new Color(1f, 1f, 1f, 0.28f);
            float floor = -H * 0.5f + 66f;
            float xs = -CW * 0.25f, xa = CW * 0.25f;

            Text titleS = SnepEyeVrUi.Label(area, "", new Vector2(xs, H * 0.5f - 20f), new Vector2(300f, 30f), 20);
            Text titleA = SnepEyeVrUi.Label(area, "", new Vector2(xa, H * 0.5f - 20f), new Vector2(300f, 30f), 20);
            Text legend = SnepEyeVrUi.Label(area, "", new Vector2(0f, -H * 0.5f + 14f), new Vector2(CW - 20f, 26f), 17);

            Image floorS = DiagBar(area, faint), floorA = DiagBar(area, faint);
            Image headS = DiagDot(area, body, 24f), headA = DiagDot(area, body, 24f);
            Image bodyS = DiagBar(area, body), bodyA = DiagBar(area, body), thigh = DiagBar(area, body), shin = DiagBar(area, body);
            Image level = DiagBar(area, faint), levelA = DiagBar(area, faint);
            Image viewS = DiagBar(area, gaze), viewA = DiagBar(area, gaze);
            Image dockS = DiagBar(area, Color.white), dockA = DiagBar(area, Color.white);
            Image brS = DiagBar(area, faint), brA = DiagBar(area, faint);
            Text angS = SnepEyeVrUi.Label(area, "", Vector2.zero, new Vector2(120f, 26f), 18, TextAnchor.MiddleLeft);
            Text distS = SnepEyeVrUi.Label(area, "", Vector2.zero, new Vector2(120f, 26f), 17);
            Text angA = SnepEyeVrUi.Label(area, "", Vector2.zero, new Vector2(120f, 26f), 18, TextAnchor.MiddleLeft);
            Text dropA = SnepEyeVrUi.Label(area, "", Vector2.zero, new Vector2(120f, 26f), 17, TextAnchor.MiddleRight);
            angS.color = gaze; angA.color = gaze;

            refreshers.Add(() =>
            {
                var d = SnepEyeSettings.Current;
                Color acc = SnepEyeSettings.StyleFor(SnepEyeElem.Dock).accent;
                dockS.color = acc; dockA.color = acc;
                titleS.text = SnepEyeLoc.T("Debout");
                titleA.text = SnepEyeLoc.T("Assis");
                legend.text = SnepEyeLoc.T("Jaune : ta ligne de regard quand le dock commence a apparaitre");

                // ---- debout
                float E = Mathf.Clamp(d.eyeHeightCm, 100f, 180f) * K;
                float px = xs - 90f;
                float dist = Mathf.Clamp(d.dockDistance, 0.1f, 0.8f) * 100f * K;
                Vector2 eye = new Vector2(px, floor + E);
                headS.rectTransform.anchoredPosition = eye;
                DiagSeg(floorS, new Vector2(xs - 150f, floor), new Vector2(xs + 150f, floor), 2f);
                DiagSeg(bodyS, new Vector2(px, eye.y - 12f), new Vector2(px, floor + 2f), 9f);
                DiagSeg(level, eye, eye + new Vector2(60f, 0f), 2f);
                float al = Mathf.Clamp(d.dockRevealStart, 30f, 90f);
                float hit = E / Mathf.Max(0.05f, Mathf.Tan(al * Mathf.Deg2Rad));
                DiagSeg(viewS, eye, new Vector2(px + hit, floor), 3f);
                angS.rectTransform.anchoredPosition = eye + new Vector2(92f, -26f);
                angS.text = al.ToString("0") + "\u00B0";
                Vector2 dc = new Vector2(px + dist, floor + 5f);
                Vector2 v = eye - dc;
                Vector2 u = new Vector2(-v.y, v.x).normalized * 14f * K;
                DiagSeg(dockS, dc - u, dc + u, 7f);
                DiagSeg(brS, new Vector2(px, floor - 12f), new Vector2(px + dist, floor - 12f), 2f);
                distS.rectTransform.anchoredPosition = new Vector2(px + dist * 0.5f, floor - 28f);
                distS.text = Mathf.Round(d.dockDistance * 100f).ToString("0") + " cm";

                // ---- assis
                float S = Mathf.Clamp(d.eyeHeightSeatedCm, 60f, 150f);
                float Sy = S * K;
                float pa = xa - 50f;
                float dist2 = Mathf.Min(Mathf.Clamp(d.dockDistance, 0.1f, 0.8f), 0.55f);
                float dockM = Mathf.Max(0.2f, S / 100f - Mathf.Clamp(d.dockSeatedDrop, 0.1f, 0.8f));
                Vector2 eyeA = new Vector2(pa, floor + Sy);
                headA.rectTransform.anchoredPosition = eyeA;
                float seat = floor + 48f * K;
                DiagSeg(floorA, new Vector2(xa - 150f, floor), new Vector2(xa + 150f, floor), 2f);
                DiagSeg(bodyA, new Vector2(pa, eyeA.y - 12f), new Vector2(pa, seat), 9f);
                DiagSeg(thigh, new Vector2(pa, seat), new Vector2(pa + 42f * K, seat), 9f);
                DiagSeg(shin, new Vector2(pa + 42f * K, seat), new Vector2(pa + 42f * K, floor + 2f), 9f);
                DiagSeg(levelA, eyeA, eyeA + new Vector2(60f, 0f), 2f);
                Vector2 dcA = new Vector2(pa + dist2 * 100f * K, floor + dockM * 100f * K);
                float dropReal = S / 100f - dockM;
                float dockAng = Mathf.Atan2(dropReal, Mathf.Max(0.05f, dist2)) * Mathf.Rad2Deg;
                float sub = Mathf.Clamp(66f - dockAng, 0f, 30f);
                float alA = Mathf.Max(8f, al - sub);
                float hitA = (eyeA.y - dcA.y) / Mathf.Max(0.05f, Mathf.Tan(alA * Mathf.Deg2Rad));
                DiagSeg(viewA, eyeA, new Vector2(pa + hitA, dcA.y), 3f);
                angA.rectTransform.anchoredPosition = eyeA + new Vector2(92f, -26f);
                angA.text = alA.ToString("0") + "\u00B0";
                Vector2 vA = eyeA - dcA;
                Vector2 uA = new Vector2(-vA.y, vA.x).normalized * 14f * K;
                DiagSeg(dockA, dcA - uA, dcA + uA, 7f);
                float bx = pa - 22f;
                DiagSeg(brA, new Vector2(bx, eyeA.y), new Vector2(bx, dcA.y), 2f);
                dropA.rectTransform.anchoredPosition = new Vector2(bx - 66f, (eyeA.y + dcA.y) * 0.5f);
                dropA.text = Mathf.Round(d.dockSeatedDrop * 100f).ToString("0") + " cm";
            });
        }

        // ================================================================== DOCK
        void BuildDock(RectTransform page)
        {
            float c = BeginPage(page, PgDock);
            float top = OpenCard(page, ref c, "Position");
            StepRow(page, ref c, "Distance devant les pieds (cm)", 10f, 50f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.dockDistance * 100f), v => { SnepEyeSettings.Current.dockDistance = v / 100f; Touch(); }, "0");
            StepRow(page, ref c, "Assis : dock sous les yeux de (cm)", 10f, 70f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.dockSeatedDrop * 100f), v => { SnepEyeSettings.Current.dockSeatedDrop = v / 100f; Touch(); }, "0");
            StepRow(page, ref c, "Debut d'apparition : tete baissee de (deg)", 30f, 90f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.dockRevealStart), v => { SnepEyeSettings.Current.dockRevealStart = v; Touch(); }, "0");
            BuildDockDiagram(page, ref c);
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Taille");
            StepRow(page, ref c, "Taille de l'interface (%, 100 = fenetres d'environ 30 cm)", 40f, 300f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.uiScale * 100f), v => { SnepEyeSettings.Current.uiScale = v / 100f; Touch(); }, "0");
            StepRow(page, ref c, "Taille du dock (%)", 50f, 200f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.dockScale * 100f), v => { SnepEyeSettings.Current.dockScale = v / 100f; Touch(); }, "0");
            StepRow(page, ref c, "Inclinaison supplementaire (deg)", -30f, 30f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.dockTilt), v => { SnepEyeSettings.Current.dockTilt = v; Touch(); }, "0");
            StepRow(page, ref c, "Taille du clavier (%)", 25f, 250f, 1f, 5f, 10f, () => Mathf.Round(SnepEyeSettings.Current.keyboardSize * 100f), v => { SnepEyeSettings.Current.keyboardSize = v / 100f; Touch(); }, "0");
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Icones du dock");
            StepRow(page, ref c, "Icones visibles en meme temps (ecrans, clavier, applications ; les autres defilent avec les fleches)", 2f, 16f, 1f, 1f, 2f, () => Mathf.Clamp(SnepEyeSettings.Current.dockMaxApps, 2, 16), v => { SnepEyeSettings.Current.dockMaxApps = Mathf.RoundToInt(v); Touch(); }, "0");
            CloseCard(page, top, ref c);

            top = OpenCard(page, ref c, "Informations sur le dock");
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Afficher l'heure", () => SnepEyeSettings.Current.dockShowClock, v => { SnepEyeSettings.Current.dockShowClock = v; Touch(); }, 600f);
            CycleRow(page, ref c, "Affichage de l'heure", 3, () => SnepEyeSettings.Current.dockClockStyle, v => { SnepEyeSettings.Current.dockClockStyle = v; Touch(); }, i => SnepEyeLoc.T(i == 0 ? "Numerique" : i == 1 ? "Analogique" : "Les deux"));
            CycleRow(page, ref c, "Cadran analogique", SnepEyeClockFace.Styles, () => SnepEyeSettings.Current.dockFaceStyle, v => { SnepEyeSettings.Current.dockFaceStyle = v; Touch(); }, i => SnepEyeLoc.T(SnepEyeClockFace.StyleNames[i]));
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Format 24 h (decoche : 12 h avec AM / PM)", () => SnepEyeSettings.Current.clock24h, v => { SnepEyeSettings.Current.clock24h = v; Touch(); }, 600f);
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Afficher les secondes", () => SnepEyeSettings.Current.clockSeconds, v => { SnepEyeSettings.Current.clockSeconds = v; Touch(); }, 600f);
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Afficher la date", () => SnepEyeSettings.Current.dockShowDate, v => { SnepEyeSettings.Current.dockShowDate = v; Touch(); }, 600f);
            CycleRow(page, ref c, "Format de la date", SnepEyeClockFmt.DateFormats.Length, () => SnepEyeSettings.Current.dateFormat, v => { SnepEyeSettings.Current.dateFormat = v; Touch(); }, i => SnepEyeClockFmt.Date(DateTime.Now, i));
            Toggle(page, 0f, Next(ref c, 48f, 12f), "Afficher la batterie du PC", () => SnepEyeSettings.Current.dockShowBattery, v => { SnepEyeSettings.Current.dockShowBattery = v; Touch(); }, 600f);
            CycleRow(page, ref c, "Affichage de la batterie", 3, () => SnepEyeSettings.Current.dockBatteryStyle, v => { SnepEyeSettings.Current.dockBatteryStyle = v; Touch(); }, i => SnepEyeLoc.T(i == 0 ? "Texte" : i == 1 ? "Icone" : "Icone, pourcentage, temps restant"));
            Para(page, ref c, "Un PC fixe n'a pas de batterie : le dock affiche alors une prise (Secteur). Rien de tout cela ne tourne quand les trois cases sont decochees.", 70f);
            CloseCard(page, top, ref c);
            Finish(PgDock, c);
        }

        // ================================================================== LANGUE
        void BuildLanguage(RectTransform page)
        {
            float c = BeginPage(page, PgLang);
            float top = OpenCard(page, ref c, "Langue de l'interface");
            langCodes.Clear();
            langCodes.Add("");
            langButtons.Add(Btn(page, 0f, Next(ref c, 48f, 12f), 520f, "Automatique (langue de Windows)", () => { SnepEyeLoc.SetLanguage(""); }, 22));
            var langs = SnepEyeLoc.Languages();
            float y = 0f;
            for (int i = 0; i < langs.Count; i++)
            {
                string code = langs[i].Key;
                if (i % 2 == 0) y = Next(ref c, 48f, 12f);
                langCodes.Add(code);
                langButtons.Add(Btn(page, (i % 2 == 0) ? -164f : 164f, y, 320f, langs[i].Value, () => { SnepEyeLoc.SetLanguage(code); }, 22));
            }
            CloseCard(page, top, ref c);
            Para(page, ref c, "Ajouter ou corriger une langue : fichier texte dans\n%APPDATA%\\SnepEye\\lang (voir le LISEZMOI),\nune ligne par texte (texte francais, fleche, traduction).", 100f);
            Finish(PgLang, c);
            refreshers.Add(() =>
            {
                string cur = SnepEyeSettings.Current.language ?? "";
                for (int i = 0; i < langButtons.Count; i++) SnepEyeTheme.SetSelected(langButtons[i], langCodes[i] == cur);
            });
        }
    }
}
