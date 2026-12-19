using System;
using System.Collections.Generic;

namespace SnepEye
{
    // Rubik's cube : modèle géométrique (ce que voit le joueur) + solveur à deux phases (Kociemba). Aucune dépendance à Unity : même repère que la scène
    // (x à droite, y en haut, z vers l'arrière : la face F est du côté de -z, face à celui qui joue).
    // Mouvements : 3 * face + p ; faces 0..5 = U R F D L B ; p = 0 quart de tour horaire (vu de l'extérieur de la face), 1 demi-tour, 2 quart de tour anti-horaire.

    /// <summary>Les 26 petits cubes (le centre caché n'existe pas) : position entière (-1..1) et orientation (matrice 3 x 3 de entiers).</summary>
    public sealed class SnepEyeRubikGeo
    {
        public const int Count = 26;
        public const int U = 0, R = 1, F = 2, D = 3, L = 4, B = 5;
        public static readonly string[] FaceNames = { "U", "R", "F", "D", "L", "B" };
        // normale sortante de chaque face
        public static readonly int[][] FaceN =
        {
            new[] { 0, 1, 0 }, new[] { 1, 0, 0 }, new[] { 0, 0, -1 }, new[] { 0, -1, 0 }, new[] { -1, 0, 0 }, new[] { 0, 0, 1 }
        };

        public readonly int[][] home = new int[Count][];   // position d'origine
        public readonly int[][] pos = new int[Count][];    // position actuelle
        public readonly int[][] rot = new int[Count][];    // matrice (ligne par ligne) qui envoie la normale d'origine d'un autocollant à sa normale actuelle

        public SnepEyeRubikGeo()
        {
            int n = 0;
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && y == 0 && z == 0) continue;
                        home[n] = new[] { x, y, z };
                        pos[n] = new[] { x, y, z };
                        rot[n] = new[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
                        n++;
                    }
        }

        public void Reset()
        {
            for (int i = 0; i < Count; i++)
            {
                for (int k = 0; k < 3; k++) pos[i][k] = home[i][k];
                int[] id = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
                for (int k = 0; k < 9; k++) rot[i][k] = id[k];
            }
        }

        /// <summary>Matrice du quart de tour horaire autour de la normale n (formule de Rodrigues pour +90 degrés : la même que Quaternion.AngleAxis(90, n) d'Unity).</summary>
        public static int[] QuarterMatrix(int face)
        {
            int[] n = FaceN[face];
            int nx = n[0], ny = n[1], nz = n[2];
            return new[]
            {
                nx * nx,      -nz + nx * ny, ny + nx * nz,
                nz + ny * nx, ny * ny,       -nx + ny * nz,
                -ny + nz * nx, nx + nz * ny, nz * nz
            };
        }

        static int[] MulVec(int[] m, int[] v)
        {
            return new[] { m[0] * v[0] + m[1] * v[1] + m[2] * v[2], m[3] * v[0] + m[4] * v[1] + m[5] * v[2], m[6] * v[0] + m[7] * v[1] + m[8] * v[2] };
        }

        static int[] MulMat(int[] a, int[] b)
        {
            var r = new int[9];
            for (int i = 0; i < 3; i++)
                for (int j = 0; j < 3; j++)
                    r[i * 3 + j] = a[i * 3] * b[j] + a[i * 3 + 1] * b[3 + j] + a[i * 3 + 2] * b[6 + j];
            return r;
        }

        /// <summary>Le petit cube i est-il dans la couche de la face ?</summary>
        public bool InLayer(int i, int face)
        {
            int[] n = FaceN[face];
            return pos[i][0] * n[0] + pos[i][1] * n[1] + pos[i][2] * n[2] > 0;
        }

        /// <summary>Applique un mouvement (0..17) : quart, demi ou trois quarts de tour horaires de la face.</summary>
        public void Turn(int move)
        {
            int face = move / 3, quarters = move % 3 + 1;
            int[] m = QuarterMatrix(face);
            for (int q = 0; q < quarters; q++)
                for (int i = 0; i < Count; i++)
                {
                    if (!InLayer(i, face)) continue;
                    pos[i] = MulVec(m, pos[i]);
                    rot[i] = MulMat(m, rot[i]);
                }
        }

