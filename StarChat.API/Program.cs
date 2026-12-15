using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using StarChat.API.Extensions;
using StarChat.API.Data;
using StarChat.API.Observability;
using StarChat.API.Utils;
using StarChat.Core.Data.DTOs;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
builder.AddStructuredLogging("StarChat.API");

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(5000);
});

// Add services to the container.
builder.Services.AddInfrastructureAPI(builder.Configuration);
builder.Services.AddInfrastructureJWT(builder.Configuration);
builder.Services.AddInfrastructureSwagger();
builder.Services.AddStarChatHealthChecks();

// Dados inválidos respondem 400 no formato padrão da API (APIResponse com a lista de erros), não no ProblemDetails do [ApiController].
// Ações que precisam de outro resultado usam [InvalidModelStateStatus].
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
    options.InvalidModelStateResponseFactory = context =>
    {
        List<string> errors = context.ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
        return new BadRequestObjectResult(new APIResponse<List<string>> { Message = "Dados inválidos", Data = errors });
    });

// Limita login/cadastro/refresh/logout/perfil por navegador. Todas as chamadas chegam do Blazor (mesmo IP de origem),
// então a partição é o IP que o Blazor informa no cabeçalho X-Client-IP (confiável só porque a API não sai da rede do compose;
// veja ClientIp). Sem o cabeçalho, as requisições dividem a partição "desconhecido".
// 20/min por IP: folga para várias pessoas atrás do mesmo NAT e para as renovações automáticas de token,
// e ainda assim segura tentativas de senha em força bruta.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(ClientIp.GetPartitionKey(context), _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = 20,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0
    }));
    options.AddPolicy<string, ChatMessageRateLimitPolicy>(ChatMessageRateLimitPolicy.Name);
    // Tentativas de entrar em sala por código: por usuário (ou por IP, sem sessão), contra adivinhação de códigos.
    options.AddPolicy(RoomInviteRateLimit.Name, context => RateLimitPartition.GetFixedWindowLimiter(RoomInviteRateLimit.PartitionKey(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = RoomInviteRateLimit.PermitLimit, Window = RoomInviteRateLimit.Window, QueueLimit = 0 }));
    // Preview de links e troca de status: por usuário (ou por IP, sem sessão).
    options.AddPolicy(LinkPreviewRateLimit.Name, context => RateLimitPartition.GetFixedWindowLimiter(RoomInviteRateLimit.PartitionKey(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = LinkPreviewRateLimit.PermitLimit, Window = LinkPreviewRateLimit.Window, QueueLimit = 0 }));
    options.AddPolicy(ChatActionRateLimit.Name, context => RateLimitPartition.GetFixedWindowLimiter(RoomInviteRateLimit.PartitionKey(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = ChatActionRateLimit.PermitLimit, Window = ChatActionRateLimit.Window, QueueLimit = 0 }));
    options.AddPolicy(ProfileStatusRateLimit.Name, context => RateLimitPartition.GetFixedWindowLimiter(RoomInviteRateLimit.PartitionKey(context),
        _ => new FixedWindowRateLimiterOptions { PermitLimit = ProfileStatusRateLimit.PermitLimit, Window = ProfileStatusRateLimit.Window, QueueLimit = 0 }));
});

builder.Services.AddEndpointsApiExplorer();

var app = builder.Build();

app.UseRequestObservability();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{

    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "StarChat.API v1");
        options.RoutePrefix = string.Empty;
    });
    app.MapSwagger();

}

// As migrations são aplicadas em qualquer ambiente para que o banco seja criado na primeira execução.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
    db.Database.Migrate();

    if (MasterAdminRecovery.IsRequested(args))
    {
        Environment.ExitCode = await MasterAdminRecovery.ExecuteAsync(args, scope.ServiceProvider);
        return;
    }

    await StarChat.API.Extensions.AdminSeeder.EnsureAdminAsync(scope.ServiceProvider, app.Configuration, app.Logger);

    // Em S3 compatível (RustFS) o bucket é criado automaticamente. O storage pode demorar a ficar pronto,
    // então tenta algumas vezes; uma falha aqui não impede a API de subir.
    var storage = scope.ServiceProvider.GetRequiredService<StarChat.API.Services.Interfaces.IFileStorageService>();
    for (int attempt = 1; attempt <= 10; attempt++)
    {
        try
        {
            await storage.EnsureBucketAsync();
            break;
        }
        catch (Exception exception)
        {
            app.Logger.LogWarning(exception, "Não foi possível garantir o bucket de anexos (tentativa {Attempt}/10).", attempt);
            if (attempt < 10) await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}

app.UseStatusCodePages();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapStarChatHealthChecks();

app.Run();
