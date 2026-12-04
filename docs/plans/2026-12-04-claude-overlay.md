# Claude Code Köşe Simgesi — Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Claude Code çalışırken / soru sorarken / bitirince sağ alt köşede, her şeyin üstünde Claude Code maskotunu gösteren, Windows açılışında kendiliğinden başlayan bir WPF uygulaması.

**Architecture:** Claude Code hook'ları stdin JSON'unu `curl` ile `http://localhost:47823/event` adresine POST eder. Uygulamadaki `EventServer` bunu alır, `HookEvent.Parse` ile çözer, `SessionTracker` oturum durumlarını tutar; `OverlayWindow` en acil durumu maskotla gösterir. Mantık `ClaudeOverlay.Core` kitaplığında (test edilir), arayüz `ClaudeOverlay` WPF projesinde.

**Tech Stack:** .NET 10 SDK (10.0.302), WPF (`net10.0-windows`, `UseWindowsForms` yalnızca tepsi simgesi için), xUnit, `System.Text.Json`, `HttpListener`, PowerShell 5.1 kurulum betikleri.

**Spec:** `ClaudeOverlay/DESIGN.md`

## Global Constraints

- Port: `47823`, adres `http://localhost:47823/event`. Sabit: `OverlayConfig.Port`.
- Sunucu cevabı her zaman boş gövdeli `204` olmalı (UserPromptSubmit hook'unun stdout'u Claude'a bağlam olarak eklenir; çıktı sıfır olmalı).
- Hook komutu (tek satır, `"shell": "bash"`, `"timeout": 5`):
  `curl -s -o /dev/null --max-time 1 -X POST -H 'Content-Type: application/json' --data-binary @- http://localhost:47823/event >/dev/null 2>&1 || true`
- Mevcut `~/.claude/settings.json` hook'ları korunur; dosya değiştirilmeden önce `settings.json.bak-overlay-<yyyyMMddHHmmss>` yedeği alınır.
- Öncelik: `Asking` > `Done` > `Working`.
- Balon metinleri: `Bitti: <klasör>`, `Soru var: <klasör>`. Klasör = `cwd`'nin son parçası; boşsa `Claude`.
- Maskot rengi `#D97757`, arka plaka `#1F1E1D` (%85 opak), soru rengi amber `#F2A93B`, bitti yeşili `#4CAF50`.
- Tek örnek: `Mutex` adı `Local\ClaudeOverlay.SingleInstance`; ikinci örnek sessizce çıkar.
- Otomatik başlatma: `%APPDATA%\Microsoft\Windows\Start Menu\Programs\Startup\ClaudeOverlay.lnk`.
- Kurulum yeri: `%LOCALAPPDATA%\ClaudeOverlay\ClaudeOverlay.exe` (`dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true`).
- (Sonradan değişti: proje SeeClaudeCode adıyla MIT lisansıyla yayınlandı; resmi ürün değildir.)

## Review Focus

1. **Simge kapalıyken hook'lar:** `curl` hemen düşmeli, çıkış kodu 0, stdout boş. → Task 4'te komut metni testi + Task 6'da elle süre ölçümü.
2. **Kesilen iş (Esc), `Stop` gelmez:** `Working`/`Asking` 30 dk olaysız kalırsa düşürülür; yeni `UserPromptSubmit` zaten sıfırlar. → Task 2 `PruneStale` testleri.
3. **`settings.json` yok / boş / bozuk / kurulum iki kez çalıştı:** yok/boş → oluştur; bozuk JSON → hata ver, dosyaya dokunma; ikinci kurulum çift kayıt eklemez. → Task 4 testleri.
4. **Bozuk istek gövdesi, GET isteği, büyük gövde:** yok sayılır, sunucu çalışmaya devam eder. → Task 3 testleri.
5. **İki örnek (başlangıç + elle açma):** ikinci örnek port/mutex çakışmasında çökme penceresi göstermeden çıkar. → Task 5 elle doğrulama.

---

### Task 1: Çözüm iskeleti + `HookEvent.Parse`

**Files:**
- Create: `ClaudeOverlay.sln`, `src/ClaudeOverlay.Core/ClaudeOverlay.Core.csproj` (`net10.0`), `src/ClaudeOverlay.Core/HookEvent.cs`, `src/ClaudeOverlay.Core/OverlayConfig.cs`, `tests/ClaudeOverlay.Core.Tests/` (xUnit, `net10.0`), `tests/ClaudeOverlay.Core.Tests/HookEventTests.cs`, `.gitignore` (`bin/ obj/`)
- `git init` in `ClaudeOverlay/`

**Interfaces:**
- Produces:
  - `public static class OverlayConfig { public const int Port = 47823; public static string EventUrl => $"http://localhost:{Port}/event"; }`
  - `public enum HookKind { UserPromptSubmit, PreToolUse, PostToolUse, PermissionRequest, Notification, Stop, SessionEnd, Other }`
  - `public sealed record HookEvent(string SessionId, string Cwd, HookKind Kind, string? ToolName, string? NotificationType, string? Message)`
  - `public static HookEvent? HookEvent.Parse(string json)` — geçersiz JSON veya `session_id` yoksa `null`. Alanlar: `session_id`, `cwd`, `hook_event_name`, `tool_name`, `notification_type`, `message`. Bilinmeyen `hook_event_name` → `HookKind.Other`.

- [ ] **Step 1: Testleri yaz**

```csharp
[Fact] public void Parses_PreToolUse() {
  var e = HookEvent.Parse("""{"session_id":"s1","cwd":"C:\\Users\\me\\Desktop","hook_event_name":"PreToolUse","tool_name":"AskUserQuestion"}""");
  Assert.Equal(new HookEvent("s1", @"C:\Users\me\Desktop", HookKind.PreToolUse, "AskUserQuestion", null, null), e);
}
[Fact] public void Parses_Notification_type_and_message() { /* notification_type "permission_prompt", message "Claude needs your permission" → alanlar dolu */ }
[Fact] public void Unknown_event_is_Other() { /* hook_event_name "SubagentStop" → HookKind.Other */ }
[Theory, InlineData("not json"), InlineData("{}"), InlineData("[]"), InlineData("")]
public void Invalid_returns_null(string body) => Assert.Null(HookEvent.Parse(body));
```

- [ ] **Step 2: `dotnet test` → derleme hatası / FAIL**
- [ ] **Step 3: `HookEvent.Parse`'ı `JsonDocument` ile yaz; eksik `cwd` → `""`**
- [ ] **Step 4: `dotnet test` → PASS**
- [ ] **Step 5: Commit** `feat: scaffold solution and hook event parser`

---

### Task 2: `SessionTracker`

**Files:**
- Create: `src/ClaudeOverlay.Core/SessionTracker.cs`, `tests/ClaudeOverlay.Core.Tests/SessionTrackerTests.cs`

**Interfaces:**
- Consumes: `HookEvent`, `HookKind` (Task 1)
- Produces:
  - `public enum SessionStatus { Working, Asking, Done }`
  - `public sealed record SessionInfo(string Id, string Folder, SessionStatus Status, DateTime LastUpdateUtc)`
  - `public sealed class SessionTracker(Func<DateTime> utcNow)`
    - `void Apply(HookEvent e)`
    - `void AcknowledgeDone()` — tüm `Done` oturumları listeden çıkarır
    - `void PruneStale(TimeSpan maxAge)` — `Working`/`Asking` olup `LastUpdateUtc` `maxAge`'den eski olanları çıkarır; `Done`'a dokunmaz
    - `IReadOnlyList<SessionInfo> Sessions` (en son güncellenen önce)
    - `SessionStatus? Top` — öncelik `Asking` > `Done` > `Working`; boşsa `null`
    - `event Action? Changed` — liste/durum her değiştiğinde
    - `event Action<SessionInfo>? Alert` — bir oturum `Done` ya da `Asking` durumuna **yeni geçtiğinde** (aynı durumda tekrar olay gelirse tetiklenmez)
    - `static string FolderName(string cwd)` — sondaki `\`/`/` atılır, son parça; boşsa `"Claude"`

**Olay kuralları:**
| Olay | Sonuç |
|---|---|
| `UserPromptSubmit`, `PostToolUse` | `Working` |
| `PreToolUse`, `ToolName == "AskUserQuestion"` | `Asking` |
| `PreToolUse` (diğer) | `Working` |
| `PermissionRequest` | `Asking` |
| `Notification`, tür `permission_prompt` / `elicitation_dialog` | `Asking` |
| `Notification`, tür `null` ve `Message` içinde "permission" (büyük/küçük harf duyarsız) | `Asking` |
| `Notification` (diğer, ör. `idle_prompt`) | yok sayılır |
| `Stop` | `Done` |
| `SessionEnd` | oturum çıkarılır |
| `Other` | yok sayılır |

- [ ] **Step 1: Testleri yaz** (sahte saat `() => now`)

```csharp
[Fact] public void Prompt_makes_working()            // Top == Working, Alert yok
[Fact] public void AskUserQuestion_makes_asking_and_alerts_once()   // iki PreToolUse(AskUserQuestion) → Alert 1 kez
[Fact] public void PostToolUse_after_asking_returns_to_working()
[Fact] public void Idle_prompt_notification_does_not_change_done() // Stop sonra Notification(idle_prompt) → Top == Done
[Fact] public void Permission_message_without_type_is_asking()
[Fact] public void Priority_asking_over_done_over_working()        // 3 oturum → Top == Asking; asking oturumu SessionEnd → Done
[Fact] public void Acknowledge_removes_only_done()
[Fact] public void New_prompt_in_done_session_clears_done()        // Stop → UserPromptSubmit → Working
[Fact] public void PruneStale_drops_old_working_keeps_done()       // now += 31 dk, PruneStale(30 dk)
[Theory, InlineData(@"C:\Users\me\Desktop\", "Desktop"), InlineData("/home/x/proj", "proj"), InlineData("", "Claude")]
public void FolderName_cases(string cwd, string expected)
```

- [ ] **Step 2: `dotnet test` → FAIL**
- [ ] **Step 3: `SessionTracker`'ı yaz** (`Dictionary<string, SessionInfo>`; çağrılar UI iş parçacığından yapılacak, kilit gerekmez — Task 5 `Dispatcher` ile çağırır)
- [ ] **Step 4: `dotnet test` → PASS**
- [ ] **Step 5: Commit** `feat: session state tracker`

---

### Task 3: `EventServer`

**Files:**
- Create: `src/ClaudeOverlay.Core/EventServer.cs`, `tests/ClaudeOverlay.Core.Tests/EventServerTests.cs`

**Interfaces:**
- Produces: `public sealed class EventServer(int port, Action<string> onBody) : IDisposable`
  - `void Start()` — `HttpListener` önek `http://localhost:{port}/`; port meşgulse `HttpListenerException` fırlatır
  - Yalnızca `POST /event` için gövdeyi okur (en çok 1 MB, fazlası kesilir ve yok sayılır), `onBody`'yi çağırır; her istek boş gövdeli cevap alır: `POST /event` → `204`, diğerleri → `404`
  - `onBody` istisnası yutulur, sunucu çalışmaya devam eder

- [ ] **Step 1: Testleri yaz** (rastgele boş port, `HttpClient`)

```csharp
[Fact] public async Task Post_event_delivers_body_and_returns_empty_204()
  // gövde == gönderilen, StatusCode == 204, içerik uzunluğu 0
[Fact] public async Task Get_returns_404_and_does_not_call_handler()
[Fact] public async Task Handler_exception_does_not_stop_server() // ilk istekte throw, ikinci istek yine 204
[Fact] public void Second_server_on_same_port_throws()
```

- [ ] **Step 2: `dotnet test` → FAIL**
- [ ] **Step 3: `EventServer`'ı yaz** (`GetContextAsync` döngüsü, `Dispose` dinleyiciyi kapatır)
- [ ] **Step 4: `dotnet test` → PASS**
- [ ] **Step 5: Commit** `feat: local event server`

---

### Task 4: `HooksInstaller`

**Files:**
- Create: `src/ClaudeOverlay.Core/HooksInstaller.cs`, `tests/ClaudeOverlay.Core.Tests/HooksInstallerTests.cs`

**Interfaces:**
- Produces:
  - `public static class HooksInstaller`
    - `const string Command` — Global Constraints'teki hook komutu, birebir
    - `static readonly string[] Events = ["UserPromptSubmit","PreToolUse","PostToolUse","PermissionRequest","Notification","Stop","SessionEnd"]`
    - `static string Install(string settingsJson)` — her olay dizisine `{"matcher":"*","hooks":[{"type":"command","shell":"bash","command":Command,"timeout":5}]}` grubunu ekler (`UserPromptSubmit`, `Stop`, `SessionEnd`'de `matcher` yok). Önce kendi eski kayıtlarını siler (idempotent). Boş/whitespace girdi → `{}` gibi davranır. Geçersiz JSON → `FormatException`.
    - `static string Uninstall(string settingsJson)` — `command` içinde `localhost:47823/event` geçen hook'ları siler; boşalan grupları ve boşalan olay dizilerini siler; `hooks` boşalırsa onu da siler.
    - `static void InstallFile(string path)` / `static void UninstallFile(string path)` — yedek alır (`<path>.bak-overlay-<yyyyMMddHHmmss>`, dosya varsa), yazar (girintili JSON, UTF-8 BOM'suz). Dosya yoksa yedeksiz oluşturur.

- [ ] **Step 1: Testleri yaz**

```csharp
[Fact] public void Install_keeps_existing_hooks()   // mevcut PostToolUse Bash grubu + bizimki → 2 grup
[Fact] public void Install_twice_has_no_duplicates()
[Fact] public void Install_on_empty_string_creates_all_events() // 7 olay da var
[Fact] public void Install_keeps_other_top_level_settings()     // "outputStyle":"Concise" korunur
[Fact] public void Invalid_json_throws_FormatException()
[Fact] public void Uninstall_removes_only_ours()                 // mevcut hook kalır, diğer 6 olay anahtarı silinir
[Fact] public void Command_is_silent_and_never_fails()
  // Assert.Contains(">/dev/null 2>&1 || true", Command); Assert.Contains("--max-time 1", Command)
[Fact] public void InstallFile_writes_backup() // geçici klasör; .bak-overlay-* dosyası orijinal içerikle
```

- [ ] **Step 2: `dotnet test` → FAIL**
- [ ] **Step 3: `JsonNode` ile yaz**
- [ ] **Step 4: `dotnet test` → PASS**
- [ ] **Step 5: Commit** `feat: settings.json hook installer`

---

### Task 5: WPF uygulaması (maskot, pencere, balon, tepsi)

**Files:**
- Create: `src/ClaudeOverlay/ClaudeOverlay.csproj` (`net10.0-windows`, `UseWPF`, `UseWindowsForms`, `OutputType WinExe`, Core'a referans), `App.xaml(.cs)`, `OverlayWindow.xaml(.cs)`, `MascotView.cs`, `TrayIcon.cs`, `Assets/app.ico`

**Interfaces:**
- Consumes: `EventServer`, `HookEvent.Parse`, `SessionTracker`, `HooksInstaller.InstallFile/UninstallFile`, `OverlayConfig.Port`
- Produces (Task 6 kullanır): komut satırı
  - `ClaudeOverlay.exe` → simgeyi çalıştırır
  - `ClaudeOverlay.exe --install-hooks [settingsPath]` / `--uninstall-hooks [settingsPath]` → pencere açmadan işi yapar, çıkış kodu 0/1, hata mesajını stderr'e yazar. Varsayılan yol `%USERPROFILE%\.claude\settings.json`.

**Davranış:**
- `App.OnStartup`: argüman varsa CLI; yoksa mutex al (alamazsa çık), `EventServer` başlat (hata → sessizce çık), gelen gövdeyi `Dispatcher.BeginInvoke` ile `tracker.Apply`'a ver. 60 sn'de bir `PruneStale(30 dk)`.
- `OverlayWindow`: `WindowStyle=None`, `AllowsTransparency=True`, `Background=Transparent`, `Topmost=True`, `ShowInTaskbar=False`, `ShowActivated=False`; `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` (Alt+Tab'da görünmez, odak çalmaz). Konum: `SystemParameters.WorkArea` sağ alt, 16 px boşluk. Ekran ayarı değişince (`SystemEvents.DisplaySettingsChanged`) yeniden konumla. `tracker.Top == null` → `Hide()`, değilse `Show()`. Ara sıra başka "topmost" pencerenin altında kalmasın diye görünürken 2 sn'de bir `Topmost` yeniden uygulanır.
- Tıklama: simgeye sol tık → `AcknowledgeDone()` ve balonu kapat.
- Fareyle üstüne gelme: `ToolTip` içinde her oturum için `"<klasör> — Çalışıyor|Soru var|Bitti"` satırı.
- `Alert`: balon (maskotun solunda, yuvarlak köşeli koyu kart, beyaz yazı) `Bitti: <klasör>` / `Soru var: <klasör>`; `Done` için `SystemSounds.Asterisk.Play()`, `Asking` için `SystemSounds.Exclamation.Play()`. `Done` balonu tıklanana kadar, `Asking` balonu durum değişene kadar kalır.
- `MascotView` (piksel sanatı, `DrawingVisual`/`OnRender`, `RenderOptions.EdgeMode=Aliased`). Maskot ızgarası (18×5, `#`=turuncu, `.`=boş; boş gözler plaka renginde görünür). Piksel en/boy oranı 1:2 (dikey), piksel 4×8 px:
  ```
  ...############...
  ...##.######.##...
  .################.
  ...############...
  ....#.#....#.#....
  ```
  Kollar = 2. satırdaki `x=1,2` ve `x=15,16`. Önünde açık bir dizüstü bilgisayar (gri gövde, ekranı görünür; çizim ayrıntısı kurucunun seçimi). Plaka: `#1F1E1D` %85 opak, köşe yarıçapı 14, iç boşluk 10.
  - `Working`: 180 ms'de bir kare; sol kol / sağ kol sırayla bir satır aşağı iner (klavyeye vurur), ekranda 3 kısa çizgi yukarı kayar.
  - `Asking`: maskot durur, plaka kenarı amber nabız (1 sn), sağ üstte amber `?` rozeti.
  - `Done`: maskot durur, sağ üstte yeşil `✓` rozeti.
- `TrayIcon`: `NotifyIcon`, `app.ico`, ipucu "Claude Code simgesi", sağ tık menüsü: "Çıkış".

- [ ] **Step 1: Projeyi oluştur, çözüme ekle, `dotnet build` → başarılı**
- [ ] **Step 2: Yukarıdaki davranışı yaz**
- [ ] **Step 3: Elle doğrula** — `dotnet run --project src/ClaudeOverlay`, sonra bash'te:
  ```bash
  echo '{"session_id":"t1","cwd":"C:\\x\\Desktop","hook_event_name":"UserPromptSubmit"}' | curl -s -X POST --data-binary @- http://localhost:47823/event
  ```
  Beklenen: sağ altta yazan maskot. Ardından `PreToolUse`+`AskUserQuestion` → amber + `Soru var: Desktop` balonu + ses; `Stop` → yeşil `✓` + `Bitti: Desktop`; simgeye tık → gizlenir. Ekran görüntüsüyle kontrol et.
- [ ] **Step 4: İkinci örneği başlat → hata penceresi yok, hemen çıkar**
- [ ] **Step 5: Commit** `feat: overlay window with pixel mascot and tray`

---

### Task 6: Kurulum / kaldırma betikleri + uçtan uca doğrulama

**Files:**
- Create: `install.ps1`, `uninstall.ps1`, `README.md` (3–4 satır: kurulum, kaldırma)

**Interfaces:**
- Consumes: `--install-hooks` / `--uninstall-hooks` (Task 5), yollar Global Constraints'te

**`install.ps1`** sırasıyla: çalışan `ClaudeOverlay` sürecini durdur → `dotnet publish` (Global Constraints'teki argümanlar) `%LOCALAPPDATA%\ClaudeOverlay` içine → `ClaudeOverlay.exe --install-hooks` → Başlangıç kısayolunu `WScript.Shell` ile oluştur → uygulamayı başlat → ne yapıldığını yazdır.
**`uninstall.ps1`**: süreci durdur → `--uninstall-hooks` → kısayolu sil → `%LOCALAPPDATA%\ClaudeOverlay` klasörünü sil.

- [ ] **Step 1: Betikleri yaz**
- [ ] **Step 2: `install.ps1` çalıştır** → `settings.json` içinde 7 olayda hook var, mevcut `PostToolUse` grubu duruyor, `.bak-overlay-*` yedeği var, kısayol var, süreç çalışıyor
- [ ] **Step 3: Simge kapalıyken hook süresi** — süreci durdur, Task 5 Step 3'teki `curl` komutunu hook komutuyla çalıştır: çıkış kodu 0, çıktı boş, < 1.5 sn. Sonra süreci yeniden başlat.
- [ ] **Step 4: Gerçek oturumla dene** — yeni bir Claude Code oturumunda mesaj gönder → maskot yazıyor; Claude bitirince yeşil `✓` + balon; izin isteyen bir komut → amber `?`. Masaüstü uygulamasında izin sorusu amber'e çevirmiyorsa hangi hook'un geldiğini `EventServer` gövdelerini geçici günlüğe yazarak bul ve `SessionTracker` kurallarını buna göre düzelt (testiyle).
- [ ] **Step 5: Commit** `feat: install and uninstall scripts`
