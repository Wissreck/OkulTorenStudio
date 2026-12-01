#include "tools/QrCodeEncoder.hpp"

#include <QFont>
#include <QPainter>
#include <algorithm>
#include <array>
#include <cstdint>

namespace OkulToren {

namespace {

// ISO/IEC 18004 ECC Level M parameters for Versions 1..10
struct VersionInfoM {
    int version;
    int totalCodewords;
    int eccPerBlock;
    int numBlocksG1;
    int dataPerBlockG1;
    int numBlocksG2;
    int dataPerBlockG2;
};

constexpr std::array<VersionInfoM, 10> kVersionsM = {{
    { 1,  26, 10, 1, 16, 0,  0},
    { 2,  44, 16, 1, 28, 0,  0},
    { 3,  70, 26, 1, 44, 0,  0},
    { 4, 100, 18, 2, 32, 0,  0},
    { 5, 134, 24, 2, 43, 0,  0},
    { 6, 172, 16, 4, 27, 0,  0},
    { 7, 196, 18, 4, 31, 0,  0},
    { 8, 242, 22, 2, 38, 2, 39},
    { 9, 292, 22, 3, 36, 2, 37},
    {10, 346, 26, 4, 43, 1, 44}
}};

// Alignment pattern center coordinates for Versions 1..10 (ISO/IEC 18004 Table E.1)
QVector<int> alignmentCenters(int version) {
    switch (version) {
        case 1:  return {};
        case 2:  return {6, 18};
        case 3:  return {6, 22};
        case 4:  return {6, 26};
        case 5:  return {6, 30};
        case 6:  return {6, 34};
        case 7:  return {6, 22, 38};
        case 8:  return {6, 24, 42};
        case 9:  return {6, 26, 46};
        case 10: return {6, 28, 50};
        default: return {};
    }
}

uint8_t gfMul(uint8_t a, uint8_t b) {
    uint8_t res = 0;
    for (int i = 0; i < 8; ++i) {
        if (b & 1) res ^= a;
        const bool hi = (a & 0x80) != 0;
        a <<= 1;
        if (hi) a ^= 0x1D; // x^8 + x^4 + x^3 + x^2 + 1 (0x11D)
        b >>= 1;
    }
    return res;
}

QVector<uint8_t> rsGeneratorPoly(int degree) {
    QVector<uint8_t> poly = {1};
    uint8_t root = 1;
    for (int i = 0; i < degree; ++i) {
        QVector<uint8_t> next(poly.size() + 1, 0);
        for (int j = 0; j < poly.size(); ++j) {
            next[j] ^= poly[j];
            next[j + 1] ^= gfMul(poly[j], root);
        }
        poly = next;
        root = gfMul(root, 2);
    }
    return poly;
}

QVector<uint8_t> rsComputeRemainder(const QVector<uint8_t>& data, int eccLen) {
    const QVector<uint8_t> gen = rsGeneratorPoly(eccLen);
    QVector<uint8_t> rem(eccLen, 0);
    for (uint8_t b : data) {
        const uint8_t factor = b ^ rem[0];
        for (int i = 0; i < eccLen - 1; ++i) {
            rem[i] = rem[i + 1];
        }
        rem[eccLen - 1] = 0;
        for (int i = 0; i < eccLen; ++i) {
            rem[i] ^= gfMul(gen[i + 1], factor);
        }
    }
    return rem;
}

void appendBits(QVector<bool>& bits, uint32_t value, int count) {
    for (int i = count - 1; i >= 0; --i) {
        bits.append(((value >> i) & 1u) != 0);
    }
}

uint32_t computeFormatBitsM(int maskPattern) {
    // ECC Level M = 00 in format info (L=01, M=00, Q=11, H=10)
    const uint32_t data = static_cast<uint32_t>((0b00 << 3) | (maskPattern & 0x7));
    uint32_t rem = data << 10;
    for (int i = 14; i >= 10; --i) {
        if ((rem >> i) & 1u) {
            rem ^= (0x537u << (i - 10));
        }
    }
    return ((data << 10) | rem) ^ 0x5412u;
}

uint32_t computeVersionBits(int version) {
    uint32_t rem = static_cast<uint32_t>(version) << 12;
    for (int i = 17; i >= 12; --i) {
        if ((rem >> i) & 1u) {
            rem ^= (0x1F25u << (i - 12));
        }
    }
    return (static_cast<uint32_t>(version) << 12) | rem;
}

bool maskCondition(int mask, int r, int c) {
    switch (mask) {
        case 0: return ((r + c) % 2) == 0;
        case 1: return (r % 2) == 0;
        case 2: return (c % 3) == 0;
        case 3: return ((r + c) % 3) == 0;
        case 4: return (((r / 2) + (c / 3)) % 2) == 0;
        case 5: return ((r * c) % 2 + (r * c) % 3) == 0;
        case 6: return (((r * c) % 2 + (r * c) % 3) % 2) == 0;
        case 7: return (((r + c) % 2 + (r * c) % 3) % 2) == 0;
        default: return false;
    }
}

int evaluatePenalty(const QVector<bool>& mod, int n) {
    int penalty = 0;
    auto at = [&](int r, int c) { return mod[r * n + c]; };

    // Rule 1: Runs of >=5 same-color modules in rows & cols
    for (int r = 0; r < n; ++r) {
        int run = 1;
        for (int c = 1; c < n; ++c) {
            if (at(r, c) == at(r, c - 1)) {
                ++run;
            } else {
                if (run >= 5) penalty += 3 + (run - 5);
                run = 1;
            }
        }
        if (run >= 5) penalty += 3 + (run - 5);
    }
    for (int c = 0; c < n; ++c) {
        int run = 1;
        for (int r = 1; r < n; ++r) {
            if (at(r, c) == at(r - 1, c)) {
                ++run;
            } else {
                if (run >= 5) penalty += 3 + (run - 5);
                run = 1;
            }
        }
        if (run >= 5) penalty += 3 + (run - 5);
    }

    // Rule 2: 2x2 blocks of same color
    for (int r = 0; r < n - 1; ++r) {
        for (int c = 0; c < n - 1; ++c) {
            const bool v = at(r, c);
            if (at(r, c + 1) == v && at(r + 1, c) == v && at(r + 1, c + 1) == v) {
                penalty += 3;
            }
        }
    }

    // Rule 4: Dark/light balance
    int dark = 0;
    for (bool v : mod) if (v) ++dark;
    const int pct = (dark * 100) / (n * n);
    penalty += (std::abs(pct - 50) / 5) * 10;
    return penalty;
}

} // namespace

QrMatrix QrCodeEncoder::encodeText(const QString& text) {
    QrMatrix out;
    const QByteArray payload = text.toUtf8();
    if (payload.isEmpty()) return out;

    // Pick smallest Version (1..10) that fits Byte-mode payload at ECC-M
    const VersionInfoM* chosen = nullptr;
    for (const auto& v : kVersionsM) {
        const int dataCodewords = v.numBlocksG1 * v.dataPerBlockG1 + v.numBlocksG2 * v.dataPerBlockG2;
        const int charCountBits = (v.version <= 9) ? 8 : 16;
        const int neededBits = 4 + charCountBits + payload.size() * 8;
        if (neededBits <= dataCodewords * 8) {
            chosen = &v;
            break;
        }
    }
    if (!chosen) return out; // Payload exceeds Version 10 capacity (~213 bytes)

    const int ver = chosen->version;
    const int n = 17 + 4 * ver;
    const int totalDataBytes = chosen->numBlocksG1 * chosen->dataPerBlockG1 + chosen->numBlocksG2 * chosen->dataPerBlockG2;

    // 1. Build data bit stream (Byte mode = 0100)
    QVector<bool> bits;
    bits.reserve(totalDataBytes * 8);
    appendBits(bits, 0b0100, 4);
    appendBits(bits, static_cast<uint32_t>(payload.size()), (ver <= 9) ? 8 : 16);
    for (unsigned char b : payload) {
        appendBits(bits, b, 8);
    }

    // Terminator (up to 4 zero bits)
    const int capacityBits = totalDataBytes * 8;
    const int termBits = std::min(4, capacityBits - static_cast<int>(bits.size()));
    appendBits(bits, 0, termBits);
    while ((bits.size() % 8) != 0) bits.append(false);

    // Convert bits to data bytes and pad with 0xEC / 0x11
    QVector<uint8_t> dataBytes;
    dataBytes.reserve(totalDataBytes);
    for (int i = 0; i < bits.size(); i += 8) {
        uint8_t b = 0;
        for (int j = 0; j < 8; ++j) {
            b = static_cast<uint8_t>((b << 1) | (bits[i + j] ? 1 : 0));
        }
        dataBytes.append(b);
    }
    uint8_t padByte = 0xEC;
    while (dataBytes.size() < totalDataBytes) {
        dataBytes.append(padByte);
        padByte = (padByte == 0xEC) ? 0x11 : 0xEC;
    }

    // 2. Split into blocks, compute RS ECC, and interleave
    QVector<QVector<uint8_t>> dataBlocks;
    QVector<QVector<uint8_t>> eccBlocks;
    int offset = 0;
    auto pushBlock = [&](int len) {
        QVector<uint8_t> blk;
        blk.reserve(len);
        for (int i = 0; i < len; ++i) blk.append(dataBytes[offset++]);
        dataBlocks.append(blk);
        eccBlocks.append(rsComputeRemainder(blk, chosen->eccPerBlock));
    };
    for (int i = 0; i < chosen->numBlocksG1; ++i) pushBlock(chosen->dataPerBlockG1);
    for (int i = 0; i < chosen->numBlocksG2; ++i) pushBlock(chosen->dataPerBlockG2);

    QVector<uint8_t> interleaved;
    interleaved.reserve(chosen->totalCodewords);
    const int maxDataLen = std::max(chosen->dataPerBlockG1, chosen->dataPerBlockG2);
    for (int i = 0; i < maxDataLen; ++i) {
        for (const auto& blk : dataBlocks) {
            if (i < blk.size()) interleaved.append(blk[i]);
        }
    }
    for (int i = 0; i < chosen->eccPerBlock; ++i) {
        for (const auto& blk : eccBlocks) {
            interleaved.append(blk[i]);
        }
    }

    // 3. Place function patterns & mark reserved modules
    QVector<bool> base(n * n, false);
    QVector<bool> isFunc(n * n, false);
    auto setFunc = [&](int r, int c, bool dark) {
        if (r < 0 || c < 0 || r >= n || c >= n) return;
        base[r * n + c] = dark;
        isFunc[r * n + c] = true;
    };

    auto drawFinder = [&](int topR, int leftC) {
        for (int dr = -1; dr <= 7; ++dr) {
            for (int dc = -1; dc <= 7; ++dc) {
                const int r = topR + dr;
                const int c = leftC + dc;
                if (r < 0 || c < 0 || r >= n || c >= n) continue;
                const bool inBox = (dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6);
                const bool border = (dr == 0 || dr == 6 || dc == 0 || dc == 6);
                const bool inner = (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4);
                setFunc(r, c, inBox && (border || inner));
            }
        }
    };
    drawFinder(0, 0);
    drawFinder(0, n - 7);
    drawFinder(n - 7, 0);

    // Timing patterns
    for (int i = 8; i < n - 8; ++i) {
        setFunc(6, i, (i % 2) == 0);
        setFunc(i, 6, (i % 2) == 0);
    }

    // Alignment patterns
    const QVector<int> centers = alignmentCenters(ver);
    for (int cr : centers) {
        for (int cc : centers) {
            if ((cr == 6 && cc == 6) || (cr == 6 && cc == n - 7) || (cr == n - 7 && cc == 6)) continue;
            for (int dr = -2; dr <= 2; ++dr) {
                for (int dc = -2; dc <= 2; ++dc) {
                    const int dist = std::max(std::abs(dr), std::abs(dc));
                    setFunc(cr + dr, cc + dc, dist != 1);
                }
            }
        }
    }

    // Reserve Format Info areas + Dark Module
    for (int i = 0; i <= 8; ++i) {
        if (!isFunc[8 * n + i]) setFunc(8, i, false);
        if (!isFunc[i * n + 8]) setFunc(i, 8, false);
    }
    for (int i = n - 8; i < n; ++i) {
        setFunc(8, i, false);
        setFunc(i, 8, false);
    }
    setFunc(4 * ver + 9, 8, true); // Dark module

    // Version Info blocks for Version >= 7
    if (ver >= 7) {
        const uint32_t vBits = computeVersionBits(ver);
        for (int i = 0; i < 18; ++i) {
            const bool dark = ((vBits >> i) & 1u) != 0;
            const int a = n - 11 + (i % 3);
            const int b = i / 3;
            setFunc(a, b, dark);
            setFunc(b, a, dark);
        }
    }

    // 4. Zig-zag data bit placement
    int bitIdx = 0;
    const int totalBits = interleaved.size() * 8;
    bool upward = true;
    for (int right = n - 1; right >= 1; right -= 2) {
        if (right == 6) right = 5; // Skip vertical timing column
        for (int vert = 0; vert < n; ++vert) {
            const int r = upward ? (n - 1 - vert) : vert;
            for (int j = 0; j < 2; ++j) {
                const int c = right - j;
                if (isFunc[r * n + c]) continue;
                bool dark = false;
                if (bitIdx < totalBits) {
                    const uint8_t byteVal = interleaved[bitIdx / 8];
                    dark = ((byteVal >> (7 - (bitIdx % 8))) & 1u) != 0;
                    ++bitIdx;
                }
                base[r * n + c] = dark;
            }
        }
        upward = !upward;
    }

    // 5. Evaluate all 8 masks and pick lowest penalty
    auto writeFormat = [&](QVector<bool>& mod, int mask) {
        const uint32_t fBits = computeFormatBitsM(mask);
        // Copy 1: around top-left finder
        for (int i = 0; i <= 5; ++i) mod[8 * n + i] = ((fBits >> (14 - i)) & 1u) != 0;
        mod[8 * n + 7] = ((fBits >> 8) & 1u) != 0;
        mod[8 * n + 8] = ((fBits >> 7) & 1u) != 0;
        mod[7 * n + 8] = ((fBits >> 6) & 1u) != 0;
        for (int i = 9; i < 15; ++i) mod[(14 - i) * n + 8] = ((fBits >> (14 - i)) & 1u) != 0;

        // Copy 2: bottom-left and top-right
        for (int i = 0; i < 7; ++i) mod[(n - 1 - i) * n + 8] = ((fBits >> (14 - i)) & 1u) != 0;
        for (int i = 0; i < 8; ++i) mod[8 * n + (n - 8 + i)] = ((fBits >> (7 - i)) & 1u) != 0;
    };

    int bestPenalty = 1000000000;
    QVector<bool> bestMod;
    for (int mask = 0; mask < 8; ++mask) {
        QVector<bool> cand = base;
        for (int r = 0; r < n; ++r) {
            for (int c = 0; c < n; ++c) {
                if (!isFunc[r * n + c] && maskCondition(mask, r, c)) {
                    cand[r * n + c] = !cand[r * n + c];
                }
            }
        }
        writeFormat(cand, mask);
        const int pen = evaluatePenalty(cand, n);
        if (pen < bestPenalty) {
            bestPenalty = pen;
            bestMod = std::move(cand);
        }
    }

    out.size = n;
    out.version = ver;
    out.modules = std::move(bestMod);
    return out;
}

QImage QrCodeEncoder::renderToImage(
    const QrMatrix& qr,
    int pixelSize,
    int quietZoneModules,
    const QColor& fgColor,
    const QColor& bgColor,
    const QString& caption) {
    if (!qr.isValid()) return QImage();

    const int qz = std::max(2, quietZoneModules);
    const int totalMods = qr.size + qz * 2;
    const int extraCaptionH = caption.trimmed().isEmpty() ? 0 : std::max(38, pixelSize / 8);

    QImage img(pixelSize, pixelSize + extraCaptionH, QImage::Format_ARGB32);
    img.fill(bgColor);

    QPainter p(&img);
    p.setPen(Qt::NoPen);
    p.setBrush(fgColor);

    const double cell = double(pixelSize) / totalMods;
    for (int r = 0; r < qr.size; ++r) {
        for (int c = 0; c < qr.size; ++c) {
            if (qr.at(r, c)) {
                const QRectF rect((c + qz) * cell, (r + qz) * cell, cell + 0.35, cell + 0.35);
                p.drawRect(rect);
            }
        }
    }

    if (extraCaptionH > 0) {
        QFont f(QStringLiteral("DejaVu Sans"));
        f.setPixelSize(std::max(14, extraCaptionH / 2));
        f.setBold(true);
        p.setFont(f);
        p.setPen(fgColor);
        p.drawText(QRectF(12, pixelSize - 4, pixelSize - 24, extraCaptionH),
                   Qt::AlignCenter | Qt::TextWordWrap, caption.trimmed());
    }
    p.end();
    return img;
}

QByteArray QrCodeEncoder::renderToSvg(
    const QrMatrix& qr,
    int quietZoneModules,
    const QColor& fgColor,
    const QColor& bgColor) {
    if (!qr.isValid()) return QByteArray();
    const int qz = std::max(2, quietZoneModules);
    const int total = qr.size + qz * 2;

    QString svg;
    svg += QStringLiteral("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
    svg += QStringLiteral("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 %1 %1\" shape-rendering=\"crispEdges\">\n").arg(total);
    svg += QStringLiteral("  <rect width=\"100%\" height=\"100%\" fill=\"%1\"/>\n").arg(bgColor.name());
    svg += QStringLiteral("  <path fill=\"%1\" d=\"").arg(fgColor.name());
    for (int r = 0; r < qr.size; ++r) {
        for (int c = 0; c < qr.size; ++c) {
            if (qr.at(r, c)) {
                svg += QStringLiteral("M%1,%2h1v1h-1z").arg(c + qz).arg(r + qz);
            }
        }
    }
    svg += QStringLiteral("\"/>\n</svg>\n");
    return svg.toUtf8();
}

} // namespace OkulToren
