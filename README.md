<p align="center">
  <img src="assets/github_banner.png" alt="OkulTorenStudio Banner" width="100%" />
</p>

<h1 align="center">OkulTorenStudio</h1>

<p align="center">
  <strong>Okullar için hepsi-bir-arada modern C++20 / Qt6 tasarım, sunum, fotoğraf editörü, zil planlayıcı, otomatik sınıf ders dağıtım algoritması ve dilekçe stüdyosu.</strong>
</p>

<p align="center">
  <a href="https://github.com/Wissreck/OkulTorenStudio/releases/latest"><strong>Son Sürümü İndir (Windows &amp; Linux/Pardus)</strong></a>
  &nbsp;&bull;&nbsp;
  <a href="#ozellikler">Özellikler</a>
  &nbsp;&bull;&nbsp;
  <a href="#ekran-goruntuleri">Ekran Görüntüleri</a>
  &nbsp;&bull;&nbsp;
  <a href="#english-summary">English Summary</a>
</p>

---

## Hazır Kurulumsuz İndirme

Derleme yapmanıza gerek olmadan **[Releases (Sürümler)](https://github.com/Wissreck/OkulTorenStudio/releases/latest)** sayfasından doğrudan indirebilirsiniz:

- **Windows (x64 — Kurulumsuz Portable):** `OkulTorenStudio-Windows-x64-Portable.zip` dosyasını klasöre çıkartın ve `OkulTorenStudio.exe` dosyasına çift tıklayın *(tüm Qt6 ve MSVC çalışma zamanı DLL'leri pakete dahildir)*.
- **Pardus ETAP / Ubuntu / Linux (x64):** `OkulTorenStudio-Linux-Pardus-x64.tar.gz` paketini çıkartıp `./OkulTorenStudio` ile çalıştırın.

---

<a id="ozellikler"></a>
## Başlıca Özellikler

| Modül | Neler Yapabilirsiniz? |
| :--- | :--- |
| **Ana Menü & Çoklu Sekme** | Tarayıcı tarzı sekme yapısı, tek tıkla dosya açma (`PPTX / PDF / SVG / PNG`), son açılan dosyalar ve 4 modern tema (*Aydınlık Stüdyo*, *Gece Stüdyosu*, *Okyanus Slate*, *Sıcak Kağıt*). |
| **Tasarım ve Sunum Stüdyosu** | Canva tarzı araç şeridi, PPTX / PPT / ODP / PDF / SVG / PNG açma ve dışa aktarma, düzenlenebilir tablolar, şekiller, gruplama, medya, akıllı yazı sil/değiştir aracı ve çift ekranlı **F5 Sunum / Sunucu Modu**. |
| **Fotoğraf Editörü** | Kırpma, döndürme/çevirme, parlaklık/kontrast/doygunluk/sıcaklık/keskinlik/bulanıklık/vinyet ayarları, filtreler, tek tıkla şeffaf arka plan silme ve doğrudan aktif tasarıma ekleme. |
| **Ders ve Zil Planlayıcısı** | 7, 8, 10, 12+ derslik tamamen elle düzenlenebilir giriş/çıkış saatleri, her gün veya seçili günlerde otomatik zil çalma, içe aktarılan MP3/WAV zil ve saygı duruşu / marş oynatıcısı. |
| **Sınıf Ders Programı Algoritması** | CSP (MRV + Backtracking) ve Benzetilmiş Tavlama (*Simulated Annealing*) ile sıfır çakışmalı otomatik ders dağıtımı, öğretmen kapalı saat matrisi, blok ders kuralları (`2+2`, `2+2+1`), çakışma kontrollü elle takas ve toplu PDF / Yazdırma. |
| **Dilekçe Taslağı Stüdyosu** | İsim vererek tekrar kullanılabilir dilekçe taslakları kaydetme, `{{AD_SOYAD}}` gibi dinamik alanları otomatik forma çevirme, canlı resmi A4 önizleme, PDF kaydetme ve yazdırma. |

---

<a id="ekran-goruntuleri"></a>
## Ekran Görüntüleri

<p align="center">
  <img src="assets/screenshots/00_ana_menu.png" alt="Ana Menü" width="49%" />
  <img src="assets/screenshots/01_sade_tasarim_studyosu.png" alt="Tasarım Stüdyosu" width="49%" />
</p>
<p align="center">
  <img src="assets/screenshots/03_ders_ve_zil_planlayici.png" alt="Ders ve Zil Planlayıcı" width="49%" />
  <img src="assets/screenshots/04_sinif_ders_dagitim_algoritmasi.png" alt="Sınıf Ders Programı" width="49%" />
</p>

---

## Kaynaktan Derleme (Linux / Pardus / Ubuntu)

```bash
sudo apt-get install -y build-essential cmake ninja-build pkg-config \
    qt6-base-dev qt6-multimedia-dev qt6-svg-dev \
    libpoppler-qt6-dev libzip-dev libpugixml-dev libreoffice-impress libreoffice-draw

cmake -B build -G Ninja -DCMAKE_BUILD_TYPE=Release
cmake --build build -j$(nproc)
ctest --test-dir build --output-on-failure
./build/OkulTorenStudio
```

---

<a id="english-summary"></a>
## English Summary

**OkulTorenStudio** is a cross-platform **C++20 / Qt6** all-in-one desktop studio built for schools (Windows x64 Portable & Linux/Pardus). It combines:

- **Home Dashboard & Browser-Style Tabs** with 4 modern themes (*Clean Light*, *Dark Studio*, *Ocean Slate*, *Warm Paper*).
- **Design & Presentation Studio** supporting `.pptx`, `.ppt`, `.odp`, `.pdf`, `.svg`, and image import/export, vector shapes, tables, smart text patching, and dual-screen Presenter/Presentation mode (`F5`).
- **Compact Photo Editor** with crop, transform, color/filter adjustments, and one-click transparent background removal.
- **Manual School Bell Planner** supporting 7/8/10/12+ periods, weekday selection, and imported audio playback.
- **Automated School Timetable Solver** using CSP (MRV + Backtracking) and Simulated Annealing with teacher availability matrices, block lesson patterns, conflict-checked manual swapping, and batch A4 PDF/print export.
- **Named Petition Template Studio** with reusable templates, automatic `{{PLACEHOLDER}}` forms, live A4 preview, PDF export, and printing.
