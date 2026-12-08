using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FinSight.Modules.Auth.Mail;

// Razor bileşenini HTML metnine çevirir (Java ITemplateEngine.process karşılığı)
internal interface IMailTemplateRenderer
{
    Task<string> RenderAsync<TComponent>(IDictionary<string, object?> parameters)
        where TComponent : IComponent;
}

internal sealed class MailTemplateRenderer : IMailTemplateRenderer, IAsyncDisposable
{
    private readonly ServiceProvider _provider;

    public MailTemplateRenderer()
    {
        // Varsayılan HtmlEncoder yalnız Latin alfabesini olduğu gibi bırakır (ı, ş, ğ... &#x131; olurdu).
        // Thymeleaf de Türkçe karakterleri kaçışlamaz: bu yüzden UnicodeRanges.All. Uygulamanın kendi
        // HtmlEncoder kaydından bağımsız olsun diye renderer'a özel küçük bir sağlayıcı kullanılır.
        var services = new ServiceCollection();
        services.AddSingleton(HtmlEncoder.Create(UnicodeRanges.All));
        _provider = services.BuildServiceProvider();
    }

    public async Task<string> RenderAsync<TComponent>(IDictionary<string, object?> parameters)
        where TComponent : IComponent
    {
        // HtmlRenderer kök bileşen durumunu kendisi atılana kadar tutar: tek ömürlük renderer her mail için bellek biriktirirdi.
        // Bu yüzden HER render'da yeni bir renderer kurulur ve atılır; yalnız ağır/sabit parçalar (ServiceProvider, HtmlEncoder) tekildir.
        // Her renderer kendi Dispatcher'ına sahiptir, eşzamanlı mail gönderimleri birbirini beklemez.
        await using var renderer = new HtmlRenderer(_provider, NullLoggerFactory.Instance);
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var output = await renderer.RenderComponentAsync<TComponent>(ParameterView.FromDictionary(parameters));
            return output.ToHtmlString();
        });
    }

    public async ValueTask DisposeAsync() => await _provider.DisposeAsync();
}
