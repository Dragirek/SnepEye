// Allume la radio Bluetooth de Windows si elle est coupée (interrupteur « Bluetooth » des réglages rapides). Sans cela, la recherche de la télécommande
// échoue avec « Le périphérique n'est pas prêt à être utilisé ». Fichier isolé (C++/WinRT) : inclus par ble_remote.cpp et ble_hub.cpp, après les en-têtes winrt/base.h.
#pragma once
#include <functional>
#include <string>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Devices.Radios.h>

namespace ar6ble {

// Retourne vrai si une radio Bluetooth est (ou vient d'être mise) allumée, ou si on ne peut pas savoir (on laisse alors le scan essayer).
// `said` : n'écrit le message qu'une fois par appel de l'appelant qui le garde.
inline bool EnsureBluetoothOn(const std::function<void(const std::string&)>& log, bool& said) {
  namespace wr = winrt::Windows::Devices::Radios;
  try {
    const wr::RadioAccessStatus acc = wr::Radio::RequestAccessAsync().get();
    if (acc != wr::RadioAccessStatus::Allowed) {
      if (!said) { log("[ble] Windows refuse l'acces a la radio Bluetooth : active le Bluetooth toi-meme (reglages rapides de Windows)"); said = true; }
      return true;
    }
    bool any = false, on = false;
    for (auto const& r : wr::Radio::GetRadiosAsync().get()) {
      if (r.Kind() != wr::RadioKind::Bluetooth) continue;
      any = true;
      if (r.State() == wr::RadioState::On) { on = true; continue; }
      if (r.SetStateAsync(wr::RadioState::On).get() == wr::RadioAccessStatus::Allowed) {
        on = true;
        log("[ble] le Bluetooth de Windows etait coupe : je l'ai allume");
      } else if (!said) {
        log("[ble] le Bluetooth de Windows est coupe et Windows refuse que je l'allume : active-le toi-meme (reglages rapides de Windows)");
        said = true;
      }
    }
    if (!any && !said) { log("[ble] aucun adaptateur Bluetooth trouve (branche-le, installe son pilote)"); said = true; }
    return on || !any;
  } catch (winrt::hresult_error const& e) {
    if (!said) { log("[ble] etat de la radio Bluetooth illisible : " + winrt::to_string(e.message())); said = true; }
    return true;
  }
}

}  // namespace ar6ble
