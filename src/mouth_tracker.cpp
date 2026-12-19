// Mouth tracking : une caméra, détection de la cavité sombre de la bouche, étalonnage par expressions, UDP vers Unity.
// Les calculs sont dans mouth_math.h. Rien ne tourne tant que la caméra n'est pas activée (commande MOUTH 1 ou startEnabled).
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>

#include <algorithm>
#include <array>
#include <atomic>
#include <chrono>
#include <condition_variable>
#include <cstdio>
#include <fstream>
#include <iterator>
#include <memory>
#include <cstring>
#include <mutex>
#include <stdexcept>
#include <thread>
#include <vector>

#include <opencv2/imgproc.hpp>
#include <opencv2/videoio.hpp>
// Module IA d'OpenCV (feature « dnn » de vcpkg.json). S'il manque, le programme compile quand meme et reste en detection classique.
#if defined(__has_include)
#if __has_include(<opencv2/dnn.hpp>)
#include <opencv2/dnn.hpp>
#define AR6_HAVE_DNN 1
#endif
#endif
#ifndef AR6_HAVE_DNN
#define AR6_HAVE_DNN 0
#endif
#include "cam_open.h"
#include "eye_math.h"      // OneEuro, SplitWords
#include "face_feat.h"       // suivi du visage sans modele pre-entraine : mesures relatives au visage neutre
#include "face_model.h"
#include "face_session.h"    // seance guidee d'apprentissage
#include "mouth_math.h"
#include "mouth_tracker.h"
#include "udp_sender.h"

namespace ar6mouth {
namespace {

constexpr int kPortOut = 9886, kPortCmd = 9887, kPortEvent = 9888;
constexpr int kWork = 160;   // largeur de travail (pixels) : la détection se fait sur une image minuscule

double NowS() {
  using namespace std::chrono;
  return duration<double>(steady_clock::now().time_since_epoch()).count();
}

std::string Trim(const std::string& s) {
  size_t a = s.find_first_not_of(" \t\r\n"), b = s.find_last_not_of(" \t\r\n");
  return a == std::string::npos ? std::string() : s.substr(a, b - a + 1);
}

struct Tunables {
  double darkRatio = 0.45;   // la cavité = pixels plus sombres que ce rapport x la luminosité "peau" (75e centile)
  double minArea = 0.0015;   // aire mini de la cavité (part de l'image)
  double maxArea = 0.45;     // aire maxi
  double smooth = 3.0;       // OneEuro minCutoff (Hz)
  double reactivity = 0.08;  // OneEuro beta
  double roiX = 0, roiY = 0, roiW = 1, roiH = 1;   // zone analysée (parts de l'image)
  std::string fourcc = "auto";
  int camW = 640, camH = 480, camFps = -1;   // mode demande en premier (0 = ne rien imposer ; cadence -1 = celle de la page Bouche, au moins 30)
  std::string model = "auto";   // modele IA (ONNX, 45 parametres type Project Babble) : auto = babble_model.onnx a cote de l'exe ; none = detection classique
  int rotate = 0;               // rotation de l'image avant le modele : 0, 90, 180, 270 (sens horaire)
  int flip = 0;                 // 1 = miroir horizontal avant le modele
  std::string face = "auto";    // suivi du visage appris pendant la seance guidee (nez, narines, dents, langue, levres, joues) ; off = detection classique seule
  int voice = 1;                // 1 = la seance dit les consignes a voix haute (utile casque sur la tete) et fait un bip au debut de chaque mesure
};

const char* kDefaultTunables =
    "# Reglages du mouth tracking (SnepEyeTracker relit ce fichier au demarrage ; supprime-le pour revenir aux valeurs par defaut)\n"
    "dark_ratio=0.45   # cavite = pixels plus sombres que ce rapport x luminosite de la peau : monte si l'interieur de la bouche est mal detecte\n"
    "min_area=0.0015   # aire mini de la cavite (part de l'image)\n"
    "max_area=0.45     # aire maxi\n"
    "smooth=3.0        # Hz : plus bas = plus stable, plus haut = plus nerveux\n"
    "reactivity=0.08   # plus haut = moins de retard sur les mouvements rapides\n"
    "roi=0,0,1,1       # zone analysee : x,y,largeur,hauteur en parts de l'image (exclut les joues, le nez...)\n"
    "fourcc=auto       # auto | mjpg | yuy2 | none\n"
    "cam_width=640     # mode demande en premier (0 = ne rien imposer) ; si la camera ne donne pas d'image, d'autres modes sont essayes et notes dans le journal\n"
    "cam_height=480\n"
    "cam_fps=-1        # -1 = cadence de la page Bouche (30 au moins) ; 0 = ne pas demander de cadence\n"
    "model=auto        # modele IA ONNX (45 parametres, type Project Babble) : auto = babble_model.onnx a cote de l'exe | chemin complet | none = detection classique\n"
    "rotate=0          # modele IA : rotation de l'image avant analyse (0, 90, 180, 270) pour que le menton soit en bas\n"
    "flip=0            # modele IA : 1 = miroir horizontal (gauche / droite inverses)\n"
    "face=auto         # suivi du visage appris par la seance guidee (page Face tracking) : auto | off (detection classique seulement)\n"
    "voice=1           # seance guidee : 1 = consignes dites a voix haute + bip, 0 = silence (les consignes restent dans le journal)\n";

Tunables LoadTunables(const std::string& path, const LogFn& log) {
  Tunables t;
  std::ifstream f(path);
  if (!f) {
    std::ofstream w(path);
    if (w) { w << kDefaultTunables; log("[bouche] reglages ecrits : " + path); }
    return t;
  }
  std::string line;
  while (std::getline(f, line)) {
    size_t h = line.find('#');
    if (h != std::string::npos) line = line.substr(0, h);
    size_t e = line.find('=');
    if (e == std::string::npos) continue;
    std::string k = Trim(line.substr(0, e)), v = Trim(line.substr(e + 1));
    try {
      if (k == "dark_ratio") t.darkRatio = std::stod(v);
      else if (k == "min_area") t.minArea = std::stod(v);
      else if (k == "max_area") t.maxArea = std::stod(v);
      else if (k == "smooth") t.smooth = std::stod(v);
      else if (k == "reactivity") t.reactivity = std::stod(v);
      else if (k == "fourcc") t.fourcc = v;
      else if (k == "cam_width") t.camW = std::max(0, std::stoi(v));
      else if (k == "cam_height") t.camH = std::max(0, std::stoi(v));
      else if (k == "cam_fps") t.camFps = std::stoi(v);
      else if (k == "model") t.model = v;
      else if (k == "rotate") t.rotate = std::stoi(v);
      else if (k == "flip") t.flip = std::stoi(v) != 0 ? 1 : 0;
      else if (k == "face") t.face = v;
      else if (k == "voice") t.voice = std::stoi(v) != 0 ? 1 : 0;
      else if (k == "roi") {
        for (char& c : v) if (c == ',') c = ' ';
        std::vector<std::string> w = eye::SplitWords(v);
        if (w.size() == 4) { t.roiX = std::stod(w[0]); t.roiY = std::stod(w[1]); t.roiW = std::stod(w[2]); t.roiH = std::stod(w[3]); }
      }
    } catch (...) { log("[bouche] valeur invalide ignoree : " + k + "=" + v); }
  }
  return t;
}

// Détection : cavité sombre la plus grande de la zone, hors bords latéraux (ombres du visage).
struct Detection {
  mouth::Feature f;
  cv::Rect box;   // dans l'image de travail
};

Detection Detect(const cv::Mat& gray, const Tunables& tn) {
  Detection d;
  cv::Mat g;
  cv::GaussianBlur(gray, g, cv::Size(5, 5), 0);
  int hist[256] = {0};
  for (int y = 0; y < g.rows; y++) {
    const uchar* p = g.ptr<uchar>(y);
    for (int x = 0; x < g.cols; x++) hist[p[x]]++;
  }
  const int total = g.rows * g.cols;
  int acc = 0, p75 = 255;
  for (int i = 0; i < 256; i++) { acc += hist[i]; if (acc >= total * 0.75) { p75 = i; break; } }
  const int thr = std::max(8, (int)(p75 * tn.darkRatio));
  cv::Mat mask;
  cv::threshold(g, mask, thr, 255, cv::THRESH_BINARY_INV);
  cv::morphologyEx(mask, mask, cv::MORPH_OPEN, cv::getStructuringElement(cv::MORPH_ELLIPSE, cv::Size(3, 3)));
  cv::Mat labels, stats, cent;
  const int n = cv::connectedComponentsWithStats(mask, labels, stats, cent, 8, CV_32S);
  int best = -1;
  double bestArea = 0;
  const double imgArea = (double)g.cols * g.rows;
  for (int i = 1; i < n; i++) {
    const int x = stats.at<int>(i, cv::CC_STAT_LEFT), w = stats.at<int>(i, cv::CC_STAT_WIDTH);
    const double a = stats.at<int>(i, cv::CC_STAT_AREA);
    if (x <= 0 || x + w >= g.cols) continue;                 // touche un bord latéral : ombre du visage, pas la bouche
    if (a / imgArea < tn.minArea || a / imgArea > tn.maxArea) continue;
    if (a > bestArea) { bestArea = a; best = i; }
  }
  if (best < 0) return d;
  d.f.found = true;
  d.f.area = bestArea / imgArea;
  d.f.width = stats.at<int>(best, cv::CC_STAT_WIDTH) / (double)g.cols;
  d.f.height = stats.at<int>(best, cv::CC_STAT_HEIGHT) / (double)g.rows;
  d.f.cx = cent.at<double>(best, 0) / g.cols;
  d.f.cy = cent.at<double>(best, 1) / g.rows;
  d.box = cv::Rect(stats.at<int>(best, cv::CC_STAT_LEFT), stats.at<int>(best, cv::CC_STAT_TOP), stats.at<int>(best, cv::CC_STAT_WIDTH),
                   stats.at<int>(best, cv::CC_STAT_HEIGHT));
  return d;
}

class Tracker {
 public:
  Tracker(const Options& o, LogFn log) : opt_(o), log_(std::move(log)) {}

