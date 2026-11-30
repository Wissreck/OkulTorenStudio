#include "ui/PresenterWindow.hpp"
#include "canvas/CanvasItems.hpp"

#include <QCloseEvent>
#include <QGuiApplication>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QKeyEvent>
#include <QMouseEvent>
#include <QPainter>
#include <QPixmap>
#include <QSplitter>
#include <QTime>
#include <QVBoxLayout>
#include <algorithm>

namespace OkulToren {

// ============================================================================
// PresenterStageMirrorWidget
// ============================================================================

PresenterStageMirrorWidget::PresenterStageMirrorWidget(PresentationWindow* stageWindow, QWidget* parent)
    : QWidget(parent), m_stage(stageWindow) {
    setMinimumSize(460, 260);
    setMouseTracking(true);
    if (m_stage) {
        connect(m_stage, &PresentationWindow::stageStateUpdated, this, QOverload<>::of(&QWidget::update));
    }
}

QRectF PresenterStageMirrorWidget::fittedPreviewRect() const {
    const double aspect = 16.0 / 9.0;
    double w = width();
    double h = w / aspect;
    if (h > height()) {
        h = height();
        w = h * aspect;
    }
    return QRectF((width() - w) * 0.5, (height() - h) * 0.5, w, h);
}

QPointF PresenterStageMirrorWidget::mapToStageNormalized(const QPointF& localPos) const {
    const QRectF r = fittedPreviewRect();
    if (r.width() <= 1.0 || r.height() <= 1.0) return QPointF(0.5, 0.5);
    return QPointF(
        std::clamp((localPos.x() - r.x()) / r.width(), 0.0, 1.0),
        std::clamp((localPos.y() - r.y()) / r.height(), 0.0, 1.0));
}

void PresenterStageMirrorWidget::paintEvent(QPaintEvent* /*event*/) {
    QPainter painter(this);
    painter.fillRect(rect(), QColor(12, 15, 22));
    if (!m_stage) return;

    const QRectF target = fittedPreviewRect();
    const QImage stageImg = m_stage->captureCurrentStageImage(QSize(
        std::max(320, static_cast<int>(target.width())),
        std::max(180, static_cast<int>(target.height()))));
    painter.drawImage(target, stageImg);

    painter.setPen(QPen(QColor(56, 189, 248), 2.0));
    painter.setBrush(Qt::NoBrush);
    painter.drawRect(target);
}

void PresenterStageMirrorWidget::mousePressEvent(QMouseEvent* event) {
    if (!m_stage) return;
    const StagePointerTool tool = m_stage->pointerTool();
    if (event->button() == Qt::LeftButton && (tool == StagePointerTool::RedPen || tool == StagePointerTool::Highlighter)) {
        m_drawing = true;
        m_stage->beginRemoteStroke(mapToStageNormalized(event->position()));
        event->accept();
        return;
    }
    if (event->button() == Qt::LeftButton && tool == StagePointerTool::None) {
        m_stage->stepForward();
        event->accept();
        return;
    }
    QWidget::mousePressEvent(event);
}

void PresenterStageMirrorWidget::mouseMoveEvent(QMouseEvent* event) {
    if (!m_stage) return;
    const QPointF norm = mapToStageNormalized(event->position());
    const StagePointerTool tool = m_stage->pointerTool();
    if (tool == StagePointerTool::Laser) {
        m_stage->setLaserNormalizedPos(norm, true);
    } else if (m_drawing && (tool == StagePointerTool::RedPen || tool == StagePointerTool::Highlighter)) {
        m_stage->appendRemoteStroke(norm);
    }
    QWidget::mouseMoveEvent(event);
}

void PresenterStageMirrorWidget::mouseReleaseEvent(QMouseEvent* event) {
    if (m_drawing && m_stage) {
        m_drawing = false;
        m_stage->endRemoteStroke();
    }
    QWidget::mouseReleaseEvent(event);
}

void PresenterStageMirrorWidget::leaveEvent(QEvent* event) {
    if (m_stage && m_stage->pointerTool() == StagePointerTool::Laser) {
        m_stage->setLaserNormalizedPos(QPointF(0.5, 0.5), false);
    }
    QWidget::leaveEvent(event);
}

// ============================================================================
// PresenterWindow
// ============================================================================

PresenterWindow::PresenterWindow(
    AudioEngine* audioEngine,
    PresentationWindow* presentationWindow,
    QWidget* parent)
    : QWidget(parent, Qt::Window), m_audio(audioEngine), m_stage(presentationWindow) {
    setWindowTitle(QStringLiteral("OkulTorenStudio — Sunucu Kontrol Ekranı (Öğretmen / Operatör Paneli)"));
    resize(1220, 760);

    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(10, 10, 10, 10);
    root->setSpacing(8);

    // Top Control Bar: Screen Target + Elapsed Timer + Slide Counter + End Show
    auto* topBar = new QFrame(this);
    topBar->setStyleSheet(QStringLiteral("QFrame { background-color: #111827; border-radius: 6px; }"));
    auto* topH = new QHBoxLayout(topBar);
    topH->setContentsMargins(10, 6, 10, 6);

    m_screenSelector = new QComboBox(topBar);
    const auto screens = QGuiApplication::screens();
    m_screenSelector->addItem(QStringLiteral("Pencereli / Tek Ekran Yan Yana Test Modu"), -1);
    for (int i = 0; i < screens.size(); ++i) {
        m_screenSelector->addItem(
            QStringLiteral("Tam Ekran Yansıt: Ekran %1 (%2 - %3x%4)")
                .arg(i + 1)
                .arg(screens[i]->name())
                .arg(screens[i]->size().width())
                .arg(screens[i]->size().height()),
            i);
    }
    if (screens.size() > 1) {
        m_screenSelector->setCurrentIndex(2); // Default to 2nd screen (projector/smartboard) if connected!
    }

    m_slideJumpCombo = new QComboBox(topBar);
    m_slideCounterLabel = new QLabel(QStringLiteral("Slayt 1 / 1"), topBar);
    m_slideCounterLabel->setStyleSheet(QStringLiteral("font-size: 16px; font-weight: bold; color: #38BDF8;"));

    m_elapsedTimerLabel = new QLabel(QStringLiteral("Süre: 00:00  |  Saat: --:--:--"), topBar);
    m_elapsedTimerLabel->setStyleSheet(QStringLiteral("font-size: 16px; font-weight: bold; color: #FBBF24;"));

    auto* btnEndShow = new QPushButton(QStringLiteral("✕ Sunumu Kapat (Esc)"), topBar);
    btnEndShow->setStyleSheet(QStringLiteral("background-color: #DC2626; color: white; font-weight: bold; padding: 6px 12px; border-radius: 5px;"));

    topH->addWidget(new QLabel(QStringLiteral("Sunum Ekranı Hedefi:"), topBar));
    topH->addWidget(m_screenSelector);
    topH->addSpacing(12);
    topH->addWidget(new QLabel(QStringLiteral("Hızlı Geçiş:"), topBar));
    topH->addWidget(m_slideJumpCombo);
    topH->addWidget(m_slideCounterLabel);
    topH->addStretch(1);
    topH->addWidget(m_elapsedTimerLabel);
    topH->addSpacing(12);
    topH->addWidget(btnEndShow);
    root->addWidget(topBar);

    // Center Split: Left = Live Stage Mirror + Drawing/Navigation Controls | Right = Next Slide + Prompter + Lower-Third
    auto* mainSplit = new QSplitter(Qt::Horizontal, this);
    root->addWidget(mainSplit, 1);

    // Left Column
    auto* leftWidget = new QWidget(mainSplit);
    auto* leftV = new QVBoxLayout(leftWidget);
    leftV->setContentsMargins(0, 0, 0, 0);
    leftV->setSpacing(8);

    auto* liveGroup = new QGroupBox(QStringLiteral("Şu An Yayındaki Ekran (Fare ile Lazer / Kalem Çizebilirsiniz)"), leftWidget);
    auto* liveV = new QVBoxLayout(liveGroup);
    m_liveMirror = new PresenterStageMirrorWidget(m_stage, liveGroup);
    liveV->addWidget(m_liveMirror, 1);

    // Navigation + Pointer Tools Row
    auto* navRow = new QHBoxLayout();
    auto* btnPrev = new QPushButton(QStringLiteral("◀ Önceki"), liveGroup);
    btnPrev->setMinimumHeight(42);
    auto* btnNext = new QPushButton(QStringLiteral("İleri (Animasyon / Sonraki Slayt) ▶"), liveGroup);
    btnNext->setMinimumHeight(42);
    btnNext->setStyleSheet(QStringLiteral("background-color: #16A34A; color: white; font-size: 14px; font-weight: bold; padding: 6px 16px; border-radius: 6px;"));

    m_btnLaser = new QPushButton(QStringLiteral("🔴 Lazer"), liveGroup);
    m_btnLaser->setCheckable(true);
    m_btnRedPen = new QPushButton(QStringLiteral("✏ Kırmızı Kalem"), liveGroup);
    m_btnRedPen->setCheckable(true);
    m_btnHighlighter = new QPushButton(QStringLiteral("🖍 Fosforlu"), liveGroup);
    m_btnHighlighter->setCheckable(true);
    auto* btnClearInk = new QPushButton(QStringLiteral("🧹 Çizimi Sil"), liveGroup);
    auto* btnBlackout = new QPushButton(QStringLiteral("⬛ Siyah (B)"), liveGroup);
    auto* btnWhiteout = new QPushButton(QStringLiteral("⬜ Beyaz (W)"), liveGroup);

    navRow->addWidget(btnPrev);
    navRow->addWidget(btnNext, 1);
    navRow->addWidget(m_btnLaser);
    navRow->addWidget(m_btnRedPen);
    navRow->addWidget(m_btnHighlighter);
    navRow->addWidget(btnClearInk);
    navRow->addWidget(btnBlackout);
    navRow->addWidget(btnWhiteout);
    liveV->addLayout(navRow);
    leftV->addWidget(liveGroup, 1);

    // Bottom Ceremony Sound Quick Bar inside Presenter Console!
    auto* soundGroup = new QGroupBox(QStringLiteral("Sunumdan Çıkmadan Anlık Tören Sesleri Kumandası"), leftWidget);
    auto* soundRow = new QHBoxLayout(soundGroup);
    auto* btnSil1 = new QPushButton(QStringLiteral("⏱ Saygı Duruşu (1dk Ti)"), soundGroup);
    btnSil1->setStyleSheet(QStringLiteral("background-color: #991B1B; color: white; font-weight: bold; padding: 8px; border-radius: 5px;"));
    auto* btnSil2 = new QPushButton(QStringLiteral("⏱ 10 Kasım (2dk Siren)"), soundGroup);
    btnSil2->setStyleSheet(QStringLiteral("background-color: #7F1D1D; color: white; font-weight: bold; padding: 8px; border-radius: 5px;"));
    auto* btnAnthem = new QPushButton(QStringLiteral("🇹🇷 İstiklal Marşı Çal"), soundGroup);
    btnAnthem->setStyleSheet(QStringLiteral("background-color: #DC2626; color: white; font-weight: bold; padding: 8px; border-radius: 5px;"));
    auto* btnSiren = new QPushButton(QStringLiteral("📢 Siren"), soundGroup);
    auto* btnTi = new QPushButton(QStringLiteral("🎺 Ti Sesi"), soundGroup);
    auto* btnStopAudio = new QPushButton(QStringLiteral("■ Sesi Durdur"), soundGroup);

    soundRow->addWidget(btnSil1);
    soundRow->addWidget(btnSil2);
    soundRow->addWidget(btnAnthem);
    soundRow->addWidget(btnSiren);
    soundRow->addWidget(btnTi);
    soundRow->addWidget(btnStopAudio);
    leftV->addWidget(soundGroup);

    // Right Column: Next Slide Preview + Prompter + Lower Third
    auto* rightWidget = new QWidget(mainSplit);
    rightWidget->setMinimumWidth(360);
    auto* rightV = new QVBoxLayout(rightWidget);
    rightV->setContentsMargins(0, 0, 0, 0);
    rightV->setSpacing(8);

    auto* nextGroup = new QGroupBox(QStringLiteral("Sıradaki Slayt Önizlemesi"), rightWidget);
    auto* nextV = new QVBoxLayout(nextGroup);
    m_nextSlideThumb = new QLabel(nextGroup);
    m_nextSlideThumb->setAlignment(Qt::AlignCenter);
    m_nextSlideThumb->setMinimumHeight(175);
    m_nextSlideThumb->setStyleSheet(QStringLiteral("background-color: #0F172A; border-radius: 6px;"));
    nextV->addWidget(m_nextSlideThumb);
    rightV->addWidget(nextGroup);

    auto* prompterGroup = new QGroupBox(QStringLiteral("Konuşmacı Notları / Şiir ve Anons Prompter"), rightWidget);
    auto* prompterV = new QVBoxLayout(prompterGroup);
    auto* fontBtnRow = new QHBoxLayout();
    auto* btnFontPlus = new QPushButton(QStringLiteral("Yazıyı Büyüt (A+)"), prompterGroup);
    auto* btnFontMinus = new QPushButton(QStringLiteral("Küçült (A-)"), prompterGroup);
    fontBtnRow->addWidget(btnFontPlus);
    fontBtnRow->addWidget(btnFontMinus);
    fontBtnRow->addStretch(1);
    prompterV->addLayout(fontBtnRow);

    m_prompterView = new QPlainTextEdit(prompterGroup);
    m_prompterView->setReadOnly(false);
    m_prompterView->setStyleSheet(QStringLiteral("font-size: 22px; background-color: #111827; color: #F9FAFB; padding: 8px; border-radius: 6px;"));
    prompterV->addWidget(m_prompterView, 1);
    rightV->addWidget(prompterGroup, 1);

    auto* bannerGroup = new QGroupBox(QStringLiteral("Canlı Alt Bant Duyuru Kuşağı (Sunum Ekranında Görünür)"), rightWidget);
    auto* bannerH = new QHBoxLayout(bannerGroup);
    m_lowerThirdEdit = new QLineEdit(bannerGroup);
    m_lowerThirdEdit->setPlaceholderText(QStringLiteral("Örn: İSTİKLAL MARŞI — Lütfen Ayağa Kalkalım..."));
    auto* btnSendBanner = new QPushButton(QStringLiteral("Yansıt"), bannerGroup);
    btnSendBanner->setStyleSheet(QStringLiteral("background-color: #2563EB; color: white; font-weight: bold;"));
    auto* btnClearBanner = new QPushButton(QStringLiteral("Gizle"), bannerGroup);
    bannerH->addWidget(m_lowerThirdEdit, 1);
    bannerH->addWidget(btnSendBanner);
    bannerH->addWidget(btnClearBanner);
    rightV->addWidget(bannerGroup);

    mainSplit->setStretchFactor(0, 3);
    mainSplit->setStretchFactor(1, 2);

    // Timer for elapsed show time & system clock
    m_uiClockTimer = new QTimer(this);
    m_uiClockTimer->setInterval(500);
    connect(m_uiClockTimer, &QTimer::timeout, this, [this]() {
        const qint64 sec = m_elapsed.isValid() ? (m_elapsed.elapsed() / 1000) : 0;
        const QString elStr = QStringLiteral("%1:%2")
                                  .arg(sec / 60, 2, 10, QLatin1Char('0'))
                                  .arg(sec % 60, 2, 10, QLatin1Char('0'));
        m_elapsedTimerLabel->setText(QStringLiteral("Geçen Süre: %1   |   Saat: %2")
                                         .arg(elStr, QTime::currentTime().toString(QStringLiteral("HH:mm:ss"))));
    });

    // Wire buttons
    connect(m_screenSelector, &QComboBox::currentIndexChanged, this, &PresenterWindow::applyTargetDisplaySelection);
    connect(m_slideJumpCombo, &QComboBox::currentIndexChanged, this, [this](int idx) {
        if (!m_updatingCombo && m_stage && idx >= 0) {
            m_prompterOverride.clear();
            m_stage->jumpToSlide(idx, false);
        }
    });

    connect(btnPrev, &QPushButton::clicked, this, [this]() { if (m_stage) { m_prompterOverride.clear(); m_stage->stepBackward(); } });
    connect(btnNext, &QPushButton::clicked, this, [this]() { if (m_stage) { m_prompterOverride.clear(); m_stage->stepForward(); } });
    connect(btnEndShow, &QPushButton::clicked, this, &QWidget::close);

    auto setToolExclusive = [this](StagePointerTool tool) {
        if (!m_stage) return;
        const StagePointerTool next = (m_stage->pointerTool() == tool) ? StagePointerTool::None : tool;
        m_stage->setPointerTool(next);
        m_btnLaser->setChecked(next == StagePointerTool::Laser);
        m_btnRedPen->setChecked(next == StagePointerTool::RedPen);
        m_btnHighlighter->setChecked(next == StagePointerTool::Highlighter);
    };
    connect(m_btnLaser, &QPushButton::clicked, this, [=]() { setToolExclusive(StagePointerTool::Laser); });
    connect(m_btnRedPen, &QPushButton::clicked, this, [=]() { setToolExclusive(StagePointerTool::RedPen); });
    connect(m_btnHighlighter, &QPushButton::clicked, this, [=]() { setToolExclusive(StagePointerTool::Highlighter); });
    connect(btnClearInk, &QPushButton::clicked, this, [this]() { if (m_stage) m_stage->clearAnnotations(); });
    connect(btnBlackout, &QPushButton::clicked, this, [this]() { if (m_stage) m_stage->setBlackoutMode(1); });
    connect(btnWhiteout, &QPushButton::clicked, this, [this]() { if (m_stage) m_stage->setBlackoutMode(2); });

    connect(btnFontPlus, &QPushButton::clicked, this, [this]() {
        m_notesFontPx = std::min(48, m_notesFontPx + 3);
        m_prompterView->setStyleSheet(QStringLiteral("font-size: %1px; background-color: #111827; color: #F9FAFB; padding: 8px; border-radius: 6px;").arg(m_notesFontPx));
    });
    connect(btnFontMinus, &QPushButton::clicked, this, [this]() {
        m_notesFontPx = std::max(13, m_notesFontPx - 3);
        m_prompterView->setStyleSheet(QStringLiteral("font-size: %1px; background-color: #111827; color: #F9FAFB; padding: 8px; border-radius: 6px;").arg(m_notesFontPx));
    });

    connect(btnSendBanner, &QPushButton::clicked, this, [this]() {
        if (m_stage) m_stage->setLowerThirdBanner(m_lowerThirdEdit->text());
    });
    connect(m_lowerThirdEdit, &QLineEdit::returnPressed, btnSendBanner, &QPushButton::click);
    connect(btnClearBanner, &QPushButton::clicked, this, [this]() {
        m_lowerThirdEdit->clear();
        if (m_stage) m_stage->setLowerThirdBanner(QString());
    });

    // Ceremony Sound Buttons
    connect(btnSil1, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->startMomentOfSilence(60, BuiltInToneKind::TiTone, !m_anthemPath.isEmpty(), m_anthemPath);
    });
    connect(btnSil2, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->startMomentOfSilence(120, BuiltInToneKind::Siren10Kasim, !m_anthemPath.isEmpty(), m_anthemPath);
    });
    connect(btnAnthem, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playFile(m_anthemPath, QStringLiteral("İstiklal Marşı"));
    });
    connect(btnSiren, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playBuiltInTone(BuiltInToneKind::Siren10Kasim, 30.0);
    });
    connect(btnTi, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->playBuiltInTone(BuiltInToneKind::TiTone, 4.0);
    });
    connect(btnStopAudio, &QPushButton::clicked, this, [this]() {
        if (m_audio) m_audio->stopAll();
    });

    if (m_stage) {
        connect(m_stage, &PresentationWindow::stageStateUpdated, this, &PresenterWindow::refreshPresenterUi);
        connect(m_stage, &PresentationWindow::escapePressed, this, &QWidget::close);
    }
}

