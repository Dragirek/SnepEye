#pragma once
// Modele lineaire (regression ridge) : mesures du visage (face_feat.h) -> parametres 0..1. Appris pendant la seance guidee (face_session.h)
// sur le visage de la personne qui porte le casque, sans aucun fichier externe. Sans OpenCV : testable sous Linux.
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstdio>
#include <cstdlib>
#include <sstream>
#include <string>
#include <vector>

#include "face_feat.h"

namespace facemodel {

struct Model {
  int nIn = 0, nOut = 0;
  std::vector<double> mu, sd;      // normalisation des mesures
  std::vector<double> w;           // nOut x nIn
  std::vector<double> b;           // nOut
  std::vector<uint8_t> active;     // parametre appris (au moins un exemple positif) ; les autres restent a 0
  std::vector<uint8_t> ref;        // image de reference (visage neutre) pour Extractor::SetRefImage
  bool valid = false;

  // x : nIn mesures -> y : nOut valeurs 0..1
  void Predict(const float* x, float* y) const {
    if (!valid) { for (int o = 0; o < nOut; o++) y[o] = 0; return; }
    std::vector<double> z(nIn);
    for (int i = 0; i < nIn; i++) z[i] = std::max(-6.0, std::min(6.0, (x[i] - mu[i]) / sd[i]));
    for (int o = 0; o < nOut; o++) {
      if (!active[o]) { y[o] = 0; continue; }
      double s = b[o];
      const double* wo = &w[(size_t)o * nIn];
      for (int i = 0; i < nIn; i++) s += wo[i] * z[i];
      y[o] = (float)std::max(0.0, std::min(1.0, s));
    }
  }

  // Apprentissage. X : exemples x nIn ; Y : exemples x nOut (cibles 0..1). lambda : regularisation (en part de la variance des mesures).
  // report : qualite par parametre (erreur quadratique moyenne sur les exemples d'apprentissage, comparee a celle de « toujours la moyenne »).
  bool Train(const std::vector<std::vector<float>>& X, const std::vector<std::vector<float>>& Y, double lambda, std::vector<double>* r2) {
    const int m = (int)X.size();
    if (m < 20 || Y.size() != X.size()) return false;
    nIn = (int)X[0].size();
    nOut = (int)Y[0].size();
    mu.assign(nIn, 0);
    sd.assign(nIn, 1);
    for (int i = 0; i < nIn; i++) {
      double s = 0;
      for (int k = 0; k < m; k++) s += X[k][i];
      mu[i] = s / m;
      double v = 0;
      for (int k = 0; k < m; k++) { const double d = X[k][i] - mu[i]; v += d * d; }
      sd[i] = std::sqrt(v / m) + 1e-4;
    }
    std::vector<double> Z((size_t)m * nIn);
    for (int k = 0; k < m; k++)
      for (int i = 0; i < nIn; i++) Z[(size_t)k * nIn + i] = (X[k][i] - mu[i]) / sd[i];
    // A = Z'Z / m + lambda I   (Cholesky)
    std::vector<double> A((size_t)nIn * nIn, 0.0);
    for (int k = 0; k < m; k++) {
      const double* zk = &Z[(size_t)k * nIn];
      for (int i = 0; i < nIn; i++) {
        const double zi = zk[i];
        double* ai = &A[(size_t)i * nIn];
        for (int j = 0; j <= i; j++) ai[j] += zi * zk[j];
      }
    }
    for (int i = 0; i < nIn; i++) {
      for (int j = 0; j <= i; j++) A[(size_t)i * nIn + j] /= m;
      A[(size_t)i * nIn + i] += lambda;
      for (int j = i + 1; j < nIn; j++) A[(size_t)i * nIn + j] = A[(size_t)j * nIn + i];
    }
    std::vector<double> L = A;
    if (!Cholesky(L, nIn)) return false;
    b.assign(nOut, 0);
    active.assign(nOut, 0);
    w.assign((size_t)nOut * nIn, 0.0);
    if (r2) r2->assign(nOut, 0.0);
    std::vector<double> rhs(nIn), sol(nIn);
    for (int o = 0; o < nOut; o++) {
      double mean = 0, mx = 0;
      for (int k = 0; k < m; k++) { mean += Y[k][o]; mx = std::max(mx, (double)Y[k][o]); }
      mean /= m;
      b[o] = mean;
      active[o] = mx >= 0.45 ? 1 : 0;
      if (!active[o]) continue;
      std::fill(rhs.begin(), rhs.end(), 0.0);
      for (int k = 0; k < m; k++) {
        const double yc = Y[k][o] - mean;
        const double* zk = &Z[(size_t)k * nIn];
        for (int i = 0; i < nIn; i++) rhs[i] += zk[i] * yc;
      }
      for (int i = 0; i < nIn; i++) rhs[i] /= m;
      Solve(L, nIn, rhs, sol);
      for (int i = 0; i < nIn; i++) w[(size_t)o * nIn + i] = sol[i];
      if (r2) {
        double sse = 0, sst = 0;
        for (int k = 0; k < m; k++) {
          double s = mean;
          const double* zk = &Z[(size_t)k * nIn];
          for (int i = 0; i < nIn; i++) s += sol[i] * zk[i];
          s = std::max(0.0, std::min(1.0, s));
          sse += (s - Y[k][o]) * (s - Y[k][o]);
          sst += (mean - Y[k][o]) * (mean - Y[k][o]);
        }
        (*r2)[o] = sst > 1e-9 ? 1.0 - sse / sst : 0.0;
      }
    }
    valid = true;
    return true;
  }

