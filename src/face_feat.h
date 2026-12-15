#pragma once
// Mesures du visage (camera de bouche) SANS modele pre-entraine : tout est relatif a une image « visage neutre » de reference.
// Le mouvement de chaque petite zone (mâchoire, levres, joues, nez, narines...) est mesure par recherche de bloc contre la reference,
// plus des profils de zones sombres (cavite de la bouche) et claires (dents, langue). Comme tout est exprime en difference avec le visage
// neutre de la personne qui porte le casque, la meme mesure sert pour n'importe quel visage (barbe, moustache, autre personne) :
// il suffit de refaire le « neutre » (ou la seance complete, face_session.h) quand le casque change de tete.
// Sans OpenCV (images grises 8 bits en tampon) : testable sous Linux (tests/face_feat_test.cpp).
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

namespace facefeat {

constexpr int kW = 120, kH = 96;               // image d'analyse (la zone de la bouche, reduite par l'appelant)
constexpr int kPix = kW * kH;
constexpr int kCell = 12;                      // cote d'une cellule de mouvement
constexpr int kGX = kW / kCell, kGY = kH / kCell;   // 10 x 8 cellules
constexpr int kCells = kGX * kGY;
constexpr int kSearch = 6;                     // deplacement maxi recherche (pixels de l'image d'analyse)
constexpr int kBin = 8;                        // largeur d'un « bin » des profils
constexpr int kColBins = kW / kBin, kRowBins = kH / kBin;
constexpr int kProfile = 2 * (kColBins + kRowBins);   // sombre + clair
constexpr int kPer = 5;                        // mesures par cellule : dx, dy, luminosite, dx et dy filtres (mediane des cellules voisines)
constexpr int kN = kCells * kPer + kProfile + 3;  // nombre de mesures par image

inline void Blur3(const uint8_t* in, uint8_t* out) {
  for (int y = 0; y < kH; y++) {
    const int y0 = std::max(0, y - 1), y1 = std::min(kH - 1, y + 1);
    for (int x = 0; x < kW; x++) {
      const int x0 = std::max(0, x - 1), x1 = std::min(kW - 1, x + 1);
      int s = 0;
      for (int yy = y0; yy <= y1; yy++)
        for (int xx = x0; xx <= x1; xx++) s += in[yy * kW + xx];
      const int n = (y1 - y0 + 1) * (x1 - x0 + 1);
      out[y * kW + x] = (uint8_t)((s + n / 2) / n);
    }
  }
}

inline int Percentile(const uint8_t* img, double q) {
  int hist[256] = {0};
  for (int i = 0; i < kPix; i++) hist[img[i]]++;
  const int target = (int)(q * kPix);
  int acc = 0;
  for (int v = 0; v < 256; v++) { acc += hist[v]; if (acc >= target) return v; }
  return 255;
}

class Extractor {
 public:
  bool HasRef() const { return hasRef_; }
  const std::vector<uint8_t>& Ref() const { return refRaw_; }   // image de reference (non floutee), pour la sauvegarde

  // Reference = moyenne de plusieurs images du visage neutre.
  bool SetRef(const std::vector<std::vector<uint8_t>>& frames) {
    if (frames.empty()) return false;
    std::vector<int> acc(kPix, 0);
    int n = 0;
    for (const auto& f : frames) {
      if ((int)f.size() != kPix) continue;
      for (int i = 0; i < kPix; i++) acc[i] += f[i];
      n++;
    }
    if (n == 0) return false;
    std::vector<uint8_t> avg(kPix);
    for (int i = 0; i < kPix; i++) avg[i] = (uint8_t)((acc[i] + n / 2) / n);
    return SetRefImage(avg);
  }

