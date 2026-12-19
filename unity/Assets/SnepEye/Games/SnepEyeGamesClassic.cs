using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace SnepEye
{
    // Les jeux du Hub. Chaque jeu est une fenetre comme les autres applications : rien n'existe tant qu'elle n'est pas ouverte, et rien ne tourne
    // quand elle est fermee ou rangee. Pas de son, pas de reseau, pas de fichier : seulement l'etat de la partie en cours (et les jetons de la machine a sous).

    // ======================================================================== OUTILS COMMUNS
    static class SnepEyeGameUi
    {
        public static Color C(float r, float g, float b, float a = 1f) { return new Color(r, g, b, a); }

        /// <summary>Rectangle arrondi plein.</summary>
        public static Image Panel(Transform parent, Vector2 pos, Vector2 size, Color col)
        {
            var rt = SnepEyeVrUi.Rect(parent, "Panneau", pos, size);
            var im = rt.gameObject.AddComponent<Image>();
            im.sprite = SnepEyeGameArt.Round();
            im.type = Image.Type.Sliced;
            im.color = col;
            im.raycastTarget = false;
            return im;
        }

        /// <summary>Image sans bord arrondi (sprite facultatif : sans sprite, un carre uni).</summary>
        public static Image Pic(Transform parent, Vector2 pos, Vector2 size, Sprite sp, Color col)
        {
            var rt = SnepEyeVrUi.Rect(parent, "Image", pos, size);
            var im = rt.gameObject.AddComponent<Image>();
            im.sprite = sp;
            im.color = col;
            im.preserveAspect = sp != null;
            im.raycastTarget = false;
            return im;
        }

        /// <summary>Texte de couleur libre (les textes du theme ne gardent pas la couleur qu'on leur donne).</summary>
        public static Text Txt(Transform parent, string text, Vector2 pos, Vector2 size, int fs, Color col, bool bold = false, TextAnchor a = TextAnchor.MiddleCenter)
        {
            var rt = SnepEyeVrUi.Rect(parent, "Texte", pos, size);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = SnepEyeVrUi.GetFont();
            t.fontSize = fs;
            t.alignment = a;
            t.alignByGeometry = true;
            t.color = col;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            if (bold) t.fontStyle = FontStyle.Bold;
            return t;
        }
    }

    /// <summary>Un calcul qui tourne dans un fil a part (l'IA des echecs et des dames) : on regarde s'il est fini a chaque image, sans jamais attendre.</summary>
    sealed class SnepEyeAiJob<T>
    {
        readonly Task<T> task;
        public SnepEyeAiJob(Func<T> f) { task = Task.Run(f); }
        public bool Done { get { return task.IsCompleted; } }
        public bool Failed { get { return task.IsFaulted || task.IsCanceled; } }
        public T Result { get { return task.Result; } }
    }

    /// <summary>Un plateau de n x n cases cliquables, avec pour chaque case : fond, piece, marque (point) et texte facultatif. Se met a jour sans rien reconstruire.</summary>
    public sealed class SnepEyeBoardView
    {
        public readonly int n, rows, cols;
        readonly Image[] bg, pc, mk;
        readonly Text[] tx;
        SnepEyeBoard3D b3;     // non nul : le plateau est en 3D sur la table (aucun element 2D n'existe alors)

        SnepEyeBoardView(int rows, int cols)
        {
            this.rows = rows; this.cols = cols; this.n = cols;
            int t = rows * cols;
            bg = new Image[t]; pc = new Image[t]; mk = new Image[t]; tx = new Text[t];
        }

        /// <summary>Le plateau 3D (null en 2D) : pour y lancer des animations.</summary>
        public SnepEyeBoard3D Board3D { get { return b3; } }

        /// <summary>Clic droit sur une case (3D seulement : le bouton droit du laser).</summary>
        public Action<int> OnRightClick { set { if (b3 != null) b3.rightClick = value; } }

        /// <summary>3D : le laser entre / sort d'une case (sert a surligner toute la colonne au puissance 4).</summary>
        public Action<int, bool> OnHover { set { if (b3 != null) b3.hoverCb = value; } }

        /// <summary>2D : teinte de la piece d'une case (en 3D la piece a deja sa couleur).</summary>
        public void Tint(int i, Color c) { if (b3 == null && pc[i] != null) pc[i].color = c; }

        public bool Is3D { get { return b3 != null; } }

        /// <summary>Hauteur prise dans la fenetre par le plateau (rien en 3D).</summary>
        public float Space(float cell) { return b3 != null ? 0f : rows * cell + 8f; }

        public static SnepEyeBoardView Make3D(SnepEyeTable3D table, int n, float cell, float cx, float cz, Action<int> click)
        {
            return Make3D(table, n, n, cell, cx, cz, click);
        }

        public static SnepEyeBoardView Make3D(SnepEyeTable3D table, int rows, int cols, float cell, float cx, float cz, Action<int> click)
        {
            var v = new SnepEyeBoardView(rows, cols);
            v.b3 = table.AddBoard(rows, cols, cell, cx, cz, click);
            return v;
        }

        /// <summary>3D : vrai si les pieces du joueur sont du cote blanc (oriente les cavaliers).</summary>
        public void Facing(bool whiteNear) { if (b3 != null) b3.whiteNear = whiteNear; }

        /// <summary>'cx' : centre horizontal ; 'top' : distance depuis le haut du contenu ; la case 0 est en haut a gauche.</summary>
        public static SnepEyeBoardView Make(Transform parent, float cx, float top, float cell, int n, Action<int> click, bool text)
        {
            return Make(parent, cx, top, cell, n, n, click, text);
        }

        public static SnepEyeBoardView Make(Transform parent, float cx, float top, float cell, int rows, int cols, Action<int> click, bool text)
        {
            var v = new SnepEyeBoardView(rows, cols);
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int i = r * cols + c;
                    var rt = SnepEyeVrUi.Rect(parent, "Case", new Vector2(cx + (c - (cols - 1) * 0.5f) * cell, -(top + (r + 0.5f) * cell)), new Vector2(cell, cell));
                    var im = rt.gameObject.AddComponent<Image>();
                    im.color = Color.gray;
                    v.bg[i] = im;
                    if (click != null)
                    {
                        var b = rt.gameObject.AddComponent<Button>();
                        b.targetGraphic = im;
                        var cb = b.colors;
                        cb.normalColor = Color.white;
                        cb.highlightedColor = new Color(0.84f, 0.84f, 0.84f);
                        cb.pressedColor = new Color(0.66f, 0.66f, 0.66f);
                        cb.selectedColor = Color.white;
                        cb.disabledColor = Color.white;
                        cb.fadeDuration = 0.05f;
                        b.colors = cb;
                        int k = i;
                        b.onClick.AddListener(() => click(k));
                    }
                    var p = SnepEyeGameUi.Pic(rt, Vector2.zero, new Vector2(cell * 0.92f, cell * 0.92f), null, Color.white);
                    p.enabled = false;
                    v.pc[i] = p;
                    var m = SnepEyeGameUi.Pic(rt, Vector2.zero, new Vector2(cell * 0.3f, cell * 0.3f), SnepEyeGameArt.Disc(), Color.white);
                    m.enabled = false;
                    v.mk[i] = m;
                    if (text) v.tx[i] = SnepEyeGameUi.Txt(rt, "", Vector2.zero, new Vector2(cell, cell), Mathf.RoundToInt(cell * 0.62f), Color.white, true);
                }
            return v;
        }

        public void Bg(int i, Color c)
        {
            if (b3 != null) { b3.Bg(i, c); return; }
            bg[i].color = c;
        }

        /// <summary>'token' : la piece en 3D (SnepEyeShapes), 0 pour une case vide.</summary>
        public void Piece(int i, Sprite s, int token)
        {
            if (b3 != null) { b3.Piece(i, s == null ? 0 : token); return; }
            Piece(i, s);
        }

        /// <summary>Comme Piece, mais en 3D la piece tombe de 'dropFrom' metres au-dessus de sa case.</summary>
        public void PieceDrop(int i, Sprite s, int token, float dropFrom)
        {
            if (b3 != null) { b3.Piece(i, s == null ? 0 : token, dropFrom); return; }
            Piece(i, s);
        }

        /// <summary>Piece qui n'existe qu'en 3D (bateaux) : rien en 2D.</summary>
        public void Token(int i, int token) { if (b3 != null) b3.Piece(i, token); }

        public void Piece(int i, Sprite s)
        {
            var im = pc[i];
            if (s == null) { if (im.enabled) im.enabled = false; return; }
            if (im.sprite != s) im.sprite = s;
            if (!im.enabled) im.enabled = true;
        }

        /// <summary>Petit disque pose sur la case (coup possible, tir manque...). 'scale' : taille relative a la case.</summary>
        public void Mark(int i, Color c, float scale)
        {
            if (b3 != null) { b3.Mark(i, c, scale); return; }
            var im = mk[i];
            if (c.a <= 0f) { if (im.enabled) im.enabled = false; return; }
            im.color = c;
            var rt = (RectTransform)im.transform;
            float s = bg[i].rectTransform.sizeDelta.x * scale;
            if (Mathf.Abs(rt.sizeDelta.x - s) > 0.5f) rt.sizeDelta = new Vector2(s, s);
            if (!im.enabled) im.enabled = true;
        }

        public void Caption(int i, string s, Color c)
        {
            if (b3 != null) { b3.Caption(i, s); return; }
            if (tx[i] == null) return;
            if (tx[i].text != s) tx[i].text = s;
            tx[i].color = c;
        }
    }

    // ======================================================================== MORPION
    public sealed class SnepEyeTicTacToeApp : SnepEyeGameWindow
    {
        static readonly string[] Levels = { "Facile", "Moyen", "Imbattable" };
        readonly int[] cells = new int[9];
        readonly System.Random rnd = new System.Random();
        int level = 1, result, wins, losses, draws;
        bool pcFirst;
        float pcAt = -1f;
        SnepEyeBoardView view;
        Text status, score;

        public SnepEyeTicTacToeApp(SnepEyeDock d) : base(d, "tictactoe", "Morpion", "tictactoe", "Morpion contre le PC : trois niveaux, du facile a l'imbattable.", 540f) { }

        protected override bool UprightBoard { get { return true; } }       // le morpion se joue debout, face a toi

        protected override void GameRebuildStart() { view = null; status = null; score = null; }

        protected override void GameClosed() { pcAt = -1f; }

        void ResetState()
        {
            for (int i = 0; i < 9; i++) cells[i] = 0;
            result = 0;
            pcAt = pcFirst ? Time.unscaledTime + 0.5f : -1f;      // le PC ouvre tout seul s'il commence
        }

        protected override void GameReset() { ResetState(); }

        void NewGame()
        {
            ResetState();
            Rebuild();
        }

        protected override void GameBuild()
        {
            ViewBar();
            BtnRow(48f, 20,
                SnepEyeLoc.T("Niveau") + " : " + SnepEyeLoc.T(Levels[level]), (Action)(() => { level = (level + 1) % 3; NewGame(); }),
                SnepEyeLoc.T("Commence") + " : " + SnepEyeLoc.T(pcFirst ? "PC" : "Moi"), (Action)(() => { pcFirst = !pcFirst; NewGame(); }),
                "Nouvelle partie", (Action)NewGame);
            status = Lbl("", 40, 26, TextAnchor.MiddleCenter);
            status.fontStyle = FontStyle.Bold;
            Space(4f);
            view = NewBoard(0f, y, 130f, 3, OnCell, true, 0f, 0.07f, new Color(0.22f, 0.15f, 0.1f));
            y += view.Space(130f);
            score = Lbl("", 34, 21, TextAnchor.MiddleCenter);
            Draw();
        }

        void OnCell(int i)
        {
            if (result != 0 || pcAt > 0f || cells[i] != 0) return;
            cells[i] = 1;
            Evaluate();
            if (result == 0) pcAt = Time.unscaledTime + 0.45f;
            Draw();
        }

        protected override void GameTick()
        {
            if (pcAt > 0f && Time.unscaledTime >= pcAt)
            {
                pcAt = -1f;
                if (result != 0) return;
                int i = SnepEyeTicTacToe.Best(cells, 2, level, rnd);
                if (i >= 0) cells[i] = 2;
                Evaluate();
                Draw();
            }
        }

        void Evaluate()
        {
            int w = SnepEyeTicTacToe.Winner(cells);
            if (w == 1) { result = 1; wins++; }
            else if (w == 2) { result = 2; losses++; }
            else if (SnepEyeTicTacToe.Full(cells)) { result = 3; draws++; }
        }

        void Draw()
        {
            if (view == null) return;
            var line = SnepEyeTicTacToe.WinLine(cells);
            for (int i = 0; i < 9; i++)
            {
                bool win = line != null && (line[0] == i || line[1] == i || line[2] == i);
                view.Bg(i, win ? SnepEyeGameUi.C(0.22f, 0.5f, 0.28f) : ((i & 1) == 0 ? SnepEyeGameUi.C(0.24f, 0.28f, 0.36f) : SnepEyeGameUi.C(0.3f, 0.34f, 0.43f)));
                view.Caption(i, cells[i] == 1 ? "X" : (cells[i] == 2 ? "O" : ""), cells[i] == 1 ? SnepEyeGameUi.C(1f, 0.45f, 0.4f) : SnepEyeGameUi.C(0.5f, 0.78f, 1f));
            }
            Result(result);
            string s;
            if (result == 1) s = "Tu as gagne !";
            else if (result == 2) s = "Le PC a gagne.";
            else if (result == 3) s = "Match nul.";
            else s = pcAt > 0f ? "Le PC joue..." : "A toi de jouer (tu es X).";
            status.text = SnepEyeLoc.T(s);
            score.text = SnepEyeLoc.T("Victoires") + " " + wins + "   " + SnepEyeLoc.T("Nuls") + " " + draws + "   " + SnepEyeLoc.T("Defaites") + " " + losses;
        }
    }

    // ======================================================================== DES
    public sealed class SnepEyeDiceApp : SnepEyeGameWindow
    {
        static readonly int[] Kinds = { 2, 4, 6, 8, 10, 12, 20, 100 };
        static readonly string[] Pips = { "000010000", "100000001", "100010001", "101000101", "101010101", "101101101" };
        const float Tile = 150f;
        int sides = 6, count = 2;
        readonly int[] vals = { 1, 1, 1, 1, 1, 1 };
        readonly int[] fin = new int[6];
        readonly System.Random rnd = new System.Random();
        bool rolling, rolled;
        float rollEnd, nextFlick;
        Image[] face;
        Text[] nums;
        Image[][] pips;
        Text totalText;
        SnepEyeDice3D d3;
        readonly List<Button> kindBtns = new List<Button>();

        public SnepEyeDiceApp(SnepEyeDock d) : base(d, "dice", "Des", "dice", "Lance de 1 a 6 des : pile ou face, d4, d6, d8, d10, d12, d20 ou d100.", 600f) { }

        protected override void GameRebuildStart() { face = null; nums = null; pips = null; totalText = null; d3 = null; kindBtns.Clear(); }

        protected override void GameClosed() { rolling = false; }

        static Color Tint(int s)
        {
            switch (s)
            {
                case 2: return SnepEyeGameUi.C(0.96f, 0.78f, 0.22f);
                case 4: return SnepEyeGameUi.C(0.45f, 0.82f, 0.45f);
                case 6: return SnepEyeGameUi.C(0.96f, 0.96f, 0.94f);
                case 8: return SnepEyeGameUi.C(0.45f, 0.7f, 0.96f);
                case 10: return SnepEyeGameUi.C(0.74f, 0.55f, 0.95f);
                case 12: return SnepEyeGameUi.C(0.98f, 0.62f, 0.3f);
                case 20: return SnepEyeGameUi.C(0.95f, 0.4f, 0.4f);
                default: return SnepEyeGameUi.C(0.9f, 0.82f, 0.4f);
            }
        }

        string KindName(int k) { return k == 2 ? SnepEyeLoc.T("Piece") : "d" + k; }

        protected override void GameBuild()
        {
            ViewBar(false);
            Section("Type de de");
            for (int row = 0; row < 2; row++)
            {
                var items = new object[8];
                for (int j = 0; j < 4; j++)
                {
                    int k = Kinds[row * 4 + j];
                    items[2 * j] = KindName(k);
                    items[2 * j + 1] = (Action)(() => { sides = k; rolled = false; rolling = false; for (int i = 0; i < 6; i++) vals[i] = Mathf.Min(vals[i], sides); Layout(); Refresh(); });
                }
                var bs = BtnRow(46f, 22, items);
                for (int j = 0; j < 4; j++) { var bb = bs[j]; int k = Kinds[row * 4 + j]; kindBtns.Add(bb); int kk = k; refreshers.Add(() => SnepEyeTheme.SetSelected(bb, sides == kk)); }
            }
            SliderRow("Nombre de des", 1, 6, () => count, v => { int c = Mathf.RoundToInt(v); if (c != count) { count = c; rolled = false; rolling = false; Layout(); } }, v => Mathf.RoundToInt(v).ToString(), 50f, true);
            Space(4f);

            float areaTop = y;
            var tb = EnsureTable(new Color(0.07f, 0.33f, 0.18f));
            if (tb != null)
            {
                try { d3 = new SnepEyeDice3D(tb, Roll); }
                catch (Exception e) { Fail3D(e); d3 = null; }
            }
            if (d3 == null)
            {
            face = new Image[6]; nums = new Text[6]; pips = new Image[6][];
            for (int i = 0; i < 6; i++)
            {
                face[i] = SnepEyeGameUi.Panel(content, Vector2.zero, new Vector2(Tile, Tile), Color.white);
                var rt = face[i].rectTransform;
                nums[i] = SnepEyeGameUi.Txt(rt, "", Vector2.zero, new Vector2(Tile, Tile), 64, SnepEyeGameUi.C(0.12f, 0.12f, 0.16f), true);
                pips[i] = new Image[9];
                for (int k = 0; k < 9; k++)
                {
                    var pp = SnepEyeGameUi.Pic(rt, new Vector2((k % 3 - 1) * Tile * 0.27f, (1 - k / 3) * Tile * 0.27f), new Vector2(Tile * 0.19f, Tile * 0.19f), SnepEyeGameArt.Disc(), SnepEyeGameUi.C(0.12f, 0.12f, 0.16f));
                    pp.enabled = false;
                    pips[i][k] = pp;
                }
            }
            y += 2 * Tile + 10f + Gap;
            }
            totalText = Lbl("", 40, 28, TextAnchor.MiddleCenter);
            totalText.fontStyle = FontStyle.Bold;
            Btn("Lancer", Roll, 66f, 32);
            areaTopY = areaTop;
            Layout();
        }

        float areaTopY;

        /// <summary>Place et montre seulement les des utilises, centres ligne par ligne (3 par ligne).</summary>
        void Layout()
        {
            if (d3 != null) d3.Setup(sides, count, vals, Tint(sides));
            if (face == null) { Faces(); return; }
            for (int i = 0; i < 6; i++)
            {
                bool on = i < count;
                face[i].gameObject.SetActive(on);
                if (!on) continue;
                int row = i / 3, inRow = row == 0 ? Mathf.Min(3, count) : count - 3;
                float x = (i % 3 - (inRow - 1) * 0.5f) * (Tile + 14f);
                face[i].rectTransform.anchoredPosition = new Vector2(x, -(areaTopY + Tile * 0.5f + row * (Tile + 10f)));
                face[i].rectTransform.localRotation = Quaternion.identity;
            }
            Faces();
        }

        void Faces()
        {
            if (face != null) FaceTiles();
            if (totalText == null) return;
            if (!rolled || rolling) { totalText.text = ""; return; }
            int sum = 0, piles = 0;
            for (int i = 0; i < count; i++) { sum += vals[i]; if (vals[i] == 1) piles++; }
            if (sides == 2) totalText.text = SnepEyeLoc.T("Pile") + " : " + piles + "   " + SnepEyeLoc.T("Face") + " : " + (count - piles);
            else totalText.text = count > 1 ? SnepEyeLoc.T("Total") + " : " + sum : "";
        }

        void FaceTiles()
        {
            for (int i = 0; i < count; i++)
            {
                face[i].color = Tint(sides);
                int v = Mathf.Clamp(vals[i], 1, sides);
                bool dark = sides == 8 || sides == 20 || sides == 10;
                nums[i].color = dark ? Color.white : SnepEyeGameUi.C(0.12f, 0.12f, 0.16f);
                if (sides == 6)
                {
                    nums[i].text = "";
                    string mask = Pips[v - 1];
                    for (int k = 0; k < 9; k++) pips[i][k].enabled = mask[k] == '1';
                }
                else
                {
                    for (int k = 0; k < 9; k++) pips[i][k].enabled = false;
                    nums[i].text = sides == 2 ? SnepEyeLoc.T(v == 1 ? "Pile" : "Face") : v.ToString();
                    nums[i].fontSize = sides == 2 ? 40 : (sides == 100 ? 56 : 68);
                }
            }
        }

        void Roll()
        {
            for (int i = 0; i < count; i++) fin[i] = rnd.Next(1, sides + 1);
            rolling = true; rolled = true;
            rollEnd = Time.unscaledTime + (d3 != null ? 1.12f : 0.85f);
            nextFlick = 0f;
            if (d3 != null) { d3.Roll(fin, Time.unscaledTime, 1.1f); Faces(); }
        }

        protected override void GameTick()
        {
            if (!rolling) return;
            float now = Time.unscaledTime;
            if (now >= rollEnd)
            {
                rolling = false;
                for (int i = 0; i < count; i++) { vals[i] = fin[i]; if (face != null) face[i].rectTransform.localRotation = Quaternion.identity; }
                Faces();
            }
            else if (face != null && now >= nextFlick)
            {
                nextFlick = now + 0.07f;
                for (int i = 0; i < count; i++)
                {
                    vals[i] = rnd.Next(1, sides + 1);
                    face[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, rnd.Next(-9, 10));
                }
                Faces();
            }
        }
    }

    // ======================================================================== MACHINE A SOUS
    public sealed class SnepEyeSlotsApp : SnepEyeGameWindow
    {
        // cerise, citron, cloche, etoile, diamant, sept
        static readonly int[] Weight = { 30, 25, 18, 12, 9, 6 };
        static readonly int[] Pay = { 6, 10, 16, 30, 60, 150 };
        static readonly int[] Bets = { 1, 5, 10 };
        static readonly float[] StopAt = { 1.1f, 1.6f, 2.1f };
        const string Prefs = "snepeye_slots_credits";
        const float Pitch = 84f, Sym = 80f;

        readonly System.Random rnd = new System.Random();
        readonly int[] result = new int[3];
        readonly int[][] rows = { new int[3], new int[3], new int[3] };     // [rouleau][haut, milieu, bas]
        readonly bool[] stopped = { true, true, true };
        readonly float[] nextStep = new float[3], popAt = { -9f, -9f, -9f };
        int credits = 100, betIdx;
        bool spinning;
        float spinStart, winUntil, leverUntil;
        int lastWin, bannerId;
        string message = "";
        Image[][] syms;
        Image[] bulbs;
        Image ball;
        SnepEyeSlots3D s3;
        Text creditText, msgText;
        Button rechargeBtn;
        readonly List<Button> betBtns = new List<Button>();

        public SnepEyeSlotsApp(SnepEyeDock d) : base(d, "slots", "Machine a sous", "slots", "Une machine a sous cartoon avec des jetons virtuels : aucun argent, juste pour le fun.", 640f)
        {
            credits = PlayerPrefs.GetInt(Prefs, 100);
            for (int r = 0; r < 3; r++) for (int k = 0; k < 3; k++) rows[r][k] = RandSymbol();
        }

        protected override void GameRebuildStart() { machineTop = -1f; s3 = null; syms = null; bulbs = null; ball = null; creditText = null; msgText = null; rechargeBtn = null; betBtns.Clear(); }

        protected override void GameClosed() { spinning = false; snd.StopWhirr(); }

        /// <summary>Fenetre reduite ou fermee en plein tirage : on ne perd pas la mise, le tirage est termine et le gain verse tout de suite (sans spectacle).</summary>
        protected override void GameHidden()
        {
            if (!spinning) return;
            spinning = false;
            for (int r = 0; r < 3; r++) if (!stopped[r]) { stopped[r] = true; rows[r][1] = result[r]; }
            lastWin = Mult() * Bets[betIdx];
            winUntil = 0f;
            if (lastWin > 0) { credits += lastWin; Save(); message = SnepEyeLoc.F("Gagne ! +{0} jetons", lastWin); }
            else message = "Perdu... retente ta chance !";
        }

        int Mult()
        {
            int a = result[0], b = result[1], c = result[2];
            if (a == b && b == c) return Pay[a];
            int cherries = (a == 0 ? 1 : 0) + (b == 0 ? 1 : 0) + (c == 0 ? 1 : 0);
            return cherries == 2 ? 2 : 0;
        }

        static readonly Color Gold = new Color(1f, 0.86f, 0.25f);

        int RandSymbol()
        {
            int total = 0;
            for (int i = 0; i < Weight.Length; i++) total += Weight[i];
            int r = rnd.Next(total);
            for (int i = 0; i < Weight.Length; i++) { r -= Weight[i]; if (r < 0) return i; }
            return 0;
        }

        protected override void GameBuild()
        {
            ViewBar();
            var tb = EnsureTable(new Color(0.15f, 0.15f, 0.18f));
            if (tb != null)
            {
                try
                {
                    var mid = new int[3];
                    for (int r = 0; r < 3; r++) mid[r] = rows[r][1];
                    s3 = new SnepEyeSlots3D(tb, Spin, mid);
                }
                catch (Exception e) { Fail3D(e); s3 = null; }
            }
            if (s3 == null) BuildMachine2D();
            BuildControls();
        }

        void BuildMachine2D()
        {
            var gold = SnepEyeGameUi.C(0.96f, 0.74f, 0.16f);
            float top = y, cx = -30f;
            SnepEyeGameUi.Panel(content, new Vector2(cx, -(top + 215f)), new Vector2(504f, 430f), gold);
            SnepEyeGameUi.Panel(content, new Vector2(cx, -(top + 215f)), new Vector2(480f, 408f), SnepEyeGameUi.C(0.82f, 0.13f, 0.2f));
            bulbs = new Image[11];
            for (int i = 0; i < bulbs.Length; i++)
                bulbs[i] = SnepEyeGameUi.Pic(content, new Vector2(cx + (i - 5) * 38f, -(top + 24f)), new Vector2(18f, 18f), SnepEyeGameArt.Disc(), gold);
            SnepEyeGameUi.Txt(content, "JACKPOT", new Vector2(cx, -(top + 62f)), new Vector2(420f, 48f), 40, gold, true);
            SnepEyeGameUi.Panel(content, new Vector2(cx, -(top + 232f)), new Vector2(456f, 284f), SnepEyeGameUi.C(0.16f, 0.07f, 0.1f));
            syms = new Image[3][];
            for (int r = 0; r < 3; r++)
            {
                float rx = cx + (r - 1) * 150f;
                SnepEyeGameUi.Panel(content, new Vector2(rx, -(top + 232f)), new Vector2(140f, 268f), SnepEyeGameUi.C(0.98f, 0.96f, 0.9f));
                syms[r] = new Image[3];
                for (int k = 0; k < 3; k++)
                    syms[r][k] = SnepEyeGameUi.Pic(content, new Vector2(rx, -(top + 232f + (k - 1) * Pitch)), new Vector2(Sym, Sym), SnepEyeGameArt.Slot(rows[r][k]), Color.white);
            }
            SnepEyeGameUi.Pic(content, new Vector2(cx, -(top + 232f)), new Vector2(440f, 4f), null, SnepEyeGameUi.C(1f, 0.15f, 0.15f, 0.6f));
            // levier : un baton et une boule rouge qui descend quand on lance
            SnepEyeGameUi.Panel(content, new Vector2(255f, -(top + 250f)), new Vector2(14f, 150f), SnepEyeGameUi.C(0.7f, 0.7f, 0.74f));
            SnepEyeGameUi.Panel(content, new Vector2(255f, -(top + 330f)), new Vector2(40f, 30f), SnepEyeGameUi.C(0.45f, 0.45f, 0.5f));
            ball = SnepEyeGameUi.Pic(content, new Vector2(255f, -(top + 160f)), new Vector2(46f, 46f), SnepEyeGameArt.Disc(), SnepEyeGameUi.C(0.9f, 0.12f, 0.16f));
            y += 430f + Gap;
        }

        void BuildControls()
        {
            msgText = Lbl("", 44, 28, TextAnchor.MiddleCenter);
            msgText.fontStyle = FontStyle.Bold;
            creditText = Lbl("", 34, 24, TextAnchor.MiddleCenter);

            var items = new object[8];
            for (int i = 0; i < 3; i++) { int k = i; items[2 * i] = SnepEyeLoc.T("Mise") + " " + Bets[i]; items[2 * i + 1] = (Action)(() => { betIdx = k; Refresh(); }); }
            items[6] = "Recharger"; items[7] = (Action)(() => { if (credits < Bets[betIdx]) { credits += 100; Save(); message = "100 jetons offerts."; Draw(); Refresh(); } });
            var bs = BtnRow(50f, 21, items);
            for (int i = 0; i < 3; i++) { var bb = bs[i]; int k = i; betBtns.Add(bb); refreshers.Add(() => SnepEyeTheme.SetSelected(bb, betIdx == k)); }
            rechargeBtn = bs[3];
            refreshers.Add(() => { if (rechargeBtn != null) rechargeBtn.interactable = credits < Bets[betIdx]; });
            Btn("Lancer", Spin, 66f, 32);
            SliderRow("Volume", 0f, 1f, () => SoundVolume, v => SoundVolume = v, Pct, 50f);

            // table des gains
            Section("Gains (trois identiques au milieu)");
            float cy = RowY(50f);
            float cw = IW / 6f;
            for (int i = 0; i < 6; i++)
            {
                float x = -IW * 0.5f + cw * (i + 0.5f);
                SnepEyeGameUi.Pic(content, new Vector2(x - 20f, cy), new Vector2(40f, 40f), SnepEyeGameArt.Slot(i), Color.white);
                SnepEyeGameUi.Txt(content, "x" + Pay[i], new Vector2(x + 24f, cy), new Vector2(60f, 40f), 22, Color.white, true);
            }
            Para("Deux cerises : x2. Les jetons sont virtuels et ne valent rien : aucun argent reel n'est en jeu.", 44, 18);
            for (int r = 0; r < 3; r++) ShowReel(r);
            Draw();
        }

        void Save() { PlayerPrefs.SetInt(Prefs, credits); }

        void Spin()
        {
            if (spinning) return;
            int bet = Bets[betIdx];
            if (credits < bet) { message = "Pas assez de jetons."; Draw(); Refresh(); return; }
            credits -= bet;
            Save();
            for (int r = 0; r < 3; r++) { result[r] = RandSymbol(); stopped[r] = false; nextStep[r] = 0f; }
            spinning = true;
            spinStart = Time.unscaledTime;
            leverUntil = spinStart + 0.35f;
            if (s3 != null) s3.Spin(result, StopAt, spinStart);
            ClearBanner();
            Play(SnepEyeGameSound.Id.Lever);
            snd.on = SoundOn; snd.volume = SoundVolume;
            snd.StartWhirr();
            message = "";
            winUntil = 0f;
            Draw();
            Refresh();
        }

        void ShowReel(int r)
        {
            if (syms == null) return;
            for (int k = 0; k < 3; k++)
            {
                var im = syms[r][k];
                im.sprite = SnepEyeGameArt.Slot(rows[r][k]);
                im.color = k == 1 ? Color.white : new Color(1f, 1f, 1f, 0.5f);
            }
        }

        void Tick3D()
        {
            float now = Time.unscaledTime;
            if (spinning)
            {
                float t = now - spinStart;
                bool all = true;
                for (int r = 0; r < 3; r++)
                {
                    if (!stopped[r] && t >= StopAt[r]) { stopped[r] = true; rows[r][1] = result[r]; rows[r][0] = RandSymbol(); rows[r][2] = RandSymbol(); Play(SnepEyeGameSound.Id.Clack, 0.9f); }
                    if (!stopped[r]) all = false;
                }
                if (all) EndSpin(now);
            }
            s3.Blink = spinning || winUntil > now;
        }

        protected override void GameTick()
        {
            if (s3 != null) { Tick3D(); return; }
            if (syms == null) return;
            float now = Time.unscaledTime;
            if (spinning)
            {
                float t = now - spinStart;
                bool allStopped = true;
                for (int r = 0; r < 3; r++)
                {
                    if (stopped[r]) continue;
                    if (t >= StopAt[r])
                    {
                        stopped[r] = true;
                        rows[r][1] = result[r];
                        rows[r][0] = RandSymbol();
                        rows[r][2] = RandSymbol();
                        popAt[r] = now;
                        Play(SnepEyeGameSound.Id.Clack, 0.9f);
                        ShowReel(r);
                        continue;
                    }
                    allStopped = false;
                    if (now >= nextStep[r])
                    {
                        float slow = Mathf.Clamp01((t - (StopAt[r] - 0.7f)) / 0.7f);      // le rouleau ralentit avant de s'arreter
                        nextStep[r] = now + Mathf.Lerp(0.06f, 0.3f, slow * slow);
                        rows[r][2] = rows[r][1]; rows[r][1] = rows[r][0]; rows[r][0] = RandSymbol();
                        ShowReel(r);
                    }
                }
                if (allStopped) EndSpin(now);
            }
            // petit rebond du symbole quand le rouleau s'arrete
            for (int r = 0; r < 3; r++)
            {
                float a = (now - popAt[r]) / 0.25f;
                float s = a >= 0f && a < 1f ? 1f + 0.22f * (1f - a) * (1f - a) : 1f;
                var rt = syms[r][1].rectTransform;
                if (Mathf.Abs(rt.localScale.x - s) > 0.001f) rt.localScale = new Vector3(s, s, 1f);
            }
            // levier
            if (ball != null)
            {
                float lv = leverUntil > now ? 1f - (leverUntil - now) / 0.35f : 1f;
                float down = lv < 0.5f ? lv * 2f : (1f - lv) * 2f;
                var brt = ball.rectTransform;
                var p = brt.anchoredPosition;
                float baseY = -(topOfMachine() + 160f);
                brt.anchoredPosition = new Vector2(p.x, baseY - 70f * Mathf.Clamp01(down));
            }
            // ampoules : elles clignotent pendant le tirage et apres un gain
            if (bulbs != null)
            {
                bool blink = spinning || winUntil > now;
                var gold = SnepEyeGameUi.C(0.96f, 0.74f, 0.16f);
                var white = SnepEyeGameUi.C(1f, 0.97f, 0.8f);
                int phase = Mathf.FloorToInt(now * 6f);
                for (int i = 0; i < bulbs.Length; i++) bulbs[i].color = blink ? (((i + phase) & 1) == 0 ? white : SnepEyeGameUi.C(0.9f, 0.3f, 0.1f)) : gold;
            }
        }

        float machineTop = -1f;
        float topOfMachine()
        {
            if (machineTop < 0f && bulbs != null) machineTop = -bulbs[0].rectTransform.anchoredPosition.y - 24f;
            return machineTop;
        }

        void EndSpin(float now)
        {
            spinning = false;
            int mult = Mult();
            int bet = Bets[betIdx];
            lastWin = mult * bet;
            if (lastWin > 0)
            {
                credits += lastWin;
                Save();
                message = SnepEyeLoc.F("Gagne ! +{0} jetons", lastWin);
                winUntil = now + 2f;
                Celebrate(mult, now);
            }
            else
            {
                message = "Perdu... retente ta chance !";
                snd.StopWhirr();
                if (s3 != null) Banner(++bannerId, SnepEyeLoc.T("Perdu"), new Color(0.72f, 0.8f, 0.97f), new Vector3(0f, 0.5f, 0.02f), 0.2f);
            }
            Draw();
            Refresh();
        }

        /// <summary>Gain : jingle, jet de pieces, confettis, machine qui tremble et banniere. Plus le gain est gros, plus c'est long et fourni (niveau 1 a 4).</summary>
        void Celebrate(int mult, float now)
        {
            int tier = mult >= 150 ? 4 : (mult >= 60 ? 3 : (mult >= 16 ? 2 : 1));
            if (Bets[betIdx] == 10 && tier < 4) tier++;       // gros pari : plus gros spectacle
            snd.StopWhirr();
            Play(tier == 1 ? SnepEyeGameSound.Id.Win1 : (tier == 2 ? SnepEyeGameSound.Id.Win2 : (tier == 3 ? SnepEyeGameSound.Id.Win3 : SnepEyeGameSound.Id.Win4)));
            winUntil = now + 1.5f + tier * 1.2f;
            if (s3 == null || table == null) return;
            try
            {
                var f = table.Festive;
                f.OnCoins = snd.Coins;
                f.Show(tier, s3.Chute, s3.CannonL, s3.CannonR, now, FloorDrop);
                s3.Shake(0.6f + tier * 0.5f, 0.004f + tier * 0.0015f, now);
                string head = tier >= 4 ? "JACKPOT !" : (tier == 3 ? "SUPER GAIN !" : "Gagne !");
                Banner(++bannerId, SnepEyeLoc.T(head) + "  +" + lastWin, Gold, new Vector3(0f, 0.56f, 0.02f), 0.2f + tier * 0.06f);
            }
            catch (Exception e) { Debug.LogWarning("SnepEye : spectacle impossible : " + e.Message); }
        }

        void Draw()
        {
            if (creditText == null) return;
            creditText.text = SnepEyeLoc.T("Jetons") + " : " + credits;
            msgText.text = SnepEyeLoc.T(message);
            msgText.color = lastWin > 0 && winUntil > Time.unscaledTime ? SnepEyeGameUi.C(1f, 0.85f, 0.2f) : Color.white;
        }
    }

    // ======================================================================== BATAILLE NAVALE
    public sealed class SnepEyeBattleshipApp : SnepEyeGameWindow
    {
        const float Cell = 36f;
        readonly System.Random rnd = new System.Random();
        readonly SnepEyeFleet mine = new SnepEyeFleet(), theirs = new SnepEyeFleet();
        SnepEyeNavalAi ai;
        int phase;                 // 1 : bataille (elle commence des l'ouverture), 2 : fini
        int moves;                 // tirs du joueur : tant que c'est 0, la flotte peut encore etre melangee
        bool playerTurn = true, iWon;
        float pcAt = -1f;
        string myShot = "", pcShot = "";
        SnepEyeBoardView enemyView, ownView;
        Text status, shots, count;
        SnepEyeBattleFx fx;                  // tirs animes (3D seulement)
        // La partie avance tout de suite ; l'animation ne fait que retarder l'AFFICHAGE du resultat jusqu'a l'impact.
        readonly bool[] pendE = new bool[100], pendO = new bool[100];   // tirs en vol : case pas encore revelee
        readonly List<Action> flights = new List<Action>();             // revelations en attente (pour tout finir si la fenetre se reconstruit)
        readonly int[] lvEnemy = new int[100], lvOwn = new int[100];

        public SnepEyeBattleshipApp(SnepEyeDock d) : base(d, "battleship", "Bataille navale", "ship", "Bataille navale contre le PC : place ta flotte et coule la sienne.", 840f)
        {
            Shuffle();
        }

        protected override void GameRebuildStart() { fx = null; FinishPending(); enemyView = null; ownView = null; status = null; shots = null; count = null; }

        protected override void GameClosed() { fx = null; FinishPending(); }

        protected override void GameHidden() { fx = null; FinishPending(); }

        /// <summary>La fenetre se reconstruit ou se ferme avec des tirs en vol : on montre tout de suite leur resultat, sans animation.</summary>
        void FinishPending()
        {
            var l = flights.ToArray();
            flights.Clear();
            for (int i = 0; i < l.Length; i++) l[i]();
        }

        void Shuffle() { mine.PlaceRandom(rnd); }

        /// <summary>Nouvelle bataille : flottes tirees au hasard et c'est tout de suite a toi de tirer (rien a lancer).</summary>
        void ResetState()
        {
            Shuffle();
            theirs.PlaceRandom(rnd);
            ai = new SnepEyeNavalAi(rnd);
            FinishPending();
            phase = 1; playerTurn = true; iWon = false; pcAt = -1f; myShot = ""; pcShot = ""; moves = 0;
        }

        protected override void GameReset() { ResetState(); }

        void NewGame()
        {
            ResetState();
            Rebuild();
        }

        protected override void GameBuild()
        {
            ViewBar();
            BtnRow(48f, 20, "Nouvelle partie", (Action)NewGame, "Melanger ma flotte", (Action)(() => { if (moves == 0 && phase == 1) { Shuffle(); Draw(); } }));
            status = Lbl("", 40, 26, TextAnchor.MiddleCenter);
            status.fontStyle = FontStyle.Bold;
            shots = Lbl("", 30, 20, TextAnchor.MiddleCenter);
            Space(4f);
            float labY = y;
            if (!Is3D) SnepEyeVrUi.Label(content, SnepEyeLoc.T("Flotte ennemie") + "  (" + SnepEyeLoc.T("touche pour tirer") + ")", new Vector2(-210f, -(labY + 15f)), new Vector2(390f, 30f), 20, TextAnchor.MiddleCenter);
            if (!Is3D) SnepEyeVrUi.Label(content, SnepEyeLoc.T("Ma flotte"), new Vector2(210f, -(labY + 15f)), new Vector2(390f, 30f), 20, TextAnchor.MiddleCenter);
            if (!Is3D) y += 34f;
            var sea = new Color(0.1f, 0.14f, 0.2f);
            enemyView = NewBoard(-210f, y, Cell, 10, OnEnemyCell, false, -0.12f, 0.032f, sea);
            ownView = NewBoard(210f, y, Cell, 10, null, false, 0.2f, 0.022f, sea);
            if (enemyView.Is3D && table != null)
            {
                table.AddLabel(null, new Vector3(-0.12f, 0.03f, 0.19f), 0.16f, 44, Color.white, false).Set(SnepEyeLoc.T("Flotte ennemie"), Color.white);
                table.AddLabel(null, new Vector3(0.2f, 0.03f, 0.14f), 0.12f, 44, Color.white, false).Set(SnepEyeLoc.T("Ma flotte"), Color.white);
            }
            fx = null;
            if (enemyView.Is3D && ownView.Is3D && table != null)
            {
                try
                {
                    fx = new SnepEyeBattleFx(table, enemyView.Board3D, ownView.Board3D, (id, v) => Play(id, v));
                    table.AddTick(fx.Tick);
                }
                catch (Exception e) { Debug.LogWarning("SnepEye : animations de tir impossibles : " + e.Message); fx = null; }
            }
            y += enemyView.Space(Cell);
            count = Lbl("", 32, 20, TextAnchor.MiddleCenter);
            Draw();
        }

        void OnEnemyCell(int i)
        {
            if (phase != 1 || !playerTurn || theirs.shot[i]) return;
            moves++;
            int sunk;
            int res = theirs.Shoot(i, out sunk);
            playerTurn = false;
            if (theirs.AllSunk) { phase = 2; iWon = true; }
            else pcAt = Time.unscaledTime + (fx != null ? 0.9f : 0.7f);
            Shoot(true, i, res, sunk, res == 2 ? ShipCells(theirs, sunk) : null);
        }

        /// <summary>Le resultat est deja applique a la partie ; ici on lance l'animation et on retarde seulement ce qui se voit (case, texte) jusqu'a l'impact. Le vol est le meme que le tir touche ou non.</summary>
        void Shoot(bool mineShot, int i, int res, int sunk, int[] cells)
        {
            string txt = ShotText(res, sunk);
            var pend = mineShot ? pendE : pendO;
            bool done = false;
            Action reveal = null;
            reveal = () =>
            {
                if (done) return;
                done = true;
                pend[i] = false;
                flights.Remove(reveal);
                if (mineShot) myShot = txt; else pcShot = txt;
            };
            var f = fx;
            if (f == null) { reveal(); Draw(); return; }
            pend[i] = true;
            flights.Add(reveal);
            f.Launch(mineShot, i, () =>
            {
                if (done) return;
                reveal();
                f.Impact(mineShot, i, res, cells);
                Draw();
            });
            Draw();
        }

        static int[] ShipCells(SnepEyeFleet f, int k)
        {
            var l = new List<int>();
            if (k >= 0) for (int j = 0; j < f.ship.Length; j++) if (f.ship[j] == k) l.Add(j);
            return l.ToArray();
        }

        static string ShotText(int res, int sunk)
        {
            if (res == 0) return SnepEyeLoc.T("a l'eau");
            if (res == 1) return SnepEyeLoc.T("touche !");
            return SnepEyeLoc.F("coule : {0} !", SnepEyeLoc.T(SnepEyeFleet.Names[Mathf.Clamp(sunk, 0, 4)]));
        }

        protected override void GameTick()
        {
            if (pcAt > 0f && Time.unscaledTime >= pcAt)
            {
                pcAt = -1f;
                if (phase != 1) return;
                int i = ai.Next();
                if (i < 0) return;
                int sunk;
                int res = mine.Shoot(i, out sunk);
                ai.Report(i, res, mine, sunk);
                if (mine.AllSunk) { phase = 2; iWon = false; }
                else playerTurn = true;
                Shoot(false, i, res, sunk, res == 2 ? ShipCells(mine, sunk) : null);
            }
        }

        static readonly Color Water = new Color(0.12f, 0.3f, 0.48f), Hull = new Color(0.55f, 0.6f, 0.67f), Hit = new Color(0.85f, 0.28f, 0.2f), Sunk = new Color(0.45f, 0.08f, 0.08f), Splash = new Color(0.88f, 0.94f, 1f, 0.9f), Fire = new Color(1f, 0.8f, 0.1f, 1f);

        /// <summary>Case tiree ET deja revelee (le tir en vol n'est pas encore visible).</summary>
        static bool Seen(SnepEyeFleet f, bool[] pend, int i) { return f.shot[i] && !pend[i]; }

        /// <summary>Cases du navire k encore intactes aux yeux du joueur (un tir en vol compte comme intact).</summary>
        static int SeenLeft(SnepEyeFleet f, bool[] pend, int k)
        {
            int n = 0;
            for (int j = 0; j < f.ship.Length; j++) if (f.ship[j] == k && !Seen(f, pend, j)) n++;
            return n;
        }

        void Draw()
        {
            if (enemyView == null) return;
            bool anyFlying = false;
            int afloatMine = 0, afloatTheirs = 0;
            for (int k = 0; k < mine.left.Length; k++) if (SeenLeft(mine, pendO, k) > 0) afloatMine++;
            for (int k = 0; k < theirs.left.Length; k++) if (SeenLeft(theirs, pendE, k) > 0) afloatTheirs++;
            for (int i = 0; i < 100; i++)
            {
                if (pendE[i] || pendO[i]) anyFlying = true;
                // flotte ennemie : on ne voit que ce qu'on a touche
                int k = theirs.ship[i];
                if (Seen(theirs, pendE, i))
                {
                    if (k < 0) { enemyView.Bg(i, Water); enemyView.Token(i, 0); enemyView.Mark(i, Splash, 0.3f); }
                    else if (SeenLeft(theirs, pendE, k) == 0) { enemyView.Bg(i, Sunk); enemyView.Token(i, SnepEyeShapes.TokShipSunk); enemyView.Mark(i, SnepEyeGameUi.C(0.1f, 0.1f, 0.1f, 0.8f), 0.5f); }
                    else { enemyView.Bg(i, Hit); enemyView.Token(i, SnepEyeShapes.TokShipHit); enemyView.Mark(i, Fire, 0.45f); }
                }
                else { enemyView.Bg(i, Water); enemyView.Token(i, 0); enemyView.Mark(i, Color.clear, 0f); }
                // ma flotte : tout est visible
                int m = mine.ship[i];
                if (Seen(mine, pendO, i))
                {
                    if (m < 0) { ownView.Bg(i, Water); ownView.Token(i, 0); ownView.Mark(i, Splash, 0.3f); }
                    else if (SeenLeft(mine, pendO, m) == 0) { ownView.Bg(i, Sunk); ownView.Token(i, SnepEyeShapes.TokShipSunk); ownView.Mark(i, SnepEyeGameUi.C(0.1f, 0.1f, 0.1f, 0.8f), 0.5f); }
                    else { ownView.Bg(i, Hit); ownView.Token(i, SnepEyeShapes.TokShipHit); ownView.Mark(i, Fire, 0.45f); }
                }
                else { ownView.Bg(i, m >= 0 ? Hull : Water); ownView.Token(i, m >= 0 ? SnepEyeShapes.TokShip : 0); ownView.Mark(i, Color.clear, 0f); }
            }
            if (fx != null)
            {
                // seuls les navires touches mais pas coules fument ; un navire coule ne fume plus
                for (int i = 0; i < 100; i++)
                {
                    int k = theirs.ship[i];
                    lvEnemy[i] = Seen(theirs, pendE, i) && k >= 0 && SeenLeft(theirs, pendE, k) > 0 ? 1 : 0;
                    int m = mine.ship[i];
                    lvOwn[i] = Seen(mine, pendO, i) && m >= 0 && SeenLeft(mine, pendO, m) > 0 ? 1 : 0;
                }
                fx.SetBurning(lvEnemy, lvOwn);
            }
            Result(phase == 2 && !anyFlying ? (iWon ? 1 : 2) : 0);
            string s;
            if (phase == 2) s = anyFlying ? "Dernier tir..." : (iWon ? "Victoire ! Toute la flotte ennemie est coulee." : "Defaite : ta flotte est coulee.");
            else s = playerTurn ? (moves == 0 ? "A toi de tirer ! Tu peux encore melanger ta flotte." : "A toi de tirer !") : "Le PC vise...";
            status.text = SnepEyeLoc.T(s);
            string line = "";
            if (myShot.Length > 0) line += SnepEyeLoc.T("Toi") + " : " + myShot;
            if (pcShot.Length > 0) line += (line.Length > 0 ? "     " : "") + SnepEyeLoc.T("PC") + " : " + pcShot;
            shots.text = line;
            count.text = SnepEyeLoc.T("Navires restants") + " - " + SnepEyeLoc.T("toi") + " : " + afloatMine + "    PC : " + afloatTheirs;
        }
    }

    // ======================================================================== ECHECS
    public sealed class SnepEyeChessApp : SnepEyeGameWindow
    {
        static readonly string[] Levels = { "Facile", "Moyen", "Fort" };
        static readonly int[] SpriteOf = { 0, 0, 2, 3, 1, 4, 5 };    // code du moteur -> dessin (pion, tour, cavalier, fou, dame, roi)
        const float Cell = 62f;
        SnepEyeChess game = SnepEyeChess.Start();
        readonly List<SnepEyeChess> history = new List<SnepEyeChess>();
        readonly int[] legal = new int[256];
        int nLegal, level = 1, playerSide = 1, selected = -1, lastFrom = -1, lastTo = -1, status;
        SnepEyeAiJob<int> job;
        SnepEyeChessAi ai;
        float aiStart;
        SnepEyeBoardView view;
        Text statusText;

        public SnepEyeChessApp(SnepEyeDock d) : base(d, "chess", "Echecs", "chess", "Echecs contre le PC : toutes les regles, trois niveaux, tu peux jouer les blancs ou les noirs.", 560f)
        {
            nLegal = game.LegalMoves(legal);
        }

        protected override void GameRebuildStart() { view = null; statusText = null; }

        protected override void GameClosed() { Cancel(); }

        void Cancel() { if (ai != null) ai.cancel = true; ai = null; job = null; }

        void ResetState()
        {
            Cancel();
            game = SnepEyeChess.Start();
            history.Clear();
            selected = -1; lastFrom = lastTo = -1; status = 0;
            nLegal = game.LegalMoves(legal);
            if (game.side != playerSide) StartAi();       // le PC ouvre tout seul si tu joues les noirs
        }

        protected override void GameReset() { ResetState(); }

        void NewGame()
        {
            ResetState();
            Rebuild();
        }

        void StartAi()
        {
            Cancel();
            var a = new SnepEyeChessAi(game, Environment.TickCount);
            int lv = level;
            ai = a;
            job = new SnepEyeAiJob<int>(() => a.Think(lv));
            aiStart = Time.unscaledTime;
        }

        int Map(int i) { int r = i >> 3, c = i & 7; return playerSide == 1 ? (7 - r) * 8 + c : r * 8 + (7 - c); }

        protected override void GameBuild()
        {
            ViewBar();
            BtnRow(48f, 20,
                SnepEyeLoc.T("Niveau") + " : " + SnepEyeLoc.T(Levels[level]), (Action)(() => { level = (level + 1) % 3; Rebuild(); }),
                SnepEyeLoc.T("Je joue") + " : " + SnepEyeLoc.T(playerSide == 1 ? "Blancs" : "Noirs"), (Action)(() => { playerSide = -playerSide; NewGame(); }),
                "Nouvelle partie", (Action)NewGame);
            statusText = Lbl("", 40, 25, TextAnchor.MiddleCenter);
            statusText.fontStyle = FontStyle.Bold;
            Space(2f);
            view = NewBoard(0f, y, Cell, 8, OnCell, false, 0f, 0.05f, new Color(0.22f, 0.15f, 0.1f));
            view.Facing(playerSide == 1);
            y += view.Space(Cell);
            BtnRow(46f, 20, "Annuler mon dernier coup", (Action)Undo);
            Draw();
        }

        void Undo()
        {
            if (history.Count == 0) return;
            Cancel();
            game = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            selected = -1; lastFrom = lastTo = -1; status = 0;
            nLegal = game.LegalMoves(legal);
            Draw();
        }

        bool MyTurn { get { return status == 0 && game.side == playerSide && job == null; } }

        void OnCell(int vi)
        {
            if (!MyTurn) return;
            int sq = Map(vi), p = game.b[sq];
            if (selected >= 0)
            {
                for (int k = 0; k < nLegal; k++)
                {
                    int m = legal[k], pr = SnepEyeChess.Promo(m);
                    if (SnepEyeChess.From(m) == selected && SnepEyeChess.To(m) == sq && (pr == 0 || pr == 5)) { PlayMine(m); return; }
                }
            }
            selected = (p != 0 && (p > 0) == (playerSide > 0) && sq != selected) ? sq : -1;
            Draw();
        }

        void PlayMine(int m)
        {
            history.Add(game.Clone());
            if (history.Count > 200) history.RemoveAt(0);
            Apply(m);
        }

        void Apply(int m)
        {
            game.Play(m);
            lastFrom = SnepEyeChess.From(m); lastTo = SnepEyeChess.To(m);
            selected = -1;
            status = game.Status();
            nLegal = game.LegalMoves(legal);
            if (status == 0 && game.side != playerSide) StartAi();
            Draw();
        }

        protected override void GameTick()
        {
            if (job != null && job.Done && Time.unscaledTime > aiStart + 0.35f)
            {
                int m = job.Failed ? 0 : job.Result;
                job = null; ai = null;
                if (m == 0 && status == 0 && nLegal > 0) m = legal[0];
                if (m != 0 && status == 0) Apply(m);
                else Draw();
            }
        }

        static readonly Color Light = new Color(0.93f, 0.85f, 0.68f), Dark = new Color(0.62f, 0.44f, 0.28f);

        void Draw()
        {
            if (view == null) return;
            int kingInCheck = status == 0 && game.InCheck(game.side) ? game.ks[game.side == 1 ? 0 : 1] : -1;
            for (int vi = 0; vi < 64; vi++)
            {
                int sq = Map(vi), p = game.b[sq];
                var bg = (((sq >> 3) + (sq & 7)) & 1) == 0 ? Dark : Light;
                if (sq == lastFrom || sq == lastTo) bg = Color.Lerp(bg, new Color(0.9f, 0.85f, 0.25f), 0.5f);
                if (sq == selected) bg = Color.Lerp(bg, new Color(0.35f, 0.8f, 0.4f), 0.65f);
                if (sq == kingInCheck) bg = Color.Lerp(bg, new Color(0.9f, 0.2f, 0.2f), 0.7f);
                view.Bg(vi, bg);
                view.Piece(vi, p == 0 ? null : SnepEyeGameArt.Piece(SpriteOf[p < 0 ? -p : p], p > 0), p == 0 ? 0 : SnepEyeShapes.Chess(SpriteOf[p < 0 ? -p : p], p > 0));
                bool dest = false;
                if (selected >= 0)
                    for (int k = 0; k < nLegal; k++)
                    {
                        int m = legal[k];
                        if (SnepEyeChess.From(m) == selected && SnepEyeChess.To(m) == sq) { dest = true; break; }
                    }
                view.Mark(vi, dest ? new Color(0.1f, 0.45f, 0.15f, 0.65f) : Color.clear, p != 0 ? 0.5f : 0.3f);
            }
            Result(status == 0 ? 0 : (status == 1 ? (game.side == playerSide ? 2 : 1) : 3));
            string s;
            if (status == 1) s = game.side == playerSide ? "Echec et mat : le PC gagne." : "Echec et mat : tu gagnes !";
            else if (status == 2) s = "Pat : partie nulle.";
            else if (status == 3) s = "Nulle (regle des 50 coups).";
            else if (status == 4) s = "Nulle (materiel insuffisant).";
            else if (game.side != playerSide) s = "Le PC reflechit...";
            else s = kingInCheck >= 0 ? "Echec ! A toi de jouer." : "A toi de jouer.";
            statusText.text = SnepEyeLoc.T(s);
        }
    }

    // ======================================================================== DAMES
    public sealed class SnepEyeCheckersApp : SnepEyeGameWindow
    {
        static readonly string[] Levels = { "Facile", "Moyen", "Fort" };
        const float Cell = 62f;
        SnepEyeCheckers game = SnepEyeCheckers.Start();
        readonly List<SnepEyeCheckers> history = new List<SnepEyeCheckers>();
        List<SnepEyeCheckers.Move> moves = new List<SnepEyeCheckers.Move>();
        int level = 1, playerSide = 1, selected = -1, lastFrom = -1, lastTo = -1, status;
        bool french = true;
        SnepEyeAiJob<SnepEyeCheckers.Move> job;
        SnepEyeCheckersAi ai;
        float aiStart;
        SnepEyeBoardView view;
        Text statusText;

        public SnepEyeCheckersApp(SnepEyeDock d) : base(d, "checkers", "Dames", "checkers", "Jeu de dames contre le PC (8 x 8, prise obligatoire, regles francaises ou americaines) : trois niveaux.", 560f)
        {
            moves = game.Moves();
        }

        protected override void GameRebuildStart() { view = null; statusText = null; }

        protected override void GameClosed() { Cancel(); }

        void Cancel() { if (ai != null) ai.cancel = true; ai = null; job = null; }

        void ResetState()
        {
            Cancel();
            game = SnepEyeCheckers.Start(french);
            history.Clear();
            selected = -1; lastFrom = lastTo = -1; status = 0;
            moves = game.Moves();
            if (game.side != playerSide) StartAi();       // le PC ouvre tout seul si tu joues les noirs
        }

        protected override void GameReset() { ResetState(); }

        void NewGame()
        {
            ResetState();
            Rebuild();
        }

        void StartAi()
        {
            Cancel();
            var a = new SnepEyeCheckersAi(game, Environment.TickCount);
            int lv = level;
            ai = a;
            job = new SnepEyeAiJob<SnepEyeCheckers.Move>(() => a.Think(lv));
            aiStart = Time.unscaledTime;
        }

        int Map(int i) { int r = i >> 3, c = i & 7; return playerSide == 1 ? (7 - r) * 8 + c : r * 8 + (7 - c); }

        protected override void GameBuild()
        {
            ViewBar();
            BtnRow(48f, 20,
                SnepEyeLoc.T("Niveau") + " : " + SnepEyeLoc.T(Levels[level]), (Action)(() => { level = (level + 1) % 3; Rebuild(); }),
                SnepEyeLoc.T("Je joue") + " : " + SnepEyeLoc.T(playerSide == 1 ? "Blancs" : "Noirs"), (Action)(() => { playerSide = -playerSide; NewGame(); }),
                "Nouvelle partie", (Action)NewGame);
            BtnRow(44f, 20, SnepEyeLoc.T("Variante") + " : " + SnepEyeLoc.T(french ? "Francaises" : "Americaines"), (Action)(() => { french = !french; NewGame(); }));
            statusText = Lbl("", 40, 25, TextAnchor.MiddleCenter);
            statusText.fontStyle = FontStyle.Bold;
            Space(2f);
            view = NewBoard(0f, y, Cell, 8, OnCell, false, 0f, 0.05f, new Color(0.22f, 0.15f, 0.1f));
            y += view.Space(Cell);
            BtnRow(46f, 20, "Annuler mon dernier coup", (Action)Undo);
            Draw();
        }

        void Undo()
        {
            if (history.Count == 0) return;
            Cancel();
            game = history[history.Count - 1];
            history.RemoveAt(history.Count - 1);
            selected = -1; lastFrom = lastTo = -1; status = 0;
            moves = game.Moves();
            Draw();
        }

        bool MyTurn { get { return status == 0 && game.side == playerSide && job == null; } }

        void OnCell(int vi)
        {
            if (!MyTurn) return;
            int sq = Map(vi), p = game.b[sq];
            if (selected >= 0)
            {
                for (int k = 0; k < moves.Count; k++)
                {
                    var m = moves[k];
                    if (m.path[0] == selected && m.path[m.path.Length - 1] == sq)
                    {
                        history.Add(game.Clone());
                        if (history.Count > 200) history.RemoveAt(0);
                        Apply(m);
                        return;
                    }
                }
            }
            selected = (p != 0 && (p > 0) == (playerSide > 0) && sq != selected) ? sq : -1;
            Draw();
        }

        void Apply(SnepEyeCheckers.Move m)
        {
            game.Apply(m);
            lastFrom = m.path[0]; lastTo = m.path[m.path.Length - 1];
            selected = -1;
            status = game.Status();
            moves = game.Moves();
            if (status == 0 && game.side != playerSide) StartAi();
            Draw();
        }

        protected override void GameTick()
        {
            if (job != null && job.Done && Time.unscaledTime > aiStart + 0.4f)
            {
                var m = job.Failed ? null : job.Result;
                job = null; ai = null;
                if (m == null && status == 0 && moves.Count > 0) m = moves[0];
                if (m != null && status == 0) Apply(m);
                else Draw();
            }
        }

        static readonly Color Light = new Color(0.92f, 0.82f, 0.62f), Dark = new Color(0.4f, 0.27f, 0.18f);

        void Draw()
        {
            if (view == null) return;
            bool mustCapture = moves.Count > 0 && moves[0].caps.Length > 0;
            for (int vi = 0; vi < 64; vi++)
            {
                int sq = Map(vi), p = game.b[sq];
                var bg = (((sq >> 3) + (sq & 7)) & 1) == 0 ? Dark : Light;
                if (sq == lastFrom || sq == lastTo) bg = Color.Lerp(bg, new Color(0.9f, 0.85f, 0.25f), 0.45f);
                if (sq == selected) bg = Color.Lerp(bg, new Color(0.35f, 0.8f, 0.4f), 0.65f);
                view.Bg(vi, bg);
                view.Piece(vi, p == 0 ? null : SnepEyeGameArt.Checker(p == 2 || p == -2, p > 0), p == 0 ? 0 : SnepEyeShapes.Checker(p == 2 || p == -2, p > 0));
                bool dest = false;
                if (selected >= 0)
                    for (int k = 0; k < moves.Count; k++)
                        if (moves[k].path[0] == selected && moves[k].path[moves[k].path.Length - 1] == sq) { dest = true; break; }
                view.Mark(vi, dest ? new Color(0.4f, 0.95f, 0.45f, 0.8f) : Color.clear, 0.34f);
            }
            Result(status == 0 ? 0 : (status == 1 ? (game.side == playerSide ? 2 : 1) : 3));
            string s;
            if (status == 1) s = game.side == playerSide ? "Plus de coup : le PC gagne." : "Le PC n'a plus de coup : tu gagnes !";
            else if (status == 2) s = "Partie nulle.";
            else if (game.side != playerSide) s = "Le PC reflechit...";
            else s = mustCapture ? (french ? "Prise obligatoire : la plus grosse !" : "Prise obligatoire !") : "A toi de jouer.";
            statusText.text = SnepEyeLoc.T(s);
        }
    }
}
