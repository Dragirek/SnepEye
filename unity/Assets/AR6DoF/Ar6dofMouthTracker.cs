using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

namespace AR6DoF
{
    /// <summary>Une mesure de la bouche. Toutes les valeurs sont normalisées par l'étalonnage (étapes « neutre » et « grande ouverture » au minimum).</summary>
    public struct Ar6dofMouth
    {
        public bool valid, calibrated, calibrating;
        public float jawOpen;        // 0 = fermée ... 1 = grande ouverte
        public float wide;           // -1 = serrée (bisou) ... 0 = neutre ... +1 = large (sourire)
        public float side;           // -1 = mâchoire vers la gauche ... +1 = vers la droite
        public float vert;           // déplacement vertical de la bouche (-1 ... 1)
        public float rawArea, rawWidth;   // mesures brutes (part de l'image)
        public ushort seq;
        public bool hasShapes;       // vrai avec le modèle IA : les 45 paramètres sont disponibles (GetShapes)
        public double time;          // Ar6dofClock.Now() à la réception
    }

    /// <summary>Ce que ar6dof_probe dit du mouth tracking (message STATUS, une fois par seconde).</summary>
    public struct Ar6dofMouthStatus
    {
        public bool on;
        public int cam;              // 0 fermée, 1 ouverte
        public float fps;
        public bool see;             // cavité de la bouche vue
        public bool hasNeutral, hasOpen, hasWide, hasNarrow, calibrated;
        public bool ml, mlBase, mlRange;   // modèle IA : fichier trouvé, étalonnage « neutre » fait, étalonnage « expressions » fait
        public bool faceModel, faceSession;   // suivi du visage appris : modèle prêt, séance guidée en cours
        public bool faceAvailable;            // ar6dof_probe propose l'apprentissage du visage (sinon : modèle Babble, ou face=off dans ar6dof_mouth.txt)
        public int faceIndex, faceTotal;      // consigne en cours de la séance (1..faceTotal), 0 hors séance
        public string faceText;               // texte de la consigne en cours
        public string faceResult;             // dernier résultat : "ok ..." / "fail ..." / "cancel ..." (vide tant qu'aucune séance n'a fini)
        public double time;          // dernière réception (Ar6dofClock.Now())
    }

    /// <summary>
    /// Mouth tracking : reçoit la bouche mesurée par ar6dof_probe (UDP 9886), lui envoie les commandes (UDP 9887) et lit ses messages (UDP 9888).
    /// Indépendant de l'eye tracking (l'un sans l'autre). DÉSACTIVÉ par défaut : tant qu'on ne l'active pas (menu Appareils &gt; Bouche ou SetEnabled(true)),
    /// aucun port n'est ouvert, aucun thread ne tourne et la caméra de bouche reste arrêtée.
    /// Pour t'en servir (animations de fursuit...) : lis Ar6dofMouthTracker.Instance.Mouth (jawOpen, wide, side).
    /// </summary>
    public class Ar6dofMouthTracker : MonoBehaviour
    {
        public static Ar6dofMouthTracker Instance;
        public int dataPort = 9886, commandPort = 9887, eventPort = 9888;

        const string PrefKey = "ar6dof_mouth_enabled";
        static readonly float[] ParkAt = { 0.5f, 6f, 20f };
        readonly object lockObj = new object();
        UdpClient dataUdp, eventUdp, sender;
        Thread dataThread, eventThread;
        volatile bool running;
        Ar6dofMouth mouth;
        Ar6dofMouthStatus status;
        bool haveData;
        readonly float[] shapes = new float[Ar6dofMouthShapes.Count];   // derniers paramètres du modèle IA (protégés par lockObj)
        bool haveShapes;
        readonly float[] extras = new float[Ar6dofMouthShapes.ExtraCount];   // paramètres supplémentaires du suivi du visage (protégés par lockObj)
        double lastExtrasTime;
        bool faceModelOn, faceSessionOn;
        double faceAvailTime;
        int faceIdx, faceTot;
        string faceTxt = "", faceRes = "";
        double lastDataTime;
        float startTime, lastPoke = -10f;
        int parkSent;

        public bool Enabled { get; private set; }

        public Ar6dofMouth Mouth { get { lock (lockObj) return mouth; } }
        /// <summary>
        /// Copie les 45 paramètres (voir Ar6dofMouthShapes) dans dst (tableau de 45 floats, à réutiliser : aucune allocation).
        /// Avec le modèle IA ce sont les vraies valeurs ; sinon elles sont déduites de la détection classique. Tout à zéro tant que rien n'arrive.
        /// </summary>
        public void GetShapes(float[] dst)
        {
            lock (lockObj)
            {
                if (haveShapes) { System.Array.Copy(shapes, dst, Ar6dofMouthShapes.Count); return; }
                Ar6dofMouthShapes.FromLegacy(mouth, dst);
            }
        }

