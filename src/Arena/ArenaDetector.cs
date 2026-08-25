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
///
/// ESLESTIRME TAKIMLAR ARASI YAPILIR, "en yakin komsu" ile degil.
///
/// Ilk surum butun dogus noktalarini tek bir listeye koyup her noktayi kendine
/// en yakin esleşmemis noktayla eslestiriyordu. Klasik haritalarda bu duzenli
/// olarak IKI T DOGUSUNU birbirine baglar: komsu arenalarin ayni taraf
/// noktalari, bir arenanin karsilikli iki tarafindan cogu zaman daha yakindir.
/// Sonucu tam olarak sikayet edilen davranistir -- iki oyuncu ayni "arenaya"
/// atanir, biri 3. arenanin T tarafinda, digeri 4. arenanin T tarafinda
/// belirir, birbirlerini goremezler, kimse kimseyi vuramaz ve hicbir arena
/// sonuc uretmedigi icin round kilitlenir.
///
/// Dogru olcut yakinlik degil KARSITLIK: bir arena bir T noktasi ile bir CT
/// noktasindan olusur. Eslestirme bu yuzden iki liste arasinda yapiliyor ve
/// global olarak en kisa ciftlerden basliyor.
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

            // Teleport hedeflerinin takimi yok -- hangisinin T hangisinin CT
            // olacagini harita soylemiyor. Burada yakinlik tek olcut, ama
            // eslestirme yine de GLOBAL: once sunucudaki en kisa cift baglanir.
            var pairs = MergeOverlapping(PairWithin(points));

            int removed = RemoveAllSpawnPoints();
            ReplaceTeleportsWithSpawns(teleports, pairs);

            return new Result(pairs, $"{teleports.Count} teleport hedefi, {removed} eski dogus noktasi silindi");
        }

        var terrorists = CollectSpawnPoints("info_player_terrorist");
        var counterTerrorists = CollectSpawnPoints("info_player_counterterrorist");

        // Bir taraf tamamen bossa karsitlik kurulamaz; tek listeyi kendi
        // icinde eslestirmekten baska secenek yok. Iyi bir sonuc degil ama
        // hic arena kurmamaktan iyi ve durum log'a yansiyor.
        if (terrorists.Count == 0 || counterTerrorists.Count == 0)
        {
            var all = terrorists.Concat(counterTerrorists).ToList();
            return new Result(
                MergeOverlapping(PairWithin(all)),
                $"{all.Count} dogus noktasi (tek tarafli -- karsitlik kurulamadi)");
        }

        var crossed = PairAcross(terrorists, counterTerrorists);
        var merged = MergeOverlapping(crossed);

        string source = $"{terrorists.Count} T + {counterTerrorists.Count} CT dogus noktasi";
        if (merged.Count != crossed.Count)
            source += $", {crossed.Count - merged.Count} ust uste binen cift birakildi";

        return new Result(merged, source);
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

    private static List<(Vector Pos, QAngle Ang)> CollectSpawnPoints(string designerName)
    {
        var points = new List<(Vector, QAngle)>();

        foreach (var e in Utilities.FindAllEntitiesByDesignerName<SpawnPoint>(designerName))
        {
            if (e.IsValid && e.AbsOrigin is not null)
                points.Add((Clone(e.AbsOrigin), Clone(e.AbsRotation)));
        }

        return points;
    }

    /// <summary>
    /// Bir T noktasini bir CT noktasiyla eslestirir; SideA daima T tarafidir.
    ///
    /// Global aclik gozlu eslestirme: butun T-CT ciftleri mesafeye gore
    /// siralanir ve en kisadan baslanarak, iki ucu da bos olan ciftler
    /// alinir. Liste sirasina gore ilerleyen aclik gozlu bir dongu yerine
    /// bunu kullanmanin sebebi, sira etkisini yok etmesi: liste sirali
    /// yontemde ilk noktanin kotu bir esi kapmasi, geri kalan butun
    /// eslestirmeyi kaydiriyor.
    ///
    /// Maliyet O(n*m log(n*m)); 16 arenali bir haritada birkac yuz cift
    /// demek ve harita basina bir kez calisiyor.
    ///
    /// SideA'nin T olmasi tesaduf degil: <see cref="ArenaSeating"/> A tarafini
    /// terorist, B tarafini karsi-terorist yapiyor. Ayni hizalama sayesinde
    /// motorun kendi dogurdugu nokta zaten dogru arenanin dogru tarafi oluyor
    /// ve isinlama duzeltme degil, teyit haline geliyor.
    /// </summary>
    private static List<SpawnPair> PairAcross(
        List<(Vector Pos, QAngle Ang)> sideA, List<(Vector Pos, QAngle Ang)> sideB)
    {
        var candidates = new List<(float Distance, int A, int B)>(sideA.Count * sideB.Count);

        for (int i = 0; i < sideA.Count; i++)
            for (int j = 0; j < sideB.Count; j++)
                candidates.Add((DistanceSquared(sideA[i].Pos, sideB[j].Pos), i, j));

        candidates.Sort((x, y) => x.Distance.CompareTo(y.Distance));

        var usedA = new bool[sideA.Count];
        var usedB = new bool[sideB.Count];
        var pairs = new List<SpawnPair>();

        foreach (var (_, a, b) in candidates)
        {
            if (usedA[a] || usedB[b])
                continue;

            usedA[a] = true;
            usedB[b] = true;

            pairs.Add(new SpawnPair(sideA[a].Pos, sideA[a].Ang, sideB[b].Pos, sideB[b].Ang));
        }

        return pairs;
    }

    /// <summary>
    /// Tek bir listeyi kendi icinde eslestirir -- takim bilgisi olmadiginda.
    ///
    /// Yine global: butun ciftler mesafeye gore siralanip en kisadan
    /// baslanarak aliniyor. Teleport haritalarinda bir arenanin iki hedefi
    /// birbirine komsu arenalarin hedeflerinden daha yakin oldugu icin bu
    /// dogru gruplari uretiyor.
    /// </summary>
    private static List<SpawnPair> PairWithin(List<(Vector Pos, QAngle Ang)> points)
    {
        var candidates = new List<(float Distance, int A, int B)>();

        for (int i = 0; i < points.Count; i++)
            for (int j = i + 1; j < points.Count; j++)
                candidates.Add((DistanceSquared(points[i].Pos, points[j].Pos), i, j));

        candidates.Sort((x, y) => x.Distance.CompareTo(y.Distance));

        var used = new bool[points.Count];
        var pairs = new List<SpawnPair>();

        foreach (var (_, a, b) in candidates)
        {
            if (used[a] || used[b])
                continue;

            used[a] = true;
            used[b] = true;

            pairs.Add(new SpawnPair(points[a].Pos, points[a].Ang, points[b].Pos, points[b].Ang));
        }

        return pairs;
    }

    /// <summary>
    /// Ayni fiziksel arenayi gosteren fazla ciftleri eler.
    ///
    /// Bir cok harita her arenaya taraf basina BIRDEN FAZLA dogus noktasi
    /// koyuyor -- 16 arenali bir haritada 32 T ve 32 CT noktasi gormek olagan.
    /// Her T-CT ciftini ayri bir arena saymak o durumda 32 arena uretiyor ve
    /// bunlarin ikiser ikiser AYNI ODAYA dusmesi demek: dort oyuncu tek bir
    /// arenada bulusuyor, herkes yanlis kisiyle karsilasiyor ve 1v1 kurgusu
    /// dagiliyor.
    ///
    /// Olcek olarak arenanin KENDI boyu kullaniliyor: iki cift, tipik bir
    /// arena boyunun dortte ucunden daha yakinsa ayni arenadir. Sabit bir
    /// mesafe esigi haritadan haritaya tutmuyor -- kimi arena haritasi genis
    /// odalar, kimi dar koridorlar kullaniyor.
    ///
    /// Ciftler mesafeye gore sirali geldigi icin once en derli toplu olan
    /// tutuluyor; elenenler onun etrafindaki fazla noktalar oluyor.
    /// </summary>
    private static List<SpawnPair> MergeOverlapping(List<SpawnPair> pairs)
    {
        if (pairs.Count < 2)
            return pairs;

        var inside = pairs.Select(p => DistanceSquared(p.SideA, p.SideB)).Order().ToList();
        float medianInside = MathF.Sqrt(inside[inside.Count / 2]);

        // Sifir boylu arena olmaz; olcek cikmiyorsa eleme de yapilmamali.
        if (medianInside <= 0)
            return pairs;

        float threshold = medianInside * 0.75f;
        float thresholdSquared = threshold * threshold;

        var kept = new List<SpawnPair>();
        var centres = new List<Vector>();

        foreach (var pair in pairs)
        {
            var centre = Midpoint(pair.SideA, pair.SideB);

            if (centres.Any(c => DistanceSquared(c, centre) < thresholdSquared))
                continue;

            kept.Add(pair);
            centres.Add(centre);
        }

        return kept;
    }

    private static Vector Midpoint(Vector a, Vector b) =>
        new((a.X + b.X) / 2f, (a.Y + b.Y) / 2f, (a.Z + b.Z) / 2f);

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