  bool SetRefImage(const std::vector<uint8_t>& img) {
    if ((int)img.size() != kPix) return false;
    refRaw_ = img;
    ref_.assign(kPix, 0);
    Blur3(img.data(), ref_.data());
    for (int c = 0; c < kCells; c++) {
      const int x0 = (c % kGX) * kCell, y0 = (c / kGX) * kCell;
      int s = 0;
      for (int y = 0; y < kCell; y++) for (int x = 0; x < kCell; x++) s += ref_[(y0 + y) * kW + x0 + x];
      const double mean = (double)s / (kCell * kCell);
      double dev = 0;
      for (int y = 0; y < kCell; y++) for (int x = 0; x < kCell; x++) dev += std::fabs(ref_[(y0 + y) * kW + x0 + x] - mean);
      refMean_[c] = (float)mean;
      refTex_[c] = (float)(dev / (kCell * kCell));
    }
    const int p75 = Percentile(ref_.data(), 0.75), p90 = Percentile(ref_.data(), 0.90);
    thrDark_ = std::max(6.0f, 0.45f * p75);
    thrBright_ = std::max(thrDark_ + 20.0f, 1.15f * p90);
    long total = 0;
    for (int i = 0; i < kPix; i++) total += ref_[i];
    refGlobal_ = (float)total / kPix;
    hasRef_ = true;
    return true;
  }

  // out : kN mesures. Par cellule (kPer) : dx, dy (pixels, sous-pixel, nuls sans texture), variation de luminosite, dx et dy filtres ; puis les profils
  // sombre / clair (colonnes puis lignes), puis part de pixels sombres, part de pixels clairs, variation de luminosite globale.
  void Extract(const uint8_t* img, float* out) const {
    std::vector<uint8_t> cur(kPix);
    Blur3(img, cur.data());
    for (int c = 0; c < kCells; c++) {
      const int x0 = (c % kGX) * kCell, y0 = (c / kGX) * kCell;
      float* o = out + c * kPer;
      int s = 0;
      for (int y = 0; y < kCell; y++) for (int x = 0; x < kCell; x++) s += cur[(y0 + y) * kW + x0 + x];
      o[2] = ((float)s / (kCell * kCell) - refMean_[c]) / (refMean_[c] + 10.0f);
      const double conf = std::min(1.0, refTex_[c] / 4.0);
      o[3] = o[4] = 0;
      if (conf < 0.05) { o[0] = o[1] = 0; continue; }
      double bdx = 0, bdy = 0;
      Match(cur.data(), c, x0, y0, &bdx, &bdy);
      o[0] = (float)(bdx * conf);
      o[1] = (float)(bdy * conf);
    }
    MedianFilter(out);
    // profils de zones sombres et claires (seuils fixes tires de la reference neutre : la difference est ce qui compte)
    float* p = out + kCells * kPer;
    float* dc = p;
    float* dr = dc + kColBins;
    float* bc = dr + kRowBins;
    float* br = bc + kColBins;
    for (int i = 0; i < kProfile; i++) p[i] = 0;
    long dark = 0, bright = 0, total = 0;
    for (int y = 0; y < kH; y++) {
      for (int x = 0; x < kW; x++) {
        const int v = cur[y * kW + x];
        total += v;
        if (v < thrDark_) { dc[x / kBin] += 1; dr[y / kBin] += 1; dark++; }
        else if (v > thrBright_) { bc[x / kBin] += 1; br[y / kBin] += 1; bright++; }
      }
    }
    for (int i = 0; i < kColBins; i++) { dc[i] /= (float)(kBin * kH); bc[i] /= (float)(kBin * kH); }
    for (int i = 0; i < kRowBins; i++) { dr[i] /= (float)(kBin * kW); br[i] /= (float)(kBin * kW); }
    float* g = out + kCells * kPer + kProfile;
    g[0] = (float)dark / kPix;
    g[1] = (float)bright / kPix;
    g[2] = ((float)total / kPix - refGlobal_) / (refGlobal_ + 10.0f);
  }

