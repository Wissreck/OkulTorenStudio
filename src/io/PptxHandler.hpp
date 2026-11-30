#pragma once

#include "models/DocumentModels.hpp"

#include <QString>
#include <QVector>

namespace OkulToren {

class PptxHandler {
public:
    // Supports .pptx, .ppt, and .odp (via OpenXML + LibreOffice hybrid bridge)
    static bool importPresentation(
        const QString& filePath,
        QVector<SlideData>& outSlides,
        QString* errorMessage = nullptr);

    static bool exportPresentation(
        const QVector<SlideData>& slides,
        const QString& outputPptxPath,
        QString* errorMessage = nullptr);

    static bool importFirstSlideAsPoster(
        const QString& filePath,
        PosterDocument& outPoster,
        QString* errorMessage = nullptr);

    static bool exportPosterToPptx(
        const PosterDocument& poster,
        const QString& outputPptxPath,
        QString* errorMessage = nullptr);
};

} // namespace OkulToren
