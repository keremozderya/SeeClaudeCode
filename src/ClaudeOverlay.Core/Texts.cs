namespace ClaudeOverlay.Core;

/// <summary>User-visible words. Turkish for a Turkish Windows UI, English otherwise.</summary>
public sealed record Texts(
    string AskingFallback,
    string ApprovalPrefix,
    string ApprovalFallback,
    string MoreQuestions,    // {0} = count
    string Done,
    string DoneStillRunning,
    string MoreChats,        // {0} = count
    string StatusQuestion,
    string StatusQuestions,  // {0} = count
    string StatusWorking,
    string ResetPosition,
    string Exit,
    string Settings,
    string ReadyTitle,
    string ReadyDetail,
    string UpdatedTo)        // {0} = version
{
    public static readonly Texts Turkish = new(
        "Soru soruyor", "Onay", "Onay bekliyor", "(+{0} soru)", "Bitti", "Bitti · arka planda sürüyor",
        "+{0} sohbet daha", "Soru var", "{0} soru", "Çalışıyor", "Konumu sıfırla", "Çıkış", "Ayarlar…",
        "Selam!", "SeeClaudeCode hazır. Claude Code çalışınca burada olacağım.", "{0} sürümüne güncellendi");

    public static readonly Texts English = new(
        "Asking a question", "Approve", "Waiting for approval", "(+{0} more)", "Done", "Done · still running in background",
        "+{0} more chats", "Question", "{0} questions", "Working", "Reset position", "Quit", "Settings…",
        "Hi!", "SeeClaudeCode is ready. I'll show up here while Claude Code works.", "Updated to {0}");

    /// <summary>Language in use; the app sets it from the Windows UI language at startup.</summary>
    public static Texts Current { get; set; } = Turkish;

    /// <param name="twoLetterLanguage">ISO 639-1 code, e.g. CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.</param>
    public static Texts For(string twoLetterLanguage) => twoLetterLanguage == "tr" ? Turkish : English;
}