  bool Begin() {
    if (opt_.cam < 0) { log_("[bouche] aucune camera de bouche configuree"); return false; }
    tun_ = LoadTunables(opt_.dataDir + "\\snepeye_mouth.txt", log_);
    fx_.minCutoff = fw_.minCutoff = fs_.minCutoff = fv_.minCutoff = tun_.smooth;
    fx_.beta = fw_.beta = fs_.beta = fv_.beta = tun_.reactivity;
    for (auto& f : mlF_) { f.minCutoff = tun_.smooth; f.beta = tun_.reactivity; }
    modelPath_ = tun_.model == "auto" ? opt_.dataDir + "\\babble_model.onnx" : tun_.model;
#if AR6_HAVE_DNN
    if (tun_.model != "none") {
      std::ifstream mf(modelPath_, std::ios::binary);
      mlWanted_ = (bool)mf;
      if (!mlWanted_ && tun_.model != "auto") log_("[bouche] modele IA introuvable : " + modelPath_ + " (detection classique)");
    }
#else
    if (tun_.model != "none") log_("[bouche] cet SnepEyeTracker a ete compile sans le module IA d'OpenCV : detection classique");
#endif
    LoadCalibration();
    for (auto& f : faceF_) { f.minCutoff = tun_.smooth; f.beta = tun_.reactivity; }
    faceWanted_ = tun_.face != "off" && !mlWanted_;   // un modele Babble present garde la priorite
    if (faceWanted_) LoadFaceModel();
    if (!out_.Open("127.0.0.1", kPortOut)) log_("[bouche] UDP 9886 indisponible");
    if (!ev_.Open("127.0.0.1", kPortEvent)) log_("[bouche] UDP 9888 indisponible");
    enabled_ = opt_.startEnabled;
    worker_ = std::thread([this] { Worker(); });
    cmdTh_ = std::thread([this] { CmdLoop(); });
    log_(std::string("[bouche] mouth tracking pret (") + (enabled_ ? "camera ouverte" : "en veille : commande MOUTH 1 pour demarrer") + "), cadence visee " +
         std::to_string(opt_.fps) + " fps, " + (mlWanted_ ? "modele IA : " + modelPath_ : faceWanted_ ? std::string("suivi du visage (seance guidee de la page Face tracking") + (FaceReady() ? ", modele charge)" : ", pas encore de modele : detection classique en attendant)") : std::string("detection classique (pas de babble_model.onnx)")));
    return true;
  }

  void End() {
    stop_ = true;
    { std::lock_guard<std::mutex> l(cvMu_); }
    cv_.notify_all();
    if (worker_.joinable()) worker_.join();
    if (cmdTh_.joinable()) cmdTh_.join();
    cap_.release();
  }

