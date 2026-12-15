using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using StarChat.API.Data;
using StarChat.API.Services;
using StarChat.API.Services.Interfaces;
using StarChat.Blazor.Services;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Chat;
using StarChat.Core.Entities;
using StarChat.Data;

namespace StarChat.Tests.Services
{
    /// <summary>Enquetes: criação, voto validado no servidor, encerramento e evento em tempo real. SQLite em memória, storage simulado.</summary>
    public sealed class PollTests : IDisposable
    {
        private readonly SqliteConnection _connection = new("DataSource=:memory:");
        private readonly AppDBContext _context;
        private readonly API.Services.ChatService _chat;
        private readonly ConversationService _conversations;

        public PollTests()
        {
            _connection.Open();
            _context = new AppDBContext(new DbContextOptionsBuilder<AppDBContext>().UseSqlite(_connection).Options);
            _context.Database.EnsureCreated();
            _context.Users.AddRange(new ApplicationUser { Id = "u1", UserName = "ana", DisplayName = "Ana" },
                new ApplicationUser { Id = "u2", UserName = "bia", DisplayName = "Bia" },
                new ApplicationUser { Id = "u3", UserName = "caio", DisplayName = "Caio" });
            _context.SaveChanges();

            var storage = Substitute.For<IFileStorageService>();
            storage.GeneratePreSignedURL(Arg.Any<string>()).Returns(call => new PressignedURL { URL = "https://x/" + call.Arg<string>() });
            _chat = new API.Services.ChatService(_context, storage, NullLogger<API.Services.ChatService>.Instance);
            _conversations = new ConversationService(_context);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }

        private static CreatePollDTO Poll(bool multiple = false, DateTime? closesAt = null, params string[] options) => new()
        {
            Question = "Almoço?",
            Options = options.Length == 0 ? ["Pizza", "Sushi", "Salada"] : [.. options],
            AllowMultiple = multiple,
            ClosesAt = closesAt
        };

        private async Task<ChatMessageResponseDTO> Create(bool multiple = false, DateTime? closesAt = null, long conversationId = ConversationDTO.GeneralId) =>
            (await _chat.CreatePoll("u1", Poll(multiple, closesAt), default, conversationId)).Data!;

        [Fact]
        public async Task Criar_enquete_gera_mensagem_com_pergunta_e_opcoes_na_ordem()
        {
            var message = await Create();

            Assert.Equal("Almoço?", message.Text);
            Assert.Equal(["Pizza", "Sushi", "Salada"], message.Poll!.Options.Select(o => o.Text));
            Assert.All(message.Poll.Options, o => Assert.Empty(o.VoterIds));
            Assert.Equal("Almoço?", (await _chat.GetMessages(null, 10, default)).Single().Text);
            Assert.Equal(3, (await _chat.GetMessages(null, 10, default)).Single().Poll!.Options.Count);
        }

        [Theory]
        [InlineData("", new[] { "a", "b" })]
        [InlineData("Pergunta", new[] { "a" })]
        [InlineData("Pergunta", new[] { "a", "A" })]
        [InlineData("Pergunta", new[] { "a", " " })]
        public async Task Criar_enquete_invalida_e_recusado(string question, string[] options)
        {
            var result = await _chat.CreatePoll("u1", new CreatePollDTO { Question = question, Options = [.. options] }, default);
            Assert.False(result.Success);
            Assert.Empty(await _chat.GetMessages(null, 10, default));
        }

        [Fact]
        public async Task Criar_enquete_recusa_mais_de_dez_opcoes_e_encerramento_no_passado()
        {
            var many = await _chat.CreatePoll("u1", Poll(options: [.. Enumerable.Range(1, 11).Select(i => "o" + i)]), default);
            var past = await _chat.CreatePoll("u1", Poll(closesAt: DateTime.UtcNow.AddMinutes(-1)), default);
            Assert.False(many.Success);
            Assert.False(past.Success);
        }

