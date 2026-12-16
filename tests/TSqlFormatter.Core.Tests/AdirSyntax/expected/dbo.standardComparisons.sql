CREATE PROCEDURE dbo.standardComparisons
AS
BEGIN
    SET NOCOUNT ON;

    SELECT id FROM dbo.items WHERE id <> 3 AND id <= 9 AND id >= 1;
END;
GO
