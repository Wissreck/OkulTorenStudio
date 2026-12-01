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
    app.setApplicationVersion(QStringLiteral("2.4.0"));
    app.setWindowIcon(QIcon(QStringLiteral(":/icons/app_icon.png")));
    OkulToren::ThemeManager::applyTheme(&app, OkulToren::AppTheme::CleanLight);

    OkulToren::MainWindow window;
    window.show();

    const QStringList args = app.arguments();
    const int capIdx = args.indexOf(QStringLiteral("--capture-screenshots"));
    if (capIdx >= 0 && capIdx + 1 < args.size()) {
        const QString outDir = args[capIdx + 1];
        QDir().mkpath(outDir);

        QTimer::singleShot(450, &window, [&]() {
            auto waitMs = [&](int ms) {
                QEventLoop loop;
                QTimer::singleShot(ms, &loop, &QEventLoop::quit);
                loop.exec();
                app.processEvents();
            };

            waitMs(250);
            window.grab().save(QDir(outDir).filePath(QStringLiteral("00_ana_menu.png")));

            window.openNewExamSeatingTab();
            waitMs(260);
            window.grab().save(QDir(outDir).filePath(QStringLiteral("07_kelebek_sinav_plani.png")));

            window.openNewDutyRosterTab();
            waitMs(260);
            window.grab().save(QDir(outDir).filePath(QStringLiteral("08_nobet_cizelgesi.png")));

            QTimer::singleShot(150, &window, [&]() {
                app.quit();
            });
        });
    }

    return app.exec();
}
