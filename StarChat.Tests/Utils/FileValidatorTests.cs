using Microsoft.AspNetCore.Http;
using StarChat.API.Utils;
using System.Text;

namespace StarChat.Tests.Utils
{
    public class FileValidatorTests
    {
        private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];
        private static readonly byte[] JpgHeader = [0xFF, 0xD8, 0xFF, 0xE0, 0x00];
        private static readonly byte[] PdfHeader = Encoding.ASCII.GetBytes("%PDF-1.7 conteudo");

        private static IFormFile CreateFile(string name, string contentType, byte[] content) =>
            new FormFile(new MemoryStream(content), 0, content.Length, "file", name) { Headers = new HeaderDictionary(), ContentType = contentType };

        private static IFormFile CreateSvg(string svg) => CreateFile("a.svg", "image/svg+xml", Encoding.UTF8.GetBytes(svg));

        [Theory]
        [InlineData("a.png", "image/png")]
        [InlineData("a.PNG", "image/png")]
        public async Task Png_valido_passa(string name, string mime) =>
            Assert.Null(await FileValidator.ValidateAsync(CreateFile(name, mime, PngHeader), default));

        [Theory]
        [InlineData("a.jpg", "image/jpeg")]
        [InlineData("a.jpeg", "image/jpg")]
        [InlineData("a.JFIF", "image/pjpeg")]
        public async Task Jpeg_valido_passa(string name, string mime) =>
            Assert.Null(await FileValidator.ValidateAsync(CreateFile(name, mime, JpgHeader), default));

        [Fact]
        public async Task Pdf_valido_passa() =>
            Assert.Null(await FileValidator.ValidateAsync(CreateFile("a.pdf", "application/pdf", PdfHeader), default));

        [Fact]
        public async Task Zip_valido_passa() =>
            Assert.Null(await FileValidator.ValidateAsync(CreateFile("a.zip", "application/zip", [0x50, 0x4B, 0x03, 0x04, 0x00]), default));

        [Fact]
        public async Task Rar_valido_passa() =>
            Assert.Null(await FileValidator.ValidateAsync(CreateFile("a.rar", "application/octet-stream", [0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x00]), default));

        [Theory]
        [InlineData("a.exe", "application/octet-stream")]
        [InlineData("a.html", "text/html")]
        [InlineData("semextensao", "image/png")]
        public async Task Extensao_nao_permitida_e_rejeitada(string name, string mime)
        {
            string? error = await FileValidator.ValidateAsync(CreateFile(name, mime, PngHeader), default);
            Assert.Contains("não permitido", error);
        }

        [Fact]
        public async Task Mime_diferente_da_extensao_e_rejeitado()
        {
            string? error = await FileValidator.ValidateAsync(CreateFile("a.png", "application/pdf", PngHeader), default);
            Assert.Contains("MIME", error);
        }

        [Fact]
        public async Task Arquivo_vazio_e_rejeitado()
        {
            string? error = await FileValidator.ValidateAsync(CreateFile("a.png", "image/png", []), default);
            Assert.Contains("vazio", error);
        }

        [Fact]
        public async Task Conteudo_que_nao_bate_com_assinatura_e_rejeitado()
        {
            string? error = await FileValidator.ValidateAsync(CreateFile("a.png", "image/png", Encoding.ASCII.GetBytes("MZ executavel disfarcado")), default);
            Assert.Contains("não corresponde", error);
        }

        [Fact]
        public async Task Arquivo_menor_que_a_assinatura_e_rejeitado()
        {
            string? error = await FileValidator.ValidateAsync(CreateFile("a.png", "image/png", [0x89, 0x50]), default);
            Assert.NotNull(error);
        }

        [Fact]
        public async Task Svg_simples_passa() =>
            Assert.Null(await FileValidator.ValidateAsync(CreateSvg("<svg xmlns=\"http://www.w3.org/2000/svg\"><circle r=\"5\"/></svg>"), default));

        [Fact]
        public async Task Svg_com_gradiente_e_link_comum_passa() =>
            Assert.Null(await FileValidator.ValidateAsync(CreateSvg(
                "<svg xmlns=\"http://www.w3.org/2000/svg\"><defs><linearGradient id=\"g\"/></defs><a href=\"https://exemplo.com\"><rect fill=\"url(#g)\"/></a></svg>"), default));

        [Fact]
        public async Task Svg_sem_tag_svg_e_rejeitado()
        {
            string? error = await FileValidator.ValidateAsync(CreateSvg("<html></html>"), default);
            Assert.Contains("SVG válido", error);
        }

        [Theory]
        [InlineData("<svg><script>alert(1)</script></svg>")]
        [InlineData("<svg><a href=\"javascript:alert(1)\"/></svg>")]
        [InlineData("<svg><foreignObject/></svg>")]
        [InlineData("<svg onload=\"alert(1)\"></svg>")]
        [InlineData("<svg><rect onclick = \"x()\"/></svg>")]
        [InlineData("<svg><a href=\"&#106;avascript:alert(1)\"/></svg>")]
        [InlineData("<svg><use href=\"data:image/svg+xml;base64,PHN2Zz4=\"/></svg>")]
        [InlineData("<svg><USE xlink:href=\"#x\"/></svg>")]
        [InlineData("<svg><animate attributeName=\"href\" to=\"x\"/></svg>")]
        [InlineData("<svg><set attributeName=\"href\" to=\"x\"/></svg>")]
        [InlineData("<svg><image xlink:href = 'data:text/html,x'/></svg>")]
        [InlineData("<svg><a href=\" JavaScript&colon;alert(1)\"/></svg>")]
        [InlineData("<!DOCTYPE svg [<!ENTITY x \"y\">]><svg>&x;</svg>")]
        public async Task Svg_com_conteudo_ativo_e_rejeitado(string svg)
        {
            string? error = await FileValidator.ValidateAsync(CreateSvg(svg), default);
            Assert.Contains("conteúdo ativo", error);
        }
    }
}
