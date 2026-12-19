using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>
    /// Rubik's Cube et ses cousins : du 2x2x2 au 100x100x100, et des puzzles en pave (domino, tour, plaque...). On tourne une tranche a la main en glissant (ou le puzzle entier), on le melange,
    /// et la RESOLUTION AUTOMATIQUE se regarde en 3D : solveur de Kociemba pour le 3x3x3 (une vingtaine de mouvements), retour arriere des mouvements joues pour les autres tailles. La resolution se met
    /// en pause n'importe ou (meme au milieu d'un tour), s'arrete, se regle en vitesse, et le nombre de mouvements est compte (toi, melange, solveur). Le puzzle tourne lentement sur lui-meme
    /// tant qu'on n'y touche pas (ca se coupe). Le calcul de la solution tourne dans un autre thread : le casque ne saccade pas.
    /// </summary>
    public sealed class SnepEyeRubikApp : SnepEyeGameWindow
    {
        enum Mode { Idle, Scramble, Solve }

        const string PrefSpeed = "snepeye_rubik_speed", PrefShape = "snepeye_rubik_shape", PrefSize = "snepeye_rubik_size", PrefSpin = "snepeye_rubik_spin";
        static readonly string[] Shapes = { "Cube", "Domino", "Tour haute", "Pave", "Plaque", "Tour double" };

        readonly SnepEyeRubikGeo geo = new SnepEyeRubikGeo();   // pont vers le solveur de Kociemba (3x3x3 seulement)
        readonly System.Random rnd = new System.Random();
        SnepEyePuzzle pz;
        SnepEyeRubik3D v3;
        Mode mode = Mode.Idle;
        List<SnepEyePuzzle.Move> queue = new List<SnepEyePuzzle.Move>();   // mouvements a jouer
        int qi;                                // prochain mouvement de la file
        bool curOn;                            // un mouvement est en cours
        SnepEyePuzzle.Move cur;
        float curT, curDur;
        bool paused, solving, mixed, bannerShown;
        Task<int[]> job;
        List<SnepEyePuzzle.Move> solution = new List<SnepEyePuzzle.Move>();   // derniere solution calculee (pour l'affichage)
        int userMoves, scrambleLen, solverMoves;
        string note = "";
        float speed = 2.5f;                    // mouvements par seconde du solveur
        int shape, size = 3, thick = 1;
        bool spin = true;

        Text statusText, countText, solText, pauseText;

        public SnepEyeRubikApp(SnepEyeDock d) : base(d, "rubik", "Rubik's Cube", "rubik", "Rubik's Cube : du 2x2x2 au 100x100x100 et en pave, melange-le, tourne-le ou regarde le solveur le resoudre en 3D, avec pause et compteur de mouvements.", 600f)
        {
            try
            {
                speed = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSpeed, 2.5f), 0.5f, 12f);
                shape = Mathf.Clamp(PlayerPrefs.GetInt(PrefShape, 0), 0, Shapes.Length - 1);
                size = Mathf.Clamp(PlayerPrefs.GetInt(PrefSize, 3), 2, SnepEyePuzzle.MaxDim);
                spin = PlayerPrefs.GetInt(PrefSpin, 1) != 0;
            }
            catch (Exception) { }
            pz = MakePuzzle();
        }

        // ---------------------------------------------------------------- formes
        static void Dims(int shape, int n, out int a, out int b, out int c)
        {
            a = n; b = n; c = n;
            switch (shape)
            {
                case 1: c = Math.Max(1, n - 1); break;         // domino : un cube auquel il manque une couche
                case 2: c = n + 1; break;                       // tour : une couche de plus
                case 3: b = n + 1; c = n + 2; break;            // pave : trois cotes differents
                case 4: c = 1; break;                           // plaque : une seule couche d'epaisseur (a 3x3x1 : le « Floppy »)
                case 5: c = 2 * n; break;                       // tour double
            }
            int m = SnepEyePuzzle.MaxDim;
            a = Math.Min(a, m); b = Math.Min(b, m); c = Math.Min(c, m);
        }

        SnepEyePuzzle MakePuzzle()
        {
            int a, b, c;
            Dims(shape, size, out a, out b, out c);
            return new SnepEyePuzzle(a, b, c);
        }

        int MaxDim { get { return Math.Max(pz.dim[0], Math.Max(pz.dim[1], pz.dim[2])); } }
        bool Is333 { get { return pz.dim[0] == 3 && pz.dim[1] == 3 && pz.dim[2] == 3; } }

        void Save()
        {
            try
            {
                PlayerPrefs.SetInt(PrefShape, shape);
                PlayerPrefs.SetInt(PrefSize, size);
                PlayerPrefs.SetInt(PrefSpin, spin ? 1 : 0);
            }
            catch (Exception) { }
        }

        /// <summary>Nouveau puzzle (forme ou taille changee) : tout est arrete et la fenetre est reconstruite.</summary>
        void NewPuzzle()
        {
            Halt(false);
            pz = MakePuzzle();
            thick = 1;
            userMoves = scrambleLen = solverMoves = 0;
            solution = new List<SnepEyePuzzle.Move>();
            mixed = false; bannerShown = false;
            note = "";
            Save();
            ClearBanner();
            Rebuild();
        }

        void NextShape() { shape = (shape + 1) % Shapes.Length; NewPuzzle(); }
        void ChangeSize(int d) { int n = Mathf.Clamp(size + d, 2, SnepEyePuzzle.MaxDim); if (n == size) return; size = n; NewPuzzle(); }
        void ToggleSpin() { spin = !spin; Save(); if (v3 != null) v3.autoSpin = spin; Rebuild(); }

        // ---------------------------------------------------------------- cycle de vie
        protected override void GameReset()
        {
            Halt(false);
            pz.Reset();
            userMoves = scrambleLen = solverMoves = 0;
            solution = new List<SnepEyePuzzle.Move>();
            mixed = false; bannerShown = false;
            note = "";
        }

        protected override void GameClosed() { if (v3 != null) v3.Release(); v3 = null; Halt(false); }   // la table 3D est detruite avec la fenetre : on n'y touche plus

        protected override void GameHidden() { }

        protected override void GameRebuildStart()
        {
            // la fenetre est reconstruite (la table 3D est videe) : un tour a moitie fait est termine tout de suite pour que le modele reste juste
            if (curOn)
            {
                pz.Turn(cur); curOn = false; qi++;
                if (mode == Mode.Solve) solverMoves++;
            }
            if (v3 != null) v3.Release();
            v3 = null; statusText = countText = solText = pauseText = null;
        }

        /// <summary>Arrete tout : le tour en cours est termine d'un coup, la file est videe, le calcul du solveur est annule.</summary>
        void Halt(bool unused)
        {
            if (curOn) { pz.Turn(cur); curOn = false; }
            queue.Clear(); qi = 0;
            mode = Mode.Idle; paused = false;
            if (solving) { SnepEyeRubikSolver.Cancel = true; solving = false; }
            job = null;
            if (v3 != null) v3.Cancel();   // abandonne un glissement en cours et recale le puzzle sur le modele
        }

        // ---------------------------------------------------------------- fenetre
        protected override void GameBuild()
        {
            ViewBar();
            statusText = Lbl("", 40, 26, TextAnchor.MiddleCenter);
            statusText.fontStyle = FontStyle.Bold;
            countText = Lbl("", 30, 19, TextAnchor.MiddleCenter);
            BtnRow(52f, 22, "Melanger", (Action)Scramble, "Resoudre", (Action)StartSolve, "Remettre a zero", (Action)ResetCube);
            var row = BtnRow(52f, 22, "Pause", (Action)TogglePause, "Stop", (Action)StopAll);
            pauseText = row[0].GetComponentInChildren<Text>();
            refreshers.Add(() => { if (pauseText != null) pauseText.text = SnepEyeLoc.T(paused ? "Reprendre" : "Pause"); });
            SliderRow("Vitesse", 0.5f, 12f, () => speed, v => { speed = v; try { PlayerPrefs.SetFloat(PrefSpeed, v); } catch (Exception) { } }, v => v.ToString("0.0") + " /s");

            Lbl(SnepEyeLoc.T("Puzzle") + " : " + pz.dim[0] + " x " + pz.dim[1] + " x " + pz.dim[2], 34, 22, TextAnchor.MiddleCenter);
            BtnRow(48f, 20,
                SnepEyeLoc.T("Forme") + " : " + SnepEyeLoc.T(Shapes[shape]), (Action)NextShape,
                SnepEyeLoc.T("Rotation lente") + " : " + SnepEyeLoc.T(spin ? "oui" : "non"), (Action)ToggleSpin);
            BtnRow(48f, 20, "-10", (Action)(() => ChangeSize(-10)), "-1", (Action)(() => ChangeSize(-1)), "+1", (Action)(() => ChangeSize(1)), "+10", (Action)(() => ChangeSize(10)));
            int maxThick = Mathf.Max(2, MaxDim - 1);
            SliderRow("Epaisseur de la tranche", 1f, maxThick, () => thick, v => { thick = Mathf.Clamp(Mathf.RoundToInt(v), 1, maxThick); if (v3 != null) v3.width = thick; }, v => Mathf.RoundToInt(v).ToString(), 54f, true);

            Para("Glisse sur une face pour tourner la tranche touchee (son epaisseur se regle au-dessus). Glisse a cote du puzzle pour le faire pivoter. Le calage se fait au quart de tour le plus proche, ou au demi-tour quand la section n'est pas carree.", 80, 17);
            if (MaxDim >= 30) Para("Tres grand puzzle : chaque tour demande un temps de calcul, le melange est lent.", 44, 17);
            solText = Para("", 80, 18);

            var tb = EnsureTable(new Color(0.08f, 0.10f, 0.16f));
            if (tb != null)
            {
                try
                {
                    v3 = new SnepEyeRubik3D(tb, pz);
                    v3.allowTurn = CanUserTurn; v3.onUserMove = OnUserMove;
                    v3.autoSpin = spin; v3.width = Mathf.Clamp(thick, 1, Mathf.Max(1, MaxDim - 1));
                }
                catch (Exception e) { Fail3D(e); v3 = null; }
            }
            RefreshTexts();
            Refresh();
        }

        // ---------------------------------------------------------------- actions
        float Dur() { return Mathf.Clamp(0.9f / Mathf.Max(0.5f, speed), 0.06f, 1.6f); }

        bool Busy { get { return solving || mode == Mode.Scramble || mode == Mode.Solve || curOn || qi < queue.Count || (v3 != null && v3.Busy); } }

        // le joueur ne tourne une tranche que quand le programme ne joue rien (ni melange, ni resolution, meme en pause)
        bool CanUserTurn() { return !solving && mode == Mode.Idle && !curOn && qi >= queue.Count; }

        void OnUserMove(SnepEyePuzzle.Move m)
        {
            pz.Turn(m);
            userMoves++;
            note = "";
            ClearBanner(); bannerShown = false;
            Play(SnepEyeGameSound.Id.Clack, 0.35f);
            if (pz.IsSolved()) { pz.hist.Clear(); if (mixed) ShowDone("Bravo !"); }
            else mixed = true;
            RefreshTexts();
        }

        int ScrambleLength()
        {
            int m = MaxDim;
            return m <= 2 ? 12 : (m == 3 ? 20 : Math.Min(70, 15 + 3 * m));
        }

        void Scramble()
        {
            if (Busy) return;
            ClearBanner(); bannerShown = false;
            queue = new List<SnepEyePuzzle.Move>();
            int len = ScrambleLength();
            int maxW = MaxDim >= 4 ? Math.Max(1, MaxDim / 2) : 1;
            SnepEyePuzzle.Move? last = null;
            // RandomMove ne propose que des mouvements permis (quart de tour seulement si la section est carree, jamais tout le puzzle)
            for (int i = 0; i < len; i++)
            {
                var m = pz.RandomMove(rnd, last, maxW);
                queue.Add(m);
                last = m;
            }
            qi = 0; mode = Mode.Scramble;
            scrambleLen = len; userMoves = 0; solverMoves = 0;
            solution = new List<SnepEyePuzzle.Move>();
            mixed = true; note = "";
            RefreshTexts();
        }

        void StartSolve()
        {
            if (Busy) return;
            if (pz.IsSolved()) { note = SnepEyeLoc.T("Le cube est deja resolu : melange-le d'abord."); RefreshTexts(); return; }
            ClearBanner(); bannerShown = false;
            if (Is333 && pz.ToGeo(geo))
            {
                var cp = new int[8]; var co = new int[8]; var ep = new int[12]; var eo = new int[12];
                geo.ToCubie(cp, co, ep, eo);
                SnepEyeRubikSolver.Cancel = false;
                job = Task.Run(() => SnepEyeRubikSolver.Solve(cp, co, ep, eo, 30));
                solving = true; note = "";
            }
            else
            {
                // autres tailles : on rejoue a l'envers les mouvements notes depuis l'etat resolu
                var undo = pz.UndoAll();
                if (undo.Count == 0) { note = SnepEyeLoc.T("Pas de solution connue pour cette position : remets le puzzle a zero."); RefreshTexts(); return; }
                solution = undo;
                queue = new List<SnepEyePuzzle.Move>(undo); qi = 0; solverMoves = 0;
                mode = Mode.Solve; paused = false; note = "";
            }
            RefreshTexts();
        }

        void OnSolverDone()
        {
            var t = job; job = null; solving = false;
            int[] sol = null;
            try { sol = t != null ? t.Result : null; } catch (Exception e) { Debug.LogWarning("SnepEye : solveur du Rubik's Cube : " + e.Message); }
            if (sol == null) { note = SnepEyeLoc.T("Pas de solution trouvee (calcul annule ou trop long)."); RefreshTexts(); return; }
            var list = new List<SnepEyePuzzle.Move>(sol.Length);
            for (int i = 0; i < sol.Length; i++) list.Add(pz.SolverMove(sol[i]));
            solution = list;
            queue = new List<SnepEyePuzzle.Move>(list); qi = 0; solverMoves = 0;
            mode = list.Count > 0 ? Mode.Solve : Mode.Idle;
            paused = false;
            RefreshTexts();
        }

        void TogglePause()
        {
            if (mode != Mode.Solve && mode != Mode.Scramble && !solving) return;
            paused = !paused;
            Refresh();
            RefreshTexts();
        }

        void StopAll()
        {
            Halt(true);
            note = "";
            RefreshTexts();
        }

        void ResetCube()
        {
            Halt(false);
            pz.Reset();
            if (v3 != null) v3.End();
            ClearBanner(); bannerShown = false;
            userMoves = scrambleLen = solverMoves = 0;
            solution = new List<SnepEyePuzzle.Move>(); mixed = false; note = "";
            RefreshTexts();
        }

        // ---------------------------------------------------------------- animation
        protected override void GameTick()
        {
            if (job != null && job.IsCompleted) OnSolverDone();
            float dtu = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (v3 != null) v3.Tick(dtu);   // calage d'une tranche tournee a la main, rotation lente (aussi pendant la pause)
            if (paused || solving) return;
            if (!curOn)
            {
                if (qi >= queue.Count)
                {
                    if (mode != Mode.Idle) EndQueue();
                    return;
                }
                if (v3 != null && v3.Busy) return;   // le joueur tient une tranche : on attend qu'il la lache
                cur = queue[qi];
                curOn = true;
                curT = 0f;
                curDur = mode == Mode.Scramble ? 0.08f : Dur();
                if (v3 != null) v3.Begin(cur);
            }
            curT += dtu;
            float u = curDur <= 0f ? 1f : curT / curDur;
            if (u >= 1f) FinishTurn();
            else if (v3 != null) v3.SetProgress(u);
        }

        void FinishTurn()
        {
            pz.Turn(cur);
            if (v3 != null) v3.End();
            curOn = false; qi++;
            if (mode == Mode.Solve) solverMoves++;
            if (mode != Mode.Scramble) Play(SnepEyeGameSound.Id.Clack, 0.35f);
            RefreshTexts();
        }

        void EndQueue()
        {
            Mode was = mode;
            mode = Mode.Idle;
            queue.Clear(); qi = 0;
            if (was == Mode.Solve && pz.IsSolved())
            {
                pz.hist.Clear();
                note = SnepEyeLoc.F("Resolu en {0} mouvements.", solverMoves);
                ShowDone("Resolu !");
            }
            else if (was == Mode.Scramble) note = SnepEyeLoc.T("Melange termine : appuie sur Resoudre pour voir le solveur.");
            RefreshTexts();
        }

        void ShowDone(string text)
        {
            if (bannerShown) return;
            bannerShown = true;
            Banner(7, SnepEyeLoc.T(text), new Color(0.4f, 1f, 0.5f), new Vector3(0f, 0.2f, 0.05f), 0.26f);
            Play(SnepEyeGameSound.Id.Win2, 0.9f);
            ShootConfetti(70);
        }

        // ---------------------------------------------------------------- affichage
        void RefreshTexts()
        {
            if (statusText == null) return;
            string s;
            if (solving) s = SnepEyeLoc.T(paused ? "Pause (calcul en cours)" : "Calcul de la solution...");
            else if (mode == Mode.Solve) s = SnepEyeLoc.F(paused ? "Pause : {0} / {1}" : "Resolution : {0} / {1}", solverMoves, solution.Count);
            else if (mode == Mode.Scramble) s = SnepEyeLoc.T(paused ? "Pause (melange)" : "Melange en cours...");
            else if (pz.IsSolved()) s = SnepEyeLoc.T(mixed ? "Cube resolu !" : "Cube resolu");
            else s = SnepEyeLoc.T(mixed ? "Cube melange" : "Cube en desordre");
            statusText.text = s;
            countText.text = !string.IsNullOrEmpty(note) ? note
                : SnepEyeLoc.F("Mouvements : toi {0}   melange {1}   solveur {2} / {3}", userMoves, scrambleLen, solverMoves, solution.Count);
            if (solText == null) return;
            if (solution.Count == 0) { solText.text = ""; return; }
            var sb = new StringBuilder();
            int shown = Math.Min(solution.Count, 80);   // une longue solution ne remplit pas toute la fenetre
            int from = Math.Max(0, Math.Min(solverMoves - 10, solution.Count - shown));
            if (from > 0) sb.Append("... ");
            for (int i = from; i < from + shown; i++)
            {
                string n = SnepEyePuzzle.Name(solution[i]);
                if (i < solverMoves) sb.Append("<color=#6f7f90>").Append(n).Append("</color>");
                else if (i == solverMoves && mode == Mode.Solve) sb.Append("<b><color=#ffd54a>").Append(n).Append("</color></b>");
                else sb.Append(n);
                sb.Append(' ');
            }
            if (from + shown < solution.Count) sb.Append("...");
            solText.text = sb.ToString();
        }
    }
}
