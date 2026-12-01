#include "ui/MainWindow.hpp"
#include "ui/ThemeManager.hpp"

#include <QApplication>
#include <QDir>
#include <QIcon>
#include <QImage>
#include <QPainter>
#include <QTimer>

int main(int argc, char* argv[]) {
    Q_INIT_RESOURCE(resources);
    QApplication app(argc, argv);
    app.setApplicationName(QStringLiteral("OkulTorenStudio"));
    app.setApplicationVersion(QStringLiteral("2.2.1"));
    app.setWindowIcon(QIcon(QStringLiteral(":/icons/app_icon.png")));
    OkulToren::ThemeManager::applyTheme(&app, OkulToren::AppTheme::CleanLight);

    OkulToren::MainWindow window;
    window.show();

    const QStringList args = app.arguments();
    const int capIdx = args.indexOf(QStringLiteral("--capture-screenshots"));
    if (capIdx >= 0 && capIdx + 1 < args.size()) {
        const QString outDir = args[capIdx + 1];
        QDir().mkpath(outDir);

        QTimer::singleShot(350, &window, [&]() {
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("00_ana_menu.png")));

            window.openNewDesignTab(OkulToren::PagePreset::Presentation_16_9, QStringLiteral("Tasarım 1"));
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("01_sade_tasarim_studyosu.png")));

            auto* photoTab = window.openNewPhotoEditorTab(QStringLiteral("Fotoğraf Editörü"));
            QImage samplePhoto(640, 420, QImage::Format_ARGB32);
            samplePhoto.fill(QColor(240, 244, 248));
            QPainter p(&samplePhoto);
            p.setBrush(QColor(37, 99, 235));
            p.setPen(Qt::NoPen);
            p.drawEllipse(200, 90, 240, 240);
            p.end();
            const QString tmpPhoto = QDir(outDir).filePath(QStringLiteral("_sample_photo.png"));
            samplePhoto.save(tmpPhoto);
            photoTab->loadImageFromFile(tmpPhoto);
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("02_foto_editor.png")));

            window.openNewBellScheduleTab();
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("03_ders_ve_zil_planlayici.png")));

            window.openNewTimetableTab();
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("04_sinif_ders_dagitim_algoritmasi.png")));

            window.openNewPetitionTab();
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("05_dilekce_taslagi_studyosu.png")));

            window.applyAppTheme(OkulToren::AppTheme::DarkStudio);
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("06_gece_temasi_dilekce.png")));

            QTimer::singleShot(300, &window, [&]() {
                app.quit();
            });
        });
    }

    return app.exec();
}
