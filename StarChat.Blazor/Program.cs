using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using MudBlazor;
using MudBlazor.Services;
using StarChat.Blazor.Components;
using StarChat.Blazor.Components.Pages.Authentication.Token;
using StarChat.Blazor.Observability;
using StarChat.Blazor.Services;

var builder = WebApplication.CreateBuilder(args);
builder.AddStructuredLogging("StarChat.Blazor");
builder.Services.AddStarChatHealthChecks();

// Configure response compression to include "application/octet-stream"
// Compresses the data sent between the server and client to make it faster
builder.Services.AddResponseCompression(options => {
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/octet-stream"]);
});

// Add MudBlazor services
builder.Services.AddMudServices(config =>
{
    config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomLeft;
});

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/";
        options.AccessDeniedPath = "/";
    });
builder.Services.AddAuthorization();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/";
    options.AccessDeniedPath = "/";
});

// As chaves ficam fora do wwwroot (que é servido como arquivo estático) e em um volume dedicado.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo("/var/dpkeys/"))
    .SetApplicationName("StarChat");

builder.Services.AddHttpClient("BaseClient", client =>
{
    var baseUrl = $"{builder.Configuration.GetValue<string>("ApiSettings:BaseUrl")}/api/v1/";
    client.BaseAddress = new Uri(baseUrl);
});

// Todos os circuitos rodam neste processo: o tempo real do chat é um barramento em memória compartilhado.
builder.Services.AddSingleton<ChatEventBus>();
builder.Services.AddSingleton<CallRegistry>();
builder.Services.AddSingleton<VoiceRoomRegistry>();
// IP do navegador do circuito, enviado à API no cabeçalho X-Client-IP (preenchido em Routes a partir do App.razor).
builder.Services.AddScoped<ClientInfo>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<AvatarCache>();
builder.Services.AddScoped<AppThemeState>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<IAppearanceStore>(services => services.GetRequiredService<ChatService>());
builder.Services.AddScoped<ChatCircuitConnection>();
builder.Services.AddScoped<CircuitHandler>(services => services.GetRequiredService<ChatCircuitConnection>());
builder.Services.AddScoped<UserAdminService>();

builder.Services.AddScoped<ITokenProvider, TokenProvider>();
builder.Services.AddScoped<AuthenticationStateProvider, APIAuthenticationStateProvider>();

// Atrás do proxy reverso (Caddy) o esquema/host originais chegam nos cabeçalhos X-Forwarded-*.
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseRequestObservability();
app.UseResponseCompression();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();

     //app.UseHttpsRedirection();
}

app.UseAntiforgery();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapStarChatHealthChecks();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run("http://0.0.0.0:8080");
