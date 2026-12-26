# Bağlantı mimarisi

Turna, Windows’ta kullanıcı oturumunda çalışan bir WPF arayüzünden ve .NET ağ kitaplığından oluşur. İstemci kendi TLS oturumunu kurar ve sunucu sertifikasını doğrular. Turna kök sertifika yüklemez ve geçen HTTPS içeriğini çözmez.

## Bağlantı yolları

| Kaynak | Giriş | İzin verilen hedefler |
| --- | --- | --- |
| Edge veya Chrome | PAC ve CONNECT için `127.0.0.1:17653` veya boş bir yerel port | Seçili alan adları |
| Discord masaüstü | Ayrı bir yerel port, PAC ve işlem düzeyinde HTTPS vekili | Discord alan adları |
| Geçici onarım | Yalnızca etkin olduğu sürede `127.0.0.27:443` | Sabit `updates.discord.com:443` |
| Ses verisi | Discord’un kendi UDP bağlantısı | Discord’un seçtiği ses sunucusu |

- [Scope](../src/Turna.Core/Targets.cs) alan adlarını etiket sınırında eşleştirir. Özel hedef yalnızca girilen tam addır. PAC, seçili HTTPS ve WSS isteklerini yerel vekile gönderir. Diğer sitelere doğrudan bağlanır.
- [Session](../src/Turna.Core/Session.cs) hedefi tekrar denetler. 443 dışında yalnızca Discord seçiliyken `*.discord.media:2048` kabul edilir. Başlık sınırı 8 KiB, toplam eşzamanlı bağlantı sınırı 128’dir. Varsayılan port doluysa uygulama boş bir yerel port seçebilir. Güncel PAC adresi Ayarlar ekranındadır.
- [DiscordDesktop](../src/Turna.Core/DiscordDesktop.cs) önce resmî kurulum başlatıcısını, eski kurulumlarda sürüm klasörünü kullanır. PAC ayarı ve `HTTPS_PROXY` yalnızca yeni işlem ağacına verilir. Bazı güncelleyiciler bu ayarları kullanmaz.
- Masaüstü bağlantısı için ayrı port, tarayıcı ve tanılama isteklerinin masaüstü göstergelerini tetiklemesini önler. Yanıt göstergesi o hedefteki ilk geri iletimi sayar. Uygulama kimliğini veya hesap girişini kanıtlamaz.

## Yol seçimi

[Routes](../src/Turna.Core/Routes.cs) aynı hedef ve port için eşzamanlı denetimleri birleştirir. Yerleşik hedeflerde ve Discord ses sunucularında sistem DNS’i ve isteğe bağlı şifreli DNS ile sertifikası doğrulanan bağlantılar ölçülür. Birden fazla yöntem çalışırsa üçer TLS örneği alınır. Son denemesi başarısız yöntem elenir. Başarı sayısı yüksek, ardından ortanca süresi kısa olan yöntem seçilir. Alan adı başına ilk sorgu süresi de ölçüme girebilir.

[Probes](../src/Turna.Core/Probes.cs) seçilen yöntemle hedefe özel kontrolü yapar. Bir taşıma hatasında sonraki aday denenebilir. Sunucu HTTP hatası döndürürse hata olduğu gibi raporlanır. Özel siteler ve diğer alt alanlarda ilk çalışan yöntem kullanılır. Başarılı bağlantılar beş dakika, ulaşılamayan hedefler yaklaşık 15 saniye bellekte tutulur.

[Dialer](../src/Turna.Core/Dialer.cs) özel ve ayrılmış IP aralıklarını eler. Doğrulanan IP’ye bağlanır. [OpeningStream](../src/Turna.Core/OpeningStream.cs) ilk TLS iletisini gerektiğinde iki TCP yazımı veya [iki TLS kaydı](https://www.rfc-editor.org/rfc/rfc8446.html#section-5.1) ile gönderir. El sıkışma verisi ve sonraki kayıtlar değişmez.

## Ağ ve oturum değişiklikleri

[Ağ izleyicisi](../src/Turna/NetworkMonitor.cs) yalnızca açık oturumda Windows bağlantı ve adres değişikliklerini dinler. Eski denemeler iptal edilir. DNS önbelleği ve hedefe göre seçilen yollar geçersiz kılınır. Önceki ağdan geç dönen sonuçlar yeni sonuçların üzerine yazılmaz. Kurulmuş veri akışları açılan oturuma bağlı kalır.

Otomatik yenileme açıksa son ağ bildiriminden üç saniye sonra seçili hedefler yeniden ölçülür. Geçici onarım sırasında ölçüm ertelenir. Otomatik yenileme kapalıysa **Ölçümler → Yeniden ölç** kullanılabilir.

[Masaüstü göstergeleri](../src/Turna.Core/DesktopProgress.cs) yalnızca son başlatmadan sonra gelen yanıtları dikkate alır. Ses sunucusu sayacı da ilk yanıtı bekler. Bu göstergeler oturum açıldığını veya ses aktarıldığını doğrulamaz.

[Tercihler](../src/Turna.Core/Preferences.cs) kullanıcıya özel küçük bir dosyaya geçici dosya üzerinden yazılır. Bozuk veya 4 KiB üzerindeki kayıtlar yok sayılır. Uygulamayı ikinci kez açmak mevcut pencereyi geri getirir.

## Geçici güncelleme onarımı

[UpdateBridge](../src/Turna.Core/UpdateBridge.cs) şifreli DNS ile sınanmış yolu sabitler. Windows’taki yerel kayda geri dönmez. Dinleyici yalnızca sabit hedefe veri taşır. Bu özellik genel bir 443 vekili açmaz.

[UpdateHelper](../src/Turna/UpdateHelper.cs) Windows onayıyla ayrı bir işlem olarak çalışır. Kullanıcıya özel erişim listesi ve işlem kimlikleriyle denetlenen yerel kanaldan başlatma ve durdurma sinyallerini alır. [UpdateHosts](../src/Turna.Core/UpdateHosts.cs) sabit Windows dosyası ve sabit ad ile çalışır. Bir dosya yolu veya hedef adres parametresi kabul etmez. Mevcut bir eşleme varsa ekleme durur. Normal kapanışta, süre dolduğunda veya arayüzle iletişim kesildiğinde işaretli kayıt kaldırılır. [Kurtarma adımları](DISCORD.md)

## Sınırlar

PAC kullanmayan istemciler doğrudan bağlanabilir. Tarayıcı profilindeki önceki pencereleri, hedefleri veya dinleme portunu değiştirmeden önce kapat. Yerel kullanıcıların tümü açık portları kullanabilir. UDP denetimi isteğe bağlıdır ve [Cloudflare STUN](https://developers.cloudflare.com/realtime/turn/) üzerinden yapılır. Bağlantı süreleri ağ ve sunucu yüküne bağlıdır.
