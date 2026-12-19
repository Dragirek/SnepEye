using System;
using System.Collections.Generic;

namespace SnepEye
{
    /// <summary>
    /// Puzzle « Rubik » generique : un pave de a x b x c petits cubes (2 a 100 par cote, une dimension peut valoir 1) dont on tourne des couches.
    /// Aucune dependance a Unity (testable seul). Le modele est celui des AUTOCOLLANTS : chaque autocollant a une position entiere (en demi-cases, centre du puzzle = 0),
    /// une normale et une couleur (celle de sa face d'origine) ; un mouvement tourne tous les autocollants d'une tranche autour d'un axe. 6 N^2 autocollants pour un cube N.
    /// Meme repere que SnepEyeRubikGeo : x a droite, y en haut, z vers l'arriere (la face F est du cote de -z) ; faces 0..5 = U R F D L B.
    /// </summary>
    public sealed class SnepEyePuzzle : ISnepEyeTwist
    {
        public const int MaxDim = 100;

        /// <summary>Un mouvement : tourner les couches lo..hi (0 = cote negatif) de l'axe (0 x, 1 y, 2 z) de q quarts de tour (1, 2 ou 3) autour de +axe.</summary>
        public struct Move
        {
            public int axis, lo, hi, q;
            public Move(int axis, int lo, int hi, int q) { this.axis = axis; this.lo = lo; this.hi = hi; this.q = q; }
            public bool Same(Move o) { return axis == o.axis && lo == o.lo && hi == o.hi; }
        }

        public readonly int[] dim = new int[3];
        public int Count { get; private set; }
        /// <summary>Position (3 entiers par autocollant, en demi-cases depuis le centre), normale (3 entiers) et couleur (0..5) de chaque autocollant.</summary>
        public int[] pos, nrm;
        public byte[] col;
        /// <summary>Mouvements joues depuis l'etat resolu (fusionnes) : pour resoudre un puzzle autre que 3x3x3 on les rejoue a l'envers.</summary>
        public readonly List<Move> hist = new List<Move>();

        // normale sortante de chaque face : U R F D L B
        public static readonly int[][] FaceN =
        {
            new[] { 0, 1, 0 }, new[] { 1, 0, 0 }, new[] { 0, 0, -1 }, new[] { 0, -1, 0 }, new[] { -1, 0, 0 }, new[] { 0, 0, 1 }
        };

        public SnepEyePuzzle(int a, int b, int c)
        {
            dim[0] = Math.Max(1, Math.Min(MaxDim, a));
            dim[1] = Math.Max(1, Math.Min(MaxDim, b));
            dim[2] = Math.Max(1, Math.Min(MaxDim, c));
            Count = 2 * (dim[0] * dim[1] + dim[1] * dim[2] + dim[2] * dim[0]);
            pos = new int[Count * 3];
            nrm = new int[Count * 3];
            col = new byte[Count];
            Reset();
        }

        public void Reset()
        {
            int n = 0;
            for (int f = 0; f < 6; f++)
            {
                int[] fn = FaceN[f];
                int ax = fn[0] != 0 ? 0 : (fn[1] != 0 ? 1 : 2);
                int u = (ax + 1) % 3, v = (ax + 2) % 3;
                for (int i = 0; i < dim[u]; i++)
                    for (int j = 0; j < dim[v]; j++)
                    {
                        int p = n * 3;
                        pos[p + ax] = fn[ax] * dim[ax];
                        pos[p + u] = -(dim[u] - 1) + 2 * i;
                        pos[p + v] = -(dim[v] - 1) + 2 * j;
                        nrm[p] = fn[0]; nrm[p + 1] = fn[1]; nrm[p + 2] = fn[2];
                        col[n] = (byte)f;
                        n++;
                    }
            }
            hist.Clear();
        }

