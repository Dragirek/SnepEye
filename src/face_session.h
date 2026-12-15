#pragma once
// Seance guidee : le programme demande une expression apres l'autre (voix + journal), mesure le visage (face_feat.h) pendant que tu la tiens,
// puis apprend le modele (face_model.h). Aucune donnee externe : la seance se refait en ~2,5 minutes quand le casque change de tete,
// quand une barbe pousse, etc. Sans OpenCV : testable sous Linux avec une horloge simulee.
#include <algorithm>
#include <cstdint>
#include <string>
#include <utility>
#include <vector>

#include "face_feat.h"
#include "face_model.h"
#include "mouth_math.h"

namespace facesession {

struct PromptDef {
  const char* text;    // affiche dans l'application / le journal
  const char* speak;   // dit a voix haute (court)
  std::vector<std::pair<const char*, float>> targets;   // parametres (noms de mouth::AllName) mis a la valeur ; tout le reste = 0
};

// « gauche » / « droite » = ton cote gauche / droit.
inline const std::vector<PromptDef>& Prompts() {
  static const std::vector<PromptDef> p = {
      {"Visage neutre, detendu, bouche fermee", "Visage neutre", {}},
      {"Ouvre grand la bouche", "Bouche grande ouverte", {{"jawOpen", 1}}},
      {"Ouvre la bouche a moitie", "Bouche a moitie ouverte", {{"jawOpen", 0.5f}}},
      {"Avance la machoire", "Machoire en avant", {{"jawForward", 1}}},
      {"Machoire vers la gauche", "Machoire a gauche", {{"jawLeft", 1}}},
      {"Machoire vers la droite", "Machoire a droite", {{"jawRight", 1}}},
      {"Grand sourire, dents visibles", "Grand sourire avec les dents",
       {{"mouthSmileLeft", 1}, {"mouthSmileRight", 1}, {"mouthStretchLeft", 0.5f}, {"mouthStretchRight", 0.5f}, {"cheekRaiseLeft", 0.7f},
        {"cheekRaiseRight", 0.7f}, {"teethUpper", 1}, {"teethLower", 0.6f}}},
      {"Sourire du cote gauche seulement", "Sourire a gauche", {{"mouthSmileLeft", 1}, {"cheekRaiseLeft", 0.7f}}},
      {"Sourire du cote droit seulement", "Sourire a droite", {{"mouthSmileRight", 1}, {"cheekRaiseRight", 0.7f}}},
      {"Sourire bouche fermee, fossettes", "Sourire bouche fermee",
       {{"mouthSmileLeft", 0.6f}, {"mouthSmileRight", 0.6f}, {"mouthDimpleLeft", 1}, {"mouthDimpleRight", 1}, {"mouthClose", 1}}},
      {"Bisou : levres en avant", "Bisou", {{"mouthPucker", 1}}},
      {"Fais un O : bouche ronde", "Bouche en O", {{"mouthFunnel", 1}, {"jawOpen", 0.3f}}},
      {"Serre les levres l'une contre l'autre", "Levres serrees", {{"mouthPressLeft", 1}, {"mouthPressRight", 1}, {"mouthClose", 1}}},
      {"Visage neutre", "Visage neutre", {}},
      {"Coins de la bouche vers le bas, tristesse", "Tristesse", {{"mouthFrownLeft", 1}, {"mouthFrownRight", 1}}},
      {"Gonfle les deux joues", "Joues gonflees", {{"cheekPuffLeft", 1}, {"cheekPuffRight", 1}}},
      {"Aspire les joues vers l'interieur", "Joues aspirees", {{"cheekSuckLeft", 1}, {"cheekSuckRight", 1}}},
      {"Gonfle seulement la joue gauche", "Joue gauche gonflee", {{"cheekPuffLeft", 1}}},
      {"Gonfle seulement la joue droite", "Joue droite gonflee", {{"cheekPuffRight", 1}}},
      {"Releve la levre du haut", "Levre du haut relevee", {{"mouthUpperUpLeft", 1}, {"mouthUpperUpRight", 1}, {"teethUpper", 1}}},
      {"Abaisse la levre du bas", "Levre du bas abaissee", {{"mouthLowerDownLeft", 1}, {"mouthLowerDownRight", 1}, {"teethLower", 1}}},
      {"Rentre les deux levres a l'interieur", "Levres rentrees", {{"mouthRollUpper", 1}, {"mouthRollLower", 1}}},
      {"Pousse la levre du bas vers le haut, moue boudeuse", "Moue boudeuse", {{"mouthShrugLower", 1}}},
      {"Releve la levre du haut, degout", "Degout", {{"mouthShrugUpper", 1}, {"noseSneerLeft", 0.6f}, {"noseSneerRight", 0.6f}}},
      {"Deplace la bouche vers la gauche", "Bouche a gauche", {{"mouthLeft", 1}}},
      {"Deplace la bouche vers la droite", "Bouche a droite", {{"mouthRight", 1}}},
      {"Visage neutre", "Visage neutre", {}},
      {"Tire la langue tout droit", "Langue sortie", {{"tongueOut", 1}, {"jawOpen", 0.3f}}},
      {"Langue vers le haut, bouche ouverte", "Langue en haut", {{"tongueUp", 1}, {"jawOpen", 0.5f}}},
      {"Langue vers le bas, bouche ouverte", "Langue en bas", {{"tongueDown", 1}, {"jawOpen", 0.5f}}},
      {"Langue sortie vers la gauche", "Langue a gauche", {{"tongueOut", 0.5f}, {"tongueLeft", 1}, {"jawOpen", 0.3f}}},
      {"Langue sortie vers la droite", "Langue a droite", {{"tongueOut", 0.5f}, {"tongueRight", 1}, {"jawOpen", 0.3f}}},
      {"Langue roulee en U", "Langue roulee", {{"tongueRoll", 1}, {"tongueOut", 0.7f}, {"jawOpen", 0.3f}}},
      {"Langue large, plate et molle", "Langue plate", {{"tongueFlat", 1}, {"tongueOut", 0.5f}, {"jawOpen", 0.4f}}},
      {"Langue pliee vers le bas", "Langue pliee en bas", {{"tongueBendDown", 1}, {"tongueOut", 0.6f}, {"jawOpen", 0.4f}}},
      {"Pointe de la langue recourbee vers le haut", "Langue recourbee", {{"tongueCurlUp", 1}, {"jawOpen", 0.5f}}},
      {"Langue pointue et serree", "Langue pointue", {{"tongueSquish", 1}, {"tongueOut", 0.6f}, {"jawOpen", 0.3f}}},
      {"Langue tordue vers la gauche", "Langue tordue a gauche", {{"tongueTwistLeft", 1}, {"tongueOut", 0.6f}, {"jawOpen", 0.3f}}},
      {"Langue tordue vers la droite", "Langue tordue a droite", {{"tongueTwistRight", 1}, {"tongueOut", 0.6f}, {"jawOpen", 0.3f}}},
      {"Visage neutre", "Visage neutre", {}},
      {"Fronce le nez", "Nez fronce", {{"noseSneerLeft", 1}, {"noseSneerRight", 1}, {"noseWrinkle", 1}}},
      {"Dilate la narine gauche", "Narine gauche", {{"nostrilFlareLeft", 1}}},
      {"Dilate la narine droite", "Narine droite", {{"nostrilFlareRight", 1}}},
      {"Dilate les deux narines, inspire fort", "Les deux narines", {{"nostrilFlareLeft", 1}, {"nostrilFlareRight", 1}}},
      {"Montre les dents du haut", "Dents du haut", {{"teethUpper", 1}, {"mouthUpperUpLeft", 0.6f}, {"mouthUpperUpRight", 0.6f}}},
      {"Montre les dents du bas", "Dents du bas", {{"teethLower", 1}, {"mouthLowerDownLeft", 0.6f}, {"mouthLowerDownRight", 0.6f}}},
      {"Mords ta levre du bas", "Mords la levre du bas", {{"lipBiteLower", 1}, {"teethUpper", 0.8f}}},
      {"Mords ta levre du haut", "Mords la levre du haut", {{"lipBiteUpper", 1}, {"teethLower", 0.8f}}},
      {"Visage neutre, detendu", "Visage neutre, termine", {}},
  };
  return p;
}

enum EventKind { kPrompt = 1, kHold = 2, kDone = 3, kFail = 4, kNeutralDone = 5, kCancelled = 6 };
struct Event {
  int kind = 0, index = 0, total = 0;
  std::string text, speak;
};

constexpr double kLeadIn = 10.0, kPrep = 1.6, kHoldSec = 1.6, kSettle = 0.3;

class Session {
 public:
  bool Active() const { return mode_ != 0; }
  bool Capturing() const { return mode_ != 0 && phase_ == 1; }
  int Index() const { return idx_; }
  int Total() const { return mode_ == 1 ? (int)Prompts().size() : 1; }
  int Samples() const { return (int)X_.size(); }

