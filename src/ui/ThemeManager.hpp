#pragma once

#include <QApplication>
#include <QColor>
#include <QString>

namespace OkulToren {

enum class AppTheme {
    CleanLight = 0,
    DarkStudio,
    OceanSlate,
    WarmPaper
};

class ThemeManager {
public:
    static void applyTheme(QApplication* app, AppTheme theme);
    static AppTheme currentTheme();
    static QColor canvasSurroundColor();
    static QString themeDisplayName(AppTheme theme);

private:
    static AppTheme s_currentTheme;
};

} // namespace OkulToren