        // ------------------------------------------------------------------ regles
        /// <summary>Indice de couche (0..dim-1) du petit cube qui porte l'autocollant i, sur l'axe donne.</summary>
        public int LayerOf(int i, int axis)
        {
            int p = i * 3;
            int c = pos[p + axis] - nrm[p + axis];   // le petit cube est une demi-case plus a l'interieur que l'autocollant
            return (c + dim[axis] - 1) / 2;
        }

        public bool InLayer(int i, Move m)
        {
            int k = LayerOf(i, m.axis);
            return k >= m.lo && k <= m.hi;
        }

        /// <summary>Les deux autres dimensions sont-elles egales ? (sinon une couche ne peut faire que des demi-tours)</summary>
        public bool SquareSection(int axis) { return dim[(axis + 1) % 3] == dim[(axis + 2) % 3]; }

        /// <summary>Mouvement permis : tranche non vide qui n'est pas tout le puzzle, quart de tour seulement si la section est carree.</summary>
        public bool CanTurn(Move m)
        {
            if (m.axis < 0 || m.axis > 2 || m.q < 1 || m.q > 3) return false;
            if (m.lo < 0 || m.hi >= dim[m.axis] || m.lo > m.hi) return false;
            if (m.lo == 0 && m.hi == dim[m.axis] - 1) return false;       // tout le puzzle : ce n'est pas un mouvement (on le fait pivoter a la main)
            if (m.q != 2 && !SquareSection(m.axis)) return false;
            return true;
        }

        /// <summary>Peut-on faire un quart de tour sur cet axe ? (un tour de 180 degres est toujours possible)</summary>
        public bool QuarterOk(int axis) { return SquareSection(axis); }

        /// <summary>Vrai s'il existe au moins un mouvement sur cet axe (la couche ne couvre pas tout l'axe).</summary>
        public bool AxisUsable(int axis) { return dim[axis] >= 2; }

        // ------------------------------------------------------------------ mouvements
        static void Rot(int axis, int q, int[] a, int o)
        {
            for (int t = 0; t < q; t++)
            {
                int x = a[o], y = a[o + 1], z = a[o + 2];
                if (axis == 0) { a[o + 1] = -z; a[o + 2] = y; }          // autour de +x : (y, z) -> (-z, y)
                else if (axis == 1) { a[o] = z; a[o + 2] = -x; }          // autour de +y : (x, z) -> (z, -x)
                else { a[o] = -y; a[o + 1] = x; }                         // autour de +z : (x, y) -> (-y, x)
            }
        }

        /// <summary>Joue le mouvement SANS le noter dans l'historique.</summary>
        public bool Apply(Move m)
        {
            if (!CanTurn(m)) return false;
            for (int i = 0; i < Count; i++)
            {
                if (!InLayer(i, m)) continue;
                Rot(m.axis, m.q, pos, i * 3);
                Rot(m.axis, m.q, nrm, i * 3);
            }
            return true;
        }

        /// <summary>Joue le mouvement et le note (fusionne avec le precedent s'il porte sur la meme tranche).</summary>
        public bool Turn(Move m)
        {
            if (!Apply(m)) return false;
            Record(m);
            return true;
        }

        void Record(Move m)
        {
            if (hist.Count > 0)
            {
                Move t = hist[hist.Count - 1];
                if (t.Same(m))
                {
                    int q = (t.q + m.q) % 4;
                    hist.RemoveAt(hist.Count - 1);
                    if (q != 0) { t.q = q; hist.Add(t); }
                    return;
                }
            }
            hist.Add(m);
            if (hist.Count > 5000) hist.RemoveRange(0, hist.Count - 5000);   // garde-fou : un joueur acharne n'epuise pas la memoire
        }

