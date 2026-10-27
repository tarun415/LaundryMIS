using LaudaryMis.Models;
using LaudaryMis.ViewModels;

namespace LaudaryMis.Repositories.Interfaces
{
    public interface IReportRepository
    {      
        // hospitalId / providerId limit every report below to one hospital or one vendor (null = everything)
        Task<List<DeliverySummaryVM>> GetDeliverySummaryReport(int? hospitalId = null, int? providerId = null);

        Task<List<DeliveryHistoryVM>>
            GetDeliveryHistory(int pickupId);

        Task<List<WeeklyDeliveryReport>> WeeklyDeliveryReport(
    DateTime fromDate,
    DateTime toDate,
    int? hospitalId = null,
    int? providerId = null);

        Task<List<MonthlyReportVM>>
GetMonthlyReport(
int year,
int month,
int? hospitalId = null,
int? providerId = null);
        Task<List<MonthlyPickupDetailVM>>
GetMonthlyPickupDetails(
int month,
int year,
int? hospitalId = null,
int? providerId = null);

        Task<List<PendingLinenReportVM>>
GetPendingLinenReport(int? hospitalId = null, int? providerId = null);



        Task<DeliveryAgingSummaryVM>
          GetDeliveryAgingSummary(int? hospitalId = null, int? providerId = null);

        Task<List<DeliveryAgingReportVM>>
            GetDeliveryAgingReport(int? hospitalId = null, int? providerId = null);

        Task<List<DeliveryAgingItemVM>>
            GetDeliveryAgingDetailItems(int pickupId);
    }
}