<p align="center">
  <img src="assets/github_banner.png" alt="Okul Stüdyo Banner" width="100%" />
</p>

<h1 align="center">Okul Stüdyo</h1>

<p align="center">
  <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 8" />
  <img src="https://img.shields.io/badge/Avalonia%20UI-11-8B44AC?style=for-the-badge" alt="Avalonia UI 11" />
  <img src="https://img.shields.io/badge/Platform-Windows%20x64%20%7C%20Linux%20%2F%20Pardus-0F766E?style=for-the-badge" alt="Cross-Platform" />
  <a href="https://github.com/Wissreck/OkulTorenStudio/releases">
    <img src="https://img.shields.io/badge/Sürüm-GitHub%20Releases-2563EB?style=for-the-badge&logo=github&logoColor=white" alt="GitHub Releases" />
  </a>
</p>

<p align="center">
  <b>Okullar için modern, hepsi bir arada tören & sahne yönetimi, sunum, A4 afiş, fotoğraf editörü, medya indirici, zil planı, ders programı, dilekçe, kelebek sınav, nöbet ve QR kod stüdyosu.</b><br/>
  <i>Modern cross-platform (.NET 8 + Avalonia UI 11 + SkiaSharp) desktop studio for schools — Windows x64 Portable & Linux / Pardus.</i>
</p>

---

<p align="center">
  <img src="assets/screenshots/00_ana_menu.png" alt="Okul Stüdyo Ana Menü" width="92%" />
</p>

## Ekran Görüntüleri

<table>
  <tr>
    <td width="50%" align="center">
      <b>Tören ve Sahne Masası (Operatör Konsolu)</b><br/>
      <img src="assets/screenshots/01_toren_sahne.png" alt="Tören ve Sahne Masası" width="100%" /><br/>
      <sub>Çift ekran projeksiyon çıkışı, akış yönetimi, Saygı Duruşu & İstiklal Marşı otomasyonu ve çift kanallı ses mikseri</sub>
    </td>
    <td width="50%" align="center">
      <b>Sunum & A4 Afiş Stüdyosu (Aurora Field Teması)</b><br/>
      <img src="assets/screenshots/02_sunum_editoru.png" alt="Sunum ve A4 Afiş Stüdyosu" width="100%" /><br/>
      <sub>Resmî bayram ve tören şablonları, sürükle-bırak tuval, PowerPoint (.pptx) ve yüksek çözünürlüklü PDF/PNG çıktısı</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <b>Sınıf Ders Programı Dağıtıcı</b><br/>
      <img src="assets/screenshots/03_ders_programi.png" alt="Sınıf Ders Programı" width="100%" /><br/>
      <sub>Hibrit MEB ders dağıtım motoru, interaktif sürükle-bırak matris, öğretmen kısıtları, kilitli dersler ve PDF/Word çıktısı</sub>
    </td>
    <td width="50%" align="center">
      <b>MEB Kelebek Ortak Sınav Sistemi</b><br/>
      <img src="assets/screenshots/04_kelebek_sinav.png" alt="Kelebek Sınav Sistemi" width="100%" /><br/>
      <sub>e-Okul PDF/Excel listelerinden hızlı aktarım, aynı şubeleri ayırarak sıfır çakışmalı salon oturma planı ve yönlendirme listeleri</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <b>Haftalık Öğretmen Nöbet Çizelgesi</b><br/>
      <img src="assets/screenshots/05_nobet_cizelgesi.png" alt="Öğretmen Nöbet Çizelgesi" width="100%" /><br/>
      <sub>Kapalı gün ve muafiyet kurallarına göre adaletli nöbet dağıtımı, interaktif takas ve A4 PDF / Word (.docx) dışa aktarma</sub>
    </td>
    <td width="50%" align="center">
      <b>Resmî Yazı & Dilekçe Stüdyosu</b><br/>
      <img src="assets/screenshots/06_dilekce.png" alt="Dilekçe Taslağı Stüdyosu" width="100%" /><br/>
      <sub>Okul profiliyle otomatik dolan <code>{{ALAN_ADI}}</code> şablonları, canlı WYSIWYG A4 önizleme ve resmî PDF / Word üretimi</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <b>Ders ve Zil Planı</b><br/>
      <img src="assets/screenshots/07_zil_plani.png" alt="Ders ve Zil Planı" width="100%" /><br/>
      <sub>Günlük zaman çizelgesi, öğrenci/öğretmen/çıkış zilleri, haftaya özel profiller ve sistem tepsisi arka plan çalışması</sub>
    </td>
    <td width="50%" align="center">
      <b>Ayarlar Merkezi & Modül Yönetimi</b><br/>
      <img src="assets/screenshots/08_ayarlar.png" alt="Ayarlar Merkezi" width="100%" /><br/>
      <sub>Modül seçimi, okul profili & logo, taşınabilir USB modu, yedekleme ve GitHub Releases üzerinden tek tık güncelleme</sub>
    </td>
  </tr>