 private:
  // Cout zero-moyenne (insensible a un changement d'eclairage) du bloc de reference de la cellule c place en (x0+dx, y0+dy) dans l'image courante.
  double Cost(const uint8_t* cur, int c, int x0, int y0, int dx, int dy) const {
    const int bx = x0 + dx, by = y0 + dy;
    if (bx < 0 || by < 0 || bx + kCell > kW || by + kCell > kH) return 1e30;
    int d[kCell * kCell];
    int sum = 0, k = 0;
    for (int y = 0; y < kCell; y++)
      for (int x = 0; x < kCell; x++) {
        const int v = cur[(by + y) * kW + bx + x] - ref_[(y0 + y) * kW + x0 + x];
        d[k++] = v;
        sum += v;
      }
    const double mean = (double)sum / (kCell * kCell);
    double cost = 0;
    for (int i = 0; i < kCell * kCell; i++) cost += std::fabs(d[i] - mean);
    (void)c;
    // niveaux de gris d'ecart moyen par pixel + leger rappel vers le deplacement nul : une zone qui ressemble a plusieurs endroits (rayure, bord)
    // garde le plus petit deplacement plausible au lieu d'un deplacement aberrant
    return cost / (kCell * kCell) + 0.03 * (std::abs(dx) + std::abs(dy));
  }

  void Match(const uint8_t* cur, int c, int x0, int y0, double* dx, double* dy) const {
    double best = 1e31;
    int mx = 0, my = 0;
    for (int j = -kSearch; j <= kSearch; j += 2)
      for (int i = -kSearch; i <= kSearch; i += 2) {
        const double v = Cost(cur, c, x0, y0, i, j);
        // a cout egal on prefere le plus petit deplacement (zones plates : pas de mouvement invente)
        if (v < best - 1e-9 || (std::fabs(v - best) <= 1e-9 && std::abs(i) + std::abs(j) < std::abs(mx) + std::abs(my))) { best = v; mx = i; my = j; }
      }
    const int cx = mx, cy = my;
    for (int j = -1; j <= 1; j++)
      for (int i = -1; i <= 1; i++) {
        if (!i && !j) continue;
        const int ix = cx + i, iy = cy + j;
        if (std::abs(ix) > kSearch || std::abs(iy) > kSearch) continue;
        const double v = Cost(cur, c, x0, y0, ix, iy);
        if (v < best - 1e-9) { best = v; mx = ix; my = iy; }
      }
    // sous-pixel : parabole sur chaque axe
    auto sub = [&](double cm, double c0, double cp) {
      if (cm > 1e29 || cp > 1e29) return 0.0;
      const double den = cm - 2 * c0 + cp;
      if (den <= 1e-9) return 0.0;
      return std::max(-0.5, std::min(0.5, 0.5 * (cm - cp) / den));
    };
    const double c0 = Cost(cur, c, x0, y0, mx, my);
    *dx = mx + sub(Cost(cur, c, x0, y0, mx - 1, my), c0, Cost(cur, c, x0, y0, mx + 1, my));
    *dy = my + sub(Cost(cur, c, x0, y0, mx, my - 1), c0, Cost(cur, c, x0, y0, mx, my + 1));
  }

  // Mediane 3x3 composante par composante du champ de deplacement : elimine les cellules ambigues isolees (bords, rayures) sans effacer un vrai mouvement
  // de plusieurs cellules voisines.
  static void MedianFilter(float* out) {
    float dx[kCells], dy[kCells];
    for (int c = 0; c < kCells; c++) { dx[c] = out[c * kPer]; dy[c] = out[c * kPer + 1]; }
    for (int gy = 0; gy < kGY; gy++)
      for (int gx = 0; gx < kGX; gx++) {
        float a[9], b[9];
        int n = 0;
        for (int j = -1; j <= 1; j++)
          for (int i = -1; i <= 1; i++) {
            const int x = gx + i, y = gy + j;
            if (x < 0 || y < 0 || x >= kGX || y >= kGY) continue;
            a[n] = dx[y * kGX + x];
            b[n] = dy[y * kGX + x];
            n++;
          }
        std::nth_element(a, a + n / 2, a + n);
        std::nth_element(b, b + n / 2, b + n);
        out[(gy * kGX + gx) * kPer + 3] = a[n / 2];
        out[(gy * kGX + gx) * kPer + 4] = b[n / 2];
      }
  }

  bool hasRef_ = false;
  std::vector<uint8_t> refRaw_, ref_;
  float refMean_[kCells] = {}, refTex_[kCells] = {};
  float thrDark_ = 20, thrBright_ = 200, refGlobal_ = 100;
};

}  // namespace facefeat
