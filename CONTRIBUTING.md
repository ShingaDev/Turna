# Katkıda bulunma

Değişikliğin çözdüğü sorunu ve nasıl sınandığını açıkla. Ağ davranışını değiştirdiğinde `tests/Turna.Tests` altında çevrimdışı bir regresyon testi ekle.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release --no-build
dotnet run --project tools/Turna.Preview -c Release --no-build
```

Son komut arayüzü pencere açmadan `artifacts/preview` altında oluşturur. [Ağ testleri ve ölçümler](docs/OLCUM.md) isteğe bağlıdır.

Windows x64 paketi için PowerShell 7.2 ve üzeriyle `./scripts/package.ps1` çalıştır. ZIP ve SHA-256 dosyası `artifacts` altına yazılır. Paket sürümünü `Directory.Build.props` belirler.

Sorun bildiriminde Turna ve Windows sürümünü, başarısız kontrolü ve yeniden üretme adımlarını belirt. Hesap bilgisi, IP adresi, özel alan adı veya ham günlük ekleme.
