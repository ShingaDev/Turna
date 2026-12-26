# Testler ve ölçümler

## Yerel doğrulama

Windows x64 ve .NET 10 SDK ile depo kökünde çalıştır.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release --no-build
dotnet run --project tools/Turna.Preview -c Release --no-build
dotnet run --project tools/Turna.Preview -c Release --no-build -- --verify-helper
```

Testler dış sunuculara bağlanmadan yol seçimini, DNS yanıtlarını, bağlantı sınırlarını, ağ değişimini, açık akışların korunmasını, zaman aşımını, tercihleri ve iptali sınar. Onarım testleri bellek akışlarında çalışır. Yardımcı iletişim testi yönetici yetkisi istemez ve sistem dosyasını açmaz.

Paketleme sırasında `Turna.exe --self-test` yayımlanacak dosyanın içinden pencereyi görünmeden oluşturur, iki yerel yapılandırmayı okur ve yardımcı işlemle iletişimi sınar. Başarılı olduğunda çıkış kodu sıfırdır. Discord’u açmaz, dış ağa bağlanmaz ve yönetici yetkisi istemez.

## İsteğe bağlı ağ testleri

```powershell
dotnet run --project tests/Turna.Tests -c Release --no-build -- --live --edge --edge-discord
dotnet run --project tests/Turna.Tests -c Release --no-build -- --voice
dotnet run --project tests/Turna.Tests -c Release --no-build -- --quality
dotnet run --project tools/Turna.Preview -c Release --no-build -- --live --quality
```

- `--live` ile Discord, Roblox Web ve example.com üzerinde DNS, TLS, HTTP, CONNECT ve WebSocket denetimleri yapılır. Tarayıcı testleri geçici profil kullanır.
- `--voice` Cloudflare STUN’a küçük bir UDP isteği gönderir. Mikrofon kullanılmaz.
- `--quality` Discord içerik sunucusundaki küçük bir görseli indirir ve ölçüm sonucunu JSON olarak verir.
- Son komut arayüzü `artifacts/preview` klasörüne çizer. Canlı ölçümlerden sonra çevrimdışı kalma ve ağ değişimi bildirimlerini simüle eder. Bilgisayarın ağ ayarlarını değiştirmez.

[Masaüstü kabul testi](DISCORD.md) için uygulamada geçit göstergesiyle birlikte gerçek Discord penceresini kontrol et. Sesli sohbeti doğrulamak için bir kanala kendin katıl. Otomatik testler bu iki adımı gerçekleştirmez.

## Sonuçların anlamı

**Ölçümler** ekranında her satırın sağındaki süre seçilen yoldaki son kontrolün süresidir. Satırı açtığında aynı hedefteki TLS denemelerinin başarı sayısını ve ortanca süresini görebilirsin. JSON raporu hedef türünü, kullanılan yöntemi ve ölçümleri içerir. Özel alan adı, IP adresi veya hesap bilgisi içermez. [Örnek ölçüm kartı](images/card.png)

**Performans** ekranında bir hazırlık isteğinin ardından 12 tur çalışır. Her turda yeni bir istemciyle ve ortak istemciyle birer istek gönderilir. İlk başlayan istemci her turda değişir. Zamanlayıcı yanıt gövdesi alındığında durur. HTTP 200, PNG içerik türü, başlık ve dosya sonu doğrulanır.

- Ortanca ve P95 yalnızca başarılı isteklerden hesaplanır. En yakın sıra yöntemiyle 12 başarılı örneğin P95 değeri en yavaş örnektir.
- Ortak istemci gerektiğinde bağlantıyı yeniden kurar. Sistem DNS ve TLS bilgilerini yeniden kullanabilir.
- İlk yol seçimi ve hazırlık isteği süreye girmez. İptal edilen test tamamlanmış sonuçlara eklenmez. Son üç tamamlanan test bellekte kalır. JSON dosyasına en son test kaydedilir.

Bu değerler istek süresini gösterir. Oyun veya sesli görüşme gecikmesi için ilgili uygulamanın bağlantı göstergesini kullan.
