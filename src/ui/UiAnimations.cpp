#include "ui/UiAnimations.hpp"

#include <QEasingCurve>
#include <QPainter>
#include <QPointer>
#include <QPropertyAnimation>
#include <QTimer>
#include <QVariantAnimation>
#include <algorithm>

namespace OkulToren {

namespace {

// Lightweight translucent overlay that smoothly reveals a widget without attaching
// QGraphicsOpacityEffect to complex widgets (QGraphicsView / QScrollArea).
class RevealOverlay : public QWidget {
public:
    explicit RevealOverlay(QWidget* parent, int durationMs)
        : QWidget(parent) {
        setAttribute(Qt::WA_TransparentForMouseEvents, true);
        setAttribute(Qt::WA_NoSystemBackground, true);
        setGeometry(parent->rect());
        show();
        raise();

        m_anim = new QVariantAnimation(this);
        m_anim->setDuration(durationMs);
        m_anim->setStartValue(0.85);
        m_anim->setEndValue(0.0);
        m_anim->setEasingCurve(QEasingCurve::OutCubic);
        connect(m_anim, &QVariantAnimation::valueChanged, this, [this](const QVariant& v) {
            m_alpha = v.toDouble();
            if (parentWidget()) {
                setGeometry(parentWidget()->rect());
            }
            update();
        });
        connect(m_anim, &QVariantAnimation::finished, this, [this]() {
            hide();
            deleteLater();
        });
        m_anim->start();
    }

protected:
    void paintEvent(QPaintEvent* /*event*/) override {
        if (m_alpha <= 0.005) return;
        QPainter p(this);
        QColor c = palette().window().color();
        c.setAlphaF(std::clamp(m_alpha, 0.0, 1.0));
        p.fillRect(rect(), c);
    }

    void hideEvent(QHideEvent* event) override {
        if (m_anim && m_anim->state() == QAbstractAnimation::Running) {
            m_anim->stop();
            deleteLater();
        }
        QWidget::hideEvent(event);
    }

private:
    QVariantAnimation* m_anim = nullptr;
    double m_alpha = 0.85;
};

} // namespace

void UiAnimations::fadeIn(QWidget* widget, int durationMs) {
    if (!widget || !widget->isVisible()) return;
    new RevealOverlay(widget, durationMs);
}

void UiAnimations::staggerFadeIn(const QList<QWidget*>& widgets, int stepDelayMs, int durationMs) {
    for (int i = 0; i < widgets.size(); ++i) {
        QPointer<QWidget> w(widgets[i]);
        if (!w) continue;
        const int delay = i * stepDelayMs;
        QTimer::singleShot(delay, w, [w, durationMs]() {
            if (w && w->isVisible()) {
                new RevealOverlay(w, durationMs);
            }
        });
    }
}

void UiAnimations::animateDrawer(QWidget* drawer, bool show, int expandedMaxHeight, int durationMs) {
    if (!drawer) return;
    QPointer<QWidget> target(drawer);

    if (show) {
        if (drawer->isVisible() && drawer->maximumHeight() >= expandedMaxHeight) return;
        drawer->setMaximumHeight(0);
        drawer->setVisible(true);

        auto* anim = new QPropertyAnimation(drawer, "maximumHeight", drawer);
        anim->setDuration(durationMs);
        anim->setStartValue(0);
        anim->setEndValue(expandedMaxHeight);
        anim->setEasingCurve(QEasingCurve::OutCubic);
        anim->start(QAbstractAnimation::DeleteWhenStopped);
    } else {
        if (!drawer->isVisible()) return;
        const int curH = std::max(1, drawer->height());
        auto* anim = new QPropertyAnimation(drawer, "maximumHeight", drawer);
        anim->setDuration(durationMs);
        anim->setStartValue(curH);
        anim->setEndValue(0);
        anim->setEasingCurve(QEasingCurve::InCubic);
        QObject::connect(anim, &QPropertyAnimation::finished, drawer, [target, expandedMaxHeight]() {
            if (target) {
                target->setVisible(false);
                target->setMaximumHeight(expandedMaxHeight);
            }
        });
        anim->start(QAbstractAnimation::DeleteWhenStopped);
    }
}

HoverCardFrame::HoverCardFrame(QWidget* parent)
    : QFrame(parent) {
    setProperty("card", true);
    setMouseTracking(true);
}

void HoverCardFrame::enterEvent(QEnterEvent* event) {
    QFrame::enterEvent(event);
    setStyleSheet(QStringLiteral(
        "QFrame[card=\"true\"] { border: 1.5px solid #2563EB; border-radius: 10px; }"));
}

void HoverCardFrame::leaveEvent(QEvent* event) {
    QFrame::leaveEvent(event);
    setStyleSheet(QString());
}

} // namespace OkulToren
