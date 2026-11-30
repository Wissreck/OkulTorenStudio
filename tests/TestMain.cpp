#include "audio/ScheduleClockEngine.hpp"
#include "audio/ToneSynthesizer.hpp"
#include "canvas/CanvasScene.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/PdfLayerExtractor.hpp"
#include "io/PptxHandler.hpp"
#include "io/ProjectSerializer.hpp"
#include "io/SvgLayerExtractor.hpp"
#include "templates/TemplateFactory.hpp"

#include <QBuffer>
#include <QImage>
#include <QSignalSpy>
#include <QTemporaryDir>
#include <QtEndian>
#include <QtTest>

using namespace OkulToren;

class OkulTorenTestSuite : public QObject {
    Q_OBJECT

private slots:
    void testToneSynthesizerWav() {
        const QByteArray siren = ToneSynthesizer::generateSiren10Kasim(2.0);
        QVERIFY(siren.size() > 44);
        QCOMPARE(siren.left(4), QByteArray("RIFF"));
        QCOMPARE(siren.mid(8, 4), QByteArray("WAVE"));

        const uint32_t sr = qFromLittleEndian<uint32_t>(reinterpret_cast<const uchar*>(siren.constData() + 24));
        QCOMPARE(sr, static_cast<uint32_t>(ToneSynthesizer::kSampleRate));

        const uint32_t dataSize = qFromLittleEndian<uint32_t>(reinterpret_cast<const uchar*>(siren.constData() + 40));
        QCOMPARE(dataSize, static_cast<uint32_t>(2 * ToneSynthesizer::kSampleRate * sizeof(int16_t)));

        const QByteArray ti = ToneSynthesizer::generateTiTone(1.5);
        QCOMPARE(ti.left(4), QByteArray("RIFF"));
        QVERIFY(ti.size() > 44);

        const QByteArray bell = ToneSynthesizer::generateCeremonyBell(1.0);
        QCOMPARE(bell.left(4), QByteArray("RIFF"));
        QVERIFY(bell.size() > 44);
    }

    void testScheduleClock0905Trigger() {
        ScheduleClockEngine clock;
        ScheduledTrigger t;
        t.id = QStringLiteral("trig_10kasim");
        t.enabled = true;
        t.targetTime = QTime(9, 5, 0);
        t.action = TriggerActionKind::Chain10Kasim;
        clock.setTriggers({t});

        QSignalSpy spy(&clock, &ScheduleClockEngine::triggerFired);
        clock.evaluateAtTime(QTime(9, 4, 59));
        QCOMPARE(spy.count(), 0);

        clock.evaluateAtTime(QTime(9, 5, 0));
        QCOMPARE(spy.count(), 1);

        // Should not double-fire within the exact same second
        clock.evaluateAtTime(QTime(9, 5, 0));
        QCOMPARE(spy.count(), 1);
    }

    void testPptxRoundTripAndLibreOfficeOdp() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        ProjectData proj = TemplateFactory::createProjectFromPreset(1, QStringLiteral("Atatürk Fen Lisesi"));
        QVERIFY(proj.slides.size() >= 4);

