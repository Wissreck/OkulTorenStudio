#pragma once

#include <QByteArray>
#include <QColor>
#include <QJsonArray>
#include <QJsonObject>
#include <QRectF>
#include <QSizeF>
#include <QString>
#include <QTime>
#include <QUuid>
#include <QVector>

namespace OkulToren {

enum class ElementType {
    Text = 0,
    Shape,
    Image,
    SvgVector,
    Table,
    Group,
    Media,
    BackgroundPatch
};

enum class ShapeKind {
    Rectangle = 0,
    RoundedRect,
    Ellipse,
    Triangle,
    Diamond,
    Pentagon,
    Hexagon,
    Star5,
    Star8,
    CrescentStar,
    ArrowRight,
    ArrowLeft,
    ArrowUp,
    ArrowDown,
    Line,
    Callout,
    BannerRibbon,
    FrameBorder,
    BadgeRosette
};

enum class SlideTransitionType {
    None = 0,
    Fade,
    PushLeft,
    PushUp,
    WipeRight,
    ZoomIn
};

enum class ObjectAnimationType {
    None = 0,
    Appear,
    FadeIn,
    FlyInLeft,
    FlyInBottom,
    ZoomIn
};

enum class AnimationTrigger {
    OnClick = 0,
    WithPrevious,
    AfterPrevious
};

struct ObjectAnimation {
    ObjectAnimationType type = ObjectAnimationType::None;
    AnimationTrigger trigger = AnimationTrigger::OnClick;
    int durationMs = 500;
    int delayMs = 0;

    QJsonObject toJson() const;
    static ObjectAnimation fromJson(const QJsonObject& obj);
};

struct TableCellData {
    QString text;
    QColor bgColor = QColor(255, 255, 255, 235);
    QColor textColor = QColor(25, 30, 40);
    bool bold = false;
    Qt::Alignment alignment = Qt::AlignCenter;

    QJsonObject toJson() const;
    static TableCellData fromJson(const QJsonObject& obj);
};

struct CanvasElementData {
    QString id;
    QString name;
    ElementType type = ElementType::Text;
    ShapeKind shapeKind = ShapeKind::Rectangle;

    QRectF rect = QRectF(100, 100, 320, 120);
    double rotation = 0.0;
    double opacity = 1.0;
    double zValue = 0.0;
    bool locked = false;
    bool visible = true;

    // Text styling
    QString text;
    QString fontFamily = QStringLiteral("DejaVu Sans");
    double fontSize = 28.0;
    bool bold = false;
    bool italic = false;
    bool underline = false;
    QColor textColor = QColor(255, 255, 255);
    Qt::Alignment textAlignment = Qt::AlignLeft | Qt::AlignVCenter;
    double lineSpacing = 1.15;
    bool textShadow = false;

    // Fill & stroke styling
    QColor fillColor = QColor(0, 0, 0, 0);
    QColor fillColor2 = QColor(180, 20, 30);
    bool useGradientFill = false;
    QColor strokeColor = QColor(255, 255, 255, 0);
    double strokeWidth = 2.0;
    double cornerRadius = 14.0;

    // Image & SVG
    QByteArray imageData;
    QString imageFormat = QStringLiteral("PNG");
    QString sourceFilePath;
    QRectF cropNormalized = QRectF(0.0, 0.0, 1.0, 1.0);
    QByteArray svgData;

    // Table
    int rows = 3;
    int cols = 3;
    QVector<QVector<TableCellData>> cells;

    // Group children (coordinates relative to group rect top-left or canvas; stored relative to group rect.topLeft())
    QVector<CanvasElementData> children;

    // Embedded audio/video media
    QString mediaPath;
    bool mediaIsVideo = true;
    bool autoPlay = false;
    bool loopMedia = false;

    // Animation
    ObjectAnimation animation;

    static QString createId();
    void ensureValidTable();
    QJsonObject toJson() const;
    static CanvasElementData fromJson(const QJsonObject& obj);
};

enum class BackgroundFillMode {
    Solid = 0,
    LinearGradient,
    RadialGradient,
    Image
};

struct BackgroundStyle {
    BackgroundFillMode mode = BackgroundFillMode::Solid;
    QColor color1 = QColor(18, 26, 42);
    QColor color2 = QColor(42, 62, 98);
    double angleDeg = 135.0;
    QByteArray imageData;
    QString imageFormat = QStringLiteral("PNG");

