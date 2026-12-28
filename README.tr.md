<p align="center">
  <img src="Assets/FoldTab.png" width="128" alt="FoldTab Logo" />
</p>

<h1 align="center">FoldTab</h1>

<p align="center">
  <a href="README.md">English</a> · <strong>Türkçe</strong>
</p>

<p align="center">
  Windows 11 için native <strong>C# (.NET 9 WPF + Win32/DWM)</strong> ile geliştirilmiş,<br/>
  sürükle-bırak klasörlemeli, sıralanabilir ve workspace başlatıcılı Alt+Tab pencere seçici.
</p>

---

## Özellikler

- **Gerçek Alt+Tab Devralma:** `WH_KEYBOARD_LL` kancasıyla Windows'un varsayılan Alt+Tab ekranını devralır. Sistem tepsisinden tek tıkla kapatıp Windows'un varsayılan Alt+Tab'ına dönülebilir.
- **Windows 11 Fluent Acrylic Cam Arayüzü:** Gerçek `DWMWA_SYSTEMBACKDROP_TYPE` bulanık cam efekti, çift katmanlı seçim çerçevesi, geniş 16:10 kartlar, kart üstü `✕` pencere kapatma tuşu ve çoklu monitör/HiDPI tam merkezleme.
- **Sürükle-Bırak ile Sıralama ve Klasör Oluşturma:**
  - Bir kartı başka bir kartın **sol veya sağ kenarına** bırak → sıralama kalıcı olarak değişir.
  - Bir pencere kartını başka bir pencere kartının **ortasına** bırak → anında yeni klasör oluşur ve adlandırma kutusu açılır.
  - Bir pencere kartını aktif klasör kartının ortasına veya üstteki kurallı baloncuğa bırak → o klasöre eklenir.
  - Bir **klasör kartını yukarı sürükle** → üstteki kurallı baloncuk çubuğuna kalıcı olarak sabitlenir.
- **Üst Satır — Kurallı Klasör Baloncukları & Workspace Başlatıcı (`[ ▶ | Klasör | ▾ ]` + `+`):**
  - `▶` **Başlat Tuşu:** Klasördeki seçili (animasyonlu mavi çerçeveli) uygulamaları tek tıkla workspace gibi açar.
  - `▾` **Çentik (Uygulama Seçici):** Hangi uygulamaların açılacağını seçmeni, klasöre `.exe` veya açık pencere eklemeni, yeniden adlandırmanı, üst çubuğa sabitlemeni/kaldırmanı veya silmeni sağlar.
  - İçinde açık pencere bulunan sabitlenmiş klasörlerde isim yanında canlı mavi nokta gösterilir.
- **Akıllı Klasör İçi `Alt+Tab` & Tek `Esc` ile Çıkış:**
  - Çalıştığın pencere en az 2 açık pencereli bir klasörün içindeyse, `Alt+Tab` doğrudan o klasörü açıp bir sonraki pencereyi seçili getirir.
  - İlk `Alt+Tab` anından itibaren `↑ / ↓ / ← / → / Tab` ok tuşları (WPF `Key.System` + hook yönlendirmesi) sorunsuz çalışır.
  - **Tek `Esc`:** Klasör açılımını kapatıp seçimi anında klasörün **bir sağındaki karta** atar. **İkinci `Esc`:** FoldTab'ı kapatır.
- **6'lı Satır Düzeni & Modern İnce Overlay Scrollbar:**
  - `UniformGrid` ile 1–6 kart tek satırda, her 6 kartta bir yeni satırda düzenli sıralanır.
  - Satırlar ekrana sığdığı sürece scrollbar hiç çıkmaz; çok fazla uygulama olduğunda oksuz, şeffaf izli, kart genişliğinden yer çalmayan ince yuvarlatılmış kapsül scrollbar görünür.
- **Gizli Alt+Tab Görünümü (`Düzenleme Modu` → `Alt+N`):**
  - Normal `Alt+Tab`'da bir pencereyi tutup alttaki **`🔒 Gizliye taşımak için buraya bırak`** alanına bırakarak gizleyebilirsin (Opera gibi çok pencereli uygulamalarda yalnızca seçili pencere gizlenir).
  - **Düzenleme Modunda** (`📌` tuşu veya tepsi menüsü) **`Alt+N`** ile ikinci **Gizli Pencereler** ekranına geçebilir, ok tuşlarıyla gezebilir veya `🔓` / sürükle-bırak ile normal `Alt+Tab`'a geri alabilirsin.
- **Sistem Tepsisi → `Görünüş ve Ayarlar...`:**
  - **Dil (`English` / `Türkçe`)** yeniden başlatma olmadan canlı değiştirilebilir.
  - Arka plan stili (`Acrylic`, `Mica`, `Tabbed Mica`, `Düz Koyu`), şeffaflık/koyuluk, arka plan tonu, seçim/vurgu rengi (hazır palet + özel HEX), kart boyutu, köşe yuvarlaklığı ve DWM canlı önizleme ayarı anlık uygulanıp `config.json`'a kaydedilir.
- **Sıfır Harici Bağımlılık:** Harici NuGet paketi ve Electron içermez; istendiğinde hafif ikon-only moduna geçilebilir.

## Kısayollar

| Kısayol | İşlev |
| :--- | :--- |
| `Alt+Tab` / `Alt+Shift+Tab` | Seçiciyi aç ve kartlar (veya aktif klasör içi pencereler) arasında gez |
| `↑ / ↓ / ← / →` / `Tab` | Ana kartlar veya açık klasör içi pencereler arasında gez |
| `Enter` | Seçili pencereye geç (klasörse içini aç) |
| `Shift+Enter` | Seçili klasördeki tüm açık pencereleri topluca öne getir |
| `Alt+N` *(Düzenleme Modunda)* | Gizli Pencereler (ikinci Alt+Tab) görünümünü aç/kapat |
| `Esc` | Açık klasörden bir sağdaki karta atla; ikinci `Esc` ile kapat |

## Ayarlar ve Kalıcılık

Tüm klasörler, uygulama kuralları, özel sıralama, dil tercihi ve görünüş ayarları şu dosyada atomik olarak saklanır:

`%LocalAppData%\FoldTab\config.json`

## Derleme ve Test

```powershell
dotnet build FoldTab.sln -c Release
dotnet run --project tests\FoldTab.Tests\FoldTab.Tests.csproj -c Release
```

Üretilen çalıştırılabilir dosya:

`bin\Release\net9.0-windows\FoldTab.exe`

> Not: Windows UIPI güvenliği nedeniyle yönetici (Admin) haklı bir pencere (ör. Görev Yöneticisi) odaktayken standart kullanıcı haklarıyla çalışan bir kısayol kancası `Alt+Tab`'ı yakalayamaz. Bu pencerelerde de çalışması için `FoldTab.exe` yönetici olarak başlatılabilir.

## Lisans

Bu proje [MIT Lisansı](LICENSE) altında paylaşılmaktadır.
