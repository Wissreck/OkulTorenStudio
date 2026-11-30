#include "audio/BellScheduleEngine.hpp"
#include "canvas/CanvasScene.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/PdfLayerExtractor.hpp"
#include "io/PptxHandler.hpp"
#include "io/ProjectSerializer.hpp"
#include "io/SvgLayerExtractor.hpp"
#include "photo/ImageProcessor.hpp"

#include <QBuffer>
#include <QImage>
#include <QPainter>
#include <QSignalSpy>
#include <QTemporaryDir>
#include <QtTest>

using namespace OkulToren;

class OkulTorenTestSuite : public QObject {
    Q_OBJECT

private slots:
    void testBellSchedule10PeriodsAndWeekdays() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        BellSchedulePlan plan = BellSchedulePlan::createWithPeriodCount(10);
        QCOMPARE(plan.lessons.size(), 10);
        plan.active = true;
        plan.everyDay = false;
        plan.activeWeekdays = {true, false, true, false, false, false, false}; // Mon & Wed only
        plan.defaultEntryBellPath = QStringLiteral("/tmp/entry_bell.mp3");
        plan.defaultExitBellPath = QStringLiteral("/tmp/exit_bell.mp3");
        plan.lessons[0].entryTime = QTime(8, 30, 0);
        plan.lessons[0].exitTime = QTime(9, 10, 0);
        plan.lessons[9].customExitBellPath = QStringLiteral("/tmp/custom_10th_exit.wav");
        plan.lessons[9].exitTime = QTime(16, 40, 0);

        BellScheduleEngine engine;
        engine.setPlan(plan);

        QSignalSpy spy(&engine, &BellScheduleEngine::bellTriggered);

        // Monday 2026-11-30 -> should fire
        const QDate monday(2026, 11, 30);
        QCOMPARE(monday.dayOfWeek(), 1);
        engine.evaluateAt(monday, QTime(8, 30, 0));
        QCOMPARE(spy.count(), 1);
        QCOMPARE(spy.last().at(1).toBool(), true);
        QCOMPARE(spy.last().at(2).toString(), QStringLiteral("/tmp/entry_bell.mp3"));

        // Custom 10th period exit bell
        engine.evaluateAt(monday, QTime(16, 40, 0));
        QCOMPARE(spy.count(), 2);
        QCOMPARE(spy.last().at(1).toBool(), false);
        QCOMPARE(spy.last().at(2).toString(), QStringLiteral("/tmp/custom_10th_exit.wav"));

        // Tuesday 2026-12-01 -> disabled weekday, should NOT fire
        const QDate tuesday(2026, 12, 1);
        engine.evaluateAt(tuesday, QTime(8, 30, 0));
        QCOMPARE(spy.count(), 2);

        // Enable everyDay -> Tuesday should now fire
        plan.everyDay = true;
        engine.setPlan(plan);
        engine.evaluateAt(tuesday, QTime(8, 30, 0));
        QCOMPARE(spy.count(), 3);

