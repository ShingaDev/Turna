# Testler ve ölçümler

## Yerel doğrulama

Windows x64 ve .NET 10 SDK ile depo kökünde çalıştır.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release --no-build
dotnet run --project tools/Turna.Preview -c Release
dotnet run --project tools/Turna.Preview -c Release -- --verify-helper
```

İlk test grubu dış sunuculara bağlanmaz. Gerçek hosts dosyası yerine bellek akışlarını kullanır. Bunlarla mevcut kaydın korunması, dosya sonundaki satır ayracı, geri alma ve eşzamanlı düzenleme sınanır. Yerel TCP testleri bağlantı sınırlarını, tam çift yönlü iletimi, masaüstü sayaçlarının ayrılmasını ve sabit güncelleme hedefini kontrol eder. Yardımcı iletişim testi yükseltilmiş yetki istemez.

## İsteğe bağlı ağ testleri

```powershell
dotnet run --project tests/Turna.Tests -c Release -- --live --edge --edge-discord
dotnet run --project tests/Turna.Tests -c Release -- --voice
```

- **Canlı bağlantılar** Discord, Roblox Web ve example.com üzerinden DNS, TLS, HTTP, CONNECT ve WebSocket yollarını dener. Edge denemeleri geçici profil açar.
- **UDP** Cloudflare STUN’a küçük bir istek gönderir. Yerel adres, genel adres ve mikrofon verisi raporlanmaz. Başarı, belirli bir Discord ses sunucusuna erişimi garanti etmez.

## Masaüstü kabul testi

1. Başka ağ aracı açık değilken **Discord’u aç** seçeneğini dene. Masaüstü penceresinin açılışını ve geçit durumunu ayrı kontrol et.
2. Güncelleyici takılırsa [geçici onarım](DISCORD.md) adımlarını uygula. Geçici kaydın geri alındığını kontrol et.
3. Ses testi için izinli olduğun bir Discord kanalına kendin katıl. Uygulama herhangi bir kanala otomatik katılmaz.
4. Çıkışta Discord’u kapat, ardından Turna oturumunu durdur. Yerel portların serbest kaldığını denetle.

## Yerel HTTPS deneyi

**Ölçümler → Gelişmiş HTTPS testi** aynı küçük Discord CDN görseliyle, her aracı ayrı zamanda ölçer. Test programları açmaz, kapatmaz veya kurmaz. Sistem genelinde çalışan birden fazla bilinen motor algılandığında sonuç kaydetmez. İşlem ve hizmet denetimi her paketin yolunu kanıtlamaz. Uygulamaya özel tüneller bu deneyin dışındadır.

```powershell
dotnet run --project tests/Turna.Tests -c Release -- --compare Turna
```

Komut, uygulamayla aynı ölçüm kodunu kullanır. Bir ısınma isteğinden sonra yeni istemciyle 12 ve ortak istemciyle 12 istek yapılır. İstek sırası her çiftte tersine döner. Zamanlayıcı, yanıt gövdesi alındığında durur. HTTP durumu, PNG türü ve dosya sınırları kontrol edilir. Ortanca ve p95 yalnızca başarılı isteklerden hesaplanır. 12 örnekte en yakın sıra yöntemiyle p95 en yüksek başarılı değerdir. Başarısız istekler başarı oranında görünür.

Ortak istemci bağlantıyı yeniden açabilir. Windows DNS ve TLS oturum bilgilerini yeniden kullanabilir. Bu ölçüm ilk yol arama süresini, ses gecikmesini, oyun pingini veya indirme hızını göstermez.