        public Ar6dofMouthStatus Status
        {
            get
            {
                lock (lockObj)
                {
                    var s = status;
                    s.faceModel = faceModelOn; s.faceSession = faceSessionOn;
                    s.faceAvailable = faceAvailTime > 0 && Ar6dofClock.Now() - faceAvailTime < 4.0;
                    s.faceIndex = faceSessionOn ? faceIdx : 0; s.faceTotal = faceSessionOn ? faceTot : 0;
                    s.faceText = faceSessionOn ? faceTxt : ""; s.faceResult = faceRes;
                    return s;
                }
            }
        }

        /// <summary>
        /// Copie les paramètres supplémentaires (Ar6dofMouthShapes.ExtraNames : narines, nez froncé, dents, lèvre mordue, joues levées) dans dst (9 floats).
        /// Renvoie faux (et met tout à zéro) tant que le suivi du visage appris n'envoie rien.
        /// </summary>
        public bool GetExtras(float[] dst)
        {
            lock (lockObj)
            {
                if (lastExtrasTime > 0 && Ar6dofClock.Now() - lastExtrasTime < 0.5) { System.Array.Copy(extras, dst, Ar6dofMouthShapes.ExtraCount); return true; }
            }
            for (int i = 0; i < Ar6dofMouthShapes.ExtraCount && i < dst.Length; i++) dst[i] = 0f;
            return false;
        }

        /// <summary>Séance guidée d'apprentissage du visage (environ 2 min 40, consignes dites à voix haute par ar6dof_probe).</summary>
        public void StartFaceSession() { SetEnabled(true); Send("FACE_SESSION 1"); }
        public void CancelFaceSession() { Send("FACE_SESSION 0"); }

        /// <summary>
        /// Le rig du visage : les 45 + 9 paramètres (0 à 1) avec leurs noms ARKit. Copie dans dst (54 floats, à réutiliser) ; renvoie faux tant que rien n'arrive.
        /// </summary>
        public bool GetRig(float[] dst)
        {
            if (dst == null || dst.Length < Ar6dofMouthShapes.Count + Ar6dofMouthShapes.ExtraCount) return false;
            var sh = rigTmp;
            GetShapes(sh);
            System.Array.Copy(sh, dst, Ar6dofMouthShapes.Count);
            var ex = rigExtra;
            GetExtras(ex);
            System.Array.Copy(ex, 0, dst, Ar6dofMouthShapes.Count, Ar6dofMouthShapes.ExtraCount);
            return Receiving;
        }
        readonly float[] rigTmp = new float[Ar6dofMouthShapes.Count], rigExtra = new float[Ar6dofMouthShapes.ExtraCount];
        /// <summary>Refait seulement l'image du visage neutre (casque reposé), sans refaire la séance.</summary>
        public void FaceNeutral() { SetEnabled(true); Send("FNEUTRAL"); }
        public void ClearFaceModel() { lock (lockObj) faceRes = ""; Send("FACE_CLEAR"); }
        /// <summary>Des mesures arrivent (ar6dof_probe tourne avec le mouth tracking et la caméra est ouverte).</summary>
        public bool Receiving { get { lock (lockObj) return haveData && Ar6dofClock.Now() - lastDataTime < 0.5; } }
        public bool EngineOnline { get { lock (lockObj) return status.time > 0 && Ar6dofClock.Now() - status.time < 3.0; } }

        void Awake() { Instance = this; }

