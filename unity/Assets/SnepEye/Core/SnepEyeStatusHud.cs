using UnityEngine;

namespace SnepEye
{
    /// <summary>Petit affichage de diagnostic (état de la connexion, du tracking, du sol).</summary>
    public class SnepEyeStatusHud : MonoBehaviour
    {
        public SnepEyeReceiver receiver;
        public SnepEyeHeadRig rig;
        public bool show = true;

        void OnGUI()
        {
            if (!show || !SnepEyeDebug.On || receiver == null || rig == null) return;
            string s;
            if (receiver.PacketCount == 0) s = "SnepEye : aucun paquet recu (SnepEyeTracker lance ? 't' appuye ? port " + receiver.port + ")";
            else if (rig.ConnectionLost) s = "SnepEye : connexion perdue";
            else
            {
                s = "SnepEye : " + (rig.TrackingOk ? "tracking OK" : "TRACKING PERDU") +
                    " | sol " + (rig.FloorDetected ? "detecte" : "suppose") +
                    " | hauteur des yeux " + (rig.HeadHeight * 100f).ToString("0") + " cm";
            }
            GUI.Label(new Rect(10, 10, 1400, 24), s);
        }
    }
}
