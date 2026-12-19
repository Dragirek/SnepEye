using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace SnepEye
{
    /// <summary>
    /// Rubik's cube : on le tourne à la main en glissant (une face, ou le cube entier), on le mélange, et la RÉSOLUTION AUTOMATIQUE se regarde en 3D. La résolution se met en pause
    /// n'importe où (même au milieu d'un tour), s'arrête, se règle en vitesse, et le nombre de mouvements est compté (toi, mélange, solveur).
    /// Le calcul de la solution (SnepEyeRubikSolver) tourne dans un autre thread : le casque ne saccade pas.
    /// </summary>
    public sealed class SnepEyeRubikApp : SnepEyeGameWindow
    {
        enum Mode { Idle, Scramble, Solve }

        const string PrefSpeed = "snepeye_rubik_speed";

        readonly SnepEyeRubikGeo geo = new SnepEyeRubikGeo();
        readonly System.Random rnd = new System.Random();
        SnepEyeRubik3D v3;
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

        public SnepEyeRubikApp(SnepEyeDock d) : base(d, "rubik", "Rubik's Cube", "rubik", "Rubik's Cube : mélange-le, tourne-le ou regarde le solveur le résoudre en 3D, avec pause et compteur de mouvements.", 600f)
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

        protected override void GameClosed() { v3 = null; Halt(false); }   // la table 3D est détruite avec la fenêtre : on n'y touche plus

        protected override void GameHidden() { }

        protected override void GameRebuildStart()
        {
            // la fenêtre est reconstruite (la table 3D est vidée) : un tour à moitié fait est terminé tout de suite pour que le modèle reste juste
            if (cur >= 0)
            {
                geo.Turn(cur); cur = -1; qi++;
                if (mode == Mode.Solve) solverMoves++;
            }
            v3 = null; statusText = countText = solText = pauseText = null;
        }

        /// <summary>Arrête tout : le tour en cours est terminé d'un coup, la file est vidée, le calcul du solveur est annulé.</summary>
        void Halt(bool unused)
        {
            if (cur >= 0) { geo.Turn(cur); cur = -1; }
            queue.Clear(); qi = 0;
            mode = Mode.Idle; paused = false;
            if (solving) { SnepEyeRubikSolver.Cancel = true; solving = false; }
            job = null;
            if (v3 != null) v3.Cancel();   // abandonne un glissement en cours et recale le cube sur le modèle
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
            refreshers.Add(() => { if (pauseText != null) pauseText.text = SnepEyeLoc.T(paused ? "Reprendre" : "Pause"); });
            SliderRow("Vitesse", 0.5f, 12f, () => speed, v => { speed = v; try { PlayerPrefs.SetFloat(PrefSpeed, v); } catch (Exception) { } }, v => v.ToString("0.0") + " /s");

            Para("Glisse sur une face pour tourner sa couche. Glisse à côté du cube (ou sur une couche du milieu) pour le faire pivoter. Le calage se fait au quart de tour le plus proche.", 62, 17);
            solText = Para("", 80, 18);

            var tb = EnsureTable(new Color(0.08f, 0.10f, 0.16f));
            if (tb != null)
            {
                try { v3 = new SnepEyeRubik3D(tb, geo); v3.allowTurn = CanUserTurn; v3.onUserMove = OnUserMove; }
                catch (Exception e) { Fail3D(e); v3 = null; }
            }
            RefreshTexts();
            Refresh();
        }

        // ---------------------------------------------------------------- actions
        float Dur() { return Mathf.Clamp(0.9f / Mathf.Max(0.5f, speed), 0.06f, 1.6f); }

        bool Busy { get { return solving || mode == Mode.Scramble || mode == Mode.Solve || cur >= 0 || qi < queue.Count || (v3 != null && v3.Busy); } }

        // le joueur ne tourne une couche que quand le programme ne joue rien (ni mélange, ni résolution, même en pause)
        bool CanUserTurn() { return !solving && mode == Mode.Idle && cur < 0 && qi >= queue.Count; }

        void OnUserMove(int move)
        {
            geo.Turn(move);
            userMoves++;
            note = "";
            ClearBanner(); bannerShown = false;
            Play(SnepEyeGameSound.Id.Clack, 0.35f);
            if (geo.IsSolved()) { if (mixed) ShowDone("Bravo !"); }
            else mixed = true;
            RefreshTexts();
        }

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

        void StartSolve()
        {
            if (Busy) return;
            if (geo.IsSolved()) { note = SnepEyeLoc.T("Le cube est deja resolu : melange-le d'abord."); RefreshTexts(); return; }
            ClearBanner(); bannerShown = false;
            var cp = new int[8]; var co = new int[8]; var ep = new int[12]; var eo = new int[12];
            geo.ToCubie(cp, co, ep, eo);
            SnepEyeRubikSolver.Cancel = false;
            job = Task.Run(() => SnepEyeRubikSolver.Solve(cp, co, ep, eo, 30));
            solving = true; note = "";
            RefreshTexts();
        }

        void OnSolverDone()
        {
            var t = job; job = null; solving = false;
            int[] sol = null;
            try { sol = t != null ? t.Result : null; } catch (Exception e) { Debug.LogWarning("SnepEye : solveur du Rubik's Cube : " + e.Message); }
            if (sol == null) { note = SnepEyeLoc.T("Pas de solution trouvee (calcul annule ou trop long)."); RefreshTexts(); return; }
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
            ClearBanner(); bannerShown = false;
            userMoves = scrambleLen = solverMoves = 0;
            solution = new int[0]; mixed = false; note = "";
            RefreshTexts();
        }

        // ---------------------------------------------------------------- animation
        protected override void GameTick()
        {
            if (job != null && job.IsCompleted) OnSolverDone();
            float dtu = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            if (v3 != null) v3.Tick(dtu);   // calage d'une couche tournée à la main (aussi pendant la pause)
            if (paused || solving) return;
            if (cur < 0)
            {
                if (qi >= queue.Count)
                {
                    if (mode != Mode.Idle) EndQueue();
                    return;
                }
                if (v3 != null && v3.Busy) return;   // le joueur tient une couche : on attend qu'il la lâche
                cur = queue[qi];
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
            geo.Turn(cur);
            if (v3 != null) v3.End();
            cur = -1; qi++;
            if (mode == Mode.Solve) solverMoves++;
            if (mode != Mode.Scramble) Play(SnepEyeGameSound.Id.Clack, 0.35f);
            RefreshTexts();
        }

        void EndQueue()
        {
            Mode was = mode;
            mode = Mode.Idle;
            queue.Clear(); qi = 0;
            if (was == Mode.Solve && geo.IsSolved())
            {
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
            else if (mode == Mode.Solve) s = SnepEyeLoc.F(paused ? "Pause : {0} / {1}" : "Resolution : {0} / {1}", solverMoves, solution.Length);
            else if (mode == Mode.Scramble) s = SnepEyeLoc.T(paused ? "Pause (melange)" : "Melange en cours...");
            else if (geo.IsSolved()) s = SnepEyeLoc.T(mixed ? "Cube resolu !" : "Cube resolu");
            else s = SnepEyeLoc.T(mixed ? "Cube melange" : "Cube en desordre");
            statusText.text = s;
            countText.text = !string.IsNullOrEmpty(note) ? note
                : SnepEyeLoc.F("Mouvements : toi {0}   melange {1}   solveur {2} / {3}", userMoves, scrambleLen, solverMoves, solution.Length);
            if (solText == null) return;
            if (solution.Length == 0) { solText.text = ""; return; }
            var sb = new StringBuilder();
            for (int i = 0; i < solution.Length; i++)
            {
                string n = SnepEyeRubikSolver.Name(solution[i]);
                if (i < solverMoves) sb.Append("<color=#6f7f90>").Append(n).Append("</color>");
                else if (i == solverMoves && mode == Mode.Solve) sb.Append("<b><color=#ffd54a>").Append(n).Append("</color></b>");
                else sb.Append(n);
                sb.Append(' ');
            }
            solText.text = sb.ToString();
        }
    }
}
