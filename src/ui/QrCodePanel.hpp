#pragma once

#include "tools/QrCodeEncoder.hpp"

#include <QColor>
#include <QComboBox>
#include <QImage>
#include <QLabel>
#include <QLineEdit>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QWidget>

namespace OkulToren {

class QrCodePanel : public QWidget {
    Q_OBJECT
public:
    explicit QrCodePanel(QWidget* parent = nullptr);

signals:
    void sendQrToActiveDesign(const QImage& image, const QString& name);

private slots:
    void regenerateQr();
    void exportPngDialog();
    void exportSvgDialog();

private:
    QString buildPayloadString() const;

    QComboBox* m_modeCombo = nullptr; // 0=URL, 1=Wi-Fi, 2=Metin
    QLineEdit* m_urlEdit = nullptr;
    QWidget* m_wifiBox = nullptr;
    QLineEdit* m_wifiSsidEdit = nullptr;
    QLineEdit* m_wifiPassEdit = nullptr;
    QComboBox* m_wifiSecCombo = nullptr;
    QPlainTextEdit* m_plainEdit = nullptr;

    QLineEdit* m_captionEdit = nullptr;
    QPushButton* m_btnFgColor = nullptr;
    QPushButton* m_btnBgColor = nullptr;
    QColor m_fgColor = QColor("#0F172A");
    QColor m_bgColor = Qt::white;

    QLabel* m_previewLabel = nullptr;
    QLabel* m_metaLabel = nullptr;
    QrMatrix m_currentQr;
    QImage m_currentImage;
};

} // namespace OkulToren