        // Add an explicit Group object and an embedded PNG Image to slide 1 to verify all element types
        {
            QImage testImg(120, 80, QImage::Format_ARGB32);
            testImg.fill(QColor(220, 30, 45));
            QByteArray pngBytes;
            QBuffer buf(&pngBytes);
            buf.open(QIODevice::WriteOnly);
            testImg.save(&buf, "PNG");

            CanvasElementData imgEl;
            imgEl.id = CanvasElementData::createId();
            imgEl.name = QStringLiteral("Bayrak Görseli");
            imgEl.type = ElementType::Image;
            imgEl.rect = QRectF(120, 120, 240, 160);
            imgEl.imageData = pngBytes;
            proj.slides[0].elements.append(imgEl);

            CanvasElementData grp;
            grp.id = CanvasElementData::createId();
            grp.name = QStringLiteral("Test Grubu");
            grp.type = ElementType::Group;
            grp.rect = QRectF(400, 700, 500, 180);

            CanvasElementData ch1;
            ch1.id = CanvasElementData::createId();
            ch1.type = ElementType::Shape;
            ch1.shapeKind = ShapeKind::RoundedRect;
            ch1.rect = QRectF(0, 0, 500, 180);
            ch1.fillColor = QColor(30, 64, 175);
            grp.children.append(ch1);

            CanvasElementData ch2;
            ch2.id = CanvasElementData::createId();
            ch2.type = ElementType::Text;
            ch2.rect = QRectF(20, 20, 460, 140);
            ch2.text = QStringLiteral("Grup İçi Türkçe Metin ĞÜŞİÖÇ");
            grp.children.append(ch2);

            proj.slides[0].elements.append(grp);
        }

        const QString pptxPath = tempDir.filePath(QStringLiteral("roundtrip.pptx"));
        QString err;
        QVERIFY2(PptxHandler::exportPresentation(proj.slides, pptxPath, &err), qPrintable(err));

        QVector<SlideData> reimported;
        QVERIFY2(PptxHandler::importPresentation(pptxPath, reimported, &err), qPrintable(err));
        QCOMPARE(reimported.size(), proj.slides.size());

        // Verify speaker notes survived round-trip
        QVERIFY(!reimported[0].speakerNotes.isEmpty());

        // Verify Group and Image on slide 0 survived round-trip
        bool foundGroup = false;
        bool foundImage = false;
        for (const auto& el : reimported[0].elements) {
            if (el.type == ElementType::Group && el.children.size() == 2) {
                foundGroup = true;
            }
            if (el.type == ElementType::Image && !el.imageData.isEmpty()) {
                foundImage = true;
            }
        }
        QVERIFY(foundGroup);
        QVERIFY(foundImage);

        // Verify Table on slide 3 survived round-trip
        bool foundTable = false;
        for (const auto& el : reimported[3].elements) {
            if (el.type == ElementType::Table && el.rows >= 4 && el.cols == 3) {
                foundTable = true;
                QCOMPARE(el.cells[0][0].text, QStringLiteral("Sıra"));
            }
        }
        QVERIFY(foundTable);