        void Start()
        {
            startTime = Time.unscaledTime;
            bool want = false;
            try { want = PlayerPrefs.GetInt(PrefKey, 0) != 0; } catch (Exception) { }
            if (want) SetEnabled(true, false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            CloseSockets();
            try { sender?.Close(); } catch (Exception) { }
        }

        void OnApplicationQuit()
        {
            if (Enabled) Send("MOUTH 0");   // ne laisse pas la caméra tourner après Unity
        }

        /// <summary>Active / désactive tout le mouth tracking : ports, threads et caméra de bouche d'ar6dof_probe.</summary>
        public void SetEnabled(bool on, bool save = true)
        {
            if (on == Enabled && (on == running)) return;
            Enabled = on;
            if (save) { try { PlayerPrefs.SetInt(PrefKey, on ? 1 : 0); PlayerPrefs.Save(); } catch (Exception) { } }
            if (on)
            {
                OpenSockets();
                Send("MOUTH 1");
                lastPoke = Time.unscaledTime;
            }
            else
            {
                Send("MOUTH 0");
                CloseSockets();
                lock (lockObj) { haveData = false; haveShapes = false; mouth = new Ar6dofMouth(); status = new Ar6dofMouthStatus(); faceAvailTime = 0; faceSessionOn = false; faceIdx = faceTot = 0; faceTxt = ""; }
                parkSent = 0;
                startTime = Time.unscaledTime;
            }
        }

        // ---------------------------------------------------------------- commandes
        public void Send(string line)
        {
            try
            {
                if (sender == null) sender = Ar6dofSocket.NoInherit(new UdpClient());
                byte[] d = Encoding.ASCII.GetBytes(line + "\n");
                sender.Send(d, d.Length, "127.0.0.1", commandPort);
            }
            catch (Exception) { }
        }

        /// <summary>Étape d'étalonnage : "neutral" (visage détendu), puis soit (détection classique) "open" (grande ouverture), "wide" (sourire large), "narrow" (bouche serrée),
        /// soit (modèle IA) "range" : 8 s pendant lesquelles tu fais toutes les expressions. La mesure commence 1 s après la commande : prends la pose tout de suite.</summary>
        public void Calibrate(string phase) { SetEnabled(true); Send("MCAL " + phase); }
        public void ClearCalibration() { Send("MCAL_CLEAR"); }

        // ---------------------------------------------------------------- réception
        void OpenSockets()
        {
            if (running) return;
            try
            {
                dataUdp = Ar6dofSocket.NoInherit(new UdpClient(dataPort));
                eventUdp = Ar6dofSocket.NoInherit(new UdpClient(eventPort));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("AR6DoF : mouth tracking, ports UDP " + dataPort + "/" + eventPort + " inutilisables : " + e.Message);
                CloseSockets();
                return;
            }
            running = true;
            dataThread = new Thread(DataLoop) { IsBackground = true, Name = "Ar6dofMouthData" };
            eventThread = new Thread(EventLoop) { IsBackground = true, Name = "Ar6dofMouthEvents" };
            dataThread.Start();
            eventThread.Start();
        }

        void CloseSockets()
        {
            running = false;
            try { dataUdp?.Close(); } catch (Exception) { }
            try { eventUdp?.Close(); } catch (Exception) { }
            dataUdp = null;
            eventUdp = null;
        }

        void DataLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            var udp = dataUdp;
            while (running)
            {
                byte[] d;
                try { d = udp.Receive(ref any); }
                catch (SocketException) { if (!running) break; continue; }
                catch (ObjectDisposedException) { break; }
                if (d.Length == 16 + 4 * Ar6dofMouthShapes.ExtraCount && BitConverter.ToUInt32(d, 0) == 0x3248544Du && d[4] == 3 && BitConverter.ToUInt16(d, 12) == Ar6dofMouthShapes.ExtraCount)
                {
                    // paquet des paramètres supplémentaires (suivi du visage appris)
                    lock (lockObj)
                    {
                        Buffer.BlockCopy(d, 16, extras, 0, 4 * Ar6dofMouthShapes.ExtraCount);
                        for (int i = 0; i < Ar6dofMouthShapes.ExtraCount; i++) extras[i] = Mathf.Clamp01(extras[i]);
                        lastExtrasTime = Ar6dofClock.Now();
                    }
                    continue;
                }
                if (d.Length == 16 + 4 * Ar6dofMouthShapes.Count && BitConverter.ToUInt32(d, 0) == 0x3248544Du && d[4] == 2 && BitConverter.ToUInt16(d, 12) == Ar6dofMouthShapes.Count)
                {
                    // paquet du modèle IA : 45 paramètres
                    byte f2 = d[5];
                    var m2 = new Ar6dofMouth
                    {
                        valid = (f2 & 1) != 0,
                        calibrated = (f2 & 2) != 0,
                        calibrating = (f2 & 4) != 0,
                        seq = BitConverter.ToUInt16(d, 6),
                        hasShapes = true,
                        time = Ar6dofClock.Now()
                    };
                    lock (lockObj)
                    {
                        Buffer.BlockCopy(d, 16, shapes, 0, 4 * Ar6dofMouthShapes.Count);
                        for (int i = 0; i < Ar6dofMouthShapes.Count; i++) shapes[i] = Mathf.Clamp01(shapes[i]);
                        Ar6dofMouthShapes.ToLegacy(shapes, ref m2);
                        mouth = m2; haveData = true; haveShapes = true; lastDataTime = m2.time;
                    }
                    continue;
                }
                if (d.Length != 36 || BitConverter.ToUInt32(d, 0) != 0x3148544Du || d[4] != 1) continue;
                byte f = d[5];
                var m = new Ar6dofMouth
                {
                    valid = (f & 1) != 0,
                    calibrated = (f & 2) != 0,
                    calibrating = (f & 4) != 0,
                    seq = BitConverter.ToUInt16(d, 6),
                    jawOpen = BitConverter.ToSingle(d, 8),
                    wide = BitConverter.ToSingle(d, 12),
                    side = BitConverter.ToSingle(d, 16),
                    vert = BitConverter.ToSingle(d, 20),
                    rawArea = BitConverter.ToSingle(d, 24),
                    rawWidth = BitConverter.ToSingle(d, 28),
                    time = Ar6dofClock.Now()
                };
                lock (lockObj) { mouth = m; haveData = true; haveShapes = false; lastDataTime = m.time; }
            }
        }

