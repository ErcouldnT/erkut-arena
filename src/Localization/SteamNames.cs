using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace ErkutArena.Localization;

/// <summary>
/// Oyuncunun Steam profilindeki adini sorar.
///
/// SON CARE OLARAK VAR. Ham ad normalde iki yerden geliyor: oyuncu sunucuya
/// girdigi anda alinan oturum kaydi ve veritabanindaki kalici kayit. Ikisi de
/// bos kalirsa -- ornegin eklenti suslenmis adlarin uzerine, oyuncu daha once
/// hic kaydedilmemisken yeniden yuklenirse -- geriye motordaki suslu addan
/// tahmin yurutmek kaliyor ve tahmin kandirilabilir.
///
/// Steam bu durumda kesin cevabi veriyor. CS2'de oyuncunun oyun ici adi zaten
/// Steam profil adi, yani kaynak dogru kaynak.
///
/// ANAHTAR YOKSA SESSIZCE KAPALI. Steam Web API anahtari zorunlu tutulsa,
/// anahtari olmayan bir sunucuda eklenti calismaz hale gelirdi; oysa bu
/// katman olmadan da her sey calisiyor, sadece bir emniyet agi eksik oluyor.
/// </summary>
public sealed class SteamNames(string apiKey, ILogger logger)
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public bool IsEnabled => !string.IsNullOrWhiteSpace(apiKey);

    /// <summary>
    /// Profil adini dondurur; bulunamazsa ya da API kapaliysa null.
    /// Cagiran taraf null'i "bilinmiyor" olarak ele almali -- Steam'e
    /// ulasilamamasi oyunu etkilememeli.
    /// </summary>
    public async Task<string?> LookupAsync(ulong steamId)
    {
        if (!IsEnabled)
            return null;

        try
        {
            string url =
                "https://api.steampowered.com/ISteamUser/GetPlayerSummaries/v0002/" +
                $"?key={apiKey}&steamids={steamId}";

            using var response = await Http.GetAsync(url);
            if (!response.IsSuccessStatusCode)
                return null;

            await using var stream = await response.Content.ReadAsStreamAsync();
            using var json = await JsonDocument.ParseAsync(stream);

            var players = json.RootElement.GetProperty("response").GetProperty("players");
            if (players.GetArrayLength() == 0)
                return null;

            string? name = players[0].GetProperty("personaname").GetString();
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch (Exception ex)
        {
            // Steam'e ulasilamamasi normal bir durum: anahtar suresi dolmus,
            // ag kesilmis, servis yavas. Oyunu etkilemesine izin verilmiyor.
            logger.LogWarning("Steam adi okunamadi ({0}): {1}", steamId, ex.Message);
            return null;
        }
    }
}
