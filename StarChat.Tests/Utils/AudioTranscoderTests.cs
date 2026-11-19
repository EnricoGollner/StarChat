using StarChat.API.Utils;
using System.Buffers.Binary;
using System.Diagnostics;

namespace StarChat.Tests.Utils
{
    public class AudioTranscoderTests
    {
        [RequiresFfmpeg]
        public async Task TranscodeAsync_converte_wav_para_m4a_e_calcula_metadados()
        {
            byte[] wav = await FfmpegAudioTestData.GenerateAsync("wav", "pcm_s16le");
            using var input = new MemoryStream(wav);

            TranscodedAudio result = await AudioTranscoder.TranscodeAsync(input, default);

            using var output = result.Content;
            Assert.Equal(0, output.Position);
            Assert.Equal("ftyp"u8.ToArray(), output.ToArray()[4..8]);
            Assert.InRange(result.DurationMs, 1850, 2150);
            Assert.Equal(64, result.Peaks.Length);
            Assert.Contains((byte)255, result.Peaks);
            Assert.True(output.Length < input.Length);
        }

        [Theory]
        [InlineData("audio/webm;codecs=opus", true)]
        [InlineData("application/ogg", true)]
        [InlineData("application/pdf", false)]
        public void IsAudio_reconhece_os_mimes_aceitos(string mime, bool expected) =>
            Assert.Equal(expected, AudioTranscoder.IsAudio(mime));

        [Fact]
        public void ComputePeaks_normaliza_o_maior_valor_absoluto_de_cada_trecho()
        {
            const int samples = 128;
            byte[] pcm = new byte[samples * sizeof(short)];
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(0), 1024);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(2), -16384);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(254), short.MinValue);

            byte[] peaks = AudioTranscoder.ComputePeaks(pcm, samples);

            Assert.Equal(64, peaks.Length);
            Assert.Equal(128, peaks[0]);
            Assert.All(peaks[1..^1], peak => Assert.Equal(0, peak));
            Assert.Equal(255, peaks[^1]);
        }

        [Fact]
        public async Task TranscodeAsync_rejeita_entrada_invalida()
        {
            using var input = new MemoryStream([0x1A, 0x45, 0xDF, 0xA3, 0]);

            var error = await Assert.ThrowsAsync<InvalidDataException>(() => AudioTranscoder.TranscodeAsync(input, default));

            Assert.Contains("áudio", error.Message);
            Assert.DoesNotContain("ffmpeg", error.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class RequiresFfmpegAttribute : FactAttribute
    {
        private static readonly bool Available = AudioTranscoder.IsAvailable();

        public RequiresFfmpegAttribute()
        {
            if (!Available)
                Skip = "ffmpeg indisponível no PATH ou em FFMPEG_PATH.";
        }
    }

    internal static class FfmpegAudioTestData
    {
        public static async Task<byte[]> GenerateAsync(string format, string codec)
        {
            string executable = Environment.GetEnvironmentVariable("FFMPEG_PATH") is { Length: > 0 } path ? path : "ffmpeg";
            var startInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };

            string[] args = ["-nostdin", "-hide_banner", "-loglevel", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=2",
                "-c:a", codec, "-f", format, "pipe:1"];
            foreach (string arg in args)
                startInfo.ArgumentList.Add(arg);

            using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Não foi possível executar o ffmpeg.");
            using var buffer = new MemoryStream();
            Task<string> errors = process.StandardError.ReadToEndAsync();
            await process.StandardOutput.BaseStream.CopyToAsync(buffer);
            await process.WaitForExitAsync();
            string error = await errors;
            Assert.True(process.ExitCode == 0, error);
            return buffer.ToArray();
        }
    }
}
