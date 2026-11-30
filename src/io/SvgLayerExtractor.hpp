#pragma once

#include "models/DocumentModels.hpp"

#include <QString>

namespace OkulToren {

class SvgLayerExtractor {
public:
    static bool importSvgAsPoster(
        const QString& svgFilePath,
        PosterDocument& outPoster,
        QString* errorMessage = nullptr);

    static bool exportPosterToSvg(
        const PosterDocument& poster,
        const QString& outputSvgPath,
        QString* errorMessage = nullptr);
};

} // namespace OkulToren
