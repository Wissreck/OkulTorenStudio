#include "tools/MediaDownloadEngine.hpp"

#include <QCoreApplication>
#include <QDir>
#include <QFile>
#include <QFileInfo>
#include <QRegularExpression>
#include <QStandardPaths>
#include <algorithm>
#include <cmath>

namespace OkulToren {

namespace {

QString executableSuffix() {
#ifdef Q_OS_WIN
    return QStringLiteral(".exe");
#else
    return QString();
#endif
}

QString findToolBinary(const QString& baseName) {
    const QString fileName = baseName + executableSuffix();
    const QString appDir = QCoreApplication::applicationDirPath();
    const QStringList candidates = {
        QDir(appDir).filePath(QStringLiteral("tools/") + fileName),
        QDir(appDir).filePath(fileName),
        QDir(MediaDownloadEngine::toolsDirectory()).filePath(fileName),
    };
    for (const QString& path : candidates) {
        const QFileInfo fi(path);
        if (fi.exists() && fi.isFile()) {
            return fi.absoluteFilePath();
        }
    }
    return QStandardPaths::findExecutable(baseName);
}

} // namespace

MediaDownloadEngine::MediaDownloadEngine(QObject* parent)
    : QObject(parent) {}

MediaDownloadEngine::~MediaDownloadEngine() {
    cancelCurrent();
}

bool MediaDownloadEngine::isAudioOnlyFormat(MediaDownloadFormat fmt) {
    return fmt == MediaDownloadFormat::Mp3Audio
        || fmt == MediaDownloadFormat::M4aAudio
        || fmt == MediaDownloadFormat::WavAudio;
}

QString MediaDownloadEngine::formatDisplayName(MediaDownloadFormat fmt) {
    switch (fmt) {
    case MediaDownloadFormat::Mp4Video:  return QStringLiteral("MP4 (Video + Ses)");
    case MediaDownloadFormat::WebmVideo: return QStringLiteral("WEBM (Video + Ses)");
    case MediaDownloadFormat::Mp3Audio:  return QStringLiteral("MP3 (Sadece Ses)");
    case MediaDownloadFormat::M4aAudio:  return QStringLiteral("M4A (Yüksek Kalite Ses)");
    case MediaDownloadFormat::WavAudio:  return QStringLiteral("WAV (Kayıpsız Ses — Zil/Tören)");
    }
    return QStringLiteral("MP4");
}

QString MediaDownloadEngine::toolsDirectory() {
    const QString base = QStandardPaths::writableLocation(QStandardPaths::AppDataLocation);
    return QDir(base).filePath(QStringLiteral("tools"));
}

QString MediaDownloadEngine::locateYtDlp() {
    return findToolBinary(QStringLiteral("yt-dlp"));
}

QString MediaDownloadEngine::locateFfmpeg() {
    return findToolBinary(QStringLiteral("ffmpeg"));
}

QString MediaDownloadEngine::locateJsRuntime(QString* outRuntimeName) {
    const QString deno = findToolBinary(QStringLiteral("deno"));
    if (!deno.isEmpty()) {
        if (outRuntimeName) *outRuntimeName = QStringLiteral("deno");
        return deno;
    }
    const QString node = findToolBinary(QStringLiteral("node"));
    if (!node.isEmpty()) {
        if (outRuntimeName) *outRuntimeName = QStringLiteral("node");
        return node;
    }
    if (outRuntimeName) outRuntimeName->clear();
    return {};
}

QStringList MediaDownloadEngine::buildYtDlpArguments(const MediaDownloadRequest& req,
                                                     const QString& ffmpegPath,
                                                     const QString& jsRuntimeName,
                                                     const QString& jsRuntimePath) {
    QStringList args;
    args << QStringLiteral("--no-playlist")
         << QStringLiteral("--newline")
         << QStringLiteral("--progress")
         << QStringLiteral("--no-color")
         << QStringLiteral("--windows-filenames");

    const bool hasFfmpeg = !ffmpegPath.trimmed().isEmpty();
    if (hasFfmpeg) {
        args << QStringLiteral("--ffmpeg-location") << QFileInfo(ffmpegPath).absolutePath();
    }

    if (!jsRuntimeName.trimmed().isEmpty() && !jsRuntimePath.trimmed().isEmpty()) {
        args << QStringLiteral("--js-runtimes")
             << QStringLiteral("%1:%2").arg(jsRuntimeName.trimmed(), jsRuntimePath.trimmed())
             << QStringLiteral("--remote-components") << QStringLiteral("ejs:github");
    } else {
        // JS motoru (Deno/Node) kurulu değilse JS gerektirmeyen YouTube istemcilerine düş
        args << QStringLiteral("--extractor-args")
             << QStringLiteral("youtube:player_client=android_vr,android,web");
    }

    const int cappedHeight = std::clamp(req.maxHeight > 0 ? req.maxHeight : 1080, 144, 1080);

    if (isAudioOnlyFormat(req.format)) {
        args << QStringLiteral("-x");
        QString audioFmt = QStringLiteral("mp3");
        if (req.format == MediaDownloadFormat::M4aAudio) {
            audioFmt = QStringLiteral("m4a");
        } else if (req.format == MediaDownloadFormat::WavAudio) {
            audioFmt = QStringLiteral("wav");
        }
        args << QStringLiteral("--audio-format") << audioFmt
             << QStringLiteral("--audio-quality") << QStringLiteral("0");
    } else if (req.format == MediaDownloadFormat::WebmVideo) {
        if (hasFfmpeg) {
            args << QStringLiteral("-f")
                 << QStringLiteral("bestvideo[height<=%1]+bestaudio/best[height<=%1]/bestvideo+bestaudio/best")
                        .arg(cappedHeight)
                 << QStringLiteral("--merge-output-format") << QStringLiteral("webm");
        } else {
            args << QStringLiteral("-f")
                 << QStringLiteral("best[height<=%1][ext=webm]/best[height<=%1]/best").arg(cappedHeight);
        }
    } else {
        // MP4 Video up to cappedHeight (max 1080p)
        if (hasFfmpeg) {
            args << QStringLiteral("-f")
                 << QStringLiteral("bestvideo[height<=%1][ext=mp4]+bestaudio[ext=m4a]/"
                                   "bestvideo[height<=%1]+bestaudio/"
                                   "best[height<=%1][ext=mp4]/best[height<=%1]/"
                                   "bestvideo+bestaudio/best")
                        .arg(cappedHeight)
                 << QStringLiteral("--merge-output-format") << QStringLiteral("mp4");
        } else {
            args << QStringLiteral("-f")
                 << QStringLiteral("best[height<=%1][ext=mp4]/best[height<=%1]/best").arg(cappedHeight);
        }
    }

    const QString outDir = req.outputDir.trimmed().isEmpty()
        ? QStandardPaths::writableLocation(QStandardPaths::DownloadLocation)
        : req.outputDir.trimmed();
    args << QStringLiteral("-o") << QDir(outDir).filePath(QStringLiteral("%(title).110s.%(ext)s"));
    args << req.url.trimmed();
    return args;
}

bool MediaDownloadEngine::parseProgressLine(const QString& line, MediaDownloadProgress& out) {
    const QString trimmed = line.trimmed();
    if (trimmed.isEmpty()) return false;

    static const QRegularExpression kPctRe(
        QStringLiteral(R"(\[download\]\s+(\d+(?:\.\d+)?)%(?:.*?\sat\s+([^\s]+))?(?:.*?\sETA\s+([^\s]+))?)"));
    const QRegularExpressionMatch pctMatch = kPctRe.match(trimmed);
    if (pctMatch.hasMatch()) {
        out.hasPercent = true;
        out.percent = std::clamp(pctMatch.captured(1).toDouble(), 0.0, 100.0);
        out.speed = pctMatch.captured(2);
        out.eta = pctMatch.captured(3);
        if (!out.speed.isEmpty() && !out.eta.isEmpty()) {
            out.stageText = QStringLiteral("İndiriliyor: %%1  •  %2  •  Kalan: %3")
                .arg(QString::number(out.percent, 'f', 1), out.speed, out.eta);
        } else {
            out.stageText = QStringLiteral("İndiriliyor: %%1").arg(QString::number(out.percent, 'f', 1));
        }
        return true;
    }

    static const QRegularExpression kDestRe(QStringLiteral(R"(^\[(?:download|ExtractAudio)\]\s+Destination:\s+(.+)$)"));
    const QRegularExpressionMatch destMatch = kDestRe.match(trimmed);
    if (destMatch.hasMatch()) {
        out.destinationFile = destMatch.captured(1).trimmed();
        out.stageText = QStringLiteral("Hedef dosya: ") + QFileInfo(out.destinationFile).fileName();
        return true;
    }

    static const QRegularExpression kMergeRe(QStringLiteral(R"re(^\[Merger\]\s+Merging formats into\s+"([^"]+)"$)re"));
    const QRegularExpressionMatch mergeMatch = kMergeRe.match(trimmed);
    if (mergeMatch.hasMatch()) {
        out.destinationFile = mergeMatch.captured(1).trimmed();
        out.hasPercent = true;
        out.percent = 98.0;
        out.stageText = QStringLiteral("Video ve ses birleştiriliyor (1080p MP4)...");
        return true;
    }

    static const QRegularExpression kAlreadyRe(QStringLiteral(R"(^\[download\]\s+(.+)\s+has already been downloaded$)"));
    const QRegularExpressionMatch alreadyMatch = kAlreadyRe.match(trimmed);
    if (alreadyMatch.hasMatch()) {
        out.destinationFile = alreadyMatch.captured(1).trimmed();
        out.hasPercent = true;
        out.percent = 100.0;
        out.stageText = QStringLiteral("Dosya zaten indirilmiş.");
        return true;
    }

    return false;
}

bool MediaDownloadEngine::isBusy() const {
    return (m_downloadProc && m_downloadProc->state() != QProcess::NotRunning)
        || (m_installProc && m_installProc->state() != QProcess::NotRunning);
}

void MediaDownloadEngine::cleanupProcess(QProcess*& proc) {
    if (!proc) return;
    proc->disconnect(this);
    if (proc->state() != QProcess::NotRunning) {
        proc->kill();
        proc->waitForFinished(1500);
    }
    proc->deleteLater();
    proc = nullptr;
}

void MediaDownloadEngine::fetchMediaInfo(const QString& url) {
    const QString ytDlp = locateYtDlp();
    if (ytDlp.isEmpty()) {
        emit infoFetched(false, {}, {}, {}, QStringLiteral("yt-dlp motoru bulunamadı. Yukarıdan 'Motoru Kur / Güncelle' butonuna tıklayın."));
        return;
    }
    const QString cleanUrl = url.trimmed();
    if (cleanUrl.isEmpty()) {
        emit infoFetched(false, {}, {}, {}, QStringLiteral("Lütfen geçerli bir video bağlantısı yapıştırın."));
        return;
    }

    cleanupProcess(m_infoProc);
    m_infoProc = new QProcess(this);
    m_infoProc->setProcessChannelMode(QProcess::SeparateChannels);

    connect(m_infoProc, QOverload<int, QProcess::ExitStatus>::of(&QProcess::finished), this,
            [this](int exitCode, QProcess::ExitStatus status) {
                if (!m_infoProc) return;
                const QString out = QString::fromUtf8(m_infoProc->readAllStandardOutput()).trimmed();
                const QString err = QString::fromUtf8(m_infoProc->readAllStandardError()).trimmed();
                cleanupProcess(m_infoProc);

                if (status != QProcess::NormalExit || exitCode != 0 || out.isEmpty()) {
                    emit infoFetched(false, {}, {}, {}, err.isEmpty() ? QStringLiteral("Video bilgisi alınamadı.") : err.section('\n', 0, 1));
                    return;
                }
                const QString firstLine = out.section('\n', 0, 0);
                const QStringList parts = firstLine.split('\t');
                const QString title = parts.value(0);
                const QString duration = parts.value(1);
                const QString uploader = parts.value(2);
                emit infoFetched(true, title, duration, uploader, {});
            });

    QStringList args = {QStringLiteral("--no-playlist"), QStringLiteral("--no-warnings")};
    QString jsName;
    const QString jsPath = locateJsRuntime(&jsName);
    if (!jsName.isEmpty() && !jsPath.isEmpty()) {
        args << QStringLiteral("--js-runtimes") << QStringLiteral("%1:%2").arg(jsName, jsPath)
             << QStringLiteral("--remote-components") << QStringLiteral("ejs:github");
    } else {
        args << QStringLiteral("--extractor-args")
             << QStringLiteral("youtube:player_client=android_vr,android,web");
    }
    args << QStringLiteral("--print")
         << QStringLiteral("%(title)s\t%(duration_string)s\t%(uploader)s")
         << cleanUrl;

    m_infoProc->start(ytDlp, args);
}

void MediaDownloadEngine::startDownload(const MediaDownloadRequest& req) {
    if (isBusy()) {
        emit downloadFinished(false, {}, QStringLiteral("Devam eden bir işlem zaten var."));
        return;
    }
    const QString ytDlp = locateYtDlp();
    if (ytDlp.isEmpty()) {
        emit downloadFinished(false, {}, QStringLiteral("yt-dlp motoru bulunamadı. Lütfen 'Motoru Kur / Güncelle' butonuna tıklayın."));
        return;
    }
    if (req.url.trimmed().isEmpty()) {
        emit downloadFinished(false, {}, QStringLiteral("Lütfen bir video veya ses bağlantısı girin."));
        return;
    }

    const QString ffmpeg = locateFfmpeg();
    if (isAudioOnlyFormat(req.format) && ffmpeg.isEmpty()) {
        emit downloadFinished(
            false, {},
            QStringLiteral("MP3 / M4A / WAV dönüştürme için FFmpeg gereklidir. Üstteki 'FFmpeg Kur (1080p / MP3)' butonuna tıklayın."));
        return;
    }

    QDir().mkpath(req.outputDir);
    m_activeOutputDir = req.outputDir;
    m_lastDestinationFile.clear();
    m_lastErrorLine.clear();
    m_canceled = false;

    cleanupProcess(m_downloadProc);
    m_downloadProc = new QProcess(this);
    m_downloadProc->setProcessChannelMode(QProcess::MergedChannels);

    auto handleOutput = [this]() {
        if (!m_downloadProc) return;
        const QString chunk = QString::fromUtf8(m_downloadProc->readAllStandardOutput());
        const QStringList lines = chunk.split(QRegularExpression(QStringLiteral("[\r\n]+")), Qt::SkipEmptyParts);
        for (const QString& rawLine : lines) {
            const QString line = rawLine.trimmed();
            if (line.isEmpty()) continue;
            if (line.startsWith(QStringLiteral("ERROR:"))) {
                m_lastErrorLine = line;
            }
            emit logLine(line);
            MediaDownloadProgress p;
            if (parseProgressLine(line, p)) {
                if (!p.destinationFile.isEmpty()) {
                    m_lastDestinationFile = p.destinationFile;
                }
                if (p.hasPercent) {
                    emit downloadProgress(static_cast<int>(std::round(p.percent)), p.stageText);
                } else if (!p.stageText.isEmpty()) {
                    emit downloadProgress(-1, p.stageText);
                }
            }
        }
    };

    connect(m_downloadProc, &QProcess::readyReadStandardOutput, this, handleOutput);
    connect(m_downloadProc, QOverload<int, QProcess::ExitStatus>::of(&QProcess::finished), this,
            [this, handleOutput, hasFfmpeg = !ffmpeg.isEmpty()](int exitCode, QProcess::ExitStatus status) {
                handleOutput();
                const bool wasCanceled = m_canceled;
                const QString dest = m_lastDestinationFile;
                const QString errLine = m_lastErrorLine;
                cleanupProcess(m_downloadProc);

                if (wasCanceled) {
                    emit downloadFinished(false, {}, QStringLiteral("İndirme kullanıcı tarafından iptal edildi."));
                } else if (status == QProcess::NormalExit && exitCode == 0) {
                    emit downloadProgress(100, QStringLiteral("İndirme tamamlandı!"));
                    emit downloadFinished(true, dest, QStringLiteral("İndirme başarıyla tamamlandı."));
                } else {
                    QString msg = QStringLiteral("İndirme başarısız oldu (kod %1).").arg(exitCode);
                    if (!hasFfmpeg && errLine.contains(QStringLiteral("Requested format is not available"), Qt::CaseInsensitive)) {
                        msg += QStringLiteral("\n\nBu video için yüksek kaliteli akışların birleştirilmesi gerekiyor. Lütfen üstteki 'FFmpeg Kur (1080p / MP3)' butonuna tıklayın ve tekrar deneyin.");
                    } else if (!errLine.isEmpty()) {
                        msg += QStringLiteral("\n\nDetay: ") + errLine;
                    } else {
                        msg += QStringLiteral(" Bağlantıyı kontrol edin veya 'Motoru Kur / Güncelle' butonuna tıklayın.");
                    }
                    emit downloadFinished(false, {}, msg);
                }
            });

    QString jsName;
    const QString jsPath = locateJsRuntime(&jsName);
    const QStringList args = buildYtDlpArguments(req, ffmpeg, jsName, jsPath);
    emit logLine(QStringLiteral("> yt-dlp ") + args.join(' '));
    emit downloadProgress(0, QStringLiteral("Bağlantı çözümleniyor..."));
    m_downloadProc->start(ytDlp, args);
}

void MediaDownloadEngine::cancelCurrent() {
    m_canceled = true;
    cleanupProcess(m_downloadProc);
    cleanupProcess(m_infoProc);
    cleanupProcess(m_installProc);
}

void MediaDownloadEngine::installOrUpdateYtDlp() {
    if (isBusy()) return;
    const QString dir = toolsDirectory();
    QDir().mkpath(dir);

    cleanupProcess(m_installProc);
    m_installProc = new QProcess(this);
    m_installProc->setProcessChannelMode(QProcess::MergedChannels);

#ifdef Q_OS_WIN
    // Windows: hem güncel yt-dlp.exe hem de YouTube EJS için Deno JS motorunu tek tıkla kurar
    const QString ytTarget = QDir::toNativeSeparators(QDir(dir).filePath(QStringLiteral("yt-dlp.exe"))).replace('\'', "''");
    const QString denoTarget = QDir::toNativeSeparators(QDir(dir).filePath(QStringLiteral("deno.exe"))).replace('\'', "''");
    const QString psScript = QStringLiteral(
        "$ErrorActionPreference='Stop'; "
        "Write-Host 'yt-dlp indiriliyor...'; "
        "curl.exe -fSL -o '%1' 'https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe'; "
        "if (-not (Test-Path '%2')) { "
        "  Write-Host 'Deno JS motoru indiriliyor (YouTube 1080p destegi)...'; "
        "  $dzip = Join-Path $env:TEMP 'okultoren_deno.zip'; "
        "  $dext = Join-Path $env:TEMP 'okultoren_deno_ext'; "
        "  if (Test-Path $dext) { Remove-Item -Recurse -Force $dext }; "
        "  curl.exe -fSL -o $dzip 'https://github.com/denoland/deno/releases/latest/download/deno-x86_64-pc-windows-msvc.zip'; "
        "  Expand-Archive -Path $dzip -DestinationPath $dext -Force; "
        "  $dn = Get-ChildItem -Path $dext -Filter 'deno.exe' -Recurse | Select-Object -First 1; "
        "  if ($dn) { Copy-Item $dn.FullName '%2' -Force }; "
        "  Remove-Item $dzip -Force -ErrorAction SilentlyContinue; "
        "  Remove-Item -Recurse -Force $dext -ErrorAction SilentlyContinue; "
        "} "
        "Write-Host 'Tamamlandi.';"
    ).arg(ytTarget, denoTarget);
    const QString program = QStringLiteral("powershell.exe");
    const QStringList args = {QStringLiteral("-NoProfile"), QStringLiteral("-ExecutionPolicy"),
                              QStringLiteral("Bypass"), QStringLiteral("-Command"), psScript};
#else
    const QString ytTarget = QDir(dir).filePath(QStringLiteral("yt-dlp"));
    const QString denoTarget = QDir(dir).filePath(QStringLiteral("deno"));
    const QString shScript = QStringLiteral(
        "set -e; "
        "curl -fSL -o \"%1\" \"https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp\"; "
        "chmod +x \"%1\"; "
        "if [ ! -f \"%2\" ] && ! command -v deno >/dev/null 2>&1 && ! command -v node >/dev/null 2>&1; then "
        "  if command -v unzip >/dev/null 2>&1; then "
        "    curl -fSL -o /tmp/okultoren_deno.zip \"https://github.com/denoland/deno/releases/latest/download/deno-x86_64-unknown-linux-gnu.zip\" && "
        "    unzip -o /tmp/okultoren_deno.zip deno -d \"%3\" && chmod +x \"%2\" && rm -f /tmp/okultoren_deno.zip; "
        "  fi; "
        "fi;"
    ).arg(ytTarget, denoTarget, dir);
    const QString program = QStringLiteral("/bin/sh");
    const QStringList args = {QStringLiteral("-c"), shScript};
#endif

    connect(m_installProc, &QProcess::readyReadStandardOutput, this, [this]() {
        if (!m_installProc) return;
        const QString text = QString::fromUtf8(m_installProc->readAllStandardOutput()).trimmed();
        if (!text.isEmpty()) emit logLine(text);
    });

    connect(m_installProc, QOverload<int, QProcess::ExitStatus>::of(&QProcess::finished), this,
            [this](int exitCode, QProcess::ExitStatus status) {
                cleanupProcess(m_installProc);
                if (status == QProcess::NormalExit && exitCode == 0 && !locateYtDlp().isEmpty()) {
                    emit toolInstallFinished(true, QStringLiteral("yt-dlp & JS Motoru"),
                                             QStringLiteral("yt-dlp ve YouTube JS motoru (Deno) başarıyla kuruldu ve güncellendi."));
                } else {
                    emit toolInstallFinished(false, QStringLiteral("yt-dlp"),
                                             QStringLiteral("Motor indirilemedi. İnternet bağlantınızı kontrol edin."));
                }
            });

    emit logLine(QStringLiteral("yt-dlp ve JS motoru indiriliyor..."));
    m_installProc->start(program, args);
}

void MediaDownloadEngine::installFfmpeg() {
    if (isBusy()) return;
    const QString dir = toolsDirectory();
    QDir().mkpath(dir);

    cleanupProcess(m_installProc);
    m_installProc = new QProcess(this);
    m_installProc->setProcessChannelMode(QProcess::MergedChannels);

#ifdef Q_OS_WIN
    const QString psScript = QStringLiteral(
        "$ErrorActionPreference='Stop'; "
        "$zip = Join-Path $env:TEMP 'okultoren_ffmpeg.zip'; "
        "$ext = Join-Path $env:TEMP 'okultoren_ffmpeg_ext'; "
        "if (Test-Path $ext) { Remove-Item -Recurse -Force $ext }; "
        "curl.exe -fSL -o $zip 'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip'; "
        "Expand-Archive -Path $zip -DestinationPath $ext -Force; "
        "$ff = Get-ChildItem -Path $ext -Filter 'ffmpeg.exe' -Recurse | Select-Object -First 1; "
        "if (-not $ff) { throw 'ffmpeg.exe bulunamadi' }; "
        "Copy-Item $ff.FullName '%1' -Force; "
        "Remove-Item $zip -Force -ErrorAction SilentlyContinue; "
        "Remove-Item -Recurse -Force $ext -ErrorAction SilentlyContinue;"
    ).arg(QDir::toNativeSeparators(QDir(dir).filePath(QStringLiteral("ffmpeg.exe"))).replace('\'', "''"));

    const QString program = QStringLiteral("powershell.exe");
    const QStringList args = {QStringLiteral("-NoProfile"), QStringLiteral("-ExecutionPolicy"),
                              QStringLiteral("Bypass"), QStringLiteral("-Command"), psScript};
#else
    const QString shScript = QStringLiteral(
        "set -e; "
        "if command -v ffmpeg >/dev/null 2>&1; then echo 'Sistem FFmpeg zaten kurulu.'; exit 0; fi; "
        "echo 'Linux/Pardus uzerinde FFmpeg kurmak icin: sudo apt install ffmpeg'; exit 1;");
    const QString program = QStringLiteral("/bin/sh");
    const QStringList args = {QStringLiteral("-c"), shScript};
#endif

    connect(m_installProc, &QProcess::readyReadStandardOutput, this, [this]() {
        if (!m_installProc) return;
        const QString text = QString::fromUtf8(m_installProc->readAllStandardOutput()).trimmed();
        if (!text.isEmpty()) emit logLine(text);
    });

    connect(m_installProc, QOverload<int, QProcess::ExitStatus>::of(&QProcess::finished), this,
            [this](int exitCode, QProcess::ExitStatus status) {
                cleanupProcess(m_installProc);
                if (status == QProcess::NormalExit && exitCode == 0 && !locateFfmpeg().isEmpty()) {
                    emit toolInstallFinished(true, QStringLiteral("FFmpeg"),
                                             QStringLiteral("FFmpeg başarıyla kuruldu (1080p birleştirme ve MP3/WAV dönüşümü etkin)."));
                } else {
                    emit toolInstallFinished(false, QStringLiteral("FFmpeg"),
                                             QStringLiteral("FFmpeg kurulamadı. Linux/Pardus'ta 'sudo apt install ffmpeg', Windows'ta internet bağlantısını kontrol edip tekrar deneyin."));
                }
            });

    emit logLine(QStringLiteral("FFmpeg kurulumu başlatılıyor..."));
    m_installProc->start(program, args);
}

} // namespace OkulToren