  bool Preview(cv::Mat* out) {
    previewReq_ = NowS();
    cv::Mat t(240, 320, CV_8UC3, cv::Scalar(30, 30, 30));
    if (faceWanted_ && FacePreview(t)) { *out = t; return true; }
    if (mlOn_) {   // ce que voit le modele (224x224, apres zone / rotation / miroir) + ses plus gros parametres
      std::lock_guard<std::mutex> l(pm_);
      if (!prevGray_.empty() && camState_ == 1) {
        cv::Mat sq;
        cv::resize(prevGray_, sq, cv::Size(240, 240), 0, 0, cv::INTER_LINEAR);
        cv::cvtColor(sq, sq, cv::COLOR_GRAY2BGR);
        sq.copyTo(t(cv::Rect(0, 0, 240, 240)));
        std::array<int, mouth::kShapes> idx;
        for (int i = 0; i < mouth::kShapes; i++) idx[i] = i;
        std::sort(idx.begin(), idx.end(), [&](int a, int b) { return prevShapes_[a] > prevShapes_[b]; });
        for (int k = 0; k < 14; k++) {
          const int i = idx[k];
          if (prevShapes_[i] < 0.02f) break;
          char b[64];
          std::snprintf(b, sizeof(b), "%.2f %s", prevShapes_[i], mouth::ShapeName(i));
          cv::putText(t, b, cv::Point(244, 30 + k * 15), cv::FONT_HERSHEY_SIMPLEX, 0.32, cv::Scalar(255, 255, 0), 1, cv::LINE_AA);
        }
      } else {
        cv::putText(t, enabled_ ? "attente de la camera..." : "bouche : en veille", cv::Point(10, 120), cv::FONT_HERSHEY_SIMPLEX, 0.5, cv::Scalar(160, 160, 160), 1, cv::LINE_AA);
      }
      bool hb;
      { std::lock_guard<std::mutex> lc(cm_); hb = mlCal_.hasBase; }
      cv::putText(t, hb ? "modele IA" : "modele IA : pas encore etalonne", cv::Point(6, 14), cv::FONT_HERSHEY_SIMPLEX, 0.42, cv::Scalar(0, 255, 0), 1, cv::LINE_AA);
      *out = t;
      return true;
    }
    {
      std::lock_guard<std::mutex> l(pm_);
      if (!prevGray_.empty() && camState_ == 1) {
        cv::Mat big;
        cv::resize(prevGray_, big, cv::Size(320, 240), 0, 0, cv::INTER_LINEAR);
        cv::cvtColor(big, t, cv::COLOR_GRAY2BGR);
        if (prevDet_.f.found) {
          const double s = 320.0 / prevGray_.cols;
          cv::rectangle(t, cv::Rect((int)(prevDet_.box.x * s), (int)(prevDet_.box.y * s), (int)(prevDet_.box.width * s), (int)(prevDet_.box.height * s)),
                        cv::Scalar(0, 255, 0), 1, cv::LINE_AA);
        }
        // zone analysée
        cv::rectangle(t, cv::Rect((int)(tun_.roiX * 320), (int)(tun_.roiY * 240), (int)(tun_.roiW * 320), (int)(tun_.roiH * 240)), cv::Scalar(120, 120, 120), 1);
      } else {
        cv::putText(t, enabled_ ? "attente de la camera..." : "bouche : en veille", cv::Point(10, 120), cv::FONT_HERSHEY_SIMPLEX, 0.5, cv::Scalar(160, 160, 160), 1, cv::LINE_AA);
      }
    }
    mouth::Out o;
    { std::lock_guard<std::mutex> l(m_); o = lastOut_; }
    char buf[120];
    if (o.valid) std::snprintf(buf, sizeof(buf), "ouverture %.2f  large %+.2f  cote %+.2f", o.jawOpen, o.wide, o.side);
    else std::snprintf(buf, sizeof(buf), "%s", GetCal().Valid() ? "bouche" : "pas encore etalonne");
    cv::putText(t, buf, cv::Point(6, 16), cv::FONT_HERSHEY_SIMPLEX, 0.45, cv::Scalar(255, 255, 0), 1, cv::LINE_AA);
    *out = t;
    return true;
  }

 private:
  // ------------------------------------------------ caméra
  bool OpenCamera(bool verbose) {
    const int api = opt_.backend == 0 ? cv::CAP_MSMF : cv::CAP_DSHOW;
    const bool req = opt_.reqW > 0 && opt_.reqH > 0;     // mode choisi dans la page Bouche ; sinon les reglages de snepeye_mouth.txt
    const int fps = req ? opt_.reqFps : (tun_.camFps < 0 ? std::max(30, opt_.fps) : tun_.camFps);
    std::string got;
    const bool ok = camopen::OpenBest(cap_, opt_.cam, api, req ? opt_.reqFourcc : tun_.fourcc, req ? opt_.reqW : tun_.camW, req ? opt_.reqH : tun_.camH, fps, log_,
                                      "[bouche] camera (numero " + std::to_string(opt_.cam) + ")", verbose, &got);
    if (ok) { log_("[bouche] mode obtenu " + got); fx_.Reset(); fw_.Reset(); fs_.Reset(); fv_.Reset(); }
    return ok;
  }

  void Worker() {
    cv::Mat frame, small, gray;
    int fail = 0;
    bool warned = false;
    double lastProc = 0;
    const double minInterval = 0.9 / std::max(5, opt_.fps);
    while (!stop_) {
      if (!enabled_) {
        if (cap_.isOpened()) { cap_.release(); camState_ = 0; log_("[bouche] camera arretee"); }
        ReleaseModel();
        std::unique_lock<std::mutex> l(cvMu_);
        cv_.wait_for(l, std::chrono::milliseconds(500), [this] { return stop_ || enabled_; });
        continue;
      }
      if (!cap_.isOpened()) {
        if (!OpenCamera(!warned)) {
          if (!warned) { log_("[bouche] camera (numero " + std::to_string(opt_.cam) + ") introuvable ou muette : je reessaie toutes les 3 s"); warned = true; }
          std::unique_lock<std::mutex> l(cvMu_);
          cv_.wait_for(l, std::chrono::seconds(3), [this] { return stop_ || !enabled_; });
          continue;
        }
        warned = false;
        fail = 0;
        camState_ = 1;
        {
          std::lock_guard<std::mutex> l(calMu_);
          if (calPhase_ != 0 && calFrom_ > NowS() + 100.0) { calFrom_ = NowS() + 1.0; calTo_ = calFrom_ + (calPhase_ == 5 ? 8.0 : 1.5); }
        }
        log_("[bouche] camera ouverte : " + std::to_string((int)cap_.get(cv::CAP_PROP_FRAME_WIDTH)) + "x" + std::to_string((int)cap_.get(cv::CAP_PROP_FRAME_HEIGHT)));
        if (mlWanted_) LoadModel();
      }
      if (!cap_.grab()) {
        if (++fail > 100) {
          log_("[bouche] camera perdue (debranchee ?) : je reessaie");
          cap_.release();
          camState_ = 0;
          fail = 0;
          std::this_thread::sleep_for(std::chrono::seconds(1));
        }
        continue;
      }
      fail = 0;
      const double t = NowS();
      if (t - lastProc < minInterval) continue;
      if (!cap_.retrieve(frame) || frame.empty()) continue;
      lastProc = t;
      camopen::Orient(frame, opt_.rot);   // camera montee a l'envers / de cote (page Bouche) : avant la zone analysee
      if (mlOn_) { ProcessMlFrame(frame, t); continue; }
      // zone analysée, puis réduction : tout le reste se fait sur ~160x120
      cv::Rect roi((int)(tun_.roiX * frame.cols), (int)(tun_.roiY * frame.rows), (int)(tun_.roiW * frame.cols), (int)(tun_.roiH * frame.rows));
      roi &= cv::Rect(0, 0, frame.cols, frame.rows);
      if (roi.width < 8 || roi.height < 8) roi = cv::Rect(0, 0, frame.cols, frame.rows);
      const double sc = std::min(1.0, (double)kWork / roi.width);
      cv::resize(frame(roi), small, cv::Size(std::max(8, (int)(roi.width * sc)), std::max(8, (int)(roi.height * sc))), 0, 0, cv::INTER_AREA);
      if (small.channels() == 3) cv::cvtColor(small, gray, cv::COLOR_BGR2GRAY);
      else if (small.channels() == 4) cv::cvtColor(small, gray, cv::COLOR_BGRA2GRAY);
      else gray = small;
      if (faceWanted_ && ProcessFace(gray, t)) continue;
      Process(gray, t);
    }
    cap_.release();
  }

