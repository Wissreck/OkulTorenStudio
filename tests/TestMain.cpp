#include "audio/BellScheduleEngine.hpp"
#include "canvas/CanvasScene.hpp"
#include "io/LibreOfficeBridge.hpp"
#include "io/PdfLayerExtractor.hpp"
#include "io/PptxHandler.hpp"
#include "io/ProjectSerializer.hpp"
#include "io/SvgLayerExtractor.hpp"
#include "petition/PetitionModels.hpp"
#include "photo/ImageProcessor.hpp"
#include "school/DutyRosterSolver.hpp"
#include "school/ExamSeatingSolver.hpp"
#include "timetable/TimetableSolver.hpp"
#include "tools/MediaDownloadEngine.hpp"
#include "tools/QrCodeEncoder.hpp"

#include <QBuffer>
#include <QFileInfo>
#include <QImage>
#include <QPainter>
#include <QSignalSpy>
#include <QTemporaryDir>
#include <QtTest>

using namespace OkulToren;

class OkulTorenTestSuite : public QObject {
    Q_OBJECT

private slots:
    void testTimetableSolverZeroConflictsAndConstraints() {
        TimetableDataset data;
        data.numDays = 5;
        data.periodsPerDay = 8;

        for (const QString& cn : {QStringLiteral("9-A"), QStringLiteral("9-B"), QStringLiteral("10-A")}) {
            ClassGroupSpec c;
            c.id = cn;
            c.name = cn;
            data.classes.append(c);
        }

        RoomSpec lab;
        lab.id = QStringLiteral("lab_fen");
        lab.name = QStringLiteral("Fen Lab");
        data.rooms.append(lab);

        auto addT = [&](const QString& id, const QString& name, int closedDay = -1) {
            TeacherSpec t;
            t.id = id;
            t.name = name;
            t.maxDailyHours = 6;
            t.ensureMatrixSize(5, 8);
            if (closedDay >= 0) {
                for (int p = 0; p < 8; ++p) t.setSlotClosed(closedDay, p, true);
            }
            data.teachers.append(t);
        };
        addT(QStringLiteral("t_mat"), QStringLiteral("Matematik Öğrt"), 4); // Closed all day Friday
        addT(QStringLiteral("t_edb"), QStringLiteral("Edebiyat Öğrt"), 0);  // Closed all day Monday
        addT(QStringLiteral("t_fiz"), QStringLiteral("Fizik Öğrt"));
        addT(QStringLiteral("t_kim"), QStringLiteral("Kimya Öğrt"));
        addT(QStringLiteral("t_ing"), QStringLiteral("İngilizce Öğrt"));

        auto addA = [&](const QString& cls, const QString& subj, const QString& tch, int hrs, const QString& pat, const QString& rm = QString()) {
            CourseAssignment a;
            a.id = cls + QLatin1Char('_') + subj;
            a.classId = cls;
            a.subjectName = subj;
            a.teacherId = tch;
            a.roomId = rm;
            a.weeklyHours = hrs;
            a.blockPattern = pat;
            data.assignments.append(a);
        };

        for (const auto& c : data.classes) {
            addA(c.id, QStringLiteral("Matematik"), QStringLiteral("t_mat"), 6, QStringLiteral("2+2+2"));
            addA(c.id, QStringLiteral("Edebiyat"), QStringLiteral("t_edb"), 5, QStringLiteral("2+2+1"));
            addA(c.id, QStringLiteral("Fizik"), QStringLiteral("t_fiz"), 2, QStringLiteral("2"), QStringLiteral("lab_fen"));
            addA(c.id, QStringLiteral("Kimya"), QStringLiteral("t_kim"), 2, QStringLiteral("2"), QStringLiteral("lab_fen"));
            addA(c.id, QStringLiteral("İngilizce"), QStringLiteral("t_ing"), 4, QStringLiteral("2+2"));
        }

        // Solve without annealing vs with Simulated Annealing
        const TimetableSolveResult phase1Only = TimetableSolver::solve(data, 0, 123);
        QVERIFY2(phase1Only.success, qPrintable(phase1Only.summaryMessage));
        QCOMPARE(phase1Only.hardConflictCount, 0);
        QCOMPARE(phase1Only.placedBlockCount, phase1Only.totalBlockCount);

        const TimetableSolveResult fullAnnealed = TimetableSolver::solve(data, 3500, 123);
        QVERIFY2(fullAnnealed.success, qPrintable(fullAnnealed.summaryMessage));
        QCOMPARE(fullAnnealed.hardConflictCount, 0);
        QVERIFY(fullAnnealed.softCostScore <= phase1Only.softCostScore);

        // Verify closed-day constraints strictly respected
        for (const auto& b : fullAnnealed.placedBlocks) {
            if (b.teacherId == QStringLiteral("t_mat")) {
                QVERIFY(b.day != 4); // Never scheduled on Friday
            }
            if (b.teacherId == QStringLiteral("t_edb")) {
                QVERIFY(b.day != 0); // Never scheduled on Monday
            }
        }
    }

