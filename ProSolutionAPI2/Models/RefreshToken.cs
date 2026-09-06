using System;

namespace ProSolutionAPI2.Models
{
    public class RefreshToken
    {
        public int Id { get; set; }
        public string Token { get; set; } = null!;
        public DateTime Expires { get; set; }
        public DateTime Created { get; set; }
        public bool Revoked { get; set; }
        public string UserId { get; set; } = null!;
        // Optionally link replacement token
        public string? ReplacedByToken { get; set; }
    }
}
