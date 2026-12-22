# Üç farklı Windows yaklaşımı

Bu karşılaştırma kaynak kodu, proje belgeleri ve sınırlı bir yerel ölçüme dayanır. Kullanıcıların hata bildirimleri bir sorunun ne kadar yaygın olduğunu göstermez.

| Konu | GoodbyeDPI-Turkey | SplitWire-Turkey | Turna ön izleme |
| --- | --- | --- | --- |
| Kapsam | Windows ağ katmanında paket işleme ve isteğe bağlı alan adı listesi | Seçili uygulama, tünel ve sistem geneli seçenekler | Seçili tarayıcı profili ve deneysel Discord başlatıcısı |
| Kurulum | Yönetici olarak komut dosyası veya Windows hizmeti | Yönetici izniyle farklı araçların kurulumu ve yönetimi | Kullanıcı oturumunda tek program, sürücü ve hizmet yok |
| Seçim | Birden çok hazır komut dosyası | Hazır ayarlar, otomatik test ve profil yönetimi | Her alan adı için bağımsız deneme ve kısa süreli önbellek |
| DNS | Başlangıç komutunda UDP yönlendirmesi | İsteğe bağlı sistem DNS’i, Windows DoH veya DNSCrypt | Mevcut DNS ve gerektiğinde uygulama içi DoH |
| Ses ve oyun | Ağ genelinde etkisi olabilir | WireSock gibi tünellerle ses trafiği seçenekleri | UDP taşınmaz, Roblox yalnızca web |
| Kapanış | Başlatma biçimine göre konsol kapatma veya hizmet kaldırma | Hizmet ve DNS yönetimi seçenekleri | Yerel dinleyici kapanır. Ayrı tarayıcı profili kalabilir |

## Tasarım kararlarının dayanağı

**GoodbyeDPI-Turkey.** [Türkiye başlangıç betiği](https://github.com/cagritaskn/GoodbyeDPI-Turkey/blob/master/windows/turkey_dnsredir.cmd#L8) sabit bir yönlendirme ve TTL ayarı seçer. [Windows motoru](https://github.com/cagritaskn/GoodbyeDPI-Turkey/blob/master/src/goodbyedpi.c#L323) WinDivert kullanır. [Proje rehberi](https://github.com/cagritaskn/GoodbyeDPI-Turkey#s%C4%B1k-kar%C5%9F%C4%B1la%C5%9F%C4%B1lan-sorunlar) bazı sitelerde yavaşlık yaşandığında farklı betikler önerir. Bu yaklaşım vekil sunucu kabul etmeyen uygulamalara erişebilir. Bedeli, yüksek yetki ve daha geniş etki alanıdır.

**SplitWire-Turkey.** [Uygulama bildirimi](https://github.com/cagritaskn/SplitWire-Turkey/blob/42417b7d48590eb8b4a2d6a439535dc7159bb7f1/src/SplitWireTurkey/app.manifest#L8) yönetici yetkisi ister. [Kullanım rehberi](https://github.com/cagritaskn/SplitWire-Turkey#kullan%C4%B1m-rehberleri) farklı tünel ve uygulama seçeneklerini anlatır. Otomatik kurulumda bağlantı ön kontrolü, DNS durumunu saklama ve ikinci doğrulama gibi güçlü özellikler vardır. [İncelenen otomatik kurulum kodu](https://github.com/cagritaskn/SplitWire-Turkey/blob/42417b7d48590eb8b4a2d6a439535dc7159bb7f1/src/SplitWireTurkey/MainWindow.AutoSetup.cs#L288-L332) beş hedefi birlikte değerlendirir ve HTTPS yanıtı geldiyse durum kodundan bağımsız olarak erişim kaydeder. Bu tespit yalnızca o kontrol akışına aittir. Projenin ayrıca [ayrıntılı Discord tanısı](https://github.com/cagritaskn/SplitWire-Turkey/blob/42417b7d48590eb8b4a2d6a439535dc7159bb7f1/src/SplitWireTurkey/MainWindow.DiscordConnectionTest.cs) vardır.

**Turna.** Kullanıcı yalnızca seçtiği hedefleri sınar. API beklenen Gateway adresini döndürmeli, WebSocket açılmalı, CDN bir PNG yanıtı vermelidir. Güncelleme sunucusu için yalnızca TLS ölçülür. Bir HTTP hatası başarısız kontrol olarak gösterilir ve alan adı başka bir DNS sağlayıcısıyla yeniden denenmez. Geçerli bir sunucu yanıtı gelmişse sayfa kullanıcıya iletilebilir. Böylece örneğin giriş sayfasına yönlendirmeyi kullanıcı görebilir.

## Sınırlar

Vekil sunucu desteği olmayan uygulamalar, UDP ve oyun istemcileri için SplitWire’ın seçenekleri daha geniştir. Turna’nın ilk temasında başarısız denemeler bekleme yaratabilir. Aktif bir sistem aracı Turna’nın testlerini de etkileyebilir. [Gecikme deneyi](OLCUM.md) genel bir üstünlük iddiasını desteklemiyor.
