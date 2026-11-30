#pragma once

#include "models/DocumentModels.hpp"

#include <QAudioOutput>
#include <QMediaPlayer>
#include <QObject>
#include <QTemporaryDir>
#include <QTimer>

namespace OkulToren {

class AudioEngine : public QObject {
    Q_OBJECT
public:
    explicit AudioEngine(QObject* parent = nullptr);
    ~AudioEngine() override;

    // Main track / tone playback
    void playFile(const QString& filePath, const QString& displayTitle = QString());
    void playBuiltInTone(BuiltInToneKind kind, double durationSec = 5.0);
    void pauseOrResumeMain();
    void stopMain();
    void stopAll();

    // Background / ambient music channel with ducking
    void playBackgroundMusic(const QString& filePath, bool loop = true);
    void stopBackgroundMusic();
    void setDuckingActive(bool duck);

    // Volumes (0..100)
    void setMainVolume(int percent);
    int mainVolume() const { return m_mainVolumePercent; }
    void setBackgroundVolume(int percent);
    int backgroundVolume() const { return m_bgVolumePercent; }

    // Seek
    void seekMainMs(qint64 posMs);
    qint64 mainPositionMs() const;
    qint64 mainDurationMs() const;
    bool isMainPlaying() const;

    // Moment of Silence (Saygı Duruşu) & Optional Anthem Chain
    void startMomentOfSilence(
        int durationSec,
        BuiltInToneKind openingTone = BuiltInToneKind::TiTone,
        bool playAnthemAfter = false,
        const QString& anthemFilePath = QString());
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
    void applyBackgroundEffectiveVolume();

    QMediaPlayer* m_mainPlayer = nullptr;
    QAudioOutput* m_mainOutput = nullptr;

    QMediaPlayer* m_bgPlayer = nullptr;
    QAudioOutput* m_bgOutput = nullptr;

    QTemporaryDir m_tempAudioDir;
    int m_synthCounter = 0;

    int m_mainVolumePercent = 90;
    int m_bgVolumePercent = 45;
    bool m_ducking = false;
    QString m_activeTitle;

    QTimer* m_silenceTimer = nullptr;
    bool m_silenceActive = false;
    int m_silenceRemainingSec = 0;
    int m_silenceTotalSec = 0;
    BuiltInToneKind m_silenceOpeningTone = BuiltInToneKind::TiTone;
    bool m_playAnthemAfterSilence = false;
    QString m_pendingAnthemPath;
};

} // namespace OkulToren
