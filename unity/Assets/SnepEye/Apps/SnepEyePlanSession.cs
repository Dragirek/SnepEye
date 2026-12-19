using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace SnepEye
{
    /// <summary>
    /// Scan d'un planning (affiche, programme de convention) par accumulation de photos : apres 3 s, une photo de pres toutes les 1,4 s (jusqu'a 10 ; « Terminer » arrete avant) pendant
    /// que tu balaies l'affiche de la tete ; les images sont assemblees (decalage entre images, SnepEyeAlign), le texte de chaque image est lu AVEC sa position (OCR de Windows,
    /// un seul lancement), puis SnepEyePlan en tire la grille : heures, salles, debut et fin de chaque bloc. Rien ne tourne hors scan ; les images sont temporaires.
    /// </summary>
    public class SnepEyePlanSession
    {
        public enum Phase { Idle, Capturing, Reading, Done }

        public Phase phase = Phase.Idle;
        public string status = "", error = "", info = "";
        public int shots, countSec;
        public PlanResult result;
        public Color32[] previewPx;      // apercu de ce qui a ete compris (premiere ligne = bas, pret pour Texture2D)
        public int previewW, previewH;

        readonly SnepEyeDock dock;
        readonly Action changed, statusChanged;
        int gen, lastCount = -1, stage;
        int fw, fh;
        List<Color32[]> frames = new List<Color32[]>();   // premiere ligne = haut
        List<Quaternion> rots = new List<Quaternion>();   // orientation de la tete a chaque image gardee (aide a placer les images)
        float tanH = 0.7f;
        public int anchor = 10;   // heures illisibles : heure de la premiere ligne de la grille
        List<string> paths = new List<string>();
        Task alignTask;
        bool[] used; int[] ox, oy;
        SnepEyeOcr.BoxJob ocr;
        Task<PlanResult> parseTask;
        // sortie du fil de calcul
        Color32[] outPreview; int outPw, outPh; int outKept, outTotal, outLines, outLabels; float outTextH; string outOcr = "";

        public static string TempFolder { get { return Path.Combine(Path.GetTempPath(), "SnepEye_scan"); } }

        public SnepEyePlanSession(SnepEyeDock d, Action changed, Action statusChanged)
        {
            dock = d; this.changed = changed; this.statusChanged = statusChanged;
        }

        public bool Busy { get { return phase == Phase.Capturing || phase == Phase.Reading; } }

        void Clear()
        {
            phase = Phase.Idle; status = ""; error = ""; info = ""; shots = 0; countSec = 0; lastCount = -1; stage = 0;
            result = null; previewPx = null; previewW = previewH = 0;
            frames = new List<Color32[]>(); rots = new List<Quaternion>(); anchor = 10;
            DeletePaths();
            alignTask = null; ocr = null; parseTask = null; used = null; ox = null; oy = null;
        }

        void DeletePaths()
        {
            foreach (string f in paths) { try { if (f != null) File.Delete(f); } catch (Exception) { } }
            paths = new List<string>();
        }

        /// <summary>Arret sans bruit (fenetre fermee, reduite, autre mode).</summary>
        public void Abort()
        {
            var pt = dock != null ? dock.passthrough : null;
            if (pt != null && pt.PhotoBusy && phase == Phase.Capturing) pt.CancelPhoto();
            gen++;
            Clear();
        }

        /// <summary>Bouton Annuler.</summary>
        public void Cancel()
        {
            var pt = dock != null ? dock.passthrough : null;
            if (phase == Phase.Capturing && pt != null && pt.PhotoBusy) { pt.CancelPhoto(); return; }   // la serie repond « Annule » et remet tout a zero
            gen++;
            Clear();
            if (changed != null) changed();
        }

        /// <summary>Bouton Terminer : garde les images prises et passe a la lecture.</summary>
        public void Finish()
        {
            var pt = dock != null ? dock.passthrough : null;
            if (phase == Phase.Capturing && pt != null) pt.StopSweep();
        }

        public void Start()
        {
            var pt = dock != null ? dock.passthrough : null;
            gen++;
            Clear();
            SnepEyeNotifyService.Resolve("scan");
            if (pt == null || pt.PhotoBusy) { Fail("Camera indisponible : le passthrough n'est pas pret"); return; }
            int my = gen;
            var es = pt.EyeSize;
            fw = es.x; fh = es.y;
            try { Directory.CreateDirectory(TempFolder); } catch (Exception) { }
            tanH = pt.DisplayTan;
            phase = Phase.Capturing;
            status = SnepEyeLoc.F("Planning dans {0} s...", 3);
            var o = new SnepEyePassthrough.SweepOptions { width = es.x, height = es.y, eye = 0, withUi = false, interval = 1.4f, delay = 3f, maxFrames = 10, maxSeconds = 45f };
            pt.StartSweep(o, s => OnCount(my, s), (t, q, i) => OnFrame(my, t, q, i), e => OnSweepDone(my, e));
            if (changed != null) changed();
        }

        void OnCount(int my, int sec)
        {
            if (my != gen || sec == lastCount) return;
            lastCount = sec;
            countSec = sec;
            status = sec > 0 ? SnepEyeLoc.F("Planning dans {0} s...", sec) : SnepEyeLoc.T("Balaye lentement l'affiche, de pres...");
            if (statusChanged != null) statusChanged();
        }

        void OnFrame(int my, Texture2D t, Quaternion q, int index)
        {
            if (my != gen || t == null) return;
            if (frames.Count == 0) { fw = t.width; fh = t.height; }
            if (t.width != fw || t.height != fh) return;
            try
            {
                string path = Path.Combine(TempFolder, "plan_" + DateTime.Now.ToString("HHmmss") + "_" + index + ".png");
                Color32[] px = t.GetPixels32();
                // pour la lecture du texte : niveaux de gris, contraste etire, contours renforces (la couleur reste dans 'frames' pour trouver les blocs)
                var enh = new Texture2D(fw, fh, TextureFormat.RGB24, false);
                enh.SetPixels32(SnepEyeStack.EnhanceGray(px, fw, fh));
                enh.Apply(false, false);
                byte[] png = enh.EncodeToPNG();
                UnityEngine.Object.Destroy(enh);
                File.WriteAllBytes(path, png);
                frames.Add(SnepEyeAlign.FlipV(px, fw, fh));
                rots.Add(q);
                paths.Add(path);
            }
            catch (Exception) { return; }
            shots = frames.Count;
            status = SnepEyeLoc.F("Image {0} prise : continue de balayer l'affiche", shots);
            if (statusChanged != null) statusChanged();
        }

        void OnSweepDone(int my, string err)
        {
            if (my != gen) { DeletePaths(); return; }
            if (err == "Annule") { gen++; Clear(); if (changed != null) changed(); return; }
            if (err != null) { Fail(SnepEyeLoc.F("Prise impossible : {0}", err)); return; }
            if (frames.Count == 0) { Fail("Aucune image prise"); return; }
            phase = Phase.Reading;
            stage = 0;
            status = SnepEyeLoc.T("Assemblage et lecture du texte...");
            var fr = frames; int w = fw, h = fh;
            var rr = new List<Quaternion>(rots); float tn = tanH;
            ocr = SnepEyeOcr.StartBoxes(paths);   // supprime les fichiers apres lecture
            paths = new List<string>();
            alignTask = Task.Run(() =>
            {
                bool[] u2; int[] x2, y2;
                SnepEyeAlign.Register(fr, w, h, (a, b) => Prior(rr, w, h, tn, a, b), out u2, out x2, out y2);
                used = u2; ox = x2; oy = y2;
            });
            if (changed != null) changed();
        }

        // decalage attendu de l'image b par rapport a l'image a d'apres l'orientation de la tete : ou tombe, dans b, le centre de a
        // (meme repere que le panorama : rayon (u * aspect * T, v * T, 1), v vers le haut ; images « premiere ligne = haut »). Null si la tete a trop tourne.
        static float[] Prior(List<Quaternion> r, int w, int h, float tn, int a, int b)
        {
            if (r == null || a < 0 || b < 0 || a >= r.Count || b >= r.Count) return null;
            Vector3 d = r[a] * Vector3.forward;
            Vector3 l = Quaternion.Inverse(r[b]) * d;
            if (l.z < 0.2f) return null;
            float asp = (float)w / h;
            float u = l.x / l.z / (asp * tn), v = l.y / l.z / tn;
            float px = (u + 1f) * 0.5f * w, py = (1f - v) * 0.5f * h;
            return new[] { w * 0.5f - px, h * 0.5f - py };
        }

        void Fail(string msg)
        {
            gen++;
            Clear();
            error = msg;
            phase = Phase.Done;
            SnepEyeNotifyService.Post(SnepEyeNoteKind.Error, SnepEyeLoc.T("Appareil photo"), SnepEyeLoc.T(msg), "camera", "scan");
            if (changed != null) changed();
        }

        /// <summary>A appeler a chaque image par la fenetre ouverte (ne fait rien hors lecture).</summary>
        public void Tick()
        {
            if (phase != Phase.Reading) return;
            if (stage == 0)
            {
                if (alignTask == null || !alignTask.IsCompleted || ocr == null || !ocr.done) return;
                if (alignTask.IsFaulted) { Fail(SnepEyeLoc.F("Assemblage impossible : {0}", alignTask.Exception != null ? alignTask.Exception.GetBaseException().Message : "?")); return; }
                if (ocr.error.Length > 0) { Fail(ocr.error); return; }
                stage = 1;
                status = SnepEyeLoc.T("Analyse du planning...");
                var pages = ocr.pages; var frs = frames; var u = used; var xx = ox; var yy = oy; int w = fw, h = fh;
                string ocrInfo = ocr.info;
                parseTask = Task.Run(() => Analyse(pages, frs, w, h, u, xx, yy, ocrInfo));
                if (statusChanged != null) statusChanged();
                return;
            }
            if (stage == 1 && parseTask != null && parseTask.IsCompleted)
            {
                if (parseTask.IsFaulted) { Fail(SnepEyeLoc.F("Analyse impossible : {0}", parseTask.Exception != null ? parseTask.Exception.GetBaseException().Message : "?")); return; }
                result = parseTask.Result;
                previewPx = outPreview; previewW = outPw; previewH = outPh;
                if (result != null && result.events.Count == 0 && outTextH > 0f && outTextH < 10f)
                    result.info = (result.info.Length > 0 ? SnepEyeLoc.T(result.info) + "\n" : "") + SnepEyeLoc.F("Texte lu trop petit (hauteur moyenne {0} px, il en faut au moins 10) : rapproche-toi davantage de l'affiche.", Mathf.RoundToInt(outTextH));
                info = SnepEyeLoc.F("{0}/{1} images assemblees, {2} lignes de texte, {3} heures reconnues", outKept, outTotal, outLines, outLabels) + (outOcr.Length > 0 ? " ; OCR " + outOcr : "");
                frames = new List<Color32[]>();   // la memoire des images est rendue
                parseTask = null;
                phase = Phase.Done;
                if (changed != null) changed();
            }
        }

        // fil de calcul : mosaique, lignes de texte, grille, apercu
        PlanResult Analyse(List<SnepEyeOcr.Page> pages, List<Color32[]> frs, int w, int h, bool[] u, int[] xx, int[] yy, string ocrInfo)
        {
            var img = SnepEyePlan.BuildMosaic(frs, w, h, u, xx, yy);
            int total = frs.Count, kept = 0;
            for (int i = 0; i < u.Length; i++) if (u[i]) kept++;
            var lines = img.frameX != null ? SnepEyePlan.BuildLines(pages, img.frameX, img.frameY) : new List<PlanLine>();
            var res = SnepEyePlan.Parse(lines, img);
            var hs = new List<float>();
            foreach (var l in lines) hs.Add(l.h);
            hs.Sort();
            outTextH = hs.Count > 0 ? hs[hs.Count / 2] : 0f;
            int pw, ph;
            Color32[] pv = SnepEyePlan.DrawPreview(img, res, 760, out pw, out ph);
            outPreview = SnepEyeAlign.FlipV(pv, pw, ph);
            outPw = pw; outPh = ph;
            outKept = kept; outTotal = total; outLines = lines.Count; outLabels = res.labels; outOcr = ocrInfo ?? "";
            return res;
        }

        /// <summary>Evenements pour le calendrier : ceux de la salle choisie (vide = toutes), un jour donne (0 = aujourd'hui).</summary>
        public List<SnepEyeParsedEvent> Events(string room, int dayOffset, DateTime now)
        {
            var list = new List<SnepEyeParsedEvent>();
            if (result == null) return list;
            DateTime baseDay = now.Date.AddDays(dayOffset);
            int shiftMin = result.relative ? anchor * 60 : 0;
            foreach (var e in result.events)
            {
                if (!string.IsNullOrEmpty(room) && e.room != room) continue;
                var pe = new SnepEyeParsedEvent { title = e.title, place = e.room, start = baseDay.AddMinutes(e.startMin + shiftMin), durMin = Math.Max(0, e.endMin - e.startMin) };
                list.Add(pe);
            }
            return list;
        }
    }
}
