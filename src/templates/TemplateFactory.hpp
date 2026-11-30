#pragma once

#include "models/DocumentModels.hpp"

#include <QStringList>

namespace OkulToren {

class TemplateFactory {
public:
    static QStringList ceremonyPresetNames();
    static ProjectData createProjectFromPreset(int presetIndex, const QString& schoolName = QStringLiteral("Cumhuriyet Anadolu Lisesi"));

    static QVector<CeremonyStep> createCeremonySteps(int presetIndex);
    static QVector<SlideData> createPresentationDeck(int presetIndex, const QString& schoolName);

    static QStringList posterTemplateNames();
    static PosterDocument createPosterFromTemplate(int templateIndex, const QString& schoolName = QStringLiteral("Cumhuriyet Anadolu Lisesi"));
};

} // namespace OkulToren
