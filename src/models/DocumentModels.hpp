#pragma once

#include <QByteArray>
#include <QColor>
#include <QJsonArray>
#include <QJsonObject>
#include <QRectF>
#include <QSizeF>
#include <QString>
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
    int durationMs = 450;
    int delayMs = 0;

    QJsonObject toJson() const;
    static ObjectAnimation fromJson(const QJsonObject& obj);
};

struct TableCellData {
    QString text;
    QColor bgColor = QColor(255, 255, 255);
    QColor textColor = QColor(15, 23, 42);
    bool bold = false;
    Qt::Alignment alignment = Qt::AlignCenter;

    QJsonObject toJson() const;
    static TableCellData fromJson(const QJsonObject& obj);
};

struct CanvasElementData {
    QString id;
    QString name;
    ElementType type = ElementType::Text;
    ShapeKind shapeKind = ShapeKind::RoundedRect;

    QRectF rect = QRectF(120, 120, 360, 120);
    double rotation = 0.0;
    double opacity = 1.0;
    double zValue = 0.0;
    bool locked = false;
    bool visible = true;

    // Text styling
    QString text;
    QString fontFamily = QStringLiteral("DejaVu Sans");
    double fontSize = 32.0;
    bool bold = false;
    bool italic = false;
    bool underline = false;
    QColor textColor = QColor(15, 23, 42);
    Qt::Alignment textAlignment = Qt::AlignLeft | Qt::AlignVCenter;
    double lineSpacing = 1.15;
    bool textShadow = false;

    // Fill & stroke styling
    QColor fillColor = QColor(0, 0, 0, 0);
    QColor fillColor2 = QColor(37, 99, 235);
    bool useGradientFill = false;
    QColor strokeColor = QColor(0, 0, 0, 0);
    double strokeWidth = 2.0;
    double cornerRadius = 12.0;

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

    // Group children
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
    QColor color1 = QColor(255, 255, 255);
    QColor color2 = QColor(241, 245, 249);
    double angleDeg = 135.0;
    QByteArray imageData;
    QString imageFormat = QStringLiteral("PNG");

    QJsonObject toJson() const;
    static BackgroundStyle fromJson(const QJsonObject& obj);
};

enum class PagePreset {
    Presentation_16_9 = 0,
    Presentation_4_3,
    Poster_A4_Portrait,
    Poster_A4_Landscape,
    Poster_A3_Portrait,
    Social_Square,
    Custom
};

struct SlideData {
    QString id;
    QString title = QStringLiteral("Sayfa 1");
    QSizeF size = QSizeF(1920.0, 1080.0);
    BackgroundStyle background;
    QVector<CanvasElementData> elements;
    QString speakerNotes;
    SlideTransitionType transition = SlideTransitionType::None;
    int transitionDurationMs = 400;

    static QSizeF presetDimensions(PagePreset preset);
    static SlideData createBlank(const QString& title = QStringLiteral("Sayfa 1"), PagePreset preset = PagePreset::Presentation_16_9);
    QJsonObject toJson() const;
    static SlideData fromJson(const QJsonObject& obj);
};

// Kept as alias/adapter so Poster SVG/PDF helpers work seamlessly with unified pages
struct PosterDocument {
    QString id;
    QString title = QStringLiteral("Tasarım");
    PagePreset preset = PagePreset::Poster_A4_Portrait;
    QSizeF pageSize = QSizeF(1240.0, 1754.0);
    BackgroundStyle background;
    QVector<CanvasElementData> elements;

    static PosterDocument fromSlide(const SlideData& slide);
    SlideData toSlide() const;
    QJsonObject toJson() const;
    static PosterDocument fromJson(const QJsonObject& obj);
};

struct ImportedAudioTrack {
    QString id;
    QString title;
    QString filePath;

    QJsonObject toJson() const;
    static ImportedAudioTrack fromJson(const QJsonObject& obj);
};

struct ProjectData {
    QString projectTitle = QStringLiteral("Adsız Tasarım");
    PagePreset pagePreset = PagePreset::Presentation_16_9;
    QVector<SlideData> slides;
    QVector<ImportedAudioTrack> audioTracks;

    static ProjectData createBlankProject(PagePreset preset = PagePreset::Presentation_16_9);
    QJsonObject toJson() const;
    static ProjectData fromJson(const QJsonObject& obj);
};

QString elementTypeDisplayName(ElementType type);
QString shapeKindDisplayName(ShapeKind kind);
QString pagePresetDisplayName(PagePreset preset);

} // namespace OkulToren
