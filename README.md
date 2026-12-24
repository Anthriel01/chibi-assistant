# Chibi Assistant

Windows masaüstünde yaşayan Mavi, tıklamalara tepki verir ve yazdığın ya da söylediğin taslağı onayınla T3 Code’da yeni bir sohbete iletir. Yanıtı T3 Code üzerinden takip edersin.

## Başlat

Windows x64, .NET Framework 4.8 ve Windows PowerShell gerekir. Mesaj göndermek için T3 Code masaüstü uygulaması ve `t3` komutu kurulu olmalı. Claude hesabında Sonnet 5.6 erişimi gerekir. İlk ses kurulumunda internet bağlantısı, `curl.exe` ve Whisper için Visual C++ x64 çalışma zamanı gerekir.

Proje kökünde tam kurulumu çalıştır. Bu adım Vosk, Türkçe uyandırma modeli ve çok dilli Whisper small Q5 dosyalarını indirir, dosya özetlerini doğrular ve testlerden sonra uygulamayı açar.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Voice -Test -Run
```

Ses dosyalarını indirmeden başlamak için yalnızca `-Run` kullan. Sonraki açılışlarda proje kökündeki `Asistan.exe` yeterli. Bu dosya bir başlatıcıdır, asıl uygulama `build\` içinde kalır. `scripts\shortcut.ps1` betiğini bir kez çalıştırırsan Windows aramasına “asistan” yazarak da açabilirsin. `-Remove` kısayolu kaldırır. Yeniden derlemeden önce bildirim alanındaki menüden **Çıkış** seç.

## Kullanım

1. Her onaylı taslak **Scratch** içinde **Claude Sonnet 5.6 High** ile ayrı bir sohbet başlatır. T3 Code kapalıysa asistan standart Windows kurulumunu açar. Başka bir proje için sağ tıkla ve **T3 sohbeti** menüsünden klasörü seç. **Bu kez mevcut sohbete gönder** yalnızca bir gönderim için o sohbetin modelini kullanır.
2. Mikrofon ve **_T_** saatin yanındaki bildirim alanında. Windows simgeleri gizlediyse **^** menüsünden saatin yanına sürükle. **_T_** yazı çubuğunu tüplü televizyon geçişiyle açar. Tekrar **_T_** ile taslağı koruyarak küçült.
3. Mikrofona **tek tık** sıcak modu açar. “Mavi” diye seslenip konuş. **Çift tık** bir kez dinler. Konuştuktan sonra düğmeye tekrar basınca kayıt biter ve metne dönüşür. 2,5 saniye sessizlik de kaydı bitirir. Henüz konuşmadıysan ya da metin çözülürken **X** her şeyi iptal eder. Yazı çubuğu dinlerken kapalı kalır. Taslak hazır olunca T üzerinde küçük bir nokta belirir.
4. Taslağı **_T_** ile kontrol et. **Enter** veya gönder simgesi metni arka planda iletir. Çubuk açıldığında ve yeni dikte geldiğinde gönderim 750 ms bekler. **Esc** açık çubuğu ve etkin mikrofonu kapatır. Teslim belirsizse yeniden göndermeden önce T3 sohbetini kontrol et.

Sağ tık menüsündeki **Bar konumu** ile düğmeleri bildirim alanına veya karakterin altına taşıyabilirsin. **Barı gizle** mikrofonu durdurur, karakteri görünür bırakır ve yazılı taslağı korur. **Barı göster** düğmeleri geri getirir. **Sabitlemeyi kaldır (Unpin)** diğer uygulamaların asistanın önüne geçmesine izin verir. **En öne sabitle (Pin)** karakteri, konukları ve yazı çubuğunu tekrar önde tutar. Görünüm tercihleri bu bilgisayarda hatırlanır.

Her açılışta mikrofon kapalıdır ve **Ses çözücü → Bu bilgisayar** seçilidir. Vosk “Mavi” sözcüğünü yerelde algılar. Çok dilli Whisper, Türkçe dikteyi ve İngilizce yazılım terimlerini bu bilgisayarda işler. Bu ayarda ses kaydı AGY’ye veya T3’e gönderilmez. T3’e yalnızca onayladığın metin iletilir.

**AGY** seçeneği ayrı onay gerektirir ve yalnızca o oturum için geçerlidir. Onay verirsen dikte kayıtları geçici bir WAV dosyasına yazılarak Google’a gönderilir. AGY yanıt vermezse yerel çözücü devreye girer. Ayrıntılar [ses kılavuzunda](docs/Voice.md).

Mavi'yi sürükleyerek taşı. Her tıklama tek bir tepki başlatır. Sağ tıkla ve **Sahne oynat → Dante ile düello** menüsünden Oyun, Piksel, Anime, Chibi veya Çizgi roman tarzını seç. **Sıradaki tarz** bu beşliyi sırayla dolaşır. **Dante ile pizza molası** ayrı bir sahnedir.

Geralt’ın beş işaretini de **Sahne oynat** menüsünden deneyebilirsin. Aard rüzgâr estirir, Igni şeker kızartır, Quen topu sektirir, Yrden hayaleti tuzağa düşürür ve Axii Mavi’yi uyutur.

**Karakter → Kıvılcım · Piksel** ile gözlüklü tamirciye geçebilirsin. Kıvılcım’ın dinlenme, koşu, düello ve kostüm değişimleri için 32 piksel çizimi var. Karakter değişse de mikrofonu uyandıran sözcük “Mavi” olarak kalır.

| Sahne oynat | Ne olur? |
|---|---|
| Nel · Kucaklaşma | Nel koşup atlar. Toz bulutu dağılınca Mavi ile yerde sarılıp gülerler ve vedalaşırlar. |
| Küçük Nel · Saklambaç | Ejderhadan kaçan Nel saklanır. Tehlike geçince karakterin başına oturur. Sonraki sahneye veya elle seçilen poza kadar orada kalır. |
| Mango · Yuvarlanan pangolin | Mango top gibi kıvrılır, tekmeyle yuvarlanıp geri gelir ve yeniden açılır. |

İkili sarılma ve korunma çizimleri Mavi’ye özeldir. Diğer paketler bu sahnelerde kendi pozlarıyla Nel’in yanında görünür.

İlk otomatik sahne 6–9 dakika etkileşimsiz kaldıktan sonra başlar. Sonrakiler arasında 12–18 dakika bekler. Mavi bu sırada oturur, düşünür veya uyur. Dinlenme pozu 3–5 dakikada bir değişir. Dinlenirken göz kırpma zamanlayıcısı çalışmaz.

## Kendi karakterin

**Karakter → Kendi paketimi aç…** ile yerel klasörü seç. En kolay yol, içine şeffaf arka planlı bir `portrait.png` koymak. Bu dosya varsa tüm pozlarda aynı portre kullanılır.

Pozlar için portreyi kaldır ve 4 × 4 eşit hücreli bir `hero.png` hazırla. Her poz hücreye tam sığmalı ve komşu pozlara değmemeli. İkinci 4 × 4 dosya olan `action.png` isteğe bağlıdır.

| Satır | hero.png | action.png |
|---|---|---|
| 1 | Ayakta, göz kırp, el salla, gül | Sevin, küs, ağla, öpücük |
| 2 | Çömel, zıpla, irkil, utan | Savun, saldır, engelle, kazan |
| 3 | Otur, düşün, uyu, esne | Dön, büyü yap, büyücü, prens |
| 4 | Koş, uzun adım, yürü, soluklan | Bozulma, kırmızı, piksel, tekme |

Örnekler `assets/Mavi`, `assets/Poyraz` ve `assets/Kivilcim` altında. Eklemli hareketler Mavi'nin belirli pozlarına göre ayarlandı. Özel paketler kendi pozlarını kullanır.

### Konuk paketleri

[Konuk rehberindeki](docs/NANO-BANANA.md) 4 × 2 biçimi sekiz hareket karesi içerir. Aşağıdaki örnek, mevcut tavşanın yerini alır. Girdiyi önce saydam bir PNG olarak hazırla. `-Replace` hedef dosyanın üzerine yazar.

```powershell
.\scripts\import-guest.ps1 -Source .\ref\originals\rabbit.png -Name rabbit -Replace
.\build.ps1 -Test -Run
```

Desteklenen konuk adları `dragon`, `rabbit`, `cat`, `raven`, `fox`, `pizza`, `dante`, `geralt`, `nel`, `little-nel` ve `mango`. İçe aktarılan dosya paylaşılan `assets/` klasörüne yazılır. Geralt paketinde tüm pozlar sola bakar. İlk sırada duruş, iki adım ve Quen, ikinci sırada Aard, Igni, Yrden ve Axii yer alır.

Yeşil fonu kaldırmak için `-GreenScreen`, fuşya fonu kaldırmak için `-MagentaScreen` kullan. Seçtiğin renk karakterin üzerinde bulunmamalı. Kıvılcım’ın kare biçimli 4 × 4 paketlerini güncellerken `-Name Kivilcim` temel pozları, `-Name Kivilcim -Action` ise aksiyon pozlarını seçer.

### Taşınabilir paket

Derlemeden sonra `.\scripts\package.ps1` ile `dist/` altında bir Windows x64 arşivi oluştur. Paket yalnızca uygulama, paketlenmiş karakterler, kurulum komut dosyaları ve başlangıç yönergesini içerir. Ses modelleri ilk kurulumda ayrıca indirilir. Kişisel referanslar ve sohbet seçimi pakete girmez.

## Kaynak kullanımı ve gizlilik

- Beklerken sürekli kare çizilmez. Hareket sırasında eklemli parçalar doğrudan ekran boyutunda çizilir. Kare önbelleği 16 öğe ile sınırlıdır. Sahne bittikten 12 saniye sonra ek kaynaklar bırakılır.
- Sıcak mod sessizlikte hafif bir ses algılayıcı çalıştırır. Vosk gerektiğinde ayrı süreçte başlar. Whisper yalnızca dikte çözümlenirken çalışır.
- Ek proje klasörleri `%LOCALAPPDATA%\ChibiAssistant\projects.txt` içinde tutulur. Her açılışta yeni sohbet hedefi Scratch olur. Onaylanan metin T3'e standart girdiden iletilir. Otomatik tekrar yapılmaz.
- `ref/` ve `build/` yereldir. Kişisel görselleri bu dizinlerde tut. Paylaşılan paketler için ayrılan `assets/` Git tarafından izlenir.

[Ses modülü](docs/Voice.md) · [T3 bağlantısı](docs/T3.md) · [İlerleme ve test sonuçları](docs/PROGRESS.md)

