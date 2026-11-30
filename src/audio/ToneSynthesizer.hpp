#pragma once

#include "models/DocumentModels.hpp"

#include <QByteArray>
#include <QString>

namespace OkulToren {

class ToneSynthesizer {
public:
    static constexpr int kSampleRate = 44100;

    static QByteArray generateTone(BuiltInToneKind kind, double durationSec = 5.0);
    static QByteArray generateSiren10Kasim(double durationSec = 30.0);
    static QByteArray generateTiTone(double durationSec = 4.0);
    static QByteArray generateCeremonyBell(double durationSec = 2.5);

    static bool writeWavToFile(const QByteArray& wavData, const QString& filePath);
};

} // namespace OkulToren
