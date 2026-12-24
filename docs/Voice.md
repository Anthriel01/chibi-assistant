# Çevrimdışı Ses Modülü

`src/Voice/`, Windows `winmm.dll` (`waveIn`, 16 kHz / 16-bit PCM / mono) ve Alpha Cephei **Vosk** C API'si (`libvosk.dll`, P/Invoke) ile çalışır. Varsayılan ayarda çevrimdışıdır, ağ isteği yapmaz ve ham sesi diske kaydetmez. İsteğe bağlı AGY çözücüsü bunun istisnasıdır (aşağıda).

## Sözleşme

```csharp
using (var voice = new VoiceSession())
{
    voice.Status   += text => Console.WriteLine(text);
    voice.Draft    += text => Console.WriteLine(text);
    voice.Finished += () => Console.WriteLine("Kapalı");

    voice.Start(true, "Mavi");   // sıcak mod: "Mavi" uyandırma sözcüğü + ardışık konuşma
    // veya:
    voice.Start(false, null);    // tek seferlik manuel mod

    Console.ReadLine();
    voice.Stop();                // X mikrofonu ve Vosk kaynaklarını bırakır
}
```

- `Start` ve `Stop` UI iş parçacığını hiçbir zaman bloklamaz; tüm ses yükleme, yakalama ve çözümleme arka plan iş parçacığında yürür.
- Masaüstü uygulaması `Dispatch` üzerinden olayları arayüz iş parçacığına iletir. Önceki oturumdan kalan bildirimler burada elenir.
- `Draft` yalnızca kesinleşmiş taslağı verir; mesajı otomatik göndermez.
- **Sıcak mod (`warm = true`)**:
  - Boşta bekleme sırasında yalnızca hafif enerji/gürültü tabanlı VAD (`VoiceActivityDetector`) çalışır; sessizlikte Vosk çağrılmaz (~0% Vosk CPU).
  - Uyandırma sözcüğü (`wakeWord`, varsayılan `"Mavi"`) Türkçe büyük/küçük harf kurallarıyla (`tr-TR`) algılanır. `"mavili"` gibi önek çakışmalarını önlemek için uyandırma sözcüğü, ardından gelen sözcük başladığında (tek nefes `"Mavi …"`) veya 80 ms duraklama sonrası kesinleşir.
  - Yakalanan `pcm16Mono16k` yalnızca uyandırma sözcüğünden **sonraki** konuşmayı içerir.
  - Konuşma bitince Vosk Türkçe yedek metni (`fallback`) üretilir ve arka planda `Chibi.Dictation.Decode(pcm16Mono16k, fallback, cancel)` çağrılır. Çözücü iptal dışında bir hata fırlatırsa Vosk Türkçe yedeği kullanılır.
  - `Draft` yayınlandıktan sonra oturum açık kalır ve otomatik olarak sıcak bekleme (`Hazır ("Mavi" deyin)`) durumuna döner.
- **Manuel tek seferlik mod (`warm = false`)**:
  - Doğrudan dinlemeye başlar. `Finish()` çağrısı, 2,5 saniye sessizlik veya 90 saniyelik sınır kaydı bitirir. `Finish()` konuşma yoksa `false` döner, o zaman çağıran `Stop()` kullanır.
  - Kaydı yakalar, `Dictation.Decode` başlamadan önce mikrofonu bırakır, taslağı yayınlar ve `Finished` ile kapanır.
- **Kapatma (`Stop` / `Dispose`)**:
  - Devam eden `Dictation.Decode` çağrısını `CancellationToken` üzerinden iptal eder, `waveIn` mikrofon tutamacını, Vosk tanıyıcısını ve Vosk model belleğini serbest bırakır.
  - `Dispose()` önce olay bildirimlerini susturur; kapanan WinForms penceresinde `Control.Invoke` kilitlenmesi oluşmaz.

## Gizlilik ve Bellek

Masaüstü uygulamasında sessizlik filtresi ana işlemde çalışır. İlk sesle birlikte yerel `Chibi.Vosk.exe` başlar. Ses, işleme yönlendirilmiş standart girdi üzerinden gönderilir. Yardımcı işlem 30 saniyelik sessizliğin ardından, dikte çözülürken veya kullanıcı mikrofonu kapattığında sonlanır. Model başlatma gecikmesi bilgisayara göre değişir.

Mikrofon 40 ms’lik ses kareleri verir. Konuşma algılayıcısı son sekiz kareyi döngüsel olarak tutar. Kuyruk, tanıyıcı yüklenirken en çok 12 saniyelik ses biriktirir ve kullanılan kareleri temizleyerek yeniden kullanır. Sınır aşılırsa eksik komutla işlem yapmamak için oturum hata verir. Elle bitirince o ana kadar kuyruğa giren ses işlenir ve daha sonraki kareler alınmaz.