  // ------------------------------------------------ suivi du visage appris pendant la seance guidee (face_feat.h, face_model.h, face_session.h)
  bool FaceReady() {
    std::lock_guard<std::mutex> l(fmu_);
    return fmodel_.valid && fex_.HasRef();
  }

  std::string FacePath() const { return opt_.dataDir + "\\snepeye_face_model.txt"; }

  void LoadFaceModel() {
    std::ifstream f(FacePath(), std::ios::binary);
    if (!f) return;
    const std::string text((std::istreambuf_iterator<char>(f)), std::istreambuf_iterator<char>());
    facemodel::Model m;
    if (!m.Parse(text, facefeat::kN, mouth::kAll) || m.ref.size() != (size_t)facefeat::kPix) {
      log_("[bouche] snepeye_face_model.txt illisible ou d'une autre version : refais la seance d'apprentissage");
      return;
    }
    int n = 0;
    for (int o = 0; o < mouth::kAll; o++) n += m.active[o] ? 1 : 0;
    std::lock_guard<std::mutex> l(fmu_);
    fmodel_ = m;
    fex_.SetRefImage(m.ref);
    log_("[bouche] modele de visage charge (" + std::to_string(n) + " parametres appris)");
  }

  void SaveFaceModel() {
    std::string text;
    { std::lock_guard<std::mutex> l(fmu_); if (!fmodel_.valid) return; text = fmodel_.Serialize(); }
    std::ofstream f(FacePath(), std::ios::binary | std::ios::trunc);
    if (!f) { log_("[bouche] impossible d'ecrire " + FacePath()); return; }
    f << text;
  }

  // Dit une consigne a voix haute (voix Windows, sans fenetre) : on ne voit pas l'ecran du PC avec le casque sur la tete.
  void Speak(const std::string& text) {
    if (!tun_.voice) return;
    std::string clean;
    for (char c : text) {
      if (c == '\'') clean += "''";
      else if ((unsigned char)c >= 32 && (unsigned char)c < 127 && c != '"' && c != '`' && c != '$') clean += c;
    }
    const std::string cmd = "powershell.exe -NoProfile -NonInteractive -WindowStyle Hidden -Command \"Add-Type -AssemblyName System.Speech; "
                            "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; $s.Rate = 2; $s.Speak('" + clean + "')\"";
    STARTUPINFOA si;
    std::memset(&si, 0, sizeof(si));
    si.cb = sizeof(si);
    si.dwFlags = STARTF_USESHOWWINDOW;
    si.wShowWindow = SW_HIDE;
    PROCESS_INFORMATION pi;
    std::memset(&pi, 0, sizeof(pi));
    std::vector<char> buf(cmd.begin(), cmd.end());
    buf.push_back('\0');
    if (CreateProcessA(nullptr, buf.data(), nullptr, nullptr, FALSE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi)) {
      CloseHandle(pi.hThread);
      CloseHandle(pi.hProcess);
    }
  }

  // Une image de la zone du visage (gray, deja reduite et orientee). Renvoie vrai si cette image est « consommee » (seance en cours ou modele publie) :
  // sinon la detection classique s'en occupe (pas encore de modele appris).
  bool ProcessFace(const cv::Mat& gray, double t) {
    cv::Mat f;
    cv::resize(gray, f, cv::Size(facefeat::kW, facefeat::kH), 0, 0, cv::INTER_AREA);
    if (f.type() != CV_8UC1 || !f.isContinuous()) return false;
    frames_++;
    float feat[facefeat::kN], raw[mouth::kAll];
    bool run = false, session = false;
    {
      std::lock_guard<std::mutex> l(fmu_);
      session = fses_.Active();
      if (session) {
        fses_.OnFrame(t, f.data, fex_);
      } else if (fmodel_.valid && fex_.HasRef()) {
        fex_.Extract(f.data, feat);
        fmodel_.Predict(feat, raw);
        run = true;
      }
    }
    if (session || run) lastSeen_ = t;
    if (NowS() - previewReq_ < 1.5) {
      std::lock_guard<std::mutex> l(pm_);
      f.copyTo(prevFace_);
      if (run) std::memcpy(prevAll_, raw, sizeof(raw));
    }
    if (!run) return session;
    float v[mouth::kAll];
    for (int i = 0; i < mouth::kAll; i++) v[i] = std::min(1.f, std::max(0.f, (float)faceF_[i].Filter(raw[i], t)));
    {
      std::lock_guard<std::mutex> l(m_);
      lastOut_.valid = true;
      lastOut_.jawOpen = v[4];
    }
    const uint8_t flags = mouth::kValid | mouth::kCalibrated;
    using namespace std::chrono;
    const uint32_t us = (uint32_t)duration_cast<microseconds>(steady_clock::now().time_since_epoch()).count();
    const uint16_t sq = (uint16_t)(seq_++);
    uint8_t b2[mouth::kPacket2Size], b3[mouth::kPacket3Size];
    mouth::Encode2(flags, sq, us, v, b2);
    mouth::Encode3(flags, sq, us, v + mouth::kShapes, b3);
    out_.Send(b2, mouth::kPacket2Size);
    out_.Send(b3, mouth::kPacket3Size);
    return true;
  }

