using System.Security.Claims;

namespace LaudaryMis.Helpers
{
    // Who is signed in and which hospital / vendor they belong to, read from the login claims.
    public static class UserScope
    {
        public static bool IsAdmin(this ClaimsPrincipal user) => user.IsInRole("Admin");

        // A Supervisor works for one vendor (ProviderId claim) on one hospital (HospitalId claim)
        public static bool IsSupervisor(this ClaimsPrincipal user) => user.IsInRole("Supervisor");

        public static int? HospitalId(this ClaimsPrincipal user) => ClaimId(user, "HospitalId");

        public static int? ProviderId(this ClaimsPrincipal user) => ClaimId(user, "ProviderId");

        // The one hospital a Supervisor may see; null for every other login. A Supervisor login
        // without the claim gets -1, which matches no hospital.
        public static int? SupervisorHospitalId(this ClaimsPrincipal user) =>
            user.IsSupervisor() ? user.HospitalId() ?? -1 : null;

        // Admin sees everything, a hospital only its own records, a vendor only the records of its own
        // contracts and a Supervisor only its vendor's records of its own hospital. Any other role, or a
        // login without the id claim, sees nothing.
        public static bool CanSee(this ClaimsPrincipal user, int hospitalId, int providerId)
        {
            if (user.IsAdmin()) return true;

            if (user.IsInRole("Hospital"))
                return hospitalId > 0 && user.HospitalId() == hospitalId;

            if (user.IsInRole("ServiceProvider"))
                return providerId > 0 && user.ProviderId() == providerId;

            if (user.IsSupervisor())
                return providerId > 0 && user.ProviderId() == providerId
                    && hospitalId > 0 && user.HospitalId() == hospitalId;

            return false;
        }

        private static int? ClaimId(ClaimsPrincipal user, string type) =>
            int.TryParse(user.FindFirst(type)?.Value, out var id) && id > 0 ? id : null;
    }
}
