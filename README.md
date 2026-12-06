# SeeClaudeCode

<p align="center"><img src="docs/images/demo.gif" alt="The mascot pops up and says hi, types while Claude works, puts the laptop down and asks when Claude needs an answer, and shows a check when a chat is done" width="302"></p>

A small always-on-top Windows overlay that shows what [Claude Code](https://claude.com/claude-code) is doing. A pixel-art Claude Code mascot sits in the corner of your screen:

- **Hello:** when Windows starts (and after an update or install) the mascot pops up, waves and says "Hi!" for about 2 seconds.
- **Working:** the mascot types on the laptop in its lap.
- **Question or approval:** a multiple-choice question, a permission request, a plan waiting for approval, or a reply that ends with a question. It puts the laptop down, raises a hand and shows a thought bubble with the chat's name and the question or the command it wants to run.
- **Finished:** a green ✓ and "Done" for that chat. Other chats keep working, and the mascot keeps typing.

![Working, asking, and done while another chat is still working](docs/images/states.png)

The mascot plate, the thought bubble and the windows use a translucent "liquid glass" look: a dark tint that keeps text readable, a soft sheen on top and a light-catching rim.

Several chats, background agents and notifications are shown at once (up to 5 lines in the bubble). It works with Claude Code in the terminal and in the Claude desktop app, because both read the same hook settings.

> **Not an official product.** SeeClaudeCode is an independent fan project. It is not made, endorsed or supported by Anthropic. "Claude", "Claude Code" and the Claude Code mascot are Anthropic's.

## Install

1. Download **SeeClaudeCode.exe** from the [latest release](https://github.com/keremozderya/SeeClaudeCode/releases/latest). No .NET install is needed.
2. Run it and click **Install**.

Windows SmartScreen may warn because the exe is not code-signed: choose *More info* → *Run anyway*.

Installed copies **update themselves**: about 30 seconds after start and then every 6 hours SeeClaudeCode checks this repository's latest release, downloads the new exe, checks its SHA-256 against the digest GitHub publishes, and switches over when no question or unseen "Done" is showing. Turn it off in Settings → Automatic updates.

Requires Windows 10 or 11 and Claude Code.

### Build from source

Needs the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/keremozderya/SeeClaudeCode.git
cd SeeClaudeCode
powershell -ExecutionPolicy Bypass -File install.ps1
```

The script builds the app into `%USERPROFILE%\.claude\SeeClaudeCode`, adds hooks to `%USERPROFILE%\.claude\settings.json` (after backing it up, and without touching your other hooks), starts it, and adds it to your Startup folder.

`-ExecutionPolicy Bypass` applies to that one command only; it does not change your Windows settings.

## Use

- **Move it:** drag the mascot or the bubble. The spot is remembered.
- **Open a chat:** click its line in the bubble. Claude desktop app chats open in the app; terminal chats bring their terminal window to the front. Its "Done" goes away.
- **Dismiss all "Done":** click the mascot.
- **Anywhere on screen:** the bubble opens above or below, left or right, wherever it fits, so the mascot never moves.
- **Back to the corner:** double-click the mascot.
- **Settings / Reset position / Quit:** right-click the mascot icon in the notification area.

### Settings

<img src="docs/images/settings.png" alt="Settings window" width="420">

| Setting | Choices |
| --- | --- |
| Over full screen (videos, games, presentations) | Always · Only questions/done (default) · Hide |
| Show while working | On (default) · Off: only questions and "Done" appear |
| Hide "Done" | On click (default) · After 5 minutes |
| Sound on question / when done | On or off, each |
| Size | Small · Normal · Large |
| Language | Automatic (Windows language) · Türkçe · English |
| Automatic updates | On (default) · Off |
| Start with Windows | On or off |

Changes apply right away and are saved in `preferences.json` next to the program.

## Uninstall

Settings → **Uninstall** removes the hooks (after backing up `settings.json`), the Startup shortcut and the program folder. From a source checkout you can also run:

```powershell
powershell -ExecutionPolicy Bypass -File uninstall.ps1
```

## How it works

Claude Code [hooks](https://docs.claude.com/en/docs/claude-code/hooks) (`UserPromptSubmit`, `PreToolUse` for `AskUserQuestion`, `PostToolUse`, `PermissionRequest`, `Notification`, `Stop`, `SubagentStop`, `SessionEnd`) pipe their JSON to `curl`, which posts it to `http://localhost:47823/event`. The app accepts only local requests without a browser `Origin`, answers with an empty `204`, and updates the mascot. If the app isn't running, the hook exits silently in about 0.2 s.

Chat titles are read from the chat's transcript (`custom-title` entries); when a turn ends, its last message is checked for a closing question. Errors are logged to `%TEMP%\SeeClaudeCode.log`; every hook event received (kind and tool only, no text) goes to `%TEMP%\SeeClaudeCode-events.log`.

Release: `powershell -ExecutionPolicy Bypass -File release.ps1 -Version 1.2.3 -Publish` builds the stand-alone exe and creates the GitHub release.

Development: `dotnet test` runs the unit tests (`tests/ClaudeOverlay.Core.Tests`). `dotnet run --project tools/PreviewRenderer` regenerates the images in `docs/images` from the real overlay view.

## License

[MIT](LICENSE). The license covers this project's code. It grants no rights to Anthropic's names, logos or mascot.

---

## Türkçe

Claude Code'un ne yaptığını ekranın köşesinde, her şeyin üstünde gösteren küçük bir Windows uygulaması. Bilgisayar açılınca maskot sağ alttan çıkıp el sallar ve "Selam!" der. Plaka, balon ve pencereler yarı saydam "liquid glass" görünümündedir. Claude Code maskotu çalışırken kucağındaki laptopta yazar. Soru ya da onay olunca laptopu yanına bırakır, elini kaldırır ve düşünme balonunda hangi sohbette ne sorulduğunu gösterir. İş bitince yeşil ✓ ve "Bitti" çıkar; diğer sohbetler çalışmaya devam eder. Aynı anda birden fazla bildirim gösterebilir. Windows dili Türkçeyse yazılar Türkçe çıkar.

> **Resmi ürün değildir.** SeeClaudeCode bağımsız bir hayran projesidir; Anthropic tarafından yapılmamış, onaylanmamış ve desteklenmemektedir. "Claude", "Claude Code" ve Claude Code maskotu Anthropic'e aittir.

- Kurulum: [son sürümden](https://github.com/keremozderya/SeeClaudeCode/releases/latest) **SeeClaudeCode.exe**'yi indir, çalıştır, **Kur**'a tıkla. .NET kurmak gerekmez. SmartScreen uyarırsa *Ek bilgi* → *Yine de çalıştır*.
- Güncelleme: kurulu sürüm kendini otomatik günceller (Ayarlar → Otomatik güncelle).
- Kaldırma: Ayarlar → **Kaldır**.
- Sohbeti açma: balondaki satırına tıkla; Claude uygulamasındaki sohbet açılır, terminaldeki sohbetin penceresi öne gelir.
- Taşıma: maskotu ya da balonu sürükle; yeri hatırlanır. Balon ekrana sığan yöne açılır, maskot yerinden oynamaz. Maskota çift tıklamak ya da tepsi menüsündeki "Konumu sıfırla" sağ alta geri koyar.
- Ayarlar: saatin yanındaki maskot simgesine sağ tık, "Ayarlar…". Tam ekranda görünme, çalışırken görünme, "Bitti"nin ne zaman kaybolacağı, sesler, boyut, dil ve Windows ile başlama buradan değişir.
- Kapatma: saatin yanındaki maskot simgesine sağ tık, "Çıkış". Bilgisayar açılınca kendiliğinden başlar.
