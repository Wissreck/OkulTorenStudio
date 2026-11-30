#pragma once

#include <QColor>
#include <QImage>
#include <QRectF>

namespace OkulToren {

enum class PhotoFilterPreset {
    None = 0,
    Grayscale,
    Sepia,
    Vivid,
    Cool,
    Warm,
    HighContrast
};

struct PhotoAdjustments {
    int brightness = 0;   // -100 .. +100
    int contrast = 0;     // -100 .. +100
    int saturation = 0;   // -100 .. +100
    int warmth = 0;       // -100 .. +100
    int sharpness = 0;    // 0 .. 100
    int blurRadius = 0;   // 0 .. 15
    int vignette = 0;     // 0 .. 100
    PhotoFilterPreset filter = PhotoFilterPreset::None;

    bool isIdentity() const {
        return brightness == 0 && contrast == 0 && saturation == 0 &&
               warmth == 0 && sharpness == 0 && blurRadius == 0 &&
               vignette == 0 && filter == PhotoFilterPreset::None;
    }
};

class ImageProcessor {
public:
    static QImage applyAdjustments(const QImage& source, const PhotoAdjustments& adj);
    static QImage rotate90(const QImage& source, bool clockwise);
    static QImage flip(const QImage& source, bool horizontal, bool vertical);
    static QImage cropNormalized(const QImage& source, const QRectF& normRect);

    // Removes background pixels matching keyColor within tolerance (0..150).
    // When contiguousEdgesOnly=true, flood-fills from image borders so interior subject regions stay intact.
    static QImage removeBackground(
        const QImage& source,
        const QColor& keyColor,
        int tolerance = 38,
        bool contiguousEdgesOnly = true);

    static QColor detectCornerKeyColor(const QImage& source);

    static QImage boxBlur(const QImage& source, int radius);
    static QImage sharpen(const QImage& source, int amountPercent);
};

} // namespace OkulToren
