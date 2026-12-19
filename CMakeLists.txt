cmake_minimum_required(VERSION 3.20)
project(snepeye LANGUAGES CXX)
set(CMAKE_CXX_STANDARD 17)
set(CMAKE_CXX_STANDARD_REQUIRED ON)

# Optimisations du code de SnepEye (OpenCV est deja compile en Release par vcpkg) : -O2, instructions AVX2 (tout Ryzen depuis 2017),
# optimisation a l'edition de liens. Retire /arch:AVX2 si tu veux un exe pour un tres vieux processeur.
if(MSVC)
  add_compile_options(/arch:AVX2 $<$<CONFIG:Release>:/O2> $<$<CONFIG:Release>:/Ob2> $<$<CONFIG:Release>:/GL>)
  add_link_options($<$<CONFIG:Release>:/LTCG>)
endif()

find_package(OpenCV REQUIRED COMPONENTS core imgproc imgcodecs videoio highgui calib3d features2d video dnn)

add_executable(SnepEyeTracker src/tracker_main.cpp src/ble_remote.cpp src/ble_hub.cpp src/eye_tracker.cpp src/mouth_tracker.cpp)
target_include_directories(SnepEyeTracker PRIVATE src)
target_link_libraries(SnepEyeTracker PRIVATE ${OpenCV_LIBS} setupapi mfplat mf mfuuid mfreadwrite ole32 ws2_32 windowsapp)
if(MSVC)
  target_compile_options(SnepEyeTracker PRIVATE /W3 /utf-8)
  target_compile_definitions(SnepEyeTracker PRIVATE NOMINMAX)
  # Pont Bluetooth (C++/WinRT) : mode conforme demandé par cppwinrt
  set_source_files_properties(src/ble_remote.cpp src/ble_hub.cpp PROPERTIES COMPILE_OPTIONS "/permissive-" COMPILE_DEFINITIONS "_SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS=1")
endif()

# Application Windows (fenetre de controle, sans console) : choix de la langue, listes, cases a cocher ; elle ecrit snepeye_config.txt
# et lance / arrete SnepEyeTracker.exe. A placer a cote de SnepEyeTracker.exe (le zip du workflow les met ensemble).
add_executable(snepeye_app WIN32 src/app/snepeye_app.cpp)
target_include_directories(snepeye_app PRIVATE src)
set_target_properties(snepeye_app PROPERTIES OUTPUT_NAME SnepEye)   # le fichier produit s'appelle SnepEye.exe
target_link_libraries(snepeye_app PRIVATE user32 gdi32 comctl32 shell32 ole32 ws2_32 advapi32 setupapi mfplat mf mfuuid mfreadwrite)
if(MSVC)
  target_compile_options(snepeye_app PRIVATE /W3 /utf-8)
  target_compile_definitions(snepeye_app PRIVATE NOMINMAX)
endif()

# Moteur audio (voix modifiee vers des enceintes externes, soundboard, musique) : petit exe independant, sans OpenCV.
# Lance par Unity uniquement quand le son est active ; place-le a cote de SnepEyeTracker.exe.
add_executable(SnepEyeAudio src/audio/snepeye_audio.cpp)
target_include_directories(SnepEyeAudio PRIVATE src/audio)
target_link_libraries(SnepEyeAudio PRIVATE ole32 ws2_32 mfplat mf mfuuid mfreadwrite avrt propsys)
if(MSVC)
  target_compile_options(SnepEyeAudio PRIVATE /W3 /utf-8 /arch:AVX2 $<$<CONFIG:Release>:/O2>)
  target_compile_definitions(SnepEyeAudio PRIVATE NOMINMAX)
endif()

# Capture d'ecran GPU pour Unity (a copier dans Assets/Plugins/x86_64/ ; dans le paquet : SnepEye/Unity-plugin/ ; remplace uWindowCapture)
add_library(SnepEyeScreen SHARED src/screen/snepeye_screen.cpp)
target_link_libraries(SnepEyeScreen PRIVATE d3d11 dxgi windowsapp)   # windowsapp : capture de fenetre (Windows.Graphics.Capture, C++/WinRT)
target_compile_definitions(SnepEyeScreen PRIVATE NOMINMAX WIN32_LEAN_AND_MEAN _SILENCE_EXPERIMENTAL_COROUTINE_DEPRECATION_WARNINGS=1)
if(MSVC)
  target_compile_options(SnepEyeScreen PRIVATE /W3 /utf-8 /permissive-)   # /permissive- : mode conforme demande par C++/WinRT
endif()
