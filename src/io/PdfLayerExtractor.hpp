#pragma once

#include "models/DocumentModels.hpp"

#include <QImage>
#include <QString>
#include <QVector>

namespace OkulToren {

class PdfLayerExtractor {
public:
    static bool importPdfAsSlides(
        const QString& pdfPath,
        QVector<SlideData>& outSlides,
        bool extractEditableTextLayers = true,
        QString* errorMessage = nullptr);

    static bool importPdfAsPoster(
        const QString& pdfPath,
        int pageIndex,
        PosterDocument& outPoster,
        bool extractEditableTextLayers = true,
        QString* errorMessage = nullptr);

    static QImage renderPdfPageImage(const QString& pdfPath, int pageIndex, double dpi = 150.0);

    static bool exportSlidesToPdf(
        const QVector<SlideData>& slides,
        const QString& outputPdfPath,
        QString* errorMessage = nullptr);

    static bool exportPosterToPdf(
        const PosterDocument& poster,
        const QString& outputPdfPath,
        QString* errorMessage = nullptr);
};

} // namespace OkulToren
