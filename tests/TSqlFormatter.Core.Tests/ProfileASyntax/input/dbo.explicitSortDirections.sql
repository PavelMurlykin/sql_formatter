CREATE PROCEDURE dbo.explicitSortDirections
AS
BEGIN
    SET NOCOUNT ON;
    SELECT id FROM dbo.items ORDER BY status_code, id DESC;
END;
GO
