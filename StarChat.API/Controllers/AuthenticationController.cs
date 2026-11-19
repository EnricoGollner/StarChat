using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using StarChat.API.Services.Interfaces;
using StarChat.Core.Data.DTOs;
using StarChat.Core.Data.DTOs.Authentication;
using StarChat.Data;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace StarChat.API.Controllers
{
    [Route("api/v1/auth")]
    [ApiController]
    public class AuthenticationController : ControllerBase
    {
        private readonly IAuthenticateService _authentication;
        private readonly IConfiguration _configuration;

        public AuthenticationController(IAuthenticateService authentication, IConfiguration configuration)
        {
            _authentication = authentication ?? throw new ArgumentNullException(nameof(authentication));
            _configuration = configuration;
        }
        [HttpPost]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Login([FromBody] LoginDTO dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return BadRequest(new APIResponse<List<string>>
                {
                    Message = "Dados inválidos",
                    Data = errors
                });
            }

            var result = await _authentication.Authenticate(UserNameRules.Normalize(dto.UserName), dto.Password);
            if (!result.Success)
            {
                return Unauthorized(new APIResponse<List<string>>
                {
                    Message = "Usuário ou senha inválidos",
                    Data = result.Errors.ToList()
                });
            }

            var user = result.Data!;
            var token = GenerateToken(user.Id, user.UserName!, await _authentication.GetRoles(user));

            return Ok(new APIResponse<UserToken> {
                Message = "Login realizado com sucesso",
                Data = token
            });
        }

        [HttpPost("register")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> CreateUser([FromBody] RegisterDTO dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return BadRequest(new APIResponse<List<string>>
                {
                    Message = "Dados inválidos",
                    Data = errors
                });
            }

            if (dto.Password != dto.ConfirmPassword)
            {
                return BadRequest(new APIResponse<List<string>> {
                    Message = "Erro de validação",
                    Data = ["As senhas não conferem"]
                });
            }

            string userName = UserNameRules.Normalize(dto.UserName);
            if (userName.Length == 0)
                return BadRequest(new APIResponse<List<string>> { Message = "Erro de validação", Data = ["O nome de usuário é obrigatório"] });

            var result = await _authentication.RegisterUser(userName, dto.Password);

            if (result.Success)
            {
                return StatusCode(
                    StatusCodes.Status201Created,
                    new APIResponse<object>
                    {
                        Message = "Usuário criado com sucesso"
                    }
                );
            }

            return BadRequest(new APIResponse<List<string>> {
                Message = "Erro ao criar usuário",
                Data = result.Errors.ToList()
            });
        }

        /// <summary>Renova o token enquanto o atual ainda e valido (sessao deslizante).</summary>
        [HttpPost("refresh")]
        [Authorize]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Refresh()
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(id))
                return Unauthorized();

            // Papéis e nome são relidos do banco: uma mudança de perfil ou de nome vale na próxima renovação e usuário removido ou banido perde o acesso.
            IList<string>? roles = await _authentication.GetRoles(id);
            ApplicationUser? user = roles == null ? null : await _authentication.GetUser(id);
            if (roles == null || user == null)
                return Unauthorized();

            return Ok(new APIResponse<UserToken> { Message = "Token renovado", Data = GenerateToken(id, user.UserName!, roles) });
        }

        /// <summary>Dados atuais do usuário autenticado, lidos do banco (o nome no token pode estar desatualizado).</summary>
        [HttpGet("me")]
        [Authorize]
        public async Task<IActionResult> Me()
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);
            ApplicationUser? user = string.IsNullOrEmpty(id) ? null : await _authentication.GetUser(id);
            if (user == null)
                return Unauthorized();

            return Ok(new APIResponse<UserDTO> { Message = "Sucesso", Data = new UserDTO { Id = user.Id, UserName = user.UserName! } });
        }

        /// <summary>Troca o nome do usuário autenticado e devolve um token novo já com o nome atualizado.</summary>
        [HttpPut("username")]
        [Authorize]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ChangeUserName([FromBody] ChangeUserNameDTO dto)
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(id))
                return Unauthorized();

            string userName = UserNameRules.Normalize(dto.UserName);
            if (!ModelState.IsValid || userName.Length == 0)
            {
                List<string> errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                return BadRequest(new APIResponse<List<string>> { Message = "Dados inválidos", Data = errors.Count > 0 ? errors : ["O nome de usuário é obrigatório"] });
            }

            var result = await _authentication.ChangeUserName(id, userName);
            if (!result.Success)
                return BadRequest(new APIResponse<List<string>> { Message = "Erro ao alterar o nome", Data = result.Errors.ToList() });

            ApplicationUser user = result.Data!;
            return Ok(new APIResponse<UserToken> { Message = "Nome alterado com sucesso", Data = GenerateToken(user.Id, user.UserName!, await _authentication.GetRoles(user)) });
        }

        /// <summary>Papéis atuais do usuário autenticado (lidos do banco), para a interface refletir mudanças de perfil na hora.</summary>
        [HttpGet("roles")]
        [Authorize]
        public IActionResult GetRoles()
        {
            List<string> roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
            return Ok(new APIResponse<List<string>> { Message = "Sucesso", Data = roles });
        }

        private UserToken GenerateToken(string userId, string userName, IEnumerable<string> roles)
        {
            List<Claim> claims =
            [
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, userName),
                .. roles.Select(role => new Claim(ClaimTypes.Role, role)),
            ];

            string? jwtSecretKey = _configuration["Jwt:SecretKey"];
            if (string.IsNullOrWhiteSpace(jwtSecretKey))
                throw new InvalidOperationException("Configuração 'Jwt:SecretKey' não foi definida ou está vazia");

            SymmetricSecurityKey privateKey = new(Encoding.UTF8.GetBytes(jwtSecretKey));
            SigningCredentials credentials = new(privateKey, SecurityAlgorithms.HmacSha256);
            int expirationMinutes = _configuration.GetValue("Jwt:ExpirationMinutes", 480);
            var expiration = DateTime.UtcNow.AddMinutes(expirationMinutes);

            JwtSecurityToken token = new(
                issuer: _configuration["Jwt:Issuer"],
                audience: _configuration["Jwt:Audience"],
                claims: claims,
                expires: expiration,
                signingCredentials: credentials);

            return new UserToken()
            {
                Token = new JwtSecurityTokenHandler().WriteToken(token),
                Expiration = expiration
            };
        }
    }
}