        // Save/Load .zil file round-trip
        const QString zilPath = tempDir.filePath(QStringLiteral("test_10ders.zil"));
        QVERIFY(BellScheduleEngine::savePlanToFile(plan, zilPath));
        BellSchedulePlan loaded;
        QVERIFY(BellScheduleEngine::loadPlanFromFile(zilPath, loaded));
        QCOMPARE(loaded.lessons.size(), 10);
        QCOMPARE(loaded.everyDay, true);
        QCOMPARE(loaded.lessons[9].customExitBellPath, QStringLiteral("/tmp/custom_10th_exit.wav"));
    }

    void testPhotoEditorImageProcessor() {
        QImage src(100, 80, QImage::Format_ARGB32);
        src.fill(Qt::white);
        QPainter p(&src);
        p.fillRect(25, 20, 50, 40, QColor(200, 30, 40));
        p.end();

        // 1. Background removal from edges should make border transparent while keeping red center opaque
        const QImage noBg = ImageProcessor::removeBackground(src, Qt::white, 30, true);
        QCOMPARE(noBg.pixelColor(2, 2).alpha(), 0);
        QCOMPARE(noBg.pixelColor(50, 40).alpha(), 255);

        // 2. Rotate 90 degrees swaps width & height
        const QImage rot = ImageProcessor::rotate90(src, true);
        QCOMPARE(rot.width(), 80);
        QCOMPARE(rot.height(), 100);

        // 3. Grayscale filter produces equal R/G/B channels
        PhotoAdjustments adj;
        adj.filter = PhotoFilterPreset::Grayscale;
        const QImage gray = ImageProcessor::applyAdjustments(src, adj);
        const QColor center = gray.pixelColor(50, 40);
        QCOMPARE(center.red(), center.green());
        QCOMPARE(center.green(), center.blue());
    }

    void testPptxRoundTripAndLibreOfficeOdp() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        SlideData s1 = SlideData::createBlank(QStringLiteral("Sayfa 1"), PagePreset::Presentation_16_9);
        s1.speakerNotes = QStringLiteral("Sunucu Notu");

        CanvasElementData txt;
        txt.id = CanvasElementData::createId();
        txt.type = ElementType::Text;
        txt.rect = QRectF(120, 100, 900, 140);
        txt.text = QStringLiteral("Türkçe Başlık ĞÜŞİÖÇ");
        s1.elements.append(txt);

        CanvasElementData tbl;
        tbl.id = CanvasElementData::createId();
        tbl.type = ElementType::Table;
        tbl.rect = QRectF(120, 300, 900, 320);
        tbl.rows = 3;
        tbl.cols = 3;
        tbl.ensureValidTable();
        tbl.cells[0][0].text = QStringLiteral("Sütun 1");
        s1.elements.append(tbl);

        const QString pptxPath = tempDir.filePath(QStringLiteral("test_deck.pptx"));
        QString err;
        QVERIFY2(PptxHandler::exportPresentation({s1}, pptxPath, &err), qPrintable(err));

        QVector<SlideData> reimported;
        QVERIFY2(PptxHandler::importPresentation(pptxPath, reimported, &err), qPrintable(err));
        QCOMPARE(reimported.size(), 1);
        QCOMPARE(reimported[0].speakerNotes, QStringLiteral("Sunucu Notu"));

        bool foundTable = false;
        for (const auto& el : reimported[0].elements) {
            if (el.type == ElementType::Table && el.cells[0][0].text == QStringLiteral("Sütun 1")) {
                foundTable = true;
            }
        }
        QVERIFY(foundTable);

        if (LibreOfficeBridge::isAvailable()) {
            const QString odpPath = LibreOfficeBridge::convertDocument(pptxPath, QStringLiteral("odp"), tempDir.path(), &err);
            QVERIFY2(!odpPath.isEmpty(), qPrintable(err));
            QVector<SlideData> odpSlides;
            QVERIFY2(PptxHandler::importPresentation(odpPath, odpSlides, &err), qPrintable(err));
            QCOMPARE(odpSlides.size(), 1);
        }
    }

    void testPdfAndSvgLayeredRoundTrip() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        SlideData s = SlideData::createBlank(QStringLiteral("Belge"), PagePreset::Poster_A4_Portrait);
        CanvasElementData t;
        t.id = CanvasElementData::createId();
        t.type = ElementType::Text;
        t.rect = QRectF(100, 120, 800, 120);
        t.text = QStringLiteral("KATMANLI BELGE TESTİ");
        t.fontSize = 42.0;
        t.bold = true;
        t.textColor = QColor(15, 23, 42);
        s.elements.append(t);

        const QString pdfPath = tempDir.filePath(QStringLiteral("test_doc.pdf"));
        QString err;
        QVERIFY2(PdfLayerExtractor::exportSlidesToPdf({s}, pdfPath, &err), qPrintable(err));

        QVector<SlideData> pdfImported;
        QVERIFY2(PdfLayerExtractor::importPdfAsSlides(pdfPath, pdfImported, true, &err), qPrintable(err));
        QCOMPARE(pdfImported.size(), 1);
        QVERIFY(!pdfImported[0].elements.isEmpty());

        const QString svgPath = tempDir.filePath(QStringLiteral("test_doc.svg"));
        QVERIFY2(SvgLayerExtractor::exportPosterToSvg(PosterDocument::fromSlide(s), svgPath, &err), qPrintable(err));
        PosterDocument svgImported;
        QVERIFY2(SvgLayerExtractor::importSvgAsPoster(svgPath, svgImported, &err), qPrintable(err));
        QVERIFY(!svgImported.elements.isEmpty());
    }

    void testProjectAndCanvasUndoGrouping() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        ProjectData orig = ProjectData::createBlankProject(PagePreset::Presentation_16_9);
        const QString projPath = tempDir.filePath(QStringLiteral("proje.toren"));
        QVERIFY(ProjectSerializer::saveProject(orig, projPath));

        ProjectData loaded;
        QVERIFY(ProjectSerializer::loadProject(projPath, loaded));
        QCOMPARE(loaded.slides.size(), 1);

        CanvasScene scene;
        CanvasElementData a;
        a.id = QStringLiteral("a");
        a.type = ElementType::Shape;
        a.rect = QRectF(50, 50, 100, 100);
        scene.addElementWithUndo(a);

        CanvasElementData b;
        b.id = QStringLiteral("b");
        b.type = ElementType::Text;
        b.rect = QRectF(200, 50, 150, 80);
        b.text = QStringLiteral("Test");
        scene.addElementWithUndo(b);

        for (auto* gi : scene.items()) gi->setSelected(true);
        scene.groupSelectedWithUndo();
        QCOMPARE(scene.exportElements().size(), 1);
        scene.undoStack()->undo();
        QCOMPARE(scene.exportElements().size(), 2);
    }
};

QTEST_MAIN(OkulTorenTestSuite)
#include "TestMain.moc"
