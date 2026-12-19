using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Vue 3D d'un puzzle a facettes (Pyraminx, Megaminx, Skewb) : un maillage fixe, un maillage mobile (la couche qui tourne) et le corps noir du solide. Meme maniere de jouer que le cube :
    /// on GLISSE sur un autocollant pour tourner la couche (le mouvement le mieux aligne avec ton geste est choisi), a cote du puzzle on le FAIT PIVOTER, la couche se cale sur le pas le plus proche
    /// (un tiers de tour, ou un cinquieme pour le Megaminx), et le puzzle laisse tranquille tourne lentement sur lui-meme.
    /// </summary>
    public sealed class SnepEyeTwisty3D : ISnepEyeTwistView
    {
        const float SpinDegPerSec = 7f;
        const float Shrink = 0.90f;       // l'autocollant occupe 90 % de son emplacement : le reste est le joint noir
        static readonly Color Dark = new Color(0.06f, 0.06f, 0.07f);
        public static readonly Color[] Palette =
        {
            new Color(0.97f, 0.97f, 0.95f),   // 0 blanc
            new Color(0.86f, 0.12f, 0.12f),   // 1 rouge
            new Color(0.10f, 0.68f, 0.25f),   // 2 vert
            new Color(1.00f, 0.84f, 0.08f),   // 3 jaune
            new Color(1.00f, 0.50f, 0.06f),   // 4 orange
            new Color(0.10f, 0.32f, 0.88f),   // 5 bleu
            new Color(0.58f, 0.25f, 0.78f),   // 6 violet
            new Color(1.00f, 0.55f, 0.75f),   // 7 rose
            new Color(0.62f, 0.86f, 0.22f),   // 8 citron
            new Color(0.55f, 0.57f, 0.62f),   // 9 gris
            new Color(0.15f, 0.80f, 0.85f),   // 10 cyan
            new Color(0.86f, 0.76f, 0.55f)    // 11 beige
        };

        readonly SnepEyeTwisty tw;
        readonly Transform holder, root, pivot;
        readonly Mesh fixedMesh, moveMesh, bodyMesh;
        readonly Texture2D atlas;
        readonly GameObject moveGo;
        readonly Vector3[] vb, nb;
        readonly Vector2[] ub;
        readonly int[] ib;
        bool layerOn;
        int layerId;
        SnepEyePuzzle.Move progMove;

        enum Mode { None, View, Layer, Snap }
        Mode mode = Mode.None;
        Quaternion view = Quaternion.Euler(-22f, 32f, 0f);
        Vector3 p0, nrm;
        int hitStk;
        bool decided;
        Vector3 tHat;                  // sens de deplacement de p0 pour une rotation positive de la couche choisie
        float tLen;
        float ang, snapFrom, snapTo, snapT, snapDur;
        float lastYaw, lastPitch;

        Func<bool> allowTurn;
        Action<SnepEyePuzzle.Move> onUserMove;
        bool autoSpin = true;

        public bool Busy { get { return mode == Mode.Layer || mode == Mode.Snap; } }
        public void SetCallbacks(Func<bool> allow, Action<SnepEyePuzzle.Move> onMove) { allowTurn = allow; onUserMove = onMove; }
        public void SetAutoSpin(bool on) { autoSpin = on; }

        public SnepEyeTwisty3D(SnepEyeTable3D table, SnepEyeTwisty model)
        {
            tw = model;
            table.Grow(-0.15f, 0.15f, -0.15f, 0.15f, 0f);   // pas de plateau : seulement la zone qui sert a placer le jeu
            holder = new GameObject("PuzzleZone").transform;
            holder.SetParent(table.content, false);
            holder.localPosition = new Vector3(0f, 0.16f, 0f);   // assez haut pour que le puzzle qui tourne ne touche jamais la fenetre
            var zone = holder.gameObject.AddComponent<BoxCollider>();
            zone.size = new Vector3(0.30f, 0.30f, 0.30f);
            var pick = holder.gameObject.AddComponent<SnepEyeRubikPick>();
            pick.twist = this;
            root = new GameObject("Puzzle").transform;
            root.SetParent(holder, false);
            root.localRotation = view;
            pivot = new GameObject("Couche").transform;
            pivot.SetParent(root, false);

            atlas = new Texture2D(16, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 16; i++) atlas.SetPixel(i, 0, i < Palette.Length ? Palette[i] : Dark);
            atlas.Apply(false, false);
            Material mat = table.NewMat(atlas);

            int verts = 0, tris = 0;
            for (int i = 0; i < tw.Count; i++) { verts += tw.poly[i].Length; tris += (tw.poly[i].Length - 2) * 3; }
            vb = new Vector3[verts]; nb = new Vector3[verts]; ub = new Vector2[verts]; ib = new int[tris];
            Bounds bb = new Bounds(Vector3.zero, Vector3.one * (tw.radius * 2.4f));
            fixedMesh = new Mesh { name = "PuzzleFixe" };
            moveMesh = new Mesh { name = "PuzzleMobile" };
            fixedMesh.bounds = bb; moveMesh.bounds = bb;
            MakeMeshObject(root, "Autocollants", fixedMesh, mat);
            moveGo = MakeMeshObject(pivot, "AutocollantsMobiles", moveMesh, mat);
            moveGo.SetActive(false);
            bodyMesh = BuildBody(bb);
            MakeMeshObject(root, "Corps", bodyMesh, mat);
            Sync();
        }

        static GameObject MakeMeshObject(Transform parent, string name, Mesh m, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go;
        }

        /// <summary>Le corps noir : les faces du solide, un peu rentrees pour que les autocollants flottent juste au-dessus.</summary>
        Mesh BuildBody(Bounds bb)
        {
            float minD = float.MaxValue;
            for (int f = 0; f < tw.body.Length; f++)
            {
                var p = tw.body[f];
                Vector3 n = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
                minD = Mathf.Min(minD, Mathf.Abs(Vector3.Dot(n, p[0])));
            }
            float sc = 1f - 0.0010f / Mathf.Max(0.01f, minD);
            var v = new List<Vector3>(); var n2 = new List<Vector3>(); var uv = new List<Vector2>(); var idx = new List<int>();
            Vector2 dk = new Vector2((14 + 0.5f) / 16f, 0.5f);
            for (int f = 0; f < tw.body.Length; f++)
            {
                var p = tw.body[f];
                Vector3 n = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
                int b = v.Count;
                for (int j = 0; j < p.Length; j++) { v.Add(p[j] * sc); n2.Add(n); uv.Add(dk); }
                for (int j = 1; j + 1 < p.Length; j++) { idx.Add(b); idx.Add(b + j); idx.Add(b + j + 1); }
            }
            var m = new Mesh { name = "PuzzleCorps" };
            m.SetVertices(v); m.SetNormals(n2); m.SetUVs(0, uv); m.SetTriangles(idx, 0);
            m.bounds = bb;
            return m;
        }

        // ================================================================== modele -> image
        /// <summary>filter : 0 = tous les autocollants, 1 = ceux qui ne sont PAS dans la couche, 2 = seulement ceux de la couche.</summary>
        void Fill(Mesh m, int filter, SnepEyeTwisty.Def d)
        {
            int nv = 0, ni = 0;
            for (int i = 0; i < tw.Count; i++)
            {
                if (filter != 0 && d != null)
                {
                    bool inl = d.has[i];
                    if (filter == 1 ? inl : !inl) continue;
                }
                var p = tw.poly[i];
                Vector3 c = tw.centre[i], n = tw.normal[i];
                Vector2 uv = new Vector2((tw.paletteIndex[tw.col[i]] + 0.5f) / 16f, 0.5f);
                int b = nv;
                for (int j = 0; j < p.Length; j++)
                {
                    vb[nv] = c + (p[j] - c) * Shrink + n * 0.0003f;
                    nb[nv] = n; ub[nv] = uv;
                    nv++;
                }
                for (int j = 1; j + 1 < p.Length; j++) { ib[ni++] = b; ib[ni++] = b + j; ib[ni++] = b + j + 1; }
            }
            Bounds bb = new Bounds(Vector3.zero, Vector3.one * (tw.radius * 2.4f));
            m.Clear();
            if (nv > 0)
            {
                m.SetVertices(vb, 0, nv);
                m.SetNormals(nb, 0, nv);
                m.SetUVs(0, ub, 0, nv);
                m.SetIndices(ib, 0, ni, MeshTopology.Triangles, 0, false);
            }
            m.bounds = bb;
        }

        public void Sync()
        {
            layerOn = false;
            moveGo.SetActive(false);
            pivot.localRotation = Quaternion.identity;
            Fill(fixedMesh, 0, null);
        }

        void BeginLayer(int id)
        {
            layerId = id;
            layerOn = true;
            pivot.localRotation = Quaternion.identity;
            var d = tw.defs[id];
            Fill(fixedMesh, 1, d);
            Fill(moveMesh, 2, d);
            moveGo.SetActive(true);
        }

        void SetAngle(float deg)
        {
            if (!layerOn) return;
            pivot.localRotation = Quaternion.AngleAxis(deg, tw.defs[layerId].axis);
        }

        // ================================================================== tours joues par le programme
        public void Begin(SnepEyePuzzle.Move m)
        {
            progMove = m;
            BeginLayer(m.axis);
        }

        public void SetProgress(float u)
        {
            if (!layerOn) return;
            float e = u * u * (3f - 2f * u);
            SetAngle(tw.MoveDegrees(progMove) * Mathf.Clamp01(e));
        }

        public void End() { Sync(); }

        public void Cancel()
        {
            mode = Mode.None;
            Sync();
        }

        // ================================================================== main : glisser pour tourner
        bool RayHit(Vector3 o, Vector3 d, out int stk, out float tBest)
        {
            stk = -1; tBest = float.MaxValue;
            for (int i = 0; i < tw.Count; i++)
            {
                Vector3 n = tw.normal[i];
                float den = Vector3.Dot(d, n);
                if (den > -1e-6f) continue;                       // de dos
                float t = Vector3.Dot(tw.centre[i] - o, n) / den;
                if (t <= 0f || t >= tBest) continue;
                Vector3 P = o + d * t;
                var p = tw.poly[i];
                bool pos = false, neg = false;
                for (int j = 0; j < p.Length; j++)
                {
                    float s = Vector3.Dot(Vector3.Cross(p[(j + 1) % p.Length] - p[j], P - p[j]), n);
                    if (s > 0f) pos = true; else if (s < 0f) neg = true;
                }
                if (pos && neg) continue;
                stk = i; tBest = t;
            }
            return stk >= 0;
        }

        void ViewAngles(Ray r, out float yaw, out float pitch)
        {
            Vector3 d = holder.InverseTransformDirection(r.direction).normalized;
            yaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            pitch = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        public void PointerDown(Ray r)
        {
            if (mode != Mode.None) return;
            Vector3 o = root.InverseTransformPoint(r.origin);
            Vector3 d = root.InverseTransformVector(r.direction);
            int stk; float t;
            if (RayHit(o, d, out stk, out t) && (allowTurn == null || allowTurn()))
            {
                mode = Mode.Layer;
                decided = false;
                hitStk = stk;
                p0 = o + d * t;
                nrm = tw.normal[stk];
            }
            else
            {
                mode = Mode.View;
                ViewAngles(r, out lastYaw, out lastPitch);
            }
        }

        public void PointerDrag(Ray r)
        {
            if (mode == Mode.View)
            {
                float yaw, pitch;
                ViewAngles(r, out yaw, out pitch);
                float dy = Mathf.DeltaAngle(lastYaw, yaw), dp = pitch - lastPitch;
                lastYaw = yaw; lastPitch = pitch;
                const float k = 3.5f;
                view = Quaternion.Euler(0f, -dy * k, 0f) * Quaternion.Euler(dp * k, 0f, 0f) * view;
                root.localRotation = view;
                return;
            }
            if (mode != Mode.Layer) return;
            Vector3 o = root.InverseTransformPoint(r.origin);
            Vector3 d = root.InverseTransformVector(r.direction);
            float den = Vector3.Dot(d, nrm);
            if (Mathf.Abs(den) < 1e-6f) return;
            float t = Vector3.Dot(p0 - o, nrm) / den;
            Vector3 delta = o + d * t - p0;
            delta -= nrm * Vector3.Dot(delta, nrm);
            if (!decided)
            {
                if (delta.magnitude < 0.012f) return;
                // le mouvement dont la rotation deplace le point touche dans le sens du geste (a egalite : la plus petite couche, ex. la pointe du Pyraminx)
                int best = -1;
                float bs = 0f, bAbs = -1f;
                Vector3 bt = Vector3.zero;
                float bl = 0f;
                for (int id = 0; id < tw.defs.Length; id++)
                {
                    var df = tw.defs[id];
                    if (!df.has[hitStk]) continue;
                    Vector3 tv = Vector3.Cross(df.axis, p0);
                    float L = tv.magnitude;
                    if (L < 1e-4f) continue;
                    Vector3 th = tv / L;
                    float s = Vector3.Dot(delta, th);
                    float a = Mathf.Abs(s);
                    bool better = a > bAbs + 1e-5f || (a > bAbs - 1e-5f && best >= 0 && df.members.Length < tw.defs[best].members.Length);
                    if (better) { best = id; bs = s; bAbs = a; bt = th; bl = L; }
                }
                if (best < 0)
                {   // rien a tourner sous le doigt : on fait pivoter le puzzle
                    mode = Mode.View;
                    ViewAngles(r, out lastYaw, out lastPitch);
                    return;
                }
                tHat = bt; tLen = bl;
                BeginLayer(best);
                decided = true;
            }
            var def = tw.defs[layerId];
            float maxA = def.step * (def.order / 2);
            ang = Mathf.Clamp(Vector3.Dot(delta, tHat) / tLen * Mathf.Rad2Deg, -maxA, maxA);
            SetAngle(ang);
        }

        public void PointerUp()
        {
            if (mode == Mode.View) { mode = Mode.None; return; }
            if (mode != Mode.Layer) return;
            if (!decided) { mode = Mode.None; return; }
            var def = tw.defs[layerId];
            float k = Mathf.Round(ang / def.step);
            snapFrom = ang;
            snapTo = k * def.step;
            snapT = 0f;
            snapDur = Mathf.Clamp(Mathf.Abs(snapTo - snapFrom) / def.step * 0.2f, 0.06f, 0.3f);
            mode = Mode.Snap;
        }

        public void Tick(float dt)
        {
            if (mode == Mode.None)
            {
                if (autoSpin && dt > 0f)
                {
                    view = Quaternion.AngleAxis(SpinDegPerSec * dt, Vector3.up) * view;
                    root.localRotation = view;
                }
                return;
            }
            if (mode != Mode.Snap) return;
            snapT += dt / snapDur;
            float u = Mathf.Clamp01(snapT);
            float e = u * u * (3f - 2f * u);
            SetAngle(Mathf.Lerp(snapFrom, snapTo, e));
            if (snapT < 1f) return;
            var def = tw.defs[layerId];
            int k = Mathf.RoundToInt(snapTo / def.step);
            int id = layerId;
            mode = Mode.None;
            int q = ((k % def.order) + def.order) % def.order;
            if (q != 0 && onUserMove != null) onUserMove(new SnepEyePuzzle.Move(id, 0, 0, q));
            Sync();
        }

        public void Release()
        {
            if (fixedMesh != null) UnityEngine.Object.Destroy(fixedMesh);
            if (moveMesh != null) UnityEngine.Object.Destroy(moveMesh);
            if (bodyMesh != null) UnityEngine.Object.Destroy(bodyMesh);
            if (atlas != null) UnityEngine.Object.Destroy(atlas);
        }
    }
}
