using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>
    /// Rubik's Cube (du 2x2x2 au 100x100x100), Pyraminx, Megaminx et Skewb. On tourne une couche a la main en glissant (ou le puzzle entier), on le melange,
    /// et la RESOLUTION AUTOMATIQUE se regarde en 3D : solveur de Kociemba pour le 3x3x3 (une vingtaine de mouvements), retour arriere des mouvements joues pour tous les autres. La resolution se met
    /// en pause n'importe ou (meme au milieu d'un tour), s'arrete, se regle en vitesse, et le nombre de mouvements est compte (toi, melange, solveur). Le puzzle tourne lentement sur lui-meme
    /// tant qu'on n'y touche pas (ca se coupe). Le calcul de la solution tourne dans un autre thread : le casque ne saccade pas.
    /// </summary>
    public sealed class SnepEyeRubikApp : SnepEyeGameWindow
    {
        enum Mode { Idle, Scramble, Solve }

        const string PrefSpeed = "snepeye_rubik_speed", PrefShape = "snepeye_rubik_shape", PrefSize = "snepeye_rubik_size", PrefSpin = "snepeye_rubik_spin";
        static readonly string[] Shapes = { "Cube", "Pyraminx", "Megaminx", "Skewb" };

        readonly SnepEyeRubikGeo geo = new SnepEyeRubikGeo();   // pont vers le solveur de Kociemba (3x3x3 seulement)
        readonly System.Random rnd = new System.Random();
        ISnepEyeTwist pz;                      // le cube (SnepEyePuzzle) ou un puzzle a facettes (SnepEyeTwisty)
        ISnepEyeTwistView v3;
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
        int shape, size = 3;
        bool spin = true;

        Text statusText, countText, pauseText;
        float[] scrDur;                        // duree de chaque tour du melange (somme = 5 s)
        List<SnepEyePuzzle.Move>[] hiddenBefore;   // tours joues sans animation juste avant le tour anime d'indice i (grands puzzles)
        float solveElapsed, etaTimer;          // chrono de la resolution (hors pause) et rafraichissement du temps restant

        public SnepEyeRubikApp(SnepEyeDock d) : base(d, "rubik", "Rubik's Cube", "rubik", "Rubik's Cube, Pyraminx, Megaminx ou Skewb : melange-le, tourne-le ou regarde le solveur le resoudre en 3D, avec pause et compteur de mouvements.", 600f)
        {
            try
            {
                speed = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSpeed, 2.5f), 0.5f, 12f);
                shape = PlayerPrefs.GetInt(PrefShape, 0);
                if (shape < 0 || shape >= Shapes.Length) shape = 0;   // anciennes formes (pave, tour...) retirees
                size = Mathf.Clamp(PlayerPrefs.GetInt(PrefSize, 3), 2, SnepEyePuzzle.MaxDim);
                spin = PlayerPrefs.GetInt(PrefSpin, 1) != 0;
            }
            catch (Exception) { }
            pz = MakePuzzle();
        }

        // ---------------------------------------------------------------- formes
        SnepEyePuzzle Cube { get { return pz as SnepEyePuzzle; } }
        bool IsCube { get { return shape == 0; } }
        bool Is333 { get { return IsCube && size == 3; } }

        ISnepEyeTwist MakePuzzle()
        {
            if (shape != 0)
            {
                try
                {
                    return new SnepEyeTwisty(shape == 1 ? SnepEyeTwisty.Kind.Pyraminx : (shape == 2 ? SnepEyeTwisty.Kind.Megaminx : SnepEyeTwisty.Kind.Skewb));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("SnepEye : puzzle " + Shapes[shape] + " impossible, retour au cube : " + e.Message);
                    shape = 0;
                    note = SnepEyeLoc.T("Ce puzzle n'a pas pu etre construit : retour au cube.");
                }
            }
            return new SnepEyePuzzle(size, size, size);
        }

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
            note = "";
            pz = MakePuzzle();
            userMoves = scrambleLen = solverMoves = 0;
            solution = new List<SnepEyePuzzle.Move>();
            mixed = false; bannerShown = false;
            Save();
            ClearBanner();
            Rebuild();
        }

        void NextShape() { shape = (shape + 1) % Shapes.Length; NewPuzzle(); }
        void ChangeSize(int d) { int n = Mathf.Clamp(size + d, 2, SnepEyePuzzle.MaxDim); if (n == size) return; size = n; NewPuzzle(); }
        void ToggleSpin() { spin = !spin; Save(); if (v3 != null) v3.SetAutoSpin(spin); Rebuild(); }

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
            v3 = null; statusText = countText = pauseText = null;
        }

        /// <summary>Arrete tout : le tour en cours est termine d'un coup, la file est videe, le calcul du solveur est annule.</summary>
        void Halt(bool unused)
        {
            if (curOn) { pz.Turn(cur); curOn = false; }
            queue.Clear(); qi = 0;
            hiddenBefore = null;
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

            Lbl(IsCube ? SnepEyeLoc.T("Puzzle") + " : " + size + " x " + size + " x " + size : SnepEyeLoc.T(Shapes[shape]), 34, 22, TextAnchor.MiddleCenter);
            BtnRow(48f, 20,
                SnepEyeLoc.T("Forme") + " : " + SnepEyeLoc.T(Shapes[shape]), (Action)NextShape,
                SnepEyeLoc.T("Rotation lente") + " : " + SnepEyeLoc.T(spin ? "oui" : "non"), (Action)ToggleSpin);
            if (IsCube) BtnRow(48f, 20, "-10", (Action)(() => ChangeSize(-10)), "-1", (Action)(() => ChangeSize(-1)), "+1", (Action)(() => ChangeSize(1)), "+10", (Action)(() => ChangeSize(10)));

            Para("Glisse sur une face (un autocollant) pour tourner sa couche. Glisse a cote du puzzle pour le faire pivoter. Le calage se fait au pas de rotation le plus proche.", 62, 17);
            if (IsCube && size >= 30) Para("Tres grand puzzle : chaque tour demande un temps de calcul, le melange est lent.", 44, 17);

            var tb = EnsureTable(new Color(0.08f, 0.10f, 0.16f));
            if (tb != null)
            {
                try
                {
                    if (IsCube) v3 = new SnepEyeRubik3D(tb, Cube);
                    else v3 = new SnepEyeTwisty3D(tb, (SnepEyeTwisty)pz);
                    v3.SetCallbacks(CanUserTurn, OnUserMove);
                    v3.SetAutoSpin(spin);
                }
                catch (Exception e) { Fail3D(e); v3 = null; }
            }
            RefreshTexts();
            Refresh();
        }

        // ---------------------------------------------------------------- actions
        /// <summary>Le melange demarre et finit doucement et va vite au milieu (la duree de chaque tour suit une courbe en cloche sur toute la sequence).
        /// La resolution, elle, garde une cadence constante : on la regarde tranquillement.</summary>
        static float ScrambleSpeed(int j, int n)
        {
            float sn = Mathf.Sin(Mathf.PI * (j + 0.5f) / Mathf.Max(1, n));
            return 0.16f + 0.84f * sn * sn;     // vitesse relative : 0,16 aux extremites, 1 au milieu
        }

        float ScrambleDur() { return scrDur != null && qi < scrDur.Length ? scrDur[qi] : 0.1f; }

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
            if (pz.IsSolved()) { pz.ClearHistory(); if (mixed) ShowDone("Bravo !"); }
            else mixed = true;
            RefreshTexts();
        }

        void Scramble()
        {
            if (Busy) return;
            ClearBanner(); bannerShown = false;
            // le melange dure 5 s quelle que soit la taille : au plus 40 tours sont animes, les autres (grands cubes) sont joues sans animation entre deux tours animes
            var all = pz.ScrambleMoves(rnd);
            int len = all.Count;
            int anim = Math.Min(len, 40), hid = len - anim;
            queue = all.GetRange(hid, anim);
            hiddenBefore = new List<SnepEyePuzzle.Move>[anim];
            for (int j = 0; j < anim; j++)
            {
                int a = (int)((long)j * hid / anim), b = (int)((long)(j + 1) * hid / anim);
                if (b > a) hiddenBefore[j] = all.GetRange(a, b - a);
            }
            scrDur = new float[anim];
            float sw = 0f;
            for (int j = 0; j < anim; j++) { scrDur[j] = 1f / ScrambleSpeed(j, anim); sw += scrDur[j]; }
            for (int j = 0; j < anim; j++) scrDur[j] *= 5f / sw;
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
            if (Is333 && Cube.ToGeo(geo))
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
                queue = new List<SnepEyePuzzle.Move>(undo); qi = 0; solverMoves = 0; solveElapsed = 0f; etaTimer = 0f;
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
            for (int i = 0; i < sol.Length; i++) list.Add(Cube.SolverMove(sol[i]));
            solution = list;
            queue = new List<SnepEyePuzzle.Move>(list); qi = 0; solverMoves = 0; solveElapsed = 0f; etaTimer = 0f;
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
            if (mode == Mode.Solve)
            {
                solveElapsed += dtu;
                etaTimer += dtu;
                if (etaTimer >= 0.25f) { etaTimer = 0f; RefreshTexts(); }
            }
            if (!curOn)
            {
                if (qi >= queue.Count)
                {
                    if (mode != Mode.Idle) EndQueue();
                    return;
                }
                if (v3 != null && v3.Busy) return;   // le joueur tient une tranche : on attend qu'il la lache
                if (mode == Mode.Scramble && hiddenBefore != null && qi < hiddenBefore.Length && hiddenBefore[qi] != null)
                {
                    foreach (var h in hiddenBefore[qi]) pz.Turn(h);   // tours sans animation (grands puzzles), puis l'image est refaite d'un coup
                    hiddenBefore[qi] = null;
                    if (v3 != null) v3.End();
                }
                cur = queue[qi];
                curOn = true;
                curT = 0f;
                curDur = mode == Mode.Scramble ? ScrambleDur() : Dur();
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
                pz.ClearHistory();
                note = SnepEyeLoc.F("Resolu en {0} mouvements.", solverMoves);
                ShowDone("Resolu !");
            }
            else if (was == Mode.Scramble) note = SnepEyeLoc.T("Melange termine : appuie sur Resoudre pour voir le solveur.");
            RefreshTexts();
        }

        /// <summary>Temps restant estime de la resolution : la duree reelle moyenne d'un tour depuis le debut (la duree reglee tant que moins de 3 tours sont faits).</summary>
        float SolveRemaining()
        {
            float done = solverMoves + (curOn && curDur > 0f ? Mathf.Clamp01(curT / curDur) : 0f);
            float left = Mathf.Max(0f, solution.Count - done);
            float per = solverMoves >= 3 && solveElapsed > 0f ? solveElapsed / Mathf.Max(1f, done) : Dur();
            return left * per;
        }

        static string Clock(float sec)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(sec));
            return s >= 3600 ? string.Format("{0}:{1:00}:{2:00}", s / 3600, (s / 60) % 60, s % 60) : string.Format("{0}:{1:00}", s / 60, s % 60);
        }

        void ShowDone(string text)
        {
            if (bannerShown) return;
            bannerShown = true;
            Banner(7, SnepEyeLoc.T(text), new Color(0.4f, 1f, 0.5f), new Vector3(0f, (v3 != null ? v3.TopY : 0.25f) + 0.06f, 0.05f), 0.26f);   // au-dessus du puzzle : le texte ne le traverse plus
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
            if (!string.IsNullOrEmpty(note)) countText.text = note;
            else if (mode == Mode.Solve && !solving) countText.text = SnepEyeLoc.F("Temps restant : {0}   ecoule : {1}", Clock(SolveRemaining()), Clock(solveElapsed));
            else countText.text = SnepEyeLoc.F("Mouvements : toi {0}   melange {1}   solveur {2} / {3}", userMoves, scrambleLen, solverMoves, solution.Count);
        }
    }
}
