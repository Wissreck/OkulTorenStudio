#pragma once

#include <QString>

namespace OkulToren {

class LibreOfficeBridge {
public:
    static QString findExecutable();
    static bool isAvailable();

    static QString convertDocument(
        const QString& inputFilePath,
        const QString& targetExtension,
        const QString& outputDir,
        QString* errorMessage = nullptr);
};

} // namespace OkulToren
