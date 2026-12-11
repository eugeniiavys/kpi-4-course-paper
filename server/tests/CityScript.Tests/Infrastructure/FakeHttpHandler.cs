using System.Net;
using System.Text;

namespace CityScript.Tests.Infrastructure;

/// <summary>
/// Фейковий HTTP-обробник для іменованих клієнтів: жодних реальних запитів до t.me чи Concert.ua в тестах.
/// Відповідь — за префіксом URL; невідомий URL — 404.
/// </summary>
public sealed class FakeHttpHandler(Func<Uri, string?> respond) : HttpMessageHandler
{
    public List<Uri> Requests { get; } = [];

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Requests)
        {
            Requests.Add(request.RequestUri!);
        }

        var body = respond(request.RequestUri!);
        return Task.FromResult(body is null
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/html") });
    }
}
