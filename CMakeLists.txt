cmake_minimum_required(VERSION 3.22)
project(OkulTorenStudio VERSION 2.4.4 LANGUAGES CXX)

set(CMAKE_CXX_STANDARD 20)
set(CMAKE_CXX_STANDARD_REQUIRED ON)
set(CMAKE_AUTOMOC ON)
set(CMAKE_AUTORCC ON)
set(CMAKE_AUTOUIC ON)

if(MSVC)
    add_compile_options(/utf-8)
endif()

find_package(Qt6 REQUIRED COMPONENTS
    Core
    Gui
    Widgets
    Multimedia
    MultimediaWidgets
    Svg
    SvgWidgets
    PrintSupport
    Test
)

find_package(Qt6 QUIET COMPONENTS Pdf)

find_package(PkgConfig QUIET)

if(PkgConfig_FOUND)
    pkg_check_modules(POPPLER_QT6 QUIET IMPORTED_TARGET poppler-qt6)
    pkg_check_modules(LIBZIP_PKG QUIET IMPORTED_TARGET libzip)
    pkg_check_modules(PUGIXML_PKG QUIET IMPORTED_TARGET pugixml)
endif()

if(NOT LIBZIP_PKG_FOUND)
    find_package(libzip CONFIG REQUIRED)
endif()

if(NOT PUGIXML_PKG_FOUND)
    find_package(pugixml CONFIG REQUIRED)
endif()

set(CORE_SOURCES
    assets/resources.qrc
    src/models/DocumentModels.hpp
    src/models/DocumentModels.cpp
    src/photo/ImageProcessor.hpp
    src/photo/ImageProcessor.cpp
    src/audio/AudioEngine.hpp
    src/audio/AudioEngine.cpp
    src/audio/BellScheduleEngine.hpp
    src/audio/BellScheduleEngine.cpp
    src/timetable/TimetableModels.hpp
    src/timetable/TimetableModels.cpp
    src/timetable/TimetableSolver.hpp
    src/timetable/TimetableSolver.cpp
    src/petition/PetitionModels.hpp
    src/petition/PetitionModels.cpp
    src/school/ExamSeatingSolver.hpp
    src/school/ExamSeatingSolver.cpp
    src/school/DutyRosterSolver.hpp
    src/school/DutyRosterSolver.cpp
    src/tools/QrCodeEncoder.hpp
    src/tools/QrCodeEncoder.cpp
    src/tools/MediaDownloadEngine.hpp
    src/tools/MediaDownloadEngine.cpp
    src/canvas/CanvasItems.hpp
    src/canvas/CanvasItems.cpp
    src/canvas/CanvasCommands.hpp
    src/canvas/CanvasCommands.cpp
    src/canvas/CanvasScene.hpp
    src/canvas/CanvasScene.cpp
    src/canvas/CanvasView.hpp
    src/canvas/CanvasView.cpp
    src/io/ProjectSerializer.hpp
    src/io/ProjectSerializer.cpp
    src/io/LibreOfficeBridge.hpp
    src/io/LibreOfficeBridge.cpp
    src/io/PptxHandler.hpp
    src/io/PptxHandler.cpp
    src/io/PdfLayerExtractor.hpp
    src/io/PdfLayerExtractor.cpp
    src/io/SvgLayerExtractor.hpp
    src/io/SvgLayerExtractor.cpp
    src/ui/ThemeManager.hpp
    src/ui/ThemeManager.cpp
    src/ui/UiAnimations.hpp
    src/ui/UiAnimations.cpp
    src/ui/HomePanel.hpp
    src/ui/HomePanel.cpp
    src/ui/InspectorWidget.hpp
    src/ui/InspectorWidget.cpp
    src/ui/SlideEditorPanel.hpp
    src/ui/SlideEditorPanel.cpp
    src/ui/PhotoEditorPanel.hpp
    src/ui/PhotoEditorPanel.cpp
    src/ui/MediaDownloaderPanel.hpp
    src/ui/MediaDownloaderPanel.cpp
    src/ui/BellSchedulePanel.hpp
    src/ui/BellSchedulePanel.cpp
    src/ui/TimetablePanel.hpp
    src/ui/TimetablePanel.cpp
    src/ui/PetitionPanel.hpp
    src/ui/PetitionPanel.cpp
    src/ui/ExamSeatingPanel.hpp
    src/ui/ExamSeatingPanel.cpp
    src/ui/DutyRosterPanel.hpp
    src/ui/DutyRosterPanel.cpp
    src/ui/QrCodePanel.hpp
    src/ui/QrCodePanel.cpp
    src/ui/PresentationWindow.hpp
    src/ui/PresentationWindow.cpp
    src/ui/PresenterWindow.hpp
    src/ui/PresenterWindow.cpp
    src/ui/MainWindow.hpp
    src/ui/MainWindow.cpp
)

add_library(OkulTorenCore STATIC ${CORE_SOURCES})

target_include_directories(OkulTorenCore PUBLIC
    ${CMAKE_CURRENT_SOURCE_DIR}/src
)

target_link_libraries(OkulTorenCore PUBLIC
    Qt6::Core
    Qt6::Gui
    Qt6::Widgets
    Qt6::Multimedia
    Qt6::MultimediaWidgets
    Qt6::Svg
    Qt6::SvgWidgets
    Qt6::PrintSupport
)

if(POPPLER_QT6_FOUND)
    target_compile_definitions(OkulTorenCore PUBLIC HAVE_POPPLER_QT6=1)
    target_link_libraries(OkulTorenCore PUBLIC PkgConfig::POPPLER_QT6)
elseif(Qt6Pdf_FOUND)
    target_compile_definitions(OkulTorenCore PUBLIC HAVE_QT6_PDF=1)
    target_link_libraries(OkulTorenCore PUBLIC Qt6::Pdf)
endif()

if(LIBZIP_PKG_FOUND)
    target_link_libraries(OkulTorenCore PUBLIC PkgConfig::LIBZIP_PKG)
else()
    target_link_libraries(OkulTorenCore PUBLIC libzip::zip)
endif()

if(PUGIXML_PKG_FOUND)
    target_link_libraries(OkulTorenCore PUBLIC PkgConfig::PUGIXML_PKG)
else()
    target_link_libraries(OkulTorenCore PUBLIC pugixml::pugixml)
endif()

set(APP_SOURCES src/main.cpp)
if(WIN32)
    list(APPEND APP_SOURCES assets/app_icon.rc)
endif()

add_executable(OkulTorenStudio ${APP_SOURCES})
set_target_properties(OkulTorenStudio PROPERTIES WIN32_EXECUTABLE TRUE)
target_link_libraries(OkulTorenStudio PRIVATE OkulTorenCore)

enable_testing()

add_executable(OkulTorenTests tests/TestMain.cpp)
target_link_libraries(OkulTorenTests PRIVATE OkulTorenCore Qt6::Test)
add_test(NAME OkulTorenTests COMMAND OkulTorenTests)
