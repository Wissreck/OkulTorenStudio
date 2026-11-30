#include "audio/ToneSynthesizer.hpp"

#include <QFile>
#include <QtEndian>
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <numbers>
#include <vector>

namespace OkulToren {

namespace {

QByteArray packMono16Wav(const std::vector<int16_t>& samples, int sampleRate) {
    const uint32_t dataBytes = static_cast<uint32_t>(samples.size() * sizeof(int16_t));
    const uint32_t riffChunkSize = 36u + dataBytes;
    const uint16_t audioFormat = 1; // PCM
    const uint16_t numChannels = 1;
    const uint32_t byteRate = static_cast<uint32_t>(sampleRate) * numChannels * sizeof(int16_t);
    const uint16_t blockAlign = numChannels * sizeof(int16_t);
    const uint16_t bitsPerSample = 16;
    const uint32_t fmtSize = 16;
    const uint32_t sr = static_cast<uint32_t>(sampleRate);

    QByteArray out;
    out.resize(static_cast<qsizetype>(44 + dataBytes));
    char* ptr = out.data();

    auto write4 = [&](const char* tag) {
        std::memcpy(ptr, tag, 4);
        ptr += 4;
    };
    auto writeU32 = [&](uint32_t v) {
        qToLittleEndian(v, ptr);
        ptr += 4;
    };
    auto writeU16 = [&](uint16_t v) {
        qToLittleEndian(v, ptr);
        ptr += 2;
    };

    write4("RIFF");
    writeU32(riffChunkSize);
    write4("WAVE");
    write4("fmt ");
    writeU32(fmtSize);
    writeU16(audioFormat);
    writeU16(numChannels);
    writeU32(sr);
    writeU32(byteRate);
    writeU16(blockAlign);
    writeU16(bitsPerSample);
    write4("data");
    writeU32(dataBytes);

    for (int16_t s : samples) {
        qToLittleEndian(s, ptr);
        ptr += 2;
    }
    return out;
}

} // namespace

QByteArray ToneSynthesizer::generateTone(BuiltInToneKind kind, double durationSec) {
    switch (kind) {
        case BuiltInToneKind::Siren10Kasim:
            return generateSiren10Kasim(durationSec);
        case BuiltInToneKind::TiTone:
            return generateTiTone(durationSec);
        case BuiltInToneKind::CeremonyBell:
            return generateCeremonyBell(durationSec);
        case BuiltInToneKind::None:
            break;
    }
    return generateTiTone(1.0);
}

QByteArray ToneSynthesizer::generateSiren10Kasim(double durationSec) {
    durationSec = std::clamp(durationSec, 0.5, 300.0);
    const size_t totalSamples = static_cast<size_t>(durationSec * kSampleRate);
    std::vector<int16_t> pcm(totalSamples, 0);

    double phase1 = 0.0;
    double phase2 = 0.0;
    const double twoPi = 2.0 * std::numbers::pi;

    for (size_t i = 0; i < totalSamples; ++i) {
        const double t = static_cast<double>(i) / kSampleRate;

        // Smooth rise in first 2.5s, cyclic modulation in middle, spin-down in last 2.5s
        double mod = 0.0;
        if (durationSec > 5.5 && t < 2.5) {
            mod = (t / 2.5);
        } else if (durationSec > 5.5 && t > durationSec - 2.5) {
            const double rem = (durationSec - t) / 2.5;
            mod = std::clamp(rem, 0.0, 1.0);
        } else {
            // Wailing siren cycle every 6 seconds between 0.35 and 1.0
            mod = 0.675 + 0.325 * std::sin(twoPi * (t / 6.0));
        }

        const double freq1 = 360.0 + 440.0 * mod;
        const double freq2 = freq1 * 1.24; // Minor-third dual-stator civil siren character

        phase1 += twoPi * freq1 / kSampleRate;
        phase2 += twoPi * freq2 / kSampleRate;
        if (phase1 > twoPi) phase1 -= twoPi;
        if (phase2 > twoPi) phase2 -= twoPi;

        double wave = 0.58 * std::sin(phase1)
                    + 0.27 * std::sin(phase2)
                    + 0.12 * std::sin(2.0 * phase1);

        // Envelope fade-in/out to avoid speaker pop
        double env = 1.0;
        if (t < 0.08) {
            env = t / 0.08;
        } else if (t > durationSec - 0.15) {
            env = std::max(0.0, (durationSec - t) / 0.15);
        }

        const double val = std::clamp(wave * env * 0.85, -1.0, 1.0);
        pcm[i] = static_cast<int16_t>(val * 32760.0);
    }

    return packMono16Wav(pcm, kSampleRate);
}

QByteArray ToneSynthesizer::generateTiTone(double durationSec) {
    durationSec = std::clamp(durationSec, 0.3, 30.0);
    const size_t totalSamples = static_cast<size_t>(durationSec * kSampleRate);
    std::vector<int16_t> pcm(totalSamples, 0);

    const double twoPi = 2.0 * std::numbers::pi;
    const double baseFreq = 880.0; // Concert A5 ceremonial bugle/ti tone

    for (size_t i = 0; i < totalSamples; ++i) {
        const double t = static_cast<double>(i) / kSampleRate;
        const double vibrato = 1.0 + 0.0025 * std::sin(twoPi * 5.2 * t);
        const double f = baseFreq * vibrato;

        double wave = 0.70 * std::sin(twoPi * f * t)
                    + 0.20 * std::sin(twoPi * 2.0 * f * t)
                    + 0.08 * std::sin(twoPi * 3.0 * f * t);

        double env = 1.0;
        if (t < 0.05) {
            env = t / 0.05;
        } else if (t > durationSec - 0.12) {
            env = std::max(0.0, (durationSec - t) / 0.12);
        }

        const double val = std::clamp(wave * env * 0.85, -1.0, 1.0);
        pcm[i] = static_cast<int16_t>(val * 32760.0);
    }

    return packMono16Wav(pcm, kSampleRate);
}

QByteArray ToneSynthesizer::generateCeremonyBell(double durationSec) {
    durationSec = std::clamp(durationSec, 0.5, 10.0);
    const size_t totalSamples = static_cast<size_t>(durationSec * kSampleRate);
    std::vector<int16_t> pcm(totalSamples, 0);

    const double twoPi = 2.0 * std::numbers::pi;
    const double split = durationSec * 0.45;

    for (size_t i = 0; i < totalSamples; ++i) {
        const double t = static_cast<double>(i) / kSampleRate;
        const bool secondNote = (t >= split);
        const double localT = secondNote ? (t - split) : t;
        const double f = secondNote ? 783.99 : 523.25; // C5 -> G5 chime

        const double decay = std::exp(-2.8 * localT);
        const double attack = std::min(1.0, localT / 0.015);
        const double wave = (0.72 * std::sin(twoPi * f * localT)
                           + 0.22 * std::sin(twoPi * 2.0 * f * localT)
                           + 0.06 * std::sin(twoPi * 3.0 * f * localT)) * attack * decay;

        const double val = std::clamp(wave * 0.85, -1.0, 1.0);
        pcm[i] = static_cast<int16_t>(val * 32760.0);
    }

    return packMono16Wav(pcm, kSampleRate);
}

bool ToneSynthesizer::writeWavToFile(const QByteArray& wavData, const QString& filePath) {
    QFile file(filePath);
    if (!file.open(QIODevice::WriteOnly | QIODevice::Truncate)) {
        return false;
    }
    const qint64 written = file.write(wavData);
    file.close();
    return written == wavData.size();
}

} // namespace OkulToren
