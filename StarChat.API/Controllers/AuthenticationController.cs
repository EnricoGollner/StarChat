using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;
using StarChat.API.Data.DTOs;
using StarChat.API.Data.DTOs.Authentication;
using StarChat.API.Services.Interfaces;
using StarChat.API.Utils;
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
        public async Task<IActionResult> Login([FromBody] LoginDTO dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return BadRequest(ApiResponse<List<string>>.Fail(
                    status: StatusCodes.Status400BadRequest,
                    message: "Dados inválidos",
                    data: errors
                ));
            }

            var result = await _authentication.Authenticate(dto.UserName, dto.Password);
            if (!result.Success)
            {
                return Unauthorized(ApiResponse<List<string>>.Fail(
                    status: StatusCodes.Status401Unauthorized,
                    message: "Usuário ou senha inválidos",
                    data: result.Errors.ToList()
                ));
            }

            var user = result.Data!;
            var token = GenerateToken(user);

            return Ok(ApiResponse<UserToken>.Success(
                status: StatusCodes.Status200OK,
                message: "Login realizado com sucesso",
                data: token
            ));
        }

        [HttpPost("register")]
        public async Task<IActionResult> CreateUser([FromBody] RegisterDTO dto)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                return BadRequest(ApiResponse<List<string>>.Fail(
                    status: StatusCodes.Status400BadRequest,
                    message: "Dados inválidos",
                    data: errors
                ));
            }

            if (dto.Password != dto.ConfirmPassword)
            {
                return BadRequest(ApiResponse<List<string>>.Fail(
                    status: StatusCodes.Status400BadRequest,
                    message: "Erro de validação",
                    data: ["As senhas não conferem"]
                ));
            }

            var result = await _authentication.RegisterUser(dto.UserName, dto.Password);

            if (result.Success)
            {
                return StatusCode(
                    StatusCodes.Status201Created,
                    ApiResponse<object>.Success(
                        status: StatusCodes.Status201Created,
                        message: "Usuário criado com sucesso"
                    )
                );
            }

            return BadRequest(ApiResponse<List<string>>.Fail(
                status: StatusCodes.Status400BadRequest,
                message: "Erro ao criar usuário",
                data: result.Errors.ToList()
            ));
        }

        private UserToken GenerateToken(ApplicationUser user)
        {
            Claim[] claims =
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName!),
            ];

            string? jwtSecretKey = _configuration["Jwt:SecretKey"];
            if (string.IsNullOrWhiteSpace(jwtSecretKey))
                throw new InvalidOperationException("Configuração 'Jwt:SecretKey' não foi definida ou está vazia");

            SymmetricSecurityKey privateKey = new(Encoding.UTF8.GetBytes(jwtSecretKey));
            SigningCredentials credentials = new(privateKey, SecurityAlgorithms.HmacSha256);
            var expiration = DateTime.UtcNow.AddMinutes(10);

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