</table>

---

## Modüller ve Özellikler

### Konferans Salonu & Tasarım
- **Tören ve Sahne Masası (`CeremonyConsoleView`):** Çift ekran (operatör + canlı projeksiyon penceresi), sıralı tören akışı (`.torenpak` taşınabilir paket), gömülü slayt/video, alt yazı (KJ), konuşmacı prompter notları, karartma/beyazlatma, tek tuş **Saygı Duruşu + İstiklal Marşı** geçişi ve çift kanallı canlı ses mikseri (`LibVLCSharp`).
- **Sunum ve A4 Afiş Stüdyosu (`SlideEditorView`):** Resmî bayram ve kutlama hazır şablonları (29 Ekim, 10 Kasım, 23 Nisan, 19 Mayıs, Veli Toplantısı, Başarı Belgesi), otomatik tuval sığdırma, PowerPoint (`.pptx`) içe/dışa aktarma, PNG & çok sayfalı PDF dışa aktarma, konuşmacı notları ve tam ekran sunum (`F5`).
- **Anlık Kaydetme ve Otomatik Kurtarma:** Atomik `.toren` proje kaydı (`Ctrl+S`), `Farklı Kaydet` (`Ctrl+Shift+S`), kaydedilmemiş değişiklik (`*`) göstergesi ve yapılandırılabilir otomatik kurtarma yedeği.
- **Fotoğraf Editörü (`PhotoEditorView`):** Parlaklık, kontrast, doygunluk, sıcaklık, siyah-beyaz/sepya, kırpma, döndürme, çevirme ve tek tıkla arka plan kaldırma (`SkiaSharp`).
- **Video ve Ses İndirici (`MediaDownloaderView`):** 1080p Full HD'ye kadar MP4/WEBM ve MP3/M4A/WAV indirme, zaman aralığı kırpma desteği ve yerleşik `yt-dlp` / `FFmpeg` / `Deno` entegrasyonu.

