using LaudaryMis.Models;
using LaudaryMis.ViewModels;

namespace LaudaryMis.Services.Interfaces
{
    public interface IDailyService
    {
        Task<int> SaveAsync(DailyEntryVM model);
        Task<List<DailyEntryListVM>> GetAllEntries(int? hospitalId = null, int? providerId = null);
        Task<List<DailyEntryItemsVM>> GetAllItems(int id, int? providerId = null);
        Task<List<Hospital>> GetHospitalsByProvider(int providerId);
        Task<List<WardVM>> GetWards();
        Task UpdateStatus(int id, string status);
        Task<List<LinenType>> GetLinenTypes();

        Task<dynamic> GetEntryForDelivery(int id);
        Task<IEnumerable<dynamic>> GetPendingEntries(int providerId, int? hospitalId = null);

        Task<int> DeliverAsync(DeliveryVM model);

        Task<List<DailyEntryListVM>> SearchDailyEntries(string status, int? hospitalId, int? wardId, DateTime? date, int? providerId = null);

       Task<DailyEntryVM> GetDailyEntryByIdAsync(int id);

        Task<bool> DeleteAsync(int id);
        Task<bool> IsEntryOwnedByProviderAsync(int entryId, int providerId, int? hospitalId = null);


    }
}
