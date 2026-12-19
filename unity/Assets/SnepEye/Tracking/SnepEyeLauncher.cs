using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Lance SnepEyeTracker.exe tout seul (sans fenêtre, avec les réponses de sa dernière utilisation) et l'arrête quand
    /// Unity se ferme. Les messages du programme apparaissent dans la Console Unity (préfixe [tracker]) et dans
    /// SnepEyeTracker.log (à côté de l'exe) : c'est là qu'il faut regarder si le lancement ne se passe pas comme prévu.
    /// Prérequis : avoir lancé SnepEyeTracker.exe UNE fois à la main pour choisir caméra, IMU, calibration (g puis f).
    /// </summary>
    public class SnepEyeLauncher : MonoBehaviour
    {
        [Tooltip("Chemin de SnepEyeTracker.exe. Vide : <projet>/SnepEye/SnepEyeTracker.exe")]
        public string exePath = "";
        public bool launchOnStart = true;
        [Tooltip("Aucune fenêtre OpenCV : nettement moins de CPU")]
        public bool hideTrackerWindows = true;
        [Tooltip("Affiche aussi les lignes de statistiques (une par seconde) dans la Console")]
        public bool showStatsInConsole = false;
        public int controlPort = 9877;
        [Tooltip("Si un SnepEyeTracker tourne déjà (resté ouvert après un plantage, lancé à la main) : l'arrêter et le relancer proprement, lié à cet Unity. " +
                 "Décoche seulement pour réutiliser un exe lancé à la main avec ses fenêtres.")]
        public bool restartRunningTracker = true;

        /// <summary>Dernière ligne de statistiques de SnepEyeTracker (cadence caméra, suivi, délai...).</summary>
        public string LastStats { get; private set; } = "";
        public bool IsRunning => proc != null && !proc.HasExited;

        Process proc;
        UdpClient udp;
        volatile bool stopping;

        /// <summary>Chemin de SnepEyeTracker.exe (voir SnepEyeTrackerPaths : champ, dossier a cote de Assets, dernier chemin retenu).</summary>
        string ResolveExe() { return SnepEyeTrackerPaths.Resolve(exePath); }

#if UNITY_EDITOR
        // Renseigner Exe Path dans l'inspecteur le retient tout de suite (sans attendre un Play) : la verification de l'installation et la copie de SnepEyeScreen.dll s'en servent.
        void OnValidate() { string f = SnepEyeTrackerPaths.Normalize(exePath); if (f.Length > 0) SnepEyeTrackerPaths.Remember(f); }
#endif

        /// <summary>Dossier de SnepEyeTracker.exe (SnepEyeAudio.exe doit être à côté).</summary>
        public string ExeDirectory() { try { return Path.GetDirectoryName(ResolveExe()); } catch (System.Exception) { return ""; } }

        void Start() { if (launchOnStart) Launch(); }

        public void Launch()
        {
            var old = Process.GetProcessesByName("SnepEyeTracker");
            if (old.Length > 0)
            {
                if (!restartRunningTracker)
                {
                    UnityEngine.Debug.Log("SnepEye : SnepEyeTracker tourne déjà, il est réutilisé (Restart Running Tracker décoché).");
                    return;
                }
                // Un exe resté ouvert (Unity planté...) garde la caméra et peut bloquer les ports : on le remplace.
                UnityEngine.Debug.Log("SnepEye : un ancien SnepEyeTracker tournait (" + old.Length + "), il est arrêté puis relancé proprement.");
                Send('Q');
                foreach (var p in old) { try { if (!p.WaitForExit(2500)) { p.Kill(); p.WaitForExit(2000); } } catch { } }
            }
            string exe = ResolveExe();
            if (!File.Exists(exe))
            {
                UnityEngine.Debug.LogError("SnepEye : SnepEyeTracker.exe introuvable : " + exe + " (renseigne 'Exe Path').");
                return;
            }
            string dir = Path.GetDirectoryName(exe);
            string cfg = SnepEyeSettings.MoveLegacyFile(Path.Combine(dir, "ar6dof_config.txt"), Path.Combine(dir, "snepeye_config.txt"));
            UnityEngine.Debug.Log("SnepEye : lancement de " + exe + "\n  configuration : " + cfg + (File.Exists(cfg) ? " (trouvée)" : " (ABSENTE : lance l'exe une fois à la main)"));
            var psi = new ProcessStartInfo(exe, "--auto" + (hideTrackerWindows ? " --no-windows" : "") + " --parent " + Process.GetCurrentProcess().Id)
            {
                WorkingDirectory = dir,
                UseShellExecute = false,
                CreateNoWindow = hideTrackerWindows,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            try
            {
                stopping = false;
                proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                proc.OutputDataReceived += (s, e) =>
                {
                    if (string.IsNullOrEmpty(e.Data)) return;
                    if (e.Data.StartsWith("camera ")) { LastStats = e.Data; if (!showStatsInConsole) return; }
                    UnityEngine.Debug.Log("[tracker] " + e.Data);
                };
                proc.ErrorDataReceived += (s, e) => { if (!string.IsNullOrEmpty(e.Data)) UnityEngine.Debug.LogWarning("[tracker] " + e.Data); };
                proc.Exited += (s, e) => { if (!stopping) UnityEngine.Debug.LogWarning("SnepEye : SnepEyeTracker s'est arrêté. Détails : " + Path.Combine(dir, "SnepEyeTracker.log")); };
                proc.Start();
                proc.BeginOutputReadLine();   // la sortie DOIT être lue en continu, sinon le programme finirait par se bloquer
                proc.BeginErrorReadLine();
            }
            catch (System.Exception e) { UnityEngine.Debug.LogError("SnepEye : lancement impossible : " + e.Message); }
        }

        /// <summary>Commande envoyée à SnepEyeTracker : T = recentrer le tracking, V = verrouiller le sol, Z = yaw à zéro, Q = quitter.</summary>
        public void Send(char command)
        {
            try
            {
                if (udp == null) udp = SnepEyeSocket.NoInherit(new UdpClient());
                udp.Send(new[] { (byte)command }, 1, "127.0.0.1", controlPort);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("SnepEye : commande non envoyée : " + e.Message); }
        }

        /// <summary>Commande texte (une ligne) envoyée à SnepEyeTracker, par exemple « CALSTART 9 6 25 ». Les commandes d'un seul caractère passent par Send.</summary>
        public void SendLine(string line)
        {
            try
            {
                if (udp == null) udp = SnepEyeSocket.NoInherit(new UdpClient());
                var b = System.Text.Encoding.ASCII.GetBytes(line);
                udp.Send(b, b.Length, "127.0.0.1", controlPort);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("SnepEye : commande non envoyée : " + e.Message); }
        }

        /// <summary>Arrête SnepEyeTracker : d'abord poliment (Q : libère caméras et Bluetooth), puis de force si besoin.</summary>
        public void Stop()
        {
            stopping = true;
            try
            {
                if (proc != null && !proc.HasExited)
                {
                    Send('Q');
                    if (!proc.WaitForExit(1500)) proc.Kill();
                }
            }
            catch { }
            proc = null;
        }

        void OnApplicationQuit() { Stop(); try { udp?.Close(); } catch { } }
        void OnDestroy() { Stop(); }
    }
}
