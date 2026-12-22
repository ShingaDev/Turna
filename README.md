# Turna

**Windows’ta yalnızca seçtiğin HTTPS bağlantıları için bir yol bul.** Turna, Discord’un API’sini, anlık bağlantısını, görsellerini ve güncelleme sunucusunu ayrı ayrı sınar. Her hedef için hangi denemenin çalıştığını gösterir.

**[Windows x64 için indir](https://github.com/ShingaDev/Turna/releases/download/v0.1.0-preview.1/Turna-0.1.0-preview.1-win-x64.zip)** · [Sürüm ve SHA-256](https://github.com/ShingaDev/Turna/releases/tag/v0.1.0-preview.1) · [Ölçüm sonuçları](docs/OLCUM.md) · [English](docs/EN.md)

![Turna’nın açık oturumunda Discord ve Roblox için beş kontrol geçti](docs/images/connected.png)

## İlk oturum

1. ZIP’i bir klasöre çıkar ve `Turna.exe` dosyasını aç. Windows x64 paketi .NET çalışma zamanını içerir. Yönetici izni gerekmez.
2. **Discord**, **Roblox** veya **Özel site** seç. Özel siteye `example.com` gibi tek bir alan adı gir.
3. **Oturumu başlat** düğmesine bas. Ölçümler ekranında başarısız denemeleri ve çalışan yolu görebilirsin.
4. Turna içinden **Web** veya **Uygulamayı aç** düğmesine bas. Discord zaten çalışıyorsa önce sistem tepsisinden kapat.
5. İşin bitince Turna ile açtığın pencereleri kapat ve **Oturumu durdur** düğmesine bas.

> [!NOTE]
> Bu bir ön izleme sürümüdür. Windows paketi kod imzası taşımaz. İndirdiğin ZIP’in SHA-256 değerini sürümdeki `SHA256SUMS.txt` ile karşılaştırabilir veya aşağıdaki adımlarla kaynak koddan derleyebilirsin.

## Neyi kontrol eder?

| Hedef | Kontrol | Sınır |
| --- | --- | --- |
| Discord API | HTTPS 2xx ve beklenen Gateway adresi | Kullanıcı hesabına giriş yapmaz |
| Discord WebSocket | Geçerli WebSocket açılışı | Ses kanalını sınamaz |
| Discord görseli | CDN’den PNG yanıtı | Tüm dosyaların erişilebilirliğini garanti etmez |
| Discord güncelleme | Sunucu adı ve sertifika doğrulamalı TLS bağlantısı | Güncelleyiciyi çalıştırmaz |
| Roblox Web | Ana sayfadan HTTPS 2xx | Oyunu ve UDP’yi kapsamaz |
| Özel site | Girilen alan adının kök sayfasından HTTPS 2xx | Alt alan adları ve yönlendirmeler otomatik eklenmez |

Discord masaüstü desteği deneyseldir. Yerel vekil sunucu seçeneğini dikkate almayan istemci sürümleri, giriş sağlayıcıları ve bazı güncelleyiciler ek bağlantılar açabilir. **Web** düğmesi ayrı bir Edge veya Chrome profili kullanır.

## Başka bir siteyi bozmadan dene

Turna sürücü veya Windows hizmeti kurmaz. Sistem DNS’ini, güvenlik duvarını ve tarayıcının mevcut profilini değiştirmez. Yerel sunucu sadece `127.0.0.1:17653` üzerinde çalışır. Tarayıcı, seçili alan adları için bu sunucuyu kullanır ve diğer adreslere doğrudan gider. Discord masaüstü uygulaması ise yalnızca listedeki adreslere bağlanabilen sabit bir vekil sunucu alır.

İlk deneme her zaman mevcut sistem yolunu kullanır. Gerektiğinde şifreli DNS ve ilk TLS iletisinin farklı biçimlerde iletilmesi denenir. En hızlı yöntem aranmaz. İlk çalışan yöntem, aynı alan adı için beş dakika bellekte tutulur. Bir Roblox hatası Discord’un başarılı sonucunu geçersiz kılmaz.

**[GoodbyeDPI-Turkey ve SplitWire-Turkey ile karşılaştırma](docs/KARSILASTIRMA.md)** · [Teknik ayrıntılar](docs/TASARIM.md)

## Bir sorun mu var?

**Ölçümler → Kartı kaydet** ile sonuçları PNG olarak dışa aktarabilirsin. JSON tüm denemeleri içerir. İki biçimde de IP, özel alan adı ve ham hata metni yoktur. Paylaşmadan önce içeriği incele. Turna kendi başına rapor göndermez.

<details>
<summary>Örnek ölçüm kartını göster</summary>

![Gerçek bir oturumda beş hedefin son denemesi ve süreleri](docs/images/card.png)

</details>

## Gizlilik ve kaldırma

- Turna IP adresini gizlemez. Bir VPN değildir. Yalnızca seçtiğin bağlantılarda çalışır. IP seviyesinde engelleme ve UDP desteği kapsam dışındadır.
- Sistem yolu başarısız olduğunda seçili alan adı varsayılan olarak Cloudflare’a HTTPS üzerinden sorulabilir. Ayarlar’dan Google’ı veya yalnızca sistem DNS’ini seçebilirsin.
- Yerel bağlantı noktası kimlik doğrulaması istemez. Bilgisayardaki diğer işlemler de açık oturumun izin verdiği hedeflere ulaşabilir.
- Turna’yı ve açtığı pencereleri kapattıktan sonra program klasörünü silebilirsin. Ayrı tarayıcı profili `%LOCALAPPDATA%\Turna\Browser` altında çerez ve oturum bilgisi saklayabilir. Elle PAC adresi tanımladıysan tarayıcıdan kaldır.

## Kaynaktan derleme

Windows x64, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) ve paketleme için PowerShell 7.2+ kullan.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release
dotnet run --project src/Turna -c Release
./scripts/package.ps1
```

[Katkı rehberi](CONTRIBUTING.md) · [Güvenlik](SECURITY.md) · [MIT lisansı](LICENSE)

Turna bağımsız bir projedir. Discord, Roblox, GoodbyeDPI ve SplitWire ile resmî bir bağlantısı yoktur.
