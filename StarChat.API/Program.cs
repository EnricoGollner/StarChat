using Microsoft.EntityFrameworkCore;
using StarChat.API.Extensions;
using StarChat.API.Data;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options =>
{
    options.ListenAnyIP(5000);
});

// Add services to the container.
builder.Services.AddInfrastructureAPI(builder.Configuration);
builder.Services.AddInfrastructureJWT(builder.Configuration);
builder.Services.AddInfrastructureSwagger();

builder.Services.AddControllers();

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddEndpointsApiExplorer();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/swagger/v1/swagger.json", "StarChat.API v1");
        options.RoutePrefix = string.Empty;
    });
    app.MapSwagger();

     app.UseHttpsRedirection();
}

// As migrations são aplicadas em qualquer ambiente para que o banco seja criado na primeira execução.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDBContext>();
    db.Database.Migrate();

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
app.UseAuthorization();

app.MapControllers();

app.Run();
