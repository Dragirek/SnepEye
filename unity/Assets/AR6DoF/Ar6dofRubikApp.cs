using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace AR6DoF
{
    /// <summary>
    /// Rubik's cube : mélange, tours de face à la main et RÉSOLUTION AUTOMATIQUE qu'on regarde se faire en 3D sur la table. La résolution se met en pause
    /// n'importe où (même au milieu d'un tour), s'arrête, se règle en vitesse, et le nombre de mouvements est compté (toi, mélange, solveur).
    /// Le calcul de la solution (Ar6dofRubikSolver) tourne dans un autre thread : le casque ne saccade pas.
    /// </summary>
    public sealed class Ar6dofRubikApp : Ar6dofGameWindow
    {
        enum Mode { Idle, Scramble, Manual, Solve }

        const string PrefSpeed = "ar6dof_rubik_speed";
        const float Cell = 17f;
        static readonly int[] NetCol = { 1, 2, 1, 1, 0, 3 };   // colonne et ligne de chaque face dans le patron : U R F D L B
        static readonly int[] NetRow = { 0, 1, 1, 2, 1, 1 };

        readonly Ar6dofRubikGeo geo = new Ar6dofRubikGeo();
        readonly System.Random rnd = new System.Random();
        Ar6dofRubik3D v3;
        Mode mode = Mode.Idle;
        List<int> queue = new List<int>();     // mouvements à jouer
        int qi;                                // prochain mouvement de la file
        int cur = -1;                          // mouvement en cours (-1 : aucun)
        float curT, curDur;
        bool paused, solving, mixed, bannerShown;
        Task<int[]> job;
        int[] solution = new int[0];           // dernière solution calculée (pour l'affichage)
        int userMoves, scrambleLen, solverMoves;
        string note = "";
        float speed = 2.5f;                    // mouvements par seconde du solveur

        Text statusText, countText, solText, pauseText;
        Image[] net;
        readonly int[] netColors = new int[54];

        public Ar6dofRubikApp(Ar6dofDock d) : base(d, "rubik", "Rubik's Cube", "rubik", "Rubik's Cube : mélange-le, tourne-le ou regarde le solveur le résoudre en 3D, avec pause et compteur de mouvements.", 600f)
        {
            try { speed = Mathf.Clamp(PlayerPrefs.GetFloat(PrefSpeed, 2.5f), 0.5f, 12f); } catch (Exception) { }
        }

        // ---------------------------------------------------------------- cycle de vie
        protected override void GameReset()
        {
            Halt(false);
            geo.Reset();
            userMoves = scrambleLen = solverMoves = 0;
            solution = new int[0];
            mixed = false; bannerShown = false;
            note = "";
        }

        protected override void GameClosed() { Halt(false); }

        protected override void GameHidden() { }

        protected override void GameRebuildStart()
        {
            // la fenêtre est reconstruite (la table 3D est vidée) : un tour à moitié fait est terminé tout de suite pour que le modèle reste juste
            if (cur >= 0)
            {
                geo.Turn(cur); cur = -1; qi++;
                if (mode == Mode.Solve) solverMoves++; else if (mode == Mode.Manual) userMoves++;
            }
            v3 = null; net = null; statusText = countText = solText = pauseText = null;
        }

        /// <summary>Arrête tout : le tour en cours est terminé d'un coup, la file est vidée, le calcul du solveur est annulé.</summary>
        void Halt(bool sync)
        {
            if (cur >= 0) { geo.Turn(cur); cur = -1; }
            queue.Clear(); qi = 0;
            mode = Mode.Idle; paused = false;
            if (solving) { Ar6dofRubikSolver.Cancel = true; solving = false; }
            job = null;
            if (sync) { if (v3 != null) v3.End(); RefreshNet(); }
        }

        // ---------------------------------------------------------------- fenêtre
        protected override void GameBuild()
        {
            ViewBar();
            statusText = Lbl("", 40, 26, TextAnchor.MiddleCenter);
            statusText.fontStyle = FontStyle.Bold;
            countText = Lbl("", 30, 19, TextAnchor.MiddleCenter);
            BtnRow(52f, 22, "Melanger", (Action)Scramble, "Resoudre", (Action)StartSolve, "Remettre a zero", (Action)ResetCube);
            var row = BtnRow(52f, 22, "Pause", (Action)TogglePause, "Stop", (Action)StopAll);
            pauseText = row[0].GetComponentInChildren<Text>();
            refreshers.Add(() => { if (pauseText != null) pauseText.text = Ar6dofLoc.T(paused ? "Reprendre" : "Pause"); });
            SliderRow("Vitesse", 0.5f, 12f, () => speed, v => { speed = v; try { PlayerPrefs.SetFloat(PrefSpeed, v); } catch (Exception) { } }, v => v.ToString("0.0") + " /s");

            Section("Tourner une face");
            var top = new object[12];
            var prime = new object[12];
            string[] fn = { "U", "D", "L", "R", "F", "B" };
            int[] fi = { 0, 3, 4, 1, 2, 5 };
            for (int k = 0; k < 6; k++)
            {
                int face = fi[k];
                top[2 * k] = fn[k];
                top[2 * k + 1] = (Action)(() => ManualMove(face * 3));
                prime[2 * k] = fn[k] + "'";
                prime[2 * k + 1] = (Action)(() => ManualMove(face * 3 + 2));
            }
            BtnRow(42f, 21, top);
            BtnRow(42f, 21, prime);

            // patron à plat : toujours visible (et seule vue du cube quand la 3D est coupée)
            Space(4f);
            float t0 = y;
            net = new Image[54];
            for (int f = 0; f < 6; f++)
                for (int r = 0; r < 3; r++)
                    for (int c = 0; c < 3; c++)
                    {
                        int gx = NetCol[f] * 3 + c, gy = NetRow[f] * 3 + r;
                        net[f * 9 + r * 3 + c] = Ar6dofGameUi.Panel(content, new Vector2((gx - 5.5f) * Cell, -(t0 + (gy + 0.5f) * Cell)), new Vector2(Cell - 2f, Cell - 2f), Color.gray);
                    }
            y = t0 + 9f * Cell + Gap;
            solText = Para("", 80, 18);

            var tb = EnsureTable(new Color(0.08f, 0.10f, 0.16f));
            if (tb != null)
            {
                try { v3 = new Ar6dofRubik3D(tb, geo); }
                catch (Exception e) { Fail3D(e); v3 = null; }
            }
            RefreshNet();
            RefreshTexts();
            Refresh();
        }

        // ---------------------------------------------------------------- actions
        float Dur() { return Mathf.Clamp(0.9f / Mathf.Max(0.5f, speed), 0.06f, 1.6f); }

        bool Busy { get { return solving || mode == Mode.Scramble || mode == Mode.Solve || cur >= 0 || qi < queue.Count; } }

        void Scramble()
        {
            if (Busy) return;
            ClearBanner(); bannerShown = false;
            queue = new List<int>();
            int last = -1;
            for (int i = 0; i < 20; i++)
            {
                int f;
                do { f = rnd.Next(6); } while (f == last);
                queue.Add(f * 3 + rnd.Next(3));
                last = f;
            }
            qi = 0; mode = Mode.Scramble;
            scrambleLen = 20; userMoves = 0; solverMoves = 0;
            solution = new int[0];
            mixed = true; note = "";
            RefreshTexts();
        }

        void ManualMove(int m)
        {
            if (solving || mode == Mode.Scramble || mode == Mode.Solve) return;
            if (mode == Mode.Idle) { queue.Clear(); qi = 0; mode = Mode.Manual; }
            if (queue.Count - qi < 8) queue.Add(m);     // quelques tours d'avance au plus
            ClearBanner(); bannerShown = false;
            note = "";
        }

        void StartSolve()
        {
            if (Busy) return;
            if (geo.IsSolved()) { note = Ar6dofLoc.T("Le cube est deja resolu : melange-le d'abord."); RefreshTexts(); return; }
            ClearBanner(); bannerShown = false;
            var cp = new int[8]; var co = new int[8]; var ep = new int[12]; var eo = new int[12];
            geo.ToCubie(cp, co, ep, eo);
            Ar6dofRubikSolver.Cancel = false;
            job = Task.Run(() => Ar6dofRubikSolver.Solve(cp, co, ep, eo, 30));
            solving = true; note = "";
            RefreshTexts();
        }

        void OnSolverDone()
        {
            var t = job; job = null; solving = false;
            int[] sol = null;
            try { sol = t != null ? t.Result : null; } catch (Exception e) { Debug.LogWarning("AR6DoF : solveur du Rubik's Cube : " + e.Message); }
            if (sol == null) { note = Ar6dofLoc.T("Pas de solution trouvee (calcul annule ou trop long)."); RefreshTexts(); return; }
            solution = sol;
            queue = new List<int>(sol); qi = 0; solverMoves = 0;
            mode = sol.Length > 0 ? Mode.Solve : Mode.Idle;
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
            geo.Reset();
            if (v3 != null) v3.End();
            RefreshNet();
            ClearBanner(); bannerShown = false;
            userMoves = scrambleLen = solverMoves = 0;
            solution = new int[0]; mixed = false; note = "";
            RefreshTexts();
        }

        // ---------------------------------------------------------------- animation
        protected override void GameTick()
        {
            if (job != null && job.IsCompleted) OnSolverDone();
            if (paused || solving) return;
            if (cur < 0)
            {
                if (qi >= queue.Count)
                {
                    if (mode != Mode.Idle) EndQueue();
                    return;
                }
                cur = queue[qi];
                curT = 0f;
                curDur = mode == Mode.Scramble ? 0.08f : (mode == Mode.Manual ? 0.18f : Dur());
                if (v3 != null) v3.Begin(cur);
            }
            curT += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            float u = curDur <= 0f ? 1f : curT / curDur;
            if (u >= 1f) FinishTurn();
            else if (v3 != null) v3.SetProgress(u);
        }

        void FinishTurn()
        {
            geo.Turn(cur);
            if (v3 != null) v3.End();
            cur = -1; qi++;
            if (mode == Mode.Solve) solverMoves++;
            else if (mode == Mode.Manual) userMoves++;
            if (mode != Mode.Scramble) Play(Ar6dofGameSound.Id.Clack, 0.35f);
            RefreshNet();
            RefreshTexts();
        }

        void EndQueue()
        {
            Mode was = mode;
            mode = Mode.Idle;
            queue.Clear(); qi = 0;
            if (was == Mode.Solve && geo.IsSolved())
            {
                note = Ar6dofLoc.F("Resolu en {0} mouvements.", solverMoves);
                ShowDone("Resolu !");
            }
            else if (was == Mode.Manual && mixed && geo.IsSolved()) ShowDone("Bravo !");
            else if (was == Mode.Scramble) note = Ar6dofLoc.T("Melange termine : appuie sur Resoudre pour voir le solveur.");
            RefreshTexts();
        }

        void ShowDone(string text)
        {
            if (bannerShown) return;
            bannerShown = true;
            Banner(7, Ar6dofLoc.T(text), new Color(0.4f, 1f, 0.5f), new Vector3(0f, 0.2f, 0.05f), 0.26f);
            Play(Ar6dofGameSound.Id.Win2, 0.9f);
            ShootConfetti(70);
        }

        // ---------------------------------------------------------------- affichage
        void RefreshNet()
        {
            if (net == null) return;
            geo.FillNet(netColors);
            for (int i = 0; i < 54; i++) if (net[i] != null) net[i].color = Ar6dofRubik3D.FaceCol[Mathf.Clamp(netColors[i], 0, 5)];
        }

        void RefreshTexts()
        {
            if (statusText == null) return;
            string s;
            if (solving) s = Ar6dofLoc.T(paused ? "Pause (calcul en cours)" : "Calcul de la solution...");
            else if (mode == Mode.Solve) s = Ar6dofLoc.F(paused ? "Pause : {0} / {1}" : "Resolution : {0} / {1}", solverMoves, solution.Length);
            else if (mode == Mode.Scramble) s = Ar6dofLoc.T(paused ? "Pause (melange)" : "Melange en cours...");
            else if (geo.IsSolved()) s = Ar6dofLoc.T(mixed ? "Cube resolu !" : "Cube resolu");
            else s = Ar6dofLoc.T(mixed ? "Cube melange" : "Cube en desordre");
            statusText.text = s;
            countText.text = !string.IsNullOrEmpty(note) ? note
                : Ar6dofLoc.F("Mouvements : toi {0}   melange {1}   solveur {2} / {3}", userMoves, scrambleLen, solverMoves, solution.Length);
            if (solText == null) return;
            if (solution.Length == 0) { solText.text = ""; return; }
            var sb = new StringBuilder();
            for (int i = 0; i < solution.Length; i++)
            {
                string n = Ar6dofRubikSolver.Name(solution[i]);
                if (i < solverMoves) sb.Append("<color=#6f7f90>").Append(n).Append("</color>");
                else if (i == solverMoves && mode == Mode.Solve) sb.Append("<b><color=#ffd54a>").Append(n).Append("</color></b>");
                else sb.Append(n);
                sb.Append(' ');
            }
            solText.text = sb.ToString();
        }
    }
}
