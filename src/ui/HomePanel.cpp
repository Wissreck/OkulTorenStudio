#include "ui/HomePanel.hpp"
#include "ui/UiAnimations.hpp"

#include <QFileInfo>
#include <QFrame>
#include <QGridLayout>
#include <QHBoxLayout>
#include <QPixmap>
#include <QPushButton>
#include <QScrollArea>
#include <QTimer>
#include <QVBoxLayout>

namespace OkulToren {

namespace {

HoverCardFrame* makeActionCard(
    const QString& badgeText,
    const QString& badgeColor,
    const QString& title,
    const QString& description,
    const QString& buttonText,
    QWidget* parent,
    const std::function<void()>& onClicked) {
    auto* card = new HoverCardFrame(parent);
    card->setMinimumHeight(144);

    auto* lay = new QVBoxLayout(card);
    lay->setContentsMargins(16, 14, 16, 14);
    lay->setSpacing(8);

    auto* hdr = new QHBoxLayout();
    hdr->setSpacing(10);

    auto* badge = new QLabel(badgeText, card);
    badge->setAlignment(Qt::AlignCenter);
    badge->setFixedSize(42, 28);
    badge->setStyleSheet(QStringLiteral(
        "background-color: %1; color: #FFFFFF; font-size: 11px; "
        "font-weight: 700; border-radius: 6px;")
                             .arg(badgeColor));

    auto* lblTitle = new QLabel(title, card);
    lblTitle->setStyleSheet(QStringLiteral("font-size: 15px; font-weight: 700;"));

    hdr->addWidget(badge);
    hdr->addWidget(lblTitle, 1);
    lay->addLayout(hdr);

    auto* lblDesc = new QLabel(description, card);
    lblDesc->setProperty("muted", true);
    lblDesc->setWordWrap(true);
    lay->addWidget(lblDesc, 1);

    auto* btnRow = new QHBoxLayout();
    auto* btn = new QPushButton(buttonText, card);
    btn->setProperty("variant", QStringLiteral("primary"));
    QObject::connect(btn, &QPushButton::clicked, card, [onClicked]() { onClicked(); });
    btnRow->addStretch(1);
    btnRow->addWidget(btn);
    lay->addLayout(btnRow);

    return card;
}

} // namespace

HomePanel::HomePanel(QWidget* parent)
    : QWidget(parent) {
    auto* outer = new QVBoxLayout(this);
    outer->setContentsMargins(0, 0, 0, 0);

    auto* scroll = new QScrollArea(this);
    scroll->setWidgetResizable(true);
    scroll->setFrameShape(QFrame::NoFrame);
    outer->addWidget(scroll);

    auto* page = new QWidget(scroll);
    auto* centerWrap = new QHBoxLayout(page);
    centerWrap->setContentsMargins(24, 20, 24, 24);
    centerWrap->addStretch(1);

    auto* col = new QWidget(page);
    col->setMinimumWidth(900);
    col->setMaximumWidth(1120);
    auto* colLay = new QVBoxLayout(col);
    colLay->setContentsMargins(0, 0, 0, 0);
    colLay->setSpacing(16);

    // =========================================================================
    // 1. HERO KARTI (LOGO + HIZLI DOSYA AÇ)
    // =========================================================================
    auto* heroCard = new QFrame(col);
    heroCard->setProperty("card", true);
    auto* heroLay = new QHBoxLayout(heroCard);
    heroLay->setContentsMargins(22, 18, 22, 18);
    heroLay->setSpacing(16);

    auto* logoLbl = new QLabel(heroCard);
    logoLbl->setFixedSize(64, 64);
    QPixmap logoPix(QStringLiteral(":/icons/app_icon.png"));
    if (!logoPix.isNull()) {
        logoLbl->setPixmap(logoPix.scaled(64, 64, Qt::KeepAspectRatio, Qt::SmoothTransformation));
    }

    auto* heroTextV = new QVBoxLayout();
    heroTextV->setSpacing(3);
    auto* titleLbl = new QLabel(QStringLiteral("OkulTorenStudio"), heroCard);
    titleLbl->setStyleSheet(QStringLiteral("font-size: 22px; font-weight: 800;"));
    auto* subLbl = new QLabel(
        QStringLiteral("Sunum, afiş, fotoğraf düzenleme, zil planı, sınıf programı ve dilekçe stüdyosu"), heroCard);
    subLbl->setProperty("muted", true);
    subLbl->setWordWrap(true);
    heroTextV->addWidget(titleLbl);
    heroTextV->addWidget(subLbl);

    auto* btnOpenFile = new QPushButton(QStringLiteral("Dosya Aç..."), heroCard);
    btnOpenFile->setProperty("variant", QStringLiteral("primary"));
    btnOpenFile->setToolTip(QStringLiteral("PPTX, PPT, ODP, PDF, SVG veya görsel aç"));
    btnOpenFile->setMinimumHeight(38);
    btnOpenFile->setMinimumWidth(135);

    auto* btnOpenProj = new QPushButton(QStringLiteral("Proje Aç (.toren)"), heroCard);
    btnOpenProj->setMinimumHeight(38);
    btnOpenProj->setMinimumWidth(140);

    heroLay->addWidget(logoLbl);
    heroLay->addLayout(heroTextV, 1);
    heroLay->addWidget(btnOpenFile);
    heroLay->addWidget(btnOpenProj);
    colLay->addWidget(heroCard);

    // =========================================================================
    // 2. TASARIM VE MEDYA (3 KART)
    // =========================================================================
    auto* lblDesign = new QLabel(QStringLiteral("TASARIM VE MEDYA"), col);
    lblDesign->setProperty("sectionTitle", true);
    colLay->addWidget(lblDesign);

    auto* designGrid = new QGridLayout();
    designGrid->setSpacing(12);

    QList<QWidget*> animCards;
    auto addCard = [&](QGridLayout* g, int row, int cIdx, HoverCardFrame* card) {
        g->addWidget(card, row, cIdx);
        animCards.append(card);
    };

    addCard(designGrid, 0, 0, makeActionCard(
        QStringLiteral("16:9"), QStringLiteral("#2563EB"),
        QStringLiteral("Yeni Sunum / Tasarım"),
        QStringLiteral("PowerPoint (PPTX), PDF ve görsel destekli slaytlar oluşturun ve çift ekranda sunun."),
        QStringLiteral("Oluştur"), col,
        [this]() { emit newPresentationRequested(); }));

    addCard(designGrid, 0, 1, makeActionCard(
        QStringLiteral("A4"), QStringLiteral("#7C3AED"),
        QStringLiteral("A4 Afiş / Belge"),
        QStringLiteral("Duyuru, pano ve baskıya hazır yüksek çözünürlüklü A4 afişler tasarlayın."),
        QStringLiteral("Oluştur"), col,
        [this]() { emit newPosterA4Requested(); }));

    addCard(designGrid, 1, 0, makeActionCard(
        QStringLiteral("FOTO"), QStringLiteral("#0284C7"),
        QStringLiteral("Fotoğraf Editörü"),
        QStringLiteral("Kırpma, döndürme, ışık/filtre ayarı ve tek tıkla şeffaf arka plan silme."),
        QStringLiteral("Aç"), col,
        [this]() { emit newPhotoEditorRequested(); }));

    addCard(designGrid, 1, 1, makeActionCard(
        QStringLiteral("MP4"), QStringLiteral("#E11D48"),
        QStringLiteral("Video / Ses İndirici"),
        QStringLiteral("Video bağlantısını yapıştırın; 1080p'ye kadar MP4 veya MP3/M4A/WAV indirin."),
        QStringLiteral("İndir"), col,
        [this]() { emit newMediaDownloaderRequested(); }));

    colLay->addLayout(designGrid);

    // =========================================================================
    // 3. OKUL YÖNETİMİ VE PLANLAMA (5 KART)
    // =========================================================================
    auto* lblSchool = new QLabel(QStringLiteral("OKUL YÖNETİMİ VE PLANLAMA"), col);
    lblSchool->setProperty("sectionTitle", true);
    colLay->addWidget(lblSchool);

    auto* schoolGrid = new QGridLayout();
    schoolGrid->setSpacing(12);

    addCard(schoolGrid, 0, 0, makeActionCard(
        QStringLiteral("ZİL"), QStringLiteral("#D97706"),
        QStringLiteral("Ders ve Zil Planı"),
        QStringLiteral("7, 8, 10+ derslik manuel zil saatleri, arka planda sistem tepsisi desteği ve ses oynatıcı."),
        QStringLiteral("Planla"), col,
        [this]() { emit newBellScheduleRequested(); }));

    addCard(schoolGrid, 0, 1, makeActionCard(
        QStringLiteral("PROG"), QStringLiteral("#059669"),
        QStringLiteral("Sınıf Ders Programı"),
        QStringLiteral("Öğretmen kısıtları ve blok derslerle çakışmasız otomatik ders dağıtım algoritması."),
        QStringLiteral("Hazırla"), col,
        [this]() { emit newTimetableRequested(); }));

    addCard(schoolGrid, 0, 2, makeActionCard(
        QStringLiteral("DİL"), QStringLiteral("#DC2626"),
        QStringLiteral("Dilekçe Taslağı"),
        QStringLiteral("İsimli dilekçe taslakları kaydedin, alanları doldurup resmi A4 PDF alın veya yazdırın."),
        QStringLiteral("Hazırla"), col,
        [this]() { emit newPetitionRequested(); }));

    addCard(schoolGrid, 1, 0, makeActionCard(
        QStringLiteral("SNV"), QStringLiteral("#0891B2"),
        QStringLiteral("Kelebek Sınav Planı"),
        QStringLiteral("Ortak sınavlarda aynı sınıfları yan yana getirmeden salon oturma planı ve kapı listesi."),
        QStringLiteral("Dağıt"), col,
        [this]() { emit newExamSeatingRequested(); }));

    addCard(schoolGrid, 1, 1, makeActionCard(
        QStringLiteral("NBT"), QStringLiteral("#4F46E5"),
        QStringLiteral("Nöbet Çizelgesi"),
        QStringLiteral("Kat/bahçe nöbet yerleri ve kapalı gün kısıtlarıyla adaletli haftalık nöbet dağıtımı."),
        QStringLiteral("Dağıt"), col,
        [this]() { emit newDutyRosterRequested(); }));

    addCard(schoolGrid, 1, 2, makeActionCard(
        QStringLiteral("QR"), QStringLiteral("#0F766E"),
        QStringLiteral("QR Kod Oluşturucu"),
        QStringLiteral("Web bağlantısı, okul Wi-Fi veya duyurular için anında PNG/SVG QR kod üretin."),
        QStringLiteral("Oluştur"), col,
        [this]() { emit newQrCodeRequested(); }));

    colLay->addLayout(schoolGrid);

    QTimer::singleShot(30, this, [animCards]() {
        UiAnimations::staggerFadeIn(animCards, 30, 180);
    });

    // =========================================================================
    // 3. SON AÇILAN DOSYALAR KARTI
    // =========================================================================
    auto* recentCard = new QFrame(col);
    recentCard->setProperty("card", true);
    auto* recLay = new QVBoxLayout(recentCard);
    recLay->setContentsMargins(16, 12, 16, 14);
    recLay->setSpacing(8);

    auto* recHdr = new QHBoxLayout();
    auto* lblRecent = new QLabel(QStringLiteral("SON AÇILAN DOSYALAR"), recentCard);
    lblRecent->setProperty("sectionTitle", true);
    auto* btnClearRecent = new QPushButton(QStringLiteral("Listeyi Temizle"), recentCard);
    btnClearRecent->setProperty("variant", QStringLiteral("ghost"));
    recHdr->addWidget(lblRecent);
    recHdr->addStretch(1);
    recHdr->addWidget(btnClearRecent);
    recLay->addLayout(recHdr);

    m_recentEmptyLabel = new QLabel(
        QStringLiteral("Henüz açılmış dosya yok. Yukarıdaki 'Dosya Aç' butonundan PPTX, PDF, SVG veya görsel açabilirsiniz."),
        recentCard);
    m_recentEmptyLabel->setProperty("muted", true);
    recLay->addWidget(m_recentEmptyLabel);

    m_recentList = new QListWidget(recentCard);
    m_recentList->setMaximumHeight(165);
    m_recentList->setVisible(false);
    recLay->addWidget(m_recentList);

    colLay->addWidget(recentCard);
    colLay->addStretch(1);

    centerWrap->addWidget(col, 1);
    centerWrap->addStretch(1);
    scroll->setWidget(page);

    // Bağlantılar
    connect(btnOpenFile, &QPushButton::clicked, this, &HomePanel::openExternalFileRequested);
    connect(btnOpenProj, &QPushButton::clicked, this, &HomePanel::openProjectRequested);
    connect(btnClearRecent, &QPushButton::clicked, this, &HomePanel::clearRecentFilesRequested);
    connect(m_recentList, &QListWidget::itemActivated, this, [this](QListWidgetItem* item) {
        if (!item) return;
        const QString path = item->data(Qt::UserRole).toString();
        if (!path.isEmpty()) emit openRecentFileRequested(path);
    });
    connect(m_recentList, &QListWidget::itemClicked, this, [this](QListWidgetItem* item) {
        if (!item) return;
        const QString path = item->data(Qt::UserRole).toString();
        if (!path.isEmpty()) emit openRecentFileRequested(path);
    });
}

void HomePanel::setRecentFiles(const QStringList& paths) {
    m_recentList->clear();
    for (const QString& p : paths) {
        const QFileInfo fi(p);
        auto* item = new QListWidgetItem(
            QStringLiteral("%1   —   %2").arg(fi.fileName(), fi.absolutePath()),
            m_recentList);
        item->setData(Qt::UserRole, p);
    }
    const bool hasItems = !paths.isEmpty();
    m_recentEmptyLabel->setVisible(!hasItems);
    m_recentList->setVisible(hasItems);
}

} // namespace OkulToren
