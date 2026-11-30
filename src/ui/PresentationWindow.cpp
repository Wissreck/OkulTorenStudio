#include "ui/PresentationWindow.hpp"
#include "canvas/CanvasItems.hpp"

#include <QFileInfo>
#include <QKeyEvent>
#include <QMouseEvent>
#include <QPainter>
#include <QRadialGradient>
#include <QUrl>
#include <QWindow>
#include <algorithm>
#include <cmath>

namespace OkulToren {

PresentationWindow::PresentationWindow(AudioEngine* audioEngine, QWidget* parent)
    : QWidget(parent, Qt::Window), m_audio(audioEngine) {
    setWindowTitle(QStringLiteral("OkulTorenStudio — Canlı Sunum Ekranı (Projektör / Akıllı Tahta)"));
    setMouseTracking(true);
    resize(1280, 720);

    m_transitionAnim = new QVariantAnimation(this);
    m_transitionAnim->setStartValue(0.0);
    m_transitionAnim->setEndValue(1.0);
    connect(m_transitionAnim, &QVariantAnimation::valueChanged, this, [this](const QVariant& val) {
        m_transitionProgress = val.toDouble();
        update();
        emit stageStateUpdated();
    });

    m_objectAnim = new QVariantAnimation(this);
    m_objectAnim->setStartValue(0.0);
    m_objectAnim->setEndValue(1.0);
    connect(m_objectAnim, &QVariantAnimation::valueChanged, this, [this](const QVariant& val) {
        m_animStepProgress = val.toDouble();
        update();
        emit stageStateUpdated();
    });

    m_videoWidget = new QVideoWidget(this);
    m_videoWidget->hide();
    m_slideMediaPlayer = new QMediaPlayer(this);
    m_slideMediaOutput = new QAudioOutput(this);
    m_slideMediaPlayer->setAudioOutput(m_slideMediaOutput);
    m_slideMediaPlayer->setVideoOutput(m_videoWidget);
    m_slideMediaOutput->setVolume(0.95f);

    if (m_audio) {
        connect(m_audio, &AudioEngine::silenceStarted, this, [this](int total) {
            m_silenceOverlayVisible = true;
            m_silenceTotalSec = total;
            m_silenceRemSec = total;
            update();
            emit stageStateUpdated();
        });
        connect(m_audio, &AudioEngine::silenceTick, this, [this](int rem, int total) {
            m_silenceOverlayVisible = (rem > 0);
            m_silenceRemSec = rem;
            m_silenceTotalSec = total;
            update();
            emit stageStateUpdated();
        });
        connect(m_audio, &AudioEngine::silenceFinished, this, [this](bool) {
            m_silenceOverlayVisible = false;
            update();
            emit stageStateUpdated();
        });
    }
}

PresentationWindow::~PresentationWindow() {
    stopSlideMediaPlayers();
}

void PresentationWindow::setDeck(const QVector<SlideData>& slides, int startIndex) {
    m_slides = slides;
    m_transitionProgress = 1.0;
    m_prevSlideSnapshot = QImage();
    prepareSlideState(std::clamp(startIndex, 0, std::max(0, static_cast<int>(m_slides.size()) - 1)), false);
    update();
    emit stageStateUpdated();
}

void PresentationWindow::prepareSlideState(int newIndex, bool revealAll) {
    stopSlideMediaPlayers();
    m_strokes.clear();
    if (m_slides.isEmpty()) return;

    m_currentIndex = std::clamp(newIndex, 0, static_cast<int>(m_slides.size()) - 1);
    const SlideData& slide = m_slides[m_currentIndex];

    // Sort elements by zValue and assign click groups
    m_elementClickGroup.fill(-1, slide.elements.size());
    int clickCounter = 0;

    for (int i = 0; i < slide.elements.size(); ++i) {
        const auto& anim = slide.elements[i].animation;
        if (anim.type == ObjectAnimationType::None) {
            m_elementClickGroup[i] = -1; // Always visible immediately
        } else if (anim.trigger == AnimationTrigger::WithPrevious && clickCounter == 0) {
            m_elementClickGroup[i] = 0; // Animates automatically on slide entry
        } else if (anim.trigger == AnimationTrigger::WithPrevious || anim.trigger == AnimationTrigger::AfterPrevious) {
            m_elementClickGroup[i] = clickCounter;
        } else {
            ++clickCounter;
            m_elementClickGroup[i] = clickCounter;
        }
    }

    m_totalClickSteps = clickCounter;
    m_currentClickStep = revealAll ? m_totalClickSteps : 0;

    // Trigger automatic entry animations (group 0)
    bool hasEntryGroup = false;
    int maxDur = 450;
    for (int i = 0; i < slide.elements.size(); ++i) {
        if (m_elementClickGroup[i] == 0) {
            hasEntryGroup = true;
            maxDur = std::max(maxDur, slide.elements[i].animation.durationMs);
        }
    }
    if (hasEntryGroup && !revealAll) {
        m_objectAnim->stop();
        m_objectAnim->setDuration(maxDur);
        m_animStepProgress = 0.0;
        m_objectAnim->start();
    } else {
        m_animStepProgress = 1.0;
    }

    syncSlideMediaPlayers();
}

void PresentationWindow::syncSlideMediaPlayers() {
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) return;
    const SlideData& slide = m_slides[m_currentIndex];