        [Fact]
        public async Task Votar_troca_o_voto_na_escolha_unica_e_remove_com_lista_vazia()
        {
            var poll = (await Create()).Poll!;
            long pizza = poll.Options[0].Id, sushi = poll.Options[1].Id;
            long id = (await _chat.GetMessages(null, 1, default)).Single().Id;

            Assert.True((await _chat.VotePoll("u2", id, [pizza], default)).Success);
            var changed = (await _chat.VotePoll("u2", id, [sushi], default)).Data!.Poll;
            Assert.Empty(changed.Options[0].VoterIds);
            Assert.Equal(["u2"], changed.Options[1].VoterIds);

            var removed = (await _chat.VotePoll("u2", id, [], default)).Data!.Poll;
            Assert.All(removed.Options, o => Assert.Empty(o.VoterIds));
        }

        [Fact]
        public async Task Escolha_unica_recusa_duas_opcoes_e_multipla_aceita_sem_duplicar()
        {
            var single = await Create();
            long singleId = single.Id;
            var rejected = await _chat.VotePoll("u2", singleId, [single.Poll!.Options[0].Id, single.Poll.Options[1].Id], default);
            Assert.False(rejected.Success);

            var multiple = await Create(multiple: true);
            var ids = multiple.Poll!.Options.Select(o => o.Id).ToList();
            var voted = (await _chat.VotePoll("u2", multiple.Id, [ids[0], ids[0], ids[2]], default)).Data!.Poll;
            Assert.Equal(["u2"], voted.Options[0].VoterIds);
            Assert.Equal(["u2"], voted.Options[2].VoterIds);
            Assert.Equal(1, voted.TotalVoters);

            await _chat.VotePoll("u3", multiple.Id, [ids[0]], default);
            var both = (await _chat.GetMessages(null, 10, default)).Last().Poll!;
            Assert.Equal(2, both.Options[0].VoterIds.Count);
            Assert.Equal(2, both.TotalVoters);
        }

