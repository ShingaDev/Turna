# Katkıda bulunma

Küçük, sınanabilir değişiklikler gönder. Bir ağ davranışını değiştirdiğinde bunun için `tests/Turna.Tests` altında çevrimdışı bir regresyon testi ekle.

```powershell
dotnet build Turna.slnx -c Release
dotnet run --project tests/Turna.Tests -c Release
dotnet run --project tools/Turna.Preview -c Release
```

Son komut arayüzü pencere açmadan `artifacts/preview` altında oluşturur. `-- --live` eklenirse Discord ve Roblox web kontrolleri çalışır. Uygulama kapalıyken kullan. [Ağ testlerini](docs/OLCUM.md) yalnızca kendi bağlantında çalıştır.

Sorun bildiriminde Turna ve Windows sürümünü, başarısız kontrolü ve yeniden üretme adımlarını belirt. Hesap bilgisi, IP veya özel alan adı ekleme. Hız karşılaştırmalarında hedefi, örnek sayısını ve açık ağ araçlarını belirt.
