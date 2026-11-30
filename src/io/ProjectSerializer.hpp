#pragma once

#include "models/DocumentModels.hpp"

#include <QString>

namespace OkulToren {

class ProjectSerializer {
public:
    static bool saveProject(const ProjectData& project, const QString& filePath, QString* errorMessage = nullptr);
    static bool loadProject(const QString& filePath, ProjectData& outProject, QString* errorMessage = nullptr);

    static bool savePosterFile(const PosterDocument& poster, const QString& filePath, QString* errorMessage = nullptr);
    static bool loadPosterFile(const QString& filePath, PosterDocument& outPoster, QString* errorMessage = nullptr);
};

} // namespace OkulToren
