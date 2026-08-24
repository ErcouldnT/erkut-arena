using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace ErkutArena.Arena;

/// <summary>Bir arenanin iki tarafinin dogus noktalari.</summary>
public sealed record SpawnPair(Vector SideA, QAngle AngleA, Vector SideB, QAngle AngleB);

/// <summary>
/// Haritadaki arenalari bulur.
///
/// Arena haritalari (am_*) iki farkli sekilde insa ediliyor ve ikisini de
/// desteklemek zorundayiz:
///
///   1. Klasik: her arenada birer T ve CT dogus noktasi (info_player_*).
///   2. Teleport tabanli: harita tek bir dogus noktasi kullanip oyunculari
///      info_teleport_destination'lara isinliyor. am_dust2 boyle -- 32 teleport
///      hedefi var, 16 arena demek. Sadece dogus noktalarina bakan bir tespit
///      bu haritalarda tek arena goruyor ve mod calismiyor.
///
/// Eslestirme kurali basit: her nokta kendisine en yakin eslesmemis noktayla
/// bir arena olusturur. Arena haritalari bu varsayima gore tasarlaniyor --
/// arena ici mesafe her zaman arenalar arasi mesafeden kucuk.
/// </summary>
public static class ArenaDetector
{
    public sealed record Result(List<SpawnPair> Pairs, string Source);

    public static Result Detect()
    {
        // Once teleport hedeflerine bak: varsa harita bunlari kullaniyordur ve
        // dogus noktalari (muhtemelen tek bir tane) yanlis sonuc verir.
        var teleports = Utilities
            .FindAllEntitiesByDesignerName<CInfoTeleportDestination>("info_teleport_destination")
            .Where(e => e.IsValid && e.AbsOrigin is not null)
            .Select(e => (Pos: CloneVector(e.AbsOrigin!), Ang: CloneAngle(e.AbsRotation)))
            .ToList();

        if (teleports.Count >= 4)
            return new Result(PairByProximity(teleports), $"{teleports.Count} teleport hedefi");

        var spawns = CollectSpawns();
        return new Result(PairByProximity(spawns), $"{spawns.Count} dogus noktasi");
    }

    private static List<(Vector Pos, QAngle Ang)> CollectSpawns()
    {
        var points = new List<(Vector, QAngle)>();

        foreach (var name in new[] { "info_player_terrorist", "info_player_counterterrorist" })
        {
            foreach (var e in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(name))
            {
                if (e.IsValid && e.AbsOrigin is not null)
                    points.Add((CloneVector(e.AbsOrigin), CloneAngle(e.AbsRotation)));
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
    // varlik yok olunca degerleri gecersizlesiyor. Kopyalayip saklamak sart.
    private static Vector CloneVector(Vector v) => new(v.X, v.Y, v.Z);

    private static QAngle CloneAngle(QAngle? a) =>
        a is null ? new QAngle(0, 0, 0) : new QAngle(a.X, a.Y, a.Z);
}