        public bool IsSolved()
        {
            for (int i = 0; i < Count; i++)
            {
                for (int k = 0; k < 3; k++) if (pos[i][k] != home[i][k]) return false;
                int nz = (home[i][0] != 0 ? 1 : 0) + (home[i][1] != 0 ? 1 : 0) + (home[i][2] != 0 ? 1 : 0);
                if (nz == 1) continue;   // un centre tourne sur lui-même : son orientation n'a pas d'importance
                int[] id = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };
                for (int k = 0; k < 9; k++) if (rot[i][k] != id[k]) return false;
            }
            return true;
        }

        // ---- couleurs : 0 = U blanc, 1 = R rouge, 2 = F vert, 3 = D jaune, 4 = L orange, 5 = B bleu (la couleur d'une face est celle de son centre)
        /// <summary>Face d'une normale (-1 si ce n'est pas une normale d'axe).</summary>
        public static int FaceOf(int[] v)
        {
            for (int f = 0; f < 6; f++) if (FaceN[f][0] == v[0] && FaceN[f][1] == v[1] && FaceN[f][2] == v[2]) return f;
            return -1;
        }

        /// <summary>Remplit le patron à plat : colors[face * 9 + ligne * 3 + colonne] = couleur (0..5), chaque face vue de l'extérieur (U : F en bas ; D : F en haut ; les autres : U en haut).</summary>
        public void FillNet(int[] colors)
        {
            for (int i = 0; i < Count; i++)
                for (int a = 0; a < 3; a++)
                {
                    if (home[i][a] == 0) continue;
                    int[] hn = new int[3]; hn[a] = home[i][a];
                    int color = FaceOf(hn);
                    int[] cn = MulVec(rot[i], hn);
                    int face = FaceOf(cn);
                    if (face < 0) continue;
                    int x = pos[i][0], y = pos[i][1], z = pos[i][2];
                    int r, c;
                    switch (face)
                    {
                        case U: r = 1 - z; c = x + 1; break;
                        case D: r = z + 1; c = x + 1; break;
                        case F: r = 1 - y; c = x + 1; break;
                        case B: r = 1 - y; c = 1 - x; break;
                        case R: r = 1 - y; c = z + 1; break;
                        default: r = 1 - y; c = 1 - z; break;   // L
                    }
                    colors[face * 9 + r * 3 + c] = color;
                }
        }

        // ---- état « cubie » de Kociemba
        static readonly int[][] CornerPos =
        {
            new[] { 1, 1, -1 }, new[] { -1, 1, -1 }, new[] { -1, 1, 1 }, new[] { 1, 1, 1 },      // URF UFL ULB UBR
            new[] { 1, -1, -1 }, new[] { -1, -1, -1 }, new[] { -1, -1, 1 }, new[] { 1, -1, 1 }   // DFR DLF DBL DRB
        };
        static readonly int[][] EdgePos =
        {
            new[] { 1, 1, 0 }, new[] { 0, 1, -1 }, new[] { -1, 1, 0 }, new[] { 0, 1, 1 },        // UR UF UL UB
            new[] { 1, -1, 0 }, new[] { 0, -1, -1 }, new[] { -1, -1, 0 }, new[] { 0, -1, 1 },    // DR DF DL DB
            new[] { 1, 0, -1 }, new[] { -1, 0, -1 }, new[] { -1, 0, 1 }, new[] { 1, 0, 1 }       // FR FL BL BR
        };
        // facettes d'un coin dans le sens horaire, la 1re étant celle de U ou D
        static readonly int[][] CornerFaces =
        {
            new[] { U, R, F }, new[] { U, F, L }, new[] { U, L, B }, new[] { U, B, R },
            new[] { D, F, R }, new[] { D, L, F }, new[] { D, B, L }, new[] { D, R, B }
        };
        static readonly int[] EdgeFirstFace = { U, U, U, U, D, D, D, D, F, F, B, B };

        static int IndexOf(int[][] list, int[] v)
        {
            for (int i = 0; i < list.Length; i++) if (list[i][0] == v[0] && list[i][1] == v[1] && list[i][2] == v[2]) return i;
            return -1;
        }

        /// <summary>Convertit l'état en positions / orientations des 8 coins et 12 arêtes (conventions de Kociemba : cp[emplacement] = pièce qui s'y trouve).</summary>
        public void ToCubie(int[] cp, int[] co, int[] ep, int[] eo)
        {
            for (int i = 0; i < Count; i++)
            {
                int[] h = home[i];
                int nz = (h[0] != 0 ? 1 : 0) + (h[1] != 0 ? 1 : 0) + (h[2] != 0 ? 1 : 0);
                if (nz == 3)
                {
                    int slot = IndexOf(CornerPos, pos[i]), piece = IndexOf(CornerPos, h);
                    cp[slot] = piece;
                    int[] cur = MulVec(rot[i], new[] { 0, h[1], 0 });   // l'autocollant U / D de la pièce
                    int o = 0;
                    for (int k = 0; k < 3; k++) if (FaceOf(cur) == CornerFaces[slot][k]) o = k;
                    co[slot] = o;
                }
                else if (nz == 2)
                {
                    int slot = IndexOf(EdgePos, pos[i]), piece = IndexOf(EdgePos, h);
                    ep[slot] = piece;
                    int[] first = piece < 8 ? new[] { 0, h[1], 0 } : new[] { 0, 0, h[2] };   // 1re facette de la pièce : U / D, ou F / B pour les arêtes du milieu
                    int[] cur = MulVec(rot[i], first);
                    eo[slot] = FaceOf(cur) == EdgeFirstFace[slot] ? 0 : 1;
                }
            }
        }
    }

    /// <summary>
    /// Solveur à deux phases (Kociemba). Phase 1 : amener le cube dans le groupe G1 (arêtes et coins orientés, arêtes du milieu au milieu) ; phase 2 : le finir avec U, D et les demi-tours.
    /// Solutions d'environ 22 à 26 mouvements, trouvées en quelques millisecondes une fois les tables construites (une seconde environ, au premier calcul).
    /// À appeler dans un autre thread que celui d'Unity (Task.Run) : Solve bloque le temps du calcul.
    /// </summary>
    public static class SnepEyeRubikSolver
    {
        sealed class Cubie
        {
            public int[] cp = new int[8], co = new int[8], ep = new int[12], eo = new int[12];
            public void Solved() { for (int i = 0; i < 8; i++) { cp[i] = i; co[i] = 0; } for (int i = 0; i < 12; i++) { ep[i] = i; eo[i] = 0; } }
            public void CopyFrom(Cubie o) { Array.Copy(o.cp, cp, 8); Array.Copy(o.co, co, 8); Array.Copy(o.ep, ep, 12); Array.Copy(o.eo, eo, 12); }
        }

        const int URF = 0, UFL = 1, ULB = 2, UBR = 3, DFR = 4, DLF = 5, DBL = 6, DRB = 7;
        const int UR = 0, UF = 1, UL = 2, UB = 3, DR = 4, DF = 5, DL = 6, DB = 7, FR = 8, FL = 9, BL = 10, BR = 11;
        const int NTwist = 2187, NFlip = 2048, NSlice = 495, NPerm = 40320, NSp = 24;

        static readonly object gate = new object();
        static bool ready;
        static Cubie[] moves;                       // les 6 quarts de tour horaires
        static int[] maskId = new int[4096];
        static int[] twistMove, flipMove, sliceMove, cpermMove, uedgeMove, spermMove;
        static byte[] prTwSl, prFlSl, prCpSp, prUeSp;

        /// <summary>Mettre à vrai pour interrompre un calcul en cours (Solve rend alors null).</summary>
        public static volatile bool Cancel;

        static Cubie Make(int[] cp, int[] co, int[] ep, int[] eo)
        {
            var c = new Cubie();
            Array.Copy(cp, c.cp, 8); Array.Copy(co, c.co, 8); Array.Copy(ep, c.ep, 12); Array.Copy(eo, c.eo, 12);
            return c;
        }

        static void InitMoves()
        {
            moves = new Cubie[6];
            moves[0] = Make(new[] { UBR, URF, UFL, ULB, DFR, DLF, DBL, DRB }, new[] { 0, 0, 0, 0, 0, 0, 0, 0 },
                            new[] { UB, UR, UF, UL, DR, DF, DL, DB, FR, FL, BL, BR }, new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            moves[1] = Make(new[] { DFR, UFL, ULB, URF, DRB, DLF, DBL, UBR }, new[] { 2, 0, 0, 1, 1, 0, 0, 2 },
                            new[] { FR, UF, UL, UB, BR, DF, DL, DB, DR, FL, BL, UR }, new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            moves[2] = Make(new[] { UFL, DLF, ULB, UBR, URF, DFR, DBL, DRB }, new[] { 1, 2, 0, 0, 2, 1, 0, 0 },
                            new[] { UR, FL, UL, UB, DR, FR, DL, DB, UF, DF, BL, BR }, new[] { 0, 1, 0, 0, 0, 1, 0, 0, 1, 1, 0, 0 });
            moves[3] = Make(new[] { URF, UFL, ULB, UBR, DLF, DBL, DRB, DFR }, new[] { 0, 0, 0, 0, 0, 0, 0, 0 },
                            new[] { UR, UF, UL, UB, DF, DL, DB, DR, FR, FL, BL, BR }, new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            moves[4] = Make(new[] { URF, ULB, DBL, UBR, DFR, UFL, DLF, DRB }, new[] { 0, 1, 2, 0, 0, 2, 1, 0 },
                            new[] { UR, UF, BL, UB, DR, DF, FL, DB, FR, UL, DL, BR }, new[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            moves[5] = Make(new[] { URF, UFL, UBR, DRB, DFR, DLF, ULB, DBL }, new[] { 0, 0, 1, 2, 0, 0, 2, 1 },
                            new[] { UR, UF, UL, BR, DR, DF, DL, BL, FR, FL, UB, DB }, new[] { 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 1, 1 });
        }

        // r = a * b (on applique b après a)
        static void Mul(Cubie a, Cubie b, Cubie r)
        {
            for (int i = 0; i < 8; i++) { r.cp[i] = a.cp[b.cp[i]]; r.co[i] = (a.co[b.cp[i]] + b.co[i]) % 3; }
            for (int i = 0; i < 12; i++) { r.ep[i] = a.ep[b.ep[i]]; r.eo[i] = (a.eo[b.ep[i]] + b.eo[i]) % 2; }
        }

        static void ApplyMove(Cubie c, int m, Cubie tmp)
        {
            int f = m / 3, p = m % 3 + 1;
            for (int k = 0; k < p; k++) { Mul(c, moves[f], tmp); c.CopyFrom(tmp); }
        }

        // ---------------------------------------------------------------- coordonnées
        static int Twist(Cubie c) { int t = 0; for (int i = 0; i < 7; i++) t = 3 * t + c.co[i]; return t; }
        static int Flip(Cubie c) { int f = 0; for (int i = 0; i < 11; i++) f = 2 * f + c.eo[i]; return f; }
        static int SliceId(Cubie c) { int m = 0; for (int j = 0; j < 12; j++) if (c.ep[j] >= 8) m |= 1 << j; return maskId[m]; }
        static int Lehmer(int[] p, int n)
        {
            int r = 0;
            for (int i = 0; i < n; i++)
            {
                int c = 0;
                for (int j = i + 1; j < n; j++) if (p[j] < p[i]) c++;
                r = r * (n - i) + c;
            }
            return r;
        }
        static int CPerm(Cubie c) { return Lehmer(c.cp, 8); }
        static int UEdge(Cubie c) { return Lehmer(c.ep, 8); }
        static int SPerm(Cubie c) { int[] q = new int[4]; for (int i = 0; i < 4; i++) q[i] = c.ep[8 + i] - 8; return Lehmer(q, 4); }

        static bool P2Move(int m) { int f = m / 3; if (f == 0 || f == 3) return true; return m % 3 == 1; }

        static int[] BuildMove(int n, Func<Cubie, int> coord, bool p2only)
        {
            var tab = new int[n * 18];
            for (int i = 0; i < tab.Length; i++) tab[i] = -1;
            var rep = new Cubie[n];
            var queue = new int[n];
            int head = 0, tail = 0;
            var s = new Cubie(); s.Solved();
            int c0 = coord(s);
            rep[c0] = s; queue[tail++] = c0;
            var tmp = new Cubie();
            while (head < tail)
            {
                int c = queue[head++];
                for (int m = 0; m < 18; m++)
                {
                    if (p2only && !P2Move(m)) continue;
                    var t = new Cubie(); t.CopyFrom(rep[c]);
                    ApplyMove(t, m, tmp);
                    int d = coord(t);
                    tab[c * 18 + m] = d;
                    if (rep[d] == null) { rep[d] = t; queue[tail++] = d; }
                }
            }
            return tab;
        }

        static byte[] BuildPrune(int nA, int nB, int[] mvA, int[] mvB, bool p2only)
        {
            var pr = new byte[nA * nB];
            for (int i = 0; i < pr.Length; i++) pr[i] = 255;
            var q = new int[nA * nB];
            int head = 0, tail = 0;
            pr[0] = 0; q[tail++] = 0;
            while (head < tail)
            {
                int idx = q[head++];
                int a = idx / nB, b = idx % nB;
                byte d = pr[idx];
                for (int m = 0; m < 18; m++)
                {
                    if (p2only && !P2Move(m)) continue;
                    int na = mvA[a * 18 + m], nb = mvB[b * 18 + m];
                    if (na < 0 || nb < 0) continue;
                    int ni = na * nB + nb;
                    if (pr[ni] == 255) { pr[ni] = (byte)(d + 1); q[tail++] = ni; }
                }
            }
            return pr;
        }

        /// <summary>Construit les tables (une seule fois). Rend faux si elles ne peuvent pas l'être.</summary>
        public static void Init()
        {
            lock (gate)
            {
                if (ready) return;
                InitMoves();
                for (int m = 0; m < 4096; m++) maskId[m] = -1;
                int n = 0;
                maskId[0xF00] = n++;   // arêtes du milieu à leur place : identifiant 0
                for (int m = 0; m < 4096; m++)
                {
                    if (m == 0xF00) continue;
                    int bits = 0;
                    for (int k = 0; k < 12; k++) if ((m & (1 << k)) != 0) bits++;
                    if (bits == 4) maskId[m] = n++;
                }
                twistMove = BuildMove(NTwist, Twist, false);
                flipMove = BuildMove(NFlip, Flip, false);
                sliceMove = BuildMove(NSlice, SliceId, false);
                cpermMove = BuildMove(NPerm, CPerm, true);
                uedgeMove = BuildMove(NPerm, UEdge, true);
                spermMove = BuildMove(NSp, SPerm, true);
                prTwSl = BuildPrune(NTwist, NSlice, twistMove, sliceMove, false);
                prFlSl = BuildPrune(NFlip, NSlice, flipMove, sliceMove, false);
                prCpSp = BuildPrune(NPerm, NSp, cpermMove, spermMove, true);
                prUeSp = BuildPrune(NPerm, NSp, uedgeMove, spermMove, true);
                ready = true;
            }
        }

        // ---------------------------------------------------------------- recherche
        static Cubie startCube, scratch, scratch2;
        static readonly int[] path = new int[48];
        static int pathLen;
        static long nodeBudget;
        static bool stopSearch;

        static bool Skip(int m, int last)
        {
            if (last < 0) return false;
            int f = m / 3, l = last / 3;
            if (f == l) return true;
            if (f == (l + 3) % 6 && l > f) return true;   // U puis D, jamais D puis U (même chose, une seule fois)
            return false;
        }

        static bool Phase2(int cp, int ue, int sp, int left, int last, int depth)
        {
            if (cp == 0 && ue == 0 && sp == 0) { pathLen = depth; return true; }
            if (left == 0) return false;
            if (prCpSp[cp * NSp + sp] > left || prUeSp[ue * NSp + sp] > left) return false;
            for (int m = 0; m < 18; m++)
            {
                if (!P2Move(m) || Skip(m, last)) continue;
                path[depth] = m;
                if (Phase2(cpermMove[cp * 18 + m], uedgeMove[ue * 18 + m], spermMove[sp * 18 + m], left - 1, m, depth + 1)) return true;
            }
            return false;
        }

        static bool Phase1(int tw, int fl, int sl, int left, int last, int depth, int maxTotal)
        {
            if (Cancel) { stopSearch = true; return false; }
            if (--nodeBudget < 0) { stopSearch = true; return false; }
            if (left == 0)
            {
                if (tw != 0 || fl != 0 || sl != 0) return false;
                if (last >= 0) { int f = last / 3; if (f == 0 || f == 3 || last % 3 == 1) return false; }   // le dernier mouvement doit sortir de G1 (sinon une solution plus courte existe)
                scratch2.CopyFrom(startCube);
                for (int i = 0; i < depth; i++) ApplyMove(scratch2, path[i], scratch);
                int cp = CPerm(scratch2), ue = UEdge(scratch2), sp = SPerm(scratch2);
                pathLen = depth;
                int lim = maxTotal - depth;
                for (int d2 = 0; d2 <= lim; d2++)
                {
                    if (Phase2(cp, ue, sp, d2, last, depth)) return true;
                    if (Cancel) { stopSearch = true; return false; }
                }
                return false;
            }
            if (prTwSl[tw * NSlice + sl] > left || prFlSl[fl * NSlice + sl] > left) return false;
            for (int m = 0; m < 18; m++)
            {
                if (Skip(m, last)) continue;
                path[depth] = m;
                if (Phase1(twistMove[tw * 18 + m], flipMove[fl * 18 + m], sliceMove[sl * 18 + m], left - 1, m, depth + 1, maxTotal)) return true;
                if (stopSearch) return false;
            }
            return false;
        }

        /// <summary>
        /// Solution (liste de mouvements 0..17) du cube donné par ses coins et arêtes, de longueur au plus maxTotal ; null si le calcul est annulé ou trop long.
        /// Un cube déjà résolu rend une liste vide.
        /// </summary>
        public static int[] Solve(int[] cp, int[] co, int[] ep, int[] eo, int maxTotal = 30)
        {
            Init();
            lock (gate)
            {
                Cancel = false;
                startCube = Make(cp, co, ep, eo);
                scratch = new Cubie(); scratch2 = new Cubie();
                nodeBudget = 40000000L;
                stopSearch = false;
                int tw = Twist(startCube), fl = Flip(startCube), sl = SliceId(startCube);
                for (int d1 = 0; d1 <= 12 && d1 <= maxTotal; d1++)
                {
                    pathLen = 0;
                    if (Phase1(tw, fl, sl, d1, -1, 0, maxTotal))
                    {
                        var res = new int[pathLen];
                        Array.Copy(path, res, pathLen);
                        return res;
                    }
                    if (stopSearch) break;
                }
                return null;
            }
        }

        /// <summary>« R », « R2 », « R' » : le nom d'un mouvement.</summary>
        public static string Name(int m) { return SnepEyeRubikGeo.FaceNames[m / 3] + (m % 3 == 0 ? "" : (m % 3 == 1 ? "2" : "'")); }
    }
}