  // Vue de controle du visage : l'image analysee, les plus gros parametres, et la consigne de la seance.
  bool FacePreview(cv::Mat& t) {
    bool sess, ready;
    {
      std::lock_guard<std::mutex> l(fmu_);
      sess = fses_.Active();
      ready = fmodel_.valid && fex_.HasRef();
    }
    if (!sess && !ready) return false;   // pas encore de modele : l'apercu classique (cavite detectee) reste affiche
    std::lock_guard<std::mutex> l(pm_);
    if (!prevFace_.empty() && camState_ == 1) {
      cv::Mat big;
      cv::resize(prevFace_, big, cv::Size(200, 160), 0, 0, cv::INTER_LINEAR);
      cv::cvtColor(big, big, cv::COLOR_GRAY2BGR);
      big.copyTo(t(cv::Rect(0, 0, 200, 160)));
      if (!sess) {
        std::array<int, mouth::kAll> idx;
        for (int i = 0; i < mouth::kAll; i++) idx[i] = i;
        std::sort(idx.begin(), idx.end(), [&](int a, int b) { return prevAll_[a] > prevAll_[b]; });
        for (int k = 0; k < 14; k++) {
          const int i = idx[k];
          if (prevAll_[i] < 0.02f) break;
          char b[64];
          std::snprintf(b, sizeof(b), "%.2f %s", prevAll_[i], mouth::AllName(i));
          cv::putText(t, b, cv::Point(204, 30 + k * 15), cv::FONT_HERSHEY_SIMPLEX, 0.32, cv::Scalar(255, 255, 0), 1, cv::LINE_AA);
        }
      }
    } else {
      cv::putText(t, enabled_ ? "attente de la camera..." : "bouche : en veille", cv::Point(10, 120), cv::FONT_HERSHEY_SIMPLEX, 0.5, cv::Scalar(160, 160, 160), 1, cv::LINE_AA);
    }
    cv::putText(t, sess ? "seance d'apprentissage du visage" : "suivi du visage", cv::Point(6, 14), cv::FONT_HERSHEY_SIMPLEX, 0.42, cv::Scalar(0, 255, 0), 1, cv::LINE_AA);
    if (!sessText_.empty()) {   // consigne coupee en lignes de ~36 caracteres
      std::string rest = sessText_;
      int y = 182;
      while (!rest.empty() && y < 236) {
        std::string line = rest.substr(0, 36);
        if (rest.size() > 36) { const size_t sp = line.find_last_of(' '); if (sp != std::string::npos && sp > 10) line = line.substr(0, sp); }
        rest = rest.size() > line.size() ? rest.substr(line.size()) : std::string();
        while (!rest.empty() && rest[0] == ' ') rest.erase(0, 1);
        cv::putText(t, line, cv::Point(6, y), cv::FONT_HERSHEY_SIMPLEX, 0.45, cv::Scalar(0, 220, 255), 1, cv::LINE_AA);
        y += 18;
      }
    }
    return true;
  }

  // Appele toutes les 50 ms par la boucle de commandes : fait avancer la seance (consignes, bips, apprentissage, sauvegarde).
  void FaceTick() {
    std::vector<facesession::Event> ev;
    {
      std::lock_guard<std::mutex> l(fmu_);
      ev = fses_.Step(NowS(), fex_, &fmodel_);
    }
    for (const auto& e : ev) {
      if (e.kind == facesession::kPrompt) {
        const std::string head = e.total > 1 ? std::to_string(e.index + 1) + "/" + std::to_string(e.total) + " " : std::string();
        log_("[bouche] SEANCE " + head + ": " + e.text);
        { std::lock_guard<std::mutex> l(pm_); sessText_ = head + e.text; }
        Event("FACE_PROMPT " + std::to_string(e.index + 1) + " " + std::to_string(e.total) + " " + e.text);
        Speak(e.speak);
      } else if (e.kind == facesession::kHold) {
        if (tun_.voice) Beep(1000, 90);
        std::lock_guard<std::mutex> l(pm_);
        if (!sessText_.empty() && sessText_.find(" - TIENS") == std::string::npos) sessText_ += " - TIENS";
      } else if (e.kind == facesession::kDone) {
        SaveFaceModel();
        for (auto& f : faceF_) f.Reset();
        { std::lock_guard<std::mutex> l(pm_); sessText_.clear(); }
        log_("[bouche] seance terminee : " + e.text);
        Event("FSESSION_DONE ok " + e.text);
        Speak("Seance terminee");
        SendStatus();
      } else if (e.kind == facesession::kNeutralDone) {
        SaveFaceModel();
        for (auto& f : faceF_) f.Reset();
        { std::lock_guard<std::mutex> l(pm_); sessText_.clear(); }
        log_("[bouche] " + e.text);
        Event("FSESSION_DONE ok " + e.text);
        SendStatus();
      } else if (e.kind == facesession::kFail) {
        { std::lock_guard<std::mutex> l(pm_); sessText_.clear(); }
        log_("[bouche] seance echouee : " + e.text);
        Event("FSESSION_DONE fail " + e.text);
      } else if (e.kind == facesession::kCancelled) {
        { std::lock_guard<std::mutex> l(pm_); sessText_.clear(); }
        log_("[bouche] seance annulee");
        Event("FSESSION_DONE cancel annulee");
        SendStatus();
      }
    }
  }

  // ------------------------------------------------ mode modele IA
  void LoadModel() {
#if AR6_HAVE_DNN
    if (mlOn_) return;
    try {
      net_ = cv::dnn::readNetFromONNX(modelPath_);
      net_.setPreferableBackend(cv::dnn::DNN_BACKEND_OPENCV);
      net_.setPreferableTarget(cv::dnn::DNN_TARGET_CPU);
      // essai a blanc : verifie la taille de la sortie avant de s'engager
      cv::Mat z(224, 224, CV_8UC1, cv::Scalar(0));
      net_.setInput(cv::dnn::blobFromImage(z, 1.0 / 255.0, cv::Size(224, 224), cv::Scalar(), false, false, CV_32F));
      cv::Mat o = net_.forward();
      if (o.total() < (size_t)mouth::kShapes) throw std::runtime_error("le modele ne sort que " + std::to_string(o.total()) + " valeurs (45 attendues)");
      mlOn_ = true;
      for (auto& f : mlF_) f.Reset();
      log_("[bouche] modele IA charge : " + modelPath_);
    } catch (const std::exception& e) {
      mlWanted_ = false;
      net_ = cv::dnn::Net();
      log_(std::string("[bouche] modele IA inutilisable (") + e.what() + ") : detection classique");
    }
#endif
  }

  void ReleaseModel() {
#if AR6_HAVE_DNN
    if (!mlOn_) return;
    mlOn_ = false;   // d'abord : le thread de calcul est le seul qui utilise le reseau, et c'est celui-ci
    net_ = cv::dnn::Net();
#endif
  }

