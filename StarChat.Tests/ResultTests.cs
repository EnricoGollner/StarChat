using StarChat.Core;

namespace StarChat.Tests
{
    public class ResultTests
    {
        [Fact]
        public void Ok_indica_sucesso_sem_erros()
        {
            var result = Result.Ok();
            Assert.True(result.Success);
            Assert.Empty(result.Errors);
        }

        [Fact]
        public void Fail_com_varios_erros_preserva_todos()
        {
            var result = Result.Fail(["a", "b"]);
            Assert.False(result.Success);
            Assert.Equal(["a", "b"], result.Errors);
        }

        [Fact]
        public void Generico_ok_carrega_dados()
        {
            var result = Result<int>.Ok(42);
            Assert.True(result.Success);
            Assert.Equal(42, result.Data);
        }

        [Fact]
        public void Generico_fail_com_mensagem_nao_tem_dados()
        {
            var result = Result<string>.Fail("erro");
            Assert.False(result.Success);
            Assert.Null(result.Data);
            Assert.Equal(["erro"], result.Errors);
        }
    }
}
