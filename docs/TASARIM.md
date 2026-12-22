# Bağlantı nasıl kuruluyor?

1. [Scope](../src/Turna.Core/Targets.cs) seçimi normalleştirir. Discord ve Roblox aileleri etiket sınırında eşleşir. Özel site yalnızca tam eşleşir. IP, kullanıcı bilgisi, URL ve bağlantı noktası kabul edilmez.
2. [Session](../src/Turna.Core/Session.cs) sadece IPv4 geri döngü adresinde dinler. PAC dosyası HTTPS ve WSS için vekil sunucu seçer. Bağlantı sunucusu kapsamı tekrar denetler ve sadece 443’e CONNECT kabul eder. İstek başlığı 8 KiB, yerel istemci sayısı 128 ile sınırlıdır.
3. [Routes](../src/Turna.Core/Routes.cs) her hedefin ilk başarılı yöntemini bellekte tutar. Aynı alan adına eşzamanlı gelen istekler bir kontrolü paylaşır. Başarılı taşıma yolu beş dakika, ulaşılamayan hedef 15 saniye sonra tekrar denenir. İlk listede bulunmayan izinli alt alanlar kullanıldıklarında TLS ile sınanır.
4. [Dialer](../src/Turna.Core/Dialer.cs) çözülen IPv4 ve IPv6 adreslerini süzer. Yerel, özel ve belgeler için ayrılan adreslere bağlantıyı reddeder. Kabul edilen IP’ye doğrudan bağlanır. HTTPS üzerinden DNS için [Cloudflare](https://developers.cloudflare.com/1.1.1.1/encryption/dns-over-https/make-api-requests/dns-json/) veya [Google](https://developers.google.com/speed/public-dns/docs/doh/json) kullanılabilir. Sistem DNS’i tek başına da seçilebilir.
5. [Probes](../src/Turna.Core/Probes.cs) sunucunun TLS kimliğini ve hedefe göre HTTP, içerik türü veya WebSocket yanıtını sınar. Başarısızlıklar yalnızca türleriyle raporlanır. Yönlendirme izlenmez. TLS ile ulaşılabilen bir sunucunun HTTP hatası kullanıcıya iletilebilir fakat yeşil kontrol üretmez.
6. [OpeningStream](../src/Turna.Core/OpeningStream.cs) gerektiğinde ilk açık ClientHello iletisini iki TLS kaydında taşır veya iki ayrı TCP yazımı yapar. [TLS kayıt katmanı](https://www.rfc-editor.org/rfc/rfc8446.html#section-5.1) bir el sıkışma iletisinin ardışık kayıtlara bölünmesine izin verir. El sıkışma içeriği ve sonraki kayıtlar korunur. TCP yığını ayrı yazımları birleştirebilir. Her sunucu her yöntemi kabul etmeyebilir.
7. Tarayıcı veya [Electron tabanlı uygulama](https://www.electronjs.org/docs/latest/api/command-line-switches#--proxy-serveraddressport) kendi TLS bağlantısını kurar. Turna bu oturumun özel anahtarlarına erişmez, kök sertifika kurmaz veya HTTPS gövdesini çözmez. Bağımsız test isteklerinin yanıtları kullanıcı oturumlarından ayrıdır.

## Bilinen sınırlar

- Oturumu başlatmak, zaten açık tarayıcılara veya uygulamalara etki etmez. Hedefleri değiştirdiğinde önceki Turna tarayıcı pencerelerinin tümünü kapat. Tarayıcı PAC dosyasını önbelleğe alabilir.
- Tarayıcı PAC indirmede başarısız olursa doğrudan bağlanmayı deneyebilir. Bu araç bir erişim denetimi veya kimlik gizleme sistemi değildir.
- Aynı bilgisayardaki süreçler açık vekil sunucuya ulaşabilir. Sunucu bağlantı hedefini denetler. Uçtan uca şifreli bağlantılardaki her isteğin içeriğini veya gerçek uygulama kimliğini denetlemez.
- Birden fazla deneme gerekirse ilk bağlantı süresi uzar. Her deneme en fazla altı saniye sürer. Oturumu durdurmak bekleyen işlemleri iptal eder.
- Turna bilinen bazı ağ araçlarının işlem adlarını kontrol eder. Araç adı rapora yazılmaz. Saptanamayan hizmetler de ölçümü etkileyebilir.
