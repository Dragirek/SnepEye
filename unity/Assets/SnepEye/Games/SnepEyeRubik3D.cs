using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Le Rubik's cube en 3D (sans plateau) : 26 petits cubes avec leurs autocollants.
    /// À la télécommande (ou au regard) : on GLISSE sur une face pour tourner la couche, comme avec les doigts ; en glissant à côté du cube (ou sur une couche du milieu)
    /// on le FAIT PIVOTER. À l'arrivée la couche se cale sur le quart de tour le plus proche (ou revient si le glissement était trop court) puis le modèle est mis à jour.
    /// Un tour de face joué par le programme (mélange, solveur) se fait avec Begin / SetProgress / End : tout est recalé sur SnepEyeRubikGeo à chaque fin de tour, aucune dérive.
    /// </summary>
    public sealed class SnepEyeRubik3D
    {
        const float Sp = 0.052f, Body = 0.050f, Stk = 0.042f, Thick = 0.004f, Half = 0.078f;   // Half : demi-côté du cube entier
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
        // face qu'on tourne selon l'axe (x, y, z) et le côté (- ou +) : x : L R ; y : D U ; z : F B   (U R F D L B = 0..5)
        static readonly int[,] FaceOfAxis = { { 4, 1 }, { 3, 0 }, { 2, 5 } };

        readonly SnepEyeRubikGeo geo;
        readonly Transform holder, root, pivot;
        readonly Transform[] cub = new Transform[SnepEyeRubikGeo.Count];
        readonly List<int> layer = new List<int>();
        int turnFace = -1;

        // ---- interaction
        enum Mode { None, View, Layer, Snap }
        Mode mode = Mode.None;
        Quaternion view = Quaternion.Euler(-22f, 32f, 0f);
        Vector3 p0, nrm;               // point d'appui et normale de la face touchée (repère du cube)
        int[] hitCoord = new int[3];   // coordonnées (-1..1) du petit cube touché
        bool decided;
        Vector3 aDir;                  // sens du glissement (axe unité)
        int sR, layerSide;             // signe de l'axe de rotation ; côté de la couche tournée
        float ang, snapFrom, snapTo, snapT, snapDur;   // angle de la couche autour de la normale de sa face (degrés)
        float lastYaw, lastPitch;

        /// <summary>Appelé quand le joueur a fait un tour avec la main : (mouvement 3*face + 0 / 1 / 2) ; le modèle doit être mis à jour par l'appelant.</summary>
        public Action<int> onUserMove;
        /// <summary>Le joueur peut-il tourner une couche en ce moment ? (pas pendant le mélange ou la résolution)</summary>
        public Func<bool> allowTurn;

        /// <summary>Un glissement ou un calage est en cours : le programme ne lance pas de tour à lui.</summary>
        public bool Busy { get { return mode == Mode.Layer || mode == Mode.Snap; } }

        public SnepEyeRubik3D(SnepEyeTable3D table, SnepEyeRubikGeo model)
        {
            geo = model;
            table.Grow(-0.15f, 0.15f, -0.15f, 0.15f, 0f);   // pas de plateau : seulement la zone qui sert à placer le jeu
            holder = new GameObject("RubikZone").transform;
            holder.SetParent(table.content, false);
            holder.localPosition = new Vector3(0f, 0.10f, 0f);
            var col = holder.gameObject.AddComponent<BoxCollider>();   // zone de saisie : le cube et son entourage
            col.size = new Vector3(0.30f, 0.30f, 0.30f);
            var pick = holder.gameObject.AddComponent<SnepEyeRubikPick>();
            pick.cube = this;
            root = new GameObject("Rubik").transform;
            root.SetParent(holder, false);
            root.localRotation = view;
            pivot = new GameObject("Couche").transform;
            pivot.SetParent(root, false);
            for (int i = 0; i < SnepEyeRubikGeo.Count; i++)
            {
                var g = new GameObject("Cube" + i);
                g.transform.SetParent(root, false);
                cub[i] = g.transform;
                table.Part(g.transform, "Corps", SnepEyeShapes.UnitBox(), null, Vector3.zero, Vector3.one * Body, Dark);
                for (int a = 0; a < 3; a++)
                {
                    int h = geo.home[i][a];
                    if (h == 0) continue;
                    int[] hn = new int[3];
                    hn[a] = h;
                    int face = SnepEyeRubikGeo.FaceOf(hn);
                    // l'autocollant est une plaque mince posée sur la face de ce petit cube (repère du petit cube : axes du monde, sa pose d'origine)
                    Vector3 n = new Vector3(hn[0], hn[1], hn[2]);
                    Vector3 scale = new Vector3(a == 0 ? Thick : Stk, a == 1 ? Thick : Stk, a == 2 ? Thick : Stk);
                    table.Part(g.transform, "Autocollant", SnepEyeShapes.UnitBox(), null, n * (Body * 0.5f + Thick * 0.25f), scale, FaceCol[face]);
                }
            }
            Sync();
        }

        // ================================================================== modèle -> image
        /// <summary>Recale chaque petit cube sur le modèle (position et orientation exactes).</summary>
        public void Sync()
        {
            ReleaseLayer();
            for (int i = 0; i < SnepEyeRubikGeo.Count; i++)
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
            turnFace = -1;
            pivot.localRotation = Quaternion.identity;
        }

        void BeginFace(int face)
        {
            ReleaseLayer();
            turnFace = face;
            pivot.localRotation = Quaternion.identity;
            for (int i = 0; i < SnepEyeRubikGeo.Count; i++)
                if (geo.InLayer(i, face)) { cub[i].SetParent(pivot, true); layer.Add(i); }
        }

        void SetFaceAngle(float deg)
        {
            if (turnFace < 0) return;
            int[] n = SnepEyeRubikGeo.FaceN[turnFace];
            pivot.localRotation = Quaternion.AngleAxis(deg, new Vector3(n[0], n[1], n[2]));
        }

        // ================================================================== tours joués par le programme
        /// <summary>Commence un tour (mouvement 3*face + 0 quart horaire / 1 demi-tour / 2 quart anti-horaire).</summary>
        public void Begin(int move)
        {
            progQ = move % 3;
            BeginFace(move / 3);
        }

        /// <summary>Avancement du tour en cours, de 0 (rien) à 1 (terminé).</summary>
        public void SetProgress(float u)
        {
            if (turnFace < 0) return;
            float angle = progQ == 0 ? 90f : (progQ == 1 ? 180f : -90f);   // quart horaire, demi-tour, quart anti-horaire
            float e = u * u * (3f - 2f * u);                               // départ et arrivée en douceur
            SetFaceAngle(angle * Mathf.Clamp01(e));
        }
        int progQ;

        /// <summary>Termine le tour : à appeler APRÈS avoir appliqué le mouvement au modèle (geo.Turn).</summary>
        public void End() { Sync(); }

        /// <summary>Abandonne un glissement ou un calage en cours (remise à zéro, arrêt) : tout est recalé sur le modèle.</summary>
        public void Cancel()
        {
            mode = Mode.None;
            Sync();
        }

        // ================================================================== main : glisser pour tourner
        static bool RayCube(Vector3 o, Vector3 d, out float t, out Vector3 n)
        {
            t = 0f; n = Vector3.zero;
            float tmin = float.NegativeInfinity, tmax = float.PositiveInfinity;
            int hitAxis = -1;
            float hitSign = 0f;
            for (int a = 0; a < 3; a++)
            {
                float oa = o[a], da = d[a];
                if (Mathf.Abs(da) < 1e-9f) { if (Mathf.Abs(oa) > Half) return false; continue; }
                float t1 = (-Half - oa) / da, t2 = (Half - oa) / da;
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
            bool onCube = RayCube(o, d, out t, out n);
            if (onCube && (allowTurn == null || allowTurn()))
            {
                mode = Mode.Layer;
                decided = false;
                p0 = o + d * t;
                nrm = n;
                for (int a = 0; a < 3; a++) hitCoord[a] = Mathf.Clamp(Mathf.RoundToInt(p0[a] / Sp), -1, 1);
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
                const float k = 3.5f;   // un degré de visée = 3,5 degrés de rotation du cube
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
            delta -= nrm * Vector3.Dot(delta, nrm);   // dans le plan de la face touchée
            if (!decided)
            {
                if (delta.magnitude < 0.012f) return;
                int axN = Axis(nrm);
                int best = -1;
                float bv = 0f;
                for (int a = 0; a < 3; a++)
                    if (a != axN && Mathf.Abs(delta[a]) > bv) { bv = Mathf.Abs(delta[a]); best = a; }
                aDir = Vector3.zero;
                aDir[best] = Mathf.Sign(delta[best]);
                Vector3 rv = Vector3.Cross(nrm, aDir);       // axe autour duquel la couche tourne pour que la surface suive le doigt
                int axR = Axis(rv);
                sR = rv[axR] > 0f ? 1 : -1;
                int coord = hitCoord[axR];
                if (coord == 0)
                {   // couche du milieu : on n'a pas de tour de tranche, le glissement fait pivoter le cube entier
                    mode = Mode.View;
                    ViewAngles(r, out lastYaw, out lastPitch);
                    return;
                }
                layerSide = coord > 0 ? 1 : -1;
                BeginFace(FaceOfAxis[axR, layerSide > 0 ? 1 : 0]);
                decided = true;
            }
            float thetaR = Vector3.Dot(delta, aDir) / Half;                          // radians autour de l'axe r
            float angFace = thetaR * sR * layerSide * Mathf.Rad2Deg;                  // autour de la normale sortante de la face tournée
            ang = Mathf.Clamp(angFace, -180f, 180f);
            SetFaceAngle(ang);
        }

        public void PointerUp()
        {
            if (mode == Mode.View) { mode = Mode.None; return; }
            if (mode != Mode.Layer) return;
            if (!decided) { mode = Mode.None; return; }
            int k = Mathf.Clamp(Mathf.RoundToInt(ang / 90f), -2, 2);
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

        /// <summary>À appeler à chaque image : fait finir le calage de la couche après un glissement.</summary>
        public void Tick(float dt)
        {
            if (mode != Mode.Snap) return;
            snapT += dt / snapDur;
            float u = Mathf.Clamp01(snapT);
            float e = u * u * (3f - 2f * u);
            SetFaceAngle(Mathf.Lerp(snapFrom, snapTo, e));
            if (snapT < 1f) return;
            int k = Mathf.RoundToInt(snapTo / 90f);
            int face = turnFace;
            mode = Mode.None;
            if (k != 0 && face >= 0 && onUserMove != null)
            {
                int q = k == 1 ? 0 : (k == -1 ? 2 : 1);
                onUserMove(face * 3 + q);   // l'appelant applique le tour au modèle...
            }
            Sync();                          // ...puis tout est recalé dessus
        }

        public void Destroy() { if (holder != null) UnityEngine.Object.Destroy(holder.gameObject); }
    }

    /// <summary>Zone de saisie du Rubik's cube (un Collider) : transmet l'appui, le glissement et le relâchement de la télécommande.</summary>
    public sealed class SnepEyeRubikPick : MonoBehaviour, ISnepEyePointerTarget, ISnepEyePointerDrag
    {
        public SnepEyeRubik3D cube;
        public void OnPointerEnter() { }
        public void OnPointerExit() { }
        public void OnPointerHover(Vector3 worldPoint) { }
        public void OnPointerDown(Vector3 worldPoint, int button) { if (button == 0 && cube != null) cube.PointerDown(SnepEyePointer.LastRay); }
        public void OnPointerUp(Vector3 worldPoint, int button) { if (button == 0 && cube != null) cube.PointerUp(); }
        public void OnDrag(Ray ray) { if (cube != null) cube.PointerDrag(ray); }
    }
}
