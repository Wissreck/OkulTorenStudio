<p align="center">
  <img src="assets/github_banner.png" alt="OkulTorenStudio Banner" width="100%" />
</p>

<h1 align="center">OkulTorenStudio (.NET 8 / C# / Avalonia UI)</h1>

<p align="center">
  <b>Okullar için modern, hepsi-bir-arada sunum, afiş, fotoğraf, video indirici, zil planı, ders programı, dilekçe, kelebek sınav, nöbet ve QR kod stüdyosu.</b><br/>
  <i>Modern cross-platform (.NET 8 + Avalonia UI 11 + SkiaSharp) desktop studio for schools — Windows x64 Portable & Linux/Pardus.</i>
</p>

<p align="center">
  <img src="assets/screenshots/00_ana_menu.png" alt="OkulTorenStudio Ana Menü" width="90%" />
</p>

## Özellikler / Features

- **Sunum ve A4 Afiş Stüdyosu (`SlideEditorView`):** Sadeleştirilmiş Pro arayüz, otomatik tuval sığdırma, PowerPoint (`.pptx`) içe/dışa aktarma, PNG & çok sayfalı PDF dışa aktarma, hazır slayt düzenleri, sürükle-bırak tuval, sağ tık menüleri, konuşmacı notları ve tam ekran sunum (`F5`).
- **Anlık Kaydetme ve Otomatik Kurtarma:** Atomik `.toren` proje kaydı (`Ctrl+S`), `Farklı Kaydet` (`Ctrl+Shift+S`), kaydedilmemiş değişiklik (`*`) uyarısı ve 60 saniyede bir otomatik kurtarma yedeği.
- **Fotoğraf Editörü (`PhotoEditorView`):** Parlaklık, kontrast, doygunluk, sıcaklık, siyah-beyaz/sepya, döndürme, çevirme ve tek tıkla şeffaf arka plan silme (`SkiaSharp`).
- **Video ve Ses İndirici (`MediaDownloaderView`):** 1080p Full HD'ye kadar MP4/WEBM ve MP3/M4A/WAV indirme. Windows Portable paketinde `yt-dlp`, `Deno` (JS motoru) ve `FFmpeg` dahili gelir.
- **Ders ve Zil Planı (`BellScheduleView`):** 7, 8, 10 veya daha fazla derslik manuel zil saatleri, haftalık gün seçimi, MP3/WAV zil dosyaları ve arka planda sistem tepsisi (System Tray) desteği.
- **Sınıf Ders Programı Dağıtıcı (`TimetableView`):** Ders programı özeti PDF/Excel/CSV dosyalarından sınıflar (Hazırlık dahil), sınıf öğretmenleri, branşlı öğretmenler ve haftalık ders dağılımını tek tıkla tam içe aktarma, Toplu Şube Oluşturucu, öğretmen kapalı saatleri ve blok derslerle çakışmasız otomatik ders dağıtım algoritması ve A4 PDF/Word çıktısı.
- **Dilekçe Taslağı Stüdyosu (`PetitionView`):** `{{ALAN_ADI}}` yer tutuculu isimli dilekçe taslakları, canlı önizleme ve resmi A4 PDF/Word çıktısı.
- **MEB Kelebek Sınav Oturma Planı (`ExamSeatingView`):** Çoklu e-Okul PDF/Excel/CSV/TXT dosyalarından toplu öğrenci alma, aynı sınıf/şubeleri yan yana getirmeden ortak sınav salon dağıtımı ve A4 PDF/Word çıktısı.
- **Haftalık Öğretmen Nöbet Çizelgesi (`DutyRosterView`):** PDF/Excel/CSV ile toplu öğretmen alma, kapalı gün kısıtları ve nöbet yerlerine göre adaletli haftalık nöbet dağıtımı ve A4 PDF/Word çıktısı.
- **Çevrimdışı QR Kod Oluşturucu (`QrCodeView`):** Saf C# ISO/IEC 18004 motoru (URL, Okul Wi-Fi, Düz Metin), PNG/SVG dışa aktarma ve tek tıkla aktif tasarıma ekleme.
- **İlk Kurulum Sihirbazı, Ayarlar Merkezi & Tek Tıkla Güncelleme (`SettingsView`):** İlk açılışta kullanılan modülleri seçtiren 3 adımlı kurulum sihirbazı; modül aç/kapat, okul profili/logo, USB yedekleme, medya aracı durumu, tanılama araçları ve GitHub Releases üzerinden hafif paketle uygulama içi tek tıkla güncelleme.
- **Modern ve Dokulu Temalar:** *Aydınlık Stüdyo*, *Gece Stüdyosu*, *Okyanus Arduvaz*, *Sıcak Kağıt* ile birlikte 5 dokulu gradient teması (*Indigo Hour*, *Kyoto Dusk*, *Aurora Field*, *Fuji Morning*, *Shrine Gate*).

> **Not:** Eski C++20 / Qt6 kod tabanı `v2.4.4` git etiketinde arşivli olarak korunmaktadır. `v2.5.0` itibarıyla proje tamamen **.NET 8 / C# / Avalonia UI 11** mimarisine geçirilmiştir.

## Geliştirme ve Derleme / Build from Source

Gereksinimler: **.NET 8 SDK**

```bash
dotnet restore OkulTorenStudio.sln
dotnet test OkulTorenStudio.sln -c Release
dotnet run --project src/OkulTorenStudio.App/OkulTorenStudio.App.csproj -c Release
```

### Portable Yayınlama (Windows / Linux)

```bash
# Windows x64 Self-Contained Portable
dotnet publish src/OkulTorenStudio.App/OkulTorenStudio.App.csproj -c Release -r win-x64 --self-contained true -o dist/win-x64

# Linux / Pardus x64 Self-Contained
dotnet publish src/OkulTorenStudio.App/OkulTorenStudio.App.csproj -c Release -r linux-x64 --self-contained true -o dist/linux-x64
```
