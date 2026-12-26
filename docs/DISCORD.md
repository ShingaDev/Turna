# Discord masaüstü

**Discord’u aç** önce erişimi denetler, sonra standart Windows kurulumunu başlatır. Discord zaten açıksa sistem tepsisinden çık. Turna en fazla 90 saniye bekler. **Beklemeyi iptal et** ile otomatik açılışı durdurabilirsin. İlk açılış için kısayol hedefinde `Turna.exe --discord` da kullanılabilir.

| Gösterge | Anlamı |
| --- | --- |
| Oturum açık | Turna bağlantı isteklerini kabul ediyor. Masaüstünü Turna’dan aç. |
| Güncelleyici yanıt aldı | Güncelleme sunucusundan masaüstü bağlantısına veri geldi. |
| Discord veri alıyor | Uygulama sunucusu yanıt verdi. Bazı açılışlarda güncelleme trafiği gözlenmeyebilir. |
| Discord geçidi açık | Masaüstüne ayrılmış bağlantıda geçitten yanıt geldi ve bağlantı açık. Giriş durumunu Discord’da kontrol et. |
| Geçit bağlantısı kapandı | Daha önce yanıt veren bağlantı kesildi. Yeniden bağlanırken oturumu açık tut. |

[Bağlantı ekranında](images/connected.png) seçili hedeflerden **Masaüstünde aç** veya **Web** yolunu da kullanabilirsin. Tarayıcı ve performans testleri masaüstü göstergelerini değiştirmez. Turna, Discord hesabına giriş yapmaz ve mesajları okumaz.

## Geçici onarım

Güncelleme listesi doğrulansa bile Windows’taki güncelleyici kendi bağlantı ayarlarını kullanabilir. Discord sürekli güncelleme ekranına dönüyorsa aşağıdaki adımları izle.

1. Discord’u Turna üzerinden başlat ve açık bırak. **Bağlantı** ekranında **Güncelleme takıldı** düğmesine bas. Yanıt gelmezse onarım seçeneği 18 saniye sonra kendiliğinden görünür.
2. **Geçici onarımı başlat** düğmesine bas ve Windows yönetici onayını incele. Onay verirsen yalnızca `updates.discord.com` için bir `hosts` kaydı eklenir. Bu süre boyunca aynı bilgisayardaki tüm kullanıcıları etkiler.
3. Güncelleyicinin yeniden denemesini bekle. Turna yalnızca `updates.discord.com:443` adresine gider. Sertifikayı Discord doğrular.
4. Geçit beş saniye açık kaldığında, üç dakika dolduğunda, oturumu durdurduğunda veya **Geri al** düğmesine bastığında yardımcı işlem kaydı kaldırır.

Onarım için `127.0.0.27:443` boş olmalı ve şifreli DNS ile doğrulanmış bir bağlantı bulunmalıdır. Adrese ait önceden tanımlanmış bir kayıt varsa Turna onu değiştirmez.

## Beklenmedik kapanış

Yardımcı işlem Turna ile iletişim kesilince kaydı kaldırmayı dener. Elektrik kesilirse veya iki işlem de zorla kapatılırsa **Ayarlar → Geçici kaydı temizle** seçeneğini kullan. Yönetici onayıyla yalnızca aşağıdaki işaretli satır temizlenir.

```text
127.0.0.27 updates.discord.com # Turna temporary update
```

Temizleme başarısız olursa [sorun bildir](https://github.com/ShingaDev/Turna/issues/new?template=connection.yml). Bildirime `hosts` dosyasını, hesap bilgilerini veya ham günlükleri ekleme.

## Sesli sohbet

Turna’dan açtığın Discord’da bir ses kanalına katıl. **Sesli sohbet** ekranında ses sunucusundan yanıt gelen kontrol bağlantıları görünür. Ses doğrudan UDP ile gönderilir. UDP engelleniyorsa sesli görüşme kurulamayabilir.

**UDP’yi sına** seçeneği Cloudflare STUN yanıtını ölçer. Görüşme kalitesini ve gecikmesini Discord içinden kontrol et.
