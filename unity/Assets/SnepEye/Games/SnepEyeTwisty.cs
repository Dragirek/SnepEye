using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnepEye
{
    /// <summary>Ce que l'application et la vue 3D attendent d'un puzzle (le cube N x N x N de SnepEyePuzzle, ou un puzzle a facettes SnepEyeTwisty).</summary>
    public interface ISnepEyeTwist
    {
        bool IsSolved();
        void Reset();
        /// <summary>Joue le mouvement et le note dans l'historique.</summary>
        bool Turn(SnepEyePuzzle.Move m);
        /// <summary>Les mouvements notes, en sens inverse et chacun inverse : les rejouer remet le puzzle a l'etat resolu.</summary>
        List<SnepEyePuzzle.Move> UndoAll();
        void ClearHistory();
        string MoveName(SnepEyePuzzle.Move m);
        SnepEyePuzzle.Move RandomMove(System.Random rnd, SnepEyePuzzle.Move? last);
        int ScrambleLength { get; }
        /// <summary>La suite de mouvements d'un melange complet (pour un grand cube : chaque couche de chaque axe est tournee, plus aucune face grossiere).</summary>
        List<SnepEyePuzzle.Move> ScrambleMoves(System.Random rnd);
        /// <summary>Angle en degres du mouvement (le plus court : un tiers de tour dans l'autre sens vaut -120).</summary>
        float MoveDegrees(SnepEyePuzzle.Move m);
    }

    /// <summary>Ce que l'application attend de la vue 3D d'un puzzle (le cube SnepEyeRubik3D ou les puzzles a facettes SnepEyeTwisty3D).</summary>
    public interface ISnepEyeTwistView
    {
        bool Busy { get; }
        void SetCallbacks(Func<bool> allowTurn, Action<SnepEyePuzzle.Move> onUserMove);
        void SetAutoSpin(bool on);
        void Begin(SnepEyePuzzle.Move m);
        void SetProgress(float u);
        void End();
        void Cancel();
        void Tick(float dt);
        void Release();
        /// <summary>Hauteur du haut du puzzle dans le repere du contenu de la table (la banniere se pose au-dessus).</summary>
        float TopY { get; }
        /// <summary>Appele a chaque image quand le laser est sur le puzzle : surligne ce qu'on vise.</summary>
        void Hover(Ray r);
        void HoverClear();
    }

    /// <summary>
    /// Pyraminx, Megaminx et Skewb : puzzles a FACETTES. Chaque autocollant est un emplacement fixe (un polygone) qui porte une couleur ; un mouvement tourne un groupe d'emplacements
    /// autour d'un axe et se calcule UNE fois comme une permutation (la rotation de chaque centre est rapprochee du centre le plus proche) : le jeu n'accumule donc aucune erreur de calcul.
    /// Un mouvement est note comme un SnepEyePuzzle.Move : axis = numero du mouvement (Defs), q = nombre de pas (1 .. ordre-1), lo = hi = 0.
    /// Repere de la scene (x a droite, y en haut, z vers l'arriere), meme taille environ que le cube (rayon 0,08 m).
    /// </summary>
    public sealed class SnepEyeTwisty : ISnepEyeTwist
    {
        public enum Kind { Pyraminx, Megaminx, Skewb }

        public sealed class Def
        {
            public Vector3 axis;
            public int[] members;
            public bool[] has;
            public int[] perm;       // un pas : la couleur de l'emplacement i va a l'emplacement perm[i]
            public int order;        // nombre de pas pour un tour complet (3 : 120 degres ; 5 : 72 degres)
            public float step;       // degres par pas
            public string name;
        }

        public readonly Kind kind;
        public readonly int Count;
        public readonly Vector3[][] poly;     // contour de chaque autocollant (convexe)
        public readonly Vector3[] centre, normal;
        public readonly byte[] home;          // face a laquelle appartient l'emplacement (ne change jamais)
        public byte[] col;                    // couleur actuelle de l'emplacement (0 .. FaceCount-1)
        public readonly int FaceCount;
        public readonly int[] paletteIndex;   // couleur de la face -> indice dans la palette de la vue
        public readonly Vector3[][] body;     // les faces du solide (corps noir, un peu plus petit)
        public readonly float radius;
        public Def[] defs;
        public readonly List<SnepEyePuzzle.Move> hist = new List<SnepEyePuzzle.Move>();

        const float Radius = 0.085f;

        public SnepEyeTwisty(Kind k)
        {
            kind = k;
            var polys = new List<Vector3[]>();
            var faces = new List<int>();
            var bodyF = new List<Vector3[]>();
            var defList = new List<Def>();
            radius = Radius;
            if (k == Kind.Pyraminx) BuildPyraminx(polys, faces, bodyF, defList, out FaceCount, out paletteIndex);
            else if (k == Kind.Skewb) BuildSkewb(polys, faces, bodyF, defList, out FaceCount, out paletteIndex);
            else BuildMegaminx(polys, faces, bodyF, defList, out FaceCount, out paletteIndex);
            Count = polys.Count;
            poly = polys.ToArray();
            body = bodyF.ToArray();
            centre = new Vector3[Count];
            normal = new Vector3[Count];
            home = new byte[Count];
            col = new byte[Count];
            for (int i = 0; i < Count; i++)
            {
                Vector3 c = Vector3.zero;
                for (int j = 0; j < poly[i].Length; j++) c += poly[i][j];
                c /= poly[i].Length;
                centre[i] = c;
                Vector3 n = Vector3.Cross(poly[i][1] - poly[i][0], poly[i][2] - poly[i][0]).normalized;
                normal[i] = Vector3.Dot(n, c) >= 0f ? n : -n;
                home[i] = (byte)faces[i];
                col[i] = home[i];
            }
            defs = defList.ToArray();
            for (int d = 0; d < defs.Length; d++) FinishDef(defs[d]);
        }

        // ------------------------------------------------------------------ construction
        static void BuildPyraminx(List<Vector3[]> polys, List<int> faces, List<Vector3[]> bodyF, List<Def> defs, out int faceCount, out int[] pal)
        {
            faceCount = 4;
            pal = new[] { 2, 1, 5, 3 };   // vert, rouge, bleu, jaune
            float r = Radius;
            float s = r / Mathf.Sqrt(3f);
            Vector3[] V = { new Vector3(1, 1, 1) * s, new Vector3(1, -1, -1) * s, new Vector3(-1, 1, -1) * s, new Vector3(-1, -1, 1) * s };
            for (int f = 0; f < 4; f++)
            {
                var idx = new List<int>();
                for (int i = 0; i < 4; i++) if (i != f) idx.Add(i);
                Vector3 A = V[idx[0]], B = V[idx[1]], C = V[idx[2]];
                Func<int, int, Vector3> P = (i, j) => A + (B - A) * (i / 3f) + (C - A) * (j / 3f);
                for (int i = 0; i < 3; i++)
                    for (int j = 0; j < 3 - i; j++) { polys.Add(new[] { P(i, j), P(i + 1, j), P(i, j + 1) }); faces.Add(f); }
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2 - i; j++) { polys.Add(new[] { P(i + 1, j), P(i + 1, j + 1), P(i, j + 1) }); faces.Add(f); }
                bodyF.Add(new[] { A, B, C });
            }
            string[] tipN = { "a", "b", "c", "d" }, layN = { "A", "B", "C", "D" };
            for (int v = 0; v < 4; v++)
                for (int layer = 0; layer < 2; layer++)
                {
                    var d = new Def { axis = V[v].normalized, order = 3, step = 120f, name = layer == 0 ? tipN[v] : layN[v] };
                    float thr = layer == 0 ? 1f / 3f : 2f / 3f;
                    var mem = new List<int>();
                    for (int i = 0; i < polys.Count; i++)
                    {
                        Vector3 c = Vector3.zero;
                        for (int j = 0; j < polys[i].Length; j++) c += polys[i][j];
                        c /= polys[i].Length;
                        float h = Vector3.Dot(d.axis, c);
                        float t = (r - h) / (4f * r / 3f);     // 0 au sommet, 1 sur la face opposee
                        if (t < thr) mem.Add(i);
                    }
                    d.members = mem.ToArray();
                    defs.Add(d);
                }
        }

        static void BuildSkewb(List<Vector3[]> polys, List<int> faces, List<Vector3[]> bodyF, List<Def> defs, out int faceCount, out int[] pal)
        {
            faceCount = 6;
            pal = new[] { 1, 4, 0, 3, 2, 5 };   // +x rouge, -x orange, +y blanc, -y jaune, +z vert, -z bleu
            float s = Radius / Mathf.Sqrt(3f);
            int[] axs = { 0, 0, 1, 1, 2, 2 };
            int[] sgs = { 1, -1, 1, -1, 1, -1 };
            for (int f = 0; f < 6; f++)
            {
                int ax = axs[f], sg = sgs[f], u = (ax + 1) % 3, v = (ax + 2) % 3;
                Func<float, float, Vector3> pt = (a, b) => { Vector3 p = Vector3.zero; p[ax] = sg * s; p[u] = a * s; p[v] = b * s; return p; };
                polys.Add(new[] { pt(1, 0), pt(0, 1), pt(-1, 0), pt(0, -1) }); faces.Add(f);
                float[][] cn = { new[] { 1f, 1f }, new[] { -1f, 1f }, new[] { -1f, -1f }, new[] { 1f, -1f } };
                for (int q = 0; q < 4; q++)
                {
                    float a = cn[q][0], b = cn[q][1];
                    polys.Add(new[] { pt(a, b), pt(a, 0), pt(0, b) }); faces.Add(f);
                }
                bodyF.Add(new[] { pt(1, 1), pt(-1, 1), pt(-1, -1), pt(1, -1) });
            }
            Vector3[] corners = { new Vector3(1, 1, 1), new Vector3(1, 1, -1), new Vector3(1, -1, 1), new Vector3(-1, 1, 1) };
            int n = 1;
            for (int c = 0; c < 4; c++)
                for (int sg = 1; sg >= -1; sg -= 2)
                {
                    var d = new Def { axis = (corners[c] * sg).normalized, order = 3, step = 120f, name = "S" + n };
                    n++;
                    var mem = new List<int>();
                    for (int i = 0; i < polys.Count; i++)
                    {
                        Vector3 cc = Vector3.zero;
                        for (int j = 0; j < polys[i].Length; j++) cc += polys[i][j];
                        cc /= polys[i].Length;
                        if (Vector3.Dot(d.axis, cc) > 1e-6f) mem.Add(i);
                    }
                    d.members = mem.ToArray();
                    defs.Add(d);
                }
        }

        static void BuildMegaminx(List<Vector3[]> polys, List<int> faces, List<Vector3[]> bodyF, List<Def> defs, out int faceCount, out int[] pal)
        {
            faceCount = 12;
            pal = new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
            const float cIn = 0.40f, sE = 0.33f;     // taille du pentagone du centre ; part de l'arete occupee par un coin
            float phi = (1f + Mathf.Sqrt(5f)) * 0.5f, ip = 1f / phi;
            var vs = new List<Vector3>();
            for (int x = -1; x <= 1; x += 2) for (int y = -1; y <= 1; y += 2) for (int z = -1; z <= 1; z += 2) vs.Add(new Vector3(x, y, z));
            for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2)
                {
                    vs.Add(new Vector3(0, a * ip, b * phi));
                    vs.Add(new Vector3(a * ip, b * phi, 0));
                    vs.Add(new Vector3(a * phi, 0, b * ip));
                }
            float sc = Radius / vs[0].magnitude;
            for (int i = 0; i < vs.Count; i++) vs[i] *= sc;
            var normals = new List<Vector3>();
            for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2)
                {
                    normals.Add(new Vector3(0, a * phi, b).normalized);
                    normals.Add(new Vector3(a * phi, b, 0).normalized);
                    normals.Add(new Vector3(a, 0, b * phi).normalized);
                }
            for (int f = 0; f < 12; f++)
            {
                Vector3 n = normals[f];
                float m = float.NegativeInfinity;
                for (int i = 0; i < vs.Count; i++) m = Mathf.Max(m, Vector3.Dot(vs[i], n));
                var fv = new List<Vector3>();
                for (int i = 0; i < vs.Count; i++) if (Vector3.Dot(vs[i], n) > m - 1e-5f) fv.Add(vs[i]);
                if (fv.Count != 5) throw new InvalidOperationException("Megaminx : face a " + fv.Count + " sommets");
                Vector3 ctr = Vector3.zero;
                for (int i = 0; i < 5; i++) ctr += fv[i];
                ctr /= 5f;
                Vector3 e1 = (fv[0] - ctr).normalized, e2 = Vector3.Cross(n, e1);
                fv.Sort((p, q) => Mathf.Atan2(Vector3.Dot(p - ctr, e2), Vector3.Dot(p - ctr, e1)).CompareTo(Mathf.Atan2(Vector3.Dot(q - ctr, e2), Vector3.Dot(q - ctr, e1))));
                var w = new Vector3[5]; var ea = new Vector3[5]; var eb = new Vector3[5];
                for (int k = 0; k < 5; k++)
                {
                    Vector3 nx = fv[(k + 1) % 5];
                    w[k] = ctr + cIn * (fv[k] - ctr);
                    ea[k] = fv[k] + sE * (nx - fv[k]);
                    eb[k] = fv[k] + (1f - sE) * (nx - fv[k]);
                }
                polys.Add(new[] { w[0], w[1], w[2], w[3], w[4] }); faces.Add(f);
                for (int k = 0; k < 5; k++) { polys.Add(new[] { fv[k], ea[k], w[k], eb[(k + 4) % 5] }); faces.Add(f); }
                for (int k = 0; k < 5; k++) { polys.Add(new[] { ea[k], eb[k], w[(k + 1) % 5], w[k] }); faces.Add(f); }
                bodyF.Add(fv.ToArray());
            }
            for (int f = 0; f < 12; f++)
            {
                var d = new Def { axis = normals[f], order = 5, step = 72f, name = "F" + (f + 1) };
                // la couche : la face et les 3 autocollants voisins de chacune des 5 faces autour (26 en tout) = les 26 projections les plus hautes sur l'axe
                var idx = new List<int>();
                for (int i = 0; i < polys.Count; i++) idx.Add(i);
                var proj = new float[polys.Count];
                for (int i = 0; i < polys.Count; i++)
                {
                    Vector3 c = Vector3.zero;
                    for (int j = 0; j < polys[i].Length; j++) c += polys[i][j];
                    proj[i] = Vector3.Dot(d.axis, c / polys[i].Length);
                }
                idx.Sort((p, q) => proj[q].CompareTo(proj[p]));
                float thr = 0.5f * (proj[idx[25]] + proj[idx[26]]);
                var mem = new List<int>();
                for (int i = 0; i < polys.Count; i++) if (proj[i] > thr) mem.Add(i);
                if (mem.Count != 26) throw new InvalidOperationException("Megaminx : couche de " + mem.Count + " autocollants");
                d.members = mem.ToArray();
                defs.Add(d);
            }
        }

        void FinishDef(Def d)
        {
            d.has = new bool[Count];
            for (int i = 0; i < d.members.Length; i++) d.has[d.members[i]] = true;
            d.perm = new int[Count];
            for (int i = 0; i < Count; i++) d.perm[i] = i;
            Quaternion q = Quaternion.AngleAxis(d.step, d.axis);
            float tol = radius * 1e-3f;
            var used = new bool[Count];
            for (int m = 0; m < d.members.Length; m++)
            {
                int i = d.members[m];
                Vector3 rc = q * centre[i], rn = q * normal[i];
                int best = -1;
                float bd = float.MaxValue;
                for (int j = 0; j < Count; j++)
                {
                    float dd = (centre[j] - rc).sqrMagnitude;
                    if (dd < bd) { bd = dd; best = j; }
                }
                if (best < 0 || Mathf.Sqrt(bd) > tol || Vector3.Dot(normal[best], rn) < 0.999f || !d.has[best] || used[best])
                    throw new InvalidOperationException("Puzzle " + kind + " : le mouvement " + d.name + " ne retombe pas sur ses emplacements");
                used[best] = true;
                d.perm[i] = best;
            }
        }

        // ------------------------------------------------------------------ ISnepEyeTwist
        public void Reset()
        {
            for (int i = 0; i < Count; i++) col[i] = home[i];
            hist.Clear();
        }

        public bool IsSolved()
        {
            var first = new int[FaceCount];
            for (int f = 0; f < FaceCount; f++) first[f] = -1;
            for (int i = 0; i < Count; i++)
            {
                int f = home[i];
                if (first[f] < 0) first[f] = col[i];
                else if (first[f] != col[i]) return false;
            }
            return true;
        }

        public void ClearHistory() { hist.Clear(); }

        /// <summary>Joue sans noter.</summary>
        public bool Apply(SnepEyePuzzle.Move m)
        {
            if (m.axis < 0 || m.axis >= defs.Length) return false;
            Def d = defs[m.axis];
            int steps = ((m.q % d.order) + d.order) % d.order;
            for (int s = 0; s < steps; s++)
            {
                var n = new byte[Count];
                Array.Copy(col, n, Count);
                for (int i = 0; i < Count; i++) n[d.perm[i]] = col[i];
                col = n;
            }
            return true;
        }

        public bool Turn(SnepEyePuzzle.Move m)
        {
            if (!Apply(m)) return false;
            Def d = defs[m.axis];
            if (hist.Count > 0 && hist[hist.Count - 1].axis == m.axis)
            {
                var t = hist[hist.Count - 1];
                int q = (t.q + m.q) % d.order;
                hist.RemoveAt(hist.Count - 1);
                if (q != 0) { t.q = q; hist.Add(t); }
            }
            else hist.Add(m);
            if (hist.Count > 5000) hist.RemoveRange(0, hist.Count - 5000);
            return true;
        }

        public List<SnepEyePuzzle.Move> UndoAll()
        {
            var r = new List<SnepEyePuzzle.Move>(hist.Count);
            for (int i = hist.Count - 1; i >= 0; i--)
            {
                var m = hist[i];
                r.Add(new SnepEyePuzzle.Move(m.axis, 0, 0, defs[m.axis].order - m.q));
            }
            return r;
        }

        public string MoveName(SnepEyePuzzle.Move m)
        {
            Def d = defs[m.axis];
            string suf = m.q == 1 ? "" : (m.q == d.order - 1 ? "'" : m.q.ToString());
            return d.name + suf;
        }

        public float MoveDegrees(SnepEyePuzzle.Move m)
        {
            Def d = defs[m.axis];
            int k = ((m.q % d.order) + d.order) % d.order;
            if (k > d.order / 2) k -= d.order;
            return k * d.step;
        }

        public SnepEyePuzzle.Move RandomMove(System.Random rnd, SnepEyePuzzle.Move? last)
        {
            for (int tries = 0; tries < 50; tries++)
            {
                int id = rnd.Next(defs.Length);
                if (last.HasValue && last.Value.axis == id) continue;
                return new SnepEyePuzzle.Move(id, 0, 0, 1 + rnd.Next(defs[id].order - 1));
            }
            return new SnepEyePuzzle.Move(0, 0, 0, 1);
        }

        public List<SnepEyePuzzle.Move> ScrambleMoves(System.Random rnd)
        {
            var list = new List<SnepEyePuzzle.Move>();
            SnepEyePuzzle.Move? last = null;
            for (int i = 0; i < ScrambleLength; i++) { var m = RandomMove(rnd, last); list.Add(m); last = m; }
            return list;
        }

        public int ScrambleLength { get { return kind == Kind.Megaminx ? 40 : (kind == Kind.Pyraminx ? 20 : 16); } }
    }
}
