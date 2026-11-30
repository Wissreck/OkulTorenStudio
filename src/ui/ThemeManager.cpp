#include "ui/ThemeManager.hpp"

#include <QPalette>
#include <QStyleFactory>

namespace OkulToren {

QString ThemeManager::themeDisplayName(AppTheme theme) {
    switch (theme) {
        case AppTheme::CleanLight:    return QStringLiteral("Açık Sade (Canva Beyaz)");
        case AppTheme::DarkStudio:    return QStringLiteral("Koyu Stüdyo");
        case AppTheme::SoftSlateBlue: return QStringLiteral("Yumuşak Lacivert");
        case AppTheme::WarmPaper:     return QStringLiteral("Sıcak Krem / Kağıt");
    }
    return QStringLiteral("Açık Sade");
}

void ThemeManager::applyTheme(QApplication* app, AppTheme theme) {
    if (!app) return;
    app->setStyle(QStyleFactory::create(QStringLiteral("Fusion")));

    struct PaletteColors {
        QColor window;
        QColor base;
        QColor altBase;
        QColor text;
        QColor mutedText;
        QColor button;
        QColor border;
        QColor accent;
        QColor tabBg;
        QColor tabActiveBg;
        QColor tabActiveText;
    };

    PaletteColors c{};
    switch (theme) {
        case AppTheme::CleanLight:
            c = {
                QColor("#F8FAFC"), QColor("#FFFFFF"), QColor("#F1F5F9"),
                QColor("#0F172A"), QColor("#475569"), QColor("#E2E8F0"),
                QColor("#CBD5E1"), QColor("#2563EB"),
                QColor("#E2E8F0"), QColor("#FFFFFF"), QColor("#1E40AF")
            };
            break;
        case AppTheme::DarkStudio:
            c = {
                QColor("#111827"), QColor("#1F2937"), QColor("#182232"),
                QColor("#F8FAFC"), QColor("#94A3B8"), QColor("#374151"),
                QColor("#4B5563"), QColor("#3B82F6"),
                QColor("#1F2937"), QColor("#2563EB"), QColor("#FFFFFF")
            };
            break;
        case AppTheme::SoftSlateBlue:
            c = {
                QColor("#172030"), QColor("#1E293B"), QColor("#1A2436"),
                QColor("#E2E8F0"), QColor("#94A3B8"), QColor("#293548"),
                QColor("#334155"), QColor("#0EA5E9"),
                QColor("#1E293B"), QColor("#0284C7"), QColor("#FFFFFF")
            };
            break;
        case AppTheme::WarmPaper:
            c = {
                QColor("#FBF7F0"), QColor("#FFFFFF"), QColor("#F4EDE2"),
                QColor("#292524"), QColor("#57534E"), QColor("#EAE2D6"),
                QColor("#D6CCC2"), QColor("#C2410C"),
                QColor("#EAE2D6"), QColor("#FFFFFF"), QColor("#9A3412")
            };
            break;
    }

    QPalette pal;
    pal.setColor(QPalette::Window, c.window);
    pal.setColor(QPalette::WindowText, c.text);
    pal.setColor(QPalette::Base, c.base);
    pal.setColor(QPalette::AlternateBase, c.altBase);
    pal.setColor(QPalette::ToolTipBase, c.base);
    pal.setColor(QPalette::ToolTipText, c.text);
    pal.setColor(QPalette::Text, c.text);
    pal.setColor(QPalette::Button, c.button);
    pal.setColor(QPalette::ButtonText, c.text);
    pal.setColor(QPalette::Highlight, c.accent);
    pal.setColor(QPalette::HighlightedText, Qt::white);
    app->setPalette(pal);

    const QString css = QStringLiteral(
        "QMainWindow, QWidget { font-size: 13px; color: %1; }"
        "QGroupBox { font-weight: 600; border: 1px solid %2; border-radius: 6px; margin-top: 8px; padding-top: 8px; background: %3; }"
        "QGroupBox::title { subcontrol-origin: margin; left: 10px; padding: 0 4px; color: %4; }"
        "QPushButton { padding: 5px 10px; border-radius: 5px; background-color: %5; color: %1; border: 1px solid %2; }"
        "QPushButton:hover { border-color: %6; }"
        "QLineEdit, QPlainTextEdit, QSpinBox, QDoubleSpinBox, QComboBox, QTimeEdit { background-color: %7; border: 1px solid %2; border-radius: 5px; padding: 4px 6px; color: %1; }"
        "QTableWidget, QListWidget { background-color: %7; border: 1px solid %2; border-radius: 5px; }"
        "QTabBar::tab { padding: 7px 14px; margin-right: 3px; border-top-left-radius: 6px; border-top-right-radius: 6px; background: %8; color: %4; border: 1px solid %2; border-bottom: none; }"
        "QTabBar::tab:selected { background: %9; color: %10; font-weight: 600; }")
        .arg(c.text.name(),
             c.border.name(),
             c.window.name(),
             c.mutedText.name(),
             c.button.name(),
             c.accent.name(),
             c.base.name(),
             c.tabBg.name(),
             c.tabActiveBg.name(),
             c.tabActiveText.name());

    app->setStyleSheet(css);
}

} // namespace OkulToren
