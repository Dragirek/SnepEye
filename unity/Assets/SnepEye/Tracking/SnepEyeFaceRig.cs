using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Le rig du visage sur un personnage : pose ce composant sur un objet qui porte un SkinnedMeshRenderer avec des blendshapes nommés comme ARKit / VRChat
    /// (jawOpen, mouthSmileLeft, cheekPuffRight, tongueOut...). Chaque paramètre appris par le suivi du visage (les 45 + 9 de SnepEye) pilote le blendshape de même nom,
    /// en continu de 0 à 100 : aucune détection « ouverte / fermée », le personnage suit exactement l'amplitude de ton visage.
    /// Les noms sont comparés sans tenir compte des majuscules, des « _ », des « . » ni de Left / Right écrits L / R, et un préfixe est toléré
    /// (« Face.jawOpen », « blendShape1.MouthSmile_L »).
    /// Sans ce composant dans la scène : aucun coût. Il n'agit que s'il est actif.
    /// </summary>
    [DisallowMultipleComponent]
    public class SnepEyeFaceRig : MonoBehaviour
    {
        [Tooltip("Le maillage à animer. Vide : celui de cet objet (ou de ses enfants).")]
        public SkinnedMeshRenderer target;
        [Tooltip("Active le mouth tracking tout seul au démarrage.")]
        public bool startTracker = true;
        [Tooltip("Multiplie toutes les valeurs (1 = fidèle).")]
        [Range(0f, 2f)] public float gain = 1f;
        [Tooltip("Rapidité de suivi : 0 = brut, plus grand = plus doux. Une valeur de 30 à 60 est un bon départ.")]
        [Range(0f, 120f)] public float speed = 45f;

        const int Total = SnepEyeMouthShapes.Count + SnepEyeMouthShapes.ExtraCount;
        readonly float[] raw = new float[Total];
        readonly float[] cur = new float[Total];
        readonly int[] map = new int[Total];
        int mapped;
        bool asked;
        SkinnedMeshRenderer resolvedFor;

        /// <summary>Nombre de paramètres du rig reliés à un blendshape du maillage.</summary>
        public int MappedCount { get { return mapped; } }

        /// <summary>Nom du paramètre numéro i (0..53) : les 45 de SnepEyeMouthShapes.Names, puis les 9 de ExtraNames.</summary>
        public static string ParamName(int i)
        {
            return i < SnepEyeMouthShapes.Count ? SnepEyeMouthShapes.Names[i] : SnepEyeMouthShapes.ExtraNames[i - SnepEyeMouthShapes.Count];
        }

        static string Norm(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++) if (char.IsLetterOrDigit(s[i])) sb.Append(char.ToLowerInvariant(s[i]));
            return sb.ToString().Replace("left", "l").Replace("right", "r");
        }

        void Resolve()
        {
            resolvedFor = target;
            mapped = 0;
            for (int i = 0; i < Total; i++) map[i] = -1;
            if (target == null || target.sharedMesh == null) return;
            var mesh = target.sharedMesh;
            int n = mesh.blendShapeCount;
            var names = new string[n];
            for (int b = 0; b < n; b++) names[b] = Norm(mesh.GetBlendShapeName(b));
            for (int i = 0; i < Total; i++)
            {
                string key = Norm(ParamName(i));
                int found = -1;
                for (int b = 0; b < n && found < 0; b++) if (names[b] == key) found = b;           // nom identique d'abord
                for (int b = 0; b < n && found < 0; b++) if (names[b].EndsWith(key, System.StringComparison.Ordinal)) found = b;   // puis avec un préfixe
                map[i] = found;
                if (found >= 0) mapped++;
            }
        }

        void OnEnable()
        {
            if (target == null) target = GetComponentInChildren<SkinnedMeshRenderer>();
            Resolve();
            asked = false;
        }

        void LateUpdate()
        {
            if (target != resolvedFor) Resolve();
            var mt = SnepEyeMouthTracking.Instance;
            if (mt == null || target == null) return;
            if (startTracker && !asked) { asked = true; if (!mt.Enabled) mt.SetEnabled(true, false); }
            if (!mt.Enabled) return;
            bool got = mt.GetRig(raw);
            float k = speed <= 0f ? 1f : 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
            for (int i = 0; i < Total; i++)
            {
                float v = got ? Mathf.Clamp01(raw[i] * gain) : 0f;   // plus de mesure : le visage revient doucement au neutre
                cur[i] = Mathf.Lerp(cur[i], v, k);
                if (map[i] >= 0) target.SetBlendShapeWeight(map[i], cur[i] * 100f);
            }
        }
    }
}
