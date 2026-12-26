<div align="center">
  <img src="docs/images/turna.svg" width="92" alt="">
  <h1>Turna</h1>
  <p>Windows için Discord başlatıcısı ve bağlantı denetimi</p>
  <p>
    <strong><a href="SECURITY.md">Güvenlik duyurusu</a></strong>
    &nbsp; · &nbsp; <a href="docs/DISCORD.md">Masaüstü rehberi</a>
    &nbsp; · &nbsp; <a href="docs/EN.md">English</a>
    &nbsp; · &nbsp; <a href="LICENSE">MIT</a>
  </p>
</div>

> [!WARNING]
> **Windows indirmesi durduruldu.** Microsoft Defender, `0.3.0-preview.1` ZIP paketini `Trojan:Script/Wacatac.H!ml` olarak algıladı. Paketi çalıştırma veya karantinadan çıkarma. İnceleme sürüyor. [Etkilenen dosya ve önerilen adımlar](SECURITY.md)

Turna, Discord’u başlatırken güncelleyiciden, uygulamadan ve geçitten gelen yanıtları ayrı gösterir. Her hedef için çalışan bağlantı yollarını ölçer. Ağ değişince seçimini yeniler.

<p align="center"><img src="docs/images/home.png" width="860" alt="Turna ana ekranında Discord’u aç, hedef seçimi ve bağlantı tercihleri"></p>

## Uygulamanın çalışma akışı

1. **Discord’u aç** düğmesine bas. Discord zaten açıksa sistem tepsisinden çık. Turna kapanmasını bekleyip yeniden başlatır.
2. **Discord geçidi açık** yazdığında Discord’daki ana ekranı kontrol et. Turna’yı sistem tepsisine gizleyebilirsin. İşin bitince önce Discord’dan çık, sonra oturumu durdur.

**Güncelleme ekranında takıldıysa** Discord’u açık bırak ve [geçici onarım adımlarını](docs/DISCORD.md#geçici-onarım) izle. Onarım Windows yönetici onayı ister. Yalnızca `updates.discord.com` için en fazla üç dakika süren bir `hosts` kaydı ekler. Bu süre boyunca bilgisayardaki tüm kullanıcılar etkilenir.

## Kapsam

| Özellik | Nasıl kullanılır? |
| --- | --- |
| Discord masaüstü | Standart Windows kurulumunu Turna’dan aç. |
| Sesli sohbet | Discord’da bir kanala katıl. Turna kontrol bağlantısını izler. Ses doğrudan UDP ile gider. |
| Web | Discord, Roblox Web veya tek bir HTTPS alan adı seç. **Oturumu başlat → Web** ile ayrı bir tarayıcı profili aç. |
| Ölçümler | Başarısız kontrolün önerisini oku. Denenen yolları görmek için satırı aç. |
| Performans | Discord oturumunda 24 HTTPS isteğinin süresini ve başarı oranını ölç. |

<p align="center">
  <a href="docs/images/results.png"><img src="docs/images/results.png" width="48%" alt="Altı bağlantı kontrolünün sonuçları"></a>
  <a href="docs/images/performance.png"><img src="docs/images/performance.png" width="48%" alt="Yeni bağlantı ve ortak istemci için süre grafiği"></a>
</p>

Yerleşik hedeflerde önce başarılı deneme sayısı, sonra ortanca bağlantı süresi dikkate alınır. Özel sitelerde ilk çalışan yol kullanılır. Performans grafiği, tek bir ağdaki dosya indirme sürelerini gösterir. Görüşme gecikmesini Discord’da kontrol et.

## Gizlilik

Turna sürücü, hizmet veya kök sertifika kurmaz. Windows’un DNS ayarını değiştirmez. IP adresin görünür. Açık oturuma aynı bilgisayardaki uygulamalar da erişebilir.

Şifreli DNS seçildiğinde alan adları seçtiğin sağlayıcıya iletilebilir. Tercihler bilgisayarında kalır. Özel alan adları ve test geçmişi otomatik kaydedilmez. Ayrı tarayıcı profili çerezleri saklayabilir. [Kapsam ve güvenlik](SECURITY.md)

## Kaynak kodu ve testler

Windows x64 ve .NET 10 SDK gerekir.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release --no-build
```

[Windows derlemesi](https://github.com/ShingaDev/Turna/actions/workflows/build.yml) · [Mimari](docs/TASARIM.md) · [Testler](docs/OLCUM.md) · [Katkı](CONTRIBUTING.md) · [Sorun bildir](https://github.com/ShingaDev/Turna/issues/new?template=connection.yml)