void PresenterWindow::launchSession(
    const QVector<SlideData>& slides,
    int startSlideIndex,
    const QString& anthemFilePath) {
    m_slides = slides;
    m_anthemPath = anthemFilePath;
    m_prompterOverride.clear();

    m_updatingCombo = true;
    m_slideJumpCombo->clear();
    for (int i = 0; i < m_slides.size(); ++i) {
        m_slideJumpCombo->addItem(QStringLiteral("%1. %2").arg(i + 1).arg(m_slides[i].title));
    }
    m_updatingCombo = false;

    if (m_stage) {
        m_stage->setDeck(m_slides, startSlideIndex);
        applyTargetDisplaySelection();
    }

    m_elapsed.restart();
    m_uiClockTimer->start();
    show();
    raise();
    activateWindow();
    refreshPresenterUi();
}

void PresenterWindow::applyExternalCue(int slideIndex, const QString& lowerThird, const QString& prompterOverride) {
    m_prompterOverride = prompterOverride;
    if (m_stage) {
        if (slideIndex >= 0 && slideIndex < m_slides.size()) {
            m_stage->jumpToSlide(slideIndex, false);
        }
        if (!lowerThird.isEmpty()) {
            m_lowerThirdEdit->setText(lowerThird);
            m_stage->setLowerThirdBanner(lowerThird);
        }
    }
    refreshPresenterUi();
}

