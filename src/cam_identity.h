#pragma once
// Identite stable d'une camera. Windows numerote les cameras dans l'ordre de l'enumeration, et cet ordre CHANGE quand un peripherique USB se
// reconnecte (hub, cable, reinitialisation) : un numero enregistre dans la configuration peut alors designer une autre camera.
// On enregistre donc aussi le « lien symbolique » Media Foundation de la camera (vid/pid, interface, identifiant d'instance : il depend du
// port USB), et on retrouve le numero actuel au moment d'ouvrir. Pur C++ (testable sous Linux : tests/cam_identity_test.cpp).
#include <cctype>
#include <string>
#include <vector>

namespace camid {

// Minuscules, sans le suffixe « #{guid d'interface} » (qui change selon l'API : Media Foundation / DirectShow).
inline std::string Normalize(std::string s) {
  for (char& c : s) c = (char)std::tolower((unsigned char)c);
  const size_t k = s.find("#{");
  if (k != std::string::npos) s.erase(k);
  while (!s.empty() && (s.back() == '\r' || s.back() == '\n' || s.back() == ' ')) s.pop_back();
  return s;
}

// Retrouve le numero actuel de la camera d'identite `wanted` dans la liste `ids` (deja normalisee).
// found = faux : la camera n'est pas branchee en ce moment (on rend alors `saved`). wanted vide (ancienne configuration) : on garde `saved`.
inline int Resolve(const std::vector<std::string>& ids, const std::string& wanted, int saved, bool* found) {
  if (found) *found = true;
  const std::string w = Normalize(wanted);
  if (w.empty()) return saved;
  for (size_t i = 0; i < ids.size(); i++)
    if (ids[i] == w) return (int)i;
  if (found) *found = false;
  return saved;
}

// Petite etiquette lisible pour distinguer des cameras de meme nom : « 0c45:6366 #a1b2 » (vid:pid et fin de l'identifiant d'instance).
inline std::string Tag(const std::string& id) {
  std::string vid, pid;
  size_t p = id.find("vid_");
  if (p != std::string::npos && p + 8 <= id.size()) vid = id.substr(p + 4, 4);
  p = id.find("pid_");
  if (p != std::string::npos && p + 8 <= id.size()) pid = id.substr(p + 4, 4);
  std::string inst;
  const size_t a = id.find('#');
  const size_t b = a == std::string::npos ? a : id.find('#', a + 1);
  const size_t c = b == std::string::npos ? b : id.find('#', b + 1);
  if (b != std::string::npos) inst = id.substr(b + 1, c == std::string::npos ? std::string::npos : c - b - 1);   // ex. 6&1a2b3c4d&0&0000
  std::string hash;
  const size_t q = inst.find('&');
  if (q != std::string::npos) {
    const size_t r = inst.find('&', q + 1);
    const std::string h = inst.substr(q + 1, r == std::string::npos ? std::string::npos : r - q - 1);
    hash = h.size() > 4 ? h.substr(h.size() - 4) : h;
  }
  std::string out = vid.empty() ? "" : vid + ":" + pid;
  if (!hash.empty()) out += (out.empty() ? "#" : " #") + hash;
  return out;
}

}  // namespace camid
