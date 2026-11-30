# OkulTorenStudio (C++20 / Qt6)

Okullarda düzenlenen bayrak törenleri, belirli gün ve haftalar (29 Ekim, 10 Kasım, 23 Nisan, 19 Mayıs, 18 Mart vb.), sunumlar ve afiş çalışmaları için geliştirilmiş hepsi-bir-arada **C++20 + Qt6** masaüstü stüdyosu.

## Hazır Çalıştırılabilir İndirme (Windows `.exe` ve Pardus / Linux)

Derleme yapmanıza gerek kalmadan doğrudan indirip çalıştırmak için:
1. Bu deponun **[Releases (Sürümler)](../../releases)** veya **[Actions](../../actions)** sekmesine gidin.
2. İşletim sisteminize uygun paketi indirin:
   - **Windows Bilgisayar / Akıllı Tahta:** `OkulTorenStudio-Windows-x64-Portable.zip` dosyasını indirip klasöre çıkartın ve `OkulTorenStudio.exe` dosyasına çift tıklayın (kurulum gerektirmez, tüm Qt6 kütüphaneleri içindedir).
   - **Pardus ETAP / Ubuntu / Debian Akıllı Tahta:** `OkulTorenStudio-Linux-Pardus-x64.tar.gz` paketini indirip çıkartın ve `./OkulTorenStudio` komutuyla başlatın.

## Başlıca Özellikler

1. **Tören Akışı, Saygı Duruşu & 09:05 Saat Kumandası**
   - Adım adım tören akışı planlama, her adıma özel sunucu anons/şiir metni (Prompter), alt bant duyuru ve slayt bağlantısı.
   - Offline (harici ses dosyasına ihtiyaç duymadan C++ ile sentezlenen) **10 Kasım Sireni**, **Saygı Duruşu Ti Borusu** ve **Tören Uyarı Zili**.
   - MP3 / WAV / OGG / FLAC İstiklal Marşı ve fon müziği kütüphanesi (otomatik ses kısma / *ducking* destekli).
   - **Gerçek Zamanlı Saat Tetikleyicisi:** Örn. `09:05:00` ayarlandığında saniyesi saniyesine otomatik Siren + Saygı Duruşu + İstiklal Marşı zincirini başlatır.

2. **Kısıtlamasız Sunum Stüdyosu (PPTX / PPT / ODP / PDF)**
   - C++ OpenXML (`libzip` + `pugixml`) + **LibreOffice Hibrit Köprüsü** sayesinde `.pptx`, `.ppt`, `.odp` ve `.pdf` sunumlarını düzenlenebilir katmanlarla açar ve `.pptx` veya yüksek çözünürlüklü `.pdf` olarak kaydeder.
   - PowerPoint özellikleri: Zengin metin kutuları, 19 vektörel şekil (Ay-Yıldız, tören çerçevesi, kurdele dahil), **düzenlenebilir tablolar**, **gruplama (`Ctrl+G`)**, görsel/SVG ekleme, slayt içi video/ses oynatma, slayt geçişleri, nesne animasyonları ve sınırsız Geri Al / Yinele (`Ctrl+Z` / `Ctrl+Y`).

3. **Çift Ekranlı Sunucu (Presenter) & Canlı Sunum (Presentation) Ekranları**
   - Projektör / Akıllı Tahtada tam ekran sunum oynatılırken öğretmen ekranında aktif slayt, sonraki slayt, süre sayacı, büyük fontlu **Konuşmacı Prompter** alanı ve anlık tören ses butonları yer alır.
   - Sunucu ekranından veya doğrudan akıllı tahta üzerinden canlı **Lazer İşaretçi**, **Kırmızı Kalem**, **Fosforlu Kalem**, **Siyah/Beyaz Ekran (`B`/`W`)** ve **Canlı Alt Bant Duyuru** kontrolü.
   - İkinci ekran takılı değilken **Tek Ekran Yan Yana Önizleme / Test Modu**.

4. **Kısıtlamasız Afiş Stüdyosu (PDF / SVG / PPTX / ODG / PNG / JPG / `.afis`)**
   - Belirli gün ve haftalara özel hazır çok katmanlı afiş şablonları.
   - Dışarıdan alınan PDF ve SVG afişlerdeki metin ve vektör öğelerini otomatik olarak ayrı düzenlenebilir katmanlara ayırır.
   - **Akıllı Metin Yama Aracı:** Mevcut PNG/JPG veya taranmış afişlerdeki eski yazının üzerini çevre dokusuyla kapatıp yeni düzenlenebilir metin kutusu açar.
   - **300 DPI Baskıya Hazır PDF**, yüksek çözünürlüklü **PNG/JPG**, **SVG** ve **PPTX** çıktı alma.

## Derleme ve Çalıştırma (Linux / Pardus / Ubuntu)

```bash
sudo apt-get install -y build-essential cmake ninja-build pkg-config \
    qt6-base-dev qt6-multimedia-dev qt6-svg-dev \
    libpoppler-qt6-dev libzip-dev libpugixml-dev libreoffice-impress libreoffice-draw

cmake -B build -G Ninja
cmake --build build -j$(nproc)

# Uygulamayı başlatma:
./build/OkulTorenStudio

# Otomatik testleri çalıştırma:
ctest --test-dir build --output-on-failure
```
