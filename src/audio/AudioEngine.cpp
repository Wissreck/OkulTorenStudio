#include "audio/AudioEngine.hpp"

#include <QFileInfo>
#include <QUrl>
#include <algorithm>

namespace OkulToren {

AudioEngine::AudioEngine(QObject* parent)
    : QObject(parent) {
    // Lazy-initialize QMediaPlayer / QAudioOutput on first playback so startup
    // never blocks the GUI thread on Windows audio/multimedia backend init.
    m_silenceTimer = new QTimer(this);
    m_silenceTimer->setInterval(1000);
    connect(m_silenceTimer, &QTimer::timeout, this, &AudioEngine::onSilenceSecondTick);
}

AudioEngine::~AudioEngine() {
    blockSignals(true);
    if (m_silenceTimer) m_silenceTimer->stop();
    if (m_mainPlayer) m_mainPlayer->stop();
    if (m_bgPlayer) m_bgPlayer->stop();
}

void AudioEngine::ensureMainPlayerInitialized() {
    if (m_mainPlayer) return;
    m_mainPlayer = new QMediaPlayer(this);
    m_mainOutput = new QAudioOutput(this);
    m_mainPlayer->setAudioOutput(m_mainOutput);
    m_mainOutput->setVolume(m_mainVolumePercent / 100.0f);

    connect(m_mainPlayer, &QMediaPlayer::positionChanged, this, [this](qint64 pos) {
        emit positionChanged(pos, m_mainPlayer ? m_mainPlayer->duration() : 0);
    });
    connect(m_mainPlayer, &QMediaPlayer::durationChanged, this, [this](qint64 dur) {
        emit positionChanged(m_mainPlayer ? m_mainPlayer->position() : 0, dur);
    });
    connect(m_mainPlayer, &QMediaPlayer::playbackStateChanged, this, [this](QMediaPlayer::PlaybackState st) {
        const bool playing = (st == QMediaPlayer::PlayingState);
        setDuckingActive(playing || m_silenceActive);
        if (playing) {
            emit statusChanged(QStringLiteral("Çalıyor: ") + m_activeTitle, true);
        } else if (st == QMediaPlayer::PausedState) {
            emit statusChanged(QStringLiteral("Duraklatıldı: ") + m_activeTitle, false);
        } else if (!m_silenceActive) {
            emit statusChanged(QStringLiteral("Hazır"), false);
        }
    });
}

void AudioEngine::ensureBgPlayerInitialized() {
    if (m_bgPlayer) return;
    m_bgPlayer = new QMediaPlayer(this);
    m_bgOutput = new QAudioOutput(this);
    m_bgPlayer->setAudioOutput(m_bgOutput);
    applyBackgroundEffectiveVolume();
}

void AudioEngine::playFile(const QString& filePath, const QString& displayTitle) {
    if (filePath.isEmpty()) {
        emit statusChanged(QStringLiteral("Ses dosyası seçilmedi. Lütfen MP3/WAV/OGG dosyası ekleyin."), false);
        return;
    }
    const QFileInfo fi(filePath);
    if (!fi.exists()) {
        emit statusChanged(QStringLiteral("Ses dosyası bulunamadı: ") + filePath, false);
        return;
    }

    ensureMainPlayerInitialized();
    m_activeTitle = displayTitle.isEmpty() ? fi.fileName() : displayTitle;
    m_mainPlayer->stop();
    m_mainPlayer->setSource(QUrl::fromLocalFile(fi.absoluteFilePath()));
    m_mainPlayer->play();
    emit statusChanged(QStringLiteral("Çalıyor: ") + m_activeTitle, true);
}

void AudioEngine::pauseOrResumeMain() {
    if (!m_mainPlayer) return;
    if (m_mainPlayer->playbackState() == QMediaPlayer::PlayingState) {
        m_mainPlayer->pause();
    } else if (m_mainPlayer->playbackState() == QMediaPlayer::PausedState) {
        m_mainPlayer->play();
    }
}

void AudioEngine::stopMain() {
    if (m_mainPlayer) m_mainPlayer->stop();
    if (!m_silenceActive) {
        setDuckingActive(false);
        emit statusChanged(QStringLiteral("Durduruldu"), false);
    }
}

void AudioEngine::stopAll() {
    cancelMomentOfSilence();
    if (m_mainPlayer) m_mainPlayer->stop();
    if (m_bgPlayer) m_bgPlayer->stop();
    setDuckingActive(false);
    emit statusChanged(QStringLiteral("Hazır"), false);
}

void AudioEngine::playBackgroundMusic(const QString& filePath, bool loop) {
    const QFileInfo fi(filePath);
    if (!fi.exists()) return;
    ensureBgPlayerInitialized();
    m_bgPlayer->stop();
    m_bgPlayer->setLoops(loop ? QMediaPlayer::Infinite : 1);
    m_bgPlayer->setSource(QUrl::fromLocalFile(fi.absoluteFilePath()));
    applyBackgroundEffectiveVolume();
    m_bgPlayer->play();
}

void AudioEngine::stopBackgroundMusic() {
    if (m_bgPlayer) m_bgPlayer->stop();
}

void AudioEngine::setDuckingActive(bool duck) {
    m_ducking = duck;
    applyBackgroundEffectiveVolume();
}

void AudioEngine::setMainVolume(int percent) {
    m_mainVolumePercent = std::clamp(percent, 0, 100);
    if (m_mainOutput) m_mainOutput->setVolume(m_mainVolumePercent / 100.0f);
}

void AudioEngine::setBackgroundVolume(int percent) {
    m_bgVolumePercent = std::clamp(percent, 0, 100);
    applyBackgroundEffectiveVolume();
}

void AudioEngine::applyBackgroundEffectiveVolume() {
    if (!m_bgOutput) return;
    const float base = m_bgVolumePercent / 100.0f;
    const float effective = m_ducking ? (base * 0.20f) : base;
    m_bgOutput->setVolume(effective);
}

void AudioEngine::seekMainMs(qint64 posMs) {
    if (m_mainPlayer) m_mainPlayer->setPosition(std::max<qint64>(0, posMs));
}

qint64 AudioEngine::mainPositionMs() const {
    return m_mainPlayer ? m_mainPlayer->position() : 0;
}

qint64 AudioEngine::mainDurationMs() const {
    return m_mainPlayer ? m_mainPlayer->duration() : 0;
}

bool AudioEngine::isMainPlaying() const {
    return m_mainPlayer && m_mainPlayer->playbackState() == QMediaPlayer::PlayingState;
}

void AudioEngine::startMomentOfSilence(
    int durationSec,
    const QString& silenceOrOpeningAudioPath,
    const QString& followUpAnthemPath) {
    m_silenceTimer->stop();
    m_silenceTotalSec = std::max(3, durationSec);
    m_silenceRemainingSec = m_silenceTotalSec;
    m_pendingAnthemPath = followUpAnthemPath.trimmed();
    m_silenceActive = true;

    setDuckingActive(true);

    if (!silenceOrOpeningAudioPath.trimmed().isEmpty() && QFileInfo::exists(silenceOrOpeningAudioPath.trimmed())) {
        playFile(silenceOrOpeningAudioPath.trimmed(), QStringLiteral("Saygı Duruşu Sesi"));
    } else if (m_mainPlayer) {
        m_mainPlayer->stop();
    }

    emit silenceStarted(m_silenceTotalSec);
    emit silenceTick(m_silenceRemainingSec, m_silenceTotalSec);
    emit statusChanged(QStringLiteral("Saygı Duruşu: %1 sn").arg(m_silenceRemainingSec), true);
    m_silenceTimer->start();
}

void AudioEngine::cancelMomentOfSilence() {
    if (!m_silenceActive) return;
    m_silenceTimer->stop();
    m_silenceActive = false;
    m_silenceRemainingSec = 0;
    if (m_mainPlayer) m_mainPlayer->stop();
    setDuckingActive(false);
    emit silenceFinished(false);
    emit statusChanged(QStringLiteral("Saygı Duruşu Durduruldu"), false);
}

void AudioEngine::onSilenceSecondTick() {
    if (!m_silenceActive) {
        m_silenceTimer->stop();
        return;
    }

    --m_silenceRemainingSec;
    if (m_silenceRemainingSec > 0) {
        emit silenceTick(m_silenceRemainingSec, m_silenceTotalSec);
        emit statusChanged(QStringLiteral("Saygı Duruşu: %1 sn kaldı").arg(m_silenceRemainingSec), true);
        return;
    }

    m_silenceTimer->stop();
    m_silenceActive = false;
    emit silenceTick(0, m_silenceTotalSec);

    const bool willPlayAnthem = !m_pendingAnthemPath.isEmpty() && QFileInfo::exists(m_pendingAnthemPath);
    emit silenceFinished(willPlayAnthem);

    if (willPlayAnthem) {
        playFile(m_pendingAnthemPath, QStringLiteral("İstiklal Marşı"));
    } else {
        setDuckingActive(false);
        emit statusChanged(QStringLiteral("Saygı Duruşu Tamamlandı"), false);
    }
}

} // namespace OkulToren
