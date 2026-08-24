using System.Globalization;
using System.Reflection;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Translations;
using CounterStrikeSharp.API.Modules.Entities;
using Microsoft.Extensions.Logging;

namespace ErkutArena.Localization;

/// <summary>
/// Oyuncu dilini CounterStrikeSharp'in kaydina yazar.
///
/// Cerceve dil kaydini <c>IPlayerLanguageManager</c> icinde tutuyor ama disari
/// yalnizca OKUYUCU aciyor (PlayerLanguageExtensions.GetLanguage). Yazici,
/// Application'da private bir alanda duruyor: kurucu enjeksiyonu denendi ve
/// "Unable to resolve service" hatasi verdi, public bir servis saglayici da
/// yok. Geriye yansima kaliyor.
///
/// Kirilgan oldugunu kabul ediyoruz: alan adi CSSharp surumuyle degisirse
/// cozulemez. Bu yuzden basarisizlik olumcul degil -- bir kez uyari basiliyor
/// ve herkes sunucu dilini goruyor. Oyuncular yine de !lang ile kendi dillerini
/// secebilir, cerceve o yolu kendisi yonetiyor.
/// </summary>
public static class PlayerLanguages
{
    private static IPlayerLanguageManager? _manager;
    private static bool _attempted;

    public static bool TrySetLanguage(SteamID steamId, string cultureName, ILogger logger)
    {
        var manager = Resolve(logger);
        if (manager is null)
            return false;

        try
        {
            manager.SetLanguage(steamId, new CultureInfo(cultureName));
            return true;
        }
        catch (CultureNotFoundException)
        {
            logger.LogWarning("Kultur kodu taninmadi: {0}", cultureName);
            return false;
        }
    }

    private static IPlayerLanguageManager? Resolve(ILogger logger)
    {
        if (_manager is not null || _attempted)
            return _manager;

        _attempted = true;

        try
        {
            var field = typeof(Application).GetField(
                "_playerLanguageManager", BindingFlags.NonPublic | BindingFlags.Instance);

            _manager = field?.GetValue(Application.Instance) as IPlayerLanguageManager;
        }
        catch (Exception ex)
        {
            logger.LogWarning("Dil yoneticisi cozulemedi: {0}", ex.Message);
        }

        if (_manager is null)
            logger.LogWarning(
                "IPlayerLanguageManager bulunamadi; otomatik dil secimi kapali. " +
                "Oyuncular !lang ile kendi dillerini secebilir.");

        return _manager;
    }
}