void PresenterWindow::applyTargetDisplaySelection() {
    if (!m_stage) return;
    const int screenIdx = m_screenSelector->currentData().toInt();
    const auto screens = QGuiApplication::screens();
    if (screenIdx >= 0 && screenIdx < screens.size()) {
        m_stage->showOnTargetScreen(screens[screenIdx]);
    } else {
        m_stage->showOnTargetScreen(nullptr);
    }
}

void PresenterWindow::refreshPresenterUi() {
    if (!m_stage || m_slides.isEmpty()) return;

    const int cur = m_stage->currentSlideIndex();
    m_updatingCombo = true;
    m_slideJumpCombo->setCurrentIndex(cur);
    m_updatingCombo = false;

    const int stepCur = m_stage->currentAnimationStep();
    const int stepTot = m_stage->totalAnimationStepsOnSlide();
    if (stepTot > 0) {
        m_slideCounterLabel->setText(QStringLiteral("Slayt %1 / %2  (Animasyon %3/%4)")
                                         .arg(cur + 1).arg(m_slides.size()).arg(stepCur).arg(stepTot));
    } else {
        m_slideCounterLabel->setText(QStringLiteral("Slayt %1 / %2").arg(cur + 1).arg(m_slides.size()));
    }

    // Next slide thumbnail
    if (cur + 1 < m_slides.size()) {
        const QImage nextImg = CanvasRenderer::renderSlideToImage(m_slides[cur + 1], QSize(340, 190));
        m_nextSlideThumb->setPixmap(QPixmap::fromImage(nextImg));
    } else {
        m_nextSlideThumb->setPixmap(QPixmap());
        m_nextSlideThumb->setText(QStringLiteral("SON SLAYT\n(Sunum Sonu)"));
    }

    const QString desiredNotes = !m_prompterOverride.isEmpty()
        ? m_prompterOverride
        : m_slides[cur].speakerNotes;
    if (m_prompterView->toPlainText() != desiredNotes && !m_prompterView->hasFocus()) {
        m_prompterView->setPlainText(desiredNotes);
    }
}

void PresenterWindow::closeEvent(QCloseEvent* event) {
    m_uiClockTimer->stop();
    if (m_stage) {
        m_stage->close();
    }
    QWidget::closeEvent(event);
}

void PresenterWindow::keyPressEvent(QKeyEvent* event) {
    if (m_stage && (event->key() == Qt::Key_Right || event->key() == Qt::Key_Space || event->key() == Qt::Key_PageDown)) {
        m_prompterOverride.clear();
        m_stage->stepForward();
        event->accept();
        return;
    }
    if (m_stage && (event->key() == Qt::Key_Left || event->key() == Qt::Key_PageUp)) {
        m_prompterOverride.clear();
        m_stage->stepBackward();
        event->accept();
        return;
    }
    if (event->key() == Qt::Key_Escape) {
        close();
        event->accept();
        return;
    }
    QWidget::keyPressEvent(event);
}

} // namespace OkulToren
