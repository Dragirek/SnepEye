#pragma once
// Anciens noms de fichiers (avant le renommage en SnepEye) -> nouveaux noms.
// Au demarrage, SnepEye.exe et SnepEyeTracker.exe renomment tout seuls les fichiers de reglages et de calibration qui portaient l'ancien nom,
// pour que personne ne perde ses reglages, son etalonnage des yeux, son apprentissage du visage ou sa calibration de camera.
#include <filesystem>
#include <string>

namespace legacy {

inline void MigrateDir(const std::filesystem::path& dir) {
  static const char* const kPairs[][2] = {
      {"ar6dof_config.txt", "snepeye_config.txt"},
      {"ar6dof_eye.txt", "snepeye_eye.txt"},
      {"ar6dof_eye_cal.txt", "snepeye_eye_cal.txt"},
      {"ar6dof_mouth.txt", "snepeye_mouth.txt"},
      {"ar6dof_mouth_cal.txt", "snepeye_mouth_cal.txt"},
      {"ar6dof_face_model.txt", "snepeye_face_model.txt"},
      {"ar6dof_calib.yml", "snepeye_calib.yml"},
      {"ar6dof_calib.prev.yml", "snepeye_calib.prev.yml"},
      {"ar6dof_devices.json", "snepeye_devices.json"},
      {"ar6dof_audio.json", "snepeye_audio.json"},
  };
  std::error_code ec;
  if (dir.empty() || !std::filesystem::is_directory(dir, ec)) return;
  for (const auto& p : kPairs) {
    const auto o = dir / p[0], n = dir / p[1];
    if (std::filesystem::exists(o, ec) && !std::filesystem::exists(n, ec)) std::filesystem::rename(o, n, ec);
  }
}

// Le dossier d'un exe et son sous-dossier « calibration ».
inline void MigrateAll(const std::filesystem::path& exeDir) {
  MigrateDir(exeDir);
  MigrateDir(exeDir / "calibration");
}

}  // namespace legacy