    QJsonObject toJson() const;
    static BackgroundStyle fromJson(const QJsonObject& obj);
};

struct SlideData {
    QString id;
    QString title = QStringLiteral("Slayt");
    QSizeF size = QSizeF(1920.0, 1080.0);
    BackgroundStyle background;
    QVector<CanvasElementData> elements;
    QString speakerNotes;
    SlideTransitionType transition = SlideTransitionType::Fade;
    int transitionDurationMs = 450;

    static SlideData createDefault(const QString& title = QStringLiteral("Yeni Slayt"));
    QJsonObject toJson() const;
    static SlideData fromJson(const QJsonObject& obj);
};

enum class PosterPagePreset {
    A4_Portrait = 0,
    A4_Landscape,
    A3_Portrait,
    SocialSquare,
    Custom
};

struct PosterDocument {
    QString id;
    QString title = QStringLiteral("Tören Afişi");
    PosterPagePreset preset = PosterPagePreset::A4_Portrait;
    QSizeF pageSize = QSizeF(1240.0, 1754.0); // Exact 150 DPI logical A4, exported at 2x (300 DPI: 2480x3508)
    BackgroundStyle background;
    QVector<CanvasElementData> elements;

    static QSizeF presetSize(PosterPagePreset preset);
    static PosterDocument createDefault(const QString& title = QStringLiteral("Yeni Afiş"));
    QJsonObject toJson() const;
    static PosterDocument fromJson(const QJsonObject& obj);
};

enum class BuiltInToneKind {
    None = 0,
    Siren10Kasim,
    TiTone,
    CeremonyBell
};

enum class CeremonyStepType {
    Announcement = 0,
    MomentOfSilence,
    NationalAnthem,
    Siren,
    AudioTrack,
    SpeechOrPoem,
    SlideCue
};

struct CeremonyStep {
    QString id;
    QString title;
    CeremonyStepType type = CeremonyStepType::Announcement;
    int durationSec = 60;
    QString audioFilePath;
    BuiltInToneKind builtInTone = BuiltInToneKind::None;
    int linkedSlideIndex = -1;
    QString speakerPromptText;
    QString lowerThirdText;
    bool autoAdvanceNext = false;
    bool completed = false;

    QJsonObject toJson() const;
    static CeremonyStep fromJson(const QJsonObject& obj);
};

enum class TriggerActionKind {
    Chain10Kasim = 0,     // Siren + Saygı Duruşu + Ti + İstiklal Marşı
    MomentOfSilenceOnly,  // Ti + Saygı Duruşu + Ti
    StartCeremonyFlow,    // Tören akışını baştan başlat
    SirenOnly             // Sadece Siren
};

struct ScheduledTrigger {
    QString id;
    QString title = QStringLiteral("10 Kasım 09:05 Otomatik Siren & Saygı Duruşu");
    bool enabled = false;
    QTime targetTime = QTime(9, 5, 0);
    TriggerActionKind action = TriggerActionKind::Chain10Kasim;
    int silenceDurationSec = 120;
    bool playAnthemAfter = true;
    QString anthemFilePath;

    QJsonObject toJson() const;
    static ScheduledTrigger fromJson(const QJsonObject& obj);
};

struct AudioLibraryItem {
    QString id;
    QString title;
    QString category; // "Marş", "Siren / Ton", "Fon Müziği"
    QString filePath;
    bool isBuiltIn = false;
    BuiltInToneKind builtInTone = BuiltInToneKind::None;
    int builtInDurationSec = 15;

    QJsonObject toJson() const;
    static AudioLibraryItem fromJson(const QJsonObject& obj);
};

struct ProjectData {
    QString projectTitle = QStringLiteral("Okul Tören Projesi");
    QString schoolName = QStringLiteral("Cumhuriyet Anadolu Lisesi");
    QVector<SlideData> slides;
    QVector<PosterDocument> posters;
    int activePosterIndex = 0;
    QVector<CeremonyStep> ceremonySteps;
    QVector<ScheduledTrigger> triggers;
    QVector<AudioLibraryItem> audioLibrary;

    QJsonObject toJson() const;
    static ProjectData fromJson(const QJsonObject& obj);
};

QString elementTypeDisplayName(ElementType type);
QString shapeKindDisplayName(ShapeKind kind);
QString ceremonyStepTypeDisplayName(CeremonyStepType type);

} // namespace OkulToren
