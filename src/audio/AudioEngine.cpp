#include "audio/AudioEngine.hpp"
#include "audio/ToneSynthesizer.hpp"

#include <QFileInfo>
#include <QUrl>
#include <algorithm>

namespace OkulToren {

AudioEngine::AudioEngine(QObject* parent)
    : QObject(parent) {
    m_mainPlayer = new QMediaPlayer(this);
    m_mainOutput = new QAudioOutput(this);
    m_mainPlayer->setAudioOutput(m_mainOutput);
    m_mainOutput->setVolume(m_mainVolumePercent / 100.0f);

    m_bgPlayer = new QMediaPlayer(this);
    m_bgOutput = new QAudioOutput(this);
    m_bgPlayer->setAudioOutput(m_bgOutput);
    applyBackgroundEffectiveVolume();

    m_silenceTimer = new QTimer(this);
    m_silenceTimer->setInterval(1000);
    connect(m_silenceTimer, &QTimer::timeout, this, &AudioEngine::onSilenceSecondTick);

    connect(m_mainPlayer, &QMediaPlayer::positionChanged, this, [this](qint64 pos) {
        emit positionChanged(pos, m_mainPlayer->duration());
    });
    connect(m_mainPlayer, &QMediaPlayer::durationChanged, this, [this](qint64 dur) {
        emit positionChanged(m_mainPlayer->position(), dur);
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

AudioEngine::~AudioEngine() {
    blockSignals(true);
    m_silenceTimer->stop();
    m_mainPlayer->stop();
    m_bgPlayer->stop();
}

void AudioEngine::playFile(const QString& filePath, const QString& displayTitle) {
    if (filePath.isEmpty()) {
        emit statusChanged(QStringLiteral("Ses dosyası seçilmedi! Lütfen MP3/WAV/OGG ekleyin."), false);
        return;
    }
    const QFileInfo fi(filePath);
    if (!fi.exists()) {
        emit statusChanged(QStringLiteral("Dosya bulunamadı: ") + filePath, false);
        return;
    }

    m_activeTitle = displayTitle.isEmpty() ? fi.fileName() : displayTitle;
    m_mainPlayer->stop();
    m_mainPlayer->setSource(QUrl::fromLocalFile(fi.absoluteFilePath()));
    m_mainPlayer->play();
    emit statusChanged(QStringLiteral("Çalıyor: ") + m_activeTitle, true);
}

void AudioEngine::playBuiltInTone(BuiltInToneKind kind, double durationSec) {
    if (kind == BuiltInToneKind::None) {
        return;
    }

    QString label = QStringLiteral("Tören Tonu");
    if (kind == BuiltInToneKind::Siren10Kasim) {
        label = QStringLiteral("10 Kasım Anma Sireni");
    } else if (kind == BuiltInToneKind::TiTone) {
        label = QStringLiteral("Saygı Duruşu Ti Borusu");
    } else if (kind == BuiltInToneKind::CeremonyBell) {
        label = QStringLiteral("Tören Uyarı Zili");
    }

    const QByteArray wavBytes = ToneSynthesizer::generateTone(kind, durationSec);
    const QString tempFile = m_tempAudioDir.filePath(QStringLiteral("synth_%1.wav").arg(++m_synthCounter));
    if (ToneSynthesizer::writeWavToFile(wavBytes, tempFile)) {
        playFile(tempFile, label);
    }
}

void AudioEngine::pauseOrResumeMain() {
    if (m_mainPlayer->playbackState() == QMediaPlayer::PlayingState) {
        m_mainPlayer->pause();
    } else if (m_mainPlayer->playbackState() == QMediaPlayer::PausedState) {
        m_mainPlayer->play();
    }
}

void AudioEngine::stopMain() {
    m_mainPlayer->stop();
    if (!m_silenceActive) {
        setDuckingActive(false);
        emit statusChanged(QStringLiteral("Durduruldu"), false);
    }
}

void AudioEngine::stopAll() {
    cancelMomentOfSilence();
    m_mainPlayer->stop();
    m_bgPlayer->stop();
    setDuckingActive(false);
    emit statusChanged(QStringLiteral("Hazır"), false);
}

void AudioEngine::playBackgroundMusic(const QString& filePath, bool loop) {
    const QFileInfo fi(filePath);
    if (!fi.exists()) {
        return;
    }
    m_bgPlayer->stop();
    m_bgPlayer->setLoops(loop ? QMediaPlayer::Infinite : 1);
    m_bgPlayer->setSource(QUrl::fromLocalFile(fi.absoluteFilePath()));
    applyBackgroundEffectiveVolume();
    m_bgPlayer->play();
}

void AudioEngine::stopBackgroundMusic() {
    m_bgPlayer->stop();
}

void AudioEngine::setDuckingActive(bool duck) {
    m_ducking = duck;
    applyBackgroundEffectiveVolume();
}

void AudioEngine::setMainVolume(int percent) {
    m_mainVolumePercent = std::clamp(percent, 0, 100);
    m_mainOutput->setVolume(m_mainVolumePercent / 100.0f);
}

void AudioEngine::setBackgroundVolume(int percent) {
    m_bgVolumePercent = std::clamp(percent, 0, 100);
    applyBackgroundEffectiveVolume();
}

void AudioEngine::applyBackgroundEffectiveVolume() {
    const float base = m_bgVolumePercent / 100.0f;
    const float effective = m_ducking ? (base * 0.20f) : base;
    m_bgOutput->setVolume(effective);
}

void AudioEngine::seekMainMs(qint64 posMs) {
    m_mainPlayer->setPosition(std::max<qint64>(0, posMs));
}

qint64 AudioEngine::mainPositionMs() const {
    return m_mainPlayer->position();
}

qint64 AudioEngine::mainDurationMs() const {
    return m_mainPlayer->duration();
}

bool AudioEngine::isMainPlaying() const {
    return m_mainPlayer->playbackState() == QMediaPlayer::PlayingState;
}

void AudioEngine::startMomentOfSilence(
    int durationSec,
    BuiltInToneKind openingTone,
    bool playAnthemAfter,
    const QString& anthemFilePath) {
    m_silenceTimer->stop();
    m_silenceTotalSec = std::max(3, durationSec);
    m_silenceRemainingSec = m_silenceTotalSec;
    m_silenceOpeningTone = openingTone;
    m_playAnthemAfterSilence = playAnthemAfter;
    m_pendingAnthemPath = anthemFilePath;
    m_silenceActive = true;

    setDuckingActive(true);

    if (openingTone == BuiltInToneKind::Siren10Kasim) {
        // Play siren across the full duration (e.g. 2 min 10 Kasim siren)
        playBuiltInTone(BuiltInToneKind::Siren10Kasim, static_cast<double>(m_silenceTotalSec));
    } else if (openingTone == BuiltInToneKind::TiTone) {
        playBuiltInTone(BuiltInToneKind::TiTone, 3.5);
    } else if (openingTone == BuiltInToneKind::CeremonyBell) {
        playBuiltInTone(BuiltInToneKind::CeremonyBell, 2.5);
    }

    emit silenceStarted(m_silenceTotalSec);
    emit silenceTick(m_silenceRemainingSec, m_silenceTotalSec);
    emit statusChanged(QStringLiteral("Saygı Duruşu Devam Ediyor (%1 sn)").arg(m_silenceRemainingSec), true);
    m_silenceTimer->start();
}

void AudioEngine::cancelMomentOfSilence() {
    if (!m_silenceActive) {
        return;
    }
    m_silenceTimer->stop();
    m_silenceActive = false;
    m_silenceRemainingSec = 0;
    m_mainPlayer->stop();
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
        // If TiTone mode, play closing Ti tone in the final 3 seconds
        if (m_silenceOpeningTone == BuiltInToneKind::TiTone && m_silenceRemainingSec == 3) {
            playBuiltInTone(BuiltInToneKind::TiTone, 3.0);
        }
        emit silenceTick(m_silenceRemainingSec, m_silenceTotalSec);
        emit statusChanged(QStringLiteral("Saygı Duruşu: %1 sn kaldı").arg(m_silenceRemainingSec), true);
        return;
    }

    // Countdown reached 0
    m_silenceTimer->stop();
    m_silenceActive = false;
    emit silenceTick(0, m_silenceTotalSec);

    const bool willPlayAnthem = m_playAnthemAfterSilence && !m_pendingAnthemPath.isEmpty();
    emit silenceFinished(willPlayAnthem);

    if (willPlayAnthem) {
        playFile(m_pendingAnthemPath, QStringLiteral("İstiklal Marşı"));
    } else {
        setDuckingActive(false);
        emit statusChanged(QStringLiteral("Saygı Duruşu Tamamlandı"), false);
    }
}

} // namespace OkulToren