### Okul İdaresi & Planlama
- **Ders ve Zil Planı (`BellScheduleView`):** Çoklu haftalık profil, öğretmen ön zili, özel anons zilleri, canlı saat iğnesi zaman çizelgesi, özelleştirilebilir zil sesleri (MP3/WAV) ve sistem tepsisinde (System Tray) sessiz çalışma.
- **Sınıf Ders Programı Dağıtıcı (`TimetableView`):** Ders programı özeti PDF/Excel/CSV/TXT dosyalarından sınıf (Hazırlık şubeleri dahil), sınıf öğretmeni, branş ve ders saatlerini toplu içe aktarma; kapalı saatler, boş gün tercihleri, blok dersler ve Salı rehberlik kuralıyla çakışmasız otomatik dağıtım ve A4 PDF / Word çıktısı.
- **MEB Kelebek Ortak Sınav Sistemi (`ExamSeatingView`):** e-Okul PDF/Excel/CSV/TXT öğrenci ve sınıf düzeni listelerinden toplu aktarım; düzensiz sütun/çiftli sıra/pasif koltuk desteğiyle yan yana ve ön-arka çakışmasız salon yerleştirme; öğretmen sınıf düzenleri PDF ve şube öğrenci yönlendirme listeleri PDF üretimi.
- **Haftalık Öğretmen Nöbet Çizelgesi (`DutyRosterView`):** PDF/Excel/CSV/TXT öğretmen içe aktarma, kapalı gün ve muafiyet kurallarına göre adaletli dağıtım, interaktif takas ve A4 PDF / Word (`.docx`) dışa aktarma.
- **Resmî Yazı & Dilekçe Stüdyosu (`PetitionView`):** Dahili 10+ MEB dilekçe/tutanak şablonu, tek geçişli `{{ALAN_ADI}}` yer tutucu doldurma, canlı A4 önizleme ve resmî antetli PDF / Word çıktısı.
- **Çevrimdışı QR Kod Oluşturucu (`QrCodeView`):** Saf C# ISO/IEC 18004 motoru (URL, Okul Wi-Fi, Düz Metin), orta logo yerleştirme, PNG / vektör SVG dışa aktarma ve tek tıkla aktif tasarıma ekleme.

### Özelleştirme, Temalar ve Altyapı
- **Modern ve Dokulu Temalar:** *Aydınlık Stüdyo*, *Gece Stüdyosu*, *Okyanus Arduvaz*, *Sıcak Kağıt* ile birlikte 5 dokulu gradient tema (*Indigo Hour*, *Kyoto Dusk*, *Aurora Field*, *Fuji Morning*, *Shrine Gate*).
- **İlk Kurulum Sihirbazı & Ayarlar Merkezi (`SettingsView`):** İhtiyaca göre modül aç/kapat, ön tanımlı modül profilleri, okul profili & logo yönetimi, taşınabilir (USB) veri modu, ZIP yedekleme/geri yükleme ve GitHub Releases üzerinden tek tık uygulama içi güncelleme.

---

## İndirme ve Kurulum / Download

Hazır kurulum ve taşınabilir (Portable) paketleri [GitHub Releases](https://github.com/Wissreck/OkulTorenStudio/releases) sayfasından indirebilirsiniz:

| Platform | Paket | Açıklama |
| --- | --- | --- |
| **Windows x64** | `OkulTorenStudio-Windows-x64-Portable.zip` | Kurulum gerektirmeyen tam taşınabilir paket |
| **Windows x64** | `OkulTorenStudio-Windows-x64-AppUpdate.zip` | Hafif uygulama güncelleme paketi |
| **Linux / Pardus x64** | `OkulTorenStudio-Linux-Pardus-x64.deb` | Debian / Pardus `.deb` sistem paketi |
| **Linux / Pardus x64** | `OkulTorenStudio-Linux-Pardus-x64.tar.gz` | Taşınabilir Linux arşivi |
| **Linux x64** | `OkulTorenStudio-Linux-x64.AppImage` | Evrensel AppImage paketi |

---

## Kaynaktan Derleme / Build from Source

Gereksinimler: **.NET 8 SDK**

```bash
dotnet restore OkulTorenStudio.sln
dotnet test OkulTorenStudio.sln -c Release
dotnet run --project src/OkulTorenStudio.App/OkulTorenStudio.App.csproj -c Release
```

### Portable Yayınlama (Windows / Linux)

```bash
# Windows x64 Self-Contained Portable
dotnet publish src/OkulTorenStudio.App/OkulTorenStudio.App.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=false -o dist/win-x64

# Linux / Pardus x64 Self-Contained
dotnet publish src/OkulTorenStudio.App/OkulTorenStudio.App.csproj -c Release -r linux-x64 --self-contained true -p:PublishReadyToRun=true -o dist/linux-x64
```

> **Not:** Eski C++20 / Qt6 kod tabanı `v2.4.4` git etiketinde arşivli olarak korunmaktadır. `v2.5.0` itibarıyla proje tamamen **.NET 8 / C# / Avalonia UI 11** mimarisine geçirilmiştir.
