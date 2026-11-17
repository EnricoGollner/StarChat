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

            var result = await _authentication.Authenticate(dto.UserName, dto.Password);
            if (!result.Success)
            {
                return Unauthorized(new APIResponse<List<string>>
                {
                    Message = "Usuário ou senha inválidos",
                    Data = result.Errors.ToList()
                });
            }

            var user = result.Data!;
            var token = GenerateToken(user.Id, user.UserName!);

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

            var result = await _authentication.RegisterUser(dto.UserName, dto.Password);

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
        public IActionResult Refresh()
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);
            string? userName = User.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(userName))
                return Unauthorized();

            return Ok(new APIResponse<UserToken> { Message = "Token renovado", Data = GenerateToken(id, userName) });
        }

        private UserToken GenerateToken(string userId, string userName)
        {
            Claim[] claims =
            [
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Name, userName),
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
