using System.Text.RegularExpressions;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>
/// Дешевий фільтр сирих постів до виклику LLM: прибирає повторюваний футер каналу й відсіює
/// лише очевидне — надто короткі пости без зображення та явні маркери реклами (<c>#реклама</c>, <c>#промо</c>).
/// Решту (нативну рекламу, фото без події) розпізнає Haiku.
/// </summary>
public static partial class PostPrefilter
{
    public const int MinTextLength = 30;

    public const string TooShort = "too_short";

    public const string Empty = "empty";

    public const string AdMarker = "ad";

    /// <summary>Результат: очищений текст і причина відсіву (null — пост іде в LLM).</summary>
    public sealed record Result(string Text, string? SkipReason);

    /// <summary>Застосовує фільтр до тексту поста.</summary>
    /// <param name="footerMarker">Фраза футера каналу: рядки, що її містять, вирізаються.</param>
    public static Result Apply(string? text, bool hasImage, string? footerMarker)
    {
        var clean = StripFooter(text ?? "", footerMarker);
        if (clean.Length == 0)
        {
            // Зображення в LLM не передаємо, тож без тексту розбирати нічого.
            return new Result(clean, Empty);
        }

        if (clean.Length < MinTextLength && !hasImage)
        {
            return new Result(clean, TooShort);
        }

        return AdHashtag().IsMatch(clean) ? new Result(clean, AdMarker) : new Result(clean, null);
    }

    /// <summary>Вирізає рядки з футером каналу («Аффішер Києва підкаже, куди сьогодні піти. Підписуйся!»).</summary>
    public static string StripFooter(string text, string? footerMarker)
    {
        if (string.IsNullOrWhiteSpace(footerMarker))
        {
            return text.Trim();
        }

        // У футері назва каналу — посилання: «Аффішер Києва [https://t.me/+…] підкаже», тож URL прибираємо перед порівнянням.
        var lines = text.Split('\n').Where(l => !LinkSuffix().Replace(l, "").Contains(footerMarker, StringComparison.OrdinalIgnoreCase));
        return MultiBlank().Replace(string.Join('\n', lines), "\n\n").Trim();
    }

    [GeneratedRegex(@"#(реклама|промо|промо_пост|ad|ads|promo|sponsored|партнерський|партнерство)(?![\p{L}\d_])",
        RegexOptions.IgnoreCase)]
    private static partial Regex AdHashtag();

    [GeneratedRegex(@"\s*\[https?://[^\]\s]*\]")]
    private static partial Regex LinkSuffix();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex MultiBlank();
}