    for (const auto& el : slide.elements) {
        if (el.type == ElementType::Media && !el.mediaPath.isEmpty() && QFileInfo::exists(el.mediaPath)) {
            m_slideMediaPlayer->setSource(QUrl::fromLocalFile(el.mediaPath));
            m_slideMediaPlayer->setLoops(el.loopMedia ? QMediaPlayer::Infinite : 1);
            if (el.mediaIsVideo) {
                m_activeVideoLogicalRect = el.rect;
                const QRectF stageRect = fittedSlideRect(rect());
                const double sx = stageRect.width() / std::max(1.0, slide.size.width());
                const double sy = stageRect.height() / std::max(1.0, slide.size.height());
                m_videoWidget->setGeometry(QRect(
                    static_cast<int>(stageRect.x() + el.rect.x() * sx),
                    static_cast<int>(stageRect.y() + el.rect.y() * sy),
                    static_cast<int>(el.rect.width() * sx),
                    static_cast<int>(el.rect.height() * sy)));
                m_videoWidget->show();
                m_videoWidget->raise();
            } else {
                m_videoWidget->hide();
            }
            m_slideMediaPlayer->play();
            return;
        }
    }
    m_videoWidget->hide();
}

void PresentationWindow::stopSlideMediaPlayers() {
    if (m_slideMediaPlayer) {
        m_slideMediaPlayer->stop();
    }
    if (m_videoWidget) {
        m_videoWidget->hide();
    }
}

void PresentationWindow::stepForward() {
    if (m_slides.isEmpty()) return;

    if (m_currentClickStep < m_totalClickSteps) {
        ++m_currentClickStep;
        int dur = 450;
        const auto& elems = m_slides[m_currentIndex].elements;
        for (int i = 0; i < elems.size(); ++i) {
            if (m_elementClickGroup.value(i, -1) == m_currentClickStep) {
                dur = std::max(dur, elems[i].animation.durationMs);
            }
        }
        m_objectAnim->stop();
        m_objectAnim->setDuration(dur);
        m_animStepProgress = 0.0;
        m_objectAnim->start();
        update();
        emit stageStateUpdated();
        return;
    }

    if (m_currentIndex + 1 < m_slides.size()) {
        jumpToSlide(m_currentIndex + 1, false);
    }
}

void PresentationWindow::stepBackward() {
    if (m_slides.isEmpty()) return;

    if (m_currentClickStep > 0) {
        --m_currentClickStep;
        m_animStepProgress = 1.0;
        update();
        emit stageStateUpdated();
        return;
    }

    if (m_currentIndex > 0) {
        jumpToSlide(m_currentIndex - 1, true);
    }
}

void PresentationWindow::jumpToSlide(int index, bool revealAllAnimations) {
    if (m_slides.isEmpty()) return;
    const int clamped = std::clamp(index, 0, static_cast<int>(m_slides.size()) - 1);
    if (clamped == m_currentIndex && m_prevSlideSnapshot.isNull()) {
        prepareSlideState(clamped, revealAllAnimations);
        update();
        emit stageStateUpdated();
        return;
    }

    const QSize snapSz(1280, 720);
    m_prevSlideSnapshot = composeCurrentSlideFrame(snapSz);
    prepareSlideState(clamped, revealAllAnimations);

    m_activeTransition = m_slides[m_currentIndex].transition;
    if (m_activeTransition != SlideTransitionType::None) {
        m_transitionAnim->stop();
        m_transitionAnim->setDuration(std::max(180, m_slides[m_currentIndex].transitionDurationMs));
        m_transitionProgress = 0.0;
        m_transitionAnim->start();
    } else {
        m_transitionProgress = 1.0;
    }

    update();
    emit stageStateUpdated();
}

