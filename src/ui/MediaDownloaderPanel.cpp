#include "ui/MediaDownloaderPanel.hpp"

#include <QApplication>
#include <QClipboard>
#include <QDesktopServices>
#include <QDir>
#include <QFileDialog>
#include <QFileInfo>
#include <QFrame>
#include <QGridLayout>
#include <QHBoxLayout>
#include <QMessageBox>
#include <QSettings>
#include <QStandardPaths>
#include <QUrl>
#include <QVBoxLayout>

namespace OkulToren {

MediaDownloaderPanel::MediaDownloaderPanel(QWidget* parent)
    : QWidget(parent)
    , m_engine(new MediaDownloadEngine(this)) {
    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(14, 12, 14, 14);
    root->setSpacing(12);

    // =========================================================================
    // 1. ÜST BAŞLIK & MOTOR DURUMU ÇUBUĞU
    // =========================================================================
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topLay = new QHBoxLayout(topBar);
    topLay->setContentsMargins(14, 9, 14, 9);
    topLay->setSpacing(10);

    auto* titleLbl = new QLabel(QStringLiteral("Video ve Ses İndirici"), topBar);
    titleLbl->setStyleSheet(QStringLiteral("font-size: 16px; font-weight: 800;"));

    m_lblYtDlpStatus = new QLabel(topBar);
    m_lblJsStatus = new QLabel(topBar);
    m_lblFfmpegStatus = new QLabel(topBar);

    m_btnInstallYtDlp = new QPushButton(QStringLiteral("Motoru Kur / Güncelle"), topBar);
    m_btnInstallYtDlp->setToolTip(QStringLiteral("En güncel yt-dlp ve YouTube JS motorunu (Deno) otomatik indirir"));

    m_btnInstallFfmpeg = new QPushButton(QStringLiteral("FFmpeg Kur (1080p / MP3)"), topBar);
    m_btnInstallFfmpeg->setProperty("variant", QStringLiteral("ghost"));
    m_btnInstallFfmpeg->setToolTip(QStringLiteral("1080p MP4 birleştirme ve MP3/WAV dönüşümü için FFmpeg kurar"));

    topLay->addWidget(titleLbl);
    topLay->addSpacing(8);
    topLay->addWidget(m_lblYtDlpStatus);
    topLay->addWidget(m_lblJsStatus);
    topLay->addWidget(m_lblFfmpegStatus);
    topLay->addStretch(1);
    topLay->addWidget(m_btnInstallFfmpeg);
    topLay->addWidget(m_btnInstallYtDlp);
    root->addWidget(topBar);

    // =========================================================================
    // 2. ANA İÇERİK (SOL: LİNK & AYARLAR | SAĞ: İNDİRİLENLER & GÜNLÜK)
    // =========================================================================
    auto* splitRow = new QHBoxLayout();
    splitRow->setSpacing(12);
    root->addLayout(splitRow, 1);

    // SOL KART: Bağlantı, Format, Kalite, Klasör ve İlerleme
    auto* leftCard = new QFrame(this);
    leftCard->setProperty("card", true);
    auto* leftLay = new QVBoxLayout(leftCard);
    leftLay->setContentsMargins(18, 16, 18, 16);
    leftLay->setSpacing(12);

    auto* secLink = new QLabel(QStringLiteral("1. VİDEO VEYA SES BAĞLANTISI"), leftCard);
    secLink->setProperty("sectionTitle", true);
    leftLay->addWidget(secLink);

    auto* urlRow = new QHBoxLayout();
    urlRow->setSpacing(6);
    m_urlEdit = new QLineEdit(leftCard);
    m_urlEdit->setPlaceholderText(QStringLiteral("Video bağlantısını buraya yapıştırın (https://...)"));
    m_urlEdit->setMinimumHeight(36);

    auto* btnPaste = new QPushButton(QStringLiteral("Yapıştır"), leftCard);
    btnPaste->setMinimumHeight(36);
    m_btnFetchInfo = new QPushButton(QStringLiteral("Bilgi Getir"), leftCard);
    m_btnFetchInfo->setProperty("variant", QStringLiteral("ghost"));
    m_btnFetchInfo->setMinimumHeight(36);

    urlRow->addWidget(m_urlEdit, 1);
    urlRow->addWidget(btnPaste);
    urlRow->addWidget(m_btnFetchInfo);
    leftLay->addLayout(urlRow);

    m_infoLabel = new QLabel(QStringLiteral("Bağlantı yapıştırıp format seçin; MP4 (1080p'ye kadar) veya MP3/M4A/WAV olarak indirin."), leftCard);
    m_infoLabel->setProperty("muted", true);
    m_infoLabel->setWordWrap(true);
    leftLay->addWidget(m_infoLabel);

    auto* secOpts = new QLabel(QStringLiteral("2. FORMAT, KALİTE VE KAYIT KLASÖRÜ"), leftCard);
    secOpts->setProperty("sectionTitle", true);
    leftLay->addWidget(secOpts);

    auto* optGrid = new QGridLayout();
    optGrid->setHorizontalSpacing(10);
    optGrid->setVerticalSpacing(8);

    auto* lblFmt = new QLabel(QStringLiteral("Format:"), leftCard);
    m_formatCombo = new QComboBox(leftCard);
    m_formatCombo->addItem(MediaDownloadEngine::formatDisplayName(MediaDownloadFormat::Mp4Video), static_cast<int>(MediaDownloadFormat::Mp4Video));
    m_formatCombo->addItem(MediaDownloadEngine::formatDisplayName(MediaDownloadFormat::Mp3Audio), static_cast<int>(MediaDownloadFormat::Mp3Audio));
    m_formatCombo->addItem(MediaDownloadEngine::formatDisplayName(MediaDownloadFormat::M4aAudio), static_cast<int>(MediaDownloadFormat::M4aAudio));
    m_formatCombo->addItem(MediaDownloadEngine::formatDisplayName(MediaDownloadFormat::WavAudio), static_cast<int>(MediaDownloadFormat::WavAudio));
    m_formatCombo->addItem(MediaDownloadEngine::formatDisplayName(MediaDownloadFormat::WebmVideo), static_cast<int>(MediaDownloadFormat::WebmVideo));
    m_formatCombo->setMinimumHeight(34);

    auto* lblQual = new QLabel(QStringLiteral("En Yüksek Kalite:"), leftCard);
    m_qualityCombo = new QComboBox(leftCard);
    m_qualityCombo->addItem(QStringLiteral("1080p Full HD"), 1080);
    m_qualityCombo->addItem(QStringLiteral("720p HD"), 720);
    m_qualityCombo->addItem(QStringLiteral("480p SD"), 480);
    m_qualityCombo->addItem(QStringLiteral("360p (Düşük Boyut)"), 360);
    m_qualityCombo->setMinimumHeight(34);

    auto* lblDir = new QLabel(QStringLiteral("Kayıt Klasörü:"), leftCard);
    auto* dirRow = new QHBoxLayout();
    dirRow->setSpacing(6);
    m_outDirEdit = new QLineEdit(leftCard);
    m_outDirEdit->setMinimumHeight(34);
    QSettings settings(QStringLiteral("OkulTorenStudio"), QStringLiteral("OkulTorenStudio"));
    const QString defaultDir = QStandardPaths::writableLocation(QStandardPaths::DownloadLocation);
    m_outDirEdit->setText(settings.value(QStringLiteral("mediaDownloadDir"), defaultDir).toString());

    auto* btnBrowse = new QPushButton(QStringLiteral("Seç..."), leftCard);
    btnBrowse->setMinimumHeight(34);
    auto* btnOpenDir = new QPushButton(QStringLiteral("Klasörü Aç"), leftCard);
    btnOpenDir->setProperty("variant", QStringLiteral("ghost"));
    btnOpenDir->setMinimumHeight(34);
    dirRow->addWidget(m_outDirEdit, 1);
    dirRow->addWidget(btnBrowse);
    dirRow->addWidget(btnOpenDir);

    optGrid->addWidget(lblFmt, 0, 0);
    optGrid->addWidget(m_formatCombo, 0, 1);
    optGrid->addWidget(lblQual, 1, 0);
    optGrid->addWidget(m_qualityCombo, 1, 1);
    optGrid->addWidget(lblDir, 2, 0);
    optGrid->addLayout(dirRow, 2, 1);
    optGrid->setColumnStretch(1, 1);
    leftLay->addLayout(optGrid);

    leftLay->addSpacing(6);

    m_btnDownload = new QPushButton(QStringLiteral("⬇  İndirmeyi Başlat"), leftCard);
    m_btnDownload->setProperty("variant", QStringLiteral("primary"));
    m_btnDownload->setMinimumHeight(42);
    leftLay->addWidget(m_btnDownload);

    m_progressBar = new QProgressBar(leftCard);
    m_progressBar->setRange(0, 100);
    m_progressBar->setValue(0);
    m_progressBar->setTextVisible(true);
    m_progressBar->setMinimumHeight(22);
    leftLay->addWidget(m_progressBar);

    m_progressLabel = new QLabel(QStringLiteral("Hazır"), leftCard);
    m_progressLabel->setProperty("muted", true);
    leftLay->addWidget(m_progressLabel);

    leftLay->addStretch(1);

    // SAĞ KART: İndirilen Dosyalar + İşlem Günlüğü
    auto* rightCard = new QFrame(this);
    rightCard->setProperty("card", true);
    auto* rightLay = new QVBoxLayout(rightCard);
    rightLay->setContentsMargins(16, 16, 16, 16);
    rightLay->setSpacing(10);

    auto* secHist = new QLabel(QStringLiteral("İNDİRİLEN DOSYALAR"), rightCard);
    secHist->setProperty("sectionTitle", true);
    rightLay->addWidget(secHist);

    m_historyList = new QListWidget(rightCard);
    m_historyList->setMinimumHeight(180);
    m_historyList->setToolTip(QStringLiteral("Açmak için dosyaya çift tıklayın"));
    rightLay->addWidget(m_historyList, 1);

    auto* secLog = new QLabel(QStringLiteral("İŞLEM GÜNLÜĞÜ"), rightCard);
    secLog->setProperty("sectionTitle", true);
    rightLay->addWidget(secLog);

    m_logEdit = new QPlainTextEdit(rightCard);
    m_logEdit->setReadOnly(true);
    m_logEdit->setMaximumBlockCount(400);
    m_logEdit->setStyleSheet(QStringLiteral("font-family: monospace; font-size: 11px;"));
    rightLay->addWidget(m_logEdit, 1);

    splitRow->addWidget(leftCard, 3);
    splitRow->addWidget(rightCard, 2);

    // =========================================================================
    // BAĞLANTILAR
    // =========================================================================
    connect(btnPaste, &QPushButton::clicked, this, &MediaDownloaderPanel::onPasteUrl);
    connect(m_btnFetchInfo, &QPushButton::clicked, this, &MediaDownloaderPanel::onFetchInfo);
    connect(m_formatCombo, &QComboBox::currentIndexChanged, this, &MediaDownloaderPanel::onFormatChanged);
    connect(btnBrowse, &QPushButton::clicked, this, &MediaDownloaderPanel::onBrowseOutputDir);
    connect(btnOpenDir, &QPushButton::clicked, this, &MediaDownloaderPanel::onOpenOutputDir);
    connect(m_btnDownload, &QPushButton::clicked, this, &MediaDownloaderPanel::onStartOrCancelDownload);
    connect(m_urlEdit, &QLineEdit::returnPressed, this, &MediaDownloaderPanel::onStartOrCancelDownload);

    connect(m_btnInstallYtDlp, &QPushButton::clicked, this, [this]() {
        setBusyUi(true);
        m_progressBar->setRange(0, 0);
        m_progressLabel->setText(QStringLiteral("yt-dlp motoru indiriliyor..."));
        m_engine->installOrUpdateYtDlp();
    });
    connect(m_btnInstallFfmpeg, &QPushButton::clicked, this, [this]() {
        setBusyUi(true);
        m_progressBar->setRange(0, 0);
        m_progressLabel->setText(QStringLiteral("FFmpeg kuruluyor (ilk kurulum 15-30 sn sürebilir)..."));
        m_engine->installFfmpeg();
    });

    connect(m_historyList, &QListWidget::itemDoubleClicked, this, [](QListWidgetItem* item) {
        if (!item) return;
        const QString path = item->data(Qt::UserRole).toString();
        if (!path.isEmpty() && QFileInfo::exists(path)) {
            QDesktopServices::openUrl(QUrl::fromLocalFile(path));
        }
    });

    connect(m_engine, &MediaDownloadEngine::infoFetched, this,
            [this](bool ok, const QString& title, const QString& duration, const QString& uploader, const QString& errorMsg) {
                m_btnFetchInfo->setEnabled(true);
                if (ok) {
                    QString summary = QStringLiteral("✓ %1").arg(title);
                    if (!duration.isEmpty()) summary += QStringLiteral("  (%1)").arg(duration);
                    if (!uploader.isEmpty()) summary += QStringLiteral("  —  %1").arg(uploader);
                    m_infoLabel->setText(summary);
                } else {
                    m_infoLabel->setText(QStringLiteral("Bilgi alınamadı: ") + errorMsg);
                }
            });

    connect(m_engine, &MediaDownloadEngine::downloadProgress, this, [this](int percent, const QString& statusText) {
        if (percent >= 0) {
            if (m_progressBar->maximum() == 0) m_progressBar->setRange(0, 100);
            m_progressBar->setValue(percent);
        }
        if (!statusText.isEmpty()) {
            m_progressLabel->setText(statusText);
        }
    });

    connect(m_engine, &MediaDownloadEngine::logLine, this, [this](const QString& line) {
        m_logEdit->appendPlainText(line);
    });

    connect(m_engine, &MediaDownloadEngine::downloadFinished, this,
            [this](bool ok, const QString& filePath, const QString& message) {
                setBusyUi(false);
                m_progressBar->setRange(0, 100);
                m_progressBar->setValue(ok ? 100 : 0);
                m_progressLabel->setText(message);
                if (ok) {
                    const QString display = filePath.isEmpty()
                        ? QStringLiteral("Tamamlandı (%1)").arg(m_outDirEdit->text())
                        : QFileInfo(filePath).fileName();
                    auto* item = new QListWidgetItem(QStringLiteral("✓  ") + display);
                    item->setData(Qt::UserRole, filePath.isEmpty() ? m_outDirEdit->text() : filePath);
                    item->setToolTip(filePath);
                    m_historyList->insertItem(0, item);
                } else {
                    QMessageBox::warning(this, QStringLiteral("İndirme Durumu"), message);
                }
            });

    connect(m_engine, &MediaDownloadEngine::toolInstallFinished, this,
            [this](bool ok, const QString& toolName, const QString& message) {
                setBusyUi(false);
                m_progressBar->setRange(0, 100);
                m_progressBar->setValue(ok ? 100 : 0);
                m_progressLabel->setText(message);
                refreshEngineStatus();
                if (ok) {
                    QMessageBox::information(this, toolName + QStringLiteral(" Hazır"), message);
                } else {
                    QMessageBox::warning(this, toolName + QStringLiteral(" Kurulumu"), message);
                }
            });

    refreshEngineStatus();
}

void MediaDownloaderPanel::refreshEngineStatus() {
    const bool hasYtDlp = !MediaDownloadEngine::locateYtDlp().isEmpty();
    QString jsName;
    const bool hasJs = !MediaDownloadEngine::locateJsRuntime(&jsName).isEmpty();
    const bool hasFfmpeg = !MediaDownloadEngine::locateFfmpeg().isEmpty();

    m_lblYtDlpStatus->setText(hasYtDlp ? QStringLiteral("● yt-dlp: Hazır") : QStringLiteral("● yt-dlp: Kurulu Değil"));
    m_lblYtDlpStatus->setStyleSheet(hasYtDlp
        ? QStringLiteral("color: #16A34A; font-weight: 700; font-size: 12px;")
        : QStringLiteral("color: #DC2626; font-weight: 700; font-size: 12px;"));

    m_lblJsStatus->setText(hasJs
        ? QStringLiteral("● JS (%1): Hazır").arg(jsName == QStringLiteral("deno") ? QStringLiteral("Deno") : QStringLiteral("Node"))
        : QStringLiteral("● JS (Deno): Eksik"));
    m_lblJsStatus->setStyleSheet(hasJs
        ? QStringLiteral("color: #16A34A; font-weight: 700; font-size: 12px;")
        : QStringLiteral("color: #D97706; font-weight: 700; font-size: 12px;"));

    m_lblFfmpegStatus->setText(hasFfmpeg ? QStringLiteral("● FFmpeg: Hazır") : QStringLiteral("● FFmpeg: Eksik (1080p/MP3 için)"));
    m_lblFfmpegStatus->setStyleSheet(hasFfmpeg
        ? QStringLiteral("color: #16A34A; font-weight: 700; font-size: 12px;")
        : QStringLiteral("color: #D97706; font-weight: 700; font-size: 12px;"));

    m_btnInstallFfmpeg->setVisible(!hasFfmpeg);
}

void MediaDownloaderPanel::onPasteUrl() {
    if (const QClipboard* cb = QApplication::clipboard()) {
        const QString text = cb->text().trimmed();
        if (!text.isEmpty()) {
            m_urlEdit->setText(text);
        }
    }
}

void MediaDownloaderPanel::onFetchInfo() {
    const QString url = m_urlEdit->text().trimmed();
    if (url.isEmpty()) {
        QMessageBox::information(this, QStringLiteral("Bilgi"), QStringLiteral("Önce bir video bağlantısı yapıştırın."));
        return;
    }
    m_btnFetchInfo->setEnabled(false);
    m_infoLabel->setText(QStringLiteral("Video bilgisi getiriliyor..."));
    m_engine->fetchMediaInfo(url);
}

void MediaDownloaderPanel::onFormatChanged(int) {
    const auto fmt = static_cast<MediaDownloadFormat>(m_formatCombo->currentData().toInt());
    const bool audioOnly = MediaDownloadEngine::isAudioOnlyFormat(fmt);
    m_qualityCombo->setEnabled(!audioOnly);
}

void MediaDownloaderPanel::onBrowseOutputDir() {
    const QString chosen = QFileDialog::getExistingDirectory(
        this, QStringLiteral("İndirme Klasörünü Seç"), m_outDirEdit->text());
    if (!chosen.isEmpty()) {
        m_outDirEdit->setText(chosen);
        QSettings settings(QStringLiteral("OkulTorenStudio"), QStringLiteral("OkulTorenStudio"));
        settings.setValue(QStringLiteral("mediaDownloadDir"), chosen);
    }
}

void MediaDownloaderPanel::onOpenOutputDir() {
    const QString dir = m_outDirEdit->text().trimmed();
    if (!dir.isEmpty()) {
        QDir().mkpath(dir);
        QDesktopServices::openUrl(QUrl::fromLocalFile(dir));
    }
}

void MediaDownloaderPanel::onStartOrCancelDownload() {
    if (m_engine->isBusy()) {
        m_engine->cancelCurrent();
        setBusyUi(false);
        m_progressBar->setRange(0, 100);
        m_progressLabel->setText(QStringLiteral("İşlem durduruldu."));
        return;
    }

    const QString url = m_urlEdit->text().trimmed();
    if (url.isEmpty()) {
        QMessageBox::information(this, QStringLiteral("Bağlantı Gerekli"), QStringLiteral("Lütfen indirmek istediğiniz video bağlantısını yapıştırın."));
        m_urlEdit->setFocus();
        return;
    }

    MediaDownloadRequest req;
    req.url = url;
    req.outputDir = m_outDirEdit->text().trimmed();
    req.format = static_cast<MediaDownloadFormat>(m_formatCombo->currentData().toInt());
    req.maxHeight = m_qualityCombo->currentData().toInt();

    QSettings settings(QStringLiteral("OkulTorenStudio"), QStringLiteral("OkulTorenStudio"));
    settings.setValue(QStringLiteral("mediaDownloadDir"), req.outputDir);

    m_logEdit->clear();
    setBusyUi(true);
    m_progressBar->setRange(0, 100);
    m_progressBar->setValue(0);
    m_engine->startDownload(req);
}

void MediaDownloaderPanel::setBusyUi(bool busy) {
    m_urlEdit->setEnabled(!busy);
    m_formatCombo->setEnabled(!busy);
    const auto fmt = static_cast<MediaDownloadFormat>(m_formatCombo->currentData().toInt());
    m_qualityCombo->setEnabled(!busy && !MediaDownloadEngine::isAudioOnlyFormat(fmt));
    m_btnInstallYtDlp->setEnabled(!busy);
    m_btnInstallFfmpeg->setEnabled(!busy);
    m_btnFetchInfo->setEnabled(!busy);

    if (busy) {
        m_btnDownload->setText(QStringLiteral("■  İndirmeyi Durdur"));
        m_btnDownload->setProperty("variant", QStringLiteral("danger"));
    } else {
        m_btnDownload->setText(QStringLiteral("⬇  İndirmeyi Başlat"));
        m_btnDownload->setProperty("variant", QStringLiteral("primary"));
    }
    m_btnDownload->style()->unpolish(m_btnDownload);
    m_btnDownload->style()->polish(m_btnDownload);
}

} // namespace OkulToren