Sıcak mod, konuşmalar arasında odanın gürültü düzeyini hatırlar. “Dinliyorum…” öncesinde kuyruğa giren sessizlik, yanıt vermek için ayrılan beş saniyeyi tüketmez. Vosk yardımcı işlemi modeli bellekte tuttuğu süre boyunca her yeni konuşma parçası için kelime zamanlarını sıfırdan başlatır. `ChibiAssistant.exe` ve `Chibi.Vosk.exe` aynı derlemeden gelmelidir.

`scripts/setup-dictation.ps1` çok dilli Whisper small Q5 modelini ve whisper.cpp çalıştırıcısını doğrulayarak indirir. Dil Türkçeye sabittir. Çözümleyici çalışamazsa Vosk Türkçe metni kullanılır. Göndermeden önce özellikle teknik terimleri kontrol et.

- Yerel çözücüde ham ses diske yazılmaz; yalnızca sınırlı bellek içi arabelleklerde tutulur (kayıt en çok 90 sn, uyandırma patlaması en çok 8 sn).
- Ses arabellekleri kullanıldıktan sonra `Array.Clear` ile sıfırlanır.

## AGY çözücüsü

Uygulama her açıldığında yerel çözücüyle başlar. Önceki sürümlerin `engine.txt` seçimi okunmaz. `Dictation.UseAgy` yalnızca mikrofon kapalıyken menüden seçilip ayrıca onaylanırsa açılır. Bulut izni diske kaydedilmez. Yerel çözücü başarısız olursa hiçbir koşulda kendiliğinden buluta geçilmez.

- `agy` belgelenmiş komut satırı kipinde çalışır (`-p`, `--sandbox`, `--mode plan`, `--output-format json`). Giriş bilgisi okunmaz ve özel servis adresi kullanılmaz.
- AGY açılırsa mikrofon kaydı Google’a gönderilir. Sıcak modda uyandırma sonrasındaki dikte, elle dinleme modunda konuşma kaydı işlenir. `agy` sesi dosyadan okuduğu için kayıt işlem boyunca `%TEMP%\chibi-ses-*` klasöründe durur. Uygulama işlem bitince oluşturduğu klasörü silmeyi dener. Beklenmedik kapanma veya dosya kilidi yüzünden geçici kayıt kalabilir. Yerel dosyanın silinmesi uzaktaki kopyaların silindiği anlamına gelmez.
- Söylenenler komut sayılmaz. Yalnızca `SUCCESS` durumlu ve kaydın süresine göre makul uzunluktaki yanıt taslağa yazılır. Aksi durumda Whisper, o da yoksa Vosk kullanılır.

23 Aralık 2026 ölçümü: aynı 8 FLEURS Türkçe kaydında (100 sözcük) kelime hatası AGY ile %2, Whisper small ile %15. AGY yanıtı ortanca 10 saniye sürdü. Whisper small ayarlarını değiştirmek hatayı azaltmadı.

## Kurulum (Vosk Çalışma Zamanı ve Türkçe Model)

Doğrulanmış kurulum betiği resmi Alpha Cephei paketlerini indirir, boyut ve kriptografik özetlerini (SHA-256 + model için resmi MD5) doğrular, Zip-Slip korumasıyla çıkarır ve geçici dosyaları siler:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\setup-voice.ps1
```

Kurulum hedefi (`.gitignore` kapsamında, `.exe` dosyasının yanında):

```text
build\voice\
  libvosk.dll            (vosk-win64-0.3.45)
  libstdc++-6.dll
  libwinpthread-1.dll
  libgcc_s_seh-1.dll
  manifest.json
  model\                 (vosk-model-small-tr-0.3)
    final.mdl
    Gr.fst
    HCLr.fst
    mfcc.conf
    ivector\...
```

- `VoicePaths` varsayılan olarak `AppDomain.CurrentDomain.BaseDirectory\voice` klasörünü arar (`build\Chibi.exe` için `build\voice\`).
- `VoskNative`, `libvosk.dll` ve kardeş MinGW DLL'lerini `LoadLibraryExW` (`LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS`) ile güvenli biçimde yükler.

## Derleme ve Test

Gereken başvuru: `System.Web.Extensions.dll` (diğerleri `csc` varsayılanı), x64 hedef. Kaynaklar UTF-8 BOM'ludur.

```bat
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
%CSC% /nologo /platform:x64 /warn:4 /warnaserror /out:%TEMP%\VoiceTests.exe /r:System.Web.Extensions.dll src\Voice\*.cs tests\VoiceTests.cs
%TEMP%\VoiceTests.exe "%CD%\build\voice"
```

Testler canlı mikrofon kullanmaz ve diske ses dosyası yazmaz. `tests\` ana uygulama derlemesine katılmamalıdır (kendi `Main`'i ve test amaçlı `Dictation` taslağı vardır).
