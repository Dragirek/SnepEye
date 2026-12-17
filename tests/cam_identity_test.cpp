// g++ -O2 -std=c++17 -Isrc tests/cam_identity_test.cpp
#include <cstdio>
#include "cam_identity.h"

static int fails = 0;
#define CHECK(c) do { if (!(c)) { std::printf("ECHEC ligne %d : %s\n", __LINE__, #c); fails++; } } while (0)

int main() {
  const std::string a = "\\\\?\\usb#vid_0c45&pid_6366&mi_00#6&1a2b3c4d&0&0000#{e5323777-f976-4f5b-9b55-b94699c46e44}\\global";
  const std::string b = "\\\\?\\usb#vid_0c45&pid_6366&mi_00#6&9f8e7d6c&0&0000#{e5323777-f976-4f5b-9b55-b94699c46e44}";
  const std::string c = "\\\\?\\USB#VID_1BCF&PID_2C99&MI_00#7&AAAA1111&0&0000#{e5323777-f976-4f5b-9b55-b94699c46e44}";
  std::vector<std::string> now = {camid::Normalize(a), camid::Normalize(b), camid::Normalize(c)};
  CHECK(now[0].find("{") == std::string::npos && now[2].find("VID") == std::string::npos);
  // meme liste dans un autre ordre (reconnexion) : on retrouve la bonne camera
  std::vector<std::string> later = {now[2], now[1], now[0]};
  bool f = false;
  CHECK(camid::Resolve(later, b, 1, &f) == 1 && f);
  CHECK(camid::Resolve(later, a, 0, &f) == 2 && f);
  CHECK(camid::Resolve(later, c, 2, &f) == 0 && f);
  // camera debranchee : pas trouvee, on rend l'ancien numero
  std::vector<std::string> gone = {now[0], now[2]};
  CHECK(camid::Resolve(gone, b, 1, &f) == 1 && !f);
  // ancienne configuration sans identite
  CHECK(camid::Resolve(gone, "", 3, &f) == 3 && f);
  // l'identifiant DirectShow (suffixe different) designe la meme camera
  CHECK(camid::Resolve(now, a.substr(0, a.find("#{")) + "#{65e8773d-8f56-11d0-a3b9-00a0c9223196}\\global", 9, &f) == 0 && f);
  CHECK(camid::Tag(now[0]) == "0c45:6366 #3c4d");
  CHECK(camid::Tag(now[1]) == "0c45:6366 #7d6c");
  CHECK(camid::Tag("") == "");
  if (!fails) std::printf("cam_identity_test : OK\n");
  return fails;
}