  // Seance complete : apprend un nouveau modele.
  void StartFull(double now, double leadIn = kLeadIn) {
    Reset();
    mode_ = 1;
    BeginPrompt(now, leadIn);
    pending_.push_back(MakePromptEvent(true));
  }
  // Neutre seulement : refait l'image de reference (casque repose) sans toucher aux poids du modele.
  void StartNeutral(double now) {
    Reset();
    mode_ = 2;
    BeginPrompt(now, 1.0);
    Event e;
    e.kind = kPrompt; e.index = 0; e.total = 1; e.text = "Visage neutre, detendu, bouche fermee"; e.speak = "Visage neutre";
    pending_.push_back(e);
  }
  void Cancel() {
    if (mode_ == 0) return;
    Reset();
    Event e; e.kind = kCancelled;
    pending_.push_back(e);
  }

  // Une image d'analyse (kPix octets). Rien n'est fait hors des fenetres de mesure.
  void OnFrame(double now, const uint8_t* img, const facefeat::Extractor& ex) {
    if (mode_ == 0 || phase_ != 1 || now < phaseStart_ + kSettle) return;
    ++frameNo_;
    if (frameNo_ % 2) return;                       // une image sur deux (60 i/s -> ~30 exemples/s)
    if (idx_ == 0) {                                // premier « neutre » : la reference n'existe pas encore
      if (neutralFrames_.size() < 40) neutralFrames_.emplace_back(img, img + facefeat::kPix);
      return;
    }
    if (!ex.HasRef() || perPrompt_ >= 70) return;
    std::vector<float> f(facefeat::kN);
    ex.Extract(img, f.data());
    X_.push_back(std::move(f));
    Y_.push_back(Target(idx_));
    perPrompt_++;
  }