void PresentationWindow::setPointerTool(StagePointerTool tool) {
    m_pointerTool = tool;
    if (tool != StagePointerTool::Laser) {
        m_laserVisible = false;
    }
    update();
    emit stageStateUpdated();
}

void PresentationWindow::setLaserNormalizedPos(const QPointF& normPos, bool visible) {
    m_laserNormPos = normPos;
    m_laserVisible = visible;
    update();
    emit stageStateUpdated();
}

void PresentationWindow::beginRemoteStroke(const QPointF& normPos) {
    NormalizedInkStroke st;
    if (m_pointerTool == StagePointerTool::Highlighter) {
        st.color = QColor(250, 225, 35, 130);
        st.widthNorm = 0.018;
    } else {
        st.color = QColor(239, 45, 56, 240);
        st.widthNorm = 0.0045;
    }
    st.pointsNorm.append(normPos);
    m_strokes.append(st);
    update();
    emit stageStateUpdated();
}

void PresentationWindow::appendRemoteStroke(const QPointF& normPos) {
    if (m_strokes.isEmpty()) {
        beginRemoteStroke(normPos);
        return;
    }
    m_strokes.last().pointsNorm.append(normPos);
    update();
    emit stageStateUpdated();
}

void PresentationWindow::endRemoteStroke() {
    update();
    emit stageStateUpdated();
}

void PresentationWindow::clearAnnotations() {
    m_strokes.clear();
    update();
    emit stageStateUpdated();
}

void PresentationWindow::setBlackoutMode(int mode) {
    m_blackoutMode = (m_blackoutMode == mode) ? 0 : mode;
    update();
    emit stageStateUpdated();
}

void PresentationWindow::setLowerThirdBanner(const QString& text) {
    m_lowerThirdText = text.trimmed();
    update();
    emit stageStateUpdated();
}

void PresentationWindow::showOnTargetScreen(QScreen* screenOrNullForWindowed) {
    if (screenOrNullForWindowed) {
        showNormal();
        if (windowHandle()) {
            windowHandle()->setScreen(screenOrNullForWindowed);
        }
        setGeometry(screenOrNullForWindowed->geometry());
        showFullScreen();
    } else {
        showNormal();
        resize(960, 540);
        show();
        raise();
    }
}

QImage PresentationWindow::composeCurrentSlideFrame(const QSize& pixelSize) const {
    QImage img(pixelSize, QImage::Format_ARGB32_Premultiplied);
    img.fill(Qt::black);
    if (m_currentIndex < 0 || m_currentIndex >= m_slides.size()) {
        return img;
    }

    const SlideData& slide = m_slides[m_currentIndex];
    QPainter painter(&img);
    painter.setRenderHint(QPainter::Antialiasing, true);
    painter.setRenderHint(QPainter::TextAntialiasing, true);
    painter.setRenderHint(QPainter::SmoothPixmapTransform, true);

    const double sx = static_cast<double>(pixelSize.width()) / std::max(1.0, slide.size.width());
    const double sy = static_cast<double>(pixelSize.height()) / std::max(1.0, slide.size.height());
    painter.scale(sx, sy);

    CanvasRenderer::paintBackground(&painter, QRectF(0, 0, slide.size.width(), slide.size.height()), slide.background);

    // Pair indices with zValue so m_elementClickGroup aligns accurately
    QVector<int> order(slide.elements.size());
    for (int i = 0; i < order.size(); ++i) order[i] = i;
    std::stable_sort(order.begin(), order.end(), [&](int a, int b) {
        return slide.elements[a].zValue < slide.elements[b].zValue;
    });

    for (int idx : order) {
        const CanvasElementData& el = slide.elements[idx];
        if (!el.visible) continue;

        const int grp = m_elementClickGroup.value(idx, -1);
        if (grp > m_currentClickStep) {
            continue; // Not yet revealed
        }

        CanvasElementData drawEl = el;
        QPointF animOffset(0.0, 0.0);
        double animScale = 1.0;

        if (grp == m_currentClickStep && m_animStepProgress < 0.999 && el.animation.type != ObjectAnimationType::None) {
            const double p = std::clamp(m_animStepProgress, 0.0, 1.0);
            const double ease = 1.0 - std::pow(1.0 - p, 3.0); // Cubic ease-out
            switch (el.animation.type) {
                case ObjectAnimationType::Appear:
                    drawEl.opacity *= (p > 0.05 ? 1.0 : 0.0);
                    break;
                case ObjectAnimationType::FadeIn:
                    drawEl.opacity *= ease;
                    break;
                case ObjectAnimationType::FlyInLeft:
                    drawEl.opacity *= ease;
                    animOffset.setX(-(1.0 - ease) * 420.0);
                    break;
                case ObjectAnimationType::FlyInBottom:
                    drawEl.opacity *= ease;
                    animOffset.setY((1.0 - ease) * 280.0);
                    break;
                case ObjectAnimationType::ZoomIn:
                    drawEl.opacity *= ease;
                    animScale = 0.35 + 0.65 * ease;
                    break;
                case ObjectAnimationType::None:
                    break;
            }
        }

        painter.save();
        const QRectF targetBox = drawEl.rect.translated(animOffset);
        const QPointF c = targetBox.center();
        painter.translate(c);
        if (std::abs(drawEl.rotation) > 0.01) painter.rotate(drawEl.rotation);
        if (std::abs(animScale - 1.0) > 0.005) painter.scale(animScale, animScale);
        painter.translate(-c);

        CanvasRenderer::paintElement(&painter, drawEl, targetBox, false);
        painter.restore();
    }

    return img;
}

