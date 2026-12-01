#include "ui/ThemeManager.hpp"

#include <QFont>
#include <QPalette>
#include <QStyle>
#include <QStyleFactory>

namespace OkulToren {

AppTheme ThemeManager::s_currentTheme = AppTheme::CleanLight;

AppTheme ThemeManager::currentTheme() {
    return s_currentTheme;
}

QString ThemeManager::themeDisplayName(AppTheme theme) {
    switch (theme) {
        case AppTheme::CleanLight: return QStringLiteral("Aydınlık Stüdyo");
        case AppTheme::DarkStudio: return QStringLiteral("Gece Stüdyosu");
        case AppTheme::OceanSlate: return QStringLiteral("Okyanus Slate");
        case AppTheme::WarmPaper:  return QStringLiteral("Sıcak Kağıt");
    }
    return QStringLiteral("Aydınlık Stüdyo");
}

QColor ThemeManager::canvasSurroundColor() {
    switch (s_currentTheme) {
        case AppTheme::CleanLight: return QColor("#E5E9F0");
        case AppTheme::DarkStudio: return QColor("#0B0D12");
        case AppTheme::OceanSlate: return QColor("#0C151D");
        case AppTheme::WarmPaper:  return QColor("#EAE3D7");
    }
    return QColor("#E5E9F0");
}

void ThemeManager::applyTheme(QApplication* app, AppTheme theme) {
    if (!app) return;
    s_currentTheme = theme;
    if (!app->style() || app->style()->objectName().compare(QStringLiteral("fusion"), Qt::CaseInsensitive) != 0) {
        app->setStyle(QStyleFactory::create(QStringLiteral("Fusion")));
    }

    struct Tokens {
        QString bg;          // Main window background
        QString card;        // Elevated card / toolbar surface
        QString input;       // Input field background
        QString hover;       // Subtle hover fill
        QString border;      // Hairline border
        QString text;        // Primary ink
        QString muted;       // Secondary label ink
        QString accent;      // Primary brand accent
        QString accentHover; // Primary accent hover
        QString success;     // Green CTA
        QString successHover;
        QString danger;      // Red CTA
        QString dangerHover;
        QString tabInactive;
        QString tabActive;
        QString tabActiveText;
        QString scrollHandle;
    };

    Tokens t;
    switch (theme) {
        case AppTheme::CleanLight:
            t = {
                "#F3F5F8", "#FFFFFF", "#F8FAFC", "#EFF3F8", "#E2E8F0",
                "#0F172A", "#64748B", "#2563EB", "#1D4ED8",
                "#10B981", "#059669", "#EF4444", "#DC2626",
                "#E8EDF3", "#FFFFFF", "#1D4ED8", "#CBD5E1"
            };
            break;
        case AppTheme::DarkStudio:
            t = {
                "#0F1117", "#171A23", "#10131A", "#222736", "#272C3D",
                "#F1F5F9", "#94A3B8", "#6366F1", "#4F46E5",
                "#10B981", "#059669", "#EF4444", "#DC2626",
                "#141720", "#1F2433", "#FFFFFF", "#333B4F"
            };
            break;
        case AppTheme::OceanSlate:
            t = {
                "#0E1720", "#15222E", "#101B26", "#1E3040", "#24394B",
                "#E6F1F8", "#8BA6BC", "#0EA5E9", "#0284C7",
                "#14B8A6", "#0D9488", "#F43F5E", "#E11D48",
                "#121E29", "#1B2D3D", "#38BDF8", "#2F4A61"
            };
            break;
        case AppTheme::WarmPaper:
            t = {
                "#F6F1E9", "#FFFFFF", "#FCF9F4", "#EFE7DC", "#E4D9C8",
                "#292524", "#78716C", "#D97706", "#B45309",
                "#15803D", "#166534", "#DC2626", "#B91C1C",
                "#EDE4D7", "#FFFFFF", "#B45309", "#D6C7B2"
            };
            break;
    }

    QPalette pal;
    pal.setColor(QPalette::Window, QColor(t.bg));
    pal.setColor(QPalette::WindowText, QColor(t.text));
    pal.setColor(QPalette::Base, QColor(t.card));
    pal.setColor(QPalette::AlternateBase, QColor(t.input));
    pal.setColor(QPalette::ToolTipBase, QColor(t.card));
    pal.setColor(QPalette::ToolTipText, QColor(t.text));
    pal.setColor(QPalette::Text, QColor(t.text));
    pal.setColor(QPalette::Button, QColor(t.card));
    pal.setColor(QPalette::ButtonText, QColor(t.text));
    pal.setColor(QPalette::Highlight, QColor(t.accent));
    pal.setColor(QPalette::HighlightedText, Qt::white);
    app->setPalette(pal);

    const QString css = QStringLiteral(R"(
        QMainWindow, QWidget {
            font-size: 13px;
            color: %1;
        }
        QMenuBar {
            background-color: %2;
            border-bottom: 1px solid %3;
            padding: 3px 8px;
        }
        QMenuBar::item {
            padding: 5px 10px;
            border-radius: 6px;
            background: transparent;
        }
        QMenuBar::item:selected {
            background: %4;
        }
        QMenu {
            background-color: %2;
            border: 1px solid %3;
            border-radius: 8px;
            padding: 5px;
        }
        QMenu::item {
            padding: 6px 22px 6px 12px;
            border-radius: 5px;
        }
        QMenu::item:selected {
            background-color: %5;
            color: #FFFFFF;
        }
        QStatusBar {
            background-color: %2;
            border-top: 1px solid %3;
            color: %6;
            font-size: 12px;
        }

        /* Clean Flat Cards & Toolbars */
        QFrame[card="true"] {
            background-color: %2;
            border: 1px solid %3;
            border-radius: 10px;
        }
        QFrame[toolbar="true"] {
            background-color: %2;
            border: 1px solid %3;
            border-radius: 10px;
        }
        QLabel[sectionTitle="true"] {
            font-size: 12px;
            font-weight: 700;
            color: %6;
            padding: 2px 0px;
        }
        QLabel[muted="true"] {
            color: %6;
            font-size: 12px;
        }
        QGroupBox {
            font-weight: 600;
            font-size: 12px;
            border: 1px solid %3;
            border-radius: 10px;
            margin-top: 10px;
            padding: 12px 10px 10px 10px;
            background-color: %2;
        }
        QGroupBox::title {
            subcontrol-origin: margin;
            left: 12px;
            padding: 0 6px;
            color: %6;
        }

        /* Modern Buttons */
        QPushButton, QToolButton {
            background-color: %7;
            color: %1;
            border: 1px solid %3;
            border-radius: 7px;
            padding: 6px 12px;
            font-weight: 500;
        }
        QPushButton:hover, QToolButton:hover {
            background-color: %4;
            border-color: %5;
        }
        QPushButton:pressed, QToolButton:pressed {
            background-color: %3;
        }
        QPushButton:checked, QToolButton:checked {
            background-color: %5;
            color: #FFFFFF;
            border-color: %5;
        }
        QToolButton::menu-indicator {
            image: none;
            width: 0px;
            height: 0px;
        }
        QPushButton[variant="primary"], QToolButton[variant="primary"] {
            background-color: %5;
            color: #FFFFFF;
            border: 1px solid %5;
            font-weight: 600;
        }
        QPushButton[variant="primary"]:hover, QToolButton[variant="primary"]:hover {
            background-color: %8;
            border-color: %8;
        }
        QPushButton[variant="success"], QToolButton[variant="success"] {
            background-color: %9;
            color: #FFFFFF;
            border: 1px solid %9;
            font-weight: 600;
        }
        QPushButton[variant="success"]:hover, QToolButton[variant="success"]:hover {
            background-color: %10;
            border-color: %10;
        }
        QPushButton[variant="danger"], QToolButton[variant="danger"] {
            background-color: %11;
            color: #FFFFFF;
            border: 1px solid %11;
            font-weight: 600;
        }
        QPushButton[variant="danger"]:hover, QToolButton[variant="danger"]:hover {
            background-color: %12;
            border-color: %12;
        }
        QPushButton[variant="ghost"], QToolButton[variant="ghost"] {
            background-color: transparent;
            border: 1px solid transparent;
        }
        QPushButton[variant="ghost"]:hover, QToolButton[variant="ghost"]:hover {
            background-color: %4;
            border-color: %3;
        }
        QPushButton[rail="true"], QToolButton[rail="true"] {
            background-color: transparent;
            border: 1px solid transparent;
            border-radius: 8px;
            padding: 8px 6px;
            font-size: 12px;
            font-weight: 600;
        }
        QPushButton[rail="true"]:hover, QToolButton[rail="true"]:hover {
            background-color: %4;
            border-color: %3;
        }
        QPushButton[rail="true"]:checked, QToolButton[rail="true"]:checked {
            background-color: %5;
            color: #FFFFFF;
        }

        /* Inputs */
        QLineEdit, QPlainTextEdit, QSpinBox, QDoubleSpinBox, QComboBox, QTimeEdit {
            background-color: %7;
            border: 1px solid %3;
            border-radius: 7px;
            padding: 5px 8px;
            color: %1;
            selection-background-color: %5;
        }
        QLineEdit:focus, QPlainTextEdit:focus, QSpinBox:focus, QDoubleSpinBox:focus, QComboBox:focus, QTimeEdit:focus {
            border: 1px solid %5;
        }
        QComboBox::drop-down {
            border: none;
            width: 22px;
        }

        /* Browser-style Tabs */
        QTabWidget::pane {
            border: none;
            background: %13;
        }
        QTabBar {
            background: %13;
        }
        QTabBar::tab {
            background-color: %14;
            color: %6;
            padding: 8px 14px;
            margin-right: 4px;
            margin-top: 4px;
            border-top-left-radius: 8px;
            border-top-right-radius: 8px;
            border: 1px solid %3;
            border-bottom: none;
            font-weight: 500;
        }
        QTabBar::tab:hover {
            background-color: %4;
            color: %1;
        }
        QTabBar::tab:selected {
            background-color: %15;
            color: %16;
            font-weight: 700;
        }

        /* Lists & Tables */
        QListWidget, QTableWidget {
            background-color: %2;
            border: 1px solid %3;
            border-radius: 8px;
            gridline-color: %3;
            outline: none;
        }
        QHeaderView::section {
            background-color: %7;
            color: %6;
            font-weight: 600;
            padding: 6px;
            border: none;
            border-bottom: 1px solid %3;
            border-right: 1px solid %3;
        }
        QListWidget::item {
            padding: 6px 8px;
            border-radius: 6px;
        }
        QListWidget::item:selected {
            background-color: %5;
            color: #FFFFFF;
        }

        /* Modern Thin Sliders */
        QSlider::groove:horizontal {
            height: 5px;
            background: %3;
            border-radius: 3px;
        }
        QSlider::sub-page:horizontal {
            background: %5;
            border-radius: 3px;
        }
        QSlider::handle:horizontal {
            background: %2;
            border: 2px solid %5;
            width: 14px;
            height: 14px;
            margin: -5px 0;
            border-radius: 8px;
        }

        /* Modern ProgressBar */
        QProgressBar {
            background-color: %7;
            border: 1px solid %3;
            border-radius: 6px;
            text-align: center;
            height: 16px;
            font-size: 11px;
        }
        QProgressBar::chunk {
            background-color: %5;
            border-radius: 5px;
        }

        /* Clean Splitters & Scrollbars */
        QSplitter::handle {
            background: transparent;
            width: 6px;
            height: 6px;
        }
        QScrollBar:vertical {
            background: transparent;
            width: 8px;
            margin: 2px;
        }
        QScrollBar::handle:vertical {
            background: %17;
            border-radius: 4px;
            min-height: 24px;
        }
        QScrollBar::add-line:vertical, QScrollBar::sub-line:vertical,
        QScrollBar::add-line:horizontal, QScrollBar::sub-line:horizontal {
            height: 0px;
            width: 0px;
        }
        QScrollBar:horizontal {
            background: transparent;
            height: 8px;
            margin: 2px;
        }
        QScrollBar::handle:horizontal {
            background: %17;
            border-radius: 4px;
            min-width: 24px;
        }
    )")
        .arg(t.text)          // %1
        .arg(t.card)          // %2
        .arg(t.border)        // %3
        .arg(t.hover)         // %4
        .arg(t.accent)        // %5
        .arg(t.muted)         // %6
        .arg(t.input)         // %7
        .arg(t.accentHover)   // %8
        .arg(t.success)       // %9
        .arg(t.successHover)  // %10
        .arg(t.danger)        // %11
        .arg(t.dangerHover)   // %12
        .arg(t.bg)            // %13
        .arg(t.tabInactive)   // %14
        .arg(t.tabActive)     // %15
        .arg(t.tabActiveText) // %16
        .arg(t.scrollHandle); // %17

    app->setStyleSheet(css);
}

} // namespace OkulToren
