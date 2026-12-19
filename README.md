<img src="Assets/Scrapbook-512.png" width="128" alt="Scrapbook icon">

# Scrapbook

**English** · [Türkçe](#türkçe)

Scrapbook is an infinite-canvas notebook for Windows. Pin notes, lists, photos, voice
recordings, links, files and drawings anywhere on a page, keep a daily diary, and get
reminders from the tray — all stored locally in a single folder you own.

![Scrapbook board](docs/en-board.png)

## Features

- **Infinite canvas:** notes, checklists, headings, photos (polaroid, tape, plain), voice notes, videos, files, link cards with previews, freehand drawing and arrows, areas that group cards.
- **Sections and pages** in a leather-cover sidebar; drag to reorder, move pages between sections.
- **Daily diary** with a calendar and a mood for every day.
- **Reminders** (once, daily, weekdays, weekly, monthly) that ring from the tray even when the window is closed.
- **Search** across everything (Ctrl+F), starred cards, recently changed, trash with restore.
- **Themes and backgrounds:** six notebook themes, solid papers, animated and textured backgrounds, lined/grid/dotted patterns.
- **Link preview panel** (Microsoft Edge WebView2) — it is fully shut down when you close it, so it uses no memory afterwards.
- Undo/redo per page, automatic daily backups, export a page as PNG.
- **Optional encryption** of the notebook and its media, and **encrypted backups** to a folder or Google Drive (see below).
- English and Turkish interface (Settings → Language).

![Look panel](docs/en-look.png)

## System requirements

- Windows 10 or 11, 64-bit
- .NET 10 Desktop Runtime (the installer downloads it from Microsoft if it is missing)
- Microsoft Edge WebView2 Runtime for link previews (already part of Windows 11 and up-to-date Windows 10)

Measured memory use (working set, Windows 10, sample notebook):

| State | RAM |
|---|---|
| Running in the tray (window closed) | ~15 MB |
| Window open, idle | ~160 MB |
| Busy (page with 400 cards) | ~250–300 MB |
| Link preview open | +~290 MB in WebView2 processes, released when the preview closes |

## Installation

1. Download `Scrapbook-0.0.5-Setup.exe` from the Releases page and run it. No administrator rights are needed; it installs to `%LOCALAPPDATA%\Programs\Creaps\Scrapbook` and adds a Start menu shortcut (and a desktop shortcut, unless you untick it).
2. The installer is not code-signed, so Windows SmartScreen may say *"Windows protected your PC"*. Click **More info → Run anyway**.
3. Uninstall from *Settings → Apps*. Your notebook is never deleted; settings and cache are removed only if you tick *Also delete my settings and data*.

## Updates

Scrapbook checks GitHub Releases for a new version once a day (you can turn this off in Settings, and *Check for updates* checks right away).
When a new version is out, a small notification shows what's new, with **Update**, **Later** and **Skip this version**.
**Update** downloads the new Setup, verifies its SHA-256, installs it and reopens Scrapbook; your notebook and settings stay as they are.
The check sends only the request itself (no IDs, no usage data).

<img src="docs/en-update.png" width="470" alt="Update notification">

## Where your data lives

| What | Where |
|---|---|
| Notebook (your document: `notebook.json`, `media`, daily `backups`) | `Documents\Scrapbook` |
| Settings (`settings.json`) | `%APPDATA%\Creaps\Scrapbook` |
| Cache and logs (WebView2, `logs\scrapbook.log`) | `%LOCALAPPDATA%\Creaps\Scrapbook` |

Coming from the older *Defter* app? On first start Scrapbook copies `Documents\Defter` to `Documents\Scrapbook` and `%APPDATA%\Defter` to `%APPDATA%\Creaps\Scrapbook`, converting file names and ids to the new ones. The old folders are left untouched.
"Start with Windows" adds `Creaps.Scrapbook` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`; turning it off (or uninstalling) removes it.

## Encryption and backups

Settings → *Encryption and backup*.

- **Encrypt notebook (optional):** the notebook and every photo, recording and file in it are encrypted on disk with
  AES-256-GCM. Your password goes through PBKDF2-SHA256 (600 000 iterations, random salt) and unlocks a random data key,
  so changing the password is instant. Scrapbook asks for the password when it starts; *Remember on this PC* keeps the
  key protected by Windows (DPAPI, your user account only).
- **Recovery code:** shown once when you turn encryption on. If you forget your password, it is the only way in —
  write it down. Turning encryption on or off converts the files one by one (encrypt, verify, replace); if it is
  interrupted, nothing is lost and it continues the next time.
- **Backups** are single `.scrapbook-backup` files, **always encrypted** (with the notebook password, or with a separate
  backup password when the notebook itself is not encrypted). Photos are scaled down to 2560 px; videos are left out
  unless you include them. Destinations: a folder of your choice and/or **Google Drive**. Automatic ("Regular", on by
  default): on open, on close and every 10 minutes (or 30 min / 1 hour), only when something changed. Kept: the last
  10, one per day for 14 days and one per week for 8 weeks. *Restore* saves a copy of the current notebook first.
- **Google Drive:** you sign in with Google in your browser. Scrapbook asks only for the `drive.file` permission, so it
  can see only the files it created itself (its "Creaps Scrapbook" folder), nothing else in your Drive. The sign-in is
  kept protected by Windows; *Disconnect* revokes it. Your backups are encrypted before they leave your PC.
- [Privacy policy](https://onuravci-github.github.io/privacy.html)

## Building from source

Requirements: .NET 10 SDK; for the installer, `creaps-pack.exe` from the [Creaps Installer](https://github.com/onuravci-github/CreapsInstaller) (`..\CreapsInstaller\Dist\creaps-pack.exe`, or set `CREAPS_PACK`).

- `Build.cmd` — double-click to build. Output: `App\Scrapbook.exe`, log: `build.log`. Works even while the app is running.
- `Package.cmd` — builds a release and creates `Dist\Scrapbook-0.0.5-Setup.exe` and its `.sha256` (log: `package.log`). The installer settings are in `Installer\manifest.json`.

Or from a terminal: `dotnet publish Scrapbook.csproj -c Release -o App`.

**Google Drive backup in your own build.** The OAuth client is never in the repository. At build time
`GoogleClient.targets` reads a Google "Desktop app" client file from the `CREAPS_GOOGLE_OAUTH` environment variable
(full path) or from `..\_Brand\client_secret_*.json`, and embeds it into the build (a generated file under `obj\`).
Without one, the app builds fine and the Google Drive option is simply hidden. To make your own client:
1. In the [Google Cloud console](https://console.cloud.google.com/), create a project and enable the **Google Drive API**.
2. Configure the OAuth consent screen and add the scope `https://www.googleapis.com/auth/drive.file`.
3. Create credentials → *OAuth client ID* → application type **Desktop app**, download the JSON.
4. Set `CREAPS_GOOGLE_OAUTH` to that file's path and build. Never commit the file (`.gitignore` and the
   `.githooks/pre-commit` check refuse it; enable the hook with `git config core.hooksPath .githooks`).
