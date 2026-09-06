using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using ProSolutionAPI2.Data;
using ProSolutionAPI2.Models;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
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
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ApplicationDbContext _db;

        public AuthenticateController(IConfiguration configuration, UserManager<IdentityUser> userManager, RoleManager<IdentityRole> roleManager, ApplicationDbContext db)
        {
            _configuration = configuration;
            _userManager = userManager;
            _roleManager = roleManager;
            _db = db;
        }
        [AllowAnonymous]
        [HttpPost("Token")]
        public async Task<IActionResult> Token([FromBody] LoginRequest req)
        {
            if (req is null || string.IsNullOrEmpty(req.Username) || string.IsNullOrEmpty(req.Password))
            {
                return Unauthorized();
            }

            var user = await _userManager.FindByNameAsync(req.Username);
            if (user == null) return Unauthorized();

            if (!await _userManager.CheckPasswordAsync(user, req.Password)) return Unauthorized();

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

            // Include role claims
            var roles = await _userManager.GetRolesAsync(user);
            foreach (var role in roles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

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

            // Create refresh token and persist
            var refreshDays = int.TryParse(_configuration.GetSection("Jwt")["RefreshExpiresDays"], out var rd) ? rd : 7;
            var refreshTokenValue = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            var refresh = new RefreshToken
            {
                Token = refreshTokenValue,
                Expires = DateTime.UtcNow.AddDays(refreshDays),
                Created = DateTime.UtcNow,
                UserId = user.Id,
                Revoked = false
            };
            _db.RefreshTokens.Add(refresh);
            await _db.SaveChangesAsync();

            return Ok(new
            {
                access_token = tokenString,
                token_type = "Bearer",
                expires_in = expiresMinutes * 60,
                refresh_token = refreshTokenValue,
                refresh_expires = (int)TimeSpan.FromDays(refreshDays).TotalSeconds
            });
        }

        [AllowAnonymous]
        [HttpPost("Refresh")]
        public async Task<IActionResult> Refresh([FromBody] RefreshRequest req)
        {
            if (req is null || string.IsNullOrWhiteSpace(req.RefreshToken)) return BadRequest(new { error = "refreshToken required" });

            var stored = await _db.RefreshTokens.SingleOrDefaultAsync(r => r.Token == req.RefreshToken);
            if (stored == null) return Unauthorized(new { error = "invalid refresh token" });
            if (stored.Revoked) return Unauthorized(new { error = "refresh token revoked" });
            if (stored.Expires < DateTime.UtcNow) return Unauthorized(new { error = "refresh token expired" });

            var user = await _userManager.FindByIdAsync(stored.UserId);
            if (user == null) return Unauthorized();

            // Build new JWT
            var jwtSection = _configuration.GetSection("Jwt");
            var key = jwtSection["Key"];
            var issuer = jwtSection["Issuer"];
            var audience = jwtSection["Audience"];
            var expiresMinutes = int.TryParse(jwtSection["ExpiresMinutes"], out var m) ? m : 60;

            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.UserName ?? string.Empty),
                new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
            };
            var roles = await _userManager.GetRolesAsync(user);
            foreach (var role in roles) claims.Add(new Claim(ClaimTypes.Role, role));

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

            // Revoke old refresh token and issue new one
            stored.Revoked = true;
            var refreshDays = int.TryParse(_configuration.GetSection("Jwt")["RefreshExpiresDays"], out var rd2) ? rd2 : 7;
            var newRefreshTokenValue = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
            stored.ReplacedByToken = newRefreshTokenValue;
            var newRefresh = new RefreshToken
            {
                Token = newRefreshTokenValue,
                Expires = DateTime.UtcNow.AddDays(refreshDays),
                Created = DateTime.UtcNow,
                UserId = user.Id,
                Revoked = false
            };
            _db.RefreshTokens.Add(newRefresh);
            await _db.SaveChangesAsync();

            return Ok(new
            {
                access_token = tokenString,
                token_type = "Bearer",
                expires_in = expiresMinutes * 60,
                refresh_token = newRefreshTokenValue,
                refresh_expires = (int)TimeSpan.FromDays(refreshDays).TotalSeconds
            });
        }

        [Authorize]
        [HttpPost("ChangePassword")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest req)
        {
            if (req is null || string.IsNullOrWhiteSpace(req.CurrentPassword) || string.IsNullOrWhiteSpace(req.NewPassword))
            {
                return BadRequest(new { error = "currentPassword and newPassword are required" });
            }

            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var result = await _userManager.ChangePasswordAsync(user, req.CurrentPassword, req.NewPassword);
            if (!result.Succeeded)
            {
                return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
            }

            return Ok(new { message = "password changed" });
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("Admin/Register")]
        public async Task<IActionResult> Register([FromBody] RegisterRequest req)
        {
            if (req is null || string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
            {
                return BadRequest(new { error = "username and password are required" });
            }
            // Prevent duplicate usernames
            if (await _userManager.FindByNameAsync(req.Username) != null)
            {
                return Conflict(new { error = "username already exists" });
            }

            var user = new IdentityUser { UserName = req.Username };
            var result = await _userManager.CreateAsync(user, req.Password);
            if (!result.Succeeded)
            {
                return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
            }

            // Ensure default role exists and assign
            var defaultRole = "User";
            if (!await _roleManager.RoleExistsAsync(defaultRole))
            {
                await _roleManager.CreateAsync(new IdentityRole(defaultRole));
            }
            await _userManager.AddToRoleAsync(user, defaultRole);

            return Ok(new { message = "user created" });
        }

        // Admin-only: reset another user's password without knowing their current password
        [Authorize(Roles = "Admin")]
        [HttpPost("Admin/ResetPassword")]
        public async Task<IActionResult> AdminResetPassword([FromBody] AdminResetPasswordRequest req)
        {
            if (req is null || string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.NewPassword))
            {
                return BadRequest(new { error = "username and newPassword are required" });
            }

            var user = await _userManager.FindByNameAsync(req.Username);
            if (user == null) return NotFound(new { error = "user not found" });

            // Generate a password reset token and immediately use it to set the new password
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, token, req.NewPassword);
            if (!result.Succeeded)
            {
                return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
            }

            return Ok(new { message = "password reset" });
        }

        [Authorize(Roles = "Admin")]
        [HttpPost("Admin/ChangeRoles")]
        public async Task<IActionResult> ChangeRoles([FromBody] ChangeRolesRequest req)
        {
            if (req is null || string.IsNullOrWhiteSpace(req.Username) || req.Roles == null)
            {
                return BadRequest(new { error = "username and roles are required" });
            }

            var user = await _userManager.FindByNameAsync(req.Username);
            if (user == null) return NotFound(new { error = "user not found" });

            // Ensure each requested role exists
            foreach (var role in req.Roles.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!await _roleManager.RoleExistsAsync(role))
                {
                    await _roleManager.CreateAsync(new IdentityRole(role));
                }
            }

            var currentRoles = await _userManager.GetRolesAsync(user);
            var toAdd = req.Roles.Except(currentRoles, StringComparer.OrdinalIgnoreCase).ToList();
            var toRemove = currentRoles.Except(req.Roles, StringComparer.OrdinalIgnoreCase).ToList();

            var addResult = IdentityResult.Success;
            var removeResult = IdentityResult.Success;

            if (toAdd.Any()) addResult = await _userManager.AddToRolesAsync(user, toAdd);
            if (!removeResult.Succeeded && toAdd.Any())
            {
                // no-op
            }
            if (toRemove.Any()) removeResult = await _userManager.RemoveFromRolesAsync(user, toRemove);

            var errors = new List<string>();
            if (!addResult.Succeeded) errors.AddRange(addResult.Errors.Select(e => e.Description));
            if (!removeResult.Succeeded) errors.AddRange(removeResult.Errors.Select(e => e.Description));

            if (errors.Any()) return BadRequest(new { errors });

            return Ok(new { added = toAdd, removed = toRemove });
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

    public class ChangePasswordRequest
    {
        public string? CurrentPassword { get; set; }
        public string? NewPassword { get; set; }
    }

    public class AdminResetPasswordRequest
    {
        public string? Username { get; set; }
        public string? NewPassword { get; set; }
    }

    public class ChangeRolesRequest
    {
        public string? Username { get; set; }
        public string[]? Roles { get; set; }
    }

    public class RefreshRequest
    {
        public string? RefreshToken { get; set; }
    }
}
