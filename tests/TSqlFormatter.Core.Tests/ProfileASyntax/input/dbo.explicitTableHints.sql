CREATE PROCEDURE dbo.explicitTableHints
AS
BEGIN
    SET NOCOUNT ON;
    SELECT id FROM dbo.items (UPDLOCK);
END;
GO
