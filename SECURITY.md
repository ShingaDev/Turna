# Güvenlik

## 26 Aralık 2026 · Windows indirmesi durduruldu

Microsoft Defender, `Turna-0.3.0-preview.1-win-x64.zip` indirmesini `Trojan:Script/Wacatac.H!ml` olarak algıladı ve karantinaya aldı. Tespitin nedeni inceleniyor. Yanlış alarm olduğu doğrulanmadı.

- Paketi çalıştırma. Karantinadan çıkarma, korumayı kapatma veya dışlama ekleme.
- Daha önce çalıştırdıysan Windows Güvenliği’nde koruma güncellemelerini kontrol et, tam tarama çalıştır ve Koruma Geçmişi’ndeki önerileri uygula.
- [Microsoft’un tarama rehberi](https://support.microsoft.com/windows/virus-and-threat-protection-in-the-windows-security-app-1362f4cd-d71a-b52a-0b66-c2820032b65e) · [Dosya inceleme portalı](https://www.microsoft.com/en-us/wdsi/filesubmission)

Etkilenen arşivin SHA-256 değeri `54f49c00aed66aa278e3dffeb979b26922d7e86d3755e4a3e342bd7a8055bf04`. Bu değer yalnızca dosyayı tanımlamak içindir. Kaynak etiketi [v0.3.0-preview.1](https://github.com/ShingaDev/Turna/tree/v0.3.0-preview.1).

## Genel sınırlar

Turna’yı yalnızca yerel kullanıcılarına güvendiğin bilgisayarlarda çalıştır. Açık bağlantı noktaları aynı bilgisayardaki diğer süreçlerce de kullanılabilir. Turna kimlik gizlemez. İşin bitince oturumu durdur.

Bu ön izleme dijital olarak imzalanmadı. Dosya özetinin eşleşmesi tek başına güvenlik güvencesi sağlamaz.

## Yerel veriler

- `%LOCALAPPDATA%\Turna\settings.json` yalnızca DNS tercihini, yerleşik hedefleri, ağ yenilemeyi ve tepsi ayarını içerir.
- `%LOCALAPPDATA%\Turna\Browser` ayrı tarayıcı profilidir. Çerezler ve oturumlar burada kalabilir.
- Performans geçmişi bellekte tutulur. Elle kaydedilen performans dosyası test saatini ve istek sürelerini içerir. Bağlantı raporlarında özel alan adı ve IP adresi yer almaz.
- Şifreli DNS seçildiğinde Cloudflare veya Google seçili alan adlarını görebilir. **Yalnızca sistem DNS’i** bu sorguları kapatır. İsteğe bağlı UDP testi Cloudflare STUN’a bağlanır.

## Yönetici onayı

Normal oturum yönetici yetkisi istemez. **Geçici onarım** Windows hosts dosyasına üç dakikaya kadar yalnızca güncelleme sunucusu için kayıt ekler. **Geçici kaydı temizle** aynı işaretli kaydı kaldırır. İki işlem de açık Windows onayı gerektirir. Bu dosya tüm cihazı etkiler. [Onarım ve kurtarma](docs/DISCORD.md)

## Sorun bildirme

IP, hesap bilgisi, özel alan adı, ham günlük, hosts dosyası veya erişim anahtarı paylaşma. Güvenlik sorunu için GitHub’da özel bildirim seçeneği açıksa onu kullan. Bu seçenek yoksa herkese açık bir kayıtta yalnızca özel iletişim kanalı iste.