  // Avance dans le temps ; renvoie les evenements (prompt, bip, fin). Peut apprendre le modele (quelques centaines de ms).
  std::vector<Event> Step(double now, facefeat::Extractor& ex, facemodel::Model* model) {
    std::vector<Event> out;
    out.swap(pending_);
    while (mode_ != 0) {
      const double dur = phase_ == 0 ? prepDur_ : kHoldSec;
      if (now < phaseStart_ + dur) break;
      if (phase_ == 0) {
        phase_ = 1;
        phaseStart_ += dur;
        frameNo_ = 0;
        perPrompt_ = 0;
        Event e; e.kind = kHold; e.index = idx_;
        out.push_back(e);
        continue;
      }
      // fin de la mesure de ce prompt
      const double endAt = phaseStart_ + dur;
      if (idx_ == 0 && !FinishNeutral(ex, model, &out)) return out;
      if (mode_ == 2) {
        out.push_back(NeutralDoneEvent(ex, model));
        Reset();
        return out;
      }
      idx_++;
      if (idx_ >= (int)Prompts().size()) {
        Finalize(ex, model, &out);
        return out;
      }
      phase_ = 0;
      phaseStart_ = endAt;
      prepDur_ = kPrep;
      out.push_back(MakePromptEvent(false));
    }
    return out;
  }

