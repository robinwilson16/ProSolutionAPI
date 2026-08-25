namespace ProSolutionAPI2.Models
{
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; } = null!;
        // Stored as iterations.salt.hash (base64)
        public string PasswordHash { get; set; } = null!;
    }
}
