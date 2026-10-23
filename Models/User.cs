namespace LaudaryMis.Models
{
    public class User
    {
        public int UserId { get; set; }

        public string? Username { get; set; }

        public string PasswordHash { get; set; } = string.Empty;

        public string? FullName { get; set; }

        public string? RoleName { get; set; }

        public int? HospitalId { get; set; }

        public int? ProviderId { get; set; }

        public bool IsActive { get; set; }

        public int RoleId { get; set; }

        // True while the password is one the admin generated (CMS must change it at first sign-in)
        public bool MustChangePassword { get; set; }

        // Supervisor login (RoleId 5): its own mobile number and the vendor + hospital it works for
        public string? Mobile { get; set; }

        public int? SupervisorProviderId { get; set; }

        public int? SupervisorHospitalId { get; set; }

        // Filled by the Supervisor sign-in query only (shown in the top bar)
        public string? SupervisorHospitalName { get; set; }
    }
}