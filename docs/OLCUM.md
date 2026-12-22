# Gecikme ve doğrulama

**Bu ölçümde Turna ile GoodbyeDPI arasında belirgin bir hız üstünlüğü görülmedi.** Tek bir Windows 11 x64 bağlantısında aynı Discord CDN görseli indirildi. Her hücre 12 başarılı isteğin medyanıdır. Düşük değer daha kısa süreyi gösterir.

| Koşul | Yeni HTTPS bağlantısı | Açık bağlantıyı yeniden kullanma |
| --- | ---: | ---: |
| GoodbyeDPI-Turkey açık, Turna yok | 47,26 ms | 18,72 ms |
| GoodbyeDPI-Turkey ve Turna birlikte | 45,71 ms | 19,33 ms |
| Yalnızca Turna | 46,70 ms | 20,24 ms |

İlk iki koşul art arda çiftler halinde, sıra değiştirilerek ölçüldü. Sonra GoodbyeDPI kapatıldı. Sistem yolu Discord’a erişemedi. Turna’nın şifreli DNS ve iki TLS kaydı kullanan yöntemi başarılı oldu. Yalnızca Turna koşulu sonraki bir zaman diliminde ölçüldü. SplitWire ile bir performans deneyi yapılmadı.

## Bu sayılar neyi ölçüyor?

.NET HTTP istemcisi, küçük bir PNG’nin isteği başlatıldığı andan gövdesi tamamen alınana kadar geçen süreyi ölçer. Ölçümden önce bağlantı yöntemi seçilir ve bir ısınma isteği yapılır. İlk sütunda her isteğin yeni bir HTTP istemcisi ve bağlantı havuzu vardır. İşletim sistemi DNS ve TLS oturum bilgilerini yeniden kullanabilir. İkinci sütunda aynı istemci tekrar kullanılır.

Bu değerler ilk açılış süresini, yöntem aramayı, büyük indirme hızını, oyun pingini veya ses gecikmesini ölçmez. Farklar ağdaki anlık değişimden kaynaklanabilir. Ayrı zamanlarda alınan bu kadar küçük iki örneklem tüm sağlayıcıları temsil etmez.

## Tekrarlama

Windows’ta .NET 10 SDK ile depo kökünde çalıştır. Önce hangi ağ araçlarının açık olduğunu not et. Kendi denetimindeki koşullarda her seferinde bir değişkeni değiştir.

```powershell
dotnet run --project tests/Turna.Tests -c Release -- --benchmark
dotnet run --project tests/Turna.Tests -c Release -- --benchmark --turna-only
```

İlk komut sistem yolu ile Turna’yı sırayla dener. Sistem yolu görsele ulaşamazsa otomatik olarak yalnızca Turna’yı ölçer. İkinci komut doğrudan Turna ölçümüne geçer. Program başka bir aracı durdurmaz veya başlatmaz. Deneme sırasında beklenmeyen HTTP yanıtında işlem sonlanır.

## Doğrulama seçenekleri

```powershell
dotnet run --project tests/Turna.Tests -c Release
dotnet run --project tests/Turna.Tests -c Release -- --live
dotnet run --project tests/Turna.Tests -c Release -- --edge --edge-discord
```

- Varsayılan 25 kontrol harici sitelere istek göndermez. Alan adı sınırları, özel IP reddi, eksik başlıklar, rota seçimi, TLS kayıtlarının bütünlüğü, güvenilmeyen sertifika reddi, eşzamanlı istekler ve kapanış bunlara dahildir.
- `--live` seçeneği example.com, Discord ve Roblox ile Cloudflare ve Google DNS’e bağlantı kurar. Yerel CONNECT üzerinden HTTPS ve Discord WebSocket açılışı da doğrulanır. Kullanıcı hesabı gerekmez.
- `--edge` ve `--edge-discord` ayrı geçici Edge profilleriyle PAC üzerinden örnek sayfayı ve Discord API’sini sınar. Hem yanıtı hem de yerel sunucunun bağlantı sayacını kontrol eder.
- Windows masaüstü Discord istemcisinde oturum açma, güncelleme indirme ve sesli görüşme test edilmedi.
