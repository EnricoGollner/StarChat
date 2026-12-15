using SkiaSharp;

namespace StarChat.API.Utils
{
    public static class Compressor
    {
        /// <summary>
        /// Recomprime a imagem (JPEG/PNG) limitando a largura a <paramref name="maxWidth"/>.
        /// A orientação EXIF é aplicada aos pixels, já que o metadado se perde na recodificação.
        /// SVG é devolvido sem alteração.
        /// </summary>
        public static async Task<MemoryStream> CompressImage(
                Stream input,
                string contentType,
                int maxWidth = 1280,
                int quality = 75)
        {
            if (!contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("CompressImage só aceita imagens.");

            var buffer = new MemoryStream();
            input.Position = 0;
            await input.CopyToAsync(buffer);

            if (contentType == "image/svg+xml")
            {
                buffer.Position = 0;
                return buffer;
            }

            using (buffer)
            {
                SKEncodedImageFormat format = contentType switch
                {
                    "image/jpeg" or "image/jpg" or "image/pjpeg" or "image/jfif" => SKEncodedImageFormat.Jpeg,
                    "image/png" => SKEncodedImageFormat.Png,
                    _ => throw new NotSupportedException("Formato de imagem não suportado")
                };

                using SKData data = SKData.CreateCopy(buffer.ToArray());
                using SKCodec codec = SKCodec.Create(data)
                    ?? throw new InvalidDataException("Não foi possível ler a imagem enviada.");
                using SKBitmap source = SKBitmap.Decode(codec)
                    ?? throw new InvalidDataException("Não foi possível ler a imagem enviada.");

                using SKBitmap? oriented = ApplyOrigin(source, codec.EncodedOrigin);
                SKBitmap bitmap = oriented ?? source;

                // A largura máxima vale para a imagem já orientada (ex.: retrato girado de um paisagem armazenado).
                using SKBitmap? resized = bitmap.Width > maxWidth
                    ? bitmap.Resize(
                        new SKImageInfo(maxWidth, Math.Max(1, (int)Math.Round(bitmap.Height * (maxWidth / (double)bitmap.Width)))),
                        new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
                    : null;
                bitmap = resized ?? bitmap;

                using SKImage image = SKImage.FromBitmap(bitmap);
                // PNG é sem perdas: o parâmetro de qualidade só vale para JPEG.
                using SKData encoded = image.Encode(format, format == SKEncodedImageFormat.Jpeg ? quality : 100);

                var output = new MemoryStream();
                encoded.SaveTo(output);
                output.Position = 0;
                return output;
            }
        }

        /// <summary>
        /// Gera a foto de perfil: aplica a orientação EXIF, recorta o quadrado central e reduz para no máximo
        /// <paramref name="size"/>×<paramref name="size"/>. A saída é sempre JPEG; a transparência vira fundo branco.
        /// </summary>
        /// <exception cref="InvalidDataException">O conteúdo não é uma imagem legível.</exception>
        public static MemoryStream CropSquare(byte[] content, int size, int quality = 85)
        {
            using SKData data = SKData.CreateCopy(content);
            using SKCodec codec = SKCodec.Create(data) ?? throw new InvalidDataException("Não foi possível ler a imagem enviada.");
            using SKBitmap source = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Não foi possível ler a imagem enviada.");
            using SKBitmap? oriented = ApplyOrigin(source, codec.EncodedOrigin);
            SKBitmap bitmap = oriented ?? source;

            int side = Math.Min(bitmap.Width, bitmap.Height);
            int target = Math.Min(side, size);
            var crop = SKRect.Create((bitmap.Width - side) / 2f, (bitmap.Height - side) / 2f, side, side);

            using var surface = SKSurface.Create(new SKImageInfo(target, target, SKColorType.Rgba8888, SKAlphaType.Premul));
            surface.Canvas.Clear(SKColors.White);
            using (SKImage sourceImage = SKImage.FromBitmap(bitmap))
                surface.Canvas.DrawImage(sourceImage, crop, SKRect.Create(target, target),
                    new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));

            using SKImage image = surface.Snapshot();
            using SKData encoded = image.Encode(SKEncodedImageFormat.Jpeg, quality);
            var output = new MemoryStream();
            encoded.SaveTo(output);
            output.Position = 0;
            return output;
        }

        /// <summary>
        /// Devolve um novo bitmap com a orientação <paramref name="origin"/> aplicada aos pixels,
        /// ou <c>null</c> quando a imagem já está na orientação padrão.
        /// </summary>
        private static SKBitmap? ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
        {
            // Default equivale a TopLeft.
            if (origin == SKEncodedOrigin.TopLeft)
                return null;

            int width = source.Width;
            int height = source.Height;
            // Origens 5 a 8 (EXIF) giram 90°: largura e altura trocam.
            bool swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
                or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

            var result = new SKBitmap(new SKImageInfo(swap ? height : width, swap ? width : height, source.ColorType, source.AlphaType));
            using var canvas = new SKCanvas(result);
            canvas.Clear(SKColors.Transparent);

            switch (origin)
            {
                case SKEncodedOrigin.TopRight: // espelhada na horizontal
                    canvas.Translate(width, 0);
                    canvas.Scale(-1, 1);
                    break;
                case SKEncodedOrigin.BottomRight: // girada 180°
                    canvas.Translate(width, height);
                    canvas.RotateDegrees(180);
                    break;
                case SKEncodedOrigin.BottomLeft: // espelhada na vertical
                    canvas.Translate(0, height);
                    canvas.Scale(1, -1);
                    break;
                case SKEncodedOrigin.LeftTop: // transposta
                    canvas.RotateDegrees(90);
                    canvas.Scale(1, -1);
                    break;
                case SKEncodedOrigin.RightTop: // precisa girar 90° no sentido horário
                    canvas.Translate(height, 0);
                    canvas.RotateDegrees(90);
                    break;
                case SKEncodedOrigin.RightBottom: // transversa
                    canvas.Translate(height, width);
                    canvas.RotateDegrees(90);
                    canvas.Scale(-1, 1);
                    break;
                case SKEncodedOrigin.LeftBottom: // precisa girar 90° no sentido anti-horário
                    canvas.Translate(0, width);
                    canvas.RotateDegrees(-90);
                    break;
            }

            canvas.DrawBitmap(source, 0, 0);
            return result;
        }
    }
}
