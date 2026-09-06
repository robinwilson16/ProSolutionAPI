using System;

namespace ProSolutionAPI2.Models
{
    public class AccessToken
    {
        public int Id { get; set; }
        public string Jti { get; set; } = null!;
        public DateTime Expires { get; set; }
        public DateTime Created { get; set; }
        public bool Revoked { get; set; }
        public string UserId { get; set; } = null!;
    }
}
