#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Evite de recopier a la main, a chaque nouvelle version, les fichiers qui ne viennent pas de SnepEye lui-meme :
    ///  - SnepEyeScreen.dll (ecrans virtuels) : copiee depuis le dossier SnepEye (a cote de Assets) vers Assets/Plugins/x86_64 si elle manque dans le projet.
    ///    Ce dossier est HORS du dossier SnepEye : supprimer ou remplacer SnepEye ne l'emporte plus.
    ///  - camera_model.json : lu directement dans le dossier de SnepEyeTracker (voir SnepEyePassthrough) ;
    ///  - chemin de SnepEyeTracker.exe : retenu par Unity (voir SnepEyeLauncher).
    /// Menu : SnepEye > Verifier l'installation.
    /// </summary>
    [InitializeOnLoad]
    public static class SnepEyeAutoSetup
    {
        static SnepEyeAutoSetup() { EditorApplication.delayCall += () => EnsureDll(false); }

        /// <summary>Dossier de SnepEyeTracker : celui de Launcher > Exe Path (scene ouverte) s'il est renseigne, sinon SnepEye a cote de Assets, sinon le dernier chemin retenu.</summary>
        public static string TrackerDir
        {
            get
            {
                var l = Object.FindFirstObjectByType<SnepEyeLauncher>();
                return SnepEyeTrackerPaths.Dir(l != null ? l.exePath : "");
            }
        }

        static bool DllInProject()
        {
            foreach (string g in AssetDatabase.FindAssets("SnepEyeScreen"))
                if (AssetDatabase.GUIDToAssetPath(g).EndsWith("SnepEyeScreen.dll")) return true;
            return false;
        }

        /// <summary>Copie SnepEyeScreen.dll dans Assets/Plugins/x86_64 si le projet n'en a pas. Vrai si le projet en a une (deja la ou copiee).</summary>
        public static bool EnsureDll(bool report)
        {
            if (DllInProject()) return true;
            string src = Path.Combine(Path.Combine(TrackerDir, "Unity-plugin"), "SnepEyeScreen.dll");   // dossier SnepEye : le plugin Unity est range a part
            if (!File.Exists(src)) src = Path.Combine(TrackerDir, "SnepEyeScreen.dll");
            if (!File.Exists(src))
            {
                if (report) Debug.LogWarning("SnepEye : SnepEyeScreen.dll introuvable (ni dans le projet, ni dans " + TrackerDir + ").");
                return false;
            }
            try
            {
                string dstDir = Path.Combine(Application.dataPath, "Plugins", "x86_64");
                Directory.CreateDirectory(dstDir);
                File.Copy(src, Path.Combine(dstDir, "SnepEyeScreen.dll"), true);
                AssetDatabase.ImportAsset("Assets/Plugins/x86_64/SnepEyeScreen.dll");
                Debug.Log("SnepEye : SnepEyeScreen.dll copiee dans Assets/Plugins/x86_64 (depuis " + TrackerDir + "). Si les ecrans virtuels restent absents, redemarre Unity une fois.");
                return true;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("SnepEye : copie de SnepEyeScreen.dll impossible : " + e.Message);
                return false;
            }
        }

        [MenuItem("SnepEye/Verifier l'installation")]
        static void Check() { Check(0); }

        static void Check(int depth)
        {
            bool dll = EnsureDll(true);
            var l = Object.FindFirstObjectByType<SnepEyeLauncher>();
            string field = l != null ? l.exePath : null;
            string pd = TrackerDir;
            bool exe = File.Exists(Path.Combine(pd, "SnepEyeTracker.exe"));
            bool model = File.Exists(Path.Combine(pd, "camera_model.json"));
            string src = l == null ? "aucun Launcher dans la scene ouverte (ouvre ta scene SnepEye)" : "Launcher > Exe Path = \"" + field + "\"";
            string msg =
                "Dossier de SnepEyeTracker : " + pd + "\n" +
                "(" + src + ")\n\n" +
                "SnepEyeTracker.exe : " + (exe ? "trouve" : "ABSENT") + "\n" +
                "camera_model.json : " + (model ? "trouve (lu directement dans ce dossier)" : "absent de ce dossier : SnepEyeTracker l'ecrit a cote de lui quand la calibration est chargee (lance le suivi une fois)") + "\n" +
                "SnepEyeScreen.dll : " + (dll ? "dans le projet" : "ABSENTE") + "\n" +
                "Direct3D 11 : " + (UnityEditor.PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64).Length == 1 &&
                                     UnityEditor.PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64)[0] == UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 ? "oui" : "NON : menu SnepEye > Forcer Direct3D11");
            if (exe || depth > 0)
            {
                EditorUtility.DisplayDialog("SnepEye", msg, "OK");
                return;
            }
            // SnepEyeTracker.exe introuvable : on propose de le designer, et Unity s'en souvient (aussi pour la DLL et camera_model.json)
            if (!EditorUtility.DisplayDialog("SnepEye", msg + "\n\nDesigner SnepEyeTracker.exe maintenant ?", "Choisir SnepEyeTracker.exe...", "Plus tard")) return;
            string pick = EditorUtility.OpenFilePanel("Choisir SnepEyeTracker.exe", string.IsNullOrEmpty(pd) ? "" : pd, "exe");
            string found = SnepEyeTrackerPaths.Normalize(pick);
            if (found.Length == 0) return;
            SnepEyeTrackerPaths.Remember(found);
            if (l != null)
            {
                Undo.RecordObject(l, "Exe Path SnepEye");
                l.exePath = found;
                EditorUtility.SetDirty(l);
            }
            EnsureDll(true);
            Check(1);
        }
    }
}
#endif
