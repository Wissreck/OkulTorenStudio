#pragma once

#include "audio/AudioEngine.hpp"
#include "models/DocumentModels.hpp"
#include "ui/PresentationWindow.hpp"

#include <QComboBox>
#include <QElapsedTimer>
#include <QLabel>
#include <QLineEdit>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QTimer>
#include <QWidget>

namespace OkulToren {

class PresenterStageMirrorWidget : public QWidget {
    Q_OBJECT
public:
    explicit PresenterStageMirrorWidget(PresentationWindow* stageWindow, QWidget* parent = nullptr);

protected:
    void paintEvent(QPaintEvent* event) override;
    void mousePressEvent(QMouseEvent* event) override;
    void mouseMoveEvent(QMouseEvent* event) override;
    void mouseReleaseEvent(QMouseEvent* event) override;
    void leaveEvent(QEvent* event) override;

private:
    QRectF fittedPreviewRect() const;
    QPointF mapToStageNormalized(const QPointF& localPos) const;

    PresentationWindow* m_stage = nullptr;
    bool m_drawing = false;
};

class PresenterWindow : public QWidget {
    Q_OBJECT
public:
    explicit PresenterWindow(
        AudioEngine* audioEngine,
        PresentationWindow* presentationWindow,
        QWidget* parent = nullptr);

    void launchSession(
        const QVector<SlideData>& slides,
        int startSlideIndex,
        const QString& anthemFilePath);

    void applyExternalCue(int slideIndex, const QString& lowerThird, const QString& prompterOverride);

protected:
    void closeEvent(QCloseEvent* event) override;
    void keyPressEvent(QKeyEvent* event) override;

private slots:
    void refreshPresenterUi();
    void applyTargetDisplaySelection();

private:
    AudioEngine* m_audio = nullptr;
    PresentationWindow* m_stage = nullptr;
    QVector<SlideData> m_slides;
    QString m_anthemPath;
    QString m_prompterOverride;
    int m_notesFontPx = 22;
    bool m_updatingCombo = false;

    QComboBox* m_screenSelector = nullptr;
    QComboBox* m_slideJumpCombo = nullptr;
    QLabel* m_slideCounterLabel = nullptr;
    QLabel* m_elapsedTimerLabel = nullptr;

    PresenterStageMirrorWidget* m_liveMirror = nullptr;
    QLabel* m_nextSlideThumb = nullptr;
    QPlainTextEdit* m_prompterView = nullptr;
    QLineEdit* m_lowerThirdEdit = nullptr;

    QPushButton* m_btnLaser = nullptr;
    QPushButton* m_btnRedPen = nullptr;
    QPushButton* m_btnHighlighter = nullptr;

    QElapsedTimer m_elapsed;
    QTimer* m_uiClockTimer = nullptr;
};

} // namespace OkulToren
