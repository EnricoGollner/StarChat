using System.ComponentModel;
using System.Diagnostics;

namespace StarChat.API.Utils
{
    /// <summary>Áudio já convertido para AAC mono em .m4a, com a duração e a forma de onda calculadas no servidor.</summary>
    /// <param name="Content">Arquivo .m4a pronto para o armazenamento (posição no início).</param>
    /// <param name="DurationMs">Duração real, em milissegundos.</param>
    /// <param name="Peaks">Picos normalizados (0 a 255) de <see cref="AudioTranscoder.WaveformSamples"/> trechos de mesma duração.</param>
    public sealed record TranscodedAudio(MemoryStream Content, int DurationMs, byte[] Peaks);

    /// <summary>
    /// Converte áudios enviados (WebM/Opus, Ogg, M4A, MP3) para AAC mono de 48 kbps em .m4a, que toca em qualquer navegador
    /// (inclusive no Safari/iPhone), usando o ffmpeg instalado no servidor (ou o caminho em <c>FFMPEG_PATH</c>).
    /// </summary>
    public static class AudioTranscoder
    {
        public const string OutputExtension = ".m4a";
        public const string OutputContentType = "audio/mp4";

        /// <summary>Quantidade de picos da forma de onda.</summary>
        public const int WaveformSamples = 64;

        /// <summary>Taxa usada só para medir a duração e os picos (a qualidade do arquivo final não depende dela).</summary>
        private const int AnalysisSampleRate = 8000;

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

        private static string FfmpegPath => Environment.GetEnvironmentVariable("FFMPEG_PATH") is { Length: > 0 } path ? path : "ffmpeg";

        public static bool IsAudio(string contentType)
        {
            string mediaType = contentType.Split(';', 2)[0].Trim();
            return mediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)
                || mediaType.Equals("application/ogg", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Indica se o ffmpeg pode ser executado neste ambiente.</summary>
        public static bool IsAvailable()
        {
            try
            {
                using Process? process = Process.Start(NewStartInfo(["-version"]));
                if (process == null) return false;

                process.StandardOutput.ReadToEnd();
                return process.WaitForExit(TimeSpan.FromSeconds(10)) && process.ExitCode == 0;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
            {
                return false;
            }
        }

        /// <exception cref="InvalidDataException">O ffmpeg não está disponível, falhou ou o arquivo não tem áudio legível; a mensagem pode ser mostrada ao usuário.</exception>
        public static async Task<TranscodedAudio> TranscodeAsync(Stream input, CancellationToken cancellationToken)
        {
            // Os contêineres MP4 podem ter o índice no fim do arquivo, então a entrada e a saída precisam ser arquivos (não pipes).
            string directory = Directory.CreateTempSubdirectory("starchat-audio-").FullName;
            string inputPath = Path.Combine(directory, "entrada.bin");
            string outputPath = Path.Combine(directory, "saida" + OutputExtension);

            try
            {
                await using (FileStream file = File.Create(inputPath))
                    await input.CopyToAsync(file, cancellationToken);

                // "-protocol_whitelist file" impede que um arquivo malicioso faça o ffmpeg abrir endereços de rede ou outros arquivos.
                await RunAsync(
                    ["-nostdin", "-hide_banner", "-loglevel", "error", "-protocol_whitelist", "file", "-i", inputPath,
                     "-vn", "-map_metadata", "-1", "-ac", "1", "-c:a", "aac", "-b:a", "48k", "-movflags", "+faststart", "-y", outputPath],
                    captureOutput: false, cancellationToken);

                byte[] pcm = await RunAsync(
                    ["-nostdin", "-hide_banner", "-loglevel", "error", "-protocol_whitelist", "file", "-i", outputPath,
                     "-vn", "-ac", "1", "-ar", AnalysisSampleRate.ToString(), "-f", "s16le", "pipe:1"],
                    captureOutput: true, cancellationToken);

                int samples = pcm.Length / sizeof(short);
                if (samples == 0)
                    throw new InvalidDataException("O áudio enviado está vazio ou não pôde ser lido.");

                var output = new MemoryStream();
                await using (FileStream converted = File.OpenRead(outputPath))
                    await converted.CopyToAsync(output, cancellationToken);
                output.Position = 0;

                int durationMs = (int)Math.Round(samples * 1000d / AnalysisSampleRate);
                return new TranscodedAudio(output, durationMs, ComputePeaks(pcm, samples));
            }
            finally
            {
                try
                {
                    Directory.Delete(directory, recursive: true);
                }
                catch (IOException)
                {
                    // Sobras em /tmp não afetam o resultado.
                }
            }
        }

        /// <summary>Divide as amostras em <see cref="WaveformSamples"/> trechos e guarda o maior valor absoluto de cada um, normalizado pelo maior pico geral.</summary>
        public static byte[] ComputePeaks(ReadOnlySpan<byte> pcm, int samples)
        {
            var peaks = new int[WaveformSamples];

            for (int i = 0; i < samples; i++)
            {
                int bucket = (int)((long)i * WaveformSamples / samples);
                int value = Math.Abs((int)BitConverter.ToInt16(pcm.Slice(i * sizeof(short), sizeof(short))));
                if (value > peaks[bucket]) peaks[bucket] = value;
            }

            int max = Math.Max(1, peaks.Max());
            return peaks.Select(p => (byte)Math.Round(p * 255d / max)).ToArray();
        }

        private static ProcessStartInfo NewStartInfo(IEnumerable<string> arguments)
        {
            var startInfo = new ProcessStartInfo(FfmpegPath)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            // ArgumentList não passa por shell: nomes de arquivo nunca são interpretados como comandos.
            foreach (string argument in arguments)
                startInfo.ArgumentList.Add(argument);

            return startInfo;
        }

        /// <summary>Executa o ffmpeg e devolve o que ele escreveu na saída padrão (vazio se <paramref name="captureOutput"/> for falso).</summary>
        private static async Task<byte[]> RunAsync(string[] arguments, bool captureOutput, CancellationToken cancellationToken)
        {
            Process process;
            try
            {
                process = Process.Start(NewStartInfo(arguments))
                    ?? throw new InvalidDataException("Não foi possível processar o áudio.");
            }
            catch (Win32Exception ex)
            {
                // ffmpeg não instalado: para o usuário é só uma falha de processamento (o detalhe vai para o log da API).
                throw new InvalidDataException("Não foi possível processar o áudio.", ex);
            }

            using (process)
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                timeout.CancelAfter(Timeout);

                try
                {
                    // As duas saídas são lidas em paralelo; ler só uma poderia travar o processo com o buffer da outra cheio.
                    var stdout = new MemoryStream();
                    Task copy = process.StandardOutput.BaseStream.CopyToAsync(stdout, timeout.Token);
                    Task<string> stderr = process.StandardError.ReadToEndAsync(timeout.Token);

                    await Task.WhenAll(copy, stderr);
                    await process.WaitForExitAsync(timeout.Token);

                    if (process.ExitCode != 0)
                        throw new InvalidDataException("O áudio enviado não pôde ser convertido. Verifique se o arquivo está íntegro.",
                            new InvalidOperationException($"ffmpeg saiu com código {process.ExitCode}: {stderr.Result}"));

                    return captureOutput ? stdout.ToArray() : [];
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    throw new InvalidDataException("A conversão do áudio demorou demais e foi cancelada.");
                }
                finally
                {
                    if (!process.HasExited)
                        process.Kill(entireProcessTree: true);
                }
            }
        }
    }
}
