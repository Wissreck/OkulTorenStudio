#pragma once

#include <QFrame>
#include <QList>
#include <QWidget>

namespace OkulToren {

class UiAnimations {
public:
    // Smooth opacity fade-in that removes QGraphicsOpacityEffect upon completion (zero ongoing overhead).
    static void fadeIn(QWidget* widget, int durationMs = 180);

    // Staggered entrance fade-in for a group of cards (e.g. HomePanel cards).
    static void staggerFadeIn(const QList<QWidget*>& widgets, int stepDelayMs = 38, int durationMs = 190);

    // Smooth vertical slide open/close animation for collapsible drawers/bars.
    static void animateDrawer(QWidget* drawer, bool show, int expandedMaxHeight, int durationMs = 185);
};

// Elevated card frame with smooth hover highlight for HomePanel action cards.
class HoverCardFrame : public QFrame {
    Q_OBJECT
public:
    explicit HoverCardFrame(QWidget* parent = nullptr);

protected:
    void enterEvent(QEnterEvent* event) override;
    void leaveEvent(QEvent* event) override;
};

} // namespace OkulToren
