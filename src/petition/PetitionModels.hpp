#pragma once

#include <QHash>
#include <QJsonObject>
#include <QPainter>
#include <QRectF>
#include <QString>
#include <QStringList>
#include <QVector>

namespace OkulToren {

struct PetitionTemplate {
    QString id;
    QString templateName = QStringLiteral("Yeni Dilekçe Taslağı");
    QString authorityHeader = QStringLiteral("T.C.\n{{ILCE_ADI}} KAYMAKAMLIĞI\n{{OKUL_ADI}} MÜDÜRLÜĞÜNE");
    QString subjectLine = QStringLiteral("Konu: {{KONU}}");
    QString dateText = QStringLiteral("{{TARIH}}");
    QString bodyText = QStringLiteral(
        "Okulunuzda {{GOREV_UNVAN}} olarak görev yapmaktayım. {{ACIKLAMA}} hususunda gereğini bilgilerinize arz ederim.");
    QString petitionerName = QStringLiteral("{{AD_SOYAD}}");
    QString petitionerTitle = QStringLiteral("{{GOREV_UNVAN}}");
    QString footerAttachmentAndAddress = QStringLiteral("Adres: {{ADRES}}\nTel: {{TELEFON}}\nEk: {{EKLER}}");

    QString fontFamily = QStringLiteral("DejaVu Serif");
    int fontSizePt = 12;
    double marginMm = 22.0;

    // Extracts all unique {{PLACEHOLDER}} keys in order of appearance across header, subject, date, body, signature, and footer
    QStringList extractPlaceholders() const;

    // Substitutes {{KEY}} with values from map (or leaves [KEY] if empty)
    PetitionTemplate resolvedWith(const QHash<QString, QString>& values) const;

    QJsonObject toJson() const;
    static PetitionTemplate fromJson(const QJsonObject& obj);
};

class PetitionStorage {
public:
    static QString storageDirPath();

    static QVector<PetitionTemplate> loadAllTemplates(const QString& customDir = QString());
    static bool saveTemplate(const PetitionTemplate& tpl, const QString& customDir = QString(), QString* errorMessage = nullptr);
    static bool deleteTemplate(const QString& templateId, const QString& customDir = QString());

    // Renders an A4 formal Turkish petition onto any QPainter (preview widget, QPdfWriter, or QPrinter)
    static void paintFormalA4Petition(
        QPainter* painter,
        const QRectF& pageRectPx,
        const PetitionTemplate& resolvedPetition);

    static bool exportPetitionToPdf(
        const PetitionTemplate& resolvedPetition,
        const QString& outputPdfPath,
        QString* errorMessage = nullptr);
};

} // namespace OkulToren
