// Test de face_feat.h / face_model.h / face_session.h (sans OpenCV) : g++ -O2 -std=c++17 -Isrc tests/face_feat_test.cpp
#include <cmath>
#include <cstdio>
#include <random>
#include "face_session.h"
using namespace facefeat;
static int fails = 0;
#define CHECK(c) do { if (!(c)) { std::printf("ECHEC ligne %d : %s\n", __LINE__, #c); fails++; } } while (0)

// Image de base : texture douce deterministe (somme de sinus + grain), façon peau infrarouge avec une zone sombre (bouche).
static std::vector<double> Base() {
  std::mt19937 rng(7);
  std::uniform_real_distribution<double> u(0, 6.28318), f(0.05, 0.35);
  struct W { double fx, fy, ph, a; };
  std::vector<W> w;
  for (int i = 0; i < 40; i++) w.push_back({f(rng), f(rng), u(rng), 10.0 / (1 + i * 0.1)});
  std::vector<double> img(kPix);
  for (int y = 0; y < kH; y++)
    for (int x = 0; x < kW; x++) {
      double v = 120;
      for (const auto& k : w) v += k.a * std::sin(k.fx * x + k.fy * y + k.ph);
      const double dx = (x - 60) / 18.0, dy = (y - 56) / 6.0;
      v -= 70 * std::exp(-(dx * dx + dy * dy));   // fente de la bouche
      img[y * kW + x] = v;
    }
  return img;
}
static double Sample(const std::vector<double>& img, double x, double y) {
  x = std::max(0.0, std::min(kW - 1.001, x));
  y = std::max(0.0, std::min(kH - 1.001, y));
  const int x0 = (int)x, y0 = (int)y;
  const double fx = x - x0, fy = y - y0;
  return (1 - fy) * ((1 - fx) * img[y0 * kW + x0] + fx * img[y0 * kW + x0 + 1]) + fy * ((1 - fx) * img[(y0 + 1) * kW + x0] + fx * img[(y0 + 1) * kW + x0 + 1]);
}
static std::vector<uint8_t> Quant(const std::vector<double>& img, std::mt19937* rng = nullptr) {
  std::normal_distribution<double> n(0, 1.2);
  std::vector<uint8_t> o(kPix);
  for (int i = 0; i < kPix; i++) o[i] = (uint8_t)std::max(0.0, std::min(255.0, img[i] + (rng ? n(*rng) : 0.0)));
  return o;
}

// Champ de deformation par parametre : bosses douces de deplacement (comme une levre qui bouge), deterministes.
struct Field { double cx, cy, sx, sy, ax, ay; };
static std::vector<std::vector<Field>> Fields() {
  std::mt19937 rng(11);
  std::uniform_real_distribution<double> px(15, 105), py(20, 90), s(8, 16), a(-3.5, 3.5);
  std::vector<std::vector<Field>> f(mouth::kAll);
  for (int k = 0; k < mouth::kAll; k++)
    for (int j = 0; j < 3; j++) f[k].push_back({px(rng), py(rng), s(rng), s(rng), a(rng), a(rng)});
  return f;
}
static std::vector<uint8_t> Render(const std::vector<double>& base, const std::vector<std::vector<Field>>& F, const std::vector<float>& t, std::mt19937* rng) {
  std::vector<double> out(kPix);
  for (int y = 0; y < kH; y++)
    for (int x = 0; x < kW; x++) {
      double dx = 0, dy = 0;
      for (int k = 0; k < mouth::kAll; k++) {
        if (t[k] == 0) continue;
        for (const auto& g : F[k]) {
          const double e = std::exp(-((x - g.cx) * (x - g.cx) / (2 * g.sx * g.sx) + (y - g.cy) * (y - g.cy) / (2 * g.sy * g.sy)));
          dx += t[k] * g.ax * e;
          dy += t[k] * g.ay * e;
        }
      }
      out[y * kW + x] = Sample(base, x - dx, y - dy);
    }
  return Quant(out, rng);
}

