# Chibi Assistant ilerleme kaydı
Son güncelleme 2026-12-24

## Şu an
- Kıvılcım üçüncü ana karakter. 32 piksel pozu var. Nel’in iki sahnesi ve Mango ile toplam 30 sahne bulunuyor. Özel referans dosyaları dağıtıma alınmıyor.
- Beş düello tarzı ve sekiz pozlu Geralt paketi etkin. Giriş, çıkış ve işaretler iki yönde çalışıyor. Menüden doğrudan tarz seçilebiliyor.
- Ek T3 proje klasörleri ve görünüm tercihleri bu bilgisayarda saklanıyor. Her açılışta mikrofon kapalı ve ses çözücü yerel. Bulut izni yalnızca oturum boyunca geçerli.

## Sırada
1. Kullanıcı özgün referansları kendisi düzeltecek. Ejderha ve kedide eski çizimlere (`guests.png`) dönüş kararı bekleniyor. Eski sayfada bu karakterler için daha az poz var.
2. Kullanıcının kendisinin başlattığı gerçek mikrofon oturumunda farklı ses düzeylerinde uyandırma, teknik terimler ve çevre gürültüsünü değerlendir. Kullanıcının onayıyla ilk gerçek T3 iletimini kontrol et.
3. Sanal ekran konumları sınandı. Farklı DPI kullanan fiziksel monitörler arasında taşıma ve tam günlük kaynak tüketimi hâlâ gerçek donanımda gözlenecek.

