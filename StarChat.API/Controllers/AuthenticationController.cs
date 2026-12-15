using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using StarChat.API.Services.Interfaces;
using StarChat.Core;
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
        private readonly IRefreshTokenService _refreshTokens;
        private readonly IPasswordResetService _passwordReset;
        private readonly IConfiguration _configuration;

        public AuthenticationController(
            IAuthenticateService authentication,
            IRefreshTokenService refreshTokens,
            IPasswordResetService passwordReset,
            IConfiguration configuration)
        {
            _authentication = authentication ?? throw new ArgumentNullException(nameof(authentication));
            _refreshTokens = refreshTokens;
            _passwordReset = passwordReset;
            _configuration = configuration;
        }
        [HttpPost]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> Login([FromBody] LoginDTO dto)
        {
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
            var token = GenerateToken(user, await _authentication.GetRoles(user));
            IssuedRefreshToken refresh = await _refreshTokens.Issue(user.Id, user.SessionVersion);
            token.RefreshToken = refresh.Token;
            token.RefreshTokenExpiration = refresh.ExpiresAt;

            return Ok(new APIResponse<UserToken> {
                Message = "Login realizado com sucesso",
                Data = token
            });
        }

        [HttpPost("register")]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> CreateUser([FromBody] RegisterDTO dto)
        {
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

            var result = await _authentication.RegisterUser(userName, dto.Password, dto.DisplayName);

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

        /// <summary>
        /// Troca um refresh token por um JWT novo e um refresh token sucessor (rotação). Não exige JWT válido: é justamente
        /// o caminho para quem está com o JWT expirado. Corpo inválido responde 401 (sessão inexistente), não o 400 padrão.
        /// </summary>
        [HttpPost("refresh")]
        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [InvalidModelStateStatus(StatusCodes.Status401Unauthorized)]
        public async Task<IActionResult> Refresh([FromBody] RefreshTokenDTO dto)
        {
            var rotated = await _refreshTokens.Rotate(dto.RefreshToken);
            if (!rotated.Success)
                return Unauthorized(new APIResponse<List<string>> { Message = "Sessão expirada", Data = rotated.Errors.ToList() });

            string id = rotated.Data!.UserId;

            // Papéis e nome são relidos do banco: uma mudança de perfil ou de nome vale na próxima renovação e usuário removido ou banido perde o acesso.
            IList<string>? roles = await _authentication.GetRoles(id);
            ApplicationUser? user = roles == null ? null : await _authentication.GetUser(id);
            if (roles == null || user == null)
            {
                await _refreshTokens.RevokeAll(id);
                return Unauthorized();
            }

            if (user.SessionVersion != rotated.Data.SessionVersion)
                return Unauthorized();

            UserToken token = GenerateToken(user, roles);
            token.RefreshToken = rotated.Data.Token;
            token.RefreshTokenExpiration = rotated.Data.ExpiresAt;

            return Ok(new APIResponse<UserToken> { Message = "Token renovado", Data = token });
        }

        /// <summary>Encerra a sessão revogando o refresh token. Sempre responde 204, mesmo para token desconhecido ou corpo inválido.</summary>
        [HttpPost("logout")]
        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        [InvalidModelStateStatus(StatusCodes.Status204NoContent)]
        public async Task<IActionResult> Logout([FromBody] RefreshTokenDTO dto)
        {
            await _refreshTokens.Revoke(dto.RefreshToken);
            return NoContent();
        }

        /// <summary>Dados atuais do usuário autenticado, lidos do banco (o nome no token pode estar desatualizado).</summary>
        [HttpGet("me")]
        [Authorize]
        public async Task<IActionResult> Me([FromServices] IAvatarService avatars)
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);
            ApplicationUser? user = string.IsNullOrEmpty(id) ? null : await _authentication.GetUser(id);
            if (user == null)
                return Unauthorized();

            return Ok(new APIResponse<UserDTO> { Message = "Sucesso", Data = new UserDTO { Id = user.Id, UserName = user.UserName!, DisplayName = user.DisplayName, Avatar = avatars.ToURL(user.AvatarKey), Status = user.Status, StatusText = user.StatusText } });
        }

        /// <summary>Troca o nome de usuário (login) e o nome de exibição do usuário autenticado e devolve um token novo já com os nomes atualizados.</summary>
        [HttpPut("profile")]
        [Authorize]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> UpdateProfile([FromBody] UpdateUserDTO dto)
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(id))
                return Unauthorized();

            var result = await _authentication.UpdateProfile(id, dto.UserName, dto.DisplayName);
            if (!result.Success)
                return BadRequest(new APIResponse<List<string>> { Message = "Erro ao alterar o perfil", Data = result.Errors.ToList() });

            ApplicationUser user = result.Data!;
            if (user.SessionVersion != AppClaims.ParseSessionVersion(User.FindFirstValue(AppClaims.SessionVersion)))
                return Unauthorized();

            return Ok(new APIResponse<UserToken> { Message = "Perfil alterado com sucesso", Data = GenerateToken(user, await _authentication.GetRoles(user)) });
        }

        /// <summary>Conclui a redefinição de senha usando um link de uso único gerado pelo administrador principal.</summary>
        [HttpPost("reset-password")]
        [AllowAnonymous]
        [EnableRateLimiting("auth")]
        public async Task<IActionResult> ResetPassword([FromBody] CompletePasswordResetDTO dto, CancellationToken cancellationToken)
        {
            if (dto.NewPassword != dto.ConfirmPassword)
            {
                return BadRequest(new APIResponse<List<string>>
                {
                    Message = "Erro de validação",
                    Data = ["As senhas não conferem."]
                });
            }

            var result = await _passwordReset.CompleteResetAsync(dto.UserName, dto.Token, dto.NewPassword, cancellationToken);
            if (!result.Success)
            {
                return BadRequest(new APIResponse<List<string>>
                {
                    Message = "Não foi possível redefinir a senha",
                    Data = result.Errors.ToList()
                });
            }

            return Ok(new APIResponse<object> { Message = "Senha redefinida com sucesso." });
        }

        /// <summary>Papéis atuais do usuário autenticado (lidos do banco), para a interface refletir mudanças de perfil na hora.</summary>
        [HttpGet("roles")]
        [Authorize]
        public IActionResult GetRoles()
        {
            List<string> roles = User.FindAll(ClaimTypes.Role).Select(c => c.Value).ToList();
            return Ok(new APIResponse<List<string>> { Message = "Sucesso", Data = roles });
        }

        private UserToken GenerateToken(ApplicationUser user, IEnumerable<string> roles)
        {
            List<Claim> claims =
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName!),
                new Claim(AppClaims.DisplayName, user.DisplayName),
                new Claim(AppClaims.SessionVersion, user.SessionVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                .. roles.Select(role => new Claim(ClaimTypes.Role, role)),
            ];

            string? jwtSecretKey = _configuration["Jwt:SecretKey"];
            if (string.IsNullOrWhiteSpace(jwtSecretKey))
                throw new InvalidOperationException("Configuração 'Jwt:SecretKey' não foi definida ou está vazia");

            SymmetricSecurityKey privateKey = new(Encoding.UTF8.GetBytes(jwtSecretKey));
            SigningCredentials credentials = new(privateKey, SecurityAlgorithms.HmacSha256);
            int expirationMinutes = _configuration.GetValue("Jwt:ExpirationMinutes", 15);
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
