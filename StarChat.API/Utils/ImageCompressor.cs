using SkiaSharp;

namespace StarChat.API.Utils
{
    public static class Compressor
    {
        public static async Task<Stream> CompressImage(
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

            SKEncodedImageFormat format = contentType switch
            {
                "image/jpeg" or "image/jpg" or "image/pjpeg" or "image/jfif" => SKEncodedImageFormat.Jpeg,
                "image/png" => SKEncodedImageFormat.Png,
                _ => throw new NotSupportedException("Formato de imagem não suportado")
            };

            buffer.Position = 0;
            using SKBitmap source = SKBitmap.Decode(buffer)
                ?? throw new InvalidDataException("Não foi possível ler a imagem enviada.");

            SKBitmap bitmap = source;
            SKBitmap? resized = null;

            if (source.Width > maxWidth)
            {
                int height = (int)Math.Round(source.Height * (maxWidth / (double)source.Width));
                resized = source.Resize(new SKImageInfo(maxWidth, Math.Max(1, height)), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                if (resized != null)
                    bitmap = resized;
            }

            try
            {
                using SKImage image = SKImage.FromBitmap(bitmap);
                // PNG é sem perdas: o parâmetro de qualidade só vale para JPEG.
                using SKData encoded = image.Encode(format, format == SKEncodedImageFormat.Jpeg ? quality : 100);

                var output = new MemoryStream();
                encoded.SaveTo(output);
                output.Position = 0;
                return output;
            }
            finally
            {
                resized?.Dispose();
            }
        }
    }
}