## Bitti
- Onaylı her taslak varsayılan olarak Scratch içinde Sonnet 5.6 High ile yeni sohbet başlatır. T3 kapalıysa Windows uygulaması açılır ve teslimden önce salt okunur sorguyla hazır olması beklenir. Sağ tıktan tek gönderimlik eski sohbet seçilebilir. Eski hedef dosyası artık okunmaz.
- Yedi test paketi ve 94 arayüz kontrolü geçti. Sahte T3 ile gecikmeli açılış, iptal, iki ayrı taslak ve belirsiz teslim sınandı. Kurulu T3 ile salt okunur liste ve boş giriş reddi doğrulandı. Açık T3 oturumu kapatılmadı. Gerçek kapalıdan açılış ve ilk Sonnet sohbeti kullanıcı gönderimiyle doğrulanacak.
- Bildirim alanında ayrı mikrofon ve italik T var. Bar gizlenince mikrofon duruyor, taslak ve karakter kalıyor. Barın konumu, görünürlüğü ve sabitleme tercihi yerelde hatırlanıyor. Sabitleme kapalıyken yeni konukların diğer uygulamaların önüne çıkmaması ayrı bir pencereyle sınandı.
- Önceki AGY ayarı artık okunmuyor. Bulut için her oturumda ayrı onay gerekiyor. Örnek kayıtta yerel Whisper yaklaşık 1,7 saniyede “GitHub'a push et” ifadesini çözdü. Fiziksel mikrofon kullanılmadı.
- Kapı geçişleri koyu kemere, yansımalar aynanın camına göre ayarlandı. Neon üç ana karakteri iki yönde izledi. Yedi sahnelik tekrarda Windows çizim tamponu değişimleri 722’den 157’ye indi. 105 yakınlaştırma adımında altı tampon kullanıldı. 66 arayüz kontrolü geçti · d617b19.
- Derleme sırasında açık olan değişmemiş kareler yeniden yazılmıyor. Kilitli, eksik ve bozuk dosyalarla paketleme sınandı · f3ff3d6.
- Sıcak modda gürültü düzeyi komutlar arasında korunuyor. Modelin açılmasını beklerken sıraya giren sessizlik yanıt süresinden düşülmüyor. Vosk yardımcı işleminde 30 kısmi sıfırlamadan sonra ilk kelimenin bitişi yine 0,54 saniye çıktı. İki mod da çok dilli yerel dikteyle yeniden denendi.
- Durum yazısı iki yandan da taşacaksa mikrofon ve T düğmelerinin üstüne veya altına geçiyor. Dört ekran alanı, altı ölçek ve 21 konumla 504 yerleşim sınandı. Bunlar sanal koordinat testleri.
- Görünmeyen test masaüstünde 360 sahne başlangıcı ve kesintisinden sonra GDI nesnesi sayısı 150 olarak kaldı. Mikrofon kullanmayan sıcak mod testinde 20 saniye sessizlikte 15,6 ms işlemci süresi ölçüldü. Bu ölçüm yalnızca ses test sürecine ait.
- Kıvılcım’ın Küçük Nel başına konarken yön değiştirmesi giderildi. Üç ana karakterin de bekleme pozu kontrol ediliyor · 247e265.
- Ses kuyruğu ve konuşma algılayıcısı ısındıktan sonra 90.000 sessiz kareyi aynı tamponlarla işledi. Elle bitirme, model yüklenirken gelen konuşmanın sonunu koruyor. Yerel Vosk ve Whisper, örnek kayıttaki “GitHub'a push et” ifadesini sıcak ve tek seferlik modlarda tanıdı.
- Çıkarılmış Windows paketinde 208 poz ve 30 sahne doğrulandı. Dört başlangıç pozu ve üç ekran konumunda 197.954 oyuncu örneği geçti. Ayrı masaüstünde 61 arayüz kontrolü geçti. Nel’in toz bulutu ve baş üstünde bekleme pozu ile Mango’nun dönüşü videodan incelenerek ayarlandı.
- Kıvılcım’ın iki 4 × 4 sayfası ve Mango’nun sekiz pozu eklendi. Piksel paketinde en yakın komşu örneklemesi kullanılıyor, sağa bakan koşu çizimleri sahne yönüne göre çevriliyor.
- Nel’in iki formu ayrı 4 × 2 sayfalarda. Mavi ile birleşik sarılma ve baş üstünde bekleme pozları var. Diğer paketlerde seçili ana karakter korunuyor. Baş üstünde beklerken poz değişimi duruyor.
- Carbon beş düelloyu ve pizzayı iki yönde, top ve saatçiyi sağ yönde videodan inceledi. Neon ikinci turda Aard inişini, Quen sekmesini, Yrden’in konumunu, Igni alevini ve daralan kapı geçişlerini doğruladı. Sonraki turda düello, saatçi, pizza ve top zamanlamaları düzeltildi. Temas testleri kıvılcım çizgilerini dışarıda bırakıyor.
- Kıvılcım’ın selamında el bilekten hareket ediyor. Bekleme ve yorulma pozları ekranın geniş tarafına bakıyor. Aynadaki görüntü küçültüldü.
- T3 klasörlerinin hedef sohbetten ayrı saklanması ve yinelenen yolların elenmesi · b84f350.
- Geralt’ın beş işareti artık aynı şeffaf çizim paketini kullanıyor. Özel fotoğraf işleme ve yerel eklem bağımlılığı kaldırıldı. Igni avuçtan şekere uzanıyor, Yrden hayaleti yüzün uzağında beliriyor, Quen topu Mavi’nin üstünden sektiriyor.
- Dante’nin beş tarzında bakış, ayak kayması, boy oranı, kılıç teması, son hamlede sıçrama ve menü sırası iki yönde test ediliyor. Kılıç ucu dolu köşeye değebildiği için arka plan kontrolü kenar ve köşe alanlarını tarıyor. 152 poz kontrol edildi.
- Neon, beş işareti ve kapıları her iki yönde, kedi, tavşan, kuzgun, ejderha ve tilkiyi bir yönde video olarak inceledi. Sonrasında inişler, kapıların açılıp kapanması, son sıradaki takip aralığı ve kuzgunun inişi düzeltildi.
- İsteğe bağlı AGY dikte çözücüsü, konuşma sonrası tıklamayla bitirme, 90 sn sınır · 79e3e07. Aynı 8 insan kaydında kelime hatası %15'ten %2'ye indi, yanıt yaklaşık 10 sn. Yalnızca kayıtlarla denendi, gerçek mikrofon açılmadı.
- `Asistan.exe` başlatıcısı ve Başlat menüsü kısayolu · 788367d. İkon Mavi'nin mevcut çiziminden üretilir.
- Bakış yönleri, konuk boyutları, giriş ve çıkışlar, sıçrama süreleri · 8bdea30, 2a644f0 ve da87ffe. Tıklama tepkileri tek poz kuralını korur.
- Sahne zamanlayıcısı 30 ms yerine 15 ms. Penceresiz ölçümde 29 yerine 55 kare/sn. Beklerken zamanlayıcı kapalı.
- Kompakt mikrofon ve italik T, tüplü televizyon geçişi, yazma odağı ve onay koruması · ccc7a97. Görünmeyen Windows masaüstünde 56 kontrol geçti. 12 aç/kapa turunda GDI nesneleri 113 olarak kaldı. Testte renkli arka plan ve ekran kaydı yok.
- Oturma, düşünme ve uyku, tek tıklamada tek tepki, dar kapı labirenti · 7e4af43. İlk otomatik sahne 6–9 dk, sonrakiler 12–18 dk, dinlenme pozu değişimi 3–5 dk.
- 4 × 2 konuk sayfaları ve altı yeni poz paketi · 8a60f93. Altı konuk sayfasındaki tüm 48 pozun önbellek temizliği öncesi ve sonrası denetimi geçti.
- Düello, pizza molası, ejderha, tavşan, kedi, kuzgun ve kurye hareketleri · 62f08c4. İlk işaret sürümünün yerini eebca85 ile chibi pozları aldı.
- Uyanma geçişleri, dönüşler ve kenar hareketleri düzeltildi. Altı konuk sahnesinin başlangıcı iki yönde denetlendi.
- Vosk ve çok dilli Whisper · ff66f01, 9139fe8, 4c95b1c. 90 ses kontrolü geçti. Sentetik Türkçe kayıtta hem manuel hem sıcak mod gerçek modellerle “Değişiklikleri GitHub'a push et. Sonra testleri çalıştır.” metnini üretti. Canlı mikrofon açılmadı.
- T3 seçim ve arka plan iletimi · 0ec0c70, 381a7cd. 33 sahte CLI kontrolü ve kurulu CLI ile listeleme geçti. Canlı mesaj gönderilmedi.
- Tek adımda eklemli çizim · 1d880b0. 1.200 kare için çizim CPU süresi 4,36 sn'den 1,47 sn'ye indi. Kompakt sürümde mikrofon kapalıyken 22 saniyelik örnek sonunda çalışma kümesi 35,2 MiB, özel bellek 24 MiB. Bu aralıkta CPU sayacı artmadı.
- Temiz dağıtım paketi ve paket içeriği denetimi tamamlandı. Kişisel referanslar olmadan sahne testleri geçti.

