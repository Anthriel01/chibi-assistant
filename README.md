# Chibi Assistant

Windows masaüstünde yaşayan Mavi, tıklamalara tepki verir ve yazdığın ya da söylediğin taslağı onayınla seçtiğin T3 Code sohbetine iletir. Yanıtı T3 Code üzerinden takip edersin.

## Başlat

Windows x64, .NET Framework 4.8 ve Windows PowerShell gerekir. Mesaj göndermek için T3 Code açık olmalı ve `t3` komutu kurulu olmalı. İlk ses kurulumunda internet bağlantısı, `curl.exe` ve Whisper için Visual C++ x64 çalışma zamanı gerekir.

Proje kökünde tam kurulumu çalıştır. Bu adım Vosk, Türkçe uyandırma modeli ve çok dilli Whisper small Q5 dosyalarını indirir, dosya özetlerini doğrular ve testlerden sonra uygulamayı açar.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Voice -Test -Run
```

Ses dosyalarını indirmeden başlamak için yalnızca `-Run` kullan. Sonraki açılışlarda doğrudan `build\ChibiAssistant.exe` çalışır. Yeniden derlemeden önce bildirim alanındaki menüden **Çıkış** seç.

## Kullanım

1. Mavi'ye sağ tıkla ve **T3 sohbeti** menüsünden hedefi seç. Gerekirse **Proje klasörü ekle…** ile projenin sohbetlerini listele. Hedef yerel olarak kaydedilir. Ek klasörler oturum boyunca hatırlanır.
2. Çubuğa yaz veya mikrofonu kullan. **Tek tık** sıcak modu açar. “Mavi” diye seslenip konuş. **Çift tık** hemen bir kez dinler. **X** mikrofonu kapatır.
3. Taslağı kontrol et. **Enter** veya gönder simgesi metni arka planda iletir. Yeni dikte geldiğinde gönderim 750 ms bekler. Teslim belirsizse yeniden göndermeden önce T3 sohbetini kontrol et.

**Dikte dili** menüsünde Türkçe ve teknik terimler, otomatik dil seçimi ve İngilizce bulunur. Uyandırma sözcüğü her modda Mavi'dir. Ses yerelde işlenir. Whisper kullanılamazsa Türkçe Vosk metni çubukta görünür. Mikrofon başlangıçta kapalıdır.

Mavi'yi sürükleyerek taşı, tıklayarak tepki verdir veya **Sahne oynat** menüsünden bir sahne seç. İlk özel sahne 3–5 dakika etkileşimsiz kaldıktan sonra başlar. Otomatik sahneler arasında 6–11 dakika bekler. Bu sırada oturabilir, düşünebilir veya uyuyabilir.

## Kendi karakterin

**Karakter → Kendi paketimi aç…** ile yerel klasörü seç. En kolay yol, içine şeffaf arka planlı bir `portrait.png` koymak. Bu dosya varsa tüm pozlarda aynı portre kullanılır.

Pozlar için portreyi kaldır ve 4 × 4 eşit hücreli bir `hero.png` hazırla. Her poz hücreye tam sığmalı ve komşu pozlara değmemeli. İkinci 4 × 4 dosya olan `action.png` isteğe bağlıdır.

| Satır | hero.png | action.png |
|---|---|---|
| 1 | Ayakta, göz kırp, el salla, gül | Sevin, küs, ağla, öpücük |
| 2 | Çömel, zıpla, irkil, utan | Savun, saldır, engelle, kazan |
| 3 | Otur, düşün, uyu, esne | Dön, büyü yap, büyücü, prens |
| 4 | Koş, uzun adım, yürü, soluklan | Bozulma, kırmızı, piksel, tekme |

Örnekler `assets/Mavi` ve `assets/Poyraz` altında. Eklemli hareketler Mavi'nin belirli pozlarına göre ayarlandı. Özel paketler kendi pozlarını kullanır. [Konuk üretim rehberindeki](docs/NANO-BANANA.md) 4 × 2 görseller ayrı bir çalışma için hazırlanıyor. Şu an karakter menüsü bu biçimi doğrudan açmıyor.

## Kaynak kullanımı ve gizlilik

- Beklerken sürekli kare çizilmez. Hareket sırasında eklemli parçalar doğrudan ekran boyutunda çizilir. Kare önbelleği 16 öğe ile sınırlıdır. Sahne bittikten 12 saniye sonra ek kaynaklar bırakılır.
- Sıcak mod sessizlikte hafif bir ses algılayıcı çalıştırır. Vosk gerektiğinde ayrı süreçte başlar. Whisper yalnızca dikte çözümlenirken çalışır.
- Seçili sohbet bilgisi `%LOCALAPPDATA%\ChibiAssistant\destination.txt` içinde tutulur. Onaylanan metin T3'e standart girdiden iletilir. Otomatik tekrar yapılmaz.
- `ref/` ve `build/` yereldir. Kişisel görselleri bu dizinlerde tut. Paylaşılan paketler için ayrılan `assets/` Git tarafından izlenir.

[Ses modülü](docs/Voice.md) · [T3 bağlantısı](docs/T3.md) · [İlerleme ve test sonuçları](docs/PROGRESS.md)

