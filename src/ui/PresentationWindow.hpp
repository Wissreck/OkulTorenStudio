#pragma once

#include "audio/AudioEngine.hpp"
#include "models/DocumentModels.hpp"

#include <QAudioOutput>
#include <QImage>
#include <QMediaPlayer>
#include <QPointF>
#include <QScreen>
#include <QVariantAnimation>
#include <QVector>
#include <QVideoWidget>
#include <QWidget>

namespace OkulToren {

enum class StagePointerTool {
    None = 0,
    Laser,
    RedPen,
    Highlighter
};

struct NormalizedInkStroke {
    QColor color;
    double widthNorm = 0.004;
    QVector<QPointF> pointsNorm; // 0..1 coordinates
};

class PresentationWindow : public QWidget {
    Q_OBJECT
public:
    explicit PresentationWindow(AudioEngine* audioEngine, QWidget* parent = nullptr);
    ~PresentationWindow() override;

    void setDeck(const QVector<SlideData>& slides, int startIndex = 0);
    int currentSlideIndex() const { return m_currentIndex; }
    int slideCount() const { return m_slides.size(); }

    int currentAnimationStep() const { return m_currentClickStep; }
    int totalAnimationStepsOnSlide() const { return m_totalClickSteps; }

    // Navigation (advances OnClick animations first, then next slide)
    void stepForward();
    void stepBackward();
    void jumpToSlide(int index, bool revealAllAnimations = false);

    // Stage tools (controlled either locally on smartboard or remotely from PresenterWindow)
    void setPointerTool(StagePointerTool tool);
    StagePointerTool pointerTool() const { return m_pointerTool; }

    void setLaserNormalizedPos(const QPointF& normPos, bool visible);
    void beginRemoteStroke(const QPointF& normPos);
    void appendRemoteStroke(const QPointF& normPos);
    void endRemoteStroke();
    void clearAnnotations();

    void setBlackoutMode(int mode); // 0=normal, 1=black, 2=white
    int blackoutMode() const { return m_blackoutMode; }

    void setLowerThirdBanner(const QString& text);
    QString lowerThirdBanner() const { return m_lowerThirdText; }

    void showOnTargetScreen(QScreen* screenOrNullForWindowed);

    QImage captureCurrentStageImage(const QSize& targetSize) const;

signals:
    void stageStateUpdated();
    void escapePressed();

protected:
    void paintEvent(QPaintEvent* event) override;
    void keyPressEvent(QKeyEvent* event) override;
    void mousePressEvent(QMouseEvent* event) override;
    void mouseMoveEvent(QMouseEvent* event) override;
    void mouseReleaseEvent(QMouseEvent* event) override;
    void resizeEvent(QResizeEvent* event) override;

private:
    void prepareSlideState(int newIndex, bool revealAll);
    QImage composeCurrentSlideFrame(const QSize& pixelSize) const;
    void paintStageInto(QPainter* painter, const QRectF& targetRect) const;
    QRectF fittedSlideRect(const QRectF& bounds) const;
    QPointF widgetPosToNormalized(const QPointF& pos) const;
    void syncSlideMediaPlayers();
    void stopSlideMediaPlayers();

    AudioEngine* m_audio = nullptr;
    QVector<SlideData> m_slides;
    int m_currentIndex = 0;

    // Object animation step tracking
    QVector<int> m_elementClickGroup; // -1 = initial visible, 1..K = click step index
    int m_totalClickSteps = 0;
    int m_currentClickStep = 0;
    double m_animStepProgress = 1.0;
    QVariantAnimation* m_objectAnim = nullptr;

    // Slide transition state
    QImage m_prevSlideSnapshot;
    SlideTransitionType m_activeTransition = SlideTransitionType::None;
    double m_transitionProgress = 1.0;
    QVariantAnimation* m_transitionAnim = nullptr;

    // Laser, ink, blackout, lower-third, silence overlay
    StagePointerTool m_pointerTool = StagePointerTool::None;
    QPointF m_laserNormPos = QPointF(0.5, 0.5);
    bool m_laserVisible = false;
    QVector<NormalizedInkStroke> m_strokes;
    bool m_drawingLocal = false;

    int m_blackoutMode = 0; // 0=off, 1=black, 2=white
    QString m_lowerThirdText;
    bool m_silenceOverlayVisible = false;
    int m_silenceRemSec = 0;
    int m_silenceTotalSec = 0;

    // Slide embedded video/audio
    QVideoWidget* m_videoWidget = nullptr;
    QMediaPlayer* m_slideMediaPlayer = nullptr;
    QAudioOutput* m_slideMediaOutput = nullptr;
    QRectF m_activeVideoLogicalRect;
};

} // namespace OkulToren
