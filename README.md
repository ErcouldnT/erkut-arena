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

**Eşleştirme takımlar arası yapılır**: bir arena bir T noktası ile bir CT
noktasından oluşur. Bütün T–CT çiftleri mesafeye göre sıralanır ve en kısadan
başlanarak, iki ucu da boş olan çiftler alınır.

Ölçüt "en yakın komşu" değil **karşıtlık**, çünkü komşu arenaların aynı taraf
noktaları çoğu zaman bir arenanın karşılıklı iki tarafından daha yakındır. Tüm
noktaları tek listeye koyup en yakın komşuyla eşleştiren bir kural bu yüzden
düzenli olarak iki T doğuşunu birbirine bağlar — iki oyuncu aynı "arenaya"
atanır ama biri 3. arenanın, diğeri 4. arenanın T tarafında belirir. Kimse
kimseyi göremez, hiçbir arena sonuç üretmez ve round kilitlenir.

Teleport tabanlı haritalarda hedeflerin takımı yoktur; orada yakınlık tek
ölçüttür, ama eşleştirme yine **global** çalışır: önce sunucudaki en kısa çift
bağlanır, liste sırası sonucu etkilemez.

Son adımda **aynı odaya düşen fazla çiftler elenir.** Birçok harita her arenaya
taraf başına birden fazla doğuş noktası koyar; her çifti ayrı arena saymak
ikisinin aynı fiziksel arenaya düşmesi ve dört oyuncunun tek odada buluşması
demektir. Ölçek olarak arenanın kendi boyu kullanılır — sabit bir mesafe eşiği
haritadan haritaya tutmaz.

### Ladder

Sıralama bir puan tablosu değil, bir **kuyruk**. Oyuncunun arenası, kuyruktaki
indeksinden ibarettir: kuyruğun başı 1. arena.

Her round sonunda:

1. Her arenanın sonucu belirlenir. Ölçüt **hayatta kalmak**, kill sayısı değil.
2. Kazananlar ve kaybedenler, arena sırası korunarak iki listeye ayrılır.
3. İki liste merdiven düzenine göre dizilir (aşağıda).
4. Bekleyenler (yeni gelenler, AFK'dan dönenler) kuyruğun sonuna eklenir.
5. AFK oyuncular sıralamadan çıkarılıp kuyruğa alınır ve izleyiciye taşınır.
6. Sıralama ikişer ikişer arenalara dağıtılır: 0–1 → 1. arena, 2–3 → 2. arena…

**Kural:** N. arenanın kazananı bir üst arenaya çıkar, kaybedeni bir alt arenaya
iner. Bir sonraki roundda:

```
1. arena = 1.'nin kazananı  +  2.'nin kazananı
2. arena = 1.'nin kaybedeni +  3.'nün kazananı
3. arena = 2.'nin kaybedeni +  4.'ün kazananı
N. arena = (N-1).'in kaybedeni + (N+1).'in kazananı
```

Dizilişte karşılığı `K1, K2, Y1, K3, Y2, K4, Y3…` — ilk kazanan yerinde kalır
(daha yukarısı yok), sonrası kazanan/kaybeden diye kayarak gider.

> Bu diziliş `K1, Y1, K2, Y2…` olsaydı merdiven değil **yerinde sayma** olurdu:
> ikişer ikişer dağıtıldığında 1. arena yine "1.'nin kazananı + 1.'nin
> kaybedeni" olur, yani aynı iki oyuncu her round yeniden eşleşir ve kazanmak
> hiçbir şey değiştirmez. Tek satırlık bir kaydırma farkı modun tamamını sabit
> eşleşmelere çevirir.

Merdivenin sağlığı ölçülebilir: tam ters sırayla başlatılan 9 kişilik bir
simülasyonda (güçlü olan daima kazanır) sıralama **6. roundda** güç sırasına
oturuyor.

### Puan ve rütbe

Rütbe **kalıcı puandan** hesaplanır, arena sırasından değil. Herkes **Er**
başlar; puan veritabanında birikir ve oturumlar arası kalır.

> Önceki sürüm rütbeyi arena indeksinden türetiyordu ve bu onu anlamsız
> kılıyordu: sunucuda iki kişi varsa ikisi de en üst iki rütbeyi alıyordu.
> Rütbe başarıyı değil "kaç kişi var"ı gösteriyor, üstelik her round
> zıplıyordu. Arena sırası ayrı bir şey olarak duruyor — o anlık formu
> gösterir, rütbe geçmişi.

**Puan yalnızca kazanılır, kaybedilmez.** Arena roundu beş on saniye sürüyor,
yani bir oturumda yüzlerce round oynanıyor; ceza puanı bu tempoda kaybedeni
bir saatte dibe gömer ve geri dönüşü imkânsız kılardı. Kazancı vermemek aynı
caydırıcılığı taşıyor.

Ölçüt **kimi yendiğin**:

| Durum | Puan |
|---|---:|
| Kendinden **üst** arenadan düşmüş birini yenmek | **+5** |
| Aynı basamaktan — ya da geçmişin bilinmediği ilk round | **+3** |
| Kendinden **alt** arenadan çıkmış birini yenmek | **+2** |
| Her 3 galibiyette bir seri ödülü | **+2** |
| Kaybetmek | 0 |
| Rakipsiz round | 0 |

Ayrı bir "domination" takibine gerek yok: kimin daha güçlü olduğu bilgisi
zaten arena sırasında duruyor ve bedava. Üst üste kaç kez öldürdüğünü saymak
aynı şeyi daha karmaşık anlatırdı.

Eşikler doğrusal değil, üst rütbeler nadir kalsın diye aralar giderek açılır —
Er→Onbaşı 50 puan, Orgeneral→Mareşal 3500. `!stats` bir sonraki rütbeye kaç
puan kaldığını söyler. Ayarlar `scoring` bölümünde.

### Tek kalan oyuncu

Oyuncu sayısı tekse biri mutlaka rakipsiz kalır — ve o kişi daima sıralamanın
sonundaki oyuncudur. Rakipsizlik galibiyet sayılmadığı için (`count-walkover-as-win`)
o oyuncu kaybedenlere yazılır, yani bir sonraki roundda yine en sonda olur ve
yine rakipsiz kalır. Kendini besleyen bir döngü: dokuz kişilik bir sunucuda aynı
oyuncu hiç oynayamaz.

Bu yüzden rakipsiz kalan oyuncu bir sonraki sıralamada bir basamak yukarı alınıp
yerini üstündekiyle değiştirir. Bir basamak, çünkü bu bir ödül değil — sadece
sıranın dönmesi. Rakipsiz koltuk her round el değiştirir ve kimse iki round üst
üste boş oturmaz.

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

### Kuyruk: kim ne zaman düşer

Sıralama her round baştan kurulur, dolayısıyla "kuyruktan çıkarma" diye ayrı bir
işlem yok — bir oyuncu ya o roundun sıralamasına girer ya da girmez.

| Olay | Ne olur |
|---|---|
| Oyuncu ayrılır | Kaydı silinir, `IsValid` false olur. Sıralama kurulurken elenir, bekleme kuyruğundaki girişi ilk tazelemede atılır. Rakibi o roundu **rakipsiz** bitirir. |
| Oyuncu `!afk` yazar | İzleyiciye alınır, arenadaysa o kavgayı **kaybetmiş sayılır** (rakip galip), bekleme kuyruğuna girer. |
| Oyuncu izleyiciye geçer | `!afk` ile aynı yoldan geçer — ayrım yapılmaz. |
| Oyuncu `!afk` ile döner | Bekleme kuyruğuna eklenir, sırası gelince arena ataması onu izleyiciden alıp doğru takıma koyar. |
| Arenaya sığmayan oyuncu | Bekleme kuyruğuna alınıp izleyiciye taşınır — **AFK sayılmaz**, bir sonraki round tekrar sıraya girer. |
| AFK oyuncu round ortasında sıralamaya düşerse | `BenchAfk` onu sıralamadan çıkarıp kuyruğa geri koyar; rakibi hareketsiz bir hedefle karşılaşmaz. |

AFK oyuncu ayrılan oyuncudan farklı olarak **kuyrukta kalır**: bağlantısı
duruyor, sadece masada değil. Ayrılan oyuncunun yeri ise kaydedilir
(`ladder.persist-placement`) ve TTL içinde dönerse geri verilir.

### Boş sunucu ve hibernasyon

Son oyuncu çıktığında sunucu uyku moduna geçer; bu doğru davranış ve eklenti
buna karışmaz. Karıştığı tek şey, uyanan sunucunun **doğru durumda** olması.

Warmup convar'ları normalde yalnızca durum değiştiğinde yazılır. Buna ek olarak,
eklenti "sonsuz warmup'tayım" derken motor warmup'ta değilse komutlar yeniden
yazılır. Bu ikinci şart hibernasyon için var: son oyuncu çıkarken kuyruğa
verilen komutların işleneceği garanti değil, ve yalnızca kendi durumuna güvenen
bir kontrol, maçın ortasında uyumuş bir sunucuyu hiçbir zaman düzeltemezdi —
uyanan sunucuya giren ilk oyuncu yarım kalmış bir maçın ortasına düşerdi.
Tekrar yazmak zararsız, çünkü sayaç zaten dondurulmuş durumda.

Duyuru yalnızca gerçek geçişlerde yapılır; tekrar denemeye bağlansaydı sohbete
iki saniyede bir aynı satır düşerdi.

### Round bitişi

Motorun round bitiş koşulu bir takımın tümüyle elenmesidir. Çoklu arenada bu
neredeyse hiç olmaz: 1. arenayı T tarafı, 2. arenayı CT tarafı kazandığında her
iki takımda da hayatta oyuncu kalır. Kavgaları saniyeler içinde biten oyuncular
round süresi dolana kadar boş bekler — dışarıdan bakıldığında sunucu donmuş
görünür.

Bu yüzden round'u eklenti bitirir: **devam eden kavga kalmadığı anda.** Tek
oyuncusu olan arena beklenmez, çünkü rakipsiz oyuncu hiç ölmez ve hiçbir zaman
sonuç üretmez.

### Warmup

Warmup'ın uzunluğunu oyuncu sayısı belirler:

| Aktif oyuncu | Davranış |
|---|---|
| 0–1 | **Sonsuz warmup** — sayaç saatlik kurulur, maç pratikte başlamaz |
| 2+ | **5 dakikalık geri sayım**, ardından maç başlar |

Tek oyuncunun oynayacak kimsesi yoktur. Maçı o durumda başlatmak ladder'ı boş
sonuçlarla ilerletir, skor tablosunu anlamsızca şişirir ve ikinci oyuncu
geldiğinde onu yarısı oynanmış bir maçın ortasına bırakır.

Sonsuzluk **uzun bir süre** ile sağlanır (`mp_warmuptime 3600`), sayaç
dondurularak değil.

> **`mp_warmup_pausetimer 1` KULLANMAYIN.** İlk akla gelen yol budur ve
> görünüşte tam istenen şeyi yapar. Gerçekte CS2'de warmup sayacını dondurmak
> **oyuncuları da dondurur**: doğuş noktasında kalırlar, hareket edemez ve ateş
> edemezler. Canlı sunucuda bu saatlerce sürdü; sebep bulunana kadar spawn
> koordinatlarından donma süresine kadar beş ayrı yerde arandı. Ölçümle
> kesinleşti — eklenti kapalı: hareket var; eklenti açık, warmup yönetimi
> kapalı: hareket var; warmup yönetimi açık: hareket yok.
>
> İkinci tuzak: **convar kalıcıdır.** Bir kez yazıldıktan sonra sunucuda kalır
> ve *eklentiyi durdurmak onu geri almaz*. Bu yüzden "eklentiyi kapattım, hâlâ
> donuyoruz" testi eklentiyi haksız yere aklar. Temiz ölçüm için haritanın da
> yeniden yüklenmesi gerekir. Eklenti açılışta bir kez `mp_warmup_pausetimer 0`
> yazarak bu mirası temizler.

Sayaç işler ama bir saatin dolması beklenmez: ikinci oyuncu geldiği anda
`mp_warmuptime 300` + `mp_warmup_start` ile beş dakikaya iner. Dolarsa da zararı
yoktur — maç başlar, tek oyuncu kalmışsa bir sonraki değerlendirmede yeniden
sonsuz warmup'a dönülür.

Warmup yönetimi tamamen kapatılabilir (`warmup.enabled: false`); o zaman warmup
sunucunun kendi ayarlarına kalır. Teşhis için eklendi: warmup, oyunun
zamanlayıcısını dışarıdan değiştiren tek parça, dolayısıyla bir donma
şikayetinde ilk elenmesi gereken şüpheli odur.

**Warmup, klasik 1v1 çoklu arenanın aynısıdır.** Arena eşleştirmesi, ışınlama,
teçhizat, ladder ve rütbeler warmup'ta da aynı koddan geçer — oyuncular
ısınırken oynadıkları şeyin aynısını maçta bulur. Warmup'ta atlanan tek şey
defter tutmaktır: skor, kalıcı istatistik ve maç bitiş eşiği.

Warmup'ta `round_prestart` tekrarlamaz; motor warmup'ı tek uzun bir round olarak
işletir. Yeni turları bu yüzden eklenti sürer — iki saniyede bir çalışan bir
nabız, bütün kavgalar bittiğinde yeni bir tur kurar.

**Oturtma warmup'ta tekrarlanır.** Atama anında hâlâ yükleme ekranında olan bir
oyuncuya takım vermek sessizce etkisiz kalır: oyuncu yüklemeyi bitirdiğinde
takım seçme ekranında kalır, hiç doğmaz ve hiç dövüşmez. Gerçek roundlarda bu
kendiliğinden düzelir — bir sonraki round başı herkesi yeniden oturtur. Warmup'ta
ise yeni tur ancak biri öldüğünde kurulur, yani kimse dövüşemezse hiçbir şey
değişmez. Nabız, yeni tur kurmadığı her turunda dolu arenaların oturtmasını
tazeler: takım, skor tablosu ve hiç doğmamış oyuncular için doğuş. Canlı
oyunculara dokunulmaz — onları burada ışınlamak kavganın ortasındaki oyuncuyu
iki saniyede bir doğuş noktasına geri çekerdi — ve silah yeniden seçilmez.

**Warmup'ın bitişi motora bırakılmaz.** CS2, sayaç dolduğu hâlde warmup'tan
çıkmayabiliyor. Eklenti bitiş anını kendi okur ve geçtiyse `mp_warmup_end` yazar.

### Takım tanıtımı

CS2 her round başında ajanları tanıtan kısa bir sinematik oynatır
(`mp_team_intro_time`, varsayılan 6.5 saniye) ve o süre boyunca oyuncu doğuş
noktasında bekler — hareket edemez, ateş edemez. Normal bir maçta bu maç başında
bir kez oynadığı için kimse fark etmez; arena modunda roundlar saniyeler içinde
döndüğü için her round yeniden tetiklenir. Eklenti bunu sıfırlar.

### Botlar

**Bu sunucuda bot yoktur.** `bot_quota` sıfırlanır, `bot_quota_mode normal` ve
`bot_join_after_player 0` yazılır, sunucuda kalan botlar atılır.

Kotayı bir kez sıfırlamak yetmez: `gamemode_casual.cfg` gibi oyun modu
configleri harita başında ve her maç yeniden başlatıldığında çalışıp kotayı
kendi değerine geri çeker. Nabız her turunda sunucuda bot olup olmadığına bakar;
varsa kotayı yeniden yazar ve botları atar.

Tek oyuncu kaldığında çözüm bot değil, sonsuz warmup'tır.

### Round türleri ve silahlar

Her round türünün bir **ağırlığı** var; toplam 100 olacak şekilde seçildiği için
doğrudan yüzde olarak okunur:

**Klasik turlar**

| Round | % | Round | % |
|---|---:|---|---:|
| Tüfek | 25 | Pompalı | 4 |
| Tabanca | 10 | Bıçak | 4 |
| Deagle | 6 | LMG | 2 |
| AWP | 6 | Scout | 5 |
| SMG | 6 | | |

**Eğlence turları**

| Round | % | İçerik |
|---|---:|---|
| Sadece El Bombası | 5 | 3× HE, **sınırsız**, zırh yok |
| Flash + Bomba | 4 | 2× flash + 1× HE, zırh yok |
| Sınırsız Molotof | 4 | Molotof (CT tarafında Incendiary), zırh yok |
| Kör Dövüş | 4 | AK47 + round başında 3.5 sn körlük |
| Sessiz | 4 | M4A1-S / USP-S, ayak sesi kapalı |
| Dürbünsüz AWP | 4 | AWP, dürbün kilitli |
| Sis ve Zeus | 3 | Sınırsız sis + 1 Zeus |
| Dürbünsüz Scout | 3 | SSG08, dürbün kilitli |
| Zeus | 1 | Tek şarj + bıçak, zırh yok |

Eşit dağıtım bıçak roundunu tüfek kadar sık getiriyor ve sunucunun temposunu
dağıtıyordu. Ağırlıklar yapılandırmadan değiştirilebilir (`rounds.weights`).

**Uygulama notları.** Bomba turlarında zırh yok: zırhlı oyuncuyu HE ile
öldürmek üç isabet istiyor ve düello çıkmaza giriyor. Taşıma limitleri
(`ammo_grenade_limit_*`) yükseltiliyor — motor varsayılanda tür başına bir tane
veriyor ve fazla `GiveNamedItem` çağrılarını **sessizce yok sayıyor**, yani
oyuncu eksik bombayla doğar ve sebebi görünmez. Sınırsız turlarda atılan
bombanın yerine bir kare sonra yenisi konur; gecikme şart, çünkü olay anında
bomba henüz oyuncunun elinden ayrılmamış oluyor. Yalnızca **el bombaları**
yenilenir — her atışta yenilenen bir Zeus, her isabetin kesin ölüm olduğu bir
turda tur olmaktan çıkarırdı.

Yangın bombası motorda iki ayrı eşya: terörist tarafında Molotov, karşı tarafta
Incendiary. Yanlışını vermek sessizce başarısız oluyor, dönüşüm teçhizat
verilirken yapılıyor.

**Dürbün kilidi:** CS2'de dürbünü kapatan bir ayar yok. Dürbün ikincil ateşle
açıldığı için asıl engel orada — silahın ikincil ateşi her tikte erişilemeyecek
bir tike itiliyor. Yakınlaştırma seviyesini sıfırlamak yedek olarak kalıyor:
istemci dürbünü kendi tahmin ettiği için kilit devreye girmeden önce ekran
yakınlaşmış olabiliyor.

**Sessiz round** ayak seslerini kapatıyor ve bu sunucu geneli bir ayar. Turlar
convar taşıyabiliyor, tur değişince `RoundConvars` onları varsayılanına geri
çekiyor — yoksa ayak sesleri kalıcı olarak kapalı kalır ve birkaç round sonra
sebebini bulmak imkânsız hale gelir. Geri yazılacak değer, ilk ezme anında
motordan okunuyor; elle yazılmış bir varsayılan listesi, yönetici o ayarı kendi
değiştirdiğinde yanlış değeri geri yazardı.

**Tur sunucu geneli seçilir.** Bir roundda bütün arenalar aynı türü oynar, yani
tüfek roundu tüm sunucuda aynı anda gelir ve üst üste tekrarlayabilir. Arena
başına ayrı zar atmak ağırlıkları görünmez kılıyordu: 16 arena aynı anda her
türü birden gösterdiğinde sonuç, ağırlıklar doğru çalışsa bile "hep rastgele"
gibi okunuyor. Tercihi bu türü kapatmış oyuncuların olduğu arena kendi
kesişiminden seçmeye devam eder — sunucu geneli bir varsayılan, zorlama değil.
`rounds.server-wide` ile kapatılabilir.

Her round için seçilen tür ve ağırlığı log'a yazılır; dağılımı doğrulamanın tek
güvenilir yolu budur:

```
Round turu: rifle (agirlik 25/100).
```

**Silah seçimi:** oyuncu `!guns` ile favorisini seçtiyse o gelir. Seçmediyse o
turun seçenekleri arasından **rastgele** biri gelir — tercih belirtmemek
"farketmez" demek, "hep aynı olsun" değil. Tabanca roundunda on farklı tabanca
dolaşımdadır.

Seçim round başında **bir kez** yapılır. Teçhizat bir round içinde birden fazla
kez verilir (round başı, doğuş olayı ve ondan sonraki emniyet geçişi); zar orada
atıldığında her geçişte yeniden atılıyordu ve oyuncu AK ile doğup bir kare sonra
elinde Famas buluyordu. Dışarıdan bakıldığında bunun adı "ağırlıklar çalışmıyor,
silah hep rastgele geliyor".

### MVP yıldızı

Arena roundunu kazanan skor tablosunda bir yıldız alır. Motorun kendi MVP
seçimi engellenir: tüm round'a bakıp tek bir MVP seçer, oysa aynı anda on altı
kavga bitiyor ve her birinin kendi kazananı var.

### İsim etiketi

Rütbe ve sıralama **oyuncunun adının içine** yazılır:

```
[Onbaşı #3] Maotund          — oynayan
[AFK][Onbaşı #3] Maotund     — izleyicide
```

Klan etiketi skor tablosunda görünüyor ama **kill feed'de görünmüyor** — oyunun
akışı sırasında kimin kimi öldürdüğü oradan okunuyor ve rütbe orada görünmezse
pratikte hiç görünmüyor. Rütbe adın **önünde**, çünkü kill feed adı soldan
kırpıyor ve sonda duran bir rütbe uzun adlarda kayboluyor.

Sıralama pozisyonu tek sorguyla, bağlı tüm oyuncular için, otuz saniyede bir
tazelenir. Yalnızca başkası puan aldıkça değiştiği için round başına sormak
dakikada yüzlerce gereksiz sorgu olurdu.

#### Ham ad nereden geliyor

Süsleme adın içinde durduğu için motordaki ad artık ham ad değil. Ham adı
metinden geri çıkarmaya çalışmak (baştaki köşeli parantezleri atmak gibi) bir
**tahmindir ve kandırılabilir**: adı `[EU] Nick` olan oyuncu etiketini
kaybeder, `[Orgeneral #1] Nick` yazan biri kendini rütbeli gösterebilir.

Bu yüzden ham ad tahmin edilmiyor, **kaydediliyor**. Üç kaynak, öncelik
sırasıyla:

| Kaynak | Ne zaman doğru | Ne zaman yetersiz |
|---|---|---|
| **Steam Web API** | Her zaman — CS2'de oyun içi ad zaten Steam profil adı | Anahtar yoksa ya da Steam'e ulaşılamazsa |
| Veritabanı | Yeniden başlatmadan sonra | Oyuncu adını değiştirmişse eskisini verir |
| Oturum kaydı | Bağlanma anında alınır, kayıt yenilense de kalır | Eklenti süslenmiş adların üzerine yüklendiyse süslü olur |

Steam birincil kaynak, diğer ikisi cevabı gelene kadarki ara değerler. Sorgu
oyuncu başına bir kez, SteamID doğrulanır doğrulanmaz yapılır; deneme her
nabızda tekrarlanır çünkü SteamID bağlanma anında hazır olmayabiliyor.

Anahtar yoksa Steam katmanı sessizce kapalı — zorunlu tutmak, anahtarı olmayan
bir sunucuda eklentiyi çalışmaz hale getirirdi. Ayar: `names.steam-api-key`.

Eklenti boşaltılırken adlar eski haline getirilir. Süsleme adın içinde durduğu
için temizlemeden çıkmak, bir sonraki yüklemenin onu ham ad sanması ve her
yüklemede bir kat daha birikmesi demek.

### Rütbe listesi

On beş kademe, en düşükten en yükseğe: Er, Onbaşı, Çavuş, Başçavuş, Teğmen,
Üsteğmen, Yüzbaşı, Binbaşı, Yarbay, Albay, Tuğgeneral, Tümgeneral, Korgeneral,
Orgeneral, Mareşal. Eşikler [Puan ve rütbe](#puan-ve-rütbe) bölümünde.

### Dil ve ülke

Oyuncu bağlandığında IP'sinden ülkesi bulunur, dili buna göre ayarlanır ve
girişi herkese duyurulur ("X, Türkiye ülkesinden bağlandı").

Sorgu **sunucudan çıkmaz**: yerel bir MaxMind GeoLite2 veritabanı kullanılır.
Ücretsiz IP servislerine HTTP atmak daha kolay olurdu ama her oyuncunun IP'sini
üçüncü tarafa göndermek demekti.

**Diller:** Türkçe, İngilizce, Rusça, Almanca, Fransızca — beşi de eksiksiz
(78 anahtar). Ülke eşlemesi:

| Dil | Ülkeler |
|---|---|
| `tr` | TR, AZ |
| `ru` | RU, BY, KZ, KG, UA, MD, UZ, TJ, AM, GE |
| `de` | DE, AT, CH, LI |
| `fr` | FR, BE, LU, MC |

Çevirisi olmayan yerel dil yerine komşu bir dile yönlendirmek İngilizce'ye
düşmekten iyi bir tahmin (Belçika→Fransızca, İsviçre→Almanca). Listede olmayan
ülke sunucu diline düşer.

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

> **Yükseltme notu:** `bots` bölümü kaldırıldı, yerine `warmup` ve `rounds`
> geldi. Mevcut `ErkutArena.json` dosyanızda bu bölümler yoksa varsayılanlar
> kullanılır; dosyada görmek isterseniz silin, eklenti yeniden oluşturur. Eski
> `bots` bölümü yok sayılır.

### warmup

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `enabled` | `true` | Warmup yönetimi açık mı (kapalıyken warmup convar'larına dokunulmaz) |
| `switch-delay-seconds` | `10` | Durum değişmeden önce oyuncu sayısının kaç saniye sabit kalması gerektiği |
| `minimum-players` | `2` | Maçın başlaması için gereken en az oyuncu (altında sonsuz warmup) |
| `countdown-seconds` | `300` | Yeterli oyuncu toplandığında çalışan geri sayım |

### rounds

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `server-wide` | `true` | Bir roundda bütün arenalar aynı türü mü oynasın |
| `weights` | tablo | Round türü → seçilme ağırlığı |

`weights` anahtarları dil dosyasındaki `round.` önekinden sonraki adlardır:
`rifle`, `pistol`, `deagle`, `awp`, `scout`, `smg`, `shotgun`, `lmg`, `knife`.
Tanınmayan bir ad sessizce yutulmaz, log'a uyarı olarak yazılır.

> Bot ayarı yoktur: sunucuda bot çalışmaz, kota her nabızda sıfırda tutulur.

### scoring

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `win` | `3` | Aynı basamaktan birini yenmek |
| `win-against-higher` | `5` | Üst arenadan düşmüş birini yenmek |
| `win-against-lower` | `2` | Alt arenadan çıkmış birini yenmek |
| `streak-length` | `3` | Kaç galibiyette bir seri ödülü (0=kapalı) |
| `streak-bonus` | `2` | Seri ödülü |

### names

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `steam-api-key` | `""` | Ham adı Steam'den sormak için. Boşsa katman kapalı. |

Anahtar [steamcommunity.com/dev/apikey](https://steamcommunity.com/dev/apikey)
adresinden alınır.

### match

| Ayar | Varsayılan | Açıklama |
|---|---|---|
| `score-limit` | `0` | Bu skora ulaşan olunca maç biter (0=kapalı, varsayılan) |
| `on-score-limit` | `restart` | Maç bitince ne yapılsın |

### commands

Her komut için birden fazla ad tanımlanabilir. Varsayılanlar Türkçe
karşılıklarını da içerir.

`gun-aliases` hızlı silah komutlarına ek ad verir (`rifle` → `tufek`). Komutun
kendi adı katalogdan gelir, buradakiler onun yanında çalışır — böylece kataloğa
yeni bir tür eklendiğinde komut çeviri beklemeden var olur.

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

### Hızlı silah seçimi

Menü on satırlık bir liste basıp numara tuşlatıyor; ne istediğini bilen biri
için bu tek satır yazmaktan çok daha yavaş — üstelik oyunun ortasında yapılıyor.
Seçim sunan her round türünün kendi komutu var:

| Komut | Alternatif | Silahlar |
|---|---|---|
| `!rifle <silah>` | `!tufek` | AK47, M4A1-S, M4A4, Galil, Famas, AUG, SG553 |
| `!pistol <silah>` | `!tabanca` | USP-S, Glock, P250, FiveSeven, Tec9, CZ75, P2000, Elite, Deagle, Revolver |
| `!smg <silah>` | `!hafif` | MP9, MP7, MP5SD, UMP45, P90, Mac10, Bizon |
| `!shotgun <silah>` | `!pompali` | Nova, XM1014, MAG7, SawedOff |
| `!lmg <silah>` | `!agir` | M249, Negev |

```
!rifle m4a4      → tüfek roundunda M4A4
!pistol usp      → tabanca roundunda USP-S
!smg mp5         → SMG roundunda MP5SD
!rifle           → silahları ve mevcut tercihini listeler
!rifle random    → tercihi siler, yine rastgele gelir
```

Eşleştirme bağışlayıcı: `usp` → USP-S, `ak` → AK47, `cz-75` → CZ75,
`sawed off` → SawedOff. Birden fazla silaha uyan bir yazı (`!rifle m4` →
M4A1-S, M4A4) seçimi oyuncuya bırakır. Tercih **bir sonraki rounddan** itibaren
geçerlidir; oyuncunun elindeki silahı kavganın ortasında değiştirmek olmaz.

> Not: `CsItem` enum'unda M4A4'ün adı `M4A1`, CZ75'inki `CZ`, P2000'inki
> `HKP2000`. Hem menü hem komut kendi ad tablosunu kullanır
> (`src/Rounds/WeaponNames.cs`) — aksi halde menü yan yana ayırt edilemeyen
> "M4A1S" ve "M4A1" gösteriyor, `!rifle m4a4` ise hiçbir şey bulamıyordu.
> Veritabanına yazılan ad enum adı olmaya devam eder.

### Karşılama

Sunucuya giren oyuncuya birkaç saniye sonra modun ne olduğunu ve geçerli
komutları anlatan dört satırlık bir metin gösterilir. Gecikme kasıtlı: bağlanma
anındaki sohbet motorun kendi duyurularıyla dolu ve oraya yazılan metin
okunmadan yukarı kayıyor. Komut adları yapılandırmadan okunur, metne gömülmez.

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

Warmup sırasında oyuncular sürekli yeniden doğar. Warmup mantığını **doğuş
olayından** süren bir kurulum, uzun warmup'ta yarım saniyelik kare
kilitlenmelerine yol açar: her doğuş bütün hesabı baştan yaptırır ve yük oyuncu
sayısıyla birlikte katlanır.

Eklenti bu işleri iki saniyede bir çalışan sabit aralıklı bir nabızdan sürer;
yük doğuş sıklığından bağımsızdır. Warmup convar'ları da yalnızca durum
**değiştiğinde** yazılır — her nabızda `mp_warmup_start` yazmak warmup'ı sonsuza
kadar baştan başlatırdı.

### Sunucuda bot beliriyor

`gamemode_casual.cfg` / `gamemode_competitive.cfg` gibi oyun modu configleri
harita başında ve her maç yeniden başlatıldığında çalışıp `bot_quota`'yı kendi
değerine geri çeker. Kotayı bir kez sıfırlamak bu yüzden yetmez.

Eklenti nabız başına sunucuda bot olup olmadığına bakar; varsa kotayı yeniden
yazar ve `bot_kick` uygular. Log'da şunu görürsünüz:

```
2 bot atildi.
```

Bu satır tekrar tekrar çıkıyorsa bir config kotayı sürekli geri yazıyordur;
`autoexec.cfg` veya `server.cfg` içindeki `bot_quota` satırlarını temizleyin.

### Round bitmiyor, herkes boş bekliyor

Motorun round bitiş koşulu bir takımın tümüyle elenmesidir ve çoklu arenada bu
neredeyse hiç gerçekleşmez. Eklenti round'u devam eden kavga kalmadığı anda
kendisi bitirir.

Hâlâ bekleniyorsa arenalar yanlış eşleşmiş olabilir: oyuncular birbirini
göremediği için hiçbir arena sonuç üretmez. Aşağıdaki "Oyuncular aynı arenaya
atanıyor ama farklı yerlerde beliriyor" bölümüne bakın.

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

### Oyuncular aynı arenaya atanıyor ama farklı yerlerde beliriyor

Belirti: sohbette ikisi de "Arena 3" görür, ama haritanın ayrı köşelerinde
doğarlar. Kimse kimseyi vuramaz, hiçbir arena sonuç üretmez ve round kilitlenir.

Sebep neredeyse her zaman eşleştirmedir. Bir arena bir **T** noktası ile bir
**CT** noktasından oluşmalıdır; bütün noktaları tek listeye koyup en yakın
komşuyla eşleştiren bir kural düzenli olarak iki T doğuşunu birbirine bağlar ve
sonuç tam olarak bu tablodur — atama doğru, konumlar yanlış.

Log satırını kontrol edin:

```
am_dust2: 16 arena kuruldu (16 T + 16 CT dogus noktasi).
Eslestirme olcumu -- arena ici: min 928 ort 928 max 928 | arenalar arasi: min 8512
```

Kaynak satırında `T + CT` yazıyorsa eşleştirme takımlar arası yapılmıştır. Arena
içi mesafe arenalar arasından büyükse harita eşleştirme varsayımına uymuyor
demektir ve uyarı basılır.

`ust uste binen cift birakildi` ibaresi, aynı odaya düşen fazla doğuş
çiftlerinin elendiğini söyler — bu beklenen bir davranıştır, arena sayısının
haritanın gerçek arena sayısına oturması demektir.

---

## Mimari

```
src/
  ErkutArenaPlugin.cs      motor olaylarını bileşenlere bağlayan kablo
  Config/ArenaConfig.cs    tüm ayarlar
  Arena/
    ArenaDetector.cs       haritadan arenaları çıkarır
    Arena.cs               tek arena: iki taraf, bir round, sonuç
    ArenaSeating.cs        takım, ışınlama, teçhizat, skor tablosu
    ArenaLadder.cs         merdiven mantığı — saf, motor çağrısı yok
    RankLadder.cs          puandan rütbe
    Scoring.cs             bir galibiyetin kaç puan ettiği
  Players/
    ArenaPlayer.cs         oyuncunun arena durumu
    PlayerRegistry.cs      bağlı oyuncular
    AfkService.cs          AFK geçişinin tek sahibi
    TeamChanges.cs         takım değişimi olayları
    NameTags.cs            rütbeyi ve AFK işaretini adın içine yazar
    OriginalNames.cs       ham adların oturum kaydı
  Rounds/
    RoundType.cs           round türleri, ağırlıklar ve katalog
    WeaponNames.cs         silahların gösterilen adları
    NoScopeGuard.cs        dürbünsüz turlarda ikincil ateş kilidi
    RoundConvars.cs        tur başına sunucu ayarı, dönüşte geri alma
  Bots/BotGuard.cs         sunucuyu botsuz tutar
  Stats/StatsTracker.cs    kill/ölüm/round toplama
  Match/
    MatchWatcher.cs        skor limiti
    WarmupDirector.cs      oyuncu sayısına göre warmup
  Commands/
    ArenaCommands.cs       sohbet komutları
    QuickGunCommands.cs    !rifle ak47 gibi hızlı seçim
    PreferencesMenu.cs     !guns ve !rounds menüleri
  Localization/
    Chat.cs                oyuncu başına metin
    GeoLocator.cs          ülke tespiti ve ülke→dil eşlemesi
    SteamNames.cs          Steam profil adı sorgusu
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
- Arena başına taraf başına birden fazla doğuş noktası olan haritalarda fazla
  çiftler elenir; o arenalar 1v1 kalır, NvN desteklenmez.
- Takım tabanlı round türleri (2v2, 3v3) yok.
- Harita rotasyonu yok; tek harita üzerinde çalışır.
- Ülke→dil eşlemesi yalnızca çevirisi bulunan diller için tanımlıdır; listede
  olmayan ülkeler sunucu diline düşer.
- `EventRoundEnd` bu modda tetiklenmediği için round sonuçları ölüm
  olaylarından türetilir.

### Motorun round bitirme çağrısı çalışmıyor

`CCSGameRules.TerminateRound` bu sunucuda `Invalid function pointer` atıyor.
İmza CounterStrikeSharp'ın gamedata'sında var ama güncel CS2 binary'siyle
eşleşmiyor, tarama başarısız oluyor. **Bu eklentiye özgü değil** — aynı çağrıyı
kullanan her eklenti aynı şeyi yaşar.

Sonucu ağırdı: round yalnızca `mp_roundtime` dolunca bitiyordu, yani ölen
oyuncu doksan saniye ölü bekliyordu. Çağrı artık bir kez denenip bırakılıyor ve
turları nabız çeviriyor; motorun round'u arka planda akmaya devam ediyor ve
hiçbir şey ona bağlı değil. CSSharp gamedata'sı güncellenirse çağrı
kendiliğinden yeniden devreye girer.

### Rütbe adın içinde tek bir dilde

Ad **tek bir ağ değişkeni**: bütün istemcilere aynı dize gidiyor ve okuyana
göre değiştirilemiyor. Yani "herkes benim rütbemi kendi dilinde görsün" CS2'de
adlar için mümkün değil — bir dil seçmek zorunlu.

Seçim, **adın sahibinin dili**: Türk oyuncu `Onbaşı`, Rus oyuncu `Ефрейтор`
taşır. Alternatifler sunucu dili (herkes kendi rütbesini yabancı dilde görürdü)
ya da dilden bağımsız bir rozet (`[VII #3]` gibi — kimse yabancı dil görmez ama
rütbe adları kaybolur). Sohbet, `!stats`, `!top` ve menüler **okuyanın dilinde**
üretiliyor; kısıt yalnızca adı ve klan etiketini kapsıyor.

### Doğuş noktası sızıntısı

`Remove()` çağrısı CS2'de her zaman tutmuyor: teleport hedefleri her yüklemede
yine bulunuyor ve doğuş noktası sayısı eklenti arka arkaya yeniden
yüklendiğinde artabiliyor (log'da `32 → 64 → 96 eski dogus noktasi silindi`).

Etkisi düşük — noktalar zaten arena konumlarında ve oyuncuyu nasılsa ışınlıyoruz
— ve harita değişimi hepsini sıfırlıyor. Üretimde eklenti sık yeniden
yüklenmediği için pratikte görünmüyor.

### Henüz canlı test edilmemiş

- Eğlence turlarının tamamı (dürbün kilidi, sınırsız molotof, kör dövüş,
  sessiz round, sis+Zeus)
- Puan birikimi ve rütbe atlama eşikleri
- Steam ad sorgusunun canlı akışta doğru adı getirmesi
- Rusça / Almanca / Fransızca metinlerin oyun içinde doğru görünmesi

---

## Lisans

MIT — ayrıntılar için [LICENSE](LICENSE).
