-- Report procedures with an optional hospital / vendor filter (Laundry MIS, Part 4).
--
-- Until now these procedures returned the rows of EVERY hospital; for a Hospital, Service
-- Provider or Supervisor login the app then threw most of them away in C#. They now take
--   @HospitalId INT = NULL, @ProviderId INT = NULL
-- and filter in SQL. NULL means "no filter", so a call without them (the Admin pages) returns
-- exactly what it returned before. Columns, joins and sorting are unchanged.
--
--   sp_GetDeliverySummaryReport, sp_GetPendingLinenReport, sp_GetDeliveryAgingReport,
--   sp_GetDeliveryAgingSummary, sp_GetMonthlyPickupDetails, sp_GetWeeklyReport,
--   sp_GetMonthlyReport
--
-- (sp_GetMonthlyReport also had a stray "select * from DeliveryAcceptanceLog" after its END,
-- which ran on every call as an unused second result; it is gone.)
--
-- Safe to run more than once (drop + CREATE, no CREATE OR ALTER; works at compatibility level
-- 130). Everything runs in one transaction: if any step fails nothing is changed.
-- Run with:  sqlcmd -S <server> -d <database> -E -I -b -i "Add_Report_Scope_Procedures.sql"
-- Run it BEFORE deploying the new build (the new build passes the new parameters).

SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
SET XACT_ABORT ON;
SET NOCOUNT ON;

BEGIN TRANSACTION;