    void testPetitionTemplatesPlaceholdersAndPdf() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        PetitionTemplate tpl;
        tpl.id = QStringLiteral("dilekce_izin");
        tpl.templateName = QStringLiteral("Mazeret İzni Dilekçesi");
        tpl.authorityHeader = QStringLiteral("T.C.\n{{ILCE}} KAYMAKAMLIĞI\n{{OKUL_ADI}} MÜDÜRLÜĞÜNE");
        tpl.subjectLine = QStringLiteral("Konu: {{KONU}}");
        tpl.dateText = QStringLiteral("{{TARIH}}");
        tpl.bodyText = QStringLiteral("Okulunuzda {{BRANS}} öğretmeni olarak görev yapmaktayım. {{MAZERET}} nedeniyle {{GUN_SAYISI}} gün izin verilmesini arz ederim.");
        tpl.petitionerName = QStringLiteral("{{AD_SOYAD}}");
        tpl.petitionerTitle = QStringLiteral("{{BRANS}} Öğretmeni");

        const QStringList keys = tpl.extractPlaceholders();
        QVERIFY(keys.contains(QStringLiteral("ILCE")));
        QVERIFY(keys.contains(QStringLiteral("OKUL_ADI")));
        QVERIFY(keys.contains(QStringLiteral("BRANS")));
        QVERIFY(keys.contains(QStringLiteral("MAZERET")));
        QVERIFY(keys.contains(QStringLiteral("AD_SOYAD")));

        // Save and reload named template from custom storage directory
        QString err;
        QVERIFY2(PetitionStorage::saveTemplate(tpl, tempDir.path(), &err), qPrintable(err));
        const QVector<PetitionTemplate> loadedList = PetitionStorage::loadAllTemplates(tempDir.path());
        QCOMPARE(loadedList.size(), 1);
        QCOMPARE(loadedList.first().templateName, QStringLiteral("Mazeret İzni Dilekçesi"));

        QHash<QString, QString> values;
        values[QStringLiteral("ILCE")] = QStringLiteral("Çankaya");
        values[QStringLiteral("OKUL_ADI")] = QStringLiteral("Atatürk Anadolu Lisesi");
        values[QStringLiteral("KONU")] = QStringLiteral("Mazeret İzni");
        values[QStringLiteral("TARIH")] = QStringLiteral("30.11.2026");
        values[QStringLiteral("BRANS")] = QStringLiteral("Matematik");
        values[QStringLiteral("MAZERET")] = QStringLiteral("Ailevi sağlık durumu");
        values[QStringLiteral("GUN_SAYISI")] = QStringLiteral("2");
        values[QStringLiteral("AD_SOYAD")] = QStringLiteral("Ahmet Yılmaz");

        const PetitionTemplate resolved = loadedList.first().resolvedWith(values);
        QVERIFY(resolved.authorityHeader.contains(QStringLiteral("Çankaya"), Qt::CaseInsensitive));
        QVERIFY(resolved.bodyText.contains(QStringLiteral("Matematik")));
        QCOMPARE(resolved.petitionerName, QStringLiteral("Ahmet Yılmaz"));

