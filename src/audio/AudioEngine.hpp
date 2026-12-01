#pragma once

#include <QAudioOutput>
#include <QMediaPlayer>
#include <QObject>
#include <QString>
#include <QTimer>

namespace OkulToren {

class AudioEngine : public QObject {
    Q_OBJECT
public:
    explicit AudioEngine(QObject* parent = nullptr);
    ~AudioEngine() override;

    // Play any user-imported audio file (MP3, WAV, OGG, FLAC, M4A)
    void playFile(const QString& filePath, const QString& displayTitle = QString());
    void pauseOrResumeMain();
    void stopMain();
    void stopAll();

    // Background music channel with automatic ducking when main audio/bell plays
    void playBackgroundMusic(const QString& filePath, bool loop = true);
    void stopBackgroundMusic();
    void setDuckingActive(bool duck);

    // Volumes (0..100)
    void setMainVolume(int percent);
    int mainVolume() const { return m_mainVolumePercent; }
    void setBackgroundVolume(int percent);
    int backgroundVolume() const { return m_bgVolumePercent; }

    void seekMainMs(qint64 posMs);
    qint64 mainPositionMs() const;
    qint64 mainDurationMs() const;
    bool isMainPlaying() const;

    // Imported-audio Moment of Silence (Saygı Duruşu) & Optional Anthem Chain
    void startMomentOfSilence(
        int durationSec,
        const QString& silenceOrOpeningAudioPath,
        const QString& followUpAnthemPath = QString());
    void cancelMomentOfSilence();
    bool isSilenceActive() const { return m_silenceActive; }
    int silenceRemainingSec() const { return m_silenceRemainingSec; }
    int silenceTotalSec() const { return m_silenceTotalSec; }

    QString activeTrackTitle() const { return m_activeTitle; }

signals:
    void statusChanged(const QString& statusText, bool playing);
    void positionChanged(qint64 positionMs, qint64 durationMs);
    void silenceTick(int remainingSec, int totalSec);
    void silenceStarted(int totalSec);
    void silenceFinished(bool launchingAnthem);

private slots:
    void onSilenceSecondTick();

private:
    void ensureMainPlayerInitialized();
    void ensureBgPlayerInitialized();
    void applyBackgroundEffectiveVolume();

    QMediaPlayer* m_mainPlayer = nullptr;
    QAudioOutput* m_mainOutput = nullptr;

    QMediaPlayer* m_bgPlayer = nullptr;
    QAudioOutput* m_bgOutput = nullptr;

    int m_mainVolumePercent = 90;
    int m_bgVolumePercent = 45;
    bool m_ducking = false;
    QString m_activeTitle;

    QTimer* m_silenceTimer = nullptr;
    bool m_silenceActive = false;
    int m_silenceRemainingSec = 0;
    int m_silenceTotalSec = 0;
    QString m_pendingAnthemPath;
};

} // namespace OkulToren
