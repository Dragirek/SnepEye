#pragma once
// Ouverture robuste d'une camera d'oeil ou de bouche (eye_tracker.cpp, mouth_tracker.cpp).
// Une camera bon marche (ex. GC0308 : 640x480 YUY2 a 30 i/s) n'annonce pas toujours le mode demande par defaut (MJPG, petite taille, 120 i/s) :
// l'ouverture reussit mais aucune image n'arrive. On essaie donc plusieurs modes, du plus ambitieux au plus courant, et chaque essai rate
// est ecrit dans le journal : on voit ce que la camera a refuse et ce qu'elle a finalement donne.
#include <chrono>
#include <cstdio>
#include <functional>
#include <mutex>
#include <string>
#include <thread>
#include <vector>

#include <opencv2/core.hpp>
#include <opencv2/videoio.hpp>

namespace camopen {

// Sens de la camera (camera montee a l'envers ou de cote) : 0 = normal, 1 = tournee de 180, 2 = 90 a droite (horaire), 3 = 90 a gauche,
// 4 = miroir gauche <-> droite, 5 = miroir haut <-> bas. Applique a l'image avant toute analyse (l'apercu montre donc l'image corrigee).
inline void Orient(cv::Mat& m, int o) {
  if (o <= 0 || o > 5 || m.empty()) return;
  cv::Mat t;
  if (o == 1) cv::rotate(m, t, cv::ROTATE_180);
  else if (o == 2) cv::rotate(m, t, cv::ROTATE_90_CLOCKWISE);
  else if (o == 3) cv::rotate(m, t, cv::ROTATE_90_COUNTERCLOCKWISE);
  else if (o == 4) cv::flip(m, t, 1);
  else cv::flip(m, t, 0);
  m = t;
}

struct Attempt {
  std::string fourcc;   // "mjpg" | "yuy2" | "none" (ne rien imposer)
  int w, h, fps;        // 0 = ne rien imposer
};

inline std::string FourccName(double v) {
  const unsigned c = (unsigned)(long long)v;
  char s[5];
  for (int i = 0; i < 4; i++) {
    const char ch = (char)((c >> (8 * i)) & 0xFF);
    s[i] = (ch >= 32 && ch < 127) ? ch : '?';
  }
  s[4] = 0;
  return std::string(s);
}

inline std::string Describe(const Attempt& a) {
  std::string s = a.fourcc == "mjpg" ? "MJPG" : (a.fourcc == "yuy2" ? "YUY2" : "format par defaut");
  if (a.w > 0 && a.h > 0) s += " " + std::to_string(a.w) + "x" + std::to_string(a.h);
  if (a.fps > 0) s += " @" + std::to_string(a.fps);
  return s;
}

// Ouvre la camera `index` et attend de vraies images. `pref` : "auto" | "mjpg" | "yuy2" | "none" (reglage fourcc). (w, h, fps) : le mode voulu en premier.
// `verbose` : ecrire les essais rates (faux pour les tentatives suivantes, afin de ne pas remplir le journal toutes les 3 s).
// `got` (facultatif) recoit ce que la camera donne vraiment. Vrai si des images arrivent.
inline std::mutex& OpenGate() { static std::mutex m; return m; }

inline bool OpenBest(cv::VideoCapture& cap, int index, int api, const std::string& pref, int w, int h, int fps,
                     const std::function<void(const std::string&)>& log, const std::string& who, bool verbose, std::string* got) {
  std::vector<Attempt> list;
  list.push_back({pref == "auto" ? std::string("mjpg") : pref, w, h, fps});
  list.push_back({"none", w, h, 0});
  list.push_back({"yuy2", w, h, 0});
  list.push_back({"none", 640, 480, 0});
  list.push_back({"yuy2", 640, 480, 0});
  list.push_back({"none", 0, 0, 0});
  for (size_t i = 0; i < list.size(); i++) {
    const Attempt& a = list[i];
    bool dup = false;                                     // meme demande qu'un essai deja fait : inutile de la refaire
    for (size_t j = 0; j < i; j++)
      if (list[j].fourcc == a.fourcc && list[j].w == a.w && list[j].h == a.h && list[j].fps == a.fps) dup = true;
    if (dup) continue;
    cap.release();
    // Les cameras d'oeil et de bouche s'ouvrent en meme temps sur des fils differents : sur un hub USB partage, plusieurs negociations de bande
    // passante simultanees peuvent faire decrocher une camera (deconnexion / reconnexion). On ouvre donc une camera a la fois, avec une courte pause.
    bool opened = false;
    {
      std::lock_guard<std::mutex> openGate(OpenGate());
      opened = cap.open(index, api);
      if (opened) std::this_thread::sleep_for(std::chrono::milliseconds(150));
    }
    if (!opened) {
      if (verbose) log(who + " : impossible d'ouvrir la camera (deja utilisee par une autre application ? verifie aussi le pilote : MSMF ou DirectShow)");
      return false;
    }
    if (a.fourcc == "mjpg") cap.set(cv::CAP_PROP_FOURCC, cv::VideoWriter::fourcc('M', 'J', 'P', 'G'));
    else if (a.fourcc == "yuy2") cap.set(cv::CAP_PROP_FOURCC, cv::VideoWriter::fourcc('Y', 'U', 'Y', '2'));
    if (a.w > 0 && a.h > 0) {
      cap.set(cv::CAP_PROP_FRAME_WIDTH, a.w);
      cap.set(cv::CAP_PROP_FRAME_HEIGHT, a.h);
    }
    if (a.fps > 0) cap.set(cv::CAP_PROP_FPS, a.fps);
    cv::Mat f;
    bool ok = false;
    const int reads = i == 0 ? 8 : 5;
    for (int k = 0; k < reads && !ok; k++) ok = cap.read(f) && !f.empty();
    if (ok) {
      char buf[96];
      std::snprintf(buf, sizeof(buf), "%dx%d, %s, %.0f i/s annonces", (int)cap.get(cv::CAP_PROP_FRAME_WIDTH), (int)cap.get(cv::CAP_PROP_FRAME_HEIGHT),
                    FourccName(cap.get(cv::CAP_PROP_FOURCC)).c_str(), cap.get(cv::CAP_PROP_FPS));
      if (got) *got = buf;
      if (i > 0 && verbose) log(who + " : le mode demande ne donne pas d'image, repli sur : " + Describe(a));
      return true;
    }
    if (verbose) log(who + " : essai " + Describe(a) + " : aucune image");
  }
  cap.release();
  return false;
}

}  // namespace camopen
