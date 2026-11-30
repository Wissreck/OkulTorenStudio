#include "io/ProjectSerializer.hpp"

#include <QFile>
#include <QJsonDocument>

namespace OkulToren {

bool ProjectSerializer::saveProject(const ProjectData& project, const QString& filePath, QString* errorMessage) {
    QFile file(filePath);
    if (!file.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya yazılamadı: ") + file.errorString();
        return false;
    }
    const QJsonDocument doc(project.toJson());
    const QByteArray bytes = doc.toJson(QJsonDocument::Indented);
    if (file.write(bytes) != bytes.size()) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya yazma hatası: ") + file.errorString();
        return false;
    }
    return true;
}

bool ProjectSerializer::loadProject(const QString& filePath, ProjectData& outProject, QString* errorMessage) {
    QFile file(filePath);
    if (!file.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("Dosya açılamadı: ") + file.errorString();
        return false;
    }
    QJsonParseError err{};
    const QJsonDocument doc = QJsonDocument::fromJson(file.readAll(), &err);
    if (err.error != QJsonParseError::NoError || !doc.isObject()) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçersiz proje dosyası: ") + err.errorString();
        return false;
    }
    outProject = ProjectData::fromJson(doc.object());
    return true;
}

bool ProjectSerializer::savePosterFile(const PosterDocument& poster, const QString& filePath, QString* errorMessage) {
    QFile file(filePath);
    if (!file.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("Afiş dosyası yazılamadı: ") + file.errorString();
        return false;
    }
    const QJsonDocument doc(poster.toJson());
    const QByteArray bytes = doc.toJson(QJsonDocument::Indented);
    return file.write(bytes) == bytes.size();
}

bool ProjectSerializer::loadPosterFile(const QString& filePath, PosterDocument& outPoster, QString* errorMessage) {
    QFile file(filePath);
    if (!file.open(QIODevice::ReadOnly)) {
        if (errorMessage) *errorMessage = QStringLiteral("Afiş dosyası açılamadı: ") + file.errorString();
        return false;
    }
    QJsonParseError err{};
    const QJsonDocument doc = QJsonDocument::fromJson(file.readAll(), &err);
    if (err.error != QJsonParseError::NoError || !doc.isObject()) {
        if (errorMessage) *errorMessage = QStringLiteral("Geçersiz afiş dosyası: ") + err.errorString();
        return false;
    }
    outPoster = PosterDocument::fromJson(doc.object());
    return true;
}

} // namespace OkulToren