-- sp_GetDeliverySummaryReport
IF OBJECT_ID(N'[dbo].[sp_GetDeliverySummaryReport]', N'P') IS NOT NULL DROP PROCEDURE [dbo].[sp_GetDeliverySummaryReport];
EXEC(N'
CREATE PROCEDURE [dbo].[sp_GetDeliverySummaryReport]
    @HospitalId INT = NULL,
    @ProviderId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        ROW_NUMBER() OVER (ORDER BY LP.PickupId DESC) RowNum,
        LP.PickupId,
        LP.PickupNo,
        H.HospitalName,
        W.WardName,
        LP.TotalCollectedQty,
        ISNULL(SUM(DCI.DeliveredQty), 0) AS TotalDeliveredQty,
        LP.TotalCollectedQty - ISNULL(SUM(DCI.DeliveredQty), 0) AS PendingQty,
        COUNT(DISTINCT DC.DeliveryId) AS DeliveryCount,
        MIN(DC.DeliveryDateTime) AS FirstDeliveryDate,
        MAX(DC.DeliveryDateTime) AS LastDeliveryDate,
        CASE
            WHEN LP.TotalCollectedQty <= ISNULL(SUM(DCI.DeliveredQty), 0) THEN ''Fully Delivered''
            WHEN ISNULL(SUM(DCI.DeliveredQty), 0) > 0 THEN ''Partial Delivered''
            ELSE ''Pending''
        END DeliveryStatus
    FROM LaundryPickup LP
    INNER JOIN tbl_Hospitals H ON H.HospitalId = LP.HospitalId
    INNER JOIN tbl_Wards W ON W.WardId = LP.WardId
    LEFT JOIN DeliveryChallan DC ON DC.PickupId = LP.PickupId
    LEFT JOIN DeliveryChallanItems DCI ON DCI.DeliveryId = DC.DeliveryId
    WHERE 1 = 1
      AND (@HospitalId IS NULL OR LP.HospitalId = @HospitalId)
      AND (@ProviderId IS NULL OR LP.ProviderId = @ProviderId)
    GROUP BY LP.PickupId, LP.PickupNo, H.HospitalName, W.WardName, LP.TotalCollectedQty
    ORDER BY LP.PickupId DESC
    OPTION (RECOMPILE);
END
');

-- sp_GetPendingLinenReport
IF OBJECT_ID(N'[dbo].[sp_GetPendingLinenReport]', N'P') IS NOT NULL DROP PROCEDURE [dbo].[sp_GetPendingLinenReport];
EXEC(N'
CREATE PROCEDURE [dbo].[sp_GetPendingLinenReport]
    @HospitalId INT = NULL,
    @ProviderId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        LP.PickupId,
        LP.PickupNo,
        H.HospitalName,
        W.WardName,
        CAST(LP.PickupDateTime AS DATE) PickupDate,
        ISNULL(SUM(LPI.CollectedQty), 0) TotalCollectedQty,
        ISNULL(SUM(LPI.DeliveredQty), 0) TotalDeliveredQty,
        ISNULL(SUM(LPI.PendingQty), 0) PendingQty,
        DATEDIFF(DAY, LP.PickupDateTime, GETDATE()) PendingDays,
        LP.Status
    FROM LaundryPickup LP
    INNER JOIN tbl_Hospitals H ON H.HospitalId = LP.HospitalId
    INNER JOIN tbl_Wards W ON W.WardId = LP.WardId
    INNER JOIN LaundryPickupItems LPI ON LPI.PickupId = LP.PickupId
    WHERE ISNULL(LPI.PendingQty, 0) > 0
      AND (@HospitalId IS NULL OR LP.HospitalId = @HospitalId)
      AND (@ProviderId IS NULL OR LP.ProviderId = @ProviderId)
    GROUP BY LP.PickupId, LP.PickupNo, H.HospitalName, W.WardName, LP.PickupDateTime, LP.Status
    ORDER BY PendingDays DESC
    OPTION (RECOMPILE);
END
');

-- sp_GetDeliveryAgingReport
IF OBJECT_ID(N'[dbo].[sp_GetDeliveryAgingReport]', N'P') IS NOT NULL DROP PROCEDURE [dbo].[sp_GetDeliveryAgingReport];
EXEC(N'
CREATE PROCEDURE [dbo].[sp_GetDeliveryAgingReport]
    @HospitalId INT = NULL,
    @ProviderId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        LP.PickupId,
        LP.PickupNo,
        H.HospitalName,
        W.WardName,
        LP.PickupDateTime AS PickupDate,
        ISNULL(LP.TotalCollectedQty, 0) AS CollectedQty,
        ISNULL(D.DeliveredQty, 0) AS DeliveredQty,

        -- Pending quantity (never negative)
        CASE
            WHEN ISNULL(LP.TotalCollectedQty, 0) - ISNULL(D.DeliveredQty, 0) < 0 THEN 0
            ELSE ISNULL(LP.TotalCollectedQty, 0) - ISNULL(D.DeliveredQty, 0)
        END AS PendingQty,

        LP.PickupDateTime,
        D.FinalDeliveryDate,

        -- Fully delivered: final delivery date - pickup date; still pending: today - pickup date
        CASE
            WHEN ISNULL(LP.TotalCollectedQty, 0) - ISNULL(D.DeliveredQty, 0) <= 0
                THEN DATEDIFF(DAY, LP.PickupDateTime, D.FinalDeliveryDate)
            ELSE DATEDIFF(DAY, LP.PickupDateTime, GETDATE())
        END AS AgingDays,

        -- Fully returned is always Normal; still pending: > 7 days Critical, 3-7 days Warning
        CASE
            WHEN ISNULL(LP.TotalCollectedQty, 0) - ISNULL(D.DeliveredQty, 0) <= 0 THEN ''Normal''
            WHEN DATEDIFF(DAY, LP.PickupDateTime, GETDATE()) > 7 THEN ''Critical''
            WHEN DATEDIFF(DAY, LP.PickupDateTime, GETDATE()) BETWEEN 3 AND 7 THEN ''Warning''
            ELSE ''Normal''
        END AS AgingStatus
    FROM LaundryPickup LP
    INNER JOIN tbl_Hospitals H ON H.HospitalId = LP.HospitalId
    INNER JOIN tbl_Wards W ON W.WardId = LP.WardId
    OUTER APPLY
    (
        SELECT
            SUM(ISNULL(DCI.DeliveredQty, 0)) AS DeliveredQty,
            MAX(DC.DeliveryDateTime) AS FinalDeliveryDate
        FROM DeliveryChallanItems DCI
        INNER JOIN DeliveryChallan DC ON DC.DeliveryId = DCI.DeliveryId
        WHERE DC.PickupId = LP.PickupId
    ) D
    WHERE ISNULL(LP.Status, '''') <> ''Verified''
      AND (@HospitalId IS NULL OR LP.HospitalId = @HospitalId)
      AND (@ProviderId IS NULL OR LP.ProviderId = @ProviderId)
    ORDER BY AgingDays DESC
    OPTION (RECOMPILE);
END
');

-- sp_GetDeliveryAgingSummary
IF OBJECT_ID(N'[dbo].[sp_GetDeliveryAgingSummary]', N'P') IS NOT NULL DROP PROCEDURE [dbo].[sp_GetDeliveryAgingSummary];
EXEC(N'
CREATE PROCEDURE [dbo].[sp_GetDeliveryAgingSummary]
    @HospitalId INT = NULL,
    @ProviderId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    ;WITH AgingData AS
    (
        SELECT
            LP.PickupId,
            ISNULL(D.DeliveredQty, 0) AS DeliveredQty,
            CASE
                WHEN ISNULL(LP.TotalCollectedQty, 0) - ISNULL(D.DeliveredQty, 0) < 0 THEN 0
                ELSE ISNULL(LP.TotalCollectedQty, 0) - ISNULL(D.DeliveredQty, 0)
            END AS PendingQty,
            CASE
                WHEN ISNULL(LP.TotalCollectedQty, 0) - ISNULL(D.DeliveredQty, 0) <= 0
                    THEN DATEDIFF(DAY, LP.PickupDateTime, D.FinalDeliveryDate)
                ELSE DATEDIFF(DAY, LP.PickupDateTime, GETDATE())
            END AS AgingDays
        FROM LaundryPickup LP
        OUTER APPLY
        (
            SELECT
                SUM(ISNULL(DCI.DeliveredQty, 0)) AS DeliveredQty,
                MAX(DC.DeliveryDateTime) AS FinalDeliveryDate
            FROM DeliveryChallanItems DCI
            INNER JOIN DeliveryChallan DC ON DC.DeliveryId = DCI.DeliveryId
            WHERE DC.PickupId = LP.PickupId
        ) D
        WHERE ISNULL(LP.Status, '''') <> ''Verified''
          AND (@HospitalId IS NULL OR LP.HospitalId = @HospitalId)
          AND (@ProviderId IS NULL OR LP.ProviderId = @ProviderId)
    ),
    FinalAgingData AS
    (
        SELECT
            PickupId,
            PendingQty,
            AgingDays,
            CASE
                WHEN PendingQty <= 0 THEN ''Normal''
                WHEN PendingQty > 0 AND AgingDays > 7 THEN ''Critical''
                WHEN PendingQty > 0 AND AgingDays BETWEEN 3 AND 7 THEN ''Warning''
                ELSE ''Normal''
            END AS AgingStatus
        FROM AgingData
    )
    SELECT
        COUNT(CASE WHEN PendingQty > 0 THEN 1 END) AS TotalPendingPickups,
        ISNULL(SUM(CASE WHEN PendingQty > 0 THEN PendingQty ELSE 0 END), 0) AS TotalPendingQty,
        SUM(CASE WHEN AgingStatus = ''Normal''   THEN 1 ELSE 0 END) AS NormalCount,
        SUM(CASE WHEN AgingStatus = ''Warning''  THEN 1 ELSE 0 END) AS WarningCount,
        SUM(CASE WHEN AgingStatus = ''Critical'' THEN 1 ELSE 0 END) AS CriticalCount
    FROM FinalAgingData
    OPTION (RECOMPILE);
END
');

-- sp_GetMonthlyPickupDetails
IF OBJECT_ID(N'[dbo].[sp_GetMonthlyPickupDetails]', N'P') IS NOT NULL DROP PROCEDURE [dbo].[sp_GetMonthlyPickupDetails];
EXEC(N'
CREATE PROCEDURE [dbo].[sp_GetMonthlyPickupDetails]
    @Month INT,
    @Year INT,
    @HospitalId INT = NULL,
    @ProviderId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        LP.PickupId,
        LP.PickupNo,
        H.HospitalName,
        W.WardName,
        LP.TotalCollectedQty AS CollectedQty,
        ISNULL(SUM(DCI.DeliveredQty), 0) AS DeliveredQty,
        LP.TotalCollectedQty - ISNULL(SUM(DCI.DeliveredQty), 0) AS PendingQty,
        LP.ReceivedBy,
        LP.PickupBy,
        LP.Status
    FROM LaundryPickup LP
    INNER JOIN tbl_Hospitals H ON H.HospitalId = LP.HospitalId
    INNER JOIN tbl_Wards W ON W.WardId = LP.WardId
    LEFT JOIN DeliveryChallan DC ON DC.PickupId = LP.PickupId
    LEFT JOIN DeliveryChallanItems DCI ON DCI.DeliveryId = DC.DeliveryId
    WHERE MONTH(LP.PickupDateTime) = @Month
      AND YEAR(LP.PickupDateTime) = @Year
      AND (@HospitalId IS NULL OR LP.HospitalId = @HospitalId)
      AND (@ProviderId IS NULL OR LP.ProviderId = @ProviderId)
    GROUP BY LP.PickupId, LP.PickupNo, H.HospitalName, W.WardName, LP.TotalCollectedQty,
             LP.Status, LP.ReceivedBy, LP.PickupBy
    ORDER BY LP.PickupId DESC
    OPTION (RECOMPILE);
END
');

-- sp_GetWeeklyReport
IF OBJECT_ID(N'[dbo].[sp_GetWeeklyReport]', N'P') IS NOT NULL DROP PROCEDURE [dbo].[sp_GetWeeklyReport];
EXEC(N'
CREATE PROCEDURE [dbo].[sp_GetWeeklyReport]
    @FromDate DATE,
    @ToDate DATE,
    @HospitalId INT = NULL,
    @ProviderId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        CAST(LP.PickupDateTime AS DATE) ReportDate,
        COUNT(DISTINCT LP.PickupId) TotalPickups,
        SUM(LPI.CollectedQty) TotalCollectedQty,
        SUM(ISNULL(LPI.DeliveredQty, 0)) TotalDeliveredQty,
        SUM(ISNULL(LPI.PendingQty, 0)) TotalPendingQty,
        COUNT(DISTINCT CASE WHEN LP.Status = ''Verified'' THEN LP.PickupId END) FullyDeliveredCount,
        COUNT(DISTINCT CASE WHEN LP.Status = ''Partial Delivered'' THEN LP.PickupId END) PartialDeliveredCount
    FROM LaundryPickup LP
    INNER JOIN LaundryPickupItems LPI ON LP.PickupId = LPI.PickupId
    WHERE CAST(LP.PickupDateTime AS DATE) BETWEEN @FromDate AND @ToDate
      AND (@HospitalId IS NULL OR LP.HospitalId = @HospitalId)
      AND (@ProviderId IS NULL OR LP.ProviderId = @ProviderId)
    GROUP BY CAST(LP.PickupDateTime AS DATE)
    ORDER BY CAST(LP.PickupDateTime AS DATE)
    OPTION (RECOMPILE);
END
');

-- sp_GetMonthlyReport
IF OBJECT_ID(N'[dbo].[sp_GetMonthlyReport]', N'P') IS NOT NULL DROP PROCEDURE [dbo].[sp_GetMonthlyReport];
EXEC(N'
CREATE PROCEDURE [dbo].[sp_GetMonthlyReport]
    @Year INT,
    @Month INT,
    @HospitalId INT = NULL,
    @ProviderId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        DATENAME(MONTH, DATEFROMPARTS(@Year, @Month, 1)) + '' '' + CAST(@Year AS VARCHAR) AS MonthName,
        COUNT(DISTINCT LP.PickupId) AS TotalPickups,
        SUM(LP.TotalCollectedQty) AS CollectedQty,
        ISNULL(SUM(D.DeliveredQty), 0) AS DeliveredQty,
        SUM(LP.TotalCollectedQty) - ISNULL(SUM(D.DeliveredQty), 0) AS PendingQty,
        COUNT(DISTINCT CASE WHEN LP.Status = ''Delivered'' THEN LP.PickupId END) AS FullyDelivered,
        COUNT(DISTINCT CASE WHEN LP.Status = ''Partial Delivered'' THEN LP.PickupId END) AS PartialDelivered
    FROM LaundryPickup LP
    LEFT JOIN (
        SELECT DC.PickupId, SUM(DCI.DeliveredQty) AS DeliveredQty
        FROM DeliveryChallan DC
        JOIN DeliveryChallanItems DCI ON DC.DeliveryId = DCI.DeliveryId
        GROUP BY DC.PickupId
    ) D ON D.PickupId = LP.PickupId
    WHERE YEAR(LP.PickupDateTime) = @Year
      AND MONTH(LP.PickupDateTime) = @Month
      AND (@HospitalId IS NULL OR LP.HospitalId = @HospitalId)
      AND (@ProviderId IS NULL OR LP.ProviderId = @ProviderId)
    OPTION (RECOMPILE);
END
');

COMMIT;

PRINT 'Report procedures with the hospital / vendor filter are in place.';