        // Also test LibreOffice .odp conversion -> importPresentation if LibreOffice is installed
        if (LibreOfficeBridge::isAvailable()) {
            const QString odpPath = LibreOfficeBridge::convertDocument(pptxPath, QStringLiteral("odp"), tempDir.path(), &err);
            QVERIFY2(!odpPath.isEmpty(), qPrintable(err));

            QVector<SlideData> odpSlides;
            QVERIFY2(PptxHandler::importPresentation(odpPath, odpSlides, &err), qPrintable(err));
            QCOMPARE(odpSlides.size(), proj.slides.size());
        }
    }

    void testPdfLayeredPosterAndPresentationRoundTrip() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        PosterDocument poster = TemplateFactory::createPosterFromTemplate(2, QStringLiteral("Gazi Anadolu Lisesi"));
        const QString pdfPath = tempDir.filePath(QStringLiteral("afis_test.pdf"));
        QString err;
        QVERIFY2(PdfLayerExtractor::exportPosterToPdf(poster, pdfPath, &err), qPrintable(err));

        PosterDocument importedPoster;
        QVERIFY2(PdfLayerExtractor::importPdfAsPoster(pdfPath, 0, importedPoster, true, &err), qPrintable(err));
        QCOMPARE(importedPoster.background.mode, BackgroundFillMode::Image);
        QVERIFY(!importedPoster.background.imageData.isEmpty());

        int editableTextCount = 0;
        int patchCount = 0;
        bool foundSchoolText = false;
        for (const auto& el : importedPoster.elements) {
            if (el.type == ElementType::Text) {
                ++editableTextCount;
                if (el.text.contains(QStringLiteral("GAZİ"), Qt::CaseInsensitive) ||
                    el.text.contains(QStringLiteral("29"), Qt::CaseInsensitive)) {
                    foundSchoolText = true;
                }
            } else if (el.type == ElementType::BackgroundPatch) {
                ++patchCount;
            }
        }
        QVERIFY(editableTextCount >= 3);
        QCOMPARE(editableTextCount, patchCount);
        QVERIFY(foundSchoolText);
    }

    void testSvgLayeredPosterRoundTrip() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        PosterDocument poster = TemplateFactory::createPosterFromTemplate(3, QStringLiteral("23 Nisan İlkokulu"));
        const QString svgPath = tempDir.filePath(QStringLiteral("afis_23nisan.svg"));
        QString err;
        QVERIFY2(SvgLayerExtractor::exportPosterToSvg(poster, svgPath, &err), qPrintable(err));

        PosterDocument importedSvg;
        QVERIFY2(SvgLayerExtractor::importSvgAsPoster(svgPath, importedSvg, &err), qPrintable(err));
        QVERIFY(importedSvg.elements.size() >= 5);

        bool hasTextLayer = false;
        bool hasVectorOrShapeLayer = false;
        for (const auto& el : importedSvg.elements) {
            if (el.type == ElementType::Text && el.text.contains(QStringLiteral("23"), Qt::CaseInsensitive)) {
                hasTextLayer = true;
            }
            if (el.type == ElementType::Shape || el.type == ElementType::SvgVector) {
                hasVectorOrShapeLayer = true;
            }
        }
        QVERIFY(hasTextLayer);
        QVERIFY(hasVectorOrShapeLayer);
    }

    void testProjectSerializerAndCanvasUndoGrouping() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        ProjectData orig = TemplateFactory::createProjectFromPreset(0, QStringLiteral("Cumhuriyet Lisesi"));
        const QString projPath = tempDir.filePath(QStringLiteral("proje.toren"));
        QString err;
        QVERIFY2(ProjectSerializer::saveProject(orig, projPath, &err), qPrintable(err));

        ProjectData loaded;
        QVERIFY2(ProjectSerializer::loadProject(projPath, loaded, &err), qPrintable(err));
        QCOMPARE(loaded.schoolName, orig.schoolName);
        QCOMPARE(loaded.ceremonySteps.size(), orig.ceremonySteps.size());
        QCOMPARE(loaded.slides.size(), orig.slides.size());
        QCOMPARE(loaded.posters.size(), orig.posters.size());

        // Test CanvasScene Undo/Redo + Group/Ungroup
        CanvasScene scene;
        CanvasElementData a;
        a.id = QStringLiteral("el_a");
        a.type = ElementType::Shape;
        a.rect = QRectF(50, 50, 100, 100);
        scene.addElementWithUndo(a);

        CanvasElementData b;
        b.id = QStringLiteral("el_b");
        b.type = ElementType::Text;
        b.rect = QRectF(200, 50, 150, 80);
        b.text = QStringLiteral("Merhaba");
        scene.addElementWithUndo(b);

        QCOMPARE(scene.exportElements().size(), 2);

        // Select both and Group
        for (auto* gi : scene.items()) gi->setSelected(true);
        scene.groupSelectedWithUndo();
        QCOMPARE(scene.exportElements().size(), 1);
        QCOMPARE(scene.exportElements()[0].type, ElementType::Group);

        // Undo group -> back to 2 elements
        scene.undoStack()->undo();
        QCOMPARE(scene.exportElements().size(), 2);

        // Redo group -> 1 group again, then Ungroup -> 2 elements
        scene.undoStack()->redo();
        QCOMPARE(scene.exportElements().size(), 1);
        for (auto* gi : scene.items()) gi->setSelected(true);
        scene.ungroupSelectedWithUndo();
        QCOMPARE(scene.exportElements().size(), 2);
    }
};

QTEST_MAIN(OkulTorenTestSuite)
#include "TestMain.moc"
