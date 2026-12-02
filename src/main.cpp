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
    app.setApplicationVersion(QStringLiteral("2.4.2"));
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

            auto* ed = window.openNewDesignTab(OkulToren::PagePreset::Presentation_16_9, QStringLiteral("Okul Sunumu"));
            ed->setModified(true);
            waitMs(260);
            window.grab().save(QDir(outDir).filePath(QStringLiteral("01_tasarim_kaydet.png")));

            ed->setModified(false);
            QTimer::singleShot(150, &window, [&]() {
                app.quit();
            });
        });
    } else {
        QTimer::singleShot(350, &window, &OkulToren::MainWindow::checkForAutoSaveRecovery);
    }

    return app.exec();
}
