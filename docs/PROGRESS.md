# Chibi Assistant ilerleme kaydı
Son güncelleme 2026-12-23 20:24 · ana oturum

## Şu an
- Windows x64 sürümü derlendi. 27 sahne, 136 paketlenmiş kare ve iki ses modu test edildi. Uygulama mikrofonu kapalı başlatır.

## Sırada
1. Kullanıcının kendisinin başlattığı gerçek mikrofon oturumunda farklı ses düzeylerinde uyandırma, teknik terimler ve çevre gürültüsünü değerlendir. Kullanıcının onayıyla ilk gerçek T3 iletimini kontrol et.
2. Çoklu monitör, karışık DPI ve uzun süreli açık oturumda konum, kaynak bırakma ve ses modeli yükleme gecikmelerini ölç.
3. İsteğe bağlı yerel işaret karakteri için farklı stil paketlerini destekle. Mevcut eklemler tek tam boy referansa göre ayarlı.

## Bitti
- Kompakt mikrofon ve italik T, tüplü televizyon geçişi, yazma odağı ve onay koruması · ccc7a97. Görünmeyen Windows masaüstünde 56 kontrol geçti. 12 aç/kapa turunda GDI nesneleri 113 olarak kaldı. Testte renkli arka plan ve ekran kaydı yok.
- Oturma, düşünme ve uyku, tek tıklamada tek tepki, dar kapı labirenti · 7e4af43. İlk otomatik sahne 6–9 dk, sonrakiler 12–18 dk, dinlenme pozu değişimi 3–5 dk.
- 4 × 2 konuk sayfaları ve altı yeni poz paketi · 8a60f93. Altı konuk sayfasındaki tüm 48 pozun önbellek temizliği öncesi ve sonrası denetimi geçti.
- Düello, pizza molası, ejderha, tavşan, kedi, kuzgun ve kurye hareketleri · 62f08c4. Yerel karakterin beş farklı eklemli işareti ve şeffaf köşeleri kontrol edildi.
- Uyanma geçişleri, dönüşler ve kenar hareketleri düzeltildi. Altı konuk sahnesinin başlangıcı iki yönde denetlendi. Son sahne testi dört başlangıç durumu ve üç konumda 143.164 oyuncu örneğini denetledi. Aynı test çıkarılan dağıtım arşivinde de geçti.
- Vosk ve çok dilli Whisper · ff66f01, 9139fe8, 4c95b1c. 90 ses kontrolü geçti. Sentetik Türkçe kayıtta hem manuel hem sıcak mod gerçek modellerle “Değişiklikleri GitHub'a push et. Sonra testleri çalıştır.” metnini üretti. Canlı mikrofon açılmadı.
- T3 seçim ve arka plan iletimi · 0ec0c70, 381a7cd. 33 sahte CLI kontrolü ve kurulu CLI ile listeleme geçti. Canlı mesaj gönderilmedi.
- Tek adımda eklemli çizim · 1d880b0. 1.200 kare için çizim CPU süresi 4,36 sn'den 1,47 sn'ye indi. Kompakt sürümde mikrofon kapalıyken 22 saniyelik örnek sonunda çalışma kümesi 35,2 MiB, özel bellek 24 MiB. Bu aralıkta CPU sayacı artmadı.
- Temiz dağıtım paketi ve paket içeriği denetimi tamamlandı. Kişisel referanslar olmadan sahne testleri geçti.

## Bilinen sınırlar
- Yerel tam boy işaret karakteri oluşturulan yeni bir çizim yerine sağlanan referansın hareketli parçalarını kullanıyor. Dağıtımda bu özel dosya bulunmadığından büyüleri tavşan yapıyor.
- Gerçek ses doğruluğu mikrofona ve aksana göre değişir. Gönderim öncesinde taslağı incele. Ek proje klasörleri uygulama kapanınca unutuluyor.

## Çalıştırma
- Yeniden derlemeden önce açık uygulamayı bildirim alanından kapat. İlk kurulumda `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Voice -Test -Run` çalıştır. Sonraki testlerde `-Voice` atlanabilir.
- Arayüz testleri ayrı bir masaüstünde çalışır. `StageTests.exe --windows` ekranda sahne açtığı için normal kontrollerde kullanma.
- Dağıtım için derlemeden sonra `.\scripts\package.ps1` çalıştır. Yalnızca oluşturulan ZIP dosyasını paylaş.