  void ProcessMlFrame(const cv::Mat& frame, double t) {
#if AR6_HAVE_DNN
    cv::Rect roi((int)(tun_.roiX * frame.cols), (int)(tun_.roiY * frame.rows), (int)(tun_.roiW * frame.cols), (int)(tun_.roiH * frame.rows));
    roi &= cv::Rect(0, 0, frame.cols, frame.rows);
    if (roi.width < 8 || roi.height < 8) roi = cv::Rect(0, 0, frame.cols, frame.rows);
    cv::Mat img = frame(roi), g;
    if (img.channels() == 3) cv::cvtColor(img, g, cv::COLOR_BGR2GRAY);
    else if (img.channels() == 4) cv::cvtColor(img, g, cv::COLOR_BGRA2GRAY);
    else g = img;
    if (tun_.rotate == 90) cv::rotate(g, g, cv::ROTATE_90_CLOCKWISE);
    else if (tun_.rotate == 180) cv::rotate(g, g, cv::ROTATE_180);
    else if (tun_.rotate == 270) cv::rotate(g, g, cv::ROTATE_90_COUNTERCLOCKWISE);
    if (tun_.flip) cv::flip(g, g, 1);
    cv::Mat in224;
    cv::resize(g, in224, cv::Size(224, 224), 0, 0, cv::INTER_AREA);
    net_.setInput(cv::dnn::blobFromImage(in224, 1.0 / 255.0, cv::Size(224, 224), cv::Scalar(), false, false, CV_32F));
    const cv::Mat o = net_.forward();
    if (o.total() < (size_t)mouth::kShapes || o.type() != CV_32F) return;
    const float* raw = o.ptr<float>(0);
    frames_++;
    lastSeen_ = t;   // le modele donne toujours une sortie : « vu » = camera qui tourne
    float v[mouth::kShapes];
    for (int i = 0; i < mouth::kShapes; i++) v[i] = std::min(1.f, std::max(0.f, (float)mlF_[i].Filter(raw[i], t)));
    {
      std::lock_guard<std::mutex> l(calMu_);
      if ((calPhase_ == 1 || calPhase_ == 5) && t >= calFrom_ && t <= calTo_) mlSamples_.emplace_back(v, v + mouth::kShapes);
    }
    float out[mouth::kShapes];
    mouth::MlCal c;
    { std::lock_guard<std::mutex> l(cm_); c = mlCal_; }
    mouth::MlApply(c, v, out);
    {
      std::lock_guard<std::mutex> l(m_);
      std::memcpy(mlOut_, out, sizeof(out));
      lastOut_.valid = true;
      lastOut_.jawOpen = out[4];
    }
    if (NowS() - previewReq_ < 1.5) {
      std::lock_guard<std::mutex> l(pm_);
      in224.copyTo(prevGray_);
      std::memcpy(prevShapes_, out, sizeof(out));
    }
    PublishMl(out);
#else
    (void)frame; (void)t;
#endif
  }

  void PublishMl(const float* shapes) {
    uint8_t flags = mouth::kValid;
    { std::lock_guard<std::mutex> l(cm_); if (mlCal_.hasBase) flags |= mouth::kCalibrated; }
    if (calPhase_ != 0) flags |= mouth::kCalibrating;
    using namespace std::chrono;
    uint8_t buf[mouth::kPacket2Size];
    mouth::Encode2(flags, (uint16_t)(seq_++), (uint32_t)duration_cast<microseconds>(steady_clock::now().time_since_epoch()).count(), shapes, buf);
    out_.Send(buf, mouth::kPacket2Size);
  }

  void Process(const cv::Mat& gray, double t) {
    const Detection d = Detect(gray, tun_);
    frames_++;
    if (d.f.found) lastSeen_ = t;
    {
      std::lock_guard<std::mutex> l(calMu_);
      if (calPhase_ != 0 && t >= calFrom_ && t <= calTo_) calSamples_.push_back(d.f);
    }
    mouth::Out o = mouth::Map(GetCal(), d.f);
    if (o.valid) {
      o.jawOpen = (float)fx_.Filter(o.jawOpen, t);
      o.wide = (float)fw_.Filter(o.wide, t);
      o.side = (float)fs_.Filter(o.side, t);
      o.vert = (float)fv_.Filter(o.vert, t);
    }
    {
      std::lock_guard<std::mutex> l(m_);
      lastOut_ = o;
      lastFeat_ = d.f;
    }
    if (NowS() - previewReq_ < 1.5) {
      std::lock_guard<std::mutex> l(pm_);
      gray.copyTo(prevGray_);
      prevDet_ = d;
    }
    Publish();
  }

  void Publish() {
    mouth::Packet p;
    mouth::Out o;
    mouth::Feature f;
    { std::lock_guard<std::mutex> l(m_); o = lastOut_; f = lastFeat_; }
    if (o.valid) p.flags |= mouth::kValid;
    if (GetCal().Valid()) p.flags |= mouth::kCalibrated;
    if (calPhase_ != 0) p.flags |= mouth::kCalibrating;
    p.seq = (uint16_t)(seq_++);
    p.jawOpen = o.jawOpen; p.wide = o.wide; p.side = o.side; p.vert = o.vert;
    p.rawArea = (float)f.area; p.rawWidth = (float)f.width;
    using namespace std::chrono;
    p.micros = (uint32_t)duration_cast<microseconds>(steady_clock::now().time_since_epoch()).count();
    uint8_t buf[mouth::kPacketSize];
    mouth::Encode(p, buf);
    out_.Send(buf, mouth::kPacketSize);
  }

  // ------------------------------------------------ étalonnage sauvegardé
  std::string CalPath() const { return opt_.dataDir + "\\snepeye_mouth_cal.txt"; }

  void LoadCalibration() {
    std::ifstream f(CalPath());
    std::string line;
    mouth::Cal c;
    mouth::MlCal mc;
    while (std::getline(f, line)) {
      if (line.size() > 3 && line[0] == 'M' && line[1] == 'B' && line[2] == ' ') { mc.hasBase = mouth::FloatsFromString(line.substr(3), mc.base, mouth::kShapes); continue; }
      if (line.size() > 3 && line[0] == 'M' && line[1] == 'R' && line[2] == ' ') { mc.hasRange = mouth::FloatsFromString(line.substr(3), mc.maxv, mouth::kShapes); continue; }
      if (line.size() < 3 || line[1] != ' ') continue;
      mouth::Feature ft;
      if (!mouth::FeatureFromString(line.substr(2), &ft)) continue;
      if (line[0] == 'N') { c.neutral = ft; c.hasNeutral = true; }
      else if (line[0] == 'O') { c.open = ft; c.hasOpen = true; }
      else if (line[0] == 'W') { c.wide = ft; c.hasWide = true; }
      else if (line[0] == 'S') { c.narrow = ft; c.hasNarrow = true; }
    }
    { std::lock_guard<std::mutex> l(cm_); cal_ = c; mlCal_ = mc; }
    if (c.Valid() || mc.hasBase) log_("[bouche] etalonnage precedent recharge");
  }

  void SaveCalibration() {
    std::ofstream f(CalPath());
    if (!f) { log_("[bouche] impossible d'ecrire " + CalPath()); return; }
    const mouth::Cal c = GetCal();
    { std::lock_guard<std::mutex> l(cm_);
      if (mlCal_.hasBase) f << "MB " << mouth::FloatsToString(mlCal_.base, mouth::kShapes) << "\n";
      if (mlCal_.hasRange) f << "MR " << mouth::FloatsToString(mlCal_.maxv, mouth::kShapes) << "\n"; }
    if (c.hasNeutral) f << "N " << mouth::FeatureToString(c.neutral) << "\n";
    if (c.hasOpen) f << "O " << mouth::FeatureToString(c.open) << "\n";
    if (c.hasWide) f << "W " << mouth::FeatureToString(c.wide) << "\n";
    if (c.hasNarrow) f << "S " << mouth::FeatureToString(c.narrow) << "\n";
  }

  // ------------------------------------------------ évènements et commandes
  void Event(const std::string& s) { ev_.Send(reinterpret_cast<const uint8_t*>(s.data()), (int)s.size()); }