        void EventLoop()
        {
            var any = new IPEndPoint(IPAddress.Any, 0);
            var udp = eventUdp;
            while (running)
            {
                byte[] d;
                try { d = udp.Receive(ref any); }
                catch (SocketException) { if (!running) break; continue; }
                catch (ObjectDisposedException) { break; }
                string s = Encoding.ASCII.GetString(d).Trim();
                if (s.StartsWith("STATUS ", StringComparison.Ordinal)) ParseStatus(s);
                else if (s.StartsWith("FSTATUS ", StringComparison.Ordinal))
                {
                    bool fm = s.IndexOf("face=1", StringComparison.Ordinal) >= 0, fs = s.IndexOf("session=1", StringComparison.Ordinal) >= 0;
                    lock (lockObj) { faceModelOn = fm; faceSessionOn = fs; faceAvailTime = Ar6dofClock.Now(); if (!fs) { faceIdx = 0; faceTot = 0; faceTxt = ""; } }
                }
                else if (s.StartsWith("FACE_PROMPT ", StringComparison.Ordinal))
                {
                    // "FACE_PROMPT <numéro> <total> <texte de la consigne>"
                    string[] w = s.Split(new[] { ' ' }, 4);
                    int ix, tot;
                    if (w.Length >= 4 && int.TryParse(w[1], out ix) && int.TryParse(w[2], out tot))
                        lock (lockObj) { faceIdx = ix; faceTot = tot; faceTxt = w[3]; faceSessionOn = true; faceRes = ""; faceAvailTime = Ar6dofClock.Now(); }
                }
                else if (s.StartsWith("FSESSION_DONE", StringComparison.Ordinal))
                {
                    lock (lockObj) { faceRes = s.Length > 14 ? s.Substring(14) : "ok"; faceSessionOn = false; faceIdx = 0; faceTot = 0; faceTxt = ""; }
                }
            }
        }

        static float F(string v) { float r; return float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out r) ? r : 0f; }

        void ParseStatus(string s)
        {
            var st = new Ar6dofMouthStatus();
            foreach (var part in s.Split(' '))
            {
                int e = part.IndexOf('=');
                if (e <= 0) continue;
                string k = part.Substring(0, e), v = part.Substring(e + 1);
                switch (k)
                {
                    case "on": st.on = v == "1"; break;
                    case "cam": st.cam = (int)F(v); break;
                    case "fps": st.fps = F(v); break;
                    case "see": st.see = v == "1"; break;
                    case "neutral": st.hasNeutral = v == "1"; break;
                    case "open": st.hasOpen = v == "1"; break;
                    case "wide": st.hasWide = v == "1"; break;
                    case "narrow": st.hasNarrow = v == "1"; break;
                    case "cal": st.calibrated = v == "1"; break;
                    case "ml": st.ml = v == "1"; break;
                    case "mlbase": st.mlBase = v == "1"; break;
                    case "mlrange": st.mlRange = v == "1"; break;
                }
            }
            st.time = Ar6dofClock.Now();
            lock (lockObj) status = st;
        }

        void Update()
        {
            if (Enabled)
            {
                // ar6dof_probe peut démarrer après Unity, ou avoir sa caméra arrêtée : on le relance doucement
                var st = Status;
                bool silent = !EngineOnline;
                bool off = EngineOnline && !st.on;
                if ((silent || off) && Time.unscaledTime - lastPoke > 3f) { Send("MOUTH 1"); lastPoke = Time.unscaledTime; }
            }
            else if (parkSent < 3)
            {
                // Désactivé : si ar6dof_probe a été lancé avec le mouth tracking, on arrête sa caméra (quelques essais, il peut démarrer après nous).
                if (Time.unscaledTime - startTime > ParkAt[parkSent]) { Send("MOUTH 0"); parkSent++; }
            }
        }
    }
}