int main() {
  const std::vector<double> base = Base();
  std::mt19937 rng(3);

  // 1. un decalage d'ensemble de (+2, +1) pixels est retrouve par toutes les cellules texturees
  {
    std::vector<double> sh(kPix);
    for (int y = 0; y < kH; y++) for (int x = 0; x < kW; x++) sh[y * kW + x] = Sample(base, x - 2.0, y - 1.0);
    Extractor ex;
    CHECK(ex.SetRef(std::vector<std::vector<uint8_t>>{Quant(base)}));
    std::vector<float> f(kN);
    ex.Extract(Quant(sh).data(), f.data());
    int good = 0, tot = 0;
    for (int gy = 1; gy < kGY - 1; gy++)
      for (int gx = 1; gx < kGX - 1; gx++) {
        const float dx = f[(gy * kGX + gx) * kPer + 3], dy = f[(gy * kGX + gx) * kPer + 4];
        tot++;
        if (std::fabs(dx - 2.0) < 0.5 && std::fabs(dy - 1.0) < 0.5) good++;
      }
    std::printf("decalage retrouve : %d / %d cellules\n", good, tot);
    CHECK(good >= tot * 8 / 10);
    // image identique : aucun mouvement
    ex.Extract(Quant(base).data(), f.data());
    double m = 0;
    for (int c = 0; c < kCells; c++) m = std::max(m, (double)std::fabs(f[c * kPer]) + std::fabs(f[c * kPer + 1]));
    CHECK(m < 0.3);
  }

  // 2. modele : lecture / ecriture texte
  {
    facemodel::Model m;
    std::vector<std::vector<float>> X, Y;
    std::mt19937 r(5);
    std::normal_distribution<float> n(0, 1);
    for (int k = 0; k < 200; k++) {
      std::vector<float> x(10);
      for (auto& v : x) v = n(r);
      X.push_back(x);
      Y.push_back({x[0] > 0 ? 1.f : 0.f, 0.f});
    }
    std::vector<double> r2;
    CHECK(m.Train(X, Y, 0.1, &r2));
    CHECK(m.active[0] && !m.active[1]);
    m.ref.assign(kPix, 77);
    facemodel::Model m2;
    CHECK(m2.Parse(m.Serialize(), 10, 2));
    float a[2], b[2];
    m.Predict(X[3].data(), a);
    m2.Predict(X[3].data(), b);
    CHECK(std::fabs(a[0] - b[0]) < 1e-3 && b[1] == 0 && m2.ref.size() == (size_t)kPix);
    CHECK(!m2.Parse("FACEMODEL 1 11 2\n", 10, 2));
  }

  // 3. chaine complete : seance simulee (horloge fictive) -> modele -> prediction sur des expressions inedites
  {
    const auto F = Fields();
    Extractor ex;
    facemodel::Model model;
    facesession::Session s;
    double now = 100;
    s.StartFull(now);
    int prompts = 0, holds = 0;
    bool done = false;
    std::string report;
    std::vector<float> cur(mouth::kAll, 0.f);
    int guard = 0;
    while (!done && guard++ < 100000) {
      now += 1.0 / 30;
      for (auto& e : s.Step(now, ex, &model)) {
        if (e.kind == facesession::kPrompt) {
          prompts++;
          cur.assign(mouth::kAll, 0.f);
          for (const auto& t : facesession::Prompts()[e.index].targets) cur[mouth::FindShape(t.first)] = t.second;
        } else if (e.kind == facesession::kHold) {
          holds++;
        } else if (e.kind == facesession::kDone) { done = true; report = e.text; }
        else if (e.kind == facesession::kFail) { std::printf("echec : %s\n", e.text.c_str()); done = true; fails++; }
      }
      // l'utilisateur est neutre pendant la preparation, fait l'expression pendant la mesure
      std::vector<float> shown = s.Capturing() ? cur : std::vector<float>(mouth::kAll, 0.f);
      const auto img = Render(base, F, shown, &rng);
      s.OnFrame(now, img.data(), ex);
    }
    std::printf("seance : %d prompts, %d mesures, %s\n", prompts, holds, report.c_str());
    CHECK(done && model.valid);
    CHECK(prompts == (int)facesession::Prompts().size() && holds == prompts);
    CHECK(model.active[mouth::FindShape("jawOpen")] && model.active[mouth::FindShape("nostrilFlareLeft")] && model.active[mouth::FindShape("teethUpper")]);
    CHECK(model.active[mouth::FindShape("mouthDimpleLeft")]);   // appris (a un prompt)
    // expressions inedites : combinaisons de plusieurs parametres a des niveaux varies
    ex.SetRefImage(model.ref);
    double err = 0, var = 0;
    int cnt = 0;
    std::uniform_real_distribution<float> u(0, 1);
    const char* test[] = {"jawOpen", "mouthSmileLeft", "mouthSmileRight", "mouthPucker", "tongueOut", "cheekPuffLeft", "nostrilFlareLeft", "teethLower"};
    for (int it = 0; it < 60; it++) {
      std::vector<float> t(mouth::kAll, 0.f);
      for (const char* nm : test) if (u(rng) < 0.3f) t[mouth::FindShape(nm)] = u(rng);
      const auto img = Render(base, F, t, &rng);
      std::vector<float> f(kN), y(mouth::kAll);
      ex.Extract(img.data(), f.data());
      model.Predict(f.data(), y.data());
      for (const char* nm : test) {
        const int k = mouth::FindShape(nm);
        err += (y[k] - t[k]) * (y[k] - t[k]);
        var += (t[k] - 0.15) * (t[k] - 0.15);
        cnt++;
      }
    }
    std::printf("erreur sur expressions inedites : rmse %.3f (rmse d'une sortie constante : %.3f)\n", std::sqrt(err / cnt), std::sqrt(var / cnt));
    CHECK(std::sqrt(err / cnt) < 0.55 * std::sqrt(var / cnt));
  }

  // 4. « neutre seulement » : refait la reference sans toucher aux poids
  {
    const auto F = Fields();
    Extractor ex;
    facemodel::Model model;
    model.valid = true;
    model.nIn = kN; model.nOut = mouth::kAll;
    facesession::Session s;
    double now = 0;
    s.StartNeutral(now);
    bool done = false;
    for (int i = 0; i < 400 && !done; i++) {
      now += 1.0 / 30;
      for (auto& e : s.Step(now, ex, &model)) if (e.kind == facesession::kNeutralDone) done = true;
      s.OnFrame(now, Quant(base, &rng).data(), ex);
    }
    CHECK(done && ex.HasRef() && !s.Active());
  }
  std::printf(fails ? "ECHECS : %d\n" : "OK\n", fails);
  return fails ? 1 : 0;
}