  mouth::Cal GetCal() { std::lock_guard<std::mutex> l(cm_); return cal_; }

  void SendStatus() {
    const mouth::Cal c = GetCal();
    char b[320];
    mouth::MlCal mc;
    { std::lock_guard<std::mutex> l(cm_); mc = mlCal_; }
    const bool ml = mlWanted_.load();   // « modele IA » = fichier present et module IA disponible (la charge a lieu a l'ouverture de la camera)
    std::snprintf(b, sizeof(b), "STATUS on=%d cam=%d fps=%.0f see=%d neutral=%d open=%d wide=%d narrow=%d cal=%d ml=%d mlbase=%d mlrange=%d", enabled_ ? 1 : 0, camState_.load(), fps_,
                  enabled_ && NowS() - lastSeen_.load() < 0.5 ? 1 : 0, ml ? (mc.hasBase ? 1 : 0) : (c.hasNeutral ? 1 : 0), c.hasOpen ? 1 : 0, c.hasWide ? 1 : 0,
                  c.hasNarrow ? 1 : 0, ml ? (mc.hasBase ? 1 : 0) : (c.Valid() ? 1 : 0), ml ? 1 : 0, mc.hasBase ? 1 : 0, mc.hasRange ? 1 : 0);
    Event(b);
    if (faceWanted_) {
      bool sess;
      { std::lock_guard<std::mutex> l(fmu_); sess = fses_.Active(); }
      std::snprintf(b, sizeof(b), "FSTATUS face=%d session=%d", FaceReady() ? 1 : 0, sess ? 1 : 0);
      Event(b);
    }
  }

  void SetEnabled(bool on) {
    if (on == enabled_) return;
    enabled_ = on;
    { std::lock_guard<std::mutex> l(cvMu_); }
    cv_.notify_all();
    if (!on) {
      { std::lock_guard<std::mutex> l(pm_); prevGray_.release(); prevFace_.release(); }
      std::lock_guard<std::mutex> lf(fmu_);
      fses_.Cancel();
    }
    log_(on ? "[bouche] demarrage de la camera" : "[bouche] arret de la camera demande");
  }

  // Une expression : on mesure pendant 1,5 s (après 1 s pour se mettre en position), puis on garde la médiane.
  void BeginPhase(int phase) {
    SetEnabled(true);
    std::lock_guard<std::mutex> l(calMu_);
    calSamples_.clear();
    mlSamples_.clear();
    calPhase_ = phase;
    const double now = NowS();
    if (camState_ == 1) {
      calFrom_ = now + 1.0;
      calTo_ = calFrom_ + (phase == 5 ? 8.0 : 1.5);
    } else {   // la camera s'ouvre encore : la mesure commence 1 s apres son ouverture (voir Worker) ; delai maxi 10 s
      calFrom_ = now + 1e9;
      calTo_ = now + 10.0;
    }
  }

  void FinishPhase() {
    std::vector<mouth::Feature> s;
    std::vector<std::vector<float>> ms;
    int phase;
    {
      std::lock_guard<std::mutex> l(calMu_);
      s.swap(calSamples_);
      ms.swap(mlSamples_);
      phase = calPhase_;
      calPhase_ = 0;
    }
    if ((phase == 1 && mlWanted_) || phase == 5) {   // modele IA : neutre = moyenne au repos ; expressions = maximum de chaque parametre
      if (ms.size() < 5) {
        Event(std::string("MCAL_DONE ") + std::to_string(phase) + " fail pas assez d'images (camera ouverte ? modele charge ?)");
        log_("[bouche] etalonnage echoue : pas assez d'images");
        return;
      }
      {
        std::lock_guard<std::mutex> l(cm_);
        if (phase == 1) { mouth::MlPercentile(ms, 0.5, mlCal_.base); mlCal_.hasBase = true; }
        else { mouth::MlPercentile(ms, 0.92, mlCal_.maxv); mlCal_.hasRange = true; }
      }
      for (auto& f : mlF_) f.Reset();
      SaveCalibration();
      Event(std::string("MCAL_DONE ") + std::to_string(phase) + " ok");
      log_(phase == 1 ? "[bouche] etalonnage 'neutre' enregistre (modele IA)" : "[bouche] etalonnage 'expressions' enregistre (modele IA)");
      SendStatus();
      return;
    }
    static const char* names[] = {"", "neutre", "grande ouverture", "large", "serree"};
    if (s.size() < 5) {
      Event(std::string("MCAL_DONE ") + std::to_string(phase) + " fail pas assez d'images (camera ouverte ?)");
      log_(std::string("[bouche] etalonnage '") + names[phase] + "' echoue : pas assez d'images");
      return;
    }
    const mouth::Feature m = mouth::MedianFeature(s);
    if (phase == 2 && !m.found) {
      Event("MCAL_DONE 2 fail aucune cavite vue bouche ouverte (lumiere ? zone ?)");
      log_("[bouche] bouche grande ouverte : aucune cavite detectee");
      return;
    }
    bool complete;
    {
      std::lock_guard<std::mutex> l(cm_);
      if (phase == 1) { cal_.neutral = m; cal_.hasNeutral = true; }
      else if (phase == 2) { cal_.open = m; cal_.hasOpen = true; }
      else if (phase == 3) { cal_.wide = m; cal_.hasWide = true; }
      else if (phase == 4) { cal_.narrow = m; cal_.hasNarrow = true; }
      complete = cal_.Valid();
    }
    fx_.Reset(); fw_.Reset(); fs_.Reset(); fv_.Reset();
    SaveCalibration();
    Event(std::string("MCAL_DONE ") + std::to_string(phase) + " ok");
    log_(std::string("[bouche] etalonnage '") + names[phase] + "' enregistre" + (complete ? " (etalonnage complet : neutre + grande ouverture)" : ""));
    SendStatus();
  }

