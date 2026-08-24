# Erkut's Arena

Counter-Strike 2 için çoklu arena 1v1 ladder modu. Tek haritada onlarca ayrı
arena açar, oyuncuları ikişerli eşleştirir, kazananı yukarı kaybedeni aşağı
taşır. Kalıcı istatistik ve leaderboard içerir.

Sıfırdan yazıldı, herhangi bir eklentinin türevi değildir.

---

## Ne yapar

- **Otomatik arena tespiti.** Haritadaki doğuş noktalarından ya da teleport
  hedeflerinden arenaları kendisi çıkarır. Harita başına ayar dosyası gerekmez.
- **Ladder.** Kazanan bir üst arenaya, kaybeden bir alta. Sıralama her round
  yeniden kurulur.
- **Ladder kalıcılığı.** Oyuncu çıkıp geri geldiğinde arena sırasını korur
  (aynı harita ve yapılandırılabilir bir zaman aşımı içinde).
- **İstatistik.** Kill, death, kazanılan round, ulaşılan en iyi arena.
  Varsayılan olarak **yalnızca gerçek oyunculara karşı** olan maçlar sayılır.
- **Leaderboard.** Oyun içi sıralama komutu.
- **Round türleri.** Tüfek, tabanca, AWP, Scout, Deagle, SMG, pompalı, LMG,
  bıçak. Oyuncular hangilerini oynamak istediğini seçebilir.
- **Çok dillilik.** Her oyuncu kendi Steam diline göre metin görür.
- **Bot desteği.** Tek sayıda oyuncu olduğunda boş arenayı doldurur.
- **Skor limiti.** Bir oyuncu belirlenen skora ulaşınca maç biter.

---

## Gereksinimler