QRectF PresentationWindow::fittedSlideRect(const QRectF& bounds) const {
    double aspect = 16.0 / 9.0;
    if (m_currentIndex >= 0 && m_currentIndex < m_slides.size() && m_slides[m_currentIndex].size.height() > 1.0) {
        aspect = m_slides[m_currentIndex].size.width() / m_slides[m_currentIndex].size.height();
    }

    double w = bounds.width();
    double h = w / aspect;
    if (h > bounds.height()) {
        h = bounds.height();
        w = h * aspect;
    }
    return QRectF(bounds.x() + (bounds.width() - w) * 0.5,
                  bounds.y() + (bounds.height() - h) * 0.5,
                  w, h);
}

void PresentationWindow::paintStageInto(QPainter* painter, const QRectF& targetRect) const {
    painter->fillRect(targetRect, Qt::black);

    if (m_blackoutMode == 1) {
        painter->fillRect(targetRect, Qt::black);
        return;
    }
    if (m_blackoutMode == 2) {
        painter->fillRect(targetRect, Qt::white);
        return;
    }

    const QRectF stage = fittedSlideRect(targetRect);
    const QSize framePx(std::max(320, static_cast<int>(stage.width())),
                        std::max(180, static_cast<int>(stage.height())));
    const QImage curImg = composeCurrentSlideFrame(framePx);

    // Transition blending
    if (m_transitionProgress < 0.999 && !m_prevSlideSnapshot.isNull()) {
        const double p = std::clamp(m_transitionProgress, 0.0, 1.0);
        painter->save();
        painter->setClipRect(stage);
        switch (m_activeTransition) {
            case SlideTransitionType::Fade:
                painter->drawImage(stage, m_prevSlideSnapshot);
                painter->setOpacity(p);
                painter->drawImage(stage, curImg);
                break;
            case SlideTransitionType::PushLeft: {
                const double dx = stage.width() * p;
                painter->drawImage(stage.translated(-dx, 0.0), m_prevSlideSnapshot);
                painter->drawImage(stage.translated(stage.width() - dx, 0.0), curImg);
                break;
            }
            case SlideTransitionType::PushUp: {
                const double dy = stage.height() * p;
                painter->drawImage(stage.translated(0.0, -dy), m_prevSlideSnapshot);
                painter->drawImage(stage.translated(0.0, stage.height() - dy), curImg);
                break;
            }
            case SlideTransitionType::WipeRight: {
                painter->drawImage(stage, m_prevSlideSnapshot);
                painter->setClipRect(QRectF(stage.x(), stage.y(), stage.width() * p, stage.height()));
                painter->drawImage(stage, curImg);
                break;
            }
            case SlideTransitionType::ZoomIn: {
                painter->drawImage(stage, m_prevSlideSnapshot);
                painter->setOpacity(p);
                const double sc = 0.65 + 0.35 * p;
                const QRectF zRect(
                    stage.center().x() - stage.width() * sc * 0.5,
                    stage.center().y() - stage.height() * sc * 0.5,
                    stage.width() * sc, stage.height() * sc);
                painter->drawImage(zRect, curImg);
                break;
            }
            case SlideTransitionType::None:
                painter->drawImage(stage, curImg);
                break;
        }
        painter->restore();
    } else {
        painter->drawImage(stage, curImg);
    }

    // Live Ink Annotations
    painter->save();
    painter->setRenderHint(QPainter::Antialiasing, true);
    painter->setClipRect(stage);
    for (const auto& stroke : m_strokes) {
        if (stroke.pointsNorm.isEmpty()) continue;
        QPen pen(stroke.color, std::max(2.0, stroke.widthNorm * stage.width()), Qt::SolidLine, Qt::RoundCap, Qt::RoundJoin);
        painter->setPen(pen);
        if (stroke.pointsNorm.size() == 1) {
            const QPointF pt(stage.x() + stroke.pointsNorm[0].x() * stage.width(),
                             stage.y() + stroke.pointsNorm[0].y() * stage.height());
            painter->drawPoint(pt);
        } else {
            QPainterPath path;
            path.moveTo(stage.x() + stroke.pointsNorm[0].x() * stage.width(),
                        stage.y() + stroke.pointsNorm[0].y() * stage.height());
            for (int i = 1; i < stroke.pointsNorm.size(); ++i) {
                path.lineTo(stage.x() + stroke.pointsNorm[i].x() * stage.width(),
                            stage.y() + stroke.pointsNorm[i].y() * stage.height());
            }
            painter->drawPath(path);
        }
    }

    // Laser Pointer Halo
    if (m_laserVisible) {
        const QPointF lp(stage.x() + m_laserNormPos.x() * stage.width(),
                         stage.y() + m_laserNormPos.y() * stage.height());
        const double haloR = std::max(14.0, stage.width() * 0.016);
        QRadialGradient rg(lp, haloR);
        rg.setColorAt(0.0, QColor(255, 255, 255, 255));
        rg.setColorAt(0.32, QColor(255, 30, 45, 240));
        rg.setColorAt(1.0, QColor(255, 0, 20, 0));
        painter->setPen(Qt::NoPen);
        painter->setBrush(rg);
        painter->drawEllipse(lp, haloR, haloR);
    }

    // Lower-Third Live Ceremony Banner (Alt Bant Duyuru)
    if (!m_lowerThirdText.isEmpty()) {
        const double bh = std::max(44.0, stage.height() * 0.095);
        const QRectF barRect(stage.x() + stage.width() * 0.04,
                             stage.bottom() - bh - stage.height() * 0.035,
                             stage.width() * 0.92, bh);
        painter->setBrush(QColor(15, 23, 42, 228));
        painter->setPen(QPen(QColor(245, 195, 75), 2.5));
        painter->drawRoundedRect(barRect, 8.0, 8.0);

        // Red Turkish ribbon accent on left
        painter->setBrush(QColor(220, 38, 38));
        painter->setPen(Qt::NoPen);
        painter->drawRoundedRect(QRectF(barRect.x(), barRect.y(), 14.0, barRect.height()), 4.0, 4.0);

        QFont f(QStringLiteral("DejaVu Sans"));
        f.setPixelSize(std::max(14, static_cast<int>(bh * 0.44)));
        f.setBold(true);
        painter->setFont(f);
        painter->setPen(Qt::white);
        painter->drawText(barRect.adjusted(28.0, 4.0, -20.0, -4.0), Qt::AlignVCenter | Qt::AlignLeft, m_lowerThirdText);
    }

    // Moment of Silence (Saygı Duruşu) Visual Countdown Badge
    if (m_silenceOverlayVisible && m_silenceRemSec > 0) {
        const double cw = stage.width() * 0.34;
        const double ch = stage.height() * 0.14;
        const QRectF badge(stage.right() - cw - stage.width() * 0.03,
                           stage.top() + stage.height() * 0.03,
                           cw, ch);
        painter->setBrush(QColor(12, 16, 24, 225));
        painter->setPen(QPen(QColor(239, 68, 68), 2.5));
        painter->drawRoundedRect(badge, 10.0, 10.0);

        const int mm = m_silenceRemSec / 60;
        const int ss = m_silenceRemSec % 60;
        const QString txt = QStringLiteral("SAYGI DURUŞU   %1:%2")
                                .arg(mm, 2, 10, QLatin1Char('0'))
                                .arg(ss, 2, 10, QLatin1Char('0'));
        QFont cf(QStringLiteral("DejaVu Sans"));
        cf.setPixelSize(std::max(16, static_cast<int>(ch * 0.38)));
        cf.setBold(true);
        painter->setFont(cf);
        painter->setPen(QColor(252, 211, 77));
        painter->drawText(badge, Qt::AlignCenter, txt);
    }

    painter->restore();
}

