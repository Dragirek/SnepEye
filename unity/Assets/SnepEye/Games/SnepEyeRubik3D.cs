using System;
using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Le puzzle « Rubik » en 3D (sans plateau), de 2x2x2 a 100x100x100 et en pave : deux maillages seulement, quel que soit le nombre d'autocollants.
    /// Le maillage fixe porte tout ce qui ne bouge pas, le maillage mobile la tranche en train de tourner (avec sa tranche de corps noir) ; les deux sont refaits au debut et a la fin de
    /// chaque tour. A la telecommande (ou au regard) : on GLISSE sur une face pour tourner la tranche touchee (son epaisseur se regle dans la fenetre), en glissant a cote du puzzle on le
    /// FAIT PIVOTER. A l'arrivee la tranche se cale sur le quart de tour le plus proche (ou le demi-tour si la section n'est pas carree). Un puzzle laisse tranquille tourne lentement sur lui-meme.
    /// Un tour joue par le programme (melange, solveur) se fait avec Begin / SetProgress / End, tout est recale sur SnepEyePuzzle a chaque fin de tour : aucune derive.
    /// </summary>
    public sealed class SnepEyeRubik3D : ISnepEyeTwistView
    {
        const float Size = 0.156f;          // le plus grand cote du puzzle, en metres (comme l'ancien cube 3x3x3)
        const float SpinDegPerSec = 7f;     // rotation lente quand on n'y touche pas
        static readonly Color Dark = new Color(0.06f, 0.06f, 0.07f);
        public static readonly Color[] FaceCol =
        {
            new Color(0.97f, 0.97f, 0.95f),   // U blanc
            new Color(0.86f, 0.12f, 0.12f),   // R rouge
            new Color(0.10f, 0.68f, 0.25f),   // F vert
            new Color(1.00f, 0.84f, 0.08f),   // D jaune
            new Color(1.00f, 0.50f, 0.06f),   // L orange
            new Color(0.10f, 0.32f, 0.88f)    // B bleu
        };

        readonly SnepEyePuzzle pz;
        readonly float cell, half3;
        readonly Vector3 half;              // demi-dimensions du puzzle (metres)
        readonly Transform holder, root, pivot;
        readonly Mesh fixedMesh, moveMesh;
        readonly Texture2D atlas;
        readonly GameObject moveGo, slabGo;
        readonly Transform slabTr;
        readonly Vector3[] vb, nb;
        readonly Vector2[] ub;
        readonly int[] ib;
        bool layerOn;
        SnepEyePuzzle.Move layerMove;
        SnepEyePuzzle.Move progMove;

        // ---- interaction
        enum Mode { None, View, Layer, Snap }
        Mode mode = Mode.None;
        Quaternion view = Quaternion.Euler(-22f, 32f, 0f);
        Vector3 p0, nrm;               // point d'appui et normale de la face touchee (repere du puzzle)
        readonly int[] hitIdx = new int[3];   // indices de couche du petit cube touche, par axe
        bool decided, quarterOk;
        Vector3 aDir;                  // sens du glissement (axe unite)
        int sR;                        // signe de l'axe de rotation
        float ang, snapFrom, snapTo, snapT, snapDur;   // angle de la tranche autour de +axe (degres)
        float lastYaw, lastPitch;

        /// <summary>Appele quand le joueur a fait un tour a la main ; le modele doit etre mis a jour par l'appelant (puzzle.Turn).</summary>
        public Action<SnepEyePuzzle.Move> onUserMove;
        /// <summary>Le joueur peut-il tourner une couche en ce moment ? (pas pendant le melange ou la resolution)</summary>
        public Func<bool> allowTurn;
        /// <summary>Epaisseur (en couches) de la tranche tournee a la main : toujours une seule couche.</summary>
        int width { get { return 1; } }
        /// <summary>Rotation lente sur lui-meme quand personne n'y touche.</summary>
        public bool autoSpin = true;

        public void SetCallbacks(Func<bool> allow, Action<SnepEyePuzzle.Move> onMove) { allowTurn = allow; onUserMove = onMove; }
        public void SetAutoSpin(bool on) { autoSpin = on; }

        /// <summary>Un glissement ou un calage est en cours : le programme ne lance pas de tour a lui.</summary>
        public bool Busy { get { return mode == Mode.Layer || mode == Mode.Snap; } }

        public SnepEyeRubik3D(SnepEyeTable3D table, SnepEyePuzzle model)
        {
            pz = model;
            int mx = Mathf.Max(pz.dim[0], Mathf.Max(pz.dim[1], pz.dim[2]));
            cell = Size / mx;
            half = new Vector3(pz.dim[0], pz.dim[1], pz.dim[2]) * (cell * 0.5f);
            half3 = Size * 0.5f;
            table.Grow(-0.15f, 0.15f, -0.15f, 0.15f, 0f);   // pas de plateau : seulement la zone qui sert a placer le jeu
            holder = new GameObject("RubikZone").transform;
            holder.SetParent(table.content, false);
            holder.localPosition = new Vector3(0f, 0.16f, 0f);   // le coin le plus bas d'un cube qui tourne est a 0,135 m du centre : il ne doit jamais toucher la fenetre
            var zone = holder.gameObject.AddComponent<BoxCollider>();   // zone de saisie : le puzzle et son entourage
            zone.size = new Vector3(0.30f, 0.30f, 0.30f);
            var pick = holder.gameObject.AddComponent<SnepEyeRubikPick>();
            pick.cube = this;
            root = new GameObject("Rubik").transform;
            root.SetParent(holder, false);
            root.localRotation = view;
            pivot = new GameObject("Tranche").transform;
            pivot.SetParent(root, false);

            // palette : une texture de 8 pixels (les 6 couleurs, le noir, le blanc), echantillonnee au pixel pres
            atlas = new Texture2D(8, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < 6; i++) atlas.SetPixel(i, 0, FaceCol[i]);
            atlas.SetPixel(6, 0, Dark);
            atlas.SetPixel(7, 0, Color.white);
            atlas.Apply(false, false);
            Material mat = table.NewMat(atlas);

            int cap = pz.Count;
            vb = new Vector3[cap * 4];
            nb = new Vector3[cap * 4];
            ub = new Vector2[cap * 4];
            ib = new int[cap * 6];
            Bounds bb = new Bounds(Vector3.zero, half * 2f + Vector3.one * 0.02f);
            fixedMesh = new Mesh { name = "RubikFixe" };
            moveMesh = new Mesh { name = "RubikMobile" };
            fixedMesh.bounds = bb;
            moveMesh.bounds = bb;
            MakeMeshObject(root, "Autocollants", fixedMesh, mat);
            moveGo = MakeMeshObject(pivot, "AutocollantsMobiles", moveMesh, mat);

            // corps noir : un pave un peu plus petit que les autocollants (qui flottent a peine au-dessus), et sa tranche mobile
            Vector3 bsz = half * 2f - Vector3.one * Mathf.Min(0.0012f, cell * 0.3f);
            table.Part(root, "Corps", SnepEyeShapes.UnitBox(), null, Vector3.zero, bsz, Dark);
            slabGo = table.Part(pivot, "CorpsTranche", SnepEyeShapes.UnitBox(), null, Vector3.zero, Vector3.one * 0.01f, Dark);
            slabTr = slabGo.transform;
            slabGo.SetActive(false);
            moveGo.SetActive(false);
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

        // ================================================================== modele -> image
        /// <summary>filter : 0 = tous les autocollants, 1 = ceux qui ne sont PAS dans la tranche, 2 = seulement ceux de la tranche.</summary>
        void Fill(Mesh m, int filter, SnepEyePuzzle.Move mv)
        {
            int n = 0;
            float h = cell * 0.5f, s = cell * 0.45f;
            for (int i = 0; i < pz.Count; i++)
            {
                if (filter != 0)
                {
                    bool inl = pz.InLayer(i, mv);
                    if (filter == 1 ? inl : !inl) continue;
                }
                int p = i * 3;
                int nx = pz.nrm[p], ny = pz.nrm[p + 1], nz = pz.nrm[p + 2];
                int ax = nx != 0 ? 0 : (ny != 0 ? 1 : 2);
                int u = (ax + 1) % 3, v = (ax + 2) % 3;
                Vector3 c = new Vector3(pz.pos[p] * h, pz.pos[p + 1] * h, pz.pos[p + 2] * h);
                Vector3 eu = Vector3.zero, ev = Vector3.zero;
                eu[u] = s; ev[v] = s;
                Vector3 nn = new Vector3(nx, ny, nz);
                int b = n * 4;
                vb[b] = c - eu - ev; vb[b + 1] = c + eu - ev; vb[b + 2] = c + eu + ev; vb[b + 3] = c - eu + ev;
                nb[b] = nn; nb[b + 1] = nn; nb[b + 2] = nn; nb[b + 3] = nn;
                Vector2 uv = new Vector2((pz.col[i] + 0.5f) / 8f, 0.5f);
                ub[b] = uv; ub[b + 1] = uv; ub[b + 2] = uv; ub[b + 3] = uv;
                int t = n * 6;
                ib[t] = b; ib[t + 1] = b + 1; ib[t + 2] = b + 2; ib[t + 3] = b; ib[t + 4] = b + 2; ib[t + 5] = b + 3;
                n++;
            }
            Bounds bb = new Bounds(Vector3.zero, half * 2f + Vector3.one * 0.02f);
            m.Clear();
            m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            if (n > 0)
            {
                m.SetVertices(vb, 0, n * 4);
                m.SetNormals(nb, 0, n * 4);
                m.SetUVs(0, ub, 0, n * 4);
                m.SetIndices(ib, 0, n * 6, MeshTopology.Triangles, 0, false);
            }
            m.bounds = bb;
        }

        static Vector3 AxisVec(int axis) { Vector3 v = Vector3.zero; v[axis] = 1f; return v; }

        /// <summary>Recale tout sur le modele : le maillage fixe porte tous les autocollants, plus aucune tranche ne tourne.</summary>
        public void Sync()
        {
            layerOn = false;
            moveGo.SetActive(false);
            slabGo.SetActive(false);
            pivot.localRotation = Quaternion.identity;
            Fill(fixedMesh, 0, layerMove);
        }

        void BeginLayer(SnepEyePuzzle.Move m)
        {
            layerMove = m;
            layerOn = true;
            pivot.localRotation = Quaternion.identity;
            Fill(fixedMesh, 1, m);
            Fill(moveMesh, 2, m);
            moveGo.SetActive(true);
            // corps de la tranche : toute la section, sur l'epaisseur des couches tournees
            float inset = Mathf.Min(0.0012f, cell * 0.3f) * 0.5f;
            Vector3 sz = half * 2f - Vector3.one * inset;
            sz[m.axis] = (m.hi - m.lo + 1) * cell - inset;
            Vector3 ctr = Vector3.zero;
            ctr[m.axis] = ((m.lo + m.hi + 1) * 0.5f - pz.dim[m.axis] * 0.5f) * cell;
            slabTr.localPosition = ctr;
            slabTr.localScale = sz;
            slabGo.SetActive(true);
        }

        void SetAngle(float deg)
        {
            if (!layerOn) return;
            pivot.localRotation = Quaternion.AngleAxis(deg, AxisVec(layerMove.axis));
        }

        // ================================================================== tours joues par le programme
        /// <summary>Commence un tour : la tranche se detache des autres.</summary>
        public void Begin(SnepEyePuzzle.Move m)
        {
            progMove = m;
            BeginLayer(m);
        }

        /// <summary>Avancement du tour en cours, de 0 (rien) a 1 (termine).</summary>
        public void SetProgress(float u)
        {
            if (!layerOn) return;
            float e = u * u * (3f - 2f * u);   // depart et arrivee en douceur
            SetAngle(SnepEyePuzzle.Degrees(progMove) * Mathf.Clamp01(e));
        }

        /// <summary>Termine le tour : a appeler APRES avoir applique le mouvement au modele (puzzle.Turn).</summary>
        public void End() { Sync(); }

        /// <summary>Abandonne un glissement ou un calage en cours (remise a zero, arret) : tout est recale sur le modele.</summary>
        public void Cancel()
        {
            mode = Mode.None;
            Sync();
        }

        // ================================================================== main : glisser pour tourner
        bool RayBox(Vector3 o, Vector3 d, out float t, out Vector3 n)
        {
            t = 0f; n = Vector3.zero;
            float tmin = float.NegativeInfinity, tmax = float.PositiveInfinity;
            int hitAxis = -1;
            float hitSign = 0f;
            for (int a = 0; a < 3; a++)
            {
                float oa = o[a], da = d[a], hh = half[a];
                if (Mathf.Abs(da) < 1e-9f) { if (Mathf.Abs(oa) > hh) return false; continue; }
                float t1 = (-hh - oa) / da, t2 = (hh - oa) / da;
                float sg = da > 0f ? -1f : 1f;   // on entre par la face -x si le rayon va vers +x
                if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
                if (t1 > tmin) { tmin = t1; hitAxis = a; hitSign = sg; }
                tmax = Mathf.Min(tmax, t2);
            }
            if (hitAxis < 0 || tmax < tmin || tmin < 0f) return false;
            t = tmin;
            n = Vector3.zero;
            n[hitAxis] = hitSign;
            return true;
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
            float t; Vector3 n;
            bool onCube = RayBox(o, d, out t, out n);
            if (onCube && (allowTurn == null || allowTurn()))
            {
                mode = Mode.Layer;
                decided = false;
                p0 = o + d * t;
                nrm = n;
                for (int a = 0; a < 3; a++)
                    hitIdx[a] = Mathf.Clamp(Mathf.FloorToInt((p0[a] + half[a]) / cell), 0, pz.dim[a] - 1);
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
                const float k = 3.5f;   // un degre de visee = 3,5 degres de rotation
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
            delta -= nrm * Vector3.Dot(delta, nrm);   // dans le plan de la face touchee
            if (!decided)
            {
                if (delta.magnitude < 0.012f) return;
                int axN = Axis(nrm);
                int best = -1;
                float bv = 0f;
                for (int a = 0; a < 3; a++)
                    if (a != axN && Mathf.Abs(delta[a]) > bv) { bv = Mathf.Abs(delta[a]); best = a; }
                if (best < 0) return;
                aDir = Vector3.zero;
                aDir[best] = Mathf.Sign(delta[best]);
                Vector3 rv = Vector3.Cross(nrm, aDir);       // axe autour duquel la tranche tourne pour que la surface suive le doigt
                int axR = Axis(rv);
                sR = rv[axR] > 0f ? 1 : -1;
                int dm = pz.dim[axR];
                if (dm < 2)
                {   // une seule couche sur cet axe : pas de tranche possible, le glissement fait pivoter le puzzle entier
                    mode = Mode.View;
                    ViewAngles(r, out lastYaw, out lastPitch);
                    return;
                }
                int w = Mathf.Clamp(width, 1, dm - 1);
                int idx = hitIdx[axR];
                int lo, hi;
                if (idx * 2 < dm) { lo = idx; hi = idx + w - 1; } else { hi = idx; lo = idx - w + 1; }
                lo = Mathf.Max(0, lo); hi = Mathf.Min(dm - 1, hi);
                if (lo == 0 && hi == dm - 1) hi = dm - 2;
                quarterOk = pz.SquareSection(axR);
                BeginLayer(new SnepEyePuzzle.Move(axR, lo, hi, 1));
                decided = true;
            }
            float thetaR = Vector3.Dot(delta, aDir) / half3;                 // radians autour de l'axe r
            ang = Mathf.Clamp(thetaR * sR * Mathf.Rad2Deg, -180f, 180f);     // autour de +axe
            SetAngle(ang);
        }

        public void PointerUp()
        {
            if (mode == Mode.View) { mode = Mode.None; return; }
            if (mode != Mode.Layer) return;
            if (!decided) { mode = Mode.None; return; }
            float k = quarterOk ? Mathf.Clamp(Mathf.Round(ang / 90f), -2f, 2f) : Mathf.Round(ang / 180f) * 2f;   // en quarts de tour
            snapFrom = ang;
            snapTo = k * 90f;
            snapT = 0f;
            snapDur = Mathf.Clamp(Mathf.Abs(snapTo - snapFrom) / 90f * 0.18f, 0.06f, 0.3f);
            mode = Mode.Snap;
        }

        static int Axis(Vector3 v)
        {
            float ax = Mathf.Abs(v.x), ay = Mathf.Abs(v.y), az = Mathf.Abs(v.z);
            return ax >= ay && ax >= az ? 0 : (ay >= az ? 1 : 2);
        }

        /// <summary>A appeler a chaque image : fait finir le calage de la tranche apres un glissement, et tourner lentement le puzzle laisse tranquille.</summary>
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
            int k = Mathf.RoundToInt(snapTo / 90f);
            var lm = layerMove;
            mode = Mode.None;
            int q = ((k % 4) + 4) % 4;
            if (q != 0 && onUserMove != null)
                onUserMove(new SnepEyePuzzle.Move(lm.axis, lm.lo, lm.hi, q));   // l'appelant applique le tour au modele...
            Sync();                                                              // ...puis tout est recale dessus
        }

        /// <summary>Libere les maillages et la palette (les objets de la scene partent avec la table 3D).</summary>
        public void Release()
        {
            if (fixedMesh != null) UnityEngine.Object.Destroy(fixedMesh);
            if (moveMesh != null) UnityEngine.Object.Destroy(moveMesh);
            if (atlas != null) UnityEngine.Object.Destroy(atlas);
        }

        public void Destroy()
        {
            Release();
            if (holder != null) UnityEngine.Object.Destroy(holder.gameObject);
        }
    }

    /// <summary>Zone de saisie du puzzle (un Collider) : transmet l'appui, le glissement et le relachement de la telecommande.</summary>
    public sealed class SnepEyeRubikPick : MonoBehaviour, ISnepEyePointerTarget, ISnepEyePointerDrag
    {
        public SnepEyeRubik3D cube;
        public SnepEyeTwisty3D twist;
        public void OnPointerEnter() { }
        public void OnPointerExit() { }
        public void OnPointerHover(Vector3 worldPoint) { }
        public void OnPointerDown(Vector3 worldPoint, int button)
        {
            if (button != 0) return;
            if (cube != null) cube.PointerDown(SnepEyePointer.LastRay);
            else if (twist != null) twist.PointerDown(SnepEyePointer.LastRay);
        }
        public void OnPointerUp(Vector3 worldPoint, int button)
        {
            if (button != 0) return;
            if (cube != null) cube.PointerUp();
            else if (twist != null) twist.PointerUp();
        }
        public void OnDrag(Ray ray)
        {
            if (cube != null) cube.PointerDrag(ray);
            else if (twist != null) twist.PointerDrag(ray);
        }
    }
}
