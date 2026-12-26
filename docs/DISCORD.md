# Discord masaüstü

## Açılışı izleme

**Discord’u aç** önce bağlantıları denetler ve standart Windows kurulumunu başlatır. Bir kısayol oluştururken hedef olarak `Turna.exe --discord` da kullanabilirsin. Turna, açık Discord’u zorla kapatmaz. İstemci açıksa tepsiden çıkmanı bekler. **Beklemeyi iptal et** otomatik yeniden açmayı durdurur.

| Gösterge | Ne doğrulandı? |
| --- | --- |
| Yerel oturum açık | Turna’nın yerel sunucusu çalışıyor. Discord’un açık olduğu anlamına gelmez. |
| Güncelleyici yanıt aldı | Güncelleme adresinden yerel bağlantıya veri geldi. |
| Discord geçidi açık | Masaüstü için ayrılan bağlantı noktasından Discord geçidine veri alışverişi var. |
| Ses sunucusu bağlantısı açık | Bir `discord.media` kontrol bağlantısı açık. Sesin geldiğini Discord içinde kontrol et. |

Turna kullanıcı girişini veya ses içeriğini okumaz. Masaüstü bağlantıları için ayrı bir yerel port kullanır. Tarayıcıdaki bir test ya da küçük bir dosya indirmesi, masaüstü geçidini açık göstermez.

## Güncelleme sürekli tekrar ediyorsa

Bazı Windows sürümlerinde Discord’un güncelleyicisi, uygulamaya verilen vekil sunucu ayarını kullanmaz. Bu durumda **Ölçümler** ekranında güncelleme listesi başarılı görünürken Discord güncellemeyi tekrar deneyebilir.

1. Discord’u Turna üzerinden başlat. Zaten güncelleme ekranındaysa açık bırak.
2. **Bağlantı → Geçici onarımı başlat** düğmesine bas. Windows, Turna’nın yardımcı işlemi için yönetici onayı ister.
3. Güncelleyicinin yeniden denemesini bekle. Yerel bağlantı, sadece `updates.discord.com:443` adresine gider. Discord sunucu sertifikasını doğrulamaya devam eder.
4. Masaüstü geçidi beş saniye açık kaldığında, üç dakikalık süre dolduğunda, oturum durduğunda veya **Geri al** düğmesine bastığında geçici kayıt kaldırılır. Turna açık kalırken Discord’u kullanabilirsin.

Onarım için `127.0.0.27:443` boş olmalı ve şifreli DNS ile doğrulanmış bir bağlantı bulunmalıdır. Mevcut bir `updates.discord.com` kaydı varsa Turna onu değiştirmez. Kurumsal bir cihazda ağ yöneticinin ayarlarına uy.

## Yarım kalan onarım

Yardımcı işlem Turna ile iletişim kesilince kaydı kaldırmayı dener. Bilgisayarın elektriği kesilirse veya iki işlem de zorla kapatılırsa **Ayarlar → Geçici kaydı temizle** seçeneğini kullan. Yalnızca Turna’nın aşağıdaki işaretli satırı kaldırılır.

```text
127.0.0.27 updates.discord.com # Turna temporary update
```

Temizleme başarısız olursa [sorun bildir](https://github.com/ShingaDev/Turna/issues/new?template=connection.yml). `hosts` dosyasını, ham Discord günlüklerini, erişim anahtarlarını veya hesap bilgilerini ekleme.

## Ses kanalı

Discord’da bir ses kanalına katıl. **Sesli sohbet → UDP’yi sına** yalnızca Cloudflare STUN sunucusuna gidiş dönüşü ölçer. Mikrofonu açmaz. Bu test başarılı olsa bile Discord’un seçtiği ses sunucusuna UDP erişimi farklı olabilir. [Discord ses bağlantıları](https://docs.discord.com/developers/topics/voice-connections)