| Bileşen | Sürüm | Bağlantı |
|---|---|---|
| Counter-Strike 2 Dedicated Server | güncel | [Valve DS dokümanı](https://developer.valvesoftware.com/wiki/Counter-Strike_2/Dedicated_Servers) |
| Metamod:Source | 2.x (dev build) | [sourcemm.net](https://www.sourcemm.net/downloads.php?branch=dev) |
| CounterStrikeSharp | 1.0.372+ | [GitHub](https://github.com/roflmuffin/CounterStrikeSharp) · [Releases](https://github.com/roflmuffin/CounterStrikeSharp/releases) |
| .NET Runtime | 10.0 | CounterStrikeSharp'ın "with runtime" paketiyle birlikte gelir |
| MariaDB veya MySQL | 10.6+ / 8.0+ | [mariadb.org](https://mariadb.org/download/) — *opsiyonel* |

Veritabanı zorunlu değildir. Olmadan arena ve ladder bellekte çalışır; sadece
kalıcılık, istatistik ve leaderboard devre dışı kalır.

Derlemek için ayrıca [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0) gerekir.

---

## Kurulum

### 1. Metamod:Source

Dev branch'ten Linux paketini indirip sunucunun `game/csgo/` dizinine açın:

```sh
cd /path/to/cs2/game/csgo
curl -sSLO https://mms.alliedmods.net/mmsdrop/2.0/mmsource-latest-linux
tar xzf $(curl -s https://mms.alliedmods.net/mmsdrop/2.0/mmsource-latest-linux)
```

Ardından `game/csgo/gameinfo.gi` dosyasını açıp `SearchPaths` bloğunun içine,
`Game_LowViolence` satırının hemen altına şunu ekleyin:

```
			Game	csgo/addons/metamod
```

> **Dikkat:** Her CS2 güncellemesi `gameinfo.gi` dosyasını sıfırlar ve bu satır
> silinir. Metamod yüklenmez, dolayısıyla bu eklenti de yüklenmez — üstelik
> sunucu hatasız açıldığı için fark etmesi zordur. Güncellemeden sonra satırı
> kontrol edin ya da otomatik onaran bir betik kurun.

### 2. CounterStrikeSharp

[Releases](https://github.com/roflmuffin/CounterStrikeSharp/releases)
sayfasından `counterstrikesharp-with-runtime-linux-*.zip` dosyasını indirip
`game/csgo/` dizinine açın. ".NET runtime dahil" olan sürümü seçin; sistemde
ayrıca .NET kurmanız gerekmez.

Doğrulama — sunucu konsolunda şunları görmelisiniz:

```
[META] Loaded 1 plugin.
CSSharp: CounterStrikeSharp.API Loaded Successfully.
```

### 3. Eklenti

Release arşivini açın:

```
game/csgo/addons/counterstrikesharp/plugins/ErkutArena/
    ErkutArena.dll
    lang/
        en.json
        tr.json
```

Sunucuyu yeniden başlatın. İlk açılışta yapılandırma dosyası otomatik oluşur:

```
game/csgo/addons/counterstrikesharp/configs/plugins/ErkutArena/ErkutArena.json
```

### 4. Veritabanı (opsiyonel)

Docker ile:

```yaml
services:
  mariadb:
    image: mariadb:11
    restart: unless-stopped
    ports:
      - "127.0.0.1:3306:3306"     # yalnızca loopback — dışarı açmayın
    environment:
      MARIADB_ROOT_PASSWORD: <root-parolası>
      MARIADB_DATABASE: erkutarena
      MARIADB_USER: erkutarena
      MARIADB_PASSWORD: <parola>
    volumes:
      - arena-data:/var/lib/mysql

volumes:
  arena-data:
```

Sonra `ErkutArena.json` içindeki `database` bölümünü doldurun. Tablolar ilk
açılışta kendiliğinden oluşturulur.

> Oyun sunucusu `network_mode: host` ile çalışıyorsa compose servis adlarını
> (`mariadb`) çözemez. Portu yukarıdaki gibi `127.0.0.1`'e bağlayın ve
> eklentide host olarak `127.0.0.1` kullanın.

---

## Yapılandırma

`configs/plugins/ErkutArena/ErkutArena.json` içindeki başlıca ayarlar:

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `ladder.persist-placement` | `true` | Arena sırası çıkışta kaydedilsin mi |
| `ladder.placement-ttl-minutes` | `120` | Kaydedilen sıranın geçerlilik süresi |
| `ladder.count-walkover-as-win` | `false` | Rakipsiz round galibiyet sayılsın mı |
| `ladder.demote-both-on-tie` | `false` | Berabere bitişte ikisi de düşsün mü |
| `stats.count-bot-fights` | `false` | Bot maçları istatistiğe yazılsın mı |
| `stats.leaderboard-size` | `10` | Sıralamada gösterilecek oyuncu sayısı |
| `bots.difficulty` | `3` | 0=kolay 1=normal 2=zor 3=uzman |
| `bots.manage-during-warmup` | `false` | Warmup'ta bot yönetimi çalışsın mı |
| `match.score-limit` | `100` | Bu skora ulaşan olunca maç biter (0=kapalı) |

### Neden bazı varsayılanlar böyle

**`count-walkover-as-win: false`** — Açıkken boş sunucudaki tek oyuncu hiç
kimseyle karşılaşmadan her round yükselir ve ladder anlamını yitirir.

**`count-bot-fights: false`** — Bot maçları leaderboard'u şişirir. Sıralamanın
gerçek rekabeti ölçmesi için varsayılan olarak sayılmaz.

**`bots.manage-during-warmup: false`** — Warmup sırasında oyuncular sürekli
yeniden doğar. Her doğuşta bot kotasını yeniden hesaplamak, uzun warmup'larda
sunucuyu yarım saniyelik donmalara sokar.

---

## Komutlar

| Komut | İş |
|---|---|
| `!guns` | Silah tercihleri menüsü |
| `!rounds` | Round türü tercihleri menüsü |
| `!queue` | Bekleme sırasındaki yerin |
| `!afk` | AFK moduna gir / çık |
| `!top` | Leaderboard |
| `!stats` | Kendi istatistiklerin |

Türkçe karşılıkları da tanınır (`!silah`, `!round`, `!sira`, `!siralama`,
`!istatistik`).

---

## Kaynaktan derleme

```sh
git clone <repo>
cd erkut-arena
dotnet build -c Release
```

Çıktı `bin/Release/net10.0/ErkutArena.dll`. Bu dosyayı ve `lang/` dizinini
eklenti klasörüne kopyalayın.

### Yeni dil ekleme

`lang/en.json` dosyasını kopyalayıp ISO kodu ile adlandırın (`de.json`,
`ru.json`). Anahtar listesi birebir aynı kalmalı ve `{0}`, `{1}` yer
tutucularının sayısı korunmalıdır — eksik yer tutucu çalışma anında metin
yerine hata basar.

Oyuncu başına dil tespiti için CounterStrikeSharp'ın oyuncu dili kaydının
doldurulmuş olması gerekir; bu, istemcinin `cl_language` değerini okuyan ayrı
bir eklenti ile yapılır.

---

## Bilinen sınırlamalar

- Arena tespiti, arena içi mesafenin arenalar arası mesafeden küçük olduğu
  varsayımına dayanır. Bu kurala uymayan haritalarda eşleştirme yanlış olur.
- Bozuk nav mesh'e sahip haritalarda botlar yol bulamaz. Bu haritanın kusurudur,
  zorluk ayarı düzeltmez.
- Takım tabanlı round türleri (2v2, 3v3) henüz yok.

---

## Lisans

MIT. Ayrıntılar için `LICENSE`.
