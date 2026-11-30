#pragma once

#include <QApplication>
#include <QString>

namespace OkulToren {

enum class AppTheme {
    CleanLight = 0,
    DarkStudio,
    SoftSlateBlue,
    WarmPaper
};

class ThemeManager {
public:
    static void applyTheme(QApplication* app, AppTheme theme);
    static QString themeDisplayName(AppTheme theme);
};

} // namespace OkulToren
