# Claude Code Köşe Simgesi — Tasarım

Tarih: 2026-12-04 · Boyut: küçük proje (kısa tasarım)

## Amaç ve neden
Claude Code çalışırken ekranın sağ alt köşesinde, tüm pencerelerin üstünde küçük bir simge görünsün.
Kullanıcı başka işe geçtiğinde bile Claude'un ne yaptığını bir bakışta görsün:
- Claude **çalışıyor** → simge görünür, hareketli.
- Claude **bitirdi** → simge haber verir.
- Claude **soru soruyor / onay bekliyor** → simge haber verir.

## Hedefler
- Üç durumu doğru ve gecikmesiz göstermek.
- Hafif olmak: sürekli açık kalacak, az bellek, Claude'u yavaşlatmayacak.
- Hem masaüstü uygulamadaki Code sekmesinde hem terminaldeki `claude` ile çalışmak (ikisi de aynı hook ayarlarını okur).

## Hedef dışı
- Simgeden Claude'a cevap yazmak, izin vermek.
- Mac/Linux desteği.

## Anti-hedef (çalışsa bile başarısızlık sayılır)
- Hook'lar Claude'u belirgin yavaşlatırsa.
- ~~Simge oyun/video gibi tam ekran uygulamaların önünde sürekli dikkat dağıtıyorsa ya da tıklamaları engelliyorsa.~~
  Kaldırıldı (2026-12-04, kullanıcının kararı): simge tam ekranda da (ör. YouTube) her zaman görünür.
