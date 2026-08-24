# Erkut's Arena

Counter-Strike 2 için çoklu arena 1v1 ladder modu.

Tek haritada onlarca ayrı arena açar, oyuncuları ikişerli eşleştirir, kazananı
bir üst arenaya kaybedeni bir alta taşır. Kalıcı istatistik, leaderboard ve
oyuncu başına dil desteği içerir.

Sıfırdan yazıldı; herhangi bir eklentinin türevi veya fork'u değildir.

---

## İçindekiler

- [Nasıl çalışır](#nasıl-çalışır)
- [Gereksinimler](#gereksinimler)
- [Kurulum](#kurulum)
- [Veritabanı](#veritabanı)
- [Yapılandırma](#yapılandırma)
- [Komutlar](#komutlar)
- [Kaynaktan derleme](#kaynaktan-derleme)
- [Dil ekleme](#dil-ekleme)
- [Sorun giderme](#sorun-giderme)
- [Mimari](#mimari)
- [Bilinen sınırlamalar](#bilinen-sınırlamalar)
- [Lisans](#lisans)

---

## Nasıl çalışır

### Arena tespiti

Eklenti harita yüklendiğinde arenaları kendisi bulur; harita başına ayar dosyası
yazmanız gerekmez. İki farklı harita tasarımını da destekler:

- **Klasik** — her arenada birer T ve CT doğuş noktası (`info_player_*`).
- **Teleport tabanlı** — harita tek bir doğuş noktası koyup oyuncuları
  `info_teleport_destination` varlıklarına ışınlar. `am_dust2` böyledir: 32
  teleport hedefi, yani 16 arena.

Yalnızca doğuş noktalarına bakan bir tespit, teleport tabanlı haritalarda **tek
arena** görür ve mod sessizce çalışmaz. Bu yüzden önce teleport hedeflerine
bakılır.

Eşleştirme en yakın komşu ilkesine dayanır: her nokta kendisine en yakın
eşleşmemiş noktayla bir arena oluşturur. Arena haritaları bu varsayıma göre
tasarlanır — arena içi mesafe, arenalar arası mesafeden küçüktür.

### Ladder

Sıralama bir puan tablosu değil, bir **kuyruk**. Oyuncunun arenası, kuyruktaki
indeksinden ibarettir: kuyruğun başı 1. arena.

Her round sonunda:

1. Her arenanın sonucu belirlenir. Ölçüt **hayatta kalmak**, kill sayısı değil.
2. Kazananlar ve kaybedenler, arena sırası korunarak iki listeye ayrılır.
3. İki liste iç içe geçirilir: kazanan, kaybeden, kazanan, kaybeden…
4. Bekleyenler (yeni gelenler, AFK'dan dönenler) kuyruğun sonuna eklenir.
5. Botlar gerçek oyunculardan sonraya itilir — üst arenalar insanların olur.

İç içe geçirme merdiveni oluşturur: N. arenanın kazananı, N-1. arenanın
kaybedeniyle eşleşir. Kazandın, bir basamak yukarı. Kaybettin, bir basamak
aşağı.

**Dört sonuç türü var:**

| Sonuç | Ne zaman | Etki |
|---|---|---|
| Kazanma | Bir taraf hayatta kaldı | Kazanan yukarı, kaybeden aşağı |
| Berabere | İkisi de hayatta ya da ikisi de öldü | İkisi de yerinde kalır *(ayarlanabilir)* |
| Rakipsiz | Arenada tek kişi vardı | Yerinde kalır *(ayarlanabilir)* |
| Boş | Arenada kimse yoktu | — |

Rakipsiz roundun varsayılan olarak galibiyet sayılmamasının sebebi: boş
sunucudaki tek oyuncu hiç kimseyle karşılaşmadan her round yükselir ve ladder
anlamını yitirir.

### Botlar

Tek bir kural: **gerçek oyuncu sayısı tekse bir bot, çiftse hiç bot.**

Boş sunucuya giren ilk kişi de "tek" sayıldığı için karşısında bot bulur;
ikinci gerçek oyuncu gelince bot çekilir. AFK oyuncular sayıma girmez, çünkü
arena yeri tutmazlar.

Botlar varsayılan olarak **uzman** seviyededir. Zorluk harita başına bir kez ve
bot doğmadan önce uygulanır — CS2'de bot zorluğu doğduğu anda sabitlenir,
sonradan `bot_difficulty` değiştirmek mevcut botu etkilemez.

### Round türleri ve silahlar

Her round türünün bir **ağırlığı** var; toplam 100 olacak şekilde seçildiği için
doğrudan yüzde olarak okunur:

| Round | % | Round | % |
|---|---:|---|---:|
| Tüfek | 35 | SMG | 10 |
| Tabanca | 15 | Scout | 8 |
| Deagle | 10 | Pompalı | 5 |
| AWP | 10 | Bıçak | 5 |
| | | LMG | 2 |

Eşit dağıtım bıçak roundunu tüfek kadar sık getiriyordu ve sunucunun temposunu
dağıtıyordu. Ağırlıklar `src/Rounds/RoundType.cs` içinde tek yerde.

**Silah seçimi:** oyuncu `!guns` ile favorisini seçtiyse o gelir. Seçmediyse o
turun seçenekleri arasından **rastgele** biri gelir — tercih belirtmemek
"farketmez" demek, "hep aynı olsun" değil. Tabanca roundunda on farklı tabanca
dolaşımdadır.

### MVP yıldızı

Arena roundunu kazanan skor tablosunda bir yıldız alır. Motorun kendi MVP
seçimi engellenir: tüm round'a bakıp tek bir MVP seçer, oysa aynı anda on altı
kavga bitiyor ve her birinin kendi kazananı var.

### Rütbeler

Arena sırası skor tablosunda klan etiketi olarak **askeri rütbe** şeklinde
görünür: en üst arena Mareşal, en alt Er. Numara yerine rütbe kullanmak
sıralamayı açıklama gerektirmeden okunur kılıyor.

Rütbe listesi on beş kademeli ve arena indeksi buna orantılı eşlenir, yani
harita sekiz arena da sunsa yirmi beş de sunsa uçlar sabit kalır.

### Dil ve ülke

Oyuncu bağlandığında IP'sinden ülkesi bulunur, dili buna göre ayarlanır ve
girişi herkese duyurulur ("X, Türkiye ülkesinden bağlandı").

Sorgu **sunucudan çıkmaz**: yerel bir MaxMind GeoLite2 veritabanı kullanılır.
Ücretsiz IP servislerine HTTP atmak daha kolay olurdu ama her oyuncunun IP'sini
üçüncü tarafa göndermek demekti.

Ayar CounterStrikeSharp'ın kendi dil kaydına yazıldığı için sadece bu eklentinin
değil, `ForPlayer` kullanan **her** eklentinin metinlerini etkiler. Oyuncu
`!lang tr` ile üstüne yazabilir — otomatik tespit bir varsayım, tercih değil.

Veritabanı dosyası yoksa özellik sessizce kapanır; herkes sunucu dilini görür.

### Takım değişiklikleri

Ladder her round herkesi yeniden atadığı için motor sürekli "X Terörist
takımına katıldı" yayınlar — on altı arenada bu sohbeti boğar. Bu mesajlar
bastırılır; oyuncunun nerede olduğunu round başı duyurusu ve rütbe etiketi
zaten söyler.

Takım menüsünden **izleyiciye geçmek AFK sayılır**. Aksi halde ladder oyuncuyu
hâlâ oynuyor sanıp ona arena ayırmaya devam eder ve rakibi her round rakipsiz
kalır.

### Sohbet

Sesli ve yazılı sohbet herkese açıktır: ölü, izleyici, karşı takım — ayrım yok.
Çoklu arenada "takım" yalnızca motorun hasar kurallarını işletmesi için vardır;
sohbeti bölmek sıra bekleyen oyuncuları kopartırdı.

### İstatistik

Kill, ölüm, kazanılan round ve ulaşılan en iyi arena kaydedilir.

**Bot maçları varsayılan olarak sayılmaz.** Filtre kill için çift taraflıdır:
hem vuranın hem vurulanın gerçek oyuncu olması gerekir. Bota karşı ölmek de
ölüm sayılmaz — aksi halde rakip beklerken bota karşı oynamak sicilinizi
bozardı.

Bota karşı kazanılan round ladder'da yükseltmeye devam eder, sadece kalıcı
istatistiğe girmez.

Yazmalar tamponlanır ve round başında toplu olarak veritabanına gider. Her
kill'de veritabanına gitmek, oyun döngüsünün ortasında saniyede onlarca yazma
demektir.

### Ladder kalıcılığı

Oyuncu çıktığında arena sırası kaydedilir; geri geldiğinde aynı yere döner.

İki koşula bağlıdır: **aynı harita** olmalı (başka haritada kazanılan sıra
burada anlamsız, arena sayısı bile farklı) ve kayıt **taze** olmalı
(`placement-ttl-minutes`). Bir hafta önce 1. arenada olan birinin bugün
doğrudan tepeye dönmesi, aradaki herkesi haksız yere aşağı iter.

---

## Gereksinimler

| Bileşen | Sürüm | Bağlantı |
|---|---|---|
| CS2 Dedicated Server | güncel | [Valve dokümanı](https://developer.valvesoftware.com/wiki/Counter-Strike_2/Dedicated_Servers) |
| Metamod:Source | 2.x dev build | [sourcemm.net](https://www.sourcemm.net/downloads.php?branch=dev) |
| CounterStrikeSharp | 1.0.372+ | [GitHub](https://github.com/roflmuffin/CounterStrikeSharp) · [Releases](https://github.com/roflmuffin/CounterStrikeSharp/releases) · [Dokümanlar](https://docs.cssharp.dev/) |
| .NET Runtime | 10.0 | CounterStrikeSharp'ın "with runtime" paketiyle gelir |
| MariaDB | 11.x | [mariadb.org](https://mariadb.org/download/) · [Docker Hub](https://hub.docker.com/_/mariadb) — *opsiyonel* |
| GeoLite2-Country | güncel | [MaxMind](https://dev.maxmind.com/geoip/geolite2-free-geolocation-data) — *opsiyonel, dil tespiti için* |

Derlemek için ek olarak [.NET SDK 10](https://dotnet.microsoft.com/download/dotnet/10.0).

Bir arena haritası da gerekir. Steam Workshop'ta `am_` önekiyle aranabilir;
örnek: [am_dust2](https://steamcommunity.com/sharedfiles/filedetails/?id=3150342616).

> **Uyarı:** Workshop başlığı haritanın gerçek adını vermez. Yüklendikten sonra
> sunucu logundaki `Changelevel (<harita>)` satırına bakın — "am_dust2" başlıklı
> bir haritanın içindeki seviye `am_dust` çıkabilir.

---

## Kurulum

### 1. Metamod:Source

```sh
cd /path/to/cs2/game/csgo
curl -sSLO "https://mms.alliedmods.net/mmsdrop/2.0/$(curl -s https://mms.alliedmods.net/mmsdrop/2.0/mmsource-latest-linux)"
tar xzf mmsource-*.tar.gz
```

`game/csgo/gameinfo.gi` dosyasını açın, `SearchPaths` bloğunda
`Game_LowViolence` satırının **hemen altına** ekleyin:

```
			Game	csgo/addons/metamod
```

> **Bu satır her CS2 güncellemesinde silinir.** Metamod yüklenmez, dolayısıyla
> bu eklenti de yüklenmez — üstelik sunucu hatasız açıldığı için fark etmesi
> zordur. Güncelleme sonrası kontrol edin veya otomatik onaran bir betik/timer
> kurun.

### 2. CounterStrikeSharp

[Releases](https://github.com/roflmuffin/CounterStrikeSharp/releases) sayfasından
`counterstrikesharp-with-runtime-linux-*.zip` indirin, `game/csgo/` içine açın.
"with runtime" olanı seçin — sistemde ayrıca .NET kurmanız gerekmez.

Doğrulama, sunucu konsolunda:

```
Loaded .../addons/metamod/bin/linuxsteamrt64/libserver.so
CSSharp: .NET Runtime Initialised.
CSSharp: CounterStrikeSharp.API Loaded Successfully.
[META] Loaded 1 plugin.
```

### 3. Eklenti

Release arşivini şu yapıda açın:

```
game/csgo/addons/counterstrikesharp/plugins/ErkutArena/
    ErkutArena.dll
    lang/
        en.json
        tr.json
```

İsteğe bağlı — ülke ve dil tespiti için GeoLite2 veritabanını da aynı klasöre
koyun:

```
game/csgo/addons/counterstrikesharp/plugins/ErkutArena/
    GeoLite2-Country.mmdb
```

[MaxMind](https://dev.maxmind.com/geoip/geolite2-free-geolocation-data) üzerinden
ücretsiz hesapla indirilebilir. Dosya yoksa özellik sessizce kapanır.

Sunucuyu yeniden başlatın. Yapılandırma ilk açılışta oluşur:

```
game/csgo/addons/counterstrikesharp/configs/plugins/ErkutArena/ErkutArena.json
```

Doğrulama:

```
Erkut's Arena: am_dust2: 16 arena kuruldu (32 teleport hedefi).
```

### 4. Harita

Workshop haritası başlangıç parametresi olarak verilir — **çalışma zamanında
`host_workshop_map` komutu işe yaramaz**, indirme altsistemi sunucu ayağa
kalkarken kurulur:

```
./cs2 -dedicated ... +map de_dust2 +host_workshop_map <workshop-id>
```

`+map` sunucuyu idle döngüsünden çıkarır; `host_workshop_map` tek başına bunu
yapmaz, sadece hangi haritanın host edileceğini söyler.

---

## Veritabanı

Veritabanı **opsiyoneldir**. Olmadan arena ve ladder bellekte çalışır; kalıcılık,
istatistik ve leaderboard devre dışı kalır. Bağlantı kurulamazsa eklenti hata
loglayıp veritabanısız devam eder — oyun düşmez.

Depoda hazır bir `docker-compose.yml` var:

```sh
cp .env.example .env
$EDITOR .env            # parolaları değiştir
docker compose up -d
```

Varsayılan veritabanı adı ve kullanıcısı `erkutarena`; eklentinin varsayılan
yapılandırması da bunları bekler, yani parolayı `ErkutArena.json` içine yazmanız
yeterli.

Tablolar ilk açılışta kendiliğinden oluşur:

| Tablo | İçerik |
|---|---|
| `ea_players` | SteamID, isim, ilk/son görülme |
| `ea_stats` | Kill, ölüm, kazanılan/kaybedilen round, en iyi arena |
| `ea_preferences` | Açık round türleri, silah tercihleri |
| `ea_ladder` | Kaydedilmiş arena sırası (harita ve zaman damgasıyla) |

> **Port bağlaması önemli.** Compose dosyası portu `127.0.0.1:3306`'ya bağlar,
> `0.0.0.0`'a değil. Oyun sunucusu genelde `network_mode: host` ile çalışır ve o
> durumda compose servis adlarını (`mariadb`) çözemez — loopback üzerinden
> bağlanır. `0.0.0.0` yapmak veritabanını internete açar.

---

## Yapılandırma

`configs/plugins/ErkutArena/ErkutArena.json`

### database

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `enabled` | `true` | Veritabanı kullanılsın mı |
| `host` | `127.0.0.1` | Sunucu adresi |
| `port` | `3306` | Port |
| `name` | `erkutarena` | Veritabanı adı |
| `user` | `erkutarena` | Kullanıcı |
| `password` | `""` | Parola |
| `table-prefix` | `ea_` | Tablo adı öneki |

### ladder

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `persist-placement` | `true` | Arena sırası çıkışta kaydedilsin mi |
| `placement-ttl-minutes` | `120` | Kaydın geçerlilik süresi |
| `count-walkover-as-win` | `false` | Rakipsiz round galibiyet sayılsın mı |
| `demote-both-on-tie` | `false` | Berabere bitişte ikisi de düşsün mü |

### stats

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `enabled` | `true` | İstatistik tutulsun mu |
| `count-bot-fights` | `false` | Bot maçları sayılsın mı |
| `leaderboard-size` | `10` | `!top` kaç kişi göstersin |

### bots

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `enabled` | `true` | Bot yönetimi açık mı |
| `difficulty` | `3` | 0=kolay 1=normal 2=zor 3=uzman |
| `manage-during-warmup` | `false` | Warmup'ta bot yönetimi çalışsın mı |

### match

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `score-limit` | `100` | Bu skora ulaşan olunca maç biter (0=kapalı) |
| `on-score-limit` | `restart` | Maç bitince ne yapılsın |

### commands

Her komut için birden fazla ad tanımlanabilir. Varsayılanlar Türkçe
karşılıklarını da içerir.

---

## Komutlar

| Komut | Alternatifler | İş |
|---|---|---|
| `!queue` | `!sira` | Bekleme sırasındaki yerin |
| `!afk` | — | AFK moduna gir / çık |
| `!top` | `!leaderboard`, `!siralama` | Leaderboard |
| `!stats` | `!rank`, `!istatistik` | Kendi istatistiklerin |
| `!guns` | `!gunpref`, `!silah` | Silah tercihleri menüsü |
| `!rounds` | `!roundpref`, `!round` | Round türü tercihleri menüsü |

---

## Kaynaktan derleme

```sh
git clone <repo-url>
cd erkut-arena
dotnet build -c Release
```

Çıktı: `bin/Release/net10.0/ErkutArena.dll`

Bu dosyayı ve `lang/` dizinini eklenti klasörüne kopyalayın.

---

## Dil ekleme

`lang/en.json` dosyasını kopyalayıp ISO diliyle adlandırın (`de.json`,
`ru.json`).

**İki kural:** anahtar listesi birebir aynı kalmalı, ve `{0}` `{1}` yer
tutucularının sayısı korunmalıdır. Eksik yer tutucu derleme hatası vermez —
oyunun ortasında, metin yerine istisna olarak çıkar.

Doğrulama:

```sh
python3 -c "
import json,re
en=json.load(open('lang/en.json')); other=json.load(open('lang/de.json'))
ph=lambda s: sorted(re.findall(r'\{(\d+)\}', s))
print('eksik:', sorted(set(en)-set(other)) or 'yok')
print('uyusmazlik:', [k for k in en if ph(en[k])!=ph(other.get(k,''))] or 'yok')
"
```

### Oyuncu başına dil

Metinler `Localizer.ForPlayer` üzerinden üretilir, yani her oyuncu kendi dilinde
görür. Ancak bu, CounterStrikeSharp'ın oyuncu dili kaydının dolu olmasına
bağlıdır ve **CSSharp bunu kendiliğinden yapmaz** — içinde `cl_language` okuyan
hiçbir kod yoktur.

Kayıt boşken herkes `core.json`'daki `ServerLanguage` değerini görür. Oyuncu
başına dil için, istemcinin `cl_language` değerini okuyup CSSharp'ın dil
yöneticisine yazan ayrı bir eklenti gerekir.

---

## Sorun giderme

### Sunucu "game over"da takılı: bot eklenemiyor, oyuncular donuyor

```
Error - cannot add bots after game is over.
```

`mp_timelimit` **ve** `mp_maxrounds` aynı anda `0` ise maçın hiçbir bitiş
koşulu kalmaz ve CS2 maçı daha başlarken bitmiş sayar. Sonuç kalıcı game
over: bot eklenemez, warmup bitmez, oyuncular hareket edemez ve `mp_restartgame`
bundan çıkarmaz — tam sunucu yeniden başlatması gerekir.

Eklenti açılışta `mp_timelimit 60` uygular; elle sıfırlamayın.

### Maç bitince boş haritaya geçiyor

```
Changelevel ()  →  0 arena kuruldu
```

`mp_match_end_changelevel 1` iken sıradaki harita tanımlı değilse CS2 boş bir
harita adına geçmeye çalışır. Tek haritalı sunucuda doğru kombinasyon:
`mp_match_end_changelevel 0` + `mp_match_end_restart 1`. İkisi birden `0`
olursa yukarıdaki game over tuzağına düşersiniz.

### Uzun warmup'ta ping patlaması ve donmalar

Warmup sırasında oyuncular sürekli yeniden doğar. Her doğuşta bot kotasını
yeniden hesaplayan bir mantık, uzun warmup'ta yarım saniyelik kare
kilitlenmelerine yol açar. `bots.manage-during-warmup` varsayılan olarak
kapalıdır; açmayın.

### Botlar aptal davranıyor

İki ayrı sebep olabilir:

1. **Bot warmup sırasında düşük zorlukla doğdu.** CS2'de zorluk doğuş anında
   sabitlenir. `bot_kick` ile atın, yenisi doğru seviyede doğar.
2. **Haritanın nav mesh'i bozuk.** Log'da `CNavGenParams ... Please re-export
   the map` görürseniz bot yol bulamaz. Bu haritanın kusurudur; zorluk ayarı
   düzeltmez.

### Oyuncular sunucuya giremiyor, sonsuz bağlanma döngüsü

```
Sending S2C_CONNECTION to <ip> [addons:'<workshop-id>']
<oyuncu>: timing out, last received [68 seconds ago]
```

Workshop haritası host edildiğinde istemci önce haritayı indirmek zorundadır.
İndirme sırasında pakete cevap veremez ve varsayılan 20 saniyelik `sv_timeout`
onu düşürür. Büyük haritalarda `sv_timeout` değerini yükseltin (örn. `180`).

Kalıcı çözüm küçük harita seçmektir: 250 MB'lık bir harita, sunucuya rastgele
denk gelen oyuncuyu kaybettirir.

### Mod ilk rounddan sonra duruyor, mesajlar kesiliyor

CounterStrikeSharp oyun olayı işleyicilerinde atılan istisnaları **yutuyor**.
Round ataması yarıda kalır, duyuru çıkmaz, oyuncular olduğu yerde kalır ve
logda tek satır hata görünmez.

Belirti "bir kere eşleşiyoruz sonra bozuluyor" şeklindedir. Eklenti bu yüzden
round işleyicilerini `try/catch` içine alıp istisnayı loglar — `Round basi
hatasi` satırını arayın.

Bilinen bir tuzak: botların SteamID'si yoktur, dolayısıyla onlar için
`Localizer.ForPlayer` çağırmak istisna atar.

### Arena bulunamıyor

```
<harita>: arena bulunamadi
```

Harita arena haritası olmayabilir ya da doğuş noktaları eşleştirme kuralına
uymuyordur (arena içi mesafe, arenalar arası mesafeden küçük olmalı).

Eklenti açılışta eşleştirmeyi ölçüp loglar:

```
Eslestirme olcumu -- arena ici: min 928 ort 928 max 928 | arenalar arasi: min 8512
```

Arena içi mesafe arenalar arasından büyükse eşleştirme güvenilir değildir ve
uyarı basılır.

### Oyuncular rastgele yerlerde doğuyor

Teleport tabanlı haritalarda eklenti haritanın doğuş noktalarını silip
teleport hedeflerinin konumlarında yenilerini yaratır. Bu işlem her tespitte
tekrarlandığı için **silme** adımı şarttır; sadece devre dışı bırakmak her
seferinde otuz iki nokta daha bırakır ve birkaç yeniden yüklemeden sonra
haritada yüzlerce doğuş noktası olur. Motor bunlardan rastgele birini seçer.

Log satırı kaç nokta silindiğini söyler; sayı her açılışta sabit kalmalıdır.

---

## Mimari

```
src/
  ErkutArenaPlugin.cs      motor olaylarını bileşenlere bağlayan kablo
  Config/ArenaConfig.cs    tüm ayarlar
  Arena/
    ArenaDetector.cs       haritadan arenaları çıkarır
    Arena.cs               tek arena: iki taraf, bir round, sonuç
    ArenaLadder.cs         merdiven mantığı — saf, motor çağrısı yok
  Players/
    ArenaPlayer.cs         oyuncunun arena durumu
    PlayerRegistry.cs      bağlı oyuncular
  Rounds/RoundType.cs      round türleri ve katalog
  Bots/BotManager.cs       bot sayısı ve zorluğu
  Stats/StatsTracker.cs    kill/ölüm/round toplama, bot filtresi
  Match/MatchWatcher.cs    skor limiti
  Commands/ArenaCommands.cs sohbet komutları
  Localization/Chat.cs     oyuncu başına metin
  Data/ArenaDatabase.cs    MariaDB erişimi
```

Bileşenler birbirini çağırmaz. `ArenaLadder` hiç motor API'si kullanmaz —
sadece liste işler, dolayısıyla merdiven davranışı tek dosya okunarak
anlaşılabilir ve test edilebilir.

`ArenaDatabase`'in tasarım kuralı: **veritabanı oyunu düşürmez.** Her çağrı
kendi hatasını yutar ve loglar.

---

## Bilinen sınırlamalar

- Arena tespiti, arena içi mesafenin arenalar arası mesafeden küçük olduğu
  varsayımına dayanır. Bu kurala uymayan haritalarda eşleştirme yanlış olur.
- Takım tabanlı round türleri (2v2, 3v3) yok.
- Harita rotasyonu yok; tek harita üzerinde çalışır.
- Ülke→dil eşlemesi yalnızca çevirisi bulunan diller için tanımlıdır; listede
  olmayan ülkeler sunucu diline düşer.
- `EventRoundEnd` bu modda tetiklenmediği için round sonuçları ölüm
  olaylarından türetilir.

---

## Lisans

MIT — ayrıntılar için [LICENSE](LICENSE).
