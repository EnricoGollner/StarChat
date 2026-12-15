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

        /// <summary>Gera um JPEG com a metade esquerda vermelha e a direita azul.</summary>
        private static byte[] CreateSplitJpeg(int width, int height)
        {
            using var bitmap = new SKBitmap(width, height);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Blue);
                using var red = new SKPaint { Color = SKColors.Red };
                canvas.DrawRect(0, 0, width / 2f, height, red);
            }
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Jpeg, 100);
            return data.ToArray();
        }

        /// <summary>
        /// Insere logo após o SOI um segmento APP1 (Exif) mínimo, big-endian, com apenas a tag Orientation (0x0112).
        /// </summary>
        private static byte[] WithExifOrientation(byte[] jpeg, ushort orientation)
        {
            byte[] tiff =
            [
                (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08, // cabeçalho TIFF; IFD0 no offset 8
                0x00, 0x01,                                               // uma entrada
                0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01,           // Orientation, SHORT, 1 valor
                (byte)(orientation >> 8), (byte)orientation, 0x00, 0x00,
                0x00, 0x00, 0x00, 0x00,                                   // sem próximo IFD
            ];
            byte[] exifHeader = [(byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00];
            int length = 2 + exifHeader.Length + tiff.Length; // o campo de tamanho inclui os próprios 2 bytes

            using var output = new MemoryStream();
            output.Write(jpeg, 0, 2); // SOI (FF D8)
            output.Write([0xFF, 0xE1, (byte)(length >> 8), (byte)length]);
            output.Write(exifHeader);
            output.Write(tiff);
            output.Write(jpeg, 2, jpeg.Length - 2);
            return output.ToArray();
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
        public async Task Jpeg_com_orientacao_exif_e_girado_nos_pixels()
        {
            byte[] jpeg = WithExifOrientation(CreateSplitJpeg(200, 100), orientation: 6);
            using (var codec = SKCodec.Create(new MemoryStream(jpeg)))
                Assert.Equal(SKEncodedOrigin.RightTop, codec.EncodedOrigin); // garante que o EXIF montado é válido
            using var input = new MemoryStream(jpeg);

            await using Stream output = await Compressor.CompressImage(input, "image/jpeg");
            using var result = SKBitmap.Decode(output);

            // Orientação 6 = girar 90° no sentido horário: a metade esquerda (vermelha) passa a ser a de cima.
            Assert.Equal(100, result.Width);
            Assert.Equal(200, result.Height);
            SKColor top = result.GetPixel(50, 50);
            SKColor bottom = result.GetPixel(50, 150);
            Assert.True(top.Red > 200 && top.Blue < 60, $"topo deveria ser vermelho: {top}");
            Assert.True(bottom.Blue > 200 && bottom.Red < 60, $"base deveria ser azul: {bottom}");
        }

        [Fact]
        public async Task Largura_maxima_vale_para_a_imagem_ja_orientada()
        {
            // Armazenada 2000x1000 (mais larga que maxWidth), mas exibida em retrato 1000x2000: não deve ser reduzida.
            using var input = new MemoryStream(WithExifOrientation(CreateSplitJpeg(2000, 1000), orientation: 6));

            await using Stream output = await Compressor.CompressImage(input, "image/jpeg");
            using var result = SKBitmap.Decode(output);

            Assert.Equal(1000, result.Width);
            Assert.Equal(2000, result.Height);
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

        [Fact]
        public void CropSquare_recorta_o_centro_e_reduz_para_o_lado_maximo()
        {
            // 400x200: metade esquerda vermelha, direita azul. O quadrado central (100..300) fica metade de cada cor.
            using MemoryStream output = Compressor.CropSquare(CreateSplitJpeg(400, 200), 64);

            using SKBitmap result = SKBitmap.Decode(output);
            Assert.Equal(64, result.Width);
            Assert.Equal(64, result.Height);
            Assert.True(result.GetPixel(8, 32).Red > 200);
            Assert.True(result.GetPixel(56, 32).Blue > 200);
        }

        [Fact]
        public void CropSquare_nao_amplia_imagem_menor_e_gera_jpeg()
        {
            using MemoryStream png = CreateImage(30, 50, SKEncodedImageFormat.Png);
            using MemoryStream output = Compressor.CropSquare(png.ToArray(), 256);

            using SKCodec codec = SKCodec.Create(output);
            Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
            Assert.Equal(30, codec.Info.Width);
            Assert.Equal(30, codec.Info.Height);
        }

        [Fact]
        public void CropSquare_aplica_a_orientacao_exif()
        {
            // 200x100 girada 90° (orientação 6) vira 100x200: o recorte central sai com 100x100.
            using MemoryStream output = Compressor.CropSquare(WithExifOrientation(CreateSplitJpeg(200, 100), orientation: 6), 256);

            using SKBitmap result = SKBitmap.Decode(output);
            Assert.Equal(100, result.Width);
            Assert.Equal(100, result.Height);
        }
    }
}