- Simge kapalıyken Claude hata vermeye başlarsa (simge kapalıyken hook'lar sessizce hiçbir şey yapmamalı).

## Yaklaşımlar
1. **.NET 10 WPF uygulaması — SEÇİLDİ (kullanıcı seçti).** Saydam, her zaman üstte pencere; tek `.exe`; az RAM; kurulu SDK ile derlenir.
2. Electron — en esnek görünüm, ama ~150–200 MB RAM; köşe simgesi için ağır.
3. Sadece PowerShell — derleme yok, ama yavaş açılış, zayıf animasyon, zor bakım.

## Nasıl çalışır (Claude'un kararları, düzeltilebilir)
**Haberleşme:** Uygulama `127.0.0.1` üzerinde küçük bir yerel HTTP dinleyici açar (sadece bu bilgisayar erişebilir).
Her hook, Claude'un stdin'e verdiği JSON'u `curl` ile bu adrese gönderir (`--max-time 1`, hata yutulur).
Uygulama kapalıysa `curl` anında düşer, Claude etkilenmez.

**Olay → durum eşlemesi:**
| Hook | Durum |
|---|---|
| `UserPromptSubmit`, `PreToolUse`, `PostToolUse` | çalışıyor |
| `PreToolUse` (`AskUserQuestion`), `PermissionRequest`, `Notification` (`permission_prompt`, `elicitation_dialog`) | soru soruyor |
| `Stop` | bitti |
| `SessionEnd` | oturum listeden düşer |

`Notification`'ın `idle_prompt` türü kullanılmaz: Claude bittikten 60 sn sonra gelir ve "bitti"yi yanlışlıkla "soru"ya çevirirdi.

**Birden fazla oturum:** Tek simge. En acil durumu gösterir: soru > bitti > çalışıyor.
Simgenin üstüne gelince oturumlar listelenir (proje klasörü adı + durum). Oturumlar hook JSON'undaki `session_id` ve `cwd` ile ayrılır.

**Görünüm (kullanıcının kararı):** Claude Code'un kendi maskotu: terminalde açılışta görünen turuncu, piksel piksel çizilmiş küçük karakter
(iki göz, yanlarda kollar, altta dört bacak). Önünde küçük bir dizüstü bilgisayar var. ~64–80 px, piksel sanatı (XAML'de kare piksellerle, keskin kenarlı).
(Sonradan: proje SeeClaudeCode adıyla MIT lisansıyla yayınlandı; resmi ürün değildir, maskot ve adlar Anthropic'e aittir.)
- Çalışıyor: maskot bilgisayarda yazıyor; kollar sırayla iner kalkar, ekranda satırlar akar.
- Soru: amber renkte nabız + `?` ve yanında konuşma balonu: "Soru var: <klasör>".
- Bitti: yeşil `✓` + konuşma balonu: "Bitti: <klasör>" + kısa Windows bildirim sesi.

**Ne zaman görünür:** Herhangi bir oturum çalışıyor, soru soruyor ya da "bitti" henüz görülmemişse görünür; aksi halde gizlenir.
"Bitti" balonu simgeye tıklayınca ya da o oturumda yeni mesaj gönderilince kapanır. "Soru" durumu, Claude devam edince (`PreToolUse`/`Stop`) kendiliğinden kalkar.

**Konum:** Sağ alt, görev çubuğunun hemen üstü (birincil ekran). Sürüklenemez.

**Kapatma / açılış:** Sistem tepsisinde simge; sağ tık → "Çıkış". Windows açılışında otomatik başlar (Başlangıç klasörüne kısayol).

**Kurulum:** `install.ps1`:
1. Uygulamayı `dotnet publish` ile derler.
2. `~/.claude/settings.json` dosyasını yedekler, mevcut hook'lara dokunmadan yeni hook'ları ekler.
3. Başlangıç kısayolunu oluşturur ve uygulamayı başlatır.

`uninstall.ps1` bunları geri alır.

## Ek (2026-12-04): Düşünme balonu
Kullanıcı isteği: hangi sohbette hangi sorunun geldiği / hangi onayın beklendiği görünsün; maskotun üstünde düşünme balonu olarak.

- Yandaki konuşma balonu kalkar; yerine maskotun **üstünde** bulut biçimli düşünme balonu çıkar (alttan maskotun başına inen iki küçük daire).
- **Sohbet adı:** Claude Code'un kenar çubuğundaki sohbet başlığı. Hook JSON'undaki `transcript_path` dosyasında son `"type":"custom-title"` satırının `customTitle` değeri. Bulunamazsa proje klasörü adı.
- **Satır içeriği** (sohbet başına bir blok: kalın başlık + açıklama, en fazla 2 satır, uzunsa `…` ile kesilir):
  - Soru (`AskUserQuestion`): ilk sorunun metni; birden fazlaysa sonuna `(+N soru)`.
  - Onay (`PermissionRequest`): `Onay: <araç> — <ayrıntı>`; ayrıntı sırasıyla `command`, `file_path`, `url`, `description` alanlarından ilk dolu olan.
  - Onay (`Notification`): bildirim mesajı.
  - Bitti: `✓ Bitti`.
- Balonda önce soru/onay bekleyen sohbetler, sonra bitenler; en fazla 3 sohbet, fazlası `+N sohbet daha`.
- Balon genişliği en fazla ~300 px.

## Kısıtlar
- Windows 11, .NET 10 SDK kurulu. Python yok.
- Kullanıcının mevcut hook'ları korunmalı.

## Kurucuya bırakılanlar
- Port numarası, animasyon zamanlaması, çizimin ayrıntıları.
- Masaüstü uygulamada izin istemlerinin `Notification` hook'unu tetiklediği test edilmeli. Tetiklemiyorsa `PermissionRequest` hook'u denenmeli.

## Ek (2026-12-04): Laptop kucakta, aynı anda birden çok bildirim
- Çalışırken (herhangi bir sohbet çalışıyorsa) maskot laptopu **kucağında** tutar ve yazar. Soru/onay olunca laptopu **yanına bırakır**, elini kaldırır (eski görünüm). Sadece bitmiş iş varsa laptop yanında, maskot dinlenir.
- Bir sohbetin bitmesi başka işleri durdurmaz: bir sohbet aynı anda çalışıyor + bitti + soru bekliyor olabilir. Arka plandaki yardımcı ajanlar `agent_id` ve `SubagentStop` hook'u ile izlenir; tur bitse de ajan sürüyorsa "Bitti · arka planda sürüyor" yazar ve maskot yazmaya devam eder.
- Balon her soruyu (ajan başına ayrı) ve her biten sohbeti listeler; en fazla 5 satır, fazlası `+N`.
- Çizim çift çözünürlükte: maskotun her bloğu 2×2 ince piksel; üst-sol ışık, alt-sağ gölge, gözlerde parıltı, yer gölgesi; laptopta çerçeve, kamera, renkli kod satırları, yanıp sönen imleç, tuşlar ve dokunmatik yüzey.
