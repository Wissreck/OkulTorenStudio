#include "io/PdfLayerExtractor.hpp"
#include "canvas/CanvasItems.hpp"

#include <QBuffer>
#include <QFileInfo>
#include <QPageLayout>
#include <QPageSize>
#include <QPainter>
#include <QPdfWriter>
#include <algorithm>
#include <cmath>

#if defined(HAVE_POPPLER_QT6)
#include <poppler-qt6.h>
#elif defined(HAVE_QT6_PDF)
#include <QPdfDocument>
#include <QPdfSelection>
#endif

namespace OkulToren {

namespace {

#if defined(HAVE_POPPLER_QT6)

struct WordBox {
    QString text;
    QRectF rectLogic;
    bool spaceAfter = true;
};

QColor samplePerimeterBg(const QImage& img, const QRectF& logicRect, double imgScaleX, double imgScaleY) {
    const int left = std::clamp(static_cast<int>((logicRect.left() - 3.0) * imgScaleX), 0, img.width() - 1);
    const int right = std::clamp(static_cast<int>((logicRect.right() + 3.0) * imgScaleX), 0, img.width() - 1);
    const int top = std::clamp(static_cast<int>((logicRect.top() - 3.0) * imgScaleY), 0, img.height() - 1);
    const int bottom = std::clamp(static_cast<int>((logicRect.bottom() + 3.0) * imgScaleY), 0, img.height() - 1);

    long long r = 0, g = 0, b = 0, n = 0;
    auto sample = [&](int x, int y) {
        const QColor c = img.pixelColor(x, y);
        r += c.red();
        g += c.green();
        b += c.blue();
        ++n;
    };

    for (int x = left; x <= right; x += 2) {
        sample(x, top);
        sample(x, bottom);
    }
    for (int y = top; y <= bottom; y += 2) {
        sample(left, y);
        sample(right, y);
    }

    if (n == 0) return Qt::white;
    return QColor(static_cast<int>(r / n), static_cast<int>(g / n), static_cast<int>(b / n));
}

QColor sampleInkColor(const QImage& img, const QRectF& logicRect, const QColor& bgColor, double imgScaleX, double imgScaleY) {
    const int left = std::clamp(static_cast<int>(logicRect.left() * imgScaleX), 0, img.width() - 1);
    const int right = std::clamp(static_cast<int>(logicRect.right() * imgScaleX), 0, img.width() - 1);
    const int top = std::clamp(static_cast<int>(logicRect.top() * imgScaleY), 0, img.height() - 1);
    const int bottom = std::clamp(static_cast<int>(logicRect.bottom() * imgScaleY), 0, img.height() - 1);

    QColor bestColor = (bgColor.lightness() > 130) ? QColor(20, 24, 32) : Qt::white;
    int bestContrast = -1;

    for (int y = top; y <= bottom; y += 2) {
        for (int x = left; x <= right; x += 2) {
            const QColor c = img.pixelColor(x, y);
            const int dist = std::abs(c.red() - bgColor.red())
                           + std::abs(c.green() - bgColor.green())
                           + std::abs(c.blue() - bgColor.blue());
            if (dist > bestContrast && dist > 65) {
                bestContrast = dist;
                bestColor = c;
            }
        }
    }
    return bestColor;
}

void extractPageContentPoppler(
    Poppler::Page* page,
    const QSizeF& targetLogicalSize,
    bool extractEditableTextLayers,
    BackgroundStyle& outBg,
    QVector<CanvasElementData>& outElements) {
    const QSizeF ptSize = page->pageSizeF(); // 72 DPI points
    const double renderDpi = 150.0;
    QImage rendered = page->renderToImage(renderDpi, renderDpi);

    QByteArray pngBytes;
    {
        QBuffer buf(&pngBytes);
        buf.open(QIODevice::WriteOnly);
        rendered.save(&buf, "PNG");
    }

    outBg.mode = BackgroundFillMode::Image;
    outBg.imageData = pngBytes;
    outBg.imageFormat = QStringLiteral("PNG");
    outElements.clear();

    if (!extractEditableTextLayers || ptSize.width() <= 1.0 || ptSize.height() <= 1.0) {
        return;
    }

    const double scaleX = targetLogicalSize.width() / ptSize.width();
    const double scaleY = targetLogicalSize.height() / ptSize.height();
    const double imgScaleX = static_cast<double>(rendered.width()) / targetLogicalSize.width();
    const double imgScaleY = static_cast<double>(rendered.height()) / targetLogicalSize.height();

    auto rawBoxes = page->textList();
    QVector<WordBox> words;
    words.reserve(static_cast<qsizetype>(rawBoxes.size()));

    for (const auto& tb : rawBoxes) {
        if (!tb || tb->text().trimmed().isEmpty()) {
            continue;
        }
        const QRectF b = tb->boundingBox();
        WordBox wb;
        wb.text = tb->text();
        wb.rectLogic = QRectF(b.x() * scaleX, b.y() * scaleY, b.width() * scaleX, b.height() * scaleY);
        wb.spaceAfter = tb->hasSpaceAfter();
        words.append(wb);
    }

    struct LineGroup {
        QString text;
        QRectF rect;
    };
    QVector<LineGroup> lines;

    for (const auto& w : words) {
        if (!lines.isEmpty()) {
            LineGroup& prev = lines.last();
            const double yDiff = std::abs(w.rectLogic.center().y() - prev.rect.center().y());
            const double xGap = w.rectLogic.left() - prev.rect.right();
            const double maxLineH = std::max(prev.rect.height(), w.rectLogic.height());

            if (yDiff < maxLineH * 0.48 && xGap >= -maxLineH * 0.5 && xGap < maxLineH * 3.2) {
                if (!prev.text.endsWith(QLatin1Char(' '))) {
                    prev.text += QLatin1Char(' ');
                }
                prev.text += w.text;
                prev.rect = prev.rect.united(w.rectLogic);
                continue;
            }
        }
        LineGroup g;
        g.text = w.text;
        g.rect = w.rectLogic;
        lines.append(g);
    }

    double zPatch = 1.0;
    double zText = 100.0;
    for (const auto& ln : lines) {
        const QColor bgSample = samplePerimeterBg(rendered, ln.rect, imgScaleX, imgScaleY);
        const QColor inkSample = sampleInkColor(rendered, ln.rect, bgSample, imgScaleX, imgScaleY);

        CanvasElementData patch;
        patch.id = CanvasElementData::createId();
        patch.name = QStringLiteral("PDF Metin Zemin Yaması");
        patch.type = ElementType::BackgroundPatch;
        patch.rect = ln.rect.adjusted(-3.0, -2.0, 3.0, 2.0);
        patch.fillColor = bgSample;
        patch.cornerRadius = 3.0;
        patch.zValue = zPatch++;
        outElements.append(patch);

        CanvasElementData txt;
        txt.id = CanvasElementData::createId();
        txt.name = ln.text.left(28);
        txt.type = ElementType::Text;
        txt.rect = ln.rect.adjusted(-12.0, -6.0, 24.0, 8.0);
        txt.text = ln.text;
        txt.fontSize = std::clamp(ln.rect.height() * 0.74, 10.0, 140.0);
        txt.bold = (txt.fontSize >= 28.0);
        txt.textColor = inkSample;
        txt.textAlignment = Qt::AlignLeft | Qt::AlignVCenter;
        txt.zValue = zText++;
        outElements.append(txt);
    }
}

#elif defined(HAVE_QT6_PDF)

void extractPageContentQtPdf(
    QPdfDocument& doc,
    int pageIndex,
    const QSizeF& targetLogicalSize,
    bool extractEditableTextLayers,
    BackgroundStyle& outBg,
    QVector<CanvasElementData>& outElements) {
    const QSize renderPx(static_cast<int>(targetLogicalSize.width()),
                         static_cast<int>(targetLogicalSize.height()));
    QImage rendered = doc.render(pageIndex, renderPx);

    QByteArray pngBytes;
    {
        QBuffer buf(&pngBytes);
        buf.open(QIODevice::WriteOnly);
        rendered.save(&buf, "PNG");
    }

    outBg.mode = BackgroundFillMode::Image;
    outBg.imageData = pngBytes;
    outBg.imageFormat = QStringLiteral("PNG");
    outElements.clear();

    if (!extractEditableTextLayers) return;

    const QPdfSelection sel = doc.getAllText(pageIndex);
    const QString fullText = sel.text().trimmed();
    if (fullText.isEmpty()) return;

    const QStringList rawLines = fullText.split(QLatin1Char('\n'), Qt::SkipEmptyParts);
    double yCursor = 80.0;
    double zPatch = 1.0;
    double zText = 100.0;
    for (const QString& rawLine : rawLines) {
        const QString line = rawLine.trimmed();
        if (line.isEmpty()) continue;

        const QRectF r(100.0, yCursor, targetLogicalSize.width() - 200.0, 56.0);
        CanvasElementData patch;
        patch.id = CanvasElementData::createId();
        patch.name = QStringLiteral("PDF Metin Zemin Yaması");
        patch.type = ElementType::BackgroundPatch;
        patch.rect = r;
        patch.fillColor = QColor(20, 26, 38, 0);
        patch.zValue = zPatch++;
        outElements.append(patch);

        CanvasElementData txt;
        txt.id = CanvasElementData::createId();
        txt.name = line.left(28);
        txt.type = ElementType::Text;
        txt.rect = r;
        txt.text = line;
        txt.fontSize = 26.0;
        txt.bold = true;
        txt.textColor = Qt::white;
        txt.visible = false; // Kept in layer list ready to toggle/edit without double-drawing over background on QtPdf fallback
        txt.zValue = zText++;
        outElements.append(txt);

        yCursor += 64.0;
    }
}

#endif

void paintSlideVectorPdf(QPainter* painter, const SlideData& slide, const QRectF& targetDeviceRect) {
    painter->save();
    const double sx = targetDeviceRect.width() / std::max(1.0, slide.size.width());
    const double sy = targetDeviceRect.height() / std::max(1.0, slide.size.height());
    painter->scale(sx, sy);

    const QRectF pageLogical(0.0, 0.0, slide.size.width(), slide.size.height());
    CanvasRenderer::paintBackground(painter, pageLogical, slide.background);

    QVector<CanvasElementData> sorted = slide.elements;
    std::stable_sort(sorted.begin(), sorted.end(), [](const CanvasElementData& a, const CanvasElementData& b) {
        return a.zValue < b.zValue;
    });

    for (const auto& el : sorted) {
        if (!el.visible) continue;
        painter->save();
        if (std::abs(el.rotation) > 0.01) {
            const QPointF c = el.rect.center();
            painter->translate(c);
            painter->rotate(el.rotation);
            painter->translate(-c);
        }
        CanvasRenderer::paintElement(painter, el, el.rect, false);
        painter->restore();
    }
    painter->restore();
}

} // namespace

bool PdfLayerExtractor::importPdfAsSlides(
    const QString& pdfPath,
    QVector<SlideData>& outSlides,
    bool extractEditableTextLayers,
    QString* errorMessage) {
#if defined(HAVE_POPPLER_QT6)
    std::unique_ptr<Poppler::Document> doc = Poppler::Document::load(pdfPath);
    if (!doc || doc->isLocked()) {
        if (errorMessage) *errorMessage = QStringLiteral("PDF dosyası açılamadı veya şifreli: ") + pdfPath;
        return false;
    }

    doc->setRenderHint(Poppler::Document::Antialiasing, true);
    doc->setRenderHint(Poppler::Document::TextAntialiasing, true);

    outSlides.clear();
    const int numPages = doc->numPages();
    const QFileInfo fi(pdfPath);

    for (int i = 0; i < numPages; ++i) {
        std::unique_ptr<Poppler::Page> page = doc->page(i);
        if (!page) continue;

        const QSizeF pt = page->pageSizeF();
        const double aspect = (pt.height() > 1.0) ? (pt.width() / pt.height()) : (16.0 / 9.0);

        SlideData slide = SlideData::createBlank(QStringLiteral("%1 - Sayfa %2").arg(fi.baseName()).arg(i + 1));
        if (aspect >= 1.0) {
            slide.size = QSizeF(1920.0, std::round(1920.0 / aspect));
        } else {
            slide.size = QSizeF(1240.0, std::round(1240.0 / aspect));
        }

        extractPageContentPoppler(page.get(), slide.size, extractEditableTextLayers, slide.background, slide.elements);
        outSlides.append(slide);
    }

    return !outSlides.isEmpty();
#elif defined(HAVE_QT6_PDF)
    QPdfDocument doc;
    if (doc.load(pdfPath) != QPdfDocument::Error::None || doc.pageCount() <= 0) {
        if (errorMessage) *errorMessage = QStringLiteral("PDF dosyası açılamadı: ") + pdfPath;
        return false;
    }
    outSlides.clear();
    const QFileInfo fi(pdfPath);
    for (int i = 0; i < doc.pageCount(); ++i) {
        const QSizeF pt = doc.pagePointSize(i);
        const double aspect = (pt.height() > 1.0) ? (pt.width() / pt.height()) : (16.0 / 9.0);
        SlideData slide = SlideData::createBlank(QStringLiteral("%1 - Sayfa %2").arg(fi.baseName()).arg(i + 1));
        slide.size = (aspect >= 1.0)
            ? QSizeF(1920.0, std::round(1920.0 / aspect))
            : QSizeF(1240.0, std::round(1240.0 / aspect));
        extractPageContentQtPdf(doc, i, slide.size, extractEditableTextLayers, slide.background, slide.elements);
        outSlides.append(slide);
    }
    return !outSlides.isEmpty();
#else
    Q_UNUSED(pdfPath);
    Q_UNUSED(outSlides);
    Q_UNUSED(extractEditableTextLayers);
    if (errorMessage) *errorMessage = QStringLiteral("PDF okuma modülü bu derlemede bulunamadı.");
    return false;
#endif
}

bool PdfLayerExtractor::importPdfAsPoster(
    const QString& pdfPath,
    int pageIndex,
    PosterDocument& outPoster,
    bool extractEditableTextLayers,
    QString* errorMessage) {
#if defined(HAVE_POPPLER_QT6)
    std::unique_ptr<Poppler::Document> doc = Poppler::Document::load(pdfPath);
    if (!doc || doc->isLocked() || doc->numPages() <= 0) {
        if (errorMessage) *errorMessage = QStringLiteral("PDF afiş dosyası açılamadı: ") + pdfPath;
        return false;
    }

    doc->setRenderHint(Poppler::Document::Antialiasing, true);
    doc->setRenderHint(Poppler::Document::TextAntialiasing, true);

    const int safeIdx = std::clamp(pageIndex, 0, doc->numPages() - 1);
    std::unique_ptr<Poppler::Page> page = doc->page(safeIdx);
    if (!page) {
        if (errorMessage) *errorMessage = QStringLiteral("PDF sayfası okunamadı.");
        return false;
    }

    const QSizeF pt = page->pageSizeF();
    const bool landscape = pt.width() > pt.height();
    outPoster = PosterDocument::fromSlide(SlideData::createBlank(QFileInfo(pdfPath).baseName()));
    outPoster.preset = landscape ? PagePreset::Poster_A4_Landscape : PagePreset::Poster_A4_Portrait;
    if (pt.width() > 1.0 && pt.height() > 1.0) {
        const double baseW = landscape ? 1754.0 : 1240.0;
        outPoster.pageSize = QSizeF(baseW, std::round(baseW * (pt.height() / pt.width())));
    } else {
        outPoster.pageSize = SlideData::presetDimensions(outPoster.preset);
    }

    extractPageContentPoppler(page.get(), outPoster.pageSize, extractEditableTextLayers, outPoster.background, outPoster.elements);
    return true;
#elif defined(HAVE_QT6_PDF)
    QPdfDocument doc;
    if (doc.load(pdfPath) != QPdfDocument::Error::None || doc.pageCount() <= 0) {
        if (errorMessage) *errorMessage = QStringLiteral("PDF afiş dosyası açılamadı: ") + pdfPath;
        return false;
    }
    const int safeIdx = std::clamp(pageIndex, 0, doc.pageCount() - 1);
    const QSizeF pt = doc.pagePointSize(safeIdx);
    const bool landscape = pt.width() > pt.height();
    outPoster = PosterDocument::fromSlide(SlideData::createBlank(QFileInfo(pdfPath).baseName()));
    outPoster.preset = landscape ? PagePreset::Poster_A4_Landscape : PagePreset::Poster_A4_Portrait;
    const double baseW = landscape ? 1754.0 : 1240.0;
    outPoster.pageSize = (pt.width() > 1.0 && pt.height() > 1.0)
        ? QSizeF(baseW, std::round(baseW * (pt.height() / pt.width())))
        : SlideData::presetDimensions(outPoster.preset);
    extractPageContentQtPdf(doc, safeIdx, outPoster.pageSize, extractEditableTextLayers, outPoster.background, outPoster.elements);
    return true;
#else
    Q_UNUSED(pdfPath);
    Q_UNUSED(pageIndex);
    Q_UNUSED(outPoster);
    Q_UNUSED(extractEditableTextLayers);
    if (errorMessage) *errorMessage = QStringLiteral("PDF okuma modülü bu derlemede bulunamadı.");
    return false;
#endif
}

QImage PdfLayerExtractor::renderPdfPageImage(const QString& pdfPath, int pageIndex, double dpi) {
#if defined(HAVE_POPPLER_QT6)
    std::unique_ptr<Poppler::Document> doc = Poppler::Document::load(pdfPath);
    if (!doc || doc->isLocked() || pageIndex < 0 || pageIndex >= doc->numPages()) {
        return {};
    }
    doc->setRenderHint(Poppler::Document::Antialiasing, true);
    doc->setRenderHint(Poppler::Document::TextAntialiasing, true);
    std::unique_ptr<Poppler::Page> page = doc->page(pageIndex);
    if (!page) return {};
    return page->renderToImage(dpi, dpi);
#elif defined(HAVE_QT6_PDF)
    QPdfDocument doc;
    if (doc.load(pdfPath) != QPdfDocument::Error::None || pageIndex < 0 || pageIndex >= doc.pageCount()) {
        return {};
    }
    const QSizeF pt = doc.pagePointSize(pageIndex);
    const double scale = dpi / 72.0;
    return doc.render(pageIndex, QSize(std::max(100, static_cast<int>(pt.width() * scale)),
                                       std::max(100, static_cast<int>(pt.height() * scale))));
#else
    Q_UNUSED(pdfPath);
    Q_UNUSED(pageIndex);
    Q_UNUSED(dpi);
    return {};
#endif
}

bool PdfLayerExtractor::exportSlidesToPdf(
    const QVector<SlideData>& slides,
    const QString& outputPdfPath,
    QString* errorMessage) {
    if (slides.isEmpty()) {
        if (errorMessage) *errorMessage = QStringLiteral("Dışa aktarılacak slayt yok.");
        return false;
    }

    QPdfWriter writer(outputPdfPath);
    writer.setResolution(300);
    writer.setTitle(QStringLiteral("OkulTorenStudio Sunumu"));

    const QSizeF firstSizePt(slides[0].size.width() * 0.5, slides[0].size.height() * 0.5);
    writer.setPageLayout(QPageLayout(
        QPageSize(firstSizePt, QPageSize::Point),
        QPageLayout::Portrait,
        QMarginsF(0, 0, 0, 0)));

    QPainter painter(&writer);
    if (!painter.isActive()) {
        if (errorMessage) *errorMessage = QStringLiteral("PDF yazıcı başlatılamadı: ") + outputPdfPath;
        return false;
    }

    for (int i = 0; i < slides.size(); ++i) {
        if (i > 0) {
            const QSizeF szPt(slides[i].size.width() * 0.5, slides[i].size.height() * 0.5);
            writer.setPageSize(QPageSize(szPt, QPageSize::Point));
            writer.newPage();
        }
        const QRectF devRect(0.0, 0.0, writer.width(), writer.height());
        paintSlideVectorPdf(&painter, slides[i], devRect);
    }

    painter.end();
    return true;
}

bool PdfLayerExtractor::exportPosterToPdf(
    const PosterDocument& poster,
    const QString& outputPdfPath,
    QString* errorMessage) {
    SlideData single;
    single.title = poster.title;
    single.size = poster.pageSize;
    single.background = poster.background;
    single.elements = poster.elements;
    return exportSlidesToPdf({single}, outputPdfPath, errorMessage);
}

} // namespace OkulToren
