namespace LaudaryMis.Services
{
    public class SmsSender
    {
        private readonly IWebHostEnvironment _env;
        private readonly ILogger<SmsSender> _log;

        public SmsSender(IWebHostEnvironment env, ILogger<SmsSender> log)
        {
            _env = env;
            _log = log;
        }

        public Task<bool> SendOtpAsync(string mobile, string otp)
        {
            // Testing only: the OTP is written to the console log
            if (_env.IsDevelopment())
            {
                _log.LogWarning("TEST OTP for {Mobile}: {Otp}", mobile, otp);
                return Task.FromResult(true);
            }

            // TODO: call your SMS gateway here (same logic as SMS.SMSSendOTP in the
            // reimbursement project), with the DLT template approved for Laundry MIS.
            _log.LogError("SMS gateway is not configured");
            return Task.FromResult(false);
        }
    }
}