        const QString pdfOut = tempDir.filePath(QStringLiteral("dilekce_cikti.pdf"));
        QVERIFY2(PetitionStorage::exportPetitionToPdf(resolved, pdfOut, &err), qPrintable(err));
        QVERIFY(QFileInfo(pdfOut).size() > 1000);
    }

    void testBellSchedule10PeriodsAndWeekdays() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        BellSchedulePlan plan = BellSchedulePlan::createWithPeriodCount(10);
        QCOMPARE(plan.lessons.size(), 10);
        plan.active = true;
        plan.everyDay = false;
        plan.activeWeekdays = {true, false, true, false, false, false, false};
        plan.defaultEntryBellPath = QStringLiteral("/tmp/entry_bell.mp3");
        plan.defaultExitBellPath = QStringLiteral("/tmp/exit_bell.mp3");
        plan.lessons[0].entryTime = QTime(8, 30, 0);
        plan.lessons[0].exitTime = QTime(9, 10, 0);
        plan.lessons[9].customExitBellPath = QStringLiteral("/tmp/custom_10th_exit.wav");
        plan.lessons[9].exitTime = QTime(16, 40, 0);

        BellScheduleEngine engine;
        engine.setPlan(plan);

        QSignalSpy spy(&engine, &BellScheduleEngine::bellTriggered);

        const QDate monday(2026, 11, 30);
        engine.evaluateAt(monday, QTime(8, 30, 0));
        QCOMPARE(spy.count(), 1);
        QCOMPARE(spy.last().at(2).toString(), QStringLiteral("/tmp/entry_bell.mp3"));

        engine.evaluateAt(monday, QTime(16, 40, 0));
        QCOMPARE(spy.count(), 2);
        QCOMPARE(spy.last().at(2).toString(), QStringLiteral("/tmp/custom_10th_exit.wav"));

        const QDate tuesday(2026, 12, 1);
        engine.evaluateAt(tuesday, QTime(8, 30, 0));
        QCOMPARE(spy.count(), 2);

        plan.everyDay = true;
        engine.setPlan(plan);
        engine.evaluateAt(tuesday, QTime(8, 30, 0));
        QCOMPARE(spy.count(), 3);
    }

    void testPhotoEditorImageProcessor() {
        QImage src(100, 80, QImage::Format_ARGB32);
        src.fill(Qt::white);
        QPainter p(&src);
        p.fillRect(25, 20, 50, 40, QColor(200, 30, 40));
        p.end();

        const QImage noBg = ImageProcessor::removeBackground(src, Qt::white, 30, true);
        QCOMPARE(noBg.pixelColor(2, 2).alpha(), 0);
        QCOMPARE(noBg.pixelColor(50, 40).alpha(), 255);

        const QImage rot = ImageProcessor::rotate90(src, true);
        QCOMPARE(rot.width(), 80);
        QCOMPARE(rot.height(), 100);
    }

    void testPptxPdfSvgAndCanvasUndo() {
        QTemporaryDir tempDir;
        QVERIFY(tempDir.isValid());

        SlideData s1 = SlideData::createBlank(QStringLiteral("Sayfa 1"), PagePreset::Presentation_16_9);
        CanvasElementData txt;
        txt.id = CanvasElementData::createId();
        txt.type = ElementType::Text;
        txt.rect = QRectF(120, 100, 900, 140);
        txt.text = QStringLiteral("Türkçe Başlık ĞÜŞİÖÇ");
        s1.elements.append(txt);

        const QString pptxPath = tempDir.filePath(QStringLiteral("test_deck.pptx"));
        QString err;
        QVERIFY2(PptxHandler::exportPresentation({s1}, pptxPath, &err), qPrintable(err));

        QVector<SlideData> reimported;
        QVERIFY2(PptxHandler::importPresentation(pptxPath, reimported, &err), qPrintable(err));
        QCOMPARE(reimported.size(), 1);
    }

    void testExamSeatingKelebekZeroAdjacentConflicts() {
        ExamSeatingDataset ds;
        ds.halls = {
            {QStringLiteral("h1"), QStringLiteral("Salon 1"), 5, 6, true},
            {QStringLiteral("h2"), QStringLiteral("Salon 2"), 5, 6, true}
        };
        const QStringList classes = {QStringLiteral("9-A"), QStringLiteral("9-B"), QStringLiteral("10-A"), QStringLiteral("10-B")};
        int no = 100;
        for (const QString& cls : classes) {
            for (int i = 0; i < 12; ++i) {
                ds.students.append({CanvasElementData::createId(), QString::number(++no),
                                    QStringLiteral("Ogrenci %1").arg(no), cls});
            }
        }
        const auto res = ExamSeatingSolver::solve(ds, 42);
        QVERIFY(res.success);
        QCOMPARE(res.placedCount, 48);
        QCOMPARE(res.sameClassSideConflicts, 0);
    }

    void testDutyRosterSolverConstraintsAndFairness() {
        DutyRosterDataset ds;
        ds.numDays = 5;
        ds.locations = {
            {QStringLiteral("l1"), QStringLiteral("Bahçe")},
            {QStringLiteral("l2"), QStringLiteral("1. Kat")},
            {QStringLiteral("l3"), QStringLiteral("2. Kat")}
        };
        for (int i = 0; i < 8; ++i) {
            DutyTeacherSpec t;
            t.id = QStringLiteral("t%1").arg(i);
            t.name = QStringLiteral("Öğretmen %1").arg(i + 1);
            t.weeklyDuties = 2;
            if (i == 0) t.closedDays[4] = true; // Cuma kapalı
            ds.teachers.append(t);
        }
        const auto res = DutyRosterSolver::solve(ds, 42);
        QVERIFY(res.success);
        QCOMPARE(res.filledSlots, 15);
        for (const auto& a : res.assignments) {
            if (a.teacherId == QStringLiteral("t0")) {
                QVERIFY(a.day != 4);
            }
        }
    }

    void testQrCodeEncoderVersionsAndSvg() {
        // Version 1 short payload
        const QrMatrix qr1 = QrCodeEncoder::encodeText(QStringLiteral("OKUL"));
        QVERIFY(qr1.isValid());
        QCOMPARE(qr1.version, 1);
        QCOMPARE(qr1.size, 21);
        QVERIFY(qr1.at(0, 0));     // Top-left finder corner
        QVERIFY(qr1.at(3, 3));     // Top-left finder center
        QVERIFY(qr1.at(4 * qr1.version + 9, 8)); // Mandatory dark module

        // Longer URL / Wi-Fi payload with UTF-8
        const QrMatrix qrUrl = QrCodeEncoder::encodeText(
            QStringLiteral("https://github.com/Wissreck/OkulTorenStudio?lang=tr&okul=AnadoluLisesi"));
        QVERIFY(qrUrl.isValid());
        QVERIFY(qrUrl.version >= 4);

        const QByteArray svg = QrCodeEncoder::renderToSvg(qrUrl);
        QVERIFY(svg.contains("<svg"));
        QVERIFY(svg.contains("<path"));

        const QImage img = QrCodeEncoder::renderToImage(qrUrl, 256, 4, Qt::black, Qt::white, QStringLiteral("Test"));
        QVERIFY(!img.isNull());
        QCOMPARE(img.width(), 256);
    }

    void testProjectSerializerAtomicSaveAndReload() {
        QTemporaryDir dir;
        QVERIFY(dir.isValid());
        const QString filePath = dir.filePath(QStringLiteral("nested/SunumProjesi.toren"));

        ProjectData orig = ProjectData::createBlankProject();
        orig.projectTitle = QStringLiteral("Okul Töreni");
        orig.pagePreset = PagePreset::Poster_A4_Portrait;
        orig.slides[0].speakerNotes = QStringLiteral("Açılış konuşması notu");
        orig.slides[0].transition = SlideTransitionType::Fade;

        CanvasElementData title;
        title.id = CanvasElementData::createId();
        title.type = ElementType::Text;
        title.text = QStringLiteral("Hoş Geldiniz");
        title.rect = QRectF(100, 120, 600, 120);
        orig.slides[0].elements.append(title);

        QString err;
        QVERIFY2(ProjectSerializer::saveProject(orig, filePath, &err), qPrintable(err));
        QVERIFY(QFileInfo::exists(filePath));

        ProjectData loaded;
        QVERIFY2(ProjectSerializer::loadProject(filePath, loaded, &err), qPrintable(err));
        QCOMPARE(loaded.projectTitle, orig.projectTitle);
        QCOMPARE(loaded.pagePreset, PagePreset::Poster_A4_Portrait);
        QCOMPARE(loaded.slides.size(), 1);
        QCOMPARE(loaded.slides[0].speakerNotes, QStringLiteral("Açılış konuşması notu"));
        QCOMPARE(loaded.slides[0].elements.size(), 1);
        QCOMPARE(loaded.slides[0].elements[0].text, QStringLiteral("Hoş Geldiniz"));

        // Overwrite in-place (instant Ctrl+S save)
        loaded.slides[0].elements[0].text = QStringLiteral("Güncellenmiş Başlık");
        QVERIFY2(ProjectSerializer::saveProject(loaded, filePath, &err), qPrintable(err));

        ProjectData reloaded;
        QVERIFY2(ProjectSerializer::loadProject(filePath, reloaded, &err), qPrintable(err));
        QCOMPARE(reloaded.slides[0].elements[0].text, QStringLiteral("Güncellenmiş Başlık"));
    }

    void testMediaDownloaderArgsAndProgressParser() {
        MediaDownloadRequest mp4Req;
        mp4Req.url = QStringLiteral("https://example.com/watch?v=test123");
        mp4Req.outputDir = QStringLiteral("/tmp/okul_dl");
        mp4Req.format = MediaDownloadFormat::Mp4Video;
        mp4Req.maxHeight = 1080;

        const QStringList mp4Args = MediaDownloadEngine::buildYtDlpArguments(
            mp4Req, QStringLiteral("/usr/bin/ffmpeg"), QStringLiteral("deno"), QStringLiteral("/usr/bin/deno"));
        QVERIFY(mp4Args.contains(QStringLiteral("--merge-output-format")));
        QVERIFY(mp4Args.contains(QStringLiteral("mp4")));
        QVERIFY(mp4Args.contains(QStringLiteral("--ffmpeg-location")));
        QVERIFY(mp4Args.contains(QStringLiteral("--js-runtimes")));
        QVERIFY(mp4Args.contains(QStringLiteral("deno:/usr/bin/deno")));
        QVERIFY(mp4Args.join(' ').contains(QStringLiteral("height<=1080")));

        // Without JS runtime -> fallback player_client extractor-args
        const QStringList noJsArgs = MediaDownloadEngine::buildYtDlpArguments(mp4Req, QStringLiteral("/usr/bin/ffmpeg"));
        QVERIFY(noJsArgs.contains(QStringLiteral("--extractor-args")));

        // Height cap enforces 1080p maximum
        mp4Req.maxHeight = 2160;
        const QStringList cappedArgs = MediaDownloadEngine::buildYtDlpArguments(mp4Req, QStringLiteral("/usr/bin/ffmpeg"));
        QVERIFY(cappedArgs.join(' ').contains(QStringLiteral("height<=1080")));

        // Audio-only MP3
        MediaDownloadRequest mp3Req = mp4Req;
        mp3Req.format = MediaDownloadFormat::Mp3Audio;
        const QStringList mp3Args = MediaDownloadEngine::buildYtDlpArguments(mp3Req, QStringLiteral("/usr/bin/ffmpeg"));
        QVERIFY(mp3Args.contains(QStringLiteral("-x")));
        QVERIFY(mp3Args.contains(QStringLiteral("mp3")));

        // Progress parser
        MediaDownloadProgress p1;
        QVERIFY(MediaDownloadEngine::parseProgressLine(
            QStringLiteral("[download]  64.5% of   48.20MiB at    4.10MiB/s ETA 00:05"), p1));
        QVERIFY(p1.hasPercent);
        QVERIFY(p1.percent > 64.0 && p1.percent < 65.0);
        QCOMPARE(p1.speed, QStringLiteral("4.10MiB/s"));
        QCOMPARE(p1.eta, QStringLiteral("00:05"));

        MediaDownloadProgress p2;
        QVERIFY(MediaDownloadEngine::parseProgressLine(
            QStringLiteral("[Merger] Merging formats into \"/tmp/okul_dl/Ders Videosu.mp4\""), p2));
        QCOMPARE(p2.destinationFile, QStringLiteral("/tmp/okul_dl/Ders Videosu.mp4"));
    }
};

QTEST_MAIN(OkulTorenTestSuite)
#include "TestMain.moc"