  // ------------------------------------------------ sauvegarde texte
  std::string Serialize() const {
    std::ostringstream s;
    s.precision(6);
    s << "FACEMODEL 1 " << nIn << " " << nOut << "\n";
    s << "REF";
    static const char* hx = "0123456789abcdef";
    std::string h;
    for (uint8_t v : ref) { h += hx[v >> 4]; h += hx[v & 15]; }
    s << " " << (h.empty() ? "-" : h) << "\n";
    s << "ACT";
    for (int o = 0; o < nOut; o++) s << " " << (int)active[o];
    s << "\nB";
    for (int o = 0; o < nOut; o++) s << " " << b[o];
    s << "\nMU";
    for (int i = 0; i < nIn; i++) s << " " << mu[i];
    s << "\nSD";
    for (int i = 0; i < nIn; i++) s << " " << sd[i];
    s << "\n";
    for (int o = 0; o < nOut; o++) {
      if (!active[o]) continue;
      s << "W " << o;
      for (int i = 0; i < nIn; i++) s << " " << w[(size_t)o * nIn + i];
      s << "\n";
    }
    return s.str();
  }

  bool Parse(const std::string& text, int expectIn, int expectOut) {
    std::istringstream in(text);
    std::string line;
    Model m;
    bool head = false;
    while (std::getline(in, line)) {
      std::istringstream ls(line);
      std::string k;
      ls >> k;
      if (k == "FACEMODEL") {
        int ver;
        if (!(ls >> ver >> m.nIn >> m.nOut) || ver != 1 || m.nIn != expectIn || m.nOut != expectOut) return false;
        m.mu.assign(m.nIn, 0); m.sd.assign(m.nIn, 1); m.w.assign((size_t)m.nOut * m.nIn, 0.0); m.b.assign(m.nOut, 0); m.active.assign(m.nOut, 0);
        head = true;
      } else if (!head) {
        return false;
      } else if (k == "REF") {
        std::string h;
        ls >> h;
        m.ref.clear();
        if (h != "-") {
          for (size_t i = 0; i + 1 < h.size(); i += 2) {
            auto hv = [](char c) { return c >= 'a' ? c - 'a' + 10 : c >= 'A' ? c - 'A' + 10 : c - '0'; };
            m.ref.push_back((uint8_t)(hv(h[i]) * 16 + hv(h[i + 1])));
          }
        }
      } else if (k == "ACT") {
        for (int o = 0; o < m.nOut; o++) { int v = 0; if (!(ls >> v)) return false; m.active[o] = v ? 1 : 0; }
      } else if (k == "B") {
        for (int o = 0; o < m.nOut; o++) if (!(ls >> m.b[o])) return false;
      } else if (k == "MU") {
        for (int i = 0; i < m.nIn; i++) if (!(ls >> m.mu[i])) return false;
      } else if (k == "SD") {
        for (int i = 0; i < m.nIn; i++) if (!(ls >> m.sd[i]) || m.sd[i] <= 0) return false;
      } else if (k == "W") {
        int o;
        if (!(ls >> o) || o < 0 || o >= m.nOut) return false;
        for (int i = 0; i < m.nIn; i++) if (!(ls >> m.w[(size_t)o * m.nIn + i])) return false;
      }
    }
    if (!head) return false;
    m.valid = true;
    *this = m;
    return true;
  }

 private:
  static bool Cholesky(std::vector<double>& a, int n) {   // a (symetrique definie positive) -> L triangulaire inferieure, en place
    for (int j = 0; j < n; j++) {
      double d = a[(size_t)j * n + j];
      for (int k = 0; k < j; k++) d -= a[(size_t)j * n + k] * a[(size_t)j * n + k];
      if (d <= 1e-12) return false;
      const double dj = std::sqrt(d);
      a[(size_t)j * n + j] = dj;
      for (int i = j + 1; i < n; i++) {
        double s = a[(size_t)i * n + j];
        for (int k = 0; k < j; k++) s -= a[(size_t)i * n + k] * a[(size_t)j * n + k];
        a[(size_t)i * n + j] = s / dj;
      }
    }
    return true;
  }
  static void Solve(const std::vector<double>& L, int n, const std::vector<double>& rhs, std::vector<double>& x) {
    std::vector<double> y(n);
    for (int i = 0; i < n; i++) {
      double s = rhs[i];
      for (int k = 0; k < i; k++) s -= L[(size_t)i * n + k] * y[k];
      y[i] = s / L[(size_t)i * n + i];
    }
    for (int i = n - 1; i >= 0; i--) {
      double s = y[i];
      for (int k = i + 1; k < n; k++) s -= L[(size_t)k * n + i] * x[k];
      x[i] = s / L[(size_t)i * n + i];
    }
  }
};

}  // namespace facemodel
