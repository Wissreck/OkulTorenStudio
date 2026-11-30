#include "ui/MainWindow.hpp"

#include <QApplication>
#include <QDir>
#include <QPalette>
#include <QStyleFactory>
#include <QTimer>

namespace {

void applyStudioDarkPalette(QApplication& app) {
    app.setStyle(QStyleFactory::create(QStringLiteral("Fusion")));
    QPalette pal;
    pal.setColor(QPalette::Window, QColor(15, 23, 42));
    pal.setColor(QPalette::WindowText, QColor(241, 245, 249));
    pal.setColor(QPalette::Base, QColor(30, 41, 59));
    pal.setColor(QPalette::AlternateBase, QColor(22, 32, 50));
    pal.setColor(QPalette::ToolTipBase, QColor(15, 23, 42));
    pal.setColor(QPalette::ToolTipText, QColor(241, 245, 249));
    pal.setColor(QPalette::Text, QColor(241, 245, 249));
    pal.setColor(QPalette::Button, QColor(39, 52, 73));
    pal.setColor(QPalette::ButtonText, QColor(241, 245, 249));
    pal.setColor(QPalette::BrightText, Qt::red);
    pal.setColor(QPalette::Highlight, QColor(37, 99, 235));
    pal.setColor(QPalette::HighlightedText, Qt::white);
    app.setPalette(pal);

    app.setStyleSheet(QStringLiteral(
        "QGroupBox { font-weight: bold; border: 1px solid #334155; border-radius: 6px; margin-top: 8px; padding-top: 8px; }"
        "QGroupBox::title { subcontrol-origin: margin; left: 10px; padding: 0 5px; color: #93C5FD; }"
        "QPushButton { padding: 5px 10px; border-radius: 4px; background-color: #334155; color: #F8FAFC; }"
        "QPushButton:hover { background-color: #475569; }"
        "QLineEdit, QPlainTextEdit, QSpinBox, QDoubleSpinBox, QComboBox, QTimeEdit { background-color: #0F172A; border: 1px solid #475569; border-radius: 4px; padding: 4px; color: #F8FAFC; }"
        "QTableWidget, QListWidget { background-color: #0F172A; border: 1px solid #334155; border-radius: 5px; }"));
}

} // namespace

int main(int argc, char* argv[]) {
    QApplication app(argc, argv);
    app.setApplicationName(QStringLiteral("OkulTorenStudio"));
    app.setApplicationVersion(QStringLiteral("1.0.0"));
    applyStudioDarkPalette(app);

    OkulToren::MainWindow window;
    window.show();

    const QStringList args = app.arguments();
    const int capIdx = args.indexOf(QStringLiteral("--capture-screenshots"));
    if (capIdx >= 0 && capIdx + 1 < args.size()) {
        const QString outDir = args[capIdx + 1];
        QDir().mkpath(outDir);

        QTimer::singleShot(350, &window, [&]() {
            window.switchActiveTab(0);
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("01_toren_ve_ses_kumandasi.png")));

            window.switchActiveTab(1);
            window.slideEditorPanel()->selectSlide(3); // Program table slide
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("02_sunum_studyosu_pptx_pdf.png")));

            window.switchActiveTab(2);
            app.processEvents();
            window.grab().save(QDir(outDir).filePath(QStringLiteral("03_afis_studyosu.png")));

            window.launchDualScreenStage(0);
            window.presentationWindow()->setLowerThirdBanner(QStringLiteral("29 EKİM CUMHURİYET BAYRAMI KUTLAMA TÖRENİ — HOŞ GELDİNİZ"));
            window.presentationWindow()->setPointerTool(OkulToren::StagePointerTool::Laser);
            window.presentationWindow()->setLaserNormalizedPos(QPointF(0.62, 0.48), true);
            app.processEvents();

            QTimer::singleShot(650, &window, [&]() {
                app.processEvents();
                window.presenterWindow()->grab().save(QDir(outDir).filePath(QStringLiteral("04_sunucu_kontrol_ekrani.png")));
                window.presentationWindow()->grab().save(QDir(outDir).filePath(QStringLiteral("05_canli_sunum_ekrani.png")));
                app.quit();
            });
        });
    }

    return app.exec();
}
