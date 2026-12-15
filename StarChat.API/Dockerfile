# Acesse https://aka.ms/customizecontainer para saber como personalizar seu contêiner de depuração e como o Visual Studio usa este Dockerfile para criar suas imagens para uma depuração mais rápida.

# Esta fase é usada durante a execução no VS no modo rápido (Padrão para a configuração de Depuração)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
# ffmpeg converte as mensagens de voz para AAC/.m4a e calcula duração e forma de onda (AudioTranscoder).
RUN apt-get update     && apt-get install -y --no-install-recommends ffmpeg     && rm -rf /var/lib/apt/lists/*
USER $APP_UID
WORKDIR /app
EXPOSE 5000
# EXPOSE 5001

# Esta fase é usada para compilar o projeto de serviço
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["StarChat.API/StarChat.API.csproj", "StarChat.API/"]
RUN dotnet restore "./StarChat.API/StarChat.API.csproj"
COPY . .
WORKDIR "/src/StarChat.API"
RUN dotnet build "./StarChat.API.csproj" -c $BUILD_CONFIGURATION -o /app/build

# Esta fase é usada para publicar o projeto de serviço a ser copiado para a fase final
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./StarChat.API.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

# Esta fase é usada na produção ou quando executada no VS no modo normal (padrão quando não está usando a configuração de Depuração)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
# Readiness sem curl (não existe na imagem): HTTP simples pelo /dev/tcp do bash.
HEALTHCHECK --interval=15s --timeout=5s --start-period=30s --retries=5 \
  CMD bash -c 'exec 3<>/dev/tcp/127.0.0.1/5000; printf "GET /health/ready HTTP/1.0\r\n\r\n" >&3; head -n1 <&3 | grep -q 200' || exit 1
ENTRYPOINT ["dotnet", "StarChat.API.dll"]