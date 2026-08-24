using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace ErkutArena.Arena;

/// <summary>Bir arenanin iki tarafinin dogus noktalari.</summary>
public sealed record SpawnPair(Vector SideA, QAngle AngleA, Vector SideB, QAngle AngleB);

/// <summary>
/// Haritadaki arenalari bulur ve dogus duzenini moda gore yeniden kurar.
///
/// Arena haritalari iki sekilde insa ediliyor:
///
///   1. Klasik: her arenada birer T ve CT dogus noktasi (info_player_*).
///   2. Teleport tabanli: harita tek bir dogus noktasi kullanip oyunculari
///      info_teleport_destination varliklarina isinliyor. am_dust2 boyle --
///      32 teleport hedefi, 16 arena.
///
/// TELEPORT HARITALARINDA ISINLAMAK YETMIYOR. Ilk surumde oyuncular arena
/// disinda doguyordu: motor onlari haritanin kendi dogus noktasinda dogurur,
/// biz bir kare sonra arenaya isinlariz, ardindan haritanin kendi teleport
/// mantigi devreye girip onlari geri alir. Yaris kaybediliyor ve sonucu
/// "arena disinda dogduk" oluyor.
///
/// Cozum haritayla yarismak degil, dogus duzenini bastan degistirmek:
/// haritanin dogus noktalari kapatiliyor, teleport hedefleri siliniyor ve
/// onlarin yerine gercek dogus noktasi varliklari yaratiliyor. Boylece motor
/// oyuncuyu zaten dogru yerde doguruyor ve isinlama yalnizca emniyet kemeri
/// olarak kaliyor.
/// </summary>
public static class ArenaDetector
{
    public sealed record Result(List<SpawnPair> Pairs, string Source);

    public static Result Detect()
    {
        var teleports = Utilities
            .FindAllEntitiesByDesignerName<CInfoTeleportDestination>("info_teleport_destination")
            .Where(e => e.IsValid && e.AbsOrigin is not null)
            .ToList();

        // Teleport hedefleri varsa harita bunlari kullaniyordur ve dogus
        // noktalarina bakmak yaniltir -- genellikle tek bir tane oluyor.
        if (teleports.Count >= 4)
        {
            var points = teleports
                .Select(e => (Pos: Clone(e.AbsOrigin!), Ang: Clone(e.AbsRotation)))
                .ToList();

            var pairs = PairByProximity(points);

            int removed = RemoveAllSpawnPoints();
            ReplaceTeleportsWithSpawns(teleports, pairs);

            return new Result(pairs, $"{teleports.Count} teleport hedefi, {removed} eski dogus noktasi silindi");
        }

        var spawns = CollectSpawnPoints();
        return new Result(PairByProximity(spawns), $"{spawns.Count} dogus noktasi");
    }

    /// <summary>
    /// Butun dogus noktalarini siler ve kac tane silindigini dondurur.
    ///
    /// Kapatmak (SetDisabled) yerine SILMEK gerekiyor ve sebebi tekrar
    /// calistirilabilirlik: bu metot her tespitte calisiyor (harita basi,
    /// eklenti yeniden yuklemesi). Kapatip yenilerini eklemek her seferinde
    /// 32 nokta daha birakiyor; birkac yeniden yuklemeden sonra haritada
    /// yuzlerce dogus noktasi oluyor ve motor oyuncuyu bunlardan rastgele
    /// birine doguruyor. Belirti: oyuncular ayni arenaya atansa bile
    /// haritanin farkli koselerinde beliriyor.
    ///
    /// Silip yeniden yaratmak, kac kez calisirsa calissin sonucu ayni birakiyor.
    /// </summary>
    private static int RemoveAllSpawnPoints()
    {
        int count = 0;

        foreach (string name in new[] { "info_player_terrorist", "info_player_counterterrorist" })
        {
            foreach (var spawn in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(name))
            {
                if (!spawn.IsValid)
                    continue;

                spawn.Remove();
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Teleport hedeflerini kaldirip yerlerine dogus noktasi varliklari koyar.
    ///
    /// Hedeflerin SILINMESI sart: durduklari surece haritanin kendi teleport
    /// tetikleyicileri onlara oyuncu gondermeye devam ediyor ve arena
    /// atamasini bozuyor.
    /// </summary>
    private static void ReplaceTeleportsWithSpawns(
        List<CInfoTeleportDestination> teleports, List<SpawnPair> pairs)
    {
        foreach (var teleport in teleports)
        {
            if (teleport.IsValid)
                teleport.Remove();
        }

        foreach (var pair in pairs)
        {
            CreateSpawn("info_player_terrorist", pair.SideA, pair.AngleA);
            CreateSpawn("info_player_counterterrorist", pair.SideB, pair.AngleB);
        }
    }

    private static void CreateSpawn(string designerName, Vector origin, QAngle angle)
    {
        var entity = Utilities.CreateEntityByName<SpawnPoint>(designerName);
        if (entity is null)
            return;

        entity.Teleport(origin, angle);
        entity.DispatchSpawn();
    }

    private static List<(Vector Pos, QAngle Ang)> CollectSpawnPoints()
    {
        var points = new List<(Vector, QAngle)>();

        foreach (string name in new[] { "info_player_terrorist", "info_player_counterterrorist" })
        {
            foreach (var e in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(name))
            {
                if (e.IsValid && e.AbsOrigin is not null)
                    points.Add((Clone(e.AbsOrigin), Clone(e.AbsRotation)));
            }
        }

        return points;
    }

    /// <summary>
    /// Noktalari en yakin komsulariyla eslestirir.
    ///
    /// Kaba kuvvet O(n^2): 32 nokta icin ~500 karsilastirma, harita basina bir
    /// kez calisiyor. Daha akillisi gereksiz karmasiklik olurdu.
    /// </summary>
    private static List<SpawnPair> PairByProximity(List<(Vector Pos, QAngle Ang)> points)
    {
        var pairs = new List<SpawnPair>();
        var unpaired = new List<(Vector Pos, QAngle Ang)>(points);

        while (unpaired.Count >= 2)
        {
            var current = unpaired[0];
            unpaired.RemoveAt(0);

            int bestIndex = 0;
            float bestDistance = float.MaxValue;

            for (int i = 0; i < unpaired.Count; i++)
            {
                float d = DistanceSquared(current.Pos, unpaired[i].Pos);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    bestIndex = i;
                }
            }

            var partner = unpaired[bestIndex];
            unpaired.RemoveAt(bestIndex);

            pairs.Add(new SpawnPair(current.Pos, current.Ang, partner.Pos, partner.Ang));
        }

        return pairs;
    }

    private static float DistanceSquared(Vector a, Vector b)
    {
        float dx = a.X - b.X, dy = a.Y - b.Y, dz = a.Z - b.Z;
        return dx * dx + dy * dy + dz * dz;
    }

    // Motorun dondurdugu Vector/QAngle nesneleri canli varliklara bagli;
    // varlik yok olunca degerleri gecersizlesiyor. Kopyalamak sart -- ozellikle
    // burada, cunku teleport hedeflerini birazdan siliyoruz.
    private static Vector Clone(Vector v) => new(v.X, v.Y, v.Z);

    private static QAngle Clone(QAngle? a) => a is null ? new QAngle(0, 0, 0) : new QAngle(a.X, a.Y, a.Z);
}
