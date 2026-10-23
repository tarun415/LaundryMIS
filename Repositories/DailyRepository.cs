using Dapper;
using LaudaryMis.Models;
using LaudaryMis.Repositories.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.Data.SqlClient;
using System.Data;

namespace LaudaryMis.Repositories
{
    public class DailyRepository : IDailyRepository
    {
        private readonly IConfiguration _config;
        private readonly IDbConnection _db;

        public DailyRepository(IConfiguration config, IDbConnection db)
        {
            _config = config;
            _db = db;

        }

        public async Task<int> InsertAsync(DailyEntryVM model)
        {
            if (_db.State == ConnectionState.Closed)
                _db.Open();

            using var transaction = _db.BeginTransaction();

            try
            {
                var entryId = await _db.ExecuteScalarAsync<int>(@"
INSERT INTO DailyEntries
(EntryDate, Ward, Shift, ProviderId, HospitalId, CollectedBy, ReceivedBy, Supervisor, IsInfected, Remarks)
VALUES
(@EntryDate, @Ward, @Shift, @ProviderId, @HospitalId, @CollectedBy, @ReceivedBy, @Supervisor, @IsInfected, @Remarks);

SELECT CAST(SCOPE_IDENTITY() as int);
", new
                {
                    model.EntryDate,
                    model.Ward,
                    model.Shift,
                    model.ProviderId,
                    model.HospitalId,
                    model.CollectedBy,
                    model.ReceivedBy,
                    model.Supervisor,
                    IsInfected = model.IsInfected,
                    Remarks = model.Remarks ?? ""
                }, transaction);

                foreach (var item in model.Items)
                {
                    await _db.ExecuteAsync(@"
                    INSERT INTO DailyEntryItems (EntryId, LinenType, DirtyCount)
                    VALUES (@EntryId, @LinenType, @DirtyCount );",
                    new
                    {
                        EntryId = entryId,
                        item.LinenType,
                        item.DirtyCount,
                    }, transaction);
                }

                transaction.Commit();
                return entryId;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }

        public async Task<int> UpdateAsync(DailyEntryVM model)
        {
            if (_db.State == ConnectionState.Closed)
                _db.Open();

            using var transaction = _db.BeginTransaction();

            try
            {
                // 🔹 UPDATE HEADER
                await _db.ExecuteAsync(@"
            UPDATE DailyEntries
            SET 
                EntryDate = @EntryDate,
                Ward = @Ward,
                Shift = @Shift,
                HospitalId = @HospitalId,
                CollectedBy = @CollectedBy,
                ReceivedBy = @ReceivedBy,
                Supervisor = @Supervisor,
                IsInfected = @IsInfected,
                Remarks = @Remarks
            WHERE Id = @EntryId
        ", new
                {
                    model.EntryId,
                    model.EntryDate,
                    model.Ward,
                    model.Shift,
                    model.HospitalId,
                    model.CollectedBy,
                    model.ReceivedBy,
                    model.Supervisor,
                    model.IsInfected,
                    Remarks = model.Remarks ?? ""
                }, transaction);

                // 🔥 IMPORTANT: DELETE OLD ITEMS
                await _db.ExecuteAsync(@"
            DELETE FROM DailyEntryItems
            WHERE EntryId = @EntryId
        ", new { model.EntryId }, transaction);

                // 🔥 INSERT NEW ITEMS
                foreach (var item in model.Items)
                {
                    await _db.ExecuteAsync(@"
                INSERT INTO DailyEntryItems (EntryId, LinenType, DirtyCount)
                VALUES (@EntryId, @LinenType, @DirtyCount)
            ", new
                    {
                        EntryId = model.EntryId,
                        item.LinenType,
                        item.DirtyCount
                    }, transaction);
                }

                transaction.Commit();

                return model.EntryId;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }
        public async Task<List<Hospital>> GetHospitalsByProvider(int providerId)
        {
            var sql = @"
        SELECT h.HospitalId, h.HospitalName
        FROM ProviderHospitalAgreements ph
        JOIN tbl_Hospitals h ON ph.HospitalId = h.HospitalId
        WHERE ph.ProviderId = @ProviderId AND ph.IsActive = 1";

            return (await _db.QueryAsync<Hospital>(sql, new { ProviderId = providerId })).ToList();
        }
        public async Task<List<WardVM>> GetWards()
        {
            var sql = @"Select WardId , WardName from tbl_Wards where IsActive=1";

            return (await _db.QueryAsync<WardVM>(sql)).ToList();
        }
        public async Task<List<DailyEntryListVM>> GetAllEntries(int? hospitalId = null, int? providerId = null)
        {
            var sql = @"SELECT ROW_NUMBER() OVER (ORDER BY de.Id DESC) AS RowNum, de.Id as EntryId, de.Status,de.Supervisor,de.IsInfected,de.CollectedBy,de.ReceivedBy,de.Remarks,de.Shift,de.EntryDate,de.DeliveredBy,ho.HospitalName,wr.WardName, STUFF((SELECT ', ' + di.LinenType FROM DailyEntryItems di WHERE di.EntryId = de.Id FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS LinenTypeName, ISNULL(( SELECT SUM(di.DirtyCount)FROM DailyEntryItems di WHERE di.EntryId = de.Id ),0) AS TotalPickupQty,  ISNULL((  SELECT SUM(di.CleanCount)  FROM DailyEntryItems di WHERE di.EntryId = de.Id  ),0) AS CleanDeliveredQty,ISNULL((  SELECT SUM(di.DirtyCount)  FROM DailyEntryItems di   WHERE di.EntryId = de.Id ),0) - ISNULL((  SELECT SUM(di.CleanCount)  FROM DailyEntryItems di  WHERE di.EntryId = de.Id ),0) AS TotalPendingQty  FROM  DailyEntries de  left join tbl_Hospitals ho on de.HospitalId=ho.HospitalId  left join  tbl_Wards as wr on de.Ward=wr.WardId WHERE (@HospitalId IS NULL OR de.HospitalId = @HospitalId) AND (@ProviderId IS NULL OR de.ProviderId = @ProviderId) ORDER BY Id DESC";
            return (await _db.QueryAsync<DailyEntryListVM>(sql, new { HospitalId = hospitalId, ProviderId = providerId })).ToList();
        }
        // hospitalId: set for a Supervisor, whose entries must also be of its own hospital
        public async Task<bool> IsEntryOwnedByProviderAsync(int entryId, int providerId, int? hospitalId = null)
        {
            return await _db.ExecuteScalarAsync<bool>(
                "SELECT CASE WHEN EXISTS (SELECT 1 FROM DailyEntries WHERE Id = @entryId AND ProviderId = @providerId AND (@hospitalId IS NULL OR HospitalId = @hospitalId)) THEN 1 ELSE 0 END",
                new { entryId, providerId, hospitalId });
        }

        public async Task<List<DailyEntryItemsVM>> GetAllItems(int id, int? providerId = null)
        {
            var sql = @"select Id,EntryId,LinenType as LinenTypeName,DirtyCount as TotalPickupQty,CleanCount as CleanDeliveredQty,isnull( isnull(DirtyCount,0)- isnull(CleanCount,0),0) as TotalpendingQty From DailyEntryItems WHERE EntryId = @Id AND (@ProviderId IS NULL OR EXISTS (SELECT 1 FROM DailyEntries de WHERE de.Id = @Id AND de.ProviderId = @ProviderId))";
            return (await _db.QueryAsync<DailyEntryItemsVM>(sql, new { Id = id, ProviderId = providerId })).ToList();
        }

        public async Task UpdateStatus(int id, string status)
        {
            var sql = "UPDATE DailyEntries SET Status=@status WHERE Id=@id";
            await _db.ExecuteAsync(sql, new { id, status });
        }

        public async Task<List<LinenType>> GetLinenTypes()
        {
            var sql = "SELECT LinenTypeId, LinenName FROM LinenType ORDER BY LinenTypeId;";

            var data = await _db.QueryAsync<LinenType>(sql);

            return data.ToList();
        }

        public async Task<IEnumerable<dynamic>> GetPendingEntries(int providerId, int? hospitalId = null)
        {
            return await _db.QueryAsync(@"
        SELECT 
            d.Id AS EntryId,
            d.EntryDate,
            h.HospitalName,    
            d.Status
        FROM DailyEntries d
        JOIN tbl_Hospitals h ON d.HospitalId = h.HospitalId
        WHERE d.ProviderId = @ProviderId
        AND (@HospitalId IS NULL OR d.HospitalId = @HospitalId)
        AND d.Status IN ('Collected','Partial')", new { ProviderId = providerId, HospitalId = hospitalId });
        }

        public async Task<dynamic> GetEntryWithItems(int id)
        {
            if (_db.State == ConnectionState.Closed)
                _db.Open();

            var entry = await _db.QueryFirstOrDefaultAsync(@"
        SELECT * FROM DailyEntries WHERE Id = @Id
    ", new { Id = id });

            // 🔥 HANDLE NULL
            if (entry == null)
                throw new Exception("Entry not found");

            var items = await _db.QueryAsync(@"SELECT di.LinenType,di.DirtyCount,ISNULL(SUM(dli.CleanCount), 0) AS DeliveredCount
    FROM DailyEntryItems di LEFT JOIN DeliveryEntries de ON de.EntryId = di.EntryId LEFT JOIN DeliveryItems dli ON dli.DeliveryId = de.Id 
        AND dli.LinenType = di.LinenType WHERE di.EntryId = @Id GROUP BY di.LinenType, di.DirtyCount", new { Id = id });

            return new
            {
                Entry = entry,
                Items = items.ToList()
            };
        }

        public async Task<int> InsertDelivery(DeliveryVM model)
        {
            if (_db.State == ConnectionState.Closed)
                _db.Open();

            using var transaction = _db.BeginTransaction();

            try
            {
                // ✅ Insert Delivery Entry
                var deliveryId = await _db.ExecuteScalarAsync<int>(@"
            INSERT INTO DeliveryEntries 
            (EntryId, DeliveredBy, ReceivedBackBy, Remarks)
            VALUES 
            (@EntryId, @DeliveredBy, @ReceivedBackBy, @Remarks);

            SELECT CAST(SCOPE_IDENTITY() as int);
        ", new
                {
                    model.EntryId,
                    model.DeliveredBy,
                    model.ReceivedBackBy,
                    Remarks = model.Remarks ?? ""
                }, transaction);

                // ✅ Insert Items
                foreach (var item in model.Items)
                {
                    if (item.CleanCount <= 0) continue;

                    await _db.ExecuteAsync(@"
                INSERT INTO DeliveryItems
                (DeliveryId, LinenType, CleanCount)
                VALUES
                (@DeliveryId, @LinenType, @CleanCount)
            ", new
                    {
                        DeliveryId = deliveryId,
                        item.LinenType,
                        item.CleanCount
                    }, transaction);

                    // 🔥 UPDATE DailyEntryItems CleanCount (ACCUMULATE)
                    await _db.ExecuteAsync(@"
        UPDATE DailyEntryItems
        SET CleanCount = ISNULL(CleanCount, 0) + @CleanCount
        WHERE EntryId = @EntryId
        AND LTRIM(RTRIM(LinenType)) = LTRIM(RTRIM(@LinenType))
    ", new
                    {
                        model.EntryId,
                        item.LinenType,
                        item.CleanCount
                    }, transaction);
                }

                // 🔥 STEP 2 START — CALCULATE STATUS

                // Total Dirty
                var totalDirty = await _db.ExecuteScalarAsync<int>(@"
            SELECT ISNULL(SUM(DirtyCount),0)
            FROM DailyEntryItems
            WHERE EntryId = @EntryId
        ", new { model.EntryId }, transaction);

                // Total Delivered (ALL deliveries)
                var totalDelivered = await _db.ExecuteScalarAsync<int>(@"
            SELECT ISNULL(SUM(di.CleanCount),0)
            FROM DeliveryItems di
            INNER JOIN DeliveryEntries de ON di.DeliveryId = de.Id
            WHERE de.EntryId = @EntryId
        ", new { model.EntryId }, transaction);

                string status;

                if (totalDelivered == 0)
                    status = "Collected";
                else if (totalDelivered < totalDirty)
                    status = "Partial";
                else
                    status = "Delivered";

                // ✅ Update Correct Status
                await _db.ExecuteAsync(@"
            UPDATE DailyEntries
            SET Status = @Status
            WHERE Id = @EntryId
        ", new { Status = status, model.EntryId }, transaction);

                // 🔥 STEP 2 END

                transaction.Commit();
                return deliveryId;
            }
            catch
            {
                transaction.Rollback();
                throw;
            }
        }
        public async Task<List<DailyEntryListVM>> SearchDailyEntries(string status, int? hospitalId, int? wardId, DateTime? date, int? providerId = null)
        {
            var sql = @"
    SELECT 
        de.Id AS EntryId,
        ROW_NUMBER() OVER (ORDER BY de.Id DESC) AS RowNum,
        de.EntryDate,
        ho.HospitalName,
        wr.WardName,
        STUFF((SELECT ', ' + di.LinenType FROM DailyEntryItems di WHERE di.EntryId = de.Id FOR XML PATH(''), TYPE).value('.', 'NVARCHAR(MAX)'), 1, 2, '') AS LinenTypeName,
        de.Status,
         ISNULL(( SELECT SUM(di.DirtyCount)FROM DailyEntryItems di WHERE di.EntryId = de.Id ),0) AS TotalPickupQty,  ISNULL((  SELECT SUM(di.CleanCount)  FROM DailyEntryItems di WHERE di.EntryId = de.Id  ),0) AS CleanDeliveredQty,ISNULL((  SELECT SUM(di.DirtyCount)  FROM DailyEntryItems di   WHERE di.EntryId = de.Id ),0) - ISNULL((  SELECT SUM(di.CleanCount)  FROM DailyEntryItems di  WHERE di.EntryId = de.Id ),0) AS TotalPendingQty
    FROM DailyEntries de
    LEFT JOIN Tbl_Hospitals ho ON de.HospitalId = ho.HospitalId
    LEFT JOIN Tbl_Wards wr ON de.Ward = wr.WardId
    WHERE 1=1
        AND (@status IS NULL OR @status = '' OR de.Status = @status)
        AND (@hospitalId IS NULL OR de.HospitalId = @hospitalId)
        AND (@wardId IS NULL OR de.Ward = @wardId)
        AND (@providerId IS NULL OR de.ProviderId = @providerId)
        AND (@date IS NULL OR CAST(de.EntryDate AS DATE) = @date)
    ORDER BY de.Id DESC
    ";

            var data = await _db.QueryAsync<DailyEntryListVM>(sql, new
            {
                status,
                hospitalId,
                wardId,
                date,
                providerId
            });

            return data.ToList();
        }
        public async Task<DailyEntryVM> GetDailyEntryByIdAsync(int id)
        {
            var model = new DailyEntryVM();

            // 🔹 HEADER
            var header = await _db.QueryFirstOrDefaultAsync<DailyEntryVM>(@"
        SELECT 
            Id AS EntryId,
            EntryDate,
            HospitalId,
            ProviderId,
            Ward,
            Shift,
            CollectedBy,
            ReceivedBy,
            Supervisor,
            IsInfected,
            Remarks
        FROM DailyEntries
        WHERE Id = @id
    ", new { id });

            if (header == null) return null;

            model = header;

            // 🔹 ITEMS
            var items = await _db.QueryAsync<LinenItemVM>(@"
        SELECT 
            Id,
            EntryId,
            LinenType,
            DirtyCount,
            CleanCount
        FROM DailyEntryItems
        WHERE EntryId = @id
    ", new { id });
            var LinenType = await _db.QueryAsync<LinenType>(@"
        SELECT 
            Id LinenTypeId,
            EntryId,
            LinenType LinenName,
            DirtyCount,
            CleanCount
        FROM DailyEntryItems
        WHERE EntryId = @id
    ", new { id });

            model.Items = items.ToList();
            model.LinenTypes = LinenType.ToList();
            model.Hospitals = await GetHospitalsByProvider(model.ProviderId);
            //  model.Hospitals = (await _db.QueryAsync<Hospital>("SELECT HospitalId, HospitalName FROM Tbl_Hospitals")).ToList();

            model.Wards = (await _db.QueryAsync<WardVM>("SELECT WardId, WardName FROM Tbl_Wards")).ToList();

          


            return model;
        }
        public async Task<bool> DeleteAsync(int id)
        {
            if (_db.State == ConnectionState.Closed)
                _db.Open();

            using (var tran = _db.BeginTransaction())
            {
                try
                {
                    // Check exists
                    var exists = await _db.ExecuteScalarAsync<int>(
                        "SELECT COUNT(1) FROM DailyEntries WHERE Id=@id",
                        new { id }, tran);

                    if (exists == 0)
                        return false;

                    //  Delete child first (VERY IMPORTANT)
                    await _db.ExecuteAsync(
                        "DELETE FROM DailyEntryItems WHERE EntryId=@id",
                        new { id }, tran);

                    // Delete parent
                    await _db.ExecuteAsync(
                        "DELETE FROM DailyEntries WHERE Id=@id",
                        new { id }, tran);

                    tran.Commit();
                    return true;
                }
                catch
                {
                    tran.Rollback();
                    throw;
                }
            }
        }
    }
}