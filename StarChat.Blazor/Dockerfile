# Acesse https://aka.ms/customizecontainer para saber como personalizar seu contêiner de depuração e como o Visual Studio usa este Dockerfile para criar suas imagens para uma depuração mais rápida.

# Esta fase é usada durante a execução no VS no modo rápido (Padrão para a configuração de Depuração)
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS base
# Diretório das chaves do Data Protection (volume nomeado herda esta permissão na primeira montagem).
RUN mkdir -p /var/dpkeys && chown $APP_UID /var/dpkeys
USER $APP_UID
WORKDIR /app
EXPOSE 8080
# EXPOSE 8081

# Esta fase é usada para compilar o projeto de serviço
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["StarChat.Blazor/StarChat.Blazor.csproj", "StarChat.Blazor/"]
RUN dotnet restore "./StarChat.Blazor/StarChat.Blazor.csproj"
COPY . .
WORKDIR "/src/StarChat.Blazor"
RUN dotnet build "./StarChat.Blazor.csproj" -c $BUILD_CONFIGURATION -o /app/build

# Esta fase é usada para publicar o projeto de serviço a ser copiado para a fase final
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./StarChat.Blazor.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# Esta fase é usada na produção ou quando executada no VS no modo normal (padrão quando não está usando a configuração de Depuração)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
# Readiness sem curl (não existe na imagem): HTTP simples pelo /dev/tcp do bash.
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=5 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/8080; printf "GET /health/ready HTTP/1.0\r\n\r\n" >&3; head -n1 <&3 | grep -q 200' || exit 1
ENTRYPOINT ["dotnet", "StarChat.Blazor.dll"]