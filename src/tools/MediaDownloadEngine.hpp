#pragma once

#include <QObject>
#include <QProcess>
#include <QString>
#include <QStringList>

namespace OkulToren {

enum class MediaDownloadFormat {
    Mp4Video = 0,
    WebmVideo,
    Mp3Audio,
    M4aAudio,
    WavAudio
};

struct MediaDownloadRequest {
    QString url;
    QString outputDir;
    MediaDownloadFormat format = MediaDownloadFormat::Mp4Video;
    int maxHeight = 1080; // 1080, 720, 480, 360 (ignored for audio-only)
};

struct MediaDownloadProgress {
    bool hasPercent = false;
    double percent = 0.0;
    QString speed;
    QString eta;
    QString stageText;
    QString destinationFile;
};

class MediaDownloadEngine : public QObject {
    Q_OBJECT
public:
    explicit MediaDownloadEngine(QObject* parent = nullptr);
    ~MediaDownloadEngine() override;

    static bool isAudioOnlyFormat(MediaDownloadFormat fmt);
    static QString formatDisplayName(MediaDownloadFormat fmt);
    static QString toolsDirectory();
    static QString locateYtDlp();
    static QString locateFfmpeg();
    static QString locateJsRuntime(QString* outRuntimeName = nullptr);

    static QStringList buildYtDlpArguments(const MediaDownloadRequest& req,
                                           const QString& ffmpegPath,
                                           const QString& jsRuntimeName = QString(),
                                           const QString& jsRuntimePath = QString());
    static bool parseProgressLine(const QString& line, MediaDownloadProgress& out);

    bool isBusy() const;

    void fetchMediaInfo(const QString& url);
    void startDownload(const MediaDownloadRequest& req);
    void cancelCurrent();

    void installOrUpdateYtDlp();
    void installFfmpeg();

signals:
    void infoFetched(bool ok, const QString& title, const QString& duration, const QString& uploader, const QString& errorMsg);
    void downloadProgress(int percent, const QString& statusText);
    void logLine(const QString& line);
    void downloadFinished(bool ok, const QString& filePath, const QString& message);
    void toolInstallFinished(bool ok, const QString& toolName, const QString& message);

private:
    void cleanupProcess(QProcess*& proc);

    QProcess* m_downloadProc = nullptr;
    QProcess* m_infoProc = nullptr;
    QProcess* m_installProc = nullptr;
    QString m_lastDestinationFile;
    QString m_lastErrorLine;
    QString m_activeOutputDir;
    bool m_canceled = false;
};

} // namespace OkulToren