## Bilinen sınırlar
- İlk dört düello tarzında ayrı yürüme çizimleri yok. Gerçek ses doğruluğu mikrofona ve aksana göre değişir. Gönderim öncesinde taslağı incele.

## Çalıştırma
- Yeniden derlemeden önce açık uygulamayı bildirim alanından kapat. İlk kurulumda `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Voice -Test -Run` çalıştır. Sonraki testlerde `-Voice` atlanabilir.
- Arayüz testleri ayrı bir masaüstünde çalışır. `StageTests.exe --windows` ekranda sahne açtığı için normal kontrollerde kullanma.
- Dağıtım için derlemeden sonra `.\scripts\package.ps1` çalıştır. Yalnızca oluşturulan ZIP dosyasını paylaş.
- Hareketi masaüstü kaydı almadan incelemek için uygulamayı derledikten sonra aşağıdaki komutları kullan. Video için PATH üzerinde FFmpeg gerekir. `--film 30` kaldırıldığında iki yönün örnek karelerini içeren PNG sayfaları çıkar.

```powershell
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /platform:x64 /r:System.Drawing.dll /out:build\SceneReel.exe src\Stage\Art.cs src\Stage\Puppet.cs src\Stage\Scenes.cs src\Stage\Signs.cs src\Stage\Visits.cs src\Stage\Reunion.cs src\Stage\Mango.cs tests\SceneReel.cs
.\build\SceneReel.exe --scene Duel,Pizza,Signs,Doors,Reunion,Hideaway,Roll --film 30 --out build\review
```

