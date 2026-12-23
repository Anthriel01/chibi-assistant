# Chibi Assistant ilerleme kaydı
Son güncelleme 2026-12-23 19:46 · ana oturum

## Şu an
- Windows x64 geliştirme sürümü çalışıyor. Performans ve sahne düzeltmeleri tamamlandı. Sonraki aşama konuk pozlarının içe aktarılması ve gerçek kullanım doğrulaması.

## Sırada
1. Yeni konuklar için 4 × 2 içe aktarma desteği ekle. Sekiz hücreyi, kenar boşluklarını, alfa kanalını ve ayak hizasını denetle. Dosya eksikse mevcut konukları koru.
2. Ejderha ve tavşanla başla. Dinlenme durumuna göre giriş, koşu ve iniş hareketlerini iki ekran kenarında da izle. Gereksiz kareleri bellekte tutma.
3. Uzun süreli boşta ve sıcak mod ölçümlerinde ana süreç, Vosk ve Whisper tüketimlerini ayrı raporla. Çoklu monitörde ölçek ve görev çubuğu değişimlerini dene.
4. Kullanıcının başlattığı mikrofon oturumunda iki kez “Mavi, GitHub'a push et” örneğiyle metni kontrol et. Onaydan önce hiçbir şey gitmediğini doğrula. Gerçek T3 teslimini yalnızca kullanıcının onayladığı mesajla dene.
5. Yayın paketini temiz bir klasöre seçili dosyalardan kur. Yerel derleme klasörünü topluca dağıtma.

## Kullanıcıdan beklenen
- [Nano Banana Pro istemleri](NANO-BANANA.md) ile öncelikle dragon.png ve rabbit.png, isteğe bağlı cat.png ve raven.png. Her biri 2048 × 1024 PNG. Orijinaller için yerel `ref/originals/` ayrıldı.

## Bitti
- T3 sohbet seçimi ve arka planda onaylı iletim · 0ec0c70, 381a7cd · sahte CLI ile 33 kontrol geçti. Kurulu CLI üzerinden listeleme doğrulandı.
- Türkçe uyandırma ve çok dilli dikte · ff66f01, 9139fe8 · 90 ses kontrolü geçti. Ayrı tanıyıcı iki kez başlatılıp kapatıldı. Mikrofon kullanılmadı.
- 21 sahne ve karakter paketleri · ddb70a3 · 88 kare paketlendi. Önbellek en fazla 16 kare tutuyor.
- Sahneler arası geçişler, konumlar ve kaynak temizliği · 48e24bf · dört dinlenme pozu ve üç yerleşimde 113.879 örnek denetlendi. 63 hızlı sahne başlatmada GDI nesnesi sayısı 77'de kaldı. Pencere testleri uygulamayla aynı anda açılmıyor.
- Mavi'nin eklemli parçaları doğrudan hedef boyutta çiziliyor · 1d880b0 · 178 × 172 pikselde el sallama, koşma ve gülme için dönüşümlü dört turda toplam 1.200 kare başına CPU süresi 4,36 sn'den 1,47 sn'ye indi. Pencere birleştirme bu ölçüme dahil değil.
- Uygulama boşta, mikrofon kapalı · 20 saniye sonunda 36,8 MiB çalışma kümesi ve 24,0 MiB özel bellek. İşlemci sayacında ölçülebilir artış görülmedi.
- Ayrı sıcak mod deneyinde 20 saniye yapay sessizlikte çalışma kümesi 116,2 MiB'den 20,6 MiB'ye düştü. Bu ölçüm yalnızca ses test sürecine ait.

## Bilinen sorunlar
- Eklemli hareketler Mavi'nin belirli pozlarında çalışıyor. Konuklar ve diğer paketler kare tabanlı. Geralt işaretlerinde yerel sabit portreler kullanılıyor.
- Gerçek mikrofonla doğruluk ve meşgul T3 sohbetinde canlı teslim henüz denenmedi. İlave proje klasörleri uygulama kapanınca unutuluyor.
- Hızlı geçiş testleri tüm çizimlerin her çözünürlükte birbirine değmeyeceğini garanti etmiyor.

## Çalıştırma
- Önce açık sürümü bildirim alanından kapat. İlk kurulum için `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Voice -Test` çalıştır. Sonraki testlerde `-Voice` atlanabilir.
- Pencereli geçiş testi için `.\build\StageTests.exe --windows`, uygulama için `.\build\ChibiAssistant.exe` çalıştır.

