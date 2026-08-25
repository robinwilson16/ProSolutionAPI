using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using ProSolutionAPI2.Data;
using ProSolutionAPI2.Models;
using ProSolutionAPI2.Utilities;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace ProSolutionAPI2.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class AuthenticateController : ControllerBase
    {
        private readonly IConfiguration _configuration;
        private readonly ApplicationDbContext _db;

        public AuthenticateController(IConfiguration configuration, ApplicationDbContext db)
        {
            _configuration = configuration;
            _db = db;
        }
        [AllowAnonymous]
        [HttpPost("Token")]
        public IActionResult Token([FromBody] LoginRequest req)
        {
            if (req is null || string.IsNullOrEmpty(req.Username) || string.IsNullOrEmpty(req.Password))
            {
                return Unauthorized();
            }

            var user = _db.Users.SingleOrDefault(u => u.Username == req.Username);
            if (user == null) return Unauthorized();

            if (!PasswordHasher.Verify(user.PasswordHash, req.Password)) return Unauthorized();

            var jwtSection = _configuration.GetSection("Jwt");
            var key = jwtSection["Key"];
            var issuer = jwtSection["Issuer"];
            var audience = jwtSection["Audience"];
            var expiresMinutes = int.TryParse(jwtSection["ExpiresMinutes"], out var m) ? m : 60;

            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, req.Username),
                new Claim(ClaimTypes.Name, req.Username),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };

            var keyBytes = Encoding.UTF8.GetBytes(key ?? string.Empty);
            var signingKey = new SymmetricSecurityKey(keyBytes);
            var creds = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.UtcNow.AddMinutes(expiresMinutes),
                signingCredentials: creds
            );

            var tokenString = new JwtSecurityTokenHandler().WriteToken(token);

            return Ok(new { access_token = tokenString, token_type = "Bearer", expires_in = expiresMinutes * 60 });
        }

        [Authorize]
        [HttpPost("Register")]
        public IActionResult Register([FromBody] RegisterRequest req)
        {
            if (req is null || string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            {
                return BadRequest(new { error = "username and password are required" });
            }

            // Prevent duplicate usernames
            if (_db.Users.Any(u => u.Username == req.Username))
            {
                return Conflict(new { error = "username already exists" });
            }

            var user = new User
            {
                Username = req.Username,
                PasswordHash = PasswordHasher.Hash(req.Password)
            };

            _db.Users.Add(user);
            _db.SaveChanges();

            return Ok(new { message = "user created" });
        }
    }

    public class LoginRequest
    {
        public string? Username { get; set; }
        public string? Password { get; set; }
    }

    public class RegisterRequest
    {
        public string? Username { get; set; }
        public string? Password { get; set; }
    }
}
