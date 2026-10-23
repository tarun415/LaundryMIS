using System.ComponentModel.DataAnnotations;

namespace LaudaryMis.ViewModels
{
    // Service Provider > Supervisor Logins: one row per hospital the vendor has an active
    // agreement with, and that hospital's Supervisor login (if created).
    public class SupervisorLoginRow
    {
        public int HospitalId { get; set; }
        public string HospitalName { get; set; } = string.Empty;
        public string? DistrictName { get; set; }
        public int? UserId { get; set; }
        public string? SupervisorName { get; set; }
        public string? Mobile { get; set; }
        public bool IsActive { get; set; }
        public bool HasLogin => UserId != null;
    }

    // Create / edit the Supervisor login of one hospital. The vendor sets the password;
    // on edit it may be left blank to keep the current one.
    public class SupervisorLoginVM
    {
        public int HospitalId { get; set; }

        // Shown on the form only (not trusted from the post)
        public string HospitalName { get; set; } = string.Empty;

        public bool IsNew { get; set; }

        [Required(ErrorMessage = "Enter the Supervisor's name.")]
        [StringLength(150, ErrorMessage = "The name can be at most 150 characters.")]
        public string FullName { get; set; } = string.Empty;

        // 10-digit mobile; the Supervisor signs in with it
        [Required(ErrorMessage = "Enter the Supervisor's mobile number.")]
        [StringLength(20)]
        public string Mobile { get; set; } = string.Empty;

        // Required for a new login (checked in the controller)
        [StringLength(100, MinimumLength = 8, ErrorMessage = "The password must be at least 8 characters.")]
        [RegularExpression(@"^(?=.*[A-Za-z])(?=.*\d).+$", ErrorMessage = "The password must contain at least one letter and one digit.")]
        [DataType(DataType.Password)]
        public string? Password { get; set; }

        [DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "The two passwords do not match.")]
        public string? ConfirmPassword { get; set; }
    }
}
