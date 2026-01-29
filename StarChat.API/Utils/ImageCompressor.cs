using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Processing;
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

            input.Position = 0;

            if (contentType == "image/svg+xml")
            {
                var svgOutput = new MemoryStream();
                await input.CopyToAsync(svgOutput);
                svgOutput.Position = 0;
                return svgOutput;
            }

            using var image = await Image.LoadAsync(input);

            if (image.Width > maxWidth)
            {
                image.Mutate(x =>
                    x.Resize(new ResizeOptions
                    {
                        Mode = ResizeMode.Max,
                        Size = new Size(maxWidth, 0)
                    })
                );
            }

            var output = new MemoryStream();

            switch (contentType)
            {
                case "image/jpeg":
                case "image/jpg":
                    await image.SaveAsync(output, new JpegEncoder
                    {
                        Quality = quality
                    });
                    break;

                case "image/png":
                    await image.SaveAsync(output, new PngEncoder
                    {
                        CompressionLevel = PngCompressionLevel.BestCompression
                    });
                    break;
                default:
                    throw new NotSupportedException("Formato de imagem não suportado");
            }

            output.Position = 0;
            return output;
        }
    }
}