 private:
  void Reset() {
    mode_ = 0; idx_ = 0; phase_ = 0; frameNo_ = 0; perPrompt_ = 0;
    X_.clear(); Y_.clear(); neutralFrames_.clear(); pending_.clear();
  }
  void BeginPrompt(double now, double prep) { idx_ = 0; phase_ = 0; phaseStart_ = now; prepDur_ = prep; frameNo_ = 0; perPrompt_ = 0; }

  Event MakePromptEvent(bool first) const {
    Event e;
    const PromptDef& p = Prompts()[idx_];
    e.kind = kPrompt; e.index = idx_; e.total = (int)Prompts().size(); e.text = p.text; e.speak = p.speak;
    if (first) e.speak = std::string("La seance commence dans dix secondes. ") + p.speak;
    return e;
  }

  std::vector<float> Target(int i) const {
    std::vector<float> y(mouth::kAll, 0.f);
    for (const auto& t : Prompts()[i].targets) {
      const int k = mouth::FindShape(t.first);
      if (k >= 0) y[k] = t.second;
    }
    return y;
  }

  // Reference = moyenne des images du premier neutre ; ces images deviennent les premiers exemples « tout a zero ».
  bool FinishNeutral(facefeat::Extractor& ex, facemodel::Model* model, std::vector<Event>* out) {
    if (neutralFrames_.size() < 5 || !ex.SetRef(neutralFrames_)) {
      Event e; e.kind = kFail; e.text = "pas assez d'images du visage neutre (camera ouverte ?)";
      out->push_back(e);
      Reset();
      return false;
    }
    if (model && model->valid) model->ref = ex.Ref();
    if (mode_ == 1) {
      for (const auto& f : neutralFrames_) {
        std::vector<float> v(facefeat::kN);
        ex.Extract(f.data(), v.data());
        X_.push_back(std::move(v));
        Y_.push_back(Target(0));
      }
    }
    neutralFrames_.clear();
    return true;
  }

  Event NeutralDoneEvent(facefeat::Extractor& ex, facemodel::Model* model) {
    Event e;
    e.kind = kNeutralDone;
    e.text = (model && model->valid) ? "visage neutre refait (le modele appris est conserve)" : "visage neutre enregistre (pas encore de modele : lance la seance complete)";
    (void)ex;
    return e;
  }

  void Finalize(facefeat::Extractor& ex, facemodel::Model* model, std::vector<Event>* out) {
    Event e;
    std::vector<double> r2;
    facemodel::Model m;
    if (X_.size() < 50 || !m.Train(X_, Y_, 0.3, &r2)) {
      e.kind = kFail;
      e.text = "apprentissage impossible (" + std::to_string(X_.size()) + " exemples) : la camera a-t-elle bien tourne pendant toute la seance ?";
    } else {
      m.ref = ex.Ref();
      int n = 0;
      double sum = 0;
      std::vector<std::pair<double, int>> weak;
      for (int o = 0; o < mouth::kAll; o++) {
        if (!m.active[o]) continue;
        n++;
        sum += r2[o];
        if (r2[o] < 0.6) weak.push_back({r2[o], o});
      }
      std::sort(weak.begin(), weak.end());
      char b[96];
      std::snprintf(b, sizeof(b), "%d parametres appris, qualite moyenne %.2f", n, n ? sum / n : 0.0);
      e.kind = kDone;
      e.text = b;
      if (!weak.empty()) {
        e.text += " ; peu fiables :";
        for (size_t i = 0; i < weak.size() && i < 6; i++) e.text += std::string(i ? ", " : " ") + mouth::AllName(weak[i].second);
      }
      if (model) *model = m;
    }
    out->push_back(e);
    Reset();
  }

  int mode_ = 0;                 // 0 = inactif, 1 = seance complete, 2 = neutre seulement
  int idx_ = 0, phase_ = 0;      // prompt en cours ; 0 = preparation, 1 = mesure
  double phaseStart_ = 0, prepDur_ = kPrep;
  long frameNo_ = 0;
  int perPrompt_ = 0;
  std::vector<std::vector<float>> X_, Y_;
  std::vector<std::vector<uint8_t>> neutralFrames_;
  std::vector<Event> pending_;
};

}  // namespace facesession