  void Handle(const std::string& line) {
    const std::vector<std::string> w = eye::SplitWords(line);
    if (w.empty()) return;
    const std::string& c = w[0];
    if (c == "PING") Event("PONG");
    else if (c == "MOUTH" && w.size() >= 2) { SetEnabled(w[1] != "0"); SendStatus(); }
    else if (c == "MCAL" && w.size() >= 2) {
      const std::string& p = w[1];
      int ph = p == "neutral" ? 1 : p == "open" ? 2 : p == "wide" ? 3 : p == "narrow" ? 4 : p == "range" ? 5 : 0;
      if (mlWanted_ && (ph == 2 || ph == 3 || ph == 4)) ph = 5;   // modele IA : une seule serie d'expressions libres
      if (ph == 5 && !mlWanted_) { log_("[bouche] 'range' n'existe qu'avec le modele IA"); ph = 0; }
      if (ph == 5) { BeginPhase(5); log_("[bouche] etalonnage : dans 1 s, fais toutes les expressions (bouche grande ouverte, sourire, moue, langue, joues...) pendant 8 s"); }
      else if (ph) { BeginPhase(ph); log_(mlWanted_ ? "[bouche] etalonnage : visage neutre dans 1 s, tiens-le 1,5 s" : "[bouche] etalonnage : prends l'expression dans 1 s et garde-la 1,5 s"); }
    } else if (c == "FACE_SESSION" && w.size() >= 2) {
      if (!faceWanted_) { log_("[bouche] la seance d'apprentissage du visage est desactivee (modele Babble present, ou face=off dans snepeye_mouth.txt)"); return; }
      if (w[1] == "0") {
        std::lock_guard<std::mutex> l(fmu_);
        fses_.Cancel();
      } else {
        SetEnabled(true);
        { std::lock_guard<std::mutex> l(fmu_); fses_.StartFull(NowS()); }
        log_("[bouche] seance d'apprentissage : environ 2 minutes 40 ; mets le casque, la premiere consigne arrive dans 10 s");
      }
    } else if (c == "FNEUTRAL") {
      if (!faceWanted_) return;
      SetEnabled(true);
      { std::lock_guard<std::mutex> l(fmu_); fses_.StartNeutral(NowS()); }
      log_("[bouche] visage neutre : detends-toi, bouche fermee, pendant 2 s");
    } else if (c == "FACE_CLEAR") {
      { std::lock_guard<std::mutex> l(fmu_); fses_.Cancel(); fmodel_ = facemodel::Model(); fex_ = facefeat::Extractor(); }
      std::remove(FacePath().c_str());
      for (auto& f : faceF_) f.Reset();
      log_("[bouche] modele de visage efface");
      SendStatus();
    } else if (c == "MCAL_CLEAR") {
      { std::lock_guard<std::mutex> l(cm_); cal_ = mouth::Cal(); mlCal_ = mouth::MlCal(); }
      for (auto& f : mlF_) f.Reset();
      std::remove(CalPath().c_str());
      log_("[bouche] etalonnage efface");
      SendStatus();
    }
  }

  void CmdLoop() {
    SOCKET s = socket(AF_INET, SOCK_DGRAM, IPPROTO_UDP);
    if (s == INVALID_SOCKET) { log_("[bouche] UDP 9887 indisponible"); return; }
    sockaddr_in a{};
    a.sin_family = AF_INET;
    a.sin_port = htons((u_short)kPortCmd);
    inet_pton(AF_INET, "127.0.0.1", &a.sin_addr);
    if (bind(s, reinterpret_cast<sockaddr*>(&a), sizeof(a)) != 0) {
      log_("[bouche] port UDP 9887 deja utilise : commandes du mouth tracking indisponibles");
      closesocket(s);
      return;
    }
    DWORD to = 50;
    setsockopt(s, SOL_SOCKET, SO_RCVTIMEO, reinterpret_cast<const char*>(&to), sizeof(to));
    double lastStatus = 0, lastFpsT = NowS();
    char buf[512];
    while (!stop_) {
      const int n = recvfrom(s, buf, sizeof(buf) - 1, 0, nullptr, nullptr);
      if (n > 0) {
        buf[n] = 0;
        std::string all(buf, n);
        size_t p = 0;
        while (p <= all.size()) {
          size_t q = all.find('\n', p);
          if (q == std::string::npos) q = all.size();
          const std::string line = Trim(all.substr(p, q - p));
          if (!line.empty()) Handle(line);
          p = q + 1;
        }
      }
      const double now = NowS();
      bool done = false;
      {
        std::lock_guard<std::mutex> l(calMu_);
        done = calPhase_ != 0 && now > calTo_;
      }
      if (done) FinishPhase();
      if (faceWanted_) FaceTick();
      if (now - lastFpsT >= 1.0) {
        const long f = frames_.load();
        fps_ = (f - fpsPrev_) / (now - lastFpsT);
        fpsPrev_ = f;
        lastFpsT = now;
      }
      if (now - lastStatus >= 1.0) { lastStatus = now; SendStatus(); }
    }
    closesocket(s);
  }

  Options opt_;
  LogFn log_;
  Tunables tun_;
  cv::VideoCapture cap_;
  std::thread worker_, cmdTh_;
  std::atomic<bool> stop_{false}, enabled_{false};
  std::mutex cvMu_;
  std::condition_variable cv_;
  UdpSender out_, ev_;
  std::atomic<unsigned> seq_{0};
  std::atomic<int> camState_{0};
  std::atomic<long> frames_{0};
  std::atomic<double> lastSeen_{0}, previewReq_{0};
  double fps_ = 0;
  long fpsPrev_ = 0;
  std::mutex cm_;
  mouth::Cal cal_;   // protégé par cm_
  eye::OneEuro fx_, fw_, fs_, fv_;
  // mode modele IA
  std::string modelPath_;
  std::atomic<bool> mlWanted_{false};   // fichier .onnx present (et module IA compile)
  std::atomic<bool> mlOn_{false};       // reseau charge (touche seulement par le thread de calcul)
#if AR6_HAVE_DNN
  cv::dnn::Net net_;
#endif
  eye::OneEuro mlF_[mouth::kShapes];
  // suivi du visage appris (seance guidee)
  std::atomic<bool> faceWanted_{false};
  std::mutex fmu_;                      // protege fex_, fmodel_, fses_
  facefeat::Extractor fex_;
  facemodel::Model fmodel_;
  facesession::Session fses_;
  eye::OneEuro faceF_[mouth::kAll];
  float prevAll_[mouth::kAll] = {};     // protege par pm_
  cv::Mat prevFace_;                    // protege par pm_
  std::string sessText_;                // protege par pm_
  mouth::MlCal mlCal_;                  // protege par cm_
  float mlOut_[mouth::kShapes] = {};    // protege par m_
  float prevShapes_[mouth::kShapes] = {};   // protege par pm_
  std::vector<std::vector<float>> mlSamples_;   // protege par calMu_
  // dernière mesure (protégée par m_)
  std::mutex m_;
  mouth::Out lastOut_;
  mouth::Feature lastFeat_;
  // aperçu (protégé par pm_)
  std::mutex pm_;
  cv::Mat prevGray_;
  Detection prevDet_;
  // étalonnage en cours (protégé par calMu_)
  std::mutex calMu_;
  std::atomic<int> calPhase_{0};
  double calFrom_ = 0, calTo_ = 0;
  std::vector<mouth::Feature> calSamples_;
};

std::unique_ptr<Tracker> g_tracker;

}  // namespace

void Start(const Options& o, LogFn log) {
  if (g_tracker) return;
  g_tracker.reset(new Tracker(o, log));
  if (!g_tracker->Begin()) { g_tracker->End(); g_tracker.reset(); }
}

void Stop() {
  if (!g_tracker) return;
  g_tracker->End();
  g_tracker.reset();
}

bool Running() { return g_tracker != nullptr; }

bool GetPreview(cv::Mat* out) { return g_tracker && g_tracker->Preview(out); }

}  // namespace ar6mouth
