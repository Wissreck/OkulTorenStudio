#pragma once

#include <QByteArray>
#include <QColor>
#include <QImage>
#include <QString>
#include <QVector>

namespace OkulToren {

struct QrMatrix {
    int size = 0; // 21..57 (Versions 1..10)
    int version = 0;
    QVector<bool> modules; // row-major, size * size

    bool isValid() const { return size > 0 && modules.size() == size * size; }
    bool at(int r, int c) const {
        if (r < 0 || c < 0 || r >= size || c >= size) return false;
        return modules[r * size + c];
    }
};

class QrCodeEncoder {
public:
    // Encodes UTF-8 text into a standards-compliant ISO/IEC 18004 QR Code (ECC Level M, Versions 1..10).
    static QrMatrix encodeText(const QString& text);

    // Renders a crisp QR matrix to a QImage with optional bottom caption.
    static QImage renderToImage(
        const QrMatrix& qr,
        int pixelSize = 512,
        int quietZoneModules = 4,
        const QColor& fgColor = QColor("#0F172A"),
        const QColor& bgColor = Qt::white,
        const QString& caption = QString());

    // Generates a clean standalone SVG vector document for sharp printing / canvas embedding.
    static QByteArray renderToSvg(
        const QrMatrix& qr,
        int quietZoneModules = 4,
        const QColor& fgColor = QColor("#0F172A"),
        const QColor& bgColor = Qt::white);
};

} // namespace OkulToren
