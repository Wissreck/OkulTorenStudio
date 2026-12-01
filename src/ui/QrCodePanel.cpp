#include "ui/QrCodePanel.hpp"

#include <QColorDialog>
#include <QFile>
#include <QFileDialog>
#include <QFormLayout>
#include <QFrame>
#include <QHBoxLayout>
#include <QMessageBox>
#include <QPixmap>
#include <QSplitter>
#include <QVBoxLayout>

namespace OkulToren {

QrCodePanel::QrCodePanel(QWidget* parent)
    : QWidget(parent) {
    auto* root = new QVBoxLayout(this);
    root->setContentsMargins(10, 8, 10, 10);
    root->setSpacing(8);

    // 1. Üst Araç Çubuğu
    auto* topBar = new QFrame(this);
    topBar->setProperty("toolbar", true);
    auto* topLay = new QHBoxLayout(topBar);
    topLay->setContentsMargins(10, 7, 10, 7);
    topLay->setSpacing(8);

    auto* lblTitle = new QLabel(QStringLiteral("Hızlı QR Kod Oluşturucu"), topBar);
    lblTitle->setStyleSheet(QStringLiteral("font-weight: 700; font-size: 14px;"));

    auto* btnSendDesign = new QPushButton(QStringLiteral("Aktif Tasarıma Ekle"), topBar);
    btnSendDesign->setProperty("variant", QStringLiteral("success"));
    auto* btnSavePng = new QPushButton(QStringLiteral("PNG İndir"), topBar);
    btnSavePng->setProperty("variant", QStringLiteral("primary"));
    auto* btnSaveSvg = new QPushButton(QStringLiteral("SVG İndir"), topBar);

    topLay->addWidget(lblTitle);
    topLay->addStretch(1);
    topLay->addWidget(btnSendDesign);
    topLay->addWidget(btnSavePng);
    topLay->addWidget(btnSaveSvg);
    root->addWidget(topBar);

    // 2. Ana Bölücü: Sol İçerik/Stil Kartı | Sağ Canlı QR Önizleme Kartı
    auto* split = new QSplitter(Qt::Horizontal, this);
    root->addWidget(split, 1);

    auto* leftCard = new QFrame(split);
    leftCard->setProperty("card", true);
    leftCard->setMinimumWidth(380);
    auto* leftV = new QVBoxLayout(leftCard);
    leftV->setContentsMargins(14, 12, 14, 14);
    leftV->setSpacing(10);

    auto* lblType = new QLabel(QStringLiteral("QR KOD TÜRÜ VE İÇERİĞİ"), leftCard);
    lblType->setProperty("sectionTitle", true);
    leftV->addWidget(lblType);

    m_modeCombo = new QComboBox(leftCard);
    m_modeCombo->addItems({
        QStringLiteral("Web Adresi (URL / EBA / Okul Sitesi)"),
        QStringLiteral("Okul Wi-Fi Ağı (Otomatik Bağlan)"),
        QStringLiteral("Düz Metin / Duyuru")
    });
    leftV->addWidget(m_modeCombo);

    m_urlEdit = new QLineEdit(QStringLiteral("https://www.meb.gov.tr"), leftCard);
    m_urlEdit->setPlaceholderText(QStringLiteral("https://..."));
    leftV->addWidget(m_urlEdit);

    m_wifiBox = new QWidget(leftCard);
    auto* wifiForm = new QFormLayout(m_wifiBox);
    wifiForm->setContentsMargins(0, 0, 0, 0);
    wifiForm->setSpacing(6);
    m_wifiSsidEdit = new QLineEdit(m_wifiBox);
    m_wifiSsidEdit->setPlaceholderText(QStringLiteral("Wi-Fi Ağ Adı (SSID)"));
    m_wifiPassEdit = new QLineEdit(m_wifiBox);
    m_wifiPassEdit->setPlaceholderText(QStringLiteral("Şifre"));
    m_wifiSecCombo = new QComboBox(m_wifiBox);
    m_wifiSecCombo->addItems({QStringLiteral("WPA / WPA2"), QStringLiteral("WEP"), QStringLiteral("Şifresiz")});
    wifiForm->addRow(QStringLiteral("Ağ Adı:"), m_wifiSsidEdit);
    wifiForm->addRow(QStringLiteral("Şifre:"), m_wifiPassEdit);
    wifiForm->addRow(QStringLiteral("Güvenlik:"), m_wifiSecCombo);
    m_wifiBox->setVisible(false);
    leftV->addWidget(m_wifiBox);

    m_plainEdit = new QPlainTextEdit(leftCard);
    m_plainEdit->setPlaceholderText(QStringLiteral("QR koda dönüştürülecek metni yazın (en fazla ~200 karakter)..."));
    m_plainEdit->setMaximumHeight(110);
    m_plainEdit->setVisible(false);
    leftV->addWidget(m_plainEdit);

    auto* lblStyle = new QLabel(QStringLiteral("GÖRÜNÜM VE ALT BAŞLIK"), leftCard);
    lblStyle->setProperty("sectionTitle", true);
    leftV->addWidget(lblStyle);

    m_captionEdit = new QLineEdit(QStringLiteral("Okul Web Sitesi"), leftCard);
    m_captionEdit->setPlaceholderText(QStringLiteral("QR kod altındaki başlık (isteğe bağlı)"));
    leftV->addWidget(m_captionEdit);

    auto* colorRow = new QHBoxLayout();
    colorRow->setSpacing(8);
    m_btnFgColor = new QPushButton(QStringLiteral("Kod Rengi"), leftCard);
    m_btnBgColor = new QPushButton(QStringLiteral("Arka Plan"), leftCard);
    colorRow->addWidget(m_btnFgColor, 1);
    colorRow->addWidget(m_btnBgColor, 1);
    leftV->addLayout(colorRow);
    leftV->addStretch(1);

    // Sağ Kart: Canlı QR Önizleme
    auto* rightCard = new QFrame(split);
    rightCard->setProperty("card", true);
    auto* rightV = new QVBoxLayout(rightCard);
    rightV->setContentsMargins(16, 14, 16, 14);
    rightV->setSpacing(10);

    auto* lblPrev = new QLabel(QStringLiteral("CANLI QR KOD ÖNİZLEME"), rightCard);
    lblPrev->setProperty("sectionTitle", true);
    lblPrev->setAlignment(Qt::AlignCenter);

    m_previewLabel = new QLabel(rightCard);
    m_previewLabel->setAlignment(Qt::AlignCenter);
    m_previewLabel->setMinimumSize(360, 360);

    m_metaLabel = new QLabel(QStringLiteral("Hazır"), rightCard);
    m_metaLabel->setProperty("muted", true);
    m_metaLabel->setAlignment(Qt::AlignCenter);

    rightV->addWidget(lblPrev);
    rightV->addWidget(m_previewLabel, 1);
    rightV->addWidget(m_metaLabel);

    split->setStretchFactor(0, 2);
    split->setStretchFactor(1, 3);

    // Bağlantılar
    connect(m_modeCombo, &QComboBox::currentIndexChanged, this, [this](int idx) {
        m_urlEdit->setVisible(idx == 0);
        m_wifiBox->setVisible(idx == 1);
        m_plainEdit->setVisible(idx == 2);
        regenerateQr();
    });

    connect(m_urlEdit, &QLineEdit::textChanged, this, &QrCodePanel::regenerateQr);
    connect(m_wifiSsidEdit, &QLineEdit::textChanged, this, &QrCodePanel::regenerateQr);
    connect(m_wifiPassEdit, &QLineEdit::textChanged, this, &QrCodePanel::regenerateQr);
    connect(m_wifiSecCombo, &QComboBox::currentIndexChanged, this, &QrCodePanel::regenerateQr);
    connect(m_plainEdit, &QPlainTextEdit::textChanged, this, &QrCodePanel::regenerateQr);
    connect(m_captionEdit, &QLineEdit::textChanged, this, &QrCodePanel::regenerateQr);

    connect(m_btnFgColor, &QPushButton::clicked, this, [this]() {
        const QColor c = QColorDialog::getColor(m_fgColor, this, QStringLiteral("QR Kod Rengi"));
        if (c.isValid()) { m_fgColor = c; regenerateQr(); }
    });
    connect(m_btnBgColor, &QPushButton::clicked, this, [this]() {
        const QColor c = QColorDialog::getColor(m_bgColor, this, QStringLiteral("Arka Plan Rengi"));
        if (c.isValid()) { m_bgColor = c; regenerateQr(); }
    });

    connect(btnSavePng, &QPushButton::clicked, this, &QrCodePanel::exportPngDialog);
    connect(btnSaveSvg, &QPushButton::clicked, this, &QrCodePanel::exportSvgDialog);
    connect(btnSendDesign, &QPushButton::clicked, this, [this]() {
        if (m_currentImage.isNull()) return;
        const QString nm = m_captionEdit->text().trimmed().isEmpty()
            ? QStringLiteral("QR Kod") : m_captionEdit->text().trimmed();
        emit sendQrToActiveDesign(m_currentImage, nm);
    });

    regenerateQr();
}

QString QrCodePanel::buildPayloadString() const {
    const int mode = m_modeCombo->currentIndex();
    if (mode == 0) return m_urlEdit->text().trimmed();
    if (mode == 1) {
        const QString ssid = m_wifiSsidEdit->text().trimmed();
        if (ssid.isEmpty()) return QString();
        const QString pass = m_wifiPassEdit->text();
        const QString sec = (m_wifiSecCombo->currentIndex() == 0) ? QStringLiteral("WPA")
                          : (m_wifiSecCombo->currentIndex() == 1) ? QStringLiteral("WEP")
                                                                  : QStringLiteral("nopass");
        return QStringLiteral("WIFI:T:%1;S:%2;P:%3;;").arg(sec, ssid, pass);
    }
    return m_plainEdit->toPlainText().trimmed();
}

void QrCodePanel::regenerateQr() {
    const QString payload = buildPayloadString();
    if (payload.isEmpty()) {
        m_currentQr = QrMatrix{};
        m_currentImage = QImage();
        m_previewLabel->setPixmap(QPixmap());
        m_previewLabel->setText(QStringLiteral("QR kod oluşturmak için soldan metin veya adres girin."));
        m_metaLabel->setText(QStringLiteral("İçerik bekleniyor"));
        return;
    }

    m_currentQr = QrCodeEncoder::encodeText(payload);
    if (!m_currentQr.isValid()) {
        m_currentImage = QImage();
        m_previewLabel->setPixmap(QPixmap());
        m_previewLabel->setText(QStringLiteral("Metin çok uzun (en fazla ~200 bayt desteklenir)."));
        m_metaLabel->setText(QStringLiteral("Kapasite aşıldı"));
        return;
    }

    m_currentImage = QrCodeEncoder::renderToImage(m_currentQr, 560, 4, m_fgColor, m_bgColor, m_captionEdit->text());
    m_previewLabel->setPixmap(QPixmap::fromImage(m_currentImage).scaled(
        380, 430, Qt::KeepAspectRatio, Qt::SmoothTransformation));
    m_metaLabel->setText(QStringLiteral("ISO/IEC 18004 · Sürüm %1 (%2×%2 modül) · Hata Düzeltme: M")
                             .arg(m_currentQr.version).arg(m_currentQr.size));
}

void QrCodePanel::exportPngDialog() {
    if (!m_currentQr.isValid()) return;
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("QR Kodu PNG Kaydet"), QStringLiteral("QR_Kod.png"),
        QStringLiteral("PNG Görsel (*.png)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".png"), Qt::CaseInsensitive)) path += QStringLiteral(".png");
    const QImage hiRes = QrCodeEncoder::renderToImage(m_currentQr, 1024, 4, m_fgColor, m_bgColor, m_captionEdit->text());
    hiRes.save(path, "PNG");
    QMessageBox::information(this, QStringLiteral("Kaydedildi"), QStringLiteral("QR kod PNG olarak kaydedildi:\n") + path);
}

void QrCodePanel::exportSvgDialog() {
    if (!m_currentQr.isValid()) return;
    QString path = QFileDialog::getSaveFileName(
        this, QStringLiteral("QR Kodu SVG Kaydet"), QStringLiteral("QR_Kod.svg"),
        QStringLiteral("SVG Vektör (*.svg)"));
    if (path.isEmpty()) return;
    if (!path.endsWith(QStringLiteral(".svg"), Qt::CaseInsensitive)) path += QStringLiteral(".svg");
    QFile f(path);
    if (f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        f.write(QrCodeEncoder::renderToSvg(m_currentQr, 4, m_fgColor, m_bgColor));
        QMessageBox::information(this, QStringLiteral("Kaydedildi"), QStringLiteral("QR kod SVG olarak kaydedildi:\n") + path);
    }
}

} // namespace OkulToren
