#include "photo/ImageProcessor.hpp"

#include <QQueue>
#include <algorithm>
#include <cmath>
#include <vector>

namespace OkulToren {

namespace {

inline int clamp255(int v) {
    return std::clamp(v, 0, 255);
}

inline int colorDistanceSq(const QColor& a, const QColor& b) {
    const int dr = a.red() - b.red();
    const int dg = a.green() - b.green();
    const int db = a.blue() - b.blue();
    return dr * dr + dg * dg + db * db;
}

} // namespace

QImage ImageProcessor::applyAdjustments(const QImage& source, const PhotoAdjustments& adj) {
    if (source.isNull() || adj.isIdentity()) {
        return source;
    }

    QImage img = source.convertToFormat(QImage::Format_ARGB32);
    if (adj.blurRadius > 0) {
        img = boxBlur(img, adj.blurRadius);
    }

    const int w = img.width();
    const int h = img.height();
    const double cx = w * 0.5;
    const double cy = h * 0.5;
    const double maxDist = std::hypot(cx, cy);

    const double contrastFactor = std::pow((100.0 + adj.contrast) / 100.0, 2.0);
    const double satFactor = (100.0 + adj.saturation) / 100.0;
    const double brightOffset = adj.brightness * 2.55;
    const double warmthShift = adj.warmth * 0.65;
    const double vigStrength = adj.vignette / 100.0;

    for (int y = 0; y < h; ++y) {
        QRgb* line = reinterpret_cast<QRgb*>(img.scanLine(y));
        for (int x = 0; x < w; ++x) {
            const QRgb px = line[x];
            const int a = qAlpha(px);
            if (a == 0) continue;

            double r = qRed(px);
            double g = qGreen(px);
            double b = qBlue(px);

            // Filter preset first
            switch (adj.filter) {
                case PhotoFilterPreset::Grayscale: {
                    const double l = 0.299 * r + 0.587 * g + 0.114 * b;
                    r = g = b = l;
                    break;
                }
                case PhotoFilterPreset::Sepia: {
                    const double nr = 0.393 * r + 0.769 * g + 0.189 * b;
                    const double ng = 0.349 * r + 0.686 * g + 0.168 * b;
                    const double nb = 0.272 * r + 0.534 * g + 0.131 * b;
                    r = nr; g = ng; b = nb;
                    break;
                }
                case PhotoFilterPreset::Vivid: {
                    const double l = 0.299 * r + 0.587 * g + 0.114 * b;
                    r = l + (r - l) * 1.38;
                    g = l + (g - l) * 1.38;
                    b = l + (b - l) * 1.38;
                    break;
                }
                case PhotoFilterPreset::Cool:
                    r -= 12.0;
                    b += 18.0;
                    break;
                case PhotoFilterPreset::Warm:
                    r += 18.0;
                    g += 6.0;
                    b -= 14.0;
                    break;
                case PhotoFilterPreset::HighContrast:
                    r = ((r - 128.0) * 1.35) + 128.0;
                    g = ((g - 128.0) * 1.35) + 128.0;
                    b = ((b - 128.0) * 1.35) + 128.0;
                    break;
                case PhotoFilterPreset::None:
                    break;
            }

            // Brightness
            r += brightOffset;
            g += brightOffset;
            b += brightOffset;

            // Contrast
            r = (r - 128.0) * contrastFactor + 128.0;
            g = (g - 128.0) * contrastFactor + 128.0;
            b = (b - 128.0) * contrastFactor + 128.0;

            // Saturation
            const double luma = 0.299 * r + 0.587 * g + 0.114 * b;
            r = luma + (r - luma) * satFactor;
            g = luma + (g - luma) * satFactor;
            b = luma + (b - luma) * satFactor;

            // Warmth
            r += warmthShift;
            b -= warmthShift;

            // Vignette
            if (vigStrength > 0.01 && maxDist > 1.0) {
                const double distNorm = std::hypot(x - cx, y - cy) / maxDist;
                const double factor = 1.0 - vigStrength * std::pow(distNorm, 2.1) * 0.85;
                r *= factor;
                g *= factor;
                b *= factor;
            }

            line[x] = qRgba(
                clamp255(static_cast<int>(std::round(r))),
                clamp255(static_cast<int>(std::round(g))),
                clamp255(static_cast<int>(std::round(b))),
                a);
        }
    }

    if (adj.sharpness > 0) {
        img = sharpen(img, adj.sharpness);
    }

    return img;
}

QImage ImageProcessor::rotate90(const QImage& source, bool clockwise) {
    if (source.isNull()) return source;
    QTransform tr;
    tr.rotate(clockwise ? 90.0 : -90.0);
    return source.transformed(tr, Qt::SmoothTransformation);
}

QImage ImageProcessor::flip(const QImage& source, bool horizontal, bool vertical) {
    if (source.isNull()) return source;
    return source.mirrored(horizontal, vertical);
}

QImage ImageProcessor::cropNormalized(const QImage& source, const QRectF& normRect) {
    if (source.isNull()) return source;
    const QRectF clamped = normRect.intersected(QRectF(0.0, 0.0, 1.0, 1.0));
    if (clamped.width() < 0.02 || clamped.height() < 0.02) return source;
    const QRect pxRect(
        static_cast<int>(std::round(clamped.x() * source.width())),
        static_cast<int>(std::round(clamped.y() * source.height())),
        std::max(1, static_cast<int>(std::round(clamped.width() * source.width()))),
        std::max(1, static_cast<int>(std::round(clamped.height() * source.height()))));
    return source.copy(pxRect.intersected(source.rect()));
}

QColor ImageProcessor::detectCornerKeyColor(const QImage& source) {
    if (source.isNull()) return Qt::white;
    const QImage img = source.convertToFormat(QImage::Format_ARGB32);
    const QList<QPoint> pts = {
        {0, 0},
        {std::max(0, img.width() - 1), 0},
        {0, std::max(0, img.height() - 1)},
        {std::max(0, img.width() - 1), std::max(0, img.height() - 1)}
    };
    long long r = 0, g = 0, b = 0;
    for (const QPoint& p : pts) {
        const QColor c = img.pixelColor(p);
        r += c.red();
        g += c.green();
        b += c.blue();
    }
    return QColor(static_cast<int>(r / 4), static_cast<int>(g / 4), static_cast<int>(b / 4));
}

QImage ImageProcessor::removeBackground(
    const QImage& source,
    const QColor& keyColor,
    int tolerance,
    bool contiguousEdgesOnly) {
    if (source.isNull()) return source;
    QImage img = source.convertToFormat(QImage::Format_ARGB32);
    const int w = img.width();
    const int h = img.height();
    const int tolSq = (tolerance * tolerance) * 3;
    const int softBandSq = ((tolerance + 14) * (tolerance + 14)) * 3;

    if (!contiguousEdgesOnly) {
        for (int y = 0; y < h; ++y) {
            QRgb* line = reinterpret_cast<QRgb*>(img.scanLine(y));
            for (int x = 0; x < w; ++x) {
                const QColor c = QColor::fromRgba(line[x]);
                const int dSq = colorDistanceSq(c, keyColor);
                if (dSq <= tolSq) {
                    line[x] = qRgba(c.red(), c.green(), c.blue(), 0);
                } else if (dSq <= softBandSq) {
                    const double ratio = double(dSq - tolSq) / std::max(1, softBandSq - tolSq);
                    line[x] = qRgba(c.red(), c.green(), c.blue(), static_cast<int>(c.alpha() * ratio));
                }
            }
        }
        return img;
    }

    // Edge flood-fill BFS
    std::vector<uint8_t> visited(static_cast<size_t>(w) * h, 0);
    QQueue<QPoint> q;

    auto tryPush = [&](int x, int y) {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        const size_t idx = static_cast<size_t>(y) * w + x;
        if (visited[idx]) return;
        const QColor c = img.pixelColor(x, y);
        if (colorDistanceSq(c, keyColor) <= tolSq) {
            visited[idx] = 1;
            q.enqueue(QPoint(x, y));
        }
    };

    for (int x = 0; x < w; ++x) {
        tryPush(x, 0);
        tryPush(x, h - 1);
    }
    for (int y = 0; y < h; ++y) {
        tryPush(0, y);
        tryPush(w - 1, y);
    }

    while (!q.isEmpty()) {
        const QPoint p = q.dequeue();
        const QColor c = img.pixelColor(p);
        img.setPixel(p, qRgba(c.red(), c.green(), c.blue(), 0));
        tryPush(p.x() + 1, p.y());
        tryPush(p.x() - 1, p.y());
        tryPush(p.x(), p.y() + 1);
        tryPush(p.x(), p.y() - 1);
    }

    return img;
}

QImage ImageProcessor::boxBlur(const QImage& source, int radius) {
    if (source.isNull() || radius <= 0) return source;
    const QImage src = source.convertToFormat(QImage::Format_ARGB32);
    const int w = src.width();
    const int h = src.height();
    QImage tmp(w, h, QImage::Format_ARGB32);
    QImage out(w, h, QImage::Format_ARGB32);
    const int r = std::clamp(radius, 1, 18);

    // Horizontal pass
    for (int y = 0; y < h; ++y) {
        const QRgb* sLine = reinterpret_cast<const QRgb*>(src.constScanLine(y));
        QRgb* dLine = reinterpret_cast<QRgb*>(tmp.scanLine(y));
        for (int x = 0; x < w; ++x) {
            int rs = 0, gs = 0, bs = 0, as = 0, cnt = 0;
            const int x0 = std::max(0, x - r);
            const int x1 = std::min(w - 1, x + r);
            for (int kx = x0; kx <= x1; ++kx) {
                const QRgb p = sLine[kx];
                rs += qRed(p); gs += qGreen(p); bs += qBlue(p); as += qAlpha(p);
                ++cnt;
            }
            dLine[x] = qRgba(rs / cnt, gs / cnt, bs / cnt, as / cnt);
        }
    }

    // Vertical pass
    for (int y = 0; y < h; ++y) {
        QRgb* dLine = reinterpret_cast<QRgb*>(out.scanLine(y));
        const int y0 = std::max(0, y - r);
        const int y1 = std::min(h - 1, y + r);
        for (int x = 0; x < w; ++x) {
            int rs = 0, gs = 0, bs = 0, as = 0, cnt = 0;
            for (int ky = y0; ky <= y1; ++ky) {
                const QRgb p = reinterpret_cast<const QRgb*>(tmp.constScanLine(ky))[x];
                rs += qRed(p); gs += qGreen(p); bs += qBlue(p); as += qAlpha(p);
                ++cnt;
            }
            dLine[x] = qRgba(rs / cnt, gs / cnt, bs / cnt, as / cnt);
        }
    }
    return out;
}

QImage ImageProcessor::sharpen(const QImage& source, int amountPercent) {
    if (source.isNull() || amountPercent <= 0) return source;
    const QImage src = source.convertToFormat(QImage::Format_ARGB32);
    const QImage blurred = boxBlur(src, 1);
    QImage out = src;
    const double amt = (amountPercent / 100.0) * 1.4;
    const int w = src.width();
    const int h = src.height();

    for (int y = 0; y < h; ++y) {
        const QRgb* sLine = reinterpret_cast<const QRgb*>(src.constScanLine(y));
        const QRgb* bLine = reinterpret_cast<const QRgb*>(blurred.constScanLine(y));
        QRgb* oLine = reinterpret_cast<QRgb*>(out.scanLine(y));
        for (int x = 0; x < w; ++x) {
            const QRgb sp = sLine[x];
            const QRgb bp = bLine[x];
            const int r = clamp255(static_cast<int>(qRed(sp) + amt * (qRed(sp) - qRed(bp))));
            const int g = clamp255(static_cast<int>(qGreen(sp) + amt * (qGreen(sp) - qGreen(bp))));
            const int b = clamp255(static_cast<int>(qBlue(sp) + amt * (qBlue(sp) - qBlue(bp))));
            oLine[x] = qRgba(r, g, b, qAlpha(sp));
        }
    }
    return out;
}

} // namespace OkulToren