        // ---- ISnepEyeTwist
        public void ClearHistory() { hist.Clear(); }
        public string MoveName(Move m) { return Name(m); }
        public float MoveDegrees(Move m) { return Degrees(m); }
        public Move RandomMove(Random rnd, Move? last)
        {
            int mx = Math.Max(dim[0], Math.Max(dim[1], dim[2]));
            return RandomMove(rnd, last, mx >= 4 ? Math.Max(1, mx / 2) : 1);   // les grands cubes melangent aussi des tranches epaisses
        }
        public int ScrambleLength
        {
            get
            {
                int m = Math.Max(dim[0], Math.Max(dim[1], dim[2]));
                return m <= 2 ? 12 : (m == 3 ? 20 : (m < 8 ? 15 + 3 * m : dim[0] + dim[1] + dim[2]));
            }
        }

        /// <summary>Petits puzzles : des tours au hasard. Grands (8 et plus) : CHAQUE couche de chaque axe est tournee une fois (quart de tour au hasard), dans un ordre au hasard :
        /// aucune zone de couleur grossiere ne reste, et le nombre de tours (3 x N) reste raisonnable.</summary>
        public List<Move> ScrambleMoves(Random rnd)
        {
            var list = new List<Move>();
            int mx = Math.Max(dim[0], Math.Max(dim[1], dim[2]));
            if (mx < 8)
            {
                Move? last = null;
                for (int i = 0; i < ScrambleLength; i++) { var m = RandomMove(rnd, last); list.Add(m); last = m; }
                return list;
            }
            for (int ax = 0; ax < 3; ax++)
                for (int i = 0; i < dim[ax]; i++)
                {
                    var m = new Move(ax, i, i, SquareSection(ax) ? 1 + rnd.Next(3) : 2);
                    if (CanTurn(m)) list.Add(m);
                }
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                var t = list[i]; list[i] = list[j]; list[j] = t;
            }
            return list;
        }

        public static Move Inverse(Move m) { return new Move(m.axis, m.lo, m.hi, 4 - m.q); }

        /// <summary>La solution « retour arriere » : les mouvements notes, en sens inverse et chacun inverse.</summary>
        public List<Move> UndoAll()
        {
            var r = new List<Move>(hist.Count);
            for (int i = hist.Count - 1; i >= 0; i--) r.Add(Inverse(hist[i]));
            return r;
        }

        /// <summary>Angle (degres, autour de +axe) d'un mouvement : un quart de tour dans l'autre sens vaut -90.</summary>
        public static float Degrees(Move m) { return m.q == 3 ? -90f : m.q * 90f; }

        // ------------------------------------------------------------------ etat
        /// <summary>Chaque face est d'une seule couleur (peu importe laquelle : sur un cube impair les tranches du milieu deplacent les centres).</summary>
        public bool IsSolved()
        {
            int[] first = new int[6];
            for (int k = 0; k < 6; k++) first[k] = -1;
            for (int i = 0; i < Count; i++)
            {
                int p = i * 3;
                int f = FaceIndex(nrm[p], nrm[p + 1], nrm[p + 2]);
                if (first[f] < 0) first[f] = col[i];
                else if (first[f] != col[i]) return false;
            }
            return true;
        }

        public static int FaceIndex(int x, int y, int z)
        {
            if (y > 0) return 0;
            if (x > 0) return 1;
            if (z < 0) return 2;
            if (y < 0) return 3;
            if (x < 0) return 4;
            return 5;
        }

        /// <summary>Face du puzzle qui correspond a chaque face du solveur (rempli par ToGeo ; identite tant que les centres n'ont pas bouge).</summary>
        public readonly int[] FrameFaces = { 0, 1, 2, 3, 4, 5 };

        /// <summary>Un mouvement du solveur (3 * face + 0 / 1 / 2), traduit dans le repere reel du puzzle puis en mouvement de tranche.</summary>
        public Move SolverMove(int move) { return FaceMove(FrameFaces[move / 3] * 3 + move % 3); }

