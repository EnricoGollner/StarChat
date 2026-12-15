using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StarChat.API.Data;
using StarChat.API.Observability;

namespace StarChat.Tests.Services;

public class ObservabilityTests
{
    private static async Task<DefaultHttpContext> Run(string? incoming)
    {
        var context = new DefaultHttpContext();
        if (incoming != null) context.Request.Headers[CorrelationIdMiddleware.HeaderName] = incoming;
        await new CorrelationIdMiddleware(_ => Task.CompletedTask).InvokeAsync(context);
        return context;
    }

    [Fact]
    public async Task CorrelationId_ReaproveitaValorValidoEDevolveNaResposta()
    {
        var context = await Run("abc-123_XYZ");
        Assert.Equal("abc-123_XYZ", context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString());
        Assert.Equal("abc-123_XYZ", context.TraceIdentifier);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("com espaço\nquebra")]
    [InlineData("{\"x\":1}")]
    public async Task CorrelationId_GeraNovoQuandoAusenteOuInvalido(string? incoming)
    {
        var context = await Run(incoming);
        string id = context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString();
        Assert.Equal(32, id.Length);
        Assert.NotEqual(incoming, id);
    }

    [Fact]
    public async Task CorrelationId_RejeitaValorLongo()
    {
        var context = await Run(new string('a', 65));
        Assert.Equal(32, context.Response.Headers[CorrelationIdMiddleware.HeaderName].ToString().Length);
    }

    [Fact]
    public async Task DatabaseHealthCheck_SaudavelComBancoDisponivel()
    {
        using var connection = new Microsoft.Data.Sqlite.SqliteConnection("DataSource=:memory:");
        connection.Open();
        var options = new DbContextOptionsBuilder<AppDBContext>().UseSqlite(connection).Options;
        using var db = new AppDBContext(options);
        var result = await new DatabaseHealthCheck(db).CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task DatabaseHealthCheck_NaoSaudavelSemBanco()
    {
        var options = new DbContextOptionsBuilder<AppDBContext>().UseSqlite("DataSource=/nao/existe/x.db;Mode=ReadOnly").Options;
        using var db = new AppDBContext(options);
        var result = await new DatabaseHealthCheck(db).CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }
}
