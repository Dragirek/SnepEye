// Pont BLE -> UDP (C++/WinRT). Fichier isolé : il n'inclut ni OpenCV ni le reste du programme.
#ifndef _SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS
#define _SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS 1   // cppwinrt en C++17 utilise <experimental/coroutine>
#endif
#include "udp_sender.h"   // Winsock d'abord, avant tout en-tête Windows
#include "ble_remote.h"

#include <atomic>
#include <chrono>
#include <cstdint>
#include <cstdio>
#include <cstring>
#include <memory>
#include <mutex>
#include <set>
#include <string>
#include <thread>

#include <winrt/base.h>
#include <winrt/Windows.Foundation.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.Devices.Bluetooth.h>
#include <winrt/Windows.Devices.Bluetooth.Advertisement.h>
#include <winrt/Windows.Devices.Bluetooth.GenericAttributeProfile.h>
#include "ble_radio.h"

namespace wb = winrt::Windows::Devices::Bluetooth;
namespace wa = winrt::Windows::Devices::Bluetooth::Advertisement;
namespace wg = winrt::Windows::Devices::Bluetooth::GenericAttributeProfile;
namespace ws = winrt::Windows::Storage::Streams;

namespace ar6ble {
namespace {

// Doivent être identiques à ceux du firmware snepeye_remote.ino
const winrt::guid kService{0xa6d0f001, 0x5a1e, 0x4c7b, {0x9d, 0x3e, 0x6f, 0x2a, 0x8c, 0x1b, 0x00, 0x01}};
const winrt::guid kChar{0xa6d0f001, 0x5a1e, 0x4c7b, {0x9d, 0x3e, 0x6f, 0x2a, 0x8c, 0x1b, 0x00, 0x02}};

std::atomic<bool> g_stop{false};
std::thread g_thread;

using Clock = std::chrono::steady_clock;
int64_t NowMs() { return std::chrono::duration_cast<std::chrono::milliseconds>(Clock::now().time_since_epoch()).count(); }
void SleepMs(int ms) { std::this_thread::sleep_for(std::chrono::milliseconds(ms)); }

// Partagé avec le gestionnaire d'événements (qui peut s'exécuter sur un autre thread)
struct Ctx {
  UdpSender* udp = nullptr;
  std::atomic<int64_t> lastMs{0};
  std::atomic<uint32_t> count{0};
  std::atomic<bool> linkLost{false};   // Windows a signale la perte de la liaison Bluetooth
  uint16_t seq = 0;
};

// Paquet BLE (14 octets) : u8 boutons | u8 compteur | 4 x int16 quaternion (w,x,y,z) / 32767 | u32 micros
// Paquet UDP (28 octets) : voir SnepEyeRemote.cs
void Forward(Ctx& c, const uint8_t* b, uint32_t n) {
  if (n < 14) return;
  int16_t qi[4];
  std::memcpy(qi, b + 2, 8);
  float q[4];
  for (int i = 0; i < 4; i++) q[i] = (float)qi[i] / 32767.0f;
  uint32_t magic = 0x52365241u, us;
  std::memcpy(&us, b + 10, 4);
  uint8_t out[28];
  std::memcpy(out, &magic, 4);
  out[4] = 1;
  out[5] = b[0];
  std::memcpy(out + 6, &c.seq, 2);
  c.seq++;
  std::memcpy(out + 8, q, 16);
  std::memcpy(out + 24, &us, 4);
  c.udp->Send(out, 28);
  c.lastMs = NowMs();
  c.count++;
}

const char* g_step = "";   // dernière étape tentée (pour savoir où une erreur Windows s'est produite)

uint64_t FindRemote(const LogFn& log) {
  static bool radioSaid = false;
  EnsureBluetoothOn(log, radioSaid);   // Bluetooth coupé dans Windows : on l'allume avant de chercher
  std::atomic<uint64_t> found{0};
  std::atomic<uint32_t> seen{0};
  std::atomic<int> stopErr{0};
  std::mutex namesM;
  std::set<std::string> names;   // noms des appareils vus (pour le diagnostic)
  wa::BluetoothLEAdvertisementWatcher watcher{nullptr};
  winrt::event_token tok{}, tokStop{};
  bool started = false;
  std::string lastError;
  // Scan actif d'abord (reçoit aussi le nom) ; certains adaptateurs le refusent ("le périphérique ne reconnaît pas la commande") :
  // on retombe alors sur le scan passif, suffisant car le service est dans l'annonce elle-même.
  const wa::BluetoothLEScanningMode modes[2] = {wa::BluetoothLEScanningMode::Active, wa::BluetoothLEScanningMode::Passive};
  for (int mi = 0; mi < 2 && !started; mi++) {
    try {
      watcher = wa::BluetoothLEAdvertisementWatcher();
      watcher.ScanningMode(modes[mi]);
      tokStop = watcher.Stopped([&stopErr](wa::BluetoothLEAdvertisementWatcher const&, wa::BluetoothLEAdvertisementWatcherStoppedEventArgs const& e) {
        stopErr = static_cast<int>(e.Error());   // 0 = arrêt normal ; sinon l'adaptateur Bluetooth est absent, coupé ou refusé
      });
      tok = watcher.Received([&found, &seen, &namesM, &names](wa::BluetoothLEAdvertisementWatcher const&, wa::BluetoothLEAdvertisementReceivedEventArgs const& a) {
        seen++;
        auto adv = a.Advertisement();
        {
          std::string nm = winrt::to_string(adv.LocalName());
          if (!nm.empty()) { std::lock_guard<std::mutex> l(namesM); if (names.size() < 12) names.insert(nm); }
        }
        bool ok = false;
        for (auto const& u : adv.ServiceUuids())
          if (u == kService) ok = true;
        if (!ok && (adv.LocalName() == L"SnepEye-Remote" || adv.LocalName() == L"AR6DoF-Remote")) ok = true;   // « AR6DoF-Remote » : ancien nom du firmware (telecommande deja flashee)
        if (ok) found = a.BluetoothAddress();
      });
      watcher.Start();
      started = true;
      if (mi == 1) log("[ble] scan actif refuse par l'adaptateur : scan passif utilise");
    } catch (winrt::hresult_error const& e) {
      lastError = winrt::to_string(e.message());
      try { watcher.Received(tok); watcher.Stopped(tokStop); } catch (...) {}
    }
  }
  if (!started) {
    log("[ble] impossible de lancer la recherche Bluetooth : " + lastError + " (adaptateur absent, Bluetooth coupe ou pilote incompatible ?)");
    SleepMs(3000);
    return 0;
  }

  int64_t t0 = NowMs();
  bool said = false;
  while (!g_stop && found == 0) {
    SleepMs(100);
    if (!said && NowMs() - t0 > 5000) {
      if (stopErr != 0) log("[ble] adaptateur Bluetooth inutilisable (code " + std::to_string(stopErr.load()) + ") : branche-le, active le Bluetooth de Windows, installe son pilote");
      else if (seen == 0) log("[ble] aucune annonce Bluetooth recue : l'adaptateur ne voit rien (pilote ? Bluetooth coupe dans Windows ?), je continue de chercher");
      else {
        std::string list;
        { std::lock_guard<std::mutex> l(namesM); for (auto const& n : names) list += (list.empty() ? "" : ", ") + n; }
        log("[ble] " + std::to_string(seen.load()) + " annonces recues mais pas la telecommande. Noms vus : " + (list.empty() ? "(aucun nom)" : list) + ". Allume-la et regarde sa console serie ; je continue de chercher");
      }
      said = true;
    }
  }
  watcher.Stop();
  watcher.Received(tok);
  watcher.Stopped(tokStop);
  return found;
}

void RunOnce(UdpSender& udp, const LogFn& log) {
  log("[ble] recherche de la telecommande...");
  g_step = "recherche";
  uint64_t addr = FindRemote(log);
  if (g_stop || addr == 0) return;
  log("[ble] telecommande trouvee, connexion...");

  g_step = "ouverture de l'appareil";
  wb::BluetoothLEDevice dev = wb::BluetoothLEDevice::FromBluetoothAddressAsync(addr).get();
  if (!dev) { log("[ble] connexion impossible"); SleepMs(1500); return; }


  g_step = "lecture du service GATT";
  // Certains pilotes Bluetooth (Realtek...) refusent « GetGattServicesForUuid » avec l'erreur 0x80070016 : on essaie plusieurs méthodes,
  // plusieurs fois (la première découverte peut échouer pendant que la connexion s'établit).
  wg::GattDeviceService svc{nullptr};
  std::string lastErr;
  for (int attempt = 0; attempt < 3 && !svc && !g_stop; attempt++) {
    for (int method = 0; method < 3 && !svc; method++) {
      try {
        wg::GattDeviceServicesResult sr{nullptr};
        if (method == 0) sr = dev.GetGattServicesForUuidAsync(kService, wb::BluetoothCacheMode::Uncached).get();
        else if (method == 1) sr = dev.GetGattServicesAsync(wb::BluetoothCacheMode::Uncached).get();
        else sr = dev.GetGattServicesAsync(wb::BluetoothCacheMode::Cached).get();
        if (sr.Status() == wg::GattCommunicationStatus::Success)
          for (auto const& sv : sr.Services())
            if (sv.Uuid() == kService) { svc = sv; break; }
      } catch (winrt::hresult_error const& e) {
        lastErr = "methode " + std::to_string(method + 1) + " : " + winrt::to_string(e.message()) + " (code " + std::to_string((unsigned)e.code().value) + ")";
      }
    }
    if (!svc) SleepMs(800);
  }
  if (!svc) {
    log(std::string("[ble] service de la telecommande introuvable") + (lastErr.empty() ? "" : " (" + lastErr + ")") +
        " : si l'appareil SnepEye-Remote (ou AR6DoF-Remote) est dans les parametres Bluetooth de Windows, SUPPRIME-le (Peripheriques > ... > Supprimer) puis rallume la telecommande ; nouvel essai");
    dev.Close();
    SleepMs(1500);
    return;
  }
  g_step = "lecture de la caracteristique";
  auto cr = svc.GetCharacteristicsForUuidAsync(kChar, wb::BluetoothCacheMode::Uncached).get();
  if (cr.Status() != wg::GattCommunicationStatus::Success || cr.Characteristics().Size() == 0) {
    log("[ble] caracteristique introuvable, nouvel essai");
    svc.Close();
    dev.Close();
    SleepMs(1500);
    return;
  }
  wg::GattCharacteristic ch = cr.Characteristics().GetAt(0);

  auto ctx = std::make_shared<Ctx>();
  ctx->udp = &udp;
  ctx->lastMs = NowMs();
  auto tok = ch.ValueChanged([ctx](wg::GattCharacteristic const&, wg::GattValueChangedEventArgs const& a) {
    auto reader = ws::DataReader::FromBuffer(a.CharacteristicValue());
    uint32_t n = reader.UnconsumedBufferLength();
    uint8_t buf[32];
    if (n > sizeof(buf)) n = sizeof(buf);
    reader.ReadBytes(winrt::array_view<uint8_t>(buf, buf + n));
    Forward(*ctx, buf, n);
  });
  // Dit à Windows de GARDER la liaison ouverte tant que ce programme tourne (sinon certains pilotes la ferment au bout de quelques secondes).
  wg::GattSession session{nullptr};
  try {
    session = wg::GattSession::FromDeviceIdAsync(dev.BluetoothDeviceId()).get();
    session.MaintainConnection(true);
  } catch (...) { session = nullptr; }
  auto tokConn = dev.ConnectionStatusChanged([ctx](wb::BluetoothLEDevice const& d, winrt::Windows::Foundation::IInspectable const&) {
    if (d.ConnectionStatus() != wb::BluetoothConnectionStatus::Connected) ctx->linkLost = true;
  });
  g_step = "activation des notifications";
  auto st = ch.WriteClientCharacteristicConfigurationDescriptorAsync(wg::GattClientCharacteristicConfigurationDescriptorValue::Notify).get();
  if (st != wg::GattCommunicationStatus::Success) {
    log("[ble] activation des notifications refusee, nouvel essai");
    try { dev.ConnectionStatusChanged(tokConn); } catch (...) {}
    try { if (session) session.Close(); } catch (...) {}
    ch.ValueChanged(tok);
    svc.Close();
    dev.Close();
    SleepMs(1500);
    return;
  }
  log(std::string("[ble] telecommande connectee") + (session ? " (liaison maintenue)" : ""));

  // Latence et robustesse : demande à Windows un intervalle de connexion court (7,5 à 15 ms au lieu de 30-50 ms). Plus l'intervalle est court,
  // moins les notifications attendent, et plus il y a d'occasions de réémettre un paquet perdu (obstacle). Fait APRES la connexion : si le pilote
  // refuse (certains pilotes Realtek), il n'y a aucune conséquence. -DSnepEye_BLE_NO_PREFERRED_PARAMS pour désactiver.
  wb::BluetoothLEPreferredConnectionParametersRequest prefReq{nullptr};
#ifndef SnepEye_BLE_NO_PREFERRED_PARAMS
  try {
    prefReq = dev.RequestPreferredConnectionParameters(wb::BluetoothLEPreferredConnectionParameters::ThroughputOptimized());
    int pst = static_cast<int>(prefReq.Status());
    log(pst == 1 ? "[ble] intervalle de connexion court : accepte par Windows"
                 : "[ble] intervalle de connexion court : refuse (code " + std::to_string(pst) + "), la liaison reste utilisable avec l'intervalle par defaut");
  } catch (...) {
    log("[ble] intervalle de connexion court : non supporte par ce pilote (sans gravite)");
  }
#endif

  // Reste connecté tant que des paquets arrivent
  const int64_t tConn = NowMs();
  const char* why = "arret du programme";
  while (!g_stop) {
    SleepMs(200);
    if (ctx->linkLost || dev.ConnectionStatus() != wb::BluetoothConnectionStatus::Connected) { why = "liaison Bluetooth perdue (portee, alimentation ou reset de la telecommande ?)"; break; }
    if (NowMs() - ctx->lastMs > 3000) { why = "plus aucun paquet depuis 3 s alors que la liaison semble ouverte (la telecommande ne notifie plus)"; break; }
  }
  {
    char info[96];
    std::snprintf(info, sizeof(info), " apres %.1f s, %u paquets recus", (NowMs() - tConn) / 1000.0, (unsigned)ctx->count.load());
    log(std::string("[ble] telecommande deconnectee : ") + why + info);
  }
  try { dev.ConnectionStatusChanged(tokConn); } catch (...) {}
  try { if (prefReq) prefReq.Close(); } catch (...) {}
  try { if (session) session.Close(); } catch (...) {}
  try { ch.ValueChanged(tok); } catch (...) {}
  try { svc.Close(); } catch (...) {}
  try { dev.Close(); } catch (...) {}
  SleepMs(500);
}

void Worker(int port, LogFn log) {
  winrt::init_apartment(winrt::apartment_type::multi_threaded);
  UdpSender udp;
  if (!udp.Open("127.0.0.1", port)) { log("[ble] socket UDP local impossible"); return; }
  while (!g_stop) {
    try {
      RunOnce(udp, log);
    } catch (winrt::hresult_error const& e) {
      log("[ble] erreur Bluetooth a l'etape \"" + std::string(g_step) + "\" : " + winrt::to_string(e.message()) + " (code " + std::to_string((unsigned)e.code().value) + ")");
      for (int i = 0; i < 30 && !g_stop; i++) SleepMs(100);
    } catch (...) {
      log("[ble] erreur inconnue");
      for (int i = 0; i < 30 && !g_stop; i++) SleepMs(100);
    }
  }
}

}  // namespace

void Start(int udpPort, LogFn log) {
  if (g_thread.joinable()) return;
  g_stop = false;
  g_thread = std::thread(Worker, udpPort, std::move(log));
}

void Stop() {
  g_stop = true;
  if (g_thread.joinable()) g_thread.join();
}

}  // namespace ar6ble
