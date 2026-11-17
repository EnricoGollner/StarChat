using SkiaSharp;
using StarChat.API.Utils;

namespace StarChat.Tests.Utils
{
    public class CompressorTests
    {
        private static MemoryStream CreateImage(int width, int height, SKEncodedImageFormat format)
        {
            using var bitmap = new SKBitmap(width, height);
            bitmap.Erase(SKColors.CornflowerBlue);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(format, 100);
            var stream = new MemoryStream();
            data.SaveTo(stream);
            stream.Position = 0;
            return stream;
        }

        [Fact]
        public async Task Imagem_larga_e_reduzida_para_maxWidth_mantendo_proporcao()
        {
            using var input = CreateImage(2560, 1280, SKEncodedImageFormat.Png);

            await using Stream output = await Compressor.CompressImage(input, "image/png");
            using var result = SKBitmap.Decode(output);

            Assert.Equal(1280, result.Width);
            Assert.Equal(640, result.Height);
        }

        [Fact]
        public async Task Imagem_pequena_nao_e_redimensionada()
        {
            using var input = CreateImage(400, 300, SKEncodedImageFormat.Jpeg);

            await using Stream output = await Compressor.CompressImage(input, "image/jpeg");
            using var result = SKBitmap.Decode(output);

            Assert.Equal(400, result.Width);
            Assert.Equal(300, result.Height);
        }

        [Fact]
        public async Task Saida_mantem_o_formato_original()
        {
            using var input = CreateImage(100, 100, SKEncodedImageFormat.Jpeg);

            await using Stream output = await Compressor.CompressImage(input, "image/jpeg");
            using var codec = SKCodec.Create(output);

            Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        }

        [Fact]
        public async Task Svg_e_devolvido_sem_alteracao()
        {
            byte[] svg = System.Text.Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"/>");
            using var input = new MemoryStream(svg);

            await using Stream output = await Compressor.CompressImage(input, "image/svg+xml");
            using var copy = new MemoryStream();
            await output.CopyToAsync(copy);

            Assert.Equal(svg, copy.ToArray());
        }

        [Fact]
        public async Task Tipo_que_nao_e_imagem_lanca_excecao()
        {
            using var input = new MemoryStream([1, 2, 3]);
            await Assert.ThrowsAsync<InvalidOperationException>(() => Compressor.CompressImage(input, "application/pdf"));
        }

        [Fact]
        public async Task Formato_de_imagem_nao_suportado_lanca_excecao()
        {
            using var input = new MemoryStream([1, 2, 3]);
            await Assert.ThrowsAsync<NotSupportedException>(() => Compressor.CompressImage(input, "image/gif"));
        }

        [Fact]
        public async Task Conteudo_invalido_lanca_excecao()
        {
            using var input = new MemoryStream([1, 2, 3, 4]);
            await Assert.ThrowsAsync<InvalidDataException>(() => Compressor.CompressImage(input, "image/png"));
        }
    }
}
