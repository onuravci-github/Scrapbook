<img src="Assets/Scrapbook-512.png" width="128" alt="Scrapbook icon">

# Scrapbook

[English](README.md) · **Türkçe**

Scrapbook, Windows için sonsuz tuvalli bir defter. Notları, listeleri, fotoğrafları, ses
kayıtlarını, bağlantıları, dosyaları ve çizimleri sayfanın istediğin yerine koy, her gün
günlük tut, hatırlatıcılar tepsiden çalsın. Her şey senin bilgisayarında, tek bir klasörde durur.

![Scrapbook tuvali](docs/tr-board.png)

## Özellikler

- **Sonsuz tuval:** not, yapılacaklar listesi, başlık, fotoğraf (polaroid, bantlı, düz), ses kaydı, video, dosya, önizlemeli bağlantı kartı, serbest çizim ve ok, kartları toplayan bölgeler.
- **Sayfaya yazma:** W'ye (ya da ilk düğmeye) bas, kart olmadan doğrudan çizgilerin üstüne satır satır yaz; başlık, liste, renk ve istediğin kadar uzun metin.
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

## Mac'te Scrapbook

- Releases sayfasından `Scrapbook-<sürüm>-Mac-arm64.dmg` (Apple Silicon: M1 ve sonrası) ya da `Scrapbook-<sürüm>-Mac-x64.dmg` (Intel)
  dosyasını indir, aç ve Scrapbook'u Uygulamalar'a sürükle. macOS 14 veya sonrası gerekir; başka bir şey kurman gerekmez.
- Scrapbook'un henüz ücretli Apple sertifikası yok, bu yüzden macOS ilk açılışta durdurur: **Bitti**'yi seç, sonra
  **Sistem Ayarları → Gizlilik ve Güvenlik → Yine de Aç**. macOS güncellemeden sonra yeniden sorabilir.
- Defter iki sistemde de aynıdır: Belgeler'deki `Scrapbook` klasörünü kopyala ya da bir yedeği geri yükle, orada devam et.
  El yazısı tipleri her sistemin kendi tipleri olduğu için yazılar biraz farklı görünür.
- Kısayollarda Ctrl yerine ⌘ kullanılır (⌘/ hepsini gösterir). *Kapatınca arka planda çalışsın* açıksa pencereyi kapatınca Scrapbook
  menü çubuğunda kalır, hatırlatıcılar yine çalar.
- Bağlantı önizlemesi macOS'in kendi WebKit'ini kullanır. Ses kaydı için macOS bir kez mikrofon izni sorar.
  WMA ve OGG sesler Mac'te çalınamaz; dosyalar olduğu gibi durur.
- *Bu Mac'te hatırla* ve Drive yedeği için Google oturumu Mac'inin anahtar zinciriyle korunur.
- Defter: `~/Documents/Scrapbook` (Belgeler). Ayarlar: `~/Library/Application Support/Creaps/Scrapbook`. Önbellek ve loglar: `~/Library/Caches/Creaps.Scrapbook`.
- Mac sürümü `Mac/` klasöründe (Avalonia, .NET 10) ve Windows sürümüyle aynı ekran dosyalarını kullanır; `Mac/package.sh` onu Mac'te paketler.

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
- Mac sürümünde ilk üçünün yerine: .NET çalışma ortamı, Avalonia (Avalonia.Controls.WebView ile), SkiaSharp ve HarfBuzzSharp (hepsi MIT) ile arayüzün yazı tipi Inter (SIL Open Font License 1.1).

## Lisans

Telif hakkı © 2026 Onur AVCI (Creaps). Tüm hakları saklıdır. Telif hakkı sahibinin önceden yazılı izni olmadan yazılımın tamamı ya da bir parçası kullanılamaz, kopyalanamaz, değiştirilemez, dağıtılamaz veya satılamaz. Kullanmak istersen lütfen önce izin iste. İngilizce metin: [LICENSE](LICENSE).
