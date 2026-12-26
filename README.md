<div align="center">
  <img src="docs/images/turna.svg" width="88" alt="">
  <h1>Turna</h1>
  <p>Windows için Discord başlatıcısı ve bağlantı tanılama aracı</p>
  <p>
    <a href="https://github.com/ShingaDev/Turna/actions/workflows/build.yml"><img src="https://github.com/ShingaDev/Turna/actions/workflows/build.yml/badge.svg?branch=main" alt="Windows derlemesi ve testler"></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-51c4a6" alt="MIT"></a>
  </p>
  <p>
    <strong><a href="https://github.com/ShingaDev/Turna/releases/download/v0.2.0-preview.1/Turna-0.2.0-preview.1-win-x64.zip">Windows x64 için indir</a></strong>
    &nbsp; · &nbsp; <a href="https://github.com/ShingaDev/Turna/releases/tag/v0.2.0-preview.1">Sürüm notları ve SHA-256</a>
    &nbsp; · &nbsp; <a href="docs/EN.md">English</a>
  </p>
</div>

Discord Web açıldığı hâlde masaüstü uygulaması güncelleme ekranında kalabilir. Turna, güncelleyiciyi ve Discord’un ana bağlantısını ayrı izler. Böylece hangi adımın yanıt verdiğini görebilir ve takılan güncellemeyi geçici olarak onarabilirsin.

<p align="center"><img src="docs/images/home.png" alt="Turna ana ekranında Discord’u aç ve Oturumu başlat seçenekleri" width="800"></p>

## İlk açılış

1. ZIP’i bir klasöre çıkar ve `Turna.exe` dosyasını normal kullanıcı olarak aç. Paket .NET çalışma zamanını içerir. Ön izleme imzasızdır.
2. **Discord’u aç** düğmesine bas. Discord zaten çalışıyorsa sistem tepsisindeki simgesine sağ tıkla ve çık. Turna en fazla 90 saniye bekler ve kapanan istemciyi yeniden başlatır.
3. **Discord geçidi açık** iletisini gördüğünde Discord’da oturumunu kontrol et. Turna’yı sistem tepsisine gizleyebilirsin. İşin bitince önce Discord’dan çık, ardından Turna oturumunu durdur.

### Güncelleme ekranında kaldıysa

Discord’u açık bırak. Turna’da **Geçici onarımı başlat** düğmesine bas ve Windows onayını incele. Güncelleyici bir sonraki denemesinde yeniden bağlanır. **Geri al** ile onarımı istediğin zaman bitirebilirsin.

> [!IMPORTANT]
> Yalnızca isteğe bağlı onarım ve elle temizleme yönetici onayı ister. Onarım, Windows `hosts` dosyasında sadece `updates.discord.com` için en fazla üç dakikalık bir kayıt açar. Bu süre içinde aynı bilgisayardaki tüm kullanıcıları etkiler. [Kapsam ve geri alma](docs/DISCORD.md)

## Neleri destekliyor?

| Kullanım | Nasıl çalışır? |
| --- | --- |
| Discord masaüstü | Standart Windows Stable kurulumu. İstemciyi Turna’dan başlatman gerekir. |
| Discord Web | **Oturumu başlat → Web** ile ayrı bir Edge veya Chrome profili açılır. |
| Sesli sohbet | Turna, ses sunucusunun kontrol bağlantısını destekler. Ses verisi doğrudan Discord üzerinden UDP ile gider. UDP engelli ağlarda görüşme kurulamayabilir. |
| Roblox Web ve özel siteler | Seçilen HTTPS sitelerini açar. Roblox oyun istemcisini kapsamaz. |

**Ölçümler** ekranında bir satırı genişleterek her yöntemin başarı sayısını ve ortanca TLS süresini görebilirsin. Turna, yerleşik hedeflerde önce güvenilirliği, ardından bağlantı süresini dikkate alır. Özel sitelerde fazladan istekleri sınırlamak için ilk çalışan yöntemi seçer.

<details>
<summary>Bağlantı kontrollerini göster</summary>

![Turna’nın güncelleme listesi, paket sunucusu ve diğer bağlantı kontrolleri](docs/images/results.png)

</details>

## Gizlilik

Turna sürücü, hizmet veya kök sertifika kurmaz. Sistem DNS’ini ve güvenlik duvarını değiştirmez. IP adresini gizlemez. Açık oturumdan aynı bilgisayardaki uygulamalar da seçili hedeflere ulaşabilir.

Şifreli DNS seçiliyse alan adları Cloudflare veya Google’a gönderilebilir. **Yalnızca sistem DNS’i** seçeneği de vardır. Raporlar yerelde oluşturulur. Tarayıcı profili çerezlerini `%LOCALAPPDATA%\Turna\Browser` klasöründe tutabilir.

## Geliştirme

Windows x64, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) ve PowerShell 7.2+ gerekir.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release
dotnet run --project src/Turna -c Release
./scripts/package.ps1
```

[Bağlantı mimarisi](docs/TASARIM.md) · [Testler ve ölçüm yöntemi](docs/OLCUM.md) · [Katkı](CONTRIBUTING.md) · [Güvenlik](SECURITY.md) · [MIT](LICENSE)

Turna bağımsız bir projedir. Discord veya Roblox ile resmî bağlantısı yoktur.