        /// <summary>Le mouvement joue par une face du solveur (3 * face + 0 / 1 / 2 : quart, demi, quart inverse) sur un cube 3x3x3.</summary>
        public Move FaceMove(int move)
        {
            int f = move / 3, p = move % 3;
            int[] n = FaceN[f];
            int ax = n[0] != 0 ? 0 : (n[1] != 0 ? 1 : 2);
            int sign = n[ax];                                 // cote de la face
            int q = p == 0 ? 1 : (p == 1 ? 2 : 3);            // quart horaire vu de dehors = +90 degres autour de la normale sortante
            if (sign < 0) q = (4 - q) % 4;                   // autour de -axe : l'inverse autour de +axe
            int l = sign > 0 ? dim[ax] - 1 : 0;
            return new Move(ax, l, l, q);
        }

        /// <summary>Nom court d'un mouvement : axe (X, Y, Z), couches (numerotees de 1 depuis le cote negatif), ' pour le sens inverse, 2 pour un demi-tour.</summary>
        public static string Name(Move m)
        {
            string a = m.axis == 0 ? "X" : (m.axis == 1 ? "Y" : "Z");
            string l = m.lo == m.hi ? (m.lo + 1).ToString() : (m.lo + 1) + "-" + (m.hi + 1);
            return a + l + (m.q == 2 ? "2" : (m.q == 3 ? "'" : ""));
        }

