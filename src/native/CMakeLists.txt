# NOVA Live — Native C++20 Build Configuration
# Blueprint: Section 19 – Component inventory, native CMake build

cmake_minimum_required(VERSION 3.25)
project(NovaNative LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_CXX_EXTENSIONS OFF)

if(MSVC)
    add_compile_options(/W4 /permissive- /utf-8 /EHsc /Zi)
    add_compile_definitions(NOMINMAX WIN32_LEAN_AND_MEAN)
    set(CMAKE_EXE_LINKER_FLAGS_RELEASE "${CMAKE_EXE_LINKER_FLAGS_RELEASE} /DEBUG /OPT:REF /OPT:ICF")
    set(CMAKE_SHARED_LINKER_FLAGS_RELEASE "${CMAKE_SHARED_LINKER_FLAGS_RELEASE} /DEBUG /OPT:REF /OPT:ICF")
endif()

# ── nova-engine-sdk ──────────────────────────────────────────────────────
add_library(nova-engine-sdk INTERFACE)
target_include_directories(nova-engine-sdk INTERFACE
    ${CMAKE_CURRENT_SOURCE_DIR}/nova-engine-sdk/include
)

# ── nova-desktop-bridge ──────────────────────────────────────────────────
add_library(nova-desktop-bridge STATIC
    nova-desktop-bridge/src/desktop_bridge.cpp
)
target_include_directories(nova-desktop-bridge PUBLIC
    nova-desktop-bridge/include
)
target_link_libraries(nova-desktop-bridge PUBLIC
    user32
)

# ── nova-gfx-common ──────────────────────────────────────────────────────
add_library(nova-gfx-common STATIC
    nova-gfx-common/src/gfx_common.cpp
)
target_include_directories(nova-gfx-common PUBLIC
    nova-gfx-common/include
)
target_link_libraries(nova-gfx-common PUBLIC
    d3d11
    dxgi
    d3dcompiler
    user32
)

# ── nova-engine-static ───────────────────────────────────────────────────
add_library(nova-engine-static STATIC
    nova-engine-static/src/engine_static.cpp
)
target_include_directories(nova-engine-static PUBLIC
    nova-engine-static/include
)
target_link_libraries(nova-engine-static PUBLIC
    nova-engine-sdk
    nova-gfx-common
    windowscodecs
    ole32
    shcore
)

# ── nova-engine-video ────────────────────────────────────────────────────
add_library(nova-engine-video STATIC
    nova-engine-video/src/engine_video.cpp
)
target_include_directories(nova-engine-video PUBLIC
    nova-engine-video/include
)
target_link_libraries(nova-engine-video PUBLIC
    nova-engine-sdk
    nova-gfx-common
    mfplat
    mfreadwrite
    mfuuid
    propsys
)

# ── nova-engine-gif ────────────────────────────────────────────────────
add_library(nova-engine-gif STATIC
    nova-engine-gif/src/engine_gif.cpp
)
target_include_directories(nova-engine-gif PUBLIC
    nova-engine-gif/include
)
target_link_libraries(nova-engine-gif PUBLIC
    nova-engine-sdk
    nova-gfx-common
    windowscodecs
    ole32
)

# ── nova-engine-web ────────────────────────────────────────────────────
set(WEBVIEW2_ROOT "C:/Users/lokes/.nuget/packages/microsoft.web.webview2/1.0.2903.40/build/native")

if(CMAKE_SYSTEM_PROCESSOR MATCHES "ARM64" OR CMAKE_GENERATOR_PLATFORM MATCHES "ARM64")
    set(ARCH_DIR "arm64")
elseif(CMAKE_SYSTEM_PROCESSOR MATCHES "x86" OR CMAKE_GENERATOR_PLATFORM MATCHES "Win32")
    set(ARCH_DIR "x86")
else()
    set(ARCH_DIR "x64")
endif()

add_library(nova-engine-web STATIC
    nova-engine-web/src/engine_web.cpp
)
target_include_directories(nova-engine-web PUBLIC
    nova-engine-web/include
    ${WEBVIEW2_ROOT}/include
)
target_link_libraries(nova-engine-web PUBLIC
    nova-engine-sdk
    ${WEBVIEW2_ROOT}/${ARCH_DIR}/WebView2LoaderStatic.lib
    ole32
    oleaut32
    shcore
    user32
    version
)

# ── nova-renderer (executable) ───────────────────────────────────────────
add_executable(nova-renderer WIN32
    nova-renderer/src/main.cpp
    nova-renderer/src/renderer_ipc.cpp
)
target_include_directories(nova-renderer PRIVATE
    nova-renderer/src
    nova-engine-gif/include
    nova-engine-web/include
)
target_link_libraries(nova-renderer PRIVATE
    nova-engine-sdk
    nova-desktop-bridge
    nova-gfx-common
    nova-engine-static
    nova-engine-video
    nova-engine-gif
    nova-engine-web
    user32
    shell32
)

# ── nova-native-tests (unit test executable) ──────────────────────────────
add_executable(nova-native-tests
    ../../tests/native/main_tests.cpp
    nova-renderer/src/renderer_ipc.cpp
)
target_include_directories(nova-native-tests PRIVATE
    nova-renderer/src
    nova-engine-gif/include
    nova-engine-web/include
)
target_link_libraries(nova-native-tests PRIVATE
    nova-engine-sdk
    nova-desktop-bridge
    nova-gfx-common
    nova-engine-static
    nova-engine-video
    nova-engine-gif
    nova-engine-web
    user32
    d3d11
    dxgi
)
