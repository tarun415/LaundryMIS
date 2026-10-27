using Dapper;
using LaudaryMis.Models;
using LaudaryMis.Repositories.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.Data.SqlClient;
using System.Data;
using static LaudaryMis.ViewModels.CommonVM;

namespace LaudaryMis.Repositories
{
    public class ReportRepository : IReportRepository
    {
        private readonly IConfiguration _config;
        private readonly IDbConnection _db;

        public ReportRepository(IConfiguration config, IDbConnection db)
        {
            _config = config;
            _db = db;
        }

        public async Task<List<DeliverySummaryVM>>
GetDeliverySummaryReport(int? hospitalId = null, int? providerId = null)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<DeliverySummaryVM>(
                    "sp_GetDeliverySummaryReport",
                    new { HospitalId = hospitalId, ProviderId = providerId },
                    commandType: CommandType.StoredProcedure);

            return result.ToList();
        }

        public async Task<List<DeliveryHistoryVM>>
        GetDeliveryHistory(int pickupId)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<DeliveryHistoryVM>(
                    "sp_GetDeliveryHistory",
                    new
                    {
                        PickupId = pickupId
                    },
                    commandType: CommandType.StoredProcedure);

            return result.ToList();
        }
        public async Task<List<WeeklyDeliveryReport>> WeeklyDeliveryReport(
     DateTime fromDate,
     DateTime toDate,
     int? hospitalId = null,
     int? providerId = null)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<WeeklyDeliveryReport>(
                    "sp_GetWeeklyReport",
                    new
                    {
                        FromDate = fromDate,
                        ToDate = toDate,
                        HospitalId = hospitalId,
                        ProviderId = providerId
                    },
                    commandType: CommandType.StoredProcedure);

            return result.ToList();
        }
        public async Task<List<MonthlyReportVM>>
GetMonthlyReport(
int year,
int month,
int? hospitalId = null,
int? providerId = null)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<MonthlyReportVM>(
                    "sp_GetMonthlyReport",
                    new
                    {
                        Year = year,
                        Month = month,
                        HospitalId = hospitalId,
                        ProviderId = providerId
                    },
                    commandType:
                    CommandType.StoredProcedure);

            return result.ToList();
        }
        public async Task<List<MonthlyPickupDetailVM>>
GetMonthlyPickupDetails(
int month,
int year,
int? hospitalId = null,
int? providerId = null)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<MonthlyPickupDetailVM>(
                    "sp_GetMonthlyPickupDetails",
                    new
                    {
                        Month = month,
                        Year = year,
                        HospitalId = hospitalId,
                        ProviderId = providerId
                    },
                    commandType:
                    CommandType.StoredProcedure);

            return result.ToList();
        }
        public async Task<List<PendingLinenReportVM>>
GetPendingLinenReport(int? hospitalId = null, int? providerId = null)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<PendingLinenReportVM>(
                    "sp_GetPendingLinenReport",
                    new { HospitalId = hospitalId, ProviderId = providerId },
                    commandType: CommandType.StoredProcedure);

            return result.ToList();
        }
        public async Task<DeliveryAgingSummaryVM>
  GetDeliveryAgingSummary(int? hospitalId = null, int? providerId = null)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            return await con.QueryFirstOrDefaultAsync<DeliveryAgingSummaryVM>(
                "sp_GetDeliveryAgingSummary",
                new { HospitalId = hospitalId, ProviderId = providerId },
                commandType: CommandType.StoredProcedure);
        }

        public async Task<List<DeliveryAgingReportVM>>
        GetDeliveryAgingReport(int? hospitalId = null, int? providerId = null)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<DeliveryAgingReportVM>(
                    "sp_GetDeliveryAgingReport",
                    new { HospitalId = hospitalId, ProviderId = providerId },
                    commandType: CommandType.StoredProcedure);

            return result.ToList();
        }

        public async Task<List<DeliveryAgingItemVM>>
        GetDeliveryAgingDetailItems(int pickupId)
        {
            using var con =
                new SqlConnection(
                    _config.GetConnectionString("DefaultConnection"));

            var result =
                await con.QueryAsync<DeliveryAgingItemVM>(
                    "sp_GetDeliveryAgingDetailItems",
                    new
                    {
                        PickupId = pickupId
                    },
                    commandType: CommandType.StoredProcedure);

            return result.ToList();
        }
    }
}