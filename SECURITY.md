# Güvenlik

Turna’yı yalnızca yerel kullanıcılarına güvendiğin bilgisayarlarda çalıştır. Açık bağlantı noktaları aynı bilgisayardaki diğer süreçlerce de kullanılabilir. Turna kimlik gizlemez. İşin bitince oturumu durdur.

Windows paketi imzasızdır. SHA-256 değerini sürüm sayfasıyla karşılaştır. Güvenlik uyarılarını kapatma. İstersen kaynak kodu inceleyip yerel derleme yapabilirsin.

## Yerel veriler

- `%LOCALAPPDATA%\Turna\settings.json` yalnızca DNS tercihini, yerleşik hedefleri, ağ yenilemeyi ve tepsi ayarını içerir.
- `%LOCALAPPDATA%\Turna\Browser` ayrı tarayıcı profilidir. Çerezler ve oturumlar burada kalabilir.
- Performans geçmişi bellekte tutulur. Elle kaydedilen performans dosyası test saatini ve istek sürelerini içerir. Bağlantı raporlarında özel alan adı ve IP adresi yer almaz.
- Şifreli DNS seçildiğinde Cloudflare veya Google seçili alan adlarını görebilir. **Yalnızca sistem DNS’i** bu sorguları kapatır. İsteğe bağlı UDP testi Cloudflare STUN’a bağlanır.

## Yönetici onayı

Normal oturum yönetici yetkisi istemez. **Geçici onarım** Windows hosts dosyasına üç dakikaya kadar yalnızca güncelleme sunucusu için kayıt ekler. **Geçici kaydı temizle** aynı işaretli kaydı kaldırır. İki işlem de açık Windows onayı gerektirir. Bu dosya tüm cihazı etkiler. [Onarım ve kurtarma](docs/DISCORD.md)

## Sorun bildirme

IP, hesap bilgisi, özel alan adı, ham günlük, hosts dosyası veya erişim anahtarı paylaşma. Güvenlik sorunu için GitHub’da özel bildirim seçeneği açıksa onu kullan. Bu seçenek yoksa herkese açık bir kayıtta yalnızca özel iletişim kanalı iste.