UI texts are in `Localization\Strings.en.txt` and `Strings.tr.txt`.

## Third-party components

- [NAudio](https://github.com/naudio/NAudio) — MIT License
- [Emoji.Wpf](https://github.com/samhocevar/emoji.wpf) — WTFPL (includes Typography, MIT)
- [Microsoft Edge WebView2 SDK](https://www.nuget.org/packages/Microsoft.Web.WebView2) — Microsoft BSD-style license
- .NET — MIT License

## License

Copyright © 2026 Onur AVCI (Creaps). All rights reserved. See [LICENSE](LICENSE) — please ask for permission before using it.

---

## Türkçe

Scrapbook, Windows için sonsuz tuvalli bir defter. Notları, listeleri, fotoğrafları, ses
kayıtlarını, bağlantıları, dosyaları ve çizimleri sayfanın istediğin yerine koy, her gün
günlük tut, hatırlatıcılar tepsiden çalsın. Her şey senin bilgisayarında, tek bir klasörde durur.

![Scrapbook tuvali](docs/tr-board.png)

## Özellikler

- **Sonsuz tuval:** not, yapılacaklar listesi, başlık, fotoğraf (polaroid, bantlı, düz), ses kaydı, video, dosya, önizlemeli bağlantı kartı, serbest çizim ve ok, kartları toplayan bölgeler.
- Deri kapaklı kenar çubuğunda **bölümler ve sayfalar**; sürükleyerek sırala, sayfaları bölümler arasında taşı.
- Takvimli, her güne ruh hâli eklenebilen **günlük**.
- Pencere kapalıyken bile tepsiden çalan **hatırlatıcılar** (bir kez, her gün, hafta içi, her hafta, her ay).
- Her şeyde **arama** (Ctrl+F), yıldızlılar, son değişenler, geri getirilebilen çöp kutusu.
- **Tema ve zeminler:** altı defter teması, düz kâğıtlar, hareketli ve dokulu zeminler, çizgili/kareli/noktalı desen.
- **Bağlantı önizleme paneli** (Microsoft Edge WebView2): kapatınca tamamen kapanır, sonra bellek tutmaz.
- Sayfa başına geri al/yinele, otomatik günlük yedek, sayfayı PNG olarak kaydetme.
- İngilizce ve Türkçe arayüz (Ayarlar → Dil).
- Defter ve medyası için **isteğe bağlı şifreleme**, klasöre ya da Google Drive'a **şifreli yedek** (aşağıda).

![Görünüm paneli](docs/tr-look.png)

## Sistem gereksinimleri

- Windows 10 ya da 11, 64 bit
- .NET 10 Desktop Runtime (eksikse kurulum Microsoft'tan indirip kurar)
- Bağlantı önizlemesi için Microsoft Edge WebView2 (Windows 11'de ve güncel Windows 10'da zaten var)

Ölçülen bellek kullanımı (çalışma kümesi, Windows 10, örnek defter):

| Durum | RAM |
|---|---|
| Tepside çalışırken (pencere kapalı) | ~15 MB |
| Pencere açık, boşta | ~160 MB |
| Yoğun (400 kartlık sayfa) | ~250–300 MB |
| Bağlantı önizlemesi açık | WebView2 süreçlerinde +~290 MB, önizleme kapanınca geri verilir |

## Kurulum

1. Releases sayfasından `Scrapbook-0.0.5-Setup.exe` dosyasını indirip çalıştır. Yönetici izni gerekmez; `%LOCALAPPDATA%\Programs\Creaps\Scrapbook` klasörüne kurulur, Başlat menüsüne (işareti kaldırmazsan masaüstüne de) kısayol ekler.
2. Kurulum dosyası imzasız olduğu için Windows SmartScreen *"Windows bilgisayarınızı korudu"* diyebilir. **Ek bilgi → Yine de çalıştır**'a tıkla.
3. Kaldırma: *Ayarlar → Uygulamalar*. Defterin asla silinmez; ayarlar ve önbellek yalnız *Ayarlarımı ve verilerimi de sil* kutusunu işaretlersen silinir.

## Güncellemeler

Scrapbook yeni sürüm var mı diye günde bir kez GitHub Releases'a bakar (Ayarlar'dan kapatılabilir; *Güncellemeleri denetle* hemen bakar).
Yeni sürüm çıktığında küçük bir bildirim yenilikleri gösterir: **Güncelle**, **Sonra**, **Bu sürümü atla**.
**Güncelle** yeni kurulum dosyasını indirir, SHA-256 özetini doğrular, kurar ve Scrapbook'u yeniden açar; defterin ve ayarların olduğu gibi kalır.
Denetim yalnız isteğin kendisini gönderir (kimlik ya da kullanım verisi yok).

<img src="docs/tr-update.png" width="470" alt="Güncelleme bildirimi">

## Veriler nerede

| Ne | Nerede |
|---|---|
| Defter (belgen: `notebook.json`, `media`, günlük `backups`) | `Belgeler\Scrapbook` |
| Ayarlar (`settings.json`) | `%APPDATA%\Creaps\Scrapbook` |
| Önbellek ve loglar (WebView2, `logs\scrapbook.log`) | `%LOCALAPPDATA%\Creaps\Scrapbook` |

Eski *Defter* uygulamasından mı geliyorsun? İlk açılışta Scrapbook `Belgeler\Defter` klasörünü `Belgeler\Scrapbook`'a, `%APPDATA%\Defter` klasörünü `%APPDATA%\Creaps\Scrapbook`'a kopyalar; dosya adlarını ve kimlikleri yenilerine çevirir. Eski klasörlere dokunulmaz.
"Windows açılınca başlasın" ayarı `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` altına `Creaps.Scrapbook` yazar; ayar kapatılınca (ya da uygulama kaldırılınca) silinir.

## Şifreleme ve yedekler

Ayarlar → *Şifreleme ve yedek*.

- **Defteri şifrele (isteğe bağlı):** defter ve içindeki her fotoğraf, kayıt ve dosya diskte AES-256-GCM ile şifrelenir.
  Parolan PBKDF2-SHA256'dan (600 000 tur, rastgele tuz) geçer ve rastgele bir veri anahtarını açar; parola değiştirmek
  bu yüzden anında olur. Scrapbook açılışta parolayı sorar; *Bu bilgisayarda hatırla* anahtarı Windows korumasıyla
  (DPAPI, yalnız senin kullanıcı hesabın) saklar.
- **Kurtarma kodu:** şifrelemeyi açarken bir kez gösterilir. Parolanı unutursan tek yol odur, bir yere yaz. Şifrelemeyi
  açıp kapatmak dosyaları tek tek dönüştürür (şifrele, doğrula, değiştir); yarıda kalırsa bir şey kaybolmaz, sonraki
  açılışta devam eder.
- **Yedekler** tek bir `.scrapbook-backup` dosyasıdır ve **her zaman şifrelidir** (defter parolasıyla; defter şifreli
  değilse ayrı bir yedek parolasıyla). Fotoğraflar 2560 piksele küçültülür; videolar istersen eklenir. Hedef: seçtiğin
  bir klasör ve/veya **Google Drive**. Otomatik ("Düzenli", varsayılan açık):
  bir şey değiştiyse açılışta, kapanışta ve her 10 dakikada (ya da 30 dk / 1 saat). Saklanan: son 10, son 14 gün için
  günde bir, son 8 hafta için haftada bir. *Geri yükle* önce
  şu anki defterin bir kopyasını alır.
- **Google Drive:** tarayıcında Google ile giriş yaparsın. Scrapbook yalnız `drive.file` izni ister; yani yalnız kendi
  oluşturduğu dosyaları ("Creaps Scrapbook" klasörü) görebilir, Drive'ındaki başka hiçbir şeyi göremez. Giriş Windows
  korumasıyla saklanır; *Bağlantıyı kes* izni geri alır. Yedeklerin bilgisayarından çıkmadan önce şifrelenir.
- [Gizlilik politikası](https://onuravci-github.github.io/privacy.html)

## Kaynaktan derleme

Gerekenler: .NET 10 SDK; kurulum dosyası için [Creaps Installer](https://github.com/onuravci-github/CreapsInstaller) içindeki `creaps-pack.exe` (`..\CreapsInstaller\Dist\creaps-pack.exe` ya da `CREAPS_PACK` ortam değişkeni).

- `Build.cmd`: çift tıkla, derlesin. Çıktı `App\Scrapbook.exe`, log `build.log`. Uygulama açıkken de çalışır.
- `Package.cmd`: Release derler, `Dist\Scrapbook-0.0.5-Setup.exe` ve `.sha256` dosyasını üretir (log `package.log`). Kurulum ayarları `Installer\manifest.json` içinde.

Ekran metinleri `Localization\Strings.en.txt` ve `Strings.tr.txt` dosyalarında.

**Kendi derlemende Google Drive yedeği.** OAuth istemcisi repoda asla bulunmaz. Derleme sırasında `GoogleClient.targets`,
`CREAPS_GOOGLE_OAUTH` ortam değişkenindeki (tam yol) ya da `..\_Brand\client_secret_*.json` dosyasını okuyup derlemeye
gömer (`obj\` altında üretilen bir dosya). Dosya yoksa uygulama yine derlenir, yalnız Google Drive seçeneği gizlenir.
Kendi istemcini oluşturmak için yukarıdaki İngilizce bölümdeki 4 adımı izle.

## Üçüncü parti bileşenler

- NAudio (MIT), Emoji.Wpf (WTFPL, içinde Typography – MIT), Microsoft Edge WebView2 SDK (Microsoft BSD tarzı lisans), .NET (MIT).

## Lisans

Telif hakkı © 2026 Onur AVCI (Creaps). Tüm hakları saklıdır. Telif hakkı sahibinin önceden yazılı izni olmadan yazılımın tamamı ya da bir parçası kullanılamaz, kopyalanamaz, değiştirilemez, dağıtılamaz veya satılamaz. Kullanmak istersen lütfen önce izin iste. İngilizce metin: [LICENSE](LICENSE).
