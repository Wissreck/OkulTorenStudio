#include "io/LibreOfficeBridge.hpp"

#include <QDir>
#include <QFileInfo>
#include <QProcess>
#include <QStandardPaths>
#include <QTemporaryDir>
#include <QUrl>

namespace OkulToren {

QString LibreOfficeBridge::findExecutable() {
    QString exe = QStandardPaths::findExecutable(QStringLiteral("libreoffice"));
    if (!exe.isEmpty()) return exe;

    exe = QStandardPaths::findExecutable(QStringLiteral("soffice"));
    if (!exe.isEmpty()) return exe;

    const QStringList candidates = {
        QStringLiteral("/usr/bin/libreoffice"),
        QStringLiteral("/usr/bin/soffice"),
        QStringLiteral("C:/Program Files/LibreOffice/program/soffice.exe"),
        QStringLiteral("C:/Program Files (x86)/LibreOffice/program/soffice.exe")
    };
    for (const QString& path : candidates) {
        if (QFileInfo::exists(path)) {
            return path;
        }
    }
    return {};
}

bool LibreOfficeBridge::isAvailable() {
    return !findExecutable().isEmpty();
}

QString LibreOfficeBridge::convertDocument(
    const QString& inputFilePath,
    const QString& targetExtension,
    const QString& outputDir,
    QString* errorMessage) {
    const QString exe = findExecutable();
    if (exe.isEmpty()) {
        if (errorMessage) {
            *errorMessage = QStringLiteral("LibreOffice bulunamadı.");
        }
        return {};
    }

    const QFileInfo inFi(inputFilePath);
    if (!inFi.exists()) {
        if (errorMessage) {
            *errorMessage = QStringLiteral("Girdi dosyası bulunamadı: ") + inputFilePath;
        }
        return {};
    }

    QTemporaryDir userProfileDir;
    const QString profileUrl = QUrl::fromLocalFile(userProfileDir.path()).toString();

    QProcess proc;
    QStringList args;
    args << QStringLiteral("-env:UserInstallation=") + profileUrl
         << QStringLiteral("--headless")
         << QStringLiteral("--nologo")
         << QStringLiteral("--nofirststartwizard")
         << QStringLiteral("--convert-to") << targetExtension
         << QStringLiteral("--outdir") << outputDir
         << inFi.absoluteFilePath();

    proc.start(exe, args);
    if (!proc.waitForFinished(60000)) {
        proc.kill();
        if (errorMessage) {
            *errorMessage = QStringLiteral("LibreOffice dönüştürme zaman aşımına uğradı.");
        }
        return {};
    }

    const QString cleanExt = targetExtension.section(QLatin1Char(':'), 0, 0);
    const QString expectedOut = QDir(outputDir).filePath(inFi.completeBaseName() + QLatin1Char('.') + cleanExt);
    if (QFileInfo::exists(expectedOut)) {
        return expectedOut;
    }

    if (errorMessage) {
        *errorMessage = QStringLiteral("LibreOffice çıktı üretemedi: ")
                      + QString::fromUtf8(proc.readAllStandardError());
    }
    return {};
}

} // namespace OkulToren