        // ------------------------------------------------------------------ pont vers le solveur 3x3x3 (Kociemba)
        /// <summary>
        /// Remplit le modele de petits cubes de SnepEyeRubikGeo (utilise par le solveur) depuis les autocollants. Seulement pour un 3x3x3. Si les tranches du milieu ont fait
        /// tourner les centres, tout est d'abord ramene dans le repere ou les centres sont a leur place : le solveur resout alors « chaque face de la couleur de son centre ».
        /// </summary>
        public bool ToGeo(SnepEyeRubikGeo g)
        {
            if (dim[0] != 3 || dim[1] != 3 || dim[2] != 3) return false;
            // 1) rotation des centres : G envoie la normale d'origine du centre de couleur c (c = 0, 1, 2) sur sa normale actuelle ; on applique G inverse (= transposee) a tout
            int[][] cn = new int[3][];
            for (int i = 0; i < Count; i++)
            {
                int p = i * 3;
                bool isCentre = false;
                int ax = nrm[p] != 0 ? 0 : (nrm[p + 1] != 0 ? 1 : 2);
                int u = (ax + 1) % 3, v = (ax + 2) % 3;
                isCentre = pos[p + u] == 0 && pos[p + v] == 0;
                if (isCentre && col[i] < 3) cn[col[i]] = new[] { nrm[p], nrm[p + 1], nrm[p + 2] };
            }
            for (int k = 0; k < 3; k++) if (cn[k] == null) return false;
            int[] G = new int[9];   // G[r*3+c] = somme sur k de cn_k[r] * FaceN[k][c]
            for (int k = 0; k < 3; k++)
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++) G[r * 3 + c] += cn[k][r] * FaceN[k][c];
            // les mouvements du solveur parlent de faces « normalisees » : la face f du solveur est, dans le puzzle reel, la face FrameFaces[f] (voir SolverMove)
            for (int f = 0; f < 6; f++)
            {
                int[] fn = FaceN[f];
                int vx = G[0] * fn[0] + G[1] * fn[1] + G[2] * fn[2], vy = G[3] * fn[0] + G[4] * fn[1] + G[5] * fn[2], vz = G[6] * fn[0] + G[7] * fn[1] + G[8] * fn[2];
                FrameFaces[f] = FaceIndex(vx, vy, vz);
            }
            // 2) regrouper les autocollants par petit cube (apres normalisation)
            var seen = new Dictionary<int, List<int>>();
            int[] ph = new int[3], nh = new int[3];
            for (int i = 0; i < Count; i++)
            {
                int p = i * 3;
                for (int r = 0; r < 3; r++)
                {
                    ph[r] = G[0 * 3 + r] * pos[p] + G[1 * 3 + r] * pos[p + 1] + G[2 * 3 + r] * pos[p + 2];   // G transposee * v
                    nh[r] = G[0 * 3 + r] * nrm[p] + G[1 * 3 + r] * nrm[p + 1] + G[2 * 3 + r] * nrm[p + 2];
                }
                int cx = (ph[0] - nh[0]) / 2, cy = (ph[1] - nh[1]) / 2, cz = (ph[2] - nh[2]) / 2;   // centre du petit cube (-1..1)
                int key = (cx + 1) * 9 + (cy + 1) * 3 + (cz + 1);
                List<int> l;
                if (!seen.TryGetValue(key, out l)) { l = new List<int>(); seen[key] = l; }
                l.Add(i);
            }
            for (int ci = 0; ci < SnepEyeRubikGeo.Count; ci++)
            {
                int[] h = g.home[ci];
                int hk = (h[0] + 1) * 9 + (h[1] + 1) * 3 + (h[2] + 1);
                // le petit cube d'origine h est celui dont les couleurs sont les normales d'origine h : on le cherche par sa somme de normales d'origine
                bool found = false;
                foreach (var kv in seen)
                {
                    var l = kv.Value;
                    int sx = 0, sy = 0, sz = 0;
                    for (int k = 0; k < l.Count; k++) { int[] fn = FaceN[col[l[k]]]; sx += fn[0]; sy += fn[1]; sz += fn[2]; }
                    if (sx != h[0] || sy != h[1] || sz != h[2]) continue;
                    int cx = kv.Key / 9 - 1, cy = (kv.Key / 3) % 3 - 1, cz = kv.Key % 3 - 1;
                    g.pos[ci] = new[] { cx, cy, cz };
                    // matrice : somme sur les autocollants de (normale actuelle) x (normale d'origine)^T ; avec 2 autocollants on ajoute la 3e paire (produits vectoriels)
                    int[] M = new int[9];
                    int[] hn1 = null, cn1 = null, hn2 = null, cn2 = null;
                    for (int k = 0; k < l.Count; k++)
                    {
                        int i = l[k], p = i * 3;
                        int[] hn = FaceN[col[i]];
                        int[] cnn = new int[3];
                        for (int r = 0; r < 3; r++) cnn[r] = G[0 * 3 + r] * nrm[p] + G[1 * 3 + r] * nrm[p + 1] + G[2 * 3 + r] * nrm[p + 2];
                        for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) M[r * 3 + c] += cnn[r] * hn[c];
                        if (k == 0) { hn1 = hn; cn1 = cnn; } else if (k == 1) { hn2 = hn; cn2 = cnn; }
                    }
                    if (l.Count == 2)
                    {
                        int[] th = Cross(hn1, hn2), tc = Cross(cn1, cn2);
                        for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) M[r * 3 + c] += tc[r] * th[c];
                    }
                    else if (l.Count == 1) M = new[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
                    g.rot[ci] = M;
                    found = true;
                    break;
                }
                if (!found && !(h[0] == 0 && h[1] == 0 && h[2] == 0)) return false;
                if (hk < 0) return false;
            }
            return true;
        }

        static int[] Cross(int[] a, int[] b) { return new[] { a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0] }; }

        // ------------------------------------------------------------------ melange
        /// <summary>Un mouvement au hasard, permis, different de la tranche precedente. width : epaisseur maximale de la tranche (1 pour une couche seule).</summary>
        public Move RandomMove(Random rnd, Move? last, int maxWidth)
        {
            for (int tries = 0; tries < 200; tries++)
            {
                int ax = rnd.Next(3);
                int d = dim[ax];
                if (d < 2) continue;
                int wmax = Math.Max(1, Math.Min(maxWidth, d - 1));
                int w = wmax <= 1 ? 1 : 1 + rnd.Next(wmax);
                int lo = rnd.Next(d - w + 1);
                int q = SquareSection(ax) ? 1 + rnd.Next(3) : 2;
                var m = new Move(ax, lo, lo + w - 1, q);
                if (!CanTurn(m)) continue;
                if (last.HasValue && last.Value.Same(m)) continue;
                return m;
            }
            return new Move(0, 0, 0, 2);
        }
    }
}