QImage PresentationWindow::captureCurrentStageImage(const QSize& targetSize) const {
    QImage out(targetSize, QImage::Format_ARGB32_Premultiplied);
    out.fill(Qt::black);
    QPainter p(&out);
    paintStageInto(&p, QRectF(0, 0, targetSize.width(), targetSize.height()));
    return out;
}

void PresentationWindow::paintEvent(QPaintEvent* /*event*/) {
    QPainter painter(this);
    paintStageInto(&painter, rect());
}

QPointF PresentationWindow::widgetPosToNormalized(const QPointF& pos) const {
    const QRectF stage = fittedSlideRect(rect());
    if (stage.width() <= 1.0 || stage.height() <= 1.0) return QPointF(0.5, 0.5);
    return QPointF(
        std::clamp((pos.x() - stage.x()) / stage.width(), 0.0, 1.0),
        std::clamp((pos.y() - stage.y()) / stage.height(), 0.0, 1.0));
}

void PresentationWindow::mousePressEvent(QMouseEvent* event) {
    if (event->button() == Qt::LeftButton) {
        if (m_pointerTool == StagePointerTool::RedPen || m_pointerTool == StagePointerTool::Highlighter) {
            m_drawingLocal = true;
            beginRemoteStroke(widgetPosToNormalized(event->position()));
            event->accept();
            return;
        }
        if (m_pointerTool == StagePointerTool::None) {
            stepForward();
            event->accept();
            return;
        }
    } else if (event->button() == Qt::RightButton) {
        stepBackward();
        event->accept();
        return;
    }
    QWidget::mousePressEvent(event);
}

