using System.Collections.Generic;
using UnityEngine;

namespace AR6DoF
{
    /// <summary>
    /// Le Rubik's cube en 3D sur la table : 26 petits cubes avec leurs autocollants. Un tour de face se joue en tournant la couche autour de son axe
    /// (Begin, SetProgress de 0 à 1, puis End qui recale tout sur le modèle Ar6dofRubikGeo : aucune dérive, même après des centaines de tours).
    /// </summary>
    public sealed class Ar6dofRubik3D
    {
        const float Sp = 0.052f, Body = 0.050f, Stk = 0.042f, Thick = 0.004f;
        public static readonly Color[] FaceCol =
        {
            new Color(0.97f, 0.97f, 0.95f),   // U blanc
            new Color(0.86f, 0.12f, 0.12f),   // R rouge
            new Color(0.10f, 0.68f, 0.25f),   // F vert
            new Color(1.00f, 0.84f, 0.08f),   // D jaune
            new Color(1.00f, 0.50f, 0.06f),   // L orange
            new Color(0.10f, 0.32f, 0.88f)    // B bleu
        };
        static readonly Color Dark = new Color(0.06f, 0.06f, 0.07f);

        readonly Ar6dofRubikGeo geo;
        readonly Transform root, pivot;
        readonly Transform[] cub = new Transform[Ar6dofRubikGeo.Count];
        readonly List<int> layer = new List<int>();
        int turnMove = -1;

        public Ar6dofRubik3D(Ar6dofTable3D table, Ar6dofRubikGeo model)
        {
            geo = model;
            table.SetSlab(0f, 0f, 0.42f, 0.30f);
            root = new GameObject("Rubik").transform;
            root.SetParent(table.content, false);
            root.localPosition = new Vector3(0f, 1.5f * Sp + 0.006f, 0f);
            pivot = new GameObject("Couche").transform;
            pivot.SetParent(root, false);
            for (int i = 0; i < Ar6dofRubikGeo.Count; i++)
            {
                var g = new GameObject("Cube" + i);
                g.transform.SetParent(root, false);
                cub[i] = g.transform;
                table.Part(g.transform, "Corps", Ar6dofShapes.UnitBox(), null, Vector3.zero, Vector3.one * Body, Dark);
                for (int a = 0; a < 3; a++)
                {
                    int h = geo.home[i][a];
                    if (h == 0) continue;
                    int[] hn = new int[3];
                    hn[a] = h;
                    int face = Ar6dofRubikGeo.FaceOf(hn);
                    // l'autocollant est une plaque mince posée sur la face de ce petit cube (repère du petit cube : axes du monde, sa pose d'origine)
                    Vector3 n = new Vector3(hn[0], hn[1], hn[2]);
                    Vector3 scale = new Vector3(a == 0 ? Thick : Stk, a == 1 ? Thick : Stk, a == 2 ? Thick : Stk);
                    table.Part(g.transform, "Autocollant", Ar6dofShapes.UnitBox(), null, n * (Body * 0.5f + Thick * 0.25f), scale, FaceCol[face]);
                }
            }
            Sync();
        }

        /// <summary>Recale chaque petit cube sur le modèle (position et orientation exactes).</summary>
        public void Sync()
        {
            ReleaseLayer();
            for (int i = 0; i < Ar6dofRubikGeo.Count; i++)
            {
                int[] p = geo.pos[i], m = geo.rot[i];
                cub[i].localPosition = new Vector3(p[0], p[1], p[2]) * Sp;
                Vector3 fwd = new Vector3(m[2], m[5], m[8]);   // image de l'axe z par la matrice (3e colonne)
                Vector3 up = new Vector3(m[1], m[4], m[7]);    // image de l'axe y (2e colonne)
                cub[i].localRotation = Quaternion.LookRotation(fwd, up);
            }
            pivot.localRotation = Quaternion.identity;
        }

        void ReleaseLayer()
        {
            for (int k = 0; k < layer.Count; k++) cub[layer[k]].SetParent(root, true);
            layer.Clear();
            turnMove = -1;
            pivot.localRotation = Quaternion.identity;
        }

        /// <summary>Commence un tour : les petits cubes de la couche passent sous le pivot.</summary>
        public void Begin(int move)
        {
            ReleaseLayer();
            turnMove = move;
            int face = move / 3;
            pivot.localRotation = Quaternion.identity;
            for (int i = 0; i < Ar6dofRubikGeo.Count; i++)
                if (geo.InLayer(i, face)) { cub[i].SetParent(pivot, true); layer.Add(i); }
        }

        /// <summary>Avancement du tour en cours, de 0 (rien) à 1 (terminé).</summary>
        public void SetProgress(float u)
        {
            if (turnMove < 0) return;
            int face = turnMove / 3, q = turnMove % 3;
            float angle = q == 0 ? 90f : (q == 1 ? 180f : -90f);   // quart horaire, demi-tour, quart anti-horaire
            int[] n = Ar6dofRubikGeo.FaceN[face];
            float e = u * u * (3f - 2f * u);                        // départ et arrivée en douceur
            pivot.localRotation = Quaternion.AngleAxis(angle * Mathf.Clamp01(e), new Vector3(n[0], n[1], n[2]));
        }

        /// <summary>Termine le tour : à appeler APRÈS avoir appliqué le mouvement au modèle (geo.Turn).</summary>
        public void End() { Sync(); }

        public void Destroy() { if (root != null) Object.Destroy(root.gameObject); }
    }
}