        [Fact]
        public async Task Votar_valida_opcao_enquete_e_conversa()
        {
            var first = await Create();
            var second = await Create();
            long room = (await _conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;

            // Opção de outra enquete, enquete inexistente e mensagem que não é da conversa informada.
            Assert.False((await _chat.VotePoll("u2", first.Id, [second.Poll!.Options[0].Id], default)).Success);
            Assert.Equal(API.Services.ChatService.PollNotFoundMessage, (await _chat.VotePoll("u2", 9999, [1], default)).Errors[0]);
            Assert.Equal(API.Services.ChatService.PollNotFoundMessage,
                (await _chat.VotePoll("u2", first.Id, [first.Poll!.Options[0].Id], default, room)).Errors[0]);
            Assert.All((await _chat.GetMessages(null, 10, default)).Select(m => m.Poll!), p => Assert.Equal(0, p.TotalVoters));
        }

        [Fact]
        public async Task Membro_da_sala_acessa_e_quem_nao_e_membro_nao()
        {
            long room = (await _conversations.CreateRoom("u1", new("Equipe", true, ["u2"]), default))!.Value;
            Assert.True(await _conversations.CanAccess(room, "u2", default));
            Assert.False(await _conversations.CanAccess(room, "u3", default));

            var message = await Create(conversationId: room);
            Assert.True((await _chat.VotePoll("u2", message.Id, [message.Poll!.Options[0].Id], default, room)).Success);
        }

        [Fact]
        public async Task Enquete_encerrada_pelo_autor_ou_pelo_prazo_nao_aceita_votos()
        {
            var message = await Create();
            long option = message.Poll!.Options[0].Id;

            var byOther = await _chat.ClosePoll("u2", message.Id, default);
            Assert.False(byOther.Success);
            Assert.Equal(API.Services.ChatService.PollForbiddenMessage, byOther.Errors[0]);

            var closed = (await _chat.ClosePoll("u1", message.Id, default)).Data!.Poll;
            Assert.NotNull(closed.ClosedAt);
            Assert.Equal(API.Services.ChatService.PollClosedMessage, (await _chat.VotePoll("u2", message.Id, [option], default)).Errors[0]);

            var timed = await Create(closesAt: DateTime.UtcNow.AddHours(1));
            await _context.ChatPolls.Where(p => p.MessageId == timed.Id).ExecuteUpdateAsync(s => s.SetProperty(p => p.ClosesAt, DateTime.UtcNow.AddSeconds(-1)));
            Assert.False((await _chat.VotePoll("u2", timed.Id, [timed.Poll!.Options[0].Id], default)).Success);
        }

        [Fact]
        public async Task Enquete_nao_pode_ser_editada_e_apagar_a_mensagem_apaga_votos()
        {
            var message = await Create();
            await _chat.VotePoll("u2", message.Id, [message.Poll!.Options[0].Id], default);

            Assert.Null(await _chat.EditMessage(message.Id, "u1", "Outra pergunta", default));

            await _chat.DeleteMessage((await _chat.GetMessageById(message.Id, default))!, default);
            Assert.Empty(_context.ChatPolls);
            Assert.Empty(_context.ChatPollOptions);
            Assert.Empty(_context.ChatPollVotes);
        }

        [Fact]
        public void Barramento_entrega_a_atualizacao_da_enquete_a_todos_os_assinantes()
        {
            var bus = new ChatEventBus(NullLogger<ChatEventBus>.Instance);
            var received = new List<PollUpdateDTO>();
            bus.PollUpdated += received.Add;
            bus.PollUpdated += _ => throw new InvalidOperationException("circuito encerrado");
            bus.PollUpdated += received.Add;

            var update = new PollUpdateDTO(7, ConversationDTO.GeneralId, new PollDTO { Question = "?" });
            bus.PublishPollUpdated(update);

            Assert.Equal([update, update], received);
        }

        [Fact]
        public async Task Voto_repetido_em_escolha_unica_mantem_um_unico_voto_do_usuario()
        {
            var message = await Create();
            var ids = message.Poll!.Options.Select(o => o.Id).ToList();

            Assert.True((await _chat.VotePoll("u2", message.Id, [ids[0]], default)).Success);
            Assert.True((await _chat.VotePoll("u2", message.Id, [ids[0]], default)).Success);
            Assert.True((await _chat.VotePoll("u2", message.Id, [ids[1]], default)).Success);

            Assert.Equal(1, await _context.ChatPollVotes.CountAsync(v => v.UserId == "u2"));
            Assert.Equal(ids[1], (await _context.ChatPollVotes.SingleAsync(v => v.UserId == "u2")).OptionId);
        }

        [Fact]
        public async Task Voto_com_mais_ids_que_o_maximo_de_opcoes_e_recusado()
        {
            var message = await Create(multiple: true);
            long[] many = [.. Enumerable.Repeat(message.Poll!.Options[0].Id, PollDTO.MaxOptions + 1)];

            var result = await _chat.VotePoll("u2", message.Id, many, default);

            Assert.False(result.Success);
            Assert.Empty(_context.ChatPollVotes);
        }

        [Fact]
        public async Task Voto_apos_encerrar_e_recusado()
        {
            var message = await Create();
            Assert.True((await _chat.ClosePoll("u1", message.Id, default)).Success);

            var result = await _chat.VotePoll("u2", message.Id, [message.Poll!.Options[0].Id], default);

            Assert.False(result.Success);
            Assert.Equal(API.Services.ChatService.PollClosedMessage, result.Errors[0]);
        }

        [Theory]
        [InlineData(DateTimeKind.Unspecified)]
        [InlineData(DateTimeKind.Local)]
        [InlineData(DateTimeKind.Utc)]
        public async Task Encerramento_futuro_e_normalizado_para_utc(DateTimeKind kind)
        {
            DateTime future = DateTime.SpecifyKind(DateTime.UtcNow.AddHours(2), kind);
            if (kind == DateTimeKind.Local) future = DateTime.UtcNow.AddHours(2).ToLocalTime();

            var result = await _chat.CreatePoll("u1", Poll(false, future), default);

            Assert.True(result.Success);
            // O SQLite não guarda o Kind: confere o instante, que só bate com o esperado se a normalização para UTC ocorreu.
            Assert.InRange((result.Data!.Poll!.ClosesAt!.Value - DateTime.UtcNow).TotalMinutes, 118, 122);
        }
    }
}