void PresentationWindow::mouseMoveEvent(QMouseEvent* event) {
    const QPointF norm = widgetPosToNormalized(event->position());
    if (m_pointerTool == StagePointerTool::Laser) {
        setLaserNormalizedPos(norm, true);
    } else if (m_drawingLocal && (m_pointerTool == StagePointerTool::RedPen || m_pointerTool == StagePointerTool::Highlighter)) {
        appendRemoteStroke(norm);
    }
    QWidget::mouseMoveEvent(event);
}

void PresentationWindow::mouseReleaseEvent(QMouseEvent* event) {
    if (m_drawingLocal) {
        m_drawingLocal = false;
        endRemoteStroke();
    }
    QWidget::mouseReleaseEvent(event);
}

void PresentationWindow::resizeEvent(QResizeEvent* event) {
    QWidget::resizeEvent(event);
    if (m_videoWidget && m_videoWidget->isVisible() && m_currentIndex >= 0 && m_currentIndex < m_slides.size()) {
        const SlideData& slide = m_slides[m_currentIndex];
        const QRectF stageRect = fittedSlideRect(rect());
        const double sx = stageRect.width() / std::max(1.0, slide.size.width());
        const double sy = stageRect.height() / std::max(1.0, slide.size.height());
        m_videoWidget->setGeometry(QRect(
            static_cast<int>(stageRect.x() + m_activeVideoLogicalRect.x() * sx),
            static_cast<int>(stageRect.y() + m_activeVideoLogicalRect.y() * sy),
            static_cast<int>(m_activeVideoLogicalRect.width() * sx),
            static_cast<int>(m_activeVideoLogicalRect.height() * sy)));
    }
}

void PresentationWindow::keyPressEvent(QKeyEvent* event) {
    switch (event->key()) {
        case Qt::Key_Right:
        case Qt::Key_Down:
        case Qt::Key_Space:
        case Qt::Key_PageDown:
        case Qt::Key_Return:
            stepForward();
            event->accept();
            return;
        case Qt::Key_Left:
        case Qt::Key_Up:
        case Qt::Key_PageUp:
        case Qt::Key_Backspace:
            stepBackward();
            event->accept();
            return;
        case Qt::Key_B:
            setBlackoutMode(1);
            event->accept();
            return;
        case Qt::Key_W:
            setBlackoutMode(2);
            event->accept();
            return;
        case Qt::Key_C:
        case Qt::Key_E:
            clearAnnotations();
            event->accept();
            return;
        case Qt::Key_Escape:
            close();
            emit escapePressed();
            event->accept();
            return;
        default:
            break;
    }
    QWidget::keyPressEvent(event);
}

} // namespace OkulToren
