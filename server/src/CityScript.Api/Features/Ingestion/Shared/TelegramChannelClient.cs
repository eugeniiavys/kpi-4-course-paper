using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace CityScript.Api.Features.Ingestion.Shared;

/// <summary>Пост публічного Telegram-каналу з веб-превʼю <c>t.me/s/&lt;канал&gt;</c>.</summary>
/// <param name="ExternalId">Номер поста в каналі (ключ ідемпотентності в <c>raw_posts</c>).</param>
public sealed record ChannelPost(string ExternalId, DateTime? PostedAt, string Text, List<string> MediaUrls, string Url);

/// <summary>
/// Збір постів публічного каналу через <c>https://t.me/s/&lt;канал&gt;</c> (spec §4.5) без Bot API:
/// сторінки гортаються через <c>?before=&lt;id&gt;</c> з паузою ≥ 1 с між запитами.
/// </summary>
public sealed partial class TelegramChannelClient(IHttpClientFactory httpClientFactory, IngestionOptions options)
{
    public const string HttpClientName = "event-sources";

    /// <summary>
    /// Завантажує до <paramref name="maxPages"/> сторінок, доки пости не стануть старшими за <paramref name="since"/>.
    /// </summary>
    public async Task<List<ChannelPost>> FetchAsync(string channel, int maxPages, DateTime since, CancellationToken ct)
    {
        var http = httpClientFactory.CreateClient(HttpClientName);
        var posts = new Dictionary<string, ChannelPost>();
        string? before = null;

        for (var page = 0; page < maxPages; page++)
        {
            if (page > 0)
            {
                await Task.Delay(options.RequestDelay, ct);
            }

            var url = $"https://t.me/s/{Uri.EscapeDataString(channel)}" + (before is null ? "" : $"?before={before}");
            var html = await http.GetStringAsync(url, ct);
            var batch = ParsePage(html, channel);
            if (batch.Count == 0)
            {
                break;
            }

            foreach (var post in batch)
            {
                posts.TryAdd(post.ExternalId, post);
            }

            var oldest = batch.MinBy(p => long.Parse(p.ExternalId, CultureInfo.InvariantCulture))!;
            before = oldest.ExternalId;
            if (oldest.PostedAt is { } at && at < since)
            {
                break;
            }
        }

        return posts.Values.Where(p => p.PostedAt is null || p.PostedAt >= since).ToList();
    }

    /// <summary>Розбирає HTML сторінки каналу: номер, дата, текст (з посиланнями) і фото кожного поста.</summary>
    public static List<ChannelPost> ParsePage(string html, string channel)
    {
        var result = new List<ChannelPost>();
        var starts = MessageStart().Matches(html).Select(m => m.Index).ToList();
        for (var i = 0; i < starts.Count; i++)
        {
            var block = html[starts[i]..(i + 1 < starts.Count ? starts[i + 1] : html.Length)];
            var post = DataPost().Match(block);
            if (!post.Success || !post.Groups[1].Value.Equals(channel, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var id = post.Groups[2].Value;
            DateTime? postedAt = DateTimeAttr().Match(block) is { Success: true } dt
                && DateTimeOffset.TryParse(dt.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
                    ? parsed.UtcDateTime
                    : null;
            var text = MessageText().Match(block) is { Success: true } t ? HtmlToText(t.Groups[1].Value) : "";
            var media = PhotoUrl().Matches(block).Select(m => m.Groups[1].Value).Distinct().Take(10).ToList();
            result.Add(new ChannelPost(id, postedAt, text, media, $"https://t.me/{channel}/{id}"));
        }

        return result;
    }

    /// <summary>HTML тексту поста → звичайний текст; посилання зберігаються як «текст [url]».</summary>
    public static string HtmlToText(string html)
    {
        var s = LineBreak().Replace(html, "\n");
        s = Link().Replace(s, m =>
        {
            var (href, label) = (WebUtility.HtmlDecode(m.Groups[1].Value), m.Groups[2].Value);
            var plain = Tag().Replace(label, "");
            return href.StartsWith("http", StringComparison.OrdinalIgnoreCase) && !plain.Contains(href, StringComparison.Ordinal)
                ? $"{plain} [{href}]"
                : plain;
        });
        s = Tag().Replace(s, "");
        return WebUtility.HtmlDecode(s).Trim();
    }

    [GeneratedRegex("<div class=\"tgme_widget_message_wrap")]
    private static partial Regex MessageStart();

    [GeneratedRegex("data-post=\"([^/\"]+)/(\\d+)\"")]
    private static partial Regex DataPost();

    [GeneratedRegex("<time[^>]+datetime=\"([^\"]+)\"")]
    private static partial Regex DateTimeAttr();

    [GeneratedRegex("<div class=\"tgme_widget_message_text[^\"]*\"[^>]*>(.*?)</div>", RegexOptions.Singleline)]
    private static partial Regex MessageText();

    [GeneratedRegex("tgme_widget_message_photo_wrap[^\"]*\"[^>]*background-image:url\\('([^']+)'\\)")]
    private static partial Regex PhotoUrl();

    [GeneratedRegex("<br\\s*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreak();

    [GeneratedRegex("<a[^>]+href=\"([^\"]*)\"[^>]*>(.*?)</a>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Link();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tag();
}
