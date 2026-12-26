namespace Turna.Core;

public static class Diagnosis
{
    // Suggestions are fixed strings. Never pass on exceptions, URLs or response bodies.
    public static string Suggest(Result result) => result.Last.Outcome switch
    {
        Outcome.Ready => "",
        Outcome.Dns => "Adres çözülemedi. Alan adını ve Ayarlar’daki DNS tercihini kontrol et.",
        Outcome.Certificate => "Sertifika doğrulanamadı. Windows tarih ve saatini kontrol et. Uyarı sürerse bağlantıyı kullanma.",
        Outcome.Tcp => "Sunucuya ulaşılamadı. İnternet bağlantını kontrol edip yeniden ölç.",
        Outcome.Timeout => "Sunucu zamanında yanıt vermedi. Bağlantın düzeldiğinde yeniden ölç.",
        Outcome.Socket => "Anlık bağlantı kurulamadı. Biraz bekleyip yeniden ölç.",
        Outcome.HttpStatus when result.Last.Http == 429 => "İstek sınırına ulaşıldı. Daha sonra yeniden dene.",
        Outcome.HttpStatus when result.Last.Http >= 500 => "Sunucu hata bildirdi. Daha sonra yeniden dene.",
        Outcome.HttpStatus => "Sunucu isteği kabul etmedi. Erişim iznini kontrol et.",
        Outcome.UnexpectedContent => "Beklenen yanıt alınamadı. Ağ giriş sayfası varsa önce oturum aç.",
        _ => "Bağlantı kesildi. Ağını kontrol edip yeniden ölç."
    };
}
