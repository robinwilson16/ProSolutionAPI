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
using System.Linq;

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
        [HttpPost("Login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest req)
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

            var jti = Guid.NewGuid().ToString();
            var claims = new List<Claim>
            {
                // Identity expects the NameIdentifier (user id) claim to locate the user from the principal
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                // keep subject as user id as well
                new Claim(JwtRegisteredClaimNames.Sub, user.Id),
                // include the username for convenience
                new Claim(ClaimTypes.Name, req.Username),
                new Claim(JwtRegisteredClaimNames.Jti, jti)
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

            // Persist issued access token record
            var access = new AccessToken
            {
                Jti = jti,
                Expires = DateTime.UtcNow.AddMinutes(expiresMinutes),
                Created = DateTime.UtcNow,
                UserId = user.Id,
                Revoked = false
            };
            _db.AccessTokens.Add(access);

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
        [HttpPost("RefreshLogin")]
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

            var jti = Guid.NewGuid().ToString();
            var claims = new List<Claim>
            {
                // Use user id for NameIdentifier and subject so UserManager.GetUserAsync(User) can find the user
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(JwtRegisteredClaimNames.Sub, user.Id),
                new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
                new Claim(JwtRegisteredClaimNames.Jti, jti)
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

            // Persist issued access token record for refreshed token
            var access = new AccessToken
            {
                Jti = jti,
                Expires = DateTime.UtcNow.AddMinutes(expiresMinutes),
                Created = DateTime.UtcNow,
                UserId = user.Id,
                Revoked = false
            };
            _db.AccessTokens.Add(access);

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
                refresh_expires = (int)TimeSpan.FromDays(refreshDays).TotalSeconds,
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

        // User self-service: list your own access tokens (metadata only)
        [Authorize]
        [HttpGet("AccessTokens")]
        public async Task<IActionResult> ListMyAccessTokens()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var tokens = await _db.AccessTokens
                .Where(t => t.UserId == user.Id)
                .OrderByDescending(t => t.Created)
                .Select(t => new {
                    t.Id,
                    t.Jti,
                    t.Created,
                    t.Expires,
                    t.Revoked
                })
                .ToListAsync();

            return Ok(tokens);
        }

        // User self-service: list your own refresh tokens (metadata only)
        [Authorize]
        [HttpGet("RefreshTokens")]
        public async Task<IActionResult> ListMyRefreshTokens()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var tokens = await _db.RefreshTokens
                .Where(t => t.UserId == user.Id)
                .OrderByDescending(t => t.Created)
                .Select(t => new {
                    t.Id,
                    t.Created,
                    t.Expires,
                    t.Revoked,
                    t.ReplacedByToken
                })
                .ToListAsync();

            return Ok(tokens);
        }

        // User self-service: revoke all tokens (refresh + access) for current user (logout everywhere)
        [Authorize]
        [HttpPost("Tokens/RevokeAll")]
        public async Task<IActionResult> RevokeAllMyTokens()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var refreshTokens = await _db.RefreshTokens.Where(t => t.UserId == user.Id && !t.Revoked).ToListAsync();
            var accessTokens = await _db.AccessTokens.Where(t => t.UserId == user.Id && !t.Revoked).ToListAsync();

            if (!refreshTokens.Any() && !accessTokens.Any()) return Ok(new { revokedRefresh = 0, revokedAccess = 0 });

            foreach (var rt in refreshTokens) rt.Revoked = true;
            foreach (var at in accessTokens) at.Revoked = true;

            await _db.SaveChangesAsync();
            return Ok(new { revokedRefresh = refreshTokens.Count, revokedAccess = accessTokens.Count });
        }

        // User self-service: revoke one of your access tokens by jti or id
        [Authorize]
        [HttpPost("AccessTokens/Revoke")]
        public async Task<IActionResult> RevokeMyAccessToken([FromBody] RevokeAccessRequest req)
        {
            if (req == null) return BadRequest(new { error = "request required" });
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            AccessToken? token = null;
            if (req.TokenId.HasValue)
            {
                token = await _db.AccessTokens.SingleOrDefaultAsync(t => t.Id == req.TokenId.Value && t.UserId == user.Id);
            }
            else if (!string.IsNullOrWhiteSpace(req.Jti))
            {
                token = await _db.AccessTokens.SingleOrDefaultAsync(t => t.Jti == req.Jti && t.UserId == user.Id);
            }
            else
            {
                return BadRequest(new { error = "TokenId or Jti required" });
            }

            if (token == null) return NotFound(new { error = "access token not found" });
            token.Revoked = true;
            await _db.SaveChangesAsync();
            return Ok(new { message = "revoked" });
        }

        // User self-service: revoke all access tokens for current user (logout everywhere)
        [Authorize]
        [HttpPost("AccessTokens/RevokeAll")]
        public async Task<IActionResult> RevokeAllMyAccessTokens()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var tokens = await _db.AccessTokens.Where(t => t.UserId == user.Id && !t.Revoked).ToListAsync();
            if (!tokens.Any()) return Ok(new { revoked = 0 });

            foreach (var t in tokens)
            {
                t.Revoked = true;
            }

            await _db.SaveChangesAsync();
            return Ok(new { revoked = tokens.Count });
        }

        // User self-service: revoke one of your refresh tokens by token value or id
        [Authorize]
        [HttpPost("RefreshTokens/Revoke")]
        public async Task<IActionResult> RevokeMyRefreshToken([FromBody] RevokeRefreshRequest req)
        {
            if (req == null) return BadRequest(new { error = "request required" });
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            RefreshToken? token = null;
            if (req.TokenId.HasValue)
            {
                token = await _db.RefreshTokens.SingleOrDefaultAsync(t => t.Id == req.TokenId.Value && t.UserId == user.Id);
            }
            else if (!string.IsNullOrWhiteSpace(req.RefreshToken))
            {
                token = await _db.RefreshTokens.SingleOrDefaultAsync(t => t.Token == req.RefreshToken && t.UserId == user.Id);
            }
            else
            {
                return BadRequest(new { error = "TokenId or RefreshToken required" });
            }

            if (token == null) return NotFound(new { error = "refresh token not found" });
            token.Revoked = true;
            await _db.SaveChangesAsync();
            return Ok(new { message = "revoked" });
        }

        // User self-service: revoke all refresh tokens for current user (logout everywhere)
        [Authorize]
        [HttpPost("RefreshTokens/RevokeAll")]
        public async Task<IActionResult> RevokeAllMyRefreshTokens()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Unauthorized();

            var tokens = await _db.RefreshTokens.Where(t => t.UserId == user.Id && !t.Revoked).ToListAsync();
            if (!tokens.Any()) return Ok(new { revoked = 0 });

            foreach (var t in tokens)
            {
                t.Revoked = true;
            }

            await _db.SaveChangesAsync();
            return Ok(new { revoked = tokens.Count });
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

        // Admin: revoke all tokens (refresh + access) for a given user
        [Authorize(Roles = "Admin")]
        [HttpPost("Admin/Tokens/RevokeAll")]
        public async Task<IActionResult> AdminRevokeAllTokens([FromBody] AdminRevokeAllRequest req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Username)) return BadRequest(new { error = "username required" });

            var user = await _userManager.FindByNameAsync(req.Username);
            if (user == null) return NotFound(new { error = "user not found" });

            var refreshTokens = await _db.RefreshTokens.Where(t => t.UserId == user.Id && !t.Revoked).ToListAsync();
            var accessTokens = await _db.AccessTokens.Where(t => t.UserId == user.Id && !t.Revoked).ToListAsync();

            foreach (var rt in refreshTokens) rt.Revoked = true;
            foreach (var at in accessTokens) at.Revoked = true;

            await _db.SaveChangesAsync();

            return Ok(new { revokedRefresh = refreshTokens.Count, revokedAccess = accessTokens.Count });
        }

        // Admin: list access tokens for any user
        [Authorize(Roles = "Admin")]
        [HttpGet("Admin/AccessTokens/{username}")]
        public async Task<IActionResult> AdminListAccessTokens(string username)
        {
            if (string.IsNullOrWhiteSpace(username)) return BadRequest();
            var user = await _userManager.FindByNameAsync(username);
            if (user == null) return NotFound(new { error = "user not found" });

            var tokens = await _db.AccessTokens
                .Where(t => t.UserId == user.Id)
                .OrderByDescending(t => t.Created)
                .Select(t => new {
                    t.Id,
                    t.Jti,
                    t.Created,
                    t.Expires,
                    t.Revoked
                })
                .ToListAsync();

            return Ok(tokens);
        }

        // Admin: list refresh tokens for any user
        [Authorize(Roles = "Admin")]
        [HttpGet("Admin/RefreshTokens/{username}")]
        public async Task<IActionResult> AdminListRefreshTokens(string username)
        {
            if (string.IsNullOrWhiteSpace(username)) return BadRequest();
            var user = await _userManager.FindByNameAsync(username);
            if (user == null) return NotFound(new { error = "user not found" });

            var tokens = await _db.RefreshTokens
                .Where(t => t.UserId == user.Id)
                .OrderByDescending(t => t.Created)
                .Select(t => new {
                    t.Id,
                    t.Token,
                    t.Created,
                    t.Expires,
                    t.Revoked,
                    t.ReplacedByToken
                })
                .ToListAsync();

            return Ok(tokens);
        }

        // Admin: revoke a access token for any user by id or jti
        [Authorize(Roles = "Admin")]
        [HttpPost("Admin/AccessTokens/Revoke")]
        public async Task<IActionResult> AdminRevokeAccessToken([FromBody] AdminRevokeAccessRequest req)
        {
            if (req == null) return BadRequest(new { error = "request required" });

            AccessToken? token = null;
            if (req.TokenId.HasValue)
            {
                token = await _db.AccessTokens.SingleOrDefaultAsync(t => t.Id == req.TokenId.Value);
            }
            else if (!string.IsNullOrWhiteSpace(req.Jti))
            {
                token = await _db.AccessTokens.SingleOrDefaultAsync(t => t.Jti == req.Jti);
            }
            else
            {
                return BadRequest(new { error = "TokenId or Jti required" });
            }

            if (token == null) return NotFound(new { error = "access token not found" });
            token.Revoked = true;
            await _db.SaveChangesAsync();
            return Ok(new { message = "revoked" });
        }

        // Admin: revoke a refresh token for any user by id or token value
        [Authorize(Roles = "Admin")]
        [HttpPost("Admin/RefreshTokens/Revoke")]
        public async Task<IActionResult> AdminRevokeRefreshToken([FromBody] AdminRevokeRefreshRequest req)
        {
            if (req == null) return BadRequest(new { error = "request required" });

            RefreshToken? token = null;
            if (req.TokenId.HasValue)
            {
                token = await _db.RefreshTokens.SingleOrDefaultAsync(t => t.Id == req.TokenId.Value);
            }
            else if (!string.IsNullOrWhiteSpace(req.RefreshToken))
            {
                token = await _db.RefreshTokens.SingleOrDefaultAsync(t => t.Token == req.RefreshToken);
            }
            else
            {
                return BadRequest(new { error = "TokenId or RefreshToken required" });
            }

            if (token == null) return NotFound(new { error = "refresh token not found" });
            token.Revoked = true;
            await _db.SaveChangesAsync();
            return Ok(new { message = "revoked" });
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

    public class RevokeRefreshRequest
    {
        public int? TokenId { get; set; }
        public string? RefreshToken { get; set; }
    }

    public class AdminRevokeRefreshRequest
    {
        public int? TokenId { get; set; }
        public string? RefreshToken { get; set; }
    }

    public class RevokeAccessRequest
    {
        public int? TokenId { get; set; }
        public string? Jti { get; set; }
        public string? AccessToken { get; set; }
    }

    public class AdminRevokeAccessRequest
    {
        public int? TokenId { get; set; }
        public string? Jti { get; set; }
        public string? AccessToken { get; set; }
    }

    public class AdminRevokeAllRequest
    {
        public string? Username { get; set; }
    }
}
