#include "petition/PetitionModels.hpp"
#include "models/DocumentModels.hpp"

#include <QDir>
#include <QFile>
#include <QFont>
#include <QJsonDocument>
#include <QPageLayout>
#include <QPageSize>
#include <QPdfWriter>
#include <QRegularExpression>
#include <QStandardPaths>
#include <QTextOption>
#include <algorithm>

namespace OkulToren {

namespace {

QString substituteField(QString input, const QHash<QString, QString>& values) {
    static const QRegularExpression re(QStringLiteral(R"(\{\{\s*([A-Za-z0-9_ÇĞİÖŞÜçğıöşü]+)\s*\}\})"));
    auto it = re.globalMatch(input);
    QVector<QPair<QString, QString>> replacements;
    while (it.hasNext()) {
        const auto m = it.next();
        const QString fullToken = m.captured(0);
        const QString key = m.captured(1);
        const QString val = values.value(key).trimmed();
        replacements.append({fullToken, val.isEmpty() ? QStringLiteral("[%1]").arg(key) : val});
    }
    for (const auto& pair : replacements) {
        input.replace(pair.first, pair.second);
    }
    return input;
}

} // namespace

QStringList PetitionTemplate::extractPlaceholders() const {
    const QString combined = authorityHeader + QLatin1Char('\n') +
                             subjectLine + QLatin1Char('\n') +
                             dateText + QLatin1Char('\n') +
                             bodyText + QLatin1Char('\n') +
                             petitionerName + QLatin1Char('\n') +
                             petitionerTitle + QLatin1Char('\n') +
                             footerAttachmentAndAddress;

    static const QRegularExpression re(QStringLiteral(R"(\{\{\s*([A-Za-z0-9_ÇĞİÖŞÜçğıöşü]+)\s*\}\})"));
    QStringList list;
    auto it = re.globalMatch(combined);
    while (it.hasNext()) {
        const QString key = it.next().captured(1);
        if (!list.contains(key)) {
            list.append(key);
        }
    }
    return list;
}

PetitionTemplate PetitionTemplate::resolvedWith(const QHash<QString, QString>& values) const {
    PetitionTemplate out = *this;
    out.authorityHeader = substituteField(authorityHeader, values);
    out.subjectLine = substituteField(subjectLine, values);
    out.dateText = substituteField(dateText, values);
    out.bodyText = substituteField(bodyText, values);
    out.petitionerName = substituteField(petitionerName, values);
    out.petitionerTitle = substituteField(petitionerTitle, values);
    out.footerAttachmentAndAddress = substituteField(footerAttachmentAndAddress, values);
    return out;
}

QJsonObject PetitionTemplate::toJson() const {
    QJsonObject obj;
    obj["id"] = id.isEmpty() ? CanvasElementData::createId() : id;
    obj["templateName"] = templateName;
    obj["authorityHeader"] = authorityHeader;
    obj["subjectLine"] = subjectLine;
    obj["dateText"] = dateText;
    obj["bodyText"] = bodyText;
    obj["petitionerName"] = petitionerName;
    obj["petitionerTitle"] = petitionerTitle;
    obj["footerAttachmentAndAddress"] = footerAttachmentAndAddress;
    obj["fontFamily"] = fontFamily;
    obj["fontSizePt"] = fontSizePt;
    obj["marginMm"] = marginMm;
    return obj;
}

PetitionTemplate PetitionTemplate::fromJson(const QJsonObject& obj) {
    PetitionTemplate p;
    p.id = obj["id"].toString();
    if (p.id.isEmpty()) p.id = CanvasElementData::createId();
    p.templateName = obj["templateName"].toString(QStringLiteral("Dilekçe Taslağı"));
    p.authorityHeader = obj["authorityHeader"].toString();
    p.subjectLine = obj["subjectLine"].toString();
    p.dateText = obj["dateText"].toString();
    p.bodyText = obj["bodyText"].toString();
    p.petitionerName = obj["petitionerName"].toString();
    p.petitionerTitle = obj["petitionerTitle"].toString();
    p.footerAttachmentAndAddress = obj["footerAttachmentAndAddress"].toString();
    p.fontFamily = obj["fontFamily"].toString(QStringLiteral("DejaVu Serif"));
    p.fontSizePt = std::clamp(obj["fontSizePt"].toInt(12), 8, 22);
    p.marginMm = std::clamp(obj["marginMm"].toDouble(22.0), 10.0, 45.0);
    return p;
}

QString PetitionStorage::storageDirPath() {
    const QString base = QStandardPaths::writableLocation(QStandardPaths::AppDataLocation);
    const QString dir = QDir(base).filePath(QStringLiteral("petitions"));
    QDir().mkpath(dir);
    return dir;
}

QVector<PetitionTemplate> PetitionStorage::loadAllTemplates(const QString& customDir) {
    const QString dirPath = customDir.isEmpty() ? storageDirPath() : customDir;
    QDir dir(dirPath);
    QVector<PetitionTemplate> list;
    const QStringList files = dir.entryList({QStringLiteral("*.json")}, QDir::Files, QDir::Name);
    for (const QString& fileName : files) {
        QFile f(dir.filePath(fileName));
        if (!f.open(QIODevice::ReadOnly)) continue;
        QJsonParseError err{};
        const QJsonDocument doc = QJsonDocument::fromJson(f.readAll(), &err);
        if (err.error == QJsonParseError::NoError && doc.isObject()) {
            list.append(PetitionTemplate::fromJson(doc.object()));
        }
    }
    return list;
}

bool PetitionStorage::saveTemplate(const PetitionTemplate& tpl, const QString& customDir, QString* errorMessage) {
    const QString dirPath = customDir.isEmpty() ? storageDirPath() : customDir;
    QDir().mkpath(dirPath);

    PetitionTemplate copy = tpl;
    if (copy.id.isEmpty()) copy.id = CanvasElementData::createId();

    const QString filePath = QDir(dirPath).filePath(copy.id + QStringLiteral(".json"));
    QFile f(filePath);
    if (!f.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        if (errorMessage) *errorMessage = QStringLiteral("Dilekçe taslağı kaydedilemedi: ") + f.errorString();
        return false;
    }
    const QByteArray bytes = QJsonDocument(copy.toJson()).toJson(QJsonDocument::Indented);
    return f.write(bytes) == bytes.size();
}

bool PetitionStorage::deleteTemplate(const QString& templateId, const QString& customDir) {
    if (templateId.isEmpty()) return false;
    const QString dirPath = customDir.isEmpty() ? storageDirPath() : customDir;
    return QFile::remove(QDir(dirPath).filePath(templateId + QStringLiteral(".json")));
}

void PetitionStorage::paintFormalA4Petition(
    QPainter* painter,
    const QRectF& pageRectPx,
    const PetitionTemplate& resolvedPetition) {
    painter->save();
    painter->setRenderHint(QPainter::Antialiasing, true);
    painter->setRenderHint(QPainter::TextAntialiasing, true);

    // Paint onto a standardized logical A4 coordinate space (1240 x 1754) and scale cleanly to any device
    constexpr double kLogW = 1240.0;
    constexpr double kLogH = 1754.0;
    painter->translate(pageRectPx.topLeft());
    painter->scale(pageRectPx.width() / kLogW, pageRectPx.height() / kLogH);

    const QRectF page(0.0, 0.0, kLogW, kLogH);
    painter->fillRect(page, Qt::white);

    // 210mm width -> 1240 logical px => ~5.905 px per mm
    const double marginPx = std::clamp(resolvedPetition.marginMm * 5.905, 60.0, 260.0);
    const QRectF content = page.adjusted(marginPx, marginPx, -marginPx, -marginPx);

    const int basePx = std::max(14, static_cast<int>(resolvedPetition.fontSizePt * 2.15));
    QFont headerFont(resolvedPetition.fontFamily);
    headerFont.setPixelSize(basePx + 3);
    headerFont.setBold(true);

    QFont bodyFont(resolvedPetition.fontFamily);
    bodyFont.setPixelSize(basePx);
    bodyFont.setBold(false);

    QFont boldFont = bodyFont;
    boldFont.setBold(true);

    painter->setPen(QColor(15, 23, 42));

    double y = content.top() + 30.0;

    // 1. Centered Official Authority Header (T.C. / KAYMAKAMLIK / MÜDÜRLÜK)
    {
        painter->setFont(headerFont);
        QTextOption opt(Qt::AlignHCenter | Qt::AlignTop);
        opt.setWrapMode(QTextOption::WordWrap);
        const QRectF hdrBox(content.left(), y, content.width(), 180.0);
        painter->drawText(hdrBox, resolvedPetition.authorityHeader.toUpper(), opt);
        const int lineCount = std::max<qsizetype>(1, resolvedPetition.authorityHeader.split(QLatin1Char('\n')).size());
        y += lineCount * (basePx + 12) + 45.0;
    }

    // 2. Subject Line (Left) & Date (Right)
    {
        painter->setFont(boldFont);
        if (!resolvedPetition.subjectLine.trimmed().isEmpty()) {
            painter->drawText(QRectF(content.left(), y, content.width() * 0.65, basePx + 14),
                              Qt::AlignLeft | Qt::AlignVCenter, resolvedPetition.subjectLine);
        }
        if (!resolvedPetition.dateText.trimmed().isEmpty()) {
            painter->drawText(QRectF(content.left() + content.width() * 0.55, y, content.width() * 0.45, basePx + 14),
                              Qt::AlignRight | Qt::AlignVCenter, resolvedPetition.dateText);
        }
        y += basePx + 48.0;
    }

    // 3. Main Body Text (Indented paragraph style)
    {
        painter->setFont(bodyFont);
        QTextOption bodyOpt(Qt::AlignLeft | Qt::AlignTop);
        bodyOpt.setWrapMode(QTextOption::WordWrap);
        const QString indentedBody = QStringLiteral("        ") +
                                     resolvedPetition.bodyText.trimmed().replace(QStringLiteral("\n"), QStringLiteral("\n        "));
        const QRectF bodyBox(content.left(), y, content.width(), 560.0);
        painter->drawText(bodyBox, indentedBody, bodyOpt);

        const int approxLines = std::max(3, static_cast<int>(indentedBody.size() / 62) +
                                            static_cast<int>(indentedBody.count(QLatin1Char('\n'))) + 1);
        y += approxLines * (basePx + 12) + 80.0;
    }

    // 4. Right-aligned Signature Block (İmza / Ad Soyad / Ünvan)
    {
        const double sigW = 360.0;
        const QRectF sigBox(content.right() - sigW, y, sigW, 160.0);
        painter->setFont(bodyFont);
        painter->drawText(QRectF(sigBox.left(), sigBox.top(), sigW, basePx + 10),
                          Qt::AlignHCenter, QStringLiteral("İmza"));
        painter->setFont(boldFont);
        painter->drawText(QRectF(sigBox.left(), sigBox.top() + basePx + 34, sigW, basePx + 12),
                          Qt::AlignHCenter, resolvedPetition.petitionerName);
        painter->setFont(bodyFont);
        painter->drawText(QRectF(sigBox.left(), sigBox.top() + (basePx * 2) + 50, sigW, basePx + 12),
                          Qt::AlignHCenter, resolvedPetition.petitionerTitle);
        y += 190.0;
    }

    // 5. Bottom-Left Attachments & Contact Address Block (EKLER / ADRES)
    if (!resolvedPetition.footerAttachmentAndAddress.trimmed().isEmpty()) {
        const double footerY = std::max(y, content.bottom() - 220.0);
        painter->setFont(bodyFont);
        QTextOption fOpt(Qt::AlignLeft | Qt::AlignTop);
        fOpt.setWrapMode(QTextOption::WordWrap);
        painter->drawText(QRectF(content.left(), footerY, content.width() * 0.65, 210.0),
                          resolvedPetition.footerAttachmentAndAddress, fOpt);
    }

    painter->restore();
}

bool PetitionStorage::exportPetitionToPdf(
    const PetitionTemplate& resolvedPetition,
    const QString& outputPdfPath,
    QString* errorMessage) {
    QPdfWriter writer(outputPdfPath);
    writer.setResolution(300);
    writer.setPageLayout(QPageLayout(
        QPageSize(QPageSize::A4),
        QPageLayout::Portrait,
        QMarginsF(0, 0, 0, 0)));

    QPainter painter(&writer);
    if (!painter.isActive()) {
        if (errorMessage) *errorMessage = QStringLiteral("PDF oluşturulamadı: ") + outputPdfPath;
        return false;
    }
    paintFormalA4Petition(&painter, QRectF(0, 0, writer.width(), writer.height()), resolvedPetition);
    painter.end();
    return true;
}

} // namespace OkulToren
